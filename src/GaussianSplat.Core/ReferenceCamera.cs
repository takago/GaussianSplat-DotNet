using System.Numerics;
using System.Text.Json;
namespace GaussianSplat.Core;

/// <summary>Original 3DGS cameras.json: camera-to-world rotation, OpenCV axes (+Z forward, +Y down).</summary>
public sealed record ReferenceCamera(string Name,int Width,int Height,float Fx,float Fy,Vector3 Position,Vector3 Right,Vector3 Down,Vector3 Forward) {
    public Vector3 Up => -Down;
    public Matrix4x4 CameraToWorld => new(Right.X,Right.Y,Right.Z,0,Up.X,Up.Y,Up.Z,0,-Forward.X,-Forward.Y,-Forward.Z,0,Position.X,Position.Y,Position.Z,1);
    public Matrix4x4 Projection(float near=.2f,float far=200f) => Matrix4x4.CreatePerspectiveOffCenter(-Width*.5f*near/Fx,Width*.5f*near/Fx,-Height*.5f*near/Fy,Height*.5f*near/Fy,near,far);
    public static ReferenceCamera[] Load(string path) {
        if(new FileInfo(path).Length>16*1024*1024)throw new InvalidDataException("Camera JSON exceeds 16 MiB.");
        using var doc=JsonDocument.Parse(File.ReadAllBytes(path));
        if(doc.RootElement.ValueKind!=JsonValueKind.Array)throw new InvalidDataException("Expected original 3DGS cameras.json array.");
        var result=new List<ReferenceCamera>();
        foreach(var e in doc.RootElement.EnumerateArray()) {
            if(result.Count>=10000)throw new InvalidDataException("Too many cameras.");
            int w=e.GetProperty("width").GetInt32(),h=e.GetProperty("height").GetInt32();
            float fx=e.GetProperty("fx").GetSingle(),fy=e.GetProperty("fy").GetSingle();
            if(w<1||h<1||w>16384||h>16384||!float.IsFinite(fx)||!float.IsFinite(fy)||fx<=0||fy<=0)throw new InvalidDataException("Invalid camera intrinsics.");
            static float[] V(JsonElement v) {
                var a=v.EnumerateArray().Select(x=>x.GetSingle()).ToArray();
                if(a.Length!=3||!a.All(float.IsFinite))throw new InvalidDataException("Expected finite vector of length 3.");return a;
            }
            var p=V(e.GetProperty("position"));var rows=e.GetProperty("rotation").EnumerateArray().Select(V).ToArray();
            if(rows.Length!=3)throw new InvalidDataException("Expected 3x3 rotation.");
            Vector3 Col(int i)=>new(rows[0][i],rows[1][i],rows[2][i]);
            var r=Col(0);var d=Col(1);var f=Col(2);
            if(MathF.Abs(r.LengthSquared()-1)>.01f||MathF.Abs(d.LengthSquared()-1)>.01f||MathF.Abs(f.LengthSquared()-1)>.01f||MathF.Abs(Vector3.Dot(r,d))>.01f||MathF.Abs(Vector3.Dot(r,f))>.01f||MathF.Abs(Vector3.Dot(d,f))>.01f||Vector3.Dot(Vector3.Cross(r,d),f)<.99f)throw new InvalidDataException("Camera rotation must be right-handed and orthonormal.");
            string name=e.TryGetProperty("img_name",out var n)&&n.ValueKind==JsonValueKind.String?n.GetString()!:result.Count.ToString();
            result.Add(new(name,w,h,fx,fy,new(p[0],p[1],p[2]),Vector3.Normalize(r),Vector3.Normalize(d),Vector3.Normalize(f)));
        }
        if(result.Count==0)throw new InvalidDataException("No cameras.");return result.ToArray();
    }
}
