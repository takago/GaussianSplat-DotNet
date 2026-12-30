using System.Buffers.Binary;
using System.Numerics;
#if GAUSSIANSPLAT_UNITY_GLB
using GaussianSplat.Unity.Compatibility;
#else
using System.Text.Json;
#endif
namespace GaussianSplat.Core;

/// <summary>Uncompressed KHR_gaussian_splatting ellipse loader. No network access or third-party dependencies.</summary>
public static class GltfLoader {
    const string Ext="KHR_gaussian_splatting";
    const long MaxBytes=512L*1024*1024;
    static int Int(JsonElement e,string p,int fallback=0)=>e.TryGetProperty(p,out var x)?x.GetInt32():fallback;
    static string Str(JsonElement e,string p,string fallback="")=>e.TryGetProperty(p,out var x)?x.GetString()??fallback:fallback;
    static JsonElement[] Arr(JsonElement e,string p)=>e.TryGetProperty(p,out var a)?a.EnumerateArray().ToArray():Array.Empty<JsonElement>();
    static float[] Floats(JsonElement e,string p,float[] fallback)=>e.TryGetProperty(p,out var a)?a.EnumerateArray().Select(x=>x.GetSingle()).ToArray():fallback;
    static void Require(bool b,string msg){if(!b)throw new InvalidDataException(msg);}
    static void Unsupported(bool b,string msg){if(b)throw new NotSupportedException(msg);}
    static byte[] ReadFile(string p){var f=new FileInfo(p);Require(f.Length<=MaxBytes,"File exceeds 512 MiB limit.");return File.ReadAllBytes(p);}
    static Vector3 V3(float[] a){Require(a.Length==3&&a.All(float.IsFinite),"Invalid VEC3.");return new(a[0],a[1],a[2]);}
    static Quaternion Q(Vector4 v){var q=new Quaternion(v.X,v.Y,v.Z,v.W);Require(float.IsFinite(q.LengthSquared())&&MathF.Abs(q.LengthSquared()-1)<.04f,"Invalid unit quaternion.");return Quaternion.Normalize(q);}
    static Vector3 XYZ(Vector4 v)=>new(v.X,v.Y,v.Z);
    public static GltfScene Load(string path,int maxSplats=100_000){
        Require(maxSplats>0&&maxSplats<=1_048_576,"Invalid Gaussian limit.");
        byte[] json,bin=[];
        var ext=Path.GetExtension(path).ToLowerInvariant();
        if(ext==".glb"){
            using var r=new BinaryReader(File.OpenRead(path));Require(r.BaseStream.Length<=MaxBytes,"GLB exceeds 512 MiB limit.");
            Require(r.ReadUInt32()==0x46546c67&&r.ReadUInt32()==2&&r.ReadUInt32()==r.BaseStream.Length,"Invalid GLB header.");
            int n=r.ReadInt32();Require(n>0&&n%4==0&&r.ReadUInt32()==0x4e4f534a&&n<=r.BaseStream.Length-r.BaseStream.Position,"Invalid GLB JSON chunk.");json=r.ReadBytes(n);
            while(r.BaseStream.Position<r.BaseStream.Length){n=r.ReadInt32();uint type=r.ReadUInt32();Require(n>=0&&n%4==0&&n<=r.BaseStream.Length-r.BaseStream.Position,"Invalid GLB chunk.");if(type==0x004e4942){Require(bin.Length==0,"Duplicate BIN chunk.");bin=r.ReadBytes(n);}else r.BaseStream.Seek(n,SeekOrigin.Current);}
        }else if(ext==".gltf")json=ReadFile(path);else throw new NotSupportedException("Expected GLB or glTF.");
        using var doc=JsonDocument.Parse(json);var root=doc.RootElement;
        Require(Str(root.GetProperty("asset"),"version")=="2.0","glTF 2.0 required.");
        foreach(var e in Arr(root,"extensionsRequired"))Unsupported(e.GetString()!=Ext&&e.GetString()!="KHR_mesh_quantization",$"Required extension not supported: {e.GetString()}");
        var defs=Arr(root,"buffers");var buffers=new byte[defs.Length][];long bytes=0;
        for(int i=0;i<defs.Length;i++){
            var b=defs[i];int len=Int(b,"byteLength",-1);Require(len>=0&&bytes+len<=MaxBytes,"Invalid buffer length or budget.");
            if(!b.TryGetProperty("uri",out var uri)){Require(ext==".glb"&&i==0,"Missing buffer URI.");buffers[i]=bin;}
            else {
                string u=uri.GetString()??"";
                if(u.StartsWith("data:",StringComparison.Ordinal)){int comma=u.IndexOf(',');Require(comma>=0&&u[..comma].EndsWith(";base64",StringComparison.Ordinal),"Unsupported data URI.");buffers[i]=Convert.FromBase64String(u[(comma+1)..]);}
                else {u=Uri.UnescapeDataString(u);Unsupported(Uri.TryCreate(u,UriKind.Absolute,out _)||Path.IsPathRooted(u)||u.Contains('\\')||u.Split('/').Contains("..")||u.Contains('?')||u.Contains('#'),"Only relative local buffers are supported.");buffers[i]=ReadFile(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(path))!,u));}
            }
            Require(buffers[i].Length>=len&&buffers[i].Length<=len+(i==0&&ext==".glb"&&!b.TryGetProperty("uri",out _)?3:0),"Buffer length mismatch.");bytes+=buffers[i].Length;Require(bytes<=MaxBytes,"Buffer budget exceeded.");
        }
        var views=Arr(root,"bufferViews");var accessors=Arr(root,"accessors");
        Access Read(int id,string type){
            Require((uint)id<(uint)accessors.Length,"Accessor index out of range.");var a=accessors[id];Unsupported(a.TryGetProperty("sparse",out _),"Sparse accessors not implemented.");
            Require(Str(a,"type")==type,"Unexpected accessor type.");int nc=type switch{"SCALAR"=>1,"VEC3"=>3,"VEC4"=>4,_=>throw new NotSupportedException(type)};
            int ct=Int(a,"componentType"),size=ct switch{5120 or 5121=>1,5122 or 5123=>2,5125 or 5126=>4,_=>throw new NotSupportedException("Accessor component type.")};
            int vi=Int(a,"bufferView",-1);Require((uint)vi<(uint)views.Length,"Missing bufferView.");var v=views[vi];int bi=Int(v,"buffer",-1);Require((uint)bi<(uint)buffers.Length,"Invalid buffer index.");
            int baseOff=Int(v,"byteOffset"),off=Int(a,"byteOffset"),len=Int(v,"byteLength",-1),stride=Int(v,"byteStride",nc*size),count=Int(a,"count");bool norm=a.TryGetProperty("normalized",out var x)&&x.GetBoolean();
            Require(baseOff>=0&&off>=0&&len>=0&&count>0&&stride>=nc*size&&stride%size==0&&(long)baseOff+len<=Int(defs[bi],"byteLength")&&(long)off+(long)(count-1)*stride+nc*size<=len&&((long)baseOff+off)%size==0,"Accessor bounds/stride invalid.");
            return new(buffers[bi],baseOff+off,stride,count,nc,ct,norm);
        }
        var nd=Arr(root,"nodes");Require(nd.Length>0&&nd.Length<=4096,"Expected 1..4096 nodes.");var parents=Enumerable.Repeat(-1,nd.Length).ToArray();
        for(int i=0;i<nd.Length;i++)foreach(var child in Arr(nd[i],"children")){int c=child.GetInt32();Require((uint)c<(uint)nd.Length&&parents[c]<0&&c!=i,"Invalid or duplicate node parent.");parents[c]=i;}
        var nodes=new GltfNode[nd.Length];
        for(int i=0;i<nodes.Length;i++){
            var n=nd[i];var rot=Floats(n,"rotation",[0,0,0,1]);Require(rot.Length==4,"Invalid node quaternion.");var mat=Floats(n,"matrix",[]);Matrix4x4? m=null;
            if(mat.Length>0){Require(mat.Length==16&&mat.All(float.IsFinite)&&mat[3]==0&&mat[7]==0&&mat[11]==0&&mat[15]==1&&!n.TryGetProperty("translation",out _)&&!n.TryGetProperty("rotation",out _)&&!n.TryGetProperty("scale",out _),"Invalid node matrix.");m=new Matrix4x4(mat[0],mat[1],mat[2],mat[3],mat[4],mat[5],mat[6],mat[7],mat[8],mat[9],mat[10],mat[11],mat[12],mat[13],mat[14],mat[15]);}
            nodes[i]=new(Str(n,"name",$"Node {i}"),parents[i],V3(Floats(n,"translation",[0,0,0])),Q(new(rot[0],rot[1],rot[2],rot[3])),V3(Floats(n,"scale",[1,1,1])),m);
        }
        var scenes=Arr(root,"scenes");int scene=Int(root,"scene");Require((uint)scene<(uint)scenes.Length,"No default scene.");var active=new bool[nodes.Length];
        void Activate(int i,int depth){Require((uint)i<(uint)nodes.Length&&depth<=256&&!active[i],"Invalid scene hierarchy.");active[i]=true;foreach(var c in Arr(nd[i],"children"))Activate(c.GetInt32(),depth+1);}
        foreach(var n in Arr(scenes[scene],"nodes")){int i=n.GetInt32();Require((uint)i<(uint)nodes.Length&&parents[i]<0,"Invalid scene root.");Activate(i,0);}
        var meshes=Arr(root,"meshes");var parts=new List<(int Node,JsonElement Attr,JsonElement Primitive,int Count)>();long total=0;string? colorSpace=null;int maxDegree=0;
        for(int i=0;i<nodes.Length;i++)if(active[i]&&nd[i].TryGetProperty("mesh",out var mi)){
            int mesh=mi.GetInt32();Require((uint)mesh<(uint)meshes.Length,"Invalid mesh index.");foreach(var p in Arr(meshes[mesh],"primitives")){
                if(!p.TryGetProperty("extensions",out var ee)||!ee.TryGetProperty(Ext,out var e))continue;
                Unsupported(nd[i].TryGetProperty("skin",out _)||p.TryGetProperty("targets",out _),"Gaussian skinning and morph targets are not standardized by this loader.");
                Unsupported(p.TryGetProperty("indices",out _),"Indexed Gaussian primitives not implemented.");
                Unsupported(Int(p,"mode",4)!=0||Str(e,"kernel")!="ellipse"||Str(e,"projection","perspective")!="perspective"||Str(e,"sortingMethod","cameraDistance")!="cameraDistance","Unsupported Gaussian kernel, projection, sorting or mode.");
                string cs=Str(e,"colorSpace");Unsupported(cs!="lin_rec709_display"&&cs!="srgb_rec709_display","Unsupported Gaussian color space.");Unsupported(colorSpace!=null&&colorSpace!=cs,"Mixed Gaussian color spaces not supported.");colorSpace=cs;
                var at=p.GetProperty("attributes");int count=Read(at.GetProperty("POSITION").GetInt32(),"VEC3").Count;total+=count;Require(total<=int.MaxValue,"Too many source splats.");parts.Add((i,at,p,count));
            }
        }
        Require(total>0,"No supported KHR_gaussian_splatting primitives in scene.");int limit=(int)Math.Min(total,maxSplats);var splats=new List<Gaussian>(limit);var ids=new List<int>(limit);long index=0;
        foreach(var part in parts){var at=part.Attr;Access Attr(string name,string type){var a=Read(at.GetProperty(name).GetInt32(),type);Require(a.Count==part.Count,"Gaussian attribute count mismatch.");return a;}
            var pos=Attr("POSITION","VEC3");var rot=Attr(Ext+":ROTATION","VEC4");var scale=Attr(Ext+":SCALE","VEC3");var opacity=Attr(Ext+":OPACITY","SCALAR");var sh=Attr(Ext+":SH_DEGREE_0_COEF_0","VEC3");
            Require(sh.Type==5126&&(rot.Type is 5126 or 5120 or 5122)&&(rot.Type==5126||rot.Normalized)&&(scale.Type is 5126 or 5121 or 5123)&&(opacity.Type is 5126 or 5121 or 5123)&&(opacity.Type==5126||opacity.Normalized),"Unsupported Gaussian attribute component types.");
            bool previous=true;for(int d=1;d<=3;d++){int present=0;for(int c=0;c<2*d+1;c++)if(at.TryGetProperty($"{Ext}:SH_DEGREE_{d}_COEF_{c}",out var a)){var h=Read(a.GetInt32(),"VEC3");Require(h.Count==part.Count&&h.Type==5126,"Invalid SH accessor.");present++;}Require(present==0||(previous&&present==2*d+1),"Incomplete SH degree.");previous=present>0;if(previous)maxDegree=Math.Max(maxDegree,d);}
            for(int i=0;i<part.Count;i++,index++){if((index+1)*limit/total==index*limit/total)continue;var sigma=XYZ(scale.Get(i));float alpha=opacity.Get(i).X;Require(sigma.X>=0&&sigma.Y>=0&&sigma.Z>=0&&alpha>=0&&alpha<=1,"Invalid scale or opacity.");var c=XYZ(sh.Get(i))*.2820947917738781f+new Vector3(.5f);splats.Add(Gaussian.Create(XYZ(pos.Get(i)),Vector3.Max(sigma,new Vector3(1e-12f)),Q(rot.Get(i)),new(c,alpha)));ids.Add(part.Node);}
        }
        var clips=new List<GltfClip>();foreach(var a in Arr(root,"animations")){var tracks=new List<GltfTrack>();var samplers=Arr(a,"samplers");var used=new HashSet<(int,string)>();foreach(var c in Arr(a,"channels")){
            var target=c.GetProperty("target");int node=Int(target,"node",-1);Require((uint)node<(uint)nodes.Length,"Invalid animation target.");if(!active[node])continue;string p=Str(target,"path");Unsupported(p!="translation"&&p!="rotation"&&p!="scale","Only standard TRS animation is supported.");Require(nodes[node].Matrix==null&&used.Add((node,p)),"Invalid animation channel.");int si=Int(c,"sampler",-1);Require((uint)si<(uint)samplers.Length,"Invalid animation sampler.");var sam=samplers[si];string mode=Str(sam,"interpolation","LINEAR");Unsupported(mode!="LINEAR"&&mode!="STEP"&&mode!="CUBICSPLINE","Unsupported interpolation.");
            var t=Read(Int(sam,"input",-1),"SCALAR");var v=Read(Int(sam,"output",-1),p=="rotation"?"VEC4":"VEC3");int stride=mode=="CUBICSPLINE"?3:1;Require(t.Type==5126&&v.Type==5126&&v.Count==(long)t.Count*stride&&t.Count<=1_000_000,"Invalid animation accessor.");var times=new float[t.Count];var values=new Vector4[v.Count];for(int i=0;i<times.Length;i++){times[i]=t.Get(i).X;Require(times[i]>=0&&(i==0||times[i]>times[i-1]),"Animation times must increase.");}for(int i=0;i<values.Length;i++){values[i]=v.Get(i);if(p=="rotation"&&(stride==1||i%3==1))_ = Q(values[i]);}tracks.Add(new(node,p,mode,times,values));
        }if(tracks.Count>0)clips.Add(new(Str(a,"name",$"Animation {clips.Count}"),tracks.ToArray()));}
        var result=new GltfScene(new GaussianModel(splats.ToArray(),(int)total),ids.ToArray(),nodes,clips.ToArray(),colorSpace!,maxDegree);_ = result.CreatePlayer();return result;
    }
    readonly record struct Access(byte[] Data,int Offset,int Stride,int Count,int Components,int Type,bool Normalized){
        float ReadOne(int off){var s=Data.AsSpan(off);return Type switch{5126=>BitConverter.Int32BitsToSingle(BinaryPrimitives.ReadInt32LittleEndian(s)),5120=>Normalized?Math.Max(-1,(sbyte)s[0]/127f):(sbyte)s[0],5121=>Normalized?s[0]/255f:s[0],5122=>Normalized?Math.Max(-1,BinaryPrimitives.ReadInt16LittleEndian(s)/32767f):BinaryPrimitives.ReadInt16LittleEndian(s),5123=>Normalized?BinaryPrimitives.ReadUInt16LittleEndian(s)/65535f:BinaryPrimitives.ReadUInt16LittleEndian(s),5125=>BinaryPrimitives.ReadUInt32LittleEndian(s),_=>throw new NotSupportedException()};}
        public Vector4 Get(int i){int n=Type is 5120 or 5121?1:Type is 5122 or 5123?2:4;int off=checked(Offset+i*Stride);var v=new Vector4(ReadOne(off),Components>=2?ReadOne(off+n):0,Components>=3?ReadOne(off+2*n):0,Components>=4?ReadOne(off+3*n):0);Require(float.IsFinite(v.X)&&float.IsFinite(v.Y)&&float.IsFinite(v.Z)&&float.IsFinite(v.W),"Nonfinite accessor value.");return v;}
    }
}
