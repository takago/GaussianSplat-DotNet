using System.Globalization;
using System.Numerics;
using System.Text;
namespace GaussianSplat.Core;

public static class GaussianLoader
{
    public static GaussianModel ReadSpz(Stream stream, int maxSplats = 100_000,
        GaussianSampling sampling = GaussianSampling.Uniform, CancellationToken cancellationToken = default,
        bool requireFull = false, SpzCoordinates coordinates = SpzCoordinates.Rdf)
        => SpzLoader.Read(stream, maxSplats, sampling, cancellationToken, requireFull, coordinates);

    const float SH0 = .28209479177387814f;
    private record Property(string Type, string Name);
    private static float Sigmoid(float x) => x >= 0 ? 1/(1+MathF.Exp(-x)) : MathF.Exp(x)/(1+MathF.Exp(x));
    private static float Scale(float x) => MathF.Exp(Math.Clamp(x,-30,20));
    private static int Limit(int n,int max) => max > 0 ? Math.Min(n,max) : throw new ArgumentOutOfRangeException(nameof(max));
    // Evenly spaced deterministic sampling, not an opacity-aware LOD.
    private static bool Keep(int i,int n,int k) => (long)(i+1)*k/n != (long)i*k/n;
    private static string Line(Stream s) {
        var bytes = new List<byte>(128);
        while(true) {
            int c=s.ReadByte();
            if(c<0) { if(bytes.Count==0) throw new EndOfStreamException(); break; }
            if(c==10) break;
            if(c!=13) bytes.Add((byte)c);
            if(bytes.Count>1_048_576) throw new InvalidDataException("PLY line too long.");
        }
        return Encoding.ASCII.GetString(bytes.ToArray());
    }
    private static string[] Tokens(string s) => s.Split((char[]?)null,StringSplitOptions.RemoveEmptyEntries);
    private static int Size(string t) => t switch {
        "char" or "int8" or "uchar" or "uint8" => 1,
        "short" or "int16" or "ushort" or "uint16" => 2,
        "int" or "int32" or "uint" or "uint32" or "float" or "float32" => 4,
        "double" or "float64" => 8,
        _=>throw new NotSupportedException($"PLY scalar type {t}")};
    private static float ReadScalar(BinaryReader r,string t) => t switch {
        "char" or "int8"=>r.ReadSByte(), "uchar" or "uint8"=>r.ReadByte(),
        "short" or "int16"=>r.ReadInt16(), "ushort" or "uint16"=>r.ReadUInt16(),
        "int" or "int32"=>r.ReadInt32(), "uint" or "uint32"=>r.ReadUInt32(),
        "float" or "float32"=>r.ReadSingle(), "double" or "float64"=>(float)r.ReadDouble(),
        _=>throw new NotSupportedException(t)};
    public static GaussianModel ReadPly(Stream s,int maxSplats=100_000,GaussianSampling sampling=GaussianSampling.Uniform)
        =>ReadPly(s,maxSplats,sampling,default,false);
    public static GaussianModel ReadPly(Stream s,int maxSplats,GaussianSampling sampling,CancellationToken cancellationToken,bool requireFull)
    {
        if(Line(s).Trim()!="ply") throw new InvalidDataException("Not a PLY file.");
        bool binary=false, format=false, inVertex=false, seenVertex=false; int count=0;
        var properties=new List<Property>();
        for(int line=0;;line++) {
            if(line>10000) throw new InvalidDataException("PLY header too long.");
            var t=Tokens(Line(s)); if(t.Length==0) continue;
            if(t[0]=="end_header") break;
            if(t[0]=="format") {
                if(t.Length!=3 || t[2]!="1.0") throw new NotSupportedException("PLY 1.0 required.");
                binary=t[1]=="binary_little_endian";
                if(!binary && t[1]!="ascii") throw new NotSupportedException("Only little-endian and ASCII PLY.");
                format=true;
            } else if(t[0]=="element") {
                if(t.Length!=3 || !int.TryParse(t[2],NumberStyles.None,CultureInfo.InvariantCulture,out int n)) throw new InvalidDataException("Bad element count.");
                inVertex=t[1]=="vertex";
                if(inVertex) { if(seenVertex) throw new InvalidDataException("Duplicate vertex element."); seenVertex=true; count=n; }
                else if(!seenVertex && n!=0) throw new NotSupportedException("Nonempty element before vertex is not supported.");
            } else if(t[0]=="property" && inVertex) {
                if(t.Length!=3) throw new NotSupportedException("Vertex list properties not supported.");
                _=Size(t[1]); properties.Add(new(t[1],t[2]));
            }
        }
        if(!format || count<=0) throw new InvalidDataException("Missing PLY format or vertices.");
        string[] required={"x","y","z","f_dc_0","f_dc_1","f_dc_2","opacity","scale_0","scale_1","scale_2","rot_0","rot_1","rot_2","rot_3"};
        var map=required.Select(name=>properties.FindIndex(p=>p.Name==name)).ToArray();
        if(map.Any(i=>i<0)) throw new NotSupportedException("Not original 3DGS PLY. Missing: "+string.Join(", ",required.Where((_,i)=>map[i]<0)));
        if(requireFull&&count>maxSplats)throw new InvalidDataException("PLY exceeds dynamic source limit.");
        int limit=Limit(count,maxSplats), stride=properties.Sum(p=>Size(p.Type));
        if(binary && s.CanSeek && (long)count*stride>s.Length-s.Position) throw new EndOfStreamException("Truncated PLY vertices.");
        var result=new GaussianSelection(limit,sampling,count>limit); var values=new float[properties.Count];
        using var br=new BinaryReader(s,Encoding.ASCII,true);
        for(int i=0;i<count;i++) {
            if((i&4095)==0)cancellationToken.ThrowIfCancellationRequested();
            bool keep=sampling switch { GaussianSampling.Opacity or GaussianSampling.Importance=>true, GaussianSampling.Prefix=>i<limit, _=>Keep(i,count,limit) };
            if(binary) {
                if(!keep && s.CanSeek) { s.Seek(stride,SeekOrigin.Current); continue; }
                for(int j=0;j<values.Length;j++) values[j]=ReadScalar(br,properties[j].Type);
            } else {
                var t=Tokens(Line(s)); if(t.Length!=properties.Count) throw new InvalidDataException($"Wrong PLY vertex property count at {i}.");
                if(!keep) continue;
                for(int j=0;j<values.Length;j++) values[j]=float.Parse(t[j],NumberStyles.Float,CultureInfo.InvariantCulture);
            }
            if(!keep) continue;
            float V(int j)=>values[map[j]];
            for(int j=0;j<required.Length;j++) if(!float.IsFinite(V(j))) throw new InvalidDataException($"Non-finite PLY vertex {i}.");
            var rgba=new Vector4(.5f+SH0*V(3),.5f+SH0*V(4),.5f+SH0*V(5),Sigmoid(V(6)));
            if(rgba.W<1f/255) continue;
            result.Add(i,Gaussian.Create(new(V(0),V(1),V(2)),new(Scale(V(7)),Scale(V(8)),Scale(V(9))),new(V(11),V(12),V(13),V(10)),rgba));
        }
        return new(result.Finish(),count);
    }
    // antimatter15-style .splat: float xyz, float linear scales, uint8 RGBA, uint8 WXYZ quaternion.
    public static GaussianModel ReadSplat(Stream s,int maxSplats=100_000,GaussianSampling sampling=GaussianSampling.Uniform)
        =>ReadSplat(s,maxSplats,sampling,default,false);
    public static GaussianModel ReadSplat(Stream s,int maxSplats,GaussianSampling sampling,CancellationToken cancellationToken,bool requireFull)
    {
        if(!s.CanSeek || (s.Length-s.Position)%32!=0) throw new InvalidDataException("Expected seekable 32-byte-record .splat.");
        int count=checked((int)((s.Length-s.Position)/32)); if(count==0) throw new InvalidDataException("Empty .splat.");
        if(requireFull&&count>maxSplats)throw new InvalidDataException("SPLAT exceeds dynamic source limit.");
        int limit=Limit(count,maxSplats); var result=new GaussianSelection(limit,sampling,count>limit);
        using var r=new BinaryReader(s,Encoding.ASCII,true);
        for(int i=0;i<count;i++) {
            if((i&4095)==0)cancellationToken.ThrowIfCancellationRequested();
            if(sampling is not (GaussianSampling.Opacity or GaussianSampling.Importance) && !(sampling==GaussianSampling.Prefix?i<limit:Keep(i,count,limit))) { s.Seek(32,SeekOrigin.Current); continue; }
            var p=new Vector3(r.ReadSingle(),r.ReadSingle(),r.ReadSingle());
            var sigma=new Vector3(r.ReadSingle(),r.ReadSingle(),r.ReadSingle());
            var c=new Vector4(r.ReadByte()/255f,r.ReadByte()/255f,r.ReadByte()/255f,r.ReadByte()/255f);
            float w=(r.ReadByte()-128)/128f,x=(r.ReadByte()-128)/128f,y=(r.ReadByte()-128)/128f,z=(r.ReadByte()-128)/128f;
            if(c.W<1f/255) continue;
            result.Add(i,Gaussian.Create(p,sigma,new(x,y,z,w),c));
        }
        return new(result.Finish(),count);
    }
}
