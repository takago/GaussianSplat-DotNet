using System.Numerics;
using System.Text.Json;
using System.Security.Cryptography;
using System.Globalization;

namespace GaussianSplat.Core;

/// <summary>Camera poses must already refer to the Gaussian model's source world. Importing a camera convention does not recover a missing world transform.</summary>
public static class CameraImporter
{
    public sealed record Candidate(string Path, bool Shared);
    private const int Limit=16*1024*1024;
    public static Candidate[] Discover(string model) {
        var dir=Path.GetDirectoryName(Path.GetFullPath(model))!;
        string stem=Path.GetFileNameWithoutExtension(model);
        var names=new[]{stem+".cameras.json",stem+".transforms.json",stem+".transforms_train.json","cameras.json","transforms.json","transforms_train.json"};
        var found=new List<Candidate>();
        for(int i=0;i<names.Length;i++){var p=Path.Combine(dir,names[i]);if(File.Exists(p))found.Add(new(p,i>=3));}
        foreach(var sub in new[]{dir,Path.Combine(dir,"sparse","0")}){
            var images=Path.Combine(sub,"images.txt");if(File.Exists(images)&&File.Exists(Path.Combine(sub,"cameras.txt")))found.Add(new(images,true));
        }
        return found.DistinctBy(x=>x.Path).ToArray();
    }
    public static ReferenceCamera[] Load(string path,string? cacheDirectory=null) {
        if(Path.GetFileName(path)=="images.txt")return ReadColmapText(path,cacheDirectory);
        if(new FileInfo(path).Length>Limit)throw new InvalidDataException("Camera JSON exceeds 16 MiB.");
        byte[] data=File.ReadAllBytes(path);
        if(data.Length>Limit)throw new InvalidDataException("Camera JSON exceeds 16 MiB.");
        using var doc=JsonDocument.Parse(data);
        if(doc.RootElement.ValueKind==JsonValueKind.Array)return ReferenceCamera.Load(path);
        string? cache=null;
        if(cacheDirectory!=null){cache=Path.Combine(cacheDirectory,"opencv-v1-"+Convert.ToHexString(SHA256.HashData(data))+".json");if(File.Exists(cache))try{return ReferenceCamera.Load(cache);}catch(InvalidDataException){}catch(JsonException){}}
        var cameras=ReadTransforms(doc.RootElement);
        if(cache!=null)try{Save(cache,cameras);}catch(IOException){}catch(UnauthorizedAccessException){}
        return cameras;
    }
    private static ReferenceCamera[] ReadTransforms(JsonElement root) {
        var result=new List<ReferenceCamera>();
        foreach(var frame in root.GetProperty("frames").EnumerateArray()) {
            if(result.Count>=10000)throw new InvalidDataException("Too many cameras.");
            float? Number(string key){if(frame.TryGetProperty(key,out var local))return local.GetSingle();if(root.TryGetProperty(key,out var global))return global.GetSingle();return null;}
            float W=Number("w")??throw new InvalidDataException("Missing image width (w)."),H=Number("h")??throw new InvalidDataException("Missing image height (h).");
            if(!float.IsFinite(W)||!float.IsFinite(H)||W<1||H<1||W>16384||H>16384||W!=(int)W||H!=(int)H)throw new InvalidDataException("Invalid camera dimensions.");
            float? Focal(string key,string angle,float pixels){var focal=Number(key);if(focal.HasValue)return focal;var radians=Number(angle);return radians.HasValue&&radians.Value>0&&radians.Value<MathF.PI?pixels*.5f/MathF.Tan(radians.Value*.5f):null;}
            var fx=Focal("fl_x","camera_angle_x",W);var fy=Focal("fl_y","camera_angle_y",H);
            // NeRF datasets commonly specify only horizontal FOV and square pixels.
            fx??=fy;fy??=fx;
            if(fx==null||fy==null||!float.IsFinite(fx.Value)||!float.IsFinite(fy.Value)||fx.Value<=0||fy.Value<=0)throw new InvalidDataException("Missing/invalid focal length.");
            float cx=Number("cx")??W/2,cy=Number("cy")??H/2;
            if(!float.IsFinite(cx)||!float.IsFinite(cy)||MathF.Abs(cx-W/2)>1||MathF.Abs(cy-H/2)>1)throw new InvalidDataException("Off-centre principal point is not supported by Screen Area.");
            string? kind=frame.TryGetProperty("camera_model",out var fm)?fm.GetString():root.TryGetProperty("camera_model",out var gm)?gm.GetString():null;
            if(kind!=null&&kind is not ("OPENCV" or "PINHOLE" or "SIMPLE_PINHOLE" or "PERSPECTIVE"))throw new InvalidDataException("Unsupported camera model: "+kind);
            foreach(var key in new[]{"k1","k2","k3","k4","k5","k6","p1","p2"}){float distortion=Number(key)??0;if(!float.IsFinite(distortion)||MathF.Abs(distortion)>1e-6f)throw new InvalidDataException("Distorted cameras require undistorted intrinsics.");}
            var a=frame.GetProperty("transform_matrix").EnumerateArray().Select(row=>row.EnumerateArray().Select(x=>x.GetSingle()).ToArray()).ToArray();
            if(a.Length!=4||a.Any(r=>r.Length!=4||r.Any(v=>!float.IsFinite(v)))||MathF.Abs(a[3][0])+MathF.Abs(a[3][1])+MathF.Abs(a[3][2])+MathF.Abs(a[3][3]-1)>1e-5f)throw new InvalidDataException("Expected finite affine 4x4 camera-to-world matrix.");
            Vector3 Col(int i)=>new(a[0][i],a[1][i],a[2][i]);
            // OpenGL camera local axes -> OpenCV local axes. World coordinates unchanged.
            var r=Col(0);var d=-Col(1);var f=-Col(2);
            if(MathF.Abs(r.LengthSquared()-1)>.01f||MathF.Abs(d.LengthSquared()-1)>.01f||MathF.Abs(f.LengthSquared()-1)>.01f||MathF.Abs(Vector3.Dot(r,d))>.01f||MathF.Abs(Vector3.Dot(r,f))>.01f||MathF.Abs(Vector3.Dot(d,f))>.01f||Vector3.Dot(Vector3.Cross(r,d),f)<.99f)throw new InvalidDataException("Non-rigid camera matrix; world normalization must be supplied separately.");
            string name=frame.TryGetProperty("file_path",out var n)?Path.GetFileName(n.GetString()??""):result.Count.ToString(CultureInfo.InvariantCulture);
            result.Add(new(name,(int)W,(int)H,fx.Value,fy.Value,Col(3),Vector3.Normalize(r),Vector3.Normalize(d),Vector3.Normalize(f)));
        }
        if(result.Count==0)throw new InvalidDataException("No camera frames.");return result.ToArray();
    }
    private static ReferenceCamera[] ReadColmapText(string images,string? cacheDirectory) {
        string intrinsics=Path.Combine(Path.GetDirectoryName(Path.GetFullPath(images))!,"cameras.txt");
        if(new FileInfo(images).Length>Limit||new FileInfo(intrinsics).Length>Limit)throw new InvalidDataException("COLMAP input exceeds 16 MiB per file.");
        static string[] Fields(string line)=>line.Split((char[]?)null,StringSplitOptions.RemoveEmptyEntries);
        static int I(string x)=>int.Parse(x,CultureInfo.InvariantCulture);
        static float F(string x){float v=float.Parse(x,CultureInfo.InvariantCulture);if(!float.IsFinite(v))throw new InvalidDataException("Non-finite camera value.");return v;}
        string? cache=null;
        if(cacheDirectory!=null){using var hash=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);hash.AppendData(SHA256.HashData(File.ReadAllBytes(intrinsics)));hash.AppendData(SHA256.HashData(File.ReadAllBytes(images)));cache=Path.Combine(cacheDirectory,"colmap-v1-"+Convert.ToHexString(hash.GetHashAndReset())+".json");if(File.Exists(cache))try{return ReferenceCamera.Load(cache);}catch(InvalidDataException){}catch(JsonException){}}
        var models=new Dictionary<int,(int W,int H,float Fx,float Fy)>();
        foreach(string line in File.ReadLines(intrinsics)){
            if(string.IsNullOrWhiteSpace(line)||line.TrimStart().StartsWith('#'))continue;
            var v=Fields(line);int w=I(v[2]),h=I(v[3]);float fx,fy,cx,cy;
            if(v[1]=="PINHOLE"&&v.Length==8){fx=F(v[4]);fy=F(v[5]);cx=F(v[6]);cy=F(v[7]);}
            else if(v[1]=="SIMPLE_PINHOLE"&&v.Length==7){fx=fy=F(v[4]);cx=F(v[5]);cy=F(v[6]);}
            else continue; // reject an image referring to an unsupported camera below
            if(w<1||w>16384||h<1||h>16384||fx<=0||fy<=0||MathF.Abs(cx-w*.5f)>1||MathF.Abs(cy-h*.5f)>1)throw new InvalidDataException("Invalid or off-centre COLMAP camera.");
            models.Add(I(v[0]),(w,h,fx,fy));
        }
        var result=new List<ReferenceCamera>();using var reader=File.OpenText(images);
        while(reader.ReadLine() is string line){
            if(string.IsNullOrWhiteSpace(line)||line.TrimStart().StartsWith('#'))continue;
            var v=Fields(line);if(v.Length<10||result.Count>=10000)throw new InvalidDataException("Invalid COLMAP image row or too many cameras.");
            var q=new Quaternion(F(v[2]),F(v[3]),F(v[4]),F(v[1]));if(MathF.Abs(q.LengthSquared()-1)>.01f)throw new InvalidDataException("Non-unit COLMAP quaternion.");
            var inv=Quaternion.Conjugate(Quaternion.Normalize(q));var t=new Vector3(F(v[5]),F(v[6]),F(v[7]));
            if(!models.TryGetValue(I(v[8]),out var m))throw new InvalidDataException("COLMAP image needs undistorted PINHOLE intrinsics.");
            result.Add(new(string.Join(" ",v.Skip(9)),m.W,m.H,m.Fx,m.Fy,Vector3.Transform(-t,inv),Vector3.Transform(Vector3.UnitX,inv),Vector3.Transform(Vector3.UnitY,inv),Vector3.Transform(Vector3.UnitZ,inv)));
            // COLMAP images.txt stores a second POINTS2D row even when it is empty.
            if(reader.ReadLine()==null)throw new InvalidDataException("Missing COLMAP POINTS2D row.");
        }
        if(result.Count==0)throw new InvalidDataException("No COLMAP images.");var cameras=result.ToArray();
        if(cache!=null)try{Save(cache,cameras);}catch(IOException){}catch(UnauthorizedAccessException){}
        return cameras;
    }
    public static void Save(string path,IReadOnlyList<ReferenceCamera> cameras) {
        if(cameras.Count==0||cameras.Count>10000)throw new ArgumentException("Invalid camera count.");
        var data=cameras.Select((c,i)=>new {id=i,img_name=c.Name,width=c.Width,height=c.Height,fx=c.Fx,fy=c.Fy,position=new[]{c.Position.X,c.Position.Y,c.Position.Z},rotation=new[]{new[]{c.Right.X,c.Down.X,c.Forward.X},new[]{c.Right.Y,c.Down.Y,c.Forward.Y},new[]{c.Right.Z,c.Down.Z,c.Forward.Z}}});
        path=Path.GetFullPath(path);Directory.CreateDirectory(Path.GetDirectoryName(path)!);var tmp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{File.WriteAllText(tmp,JsonSerializer.Serialize(data));ReferenceCamera.Load(tmp);File.Move(tmp,path,true);}finally{if(File.Exists(tmp))File.Delete(tmp);}
    }
}
