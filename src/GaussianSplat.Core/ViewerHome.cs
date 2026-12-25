using System.Numerics;
using System.Text.Json;
using System.Security.Cryptography;
using System.Text;

namespace GaussianSplat.Core;

/// <summary>Placement relative to the horizontal head heading, independent of XR session origin.</summary>
public sealed record ViewerHome(float[] Position,float[] Rotation,float Scale,float Pitch,float Yaw,float Roll,bool Scene,string ModelStamp)
{
    public static string Stamp(string model,ModelNormalization fit) {
        var f=new FileInfo(model);return FormattableString.Invariant($"{f.Length}:{f.LastWriteTimeUtc.Ticks}:{fit.Center.X:R}:{fit.Center.Y:R}:{fit.Center.Z:R}:{fit.Span:R}:{fit.Size:R}:{fit.FlipY}");
    }
    public static string PathFor(string settings,string model,bool scene) => Path.Combine(Path.GetDirectoryName(Path.GetFullPath(settings))!,"homes",Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Path.GetFullPath(model))))+(scene?"-scene.json":"-object.json"));
    public static Quaternion Heading(Vector3 forward,Vector3 right) {
        forward.Y=0;if(forward.LengthSquared()<.01f){forward=Vector3.Cross(Vector3.UnitY,right);forward.Y=0;}
        if(forward.LengthSquared()<1e-8f)forward=-Vector3.UnitZ;
        forward=Vector3.Normalize(forward);
        return Quaternion.CreateFromAxisAngle(Vector3.UnitY,MathF.Atan2(-forward.X,-forward.Z));
    }
    public static ViewerHome Capture(Vector3 position,Quaternion rotation,float scale,float pitch,float yaw,float roll,bool scene,string stamp,Vector3 head,Quaternion heading) {
        var inv=Quaternion.Inverse(heading);var p=Vector3.Transform(position-head,inv);var q=Quaternion.Normalize(inv*rotation);
        return new([p.X,p.Y,p.Z],[q.X,q.Y,q.Z,q.W],scale,pitch,yaw,roll,scene,stamp);
    }
    public (Vector3 Position,Quaternion Rotation) Restore(Vector3 head,Quaternion heading) {
        Validate();return (head+Vector3.Transform(new Vector3(Position[0],Position[1],Position[2]),heading),Quaternion.Normalize(heading*new Quaternion(Rotation[0],Rotation[1],Rotation[2],Rotation[3])));
    }
    public void Validate(){if(Position is not {Length:3}||Rotation is not {Length:4}||Position.Any(x=>!float.IsFinite(x))||Rotation.Any(x=>!float.IsFinite(x))||MathF.Abs(Rotation.Sum(x=>x*x)-1)>.02f||!float.IsFinite(Scale)||Scale<=0||!float.IsFinite(Pitch)||!float.IsFinite(Yaw)||!float.IsFinite(Roll)||ModelStamp==null)throw new InvalidDataException("Invalid home placement.");}
    public void Save(string path){Validate();Directory.CreateDirectory(Path.GetDirectoryName(path)!);var tmp=path+"."+Guid.NewGuid().ToString("N")+".tmp";try{File.WriteAllText(tmp,JsonSerializer.Serialize(this));File.Move(tmp,path,true);}finally{if(File.Exists(tmp))File.Delete(tmp);}}
    public static ViewerHome Load(string path){if(new FileInfo(path).Length>65536)throw new InvalidDataException("Home file too large.");var v=JsonSerializer.Deserialize<ViewerHome>(File.ReadAllText(path))??throw new InvalidDataException("Empty home.");v.Validate();return v;}
}
