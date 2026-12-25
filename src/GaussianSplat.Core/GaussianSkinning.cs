using System.Numerics;
namespace GaussianSplat.Core;

// Optional CPU skinning building block. Bindings are supplied by an external rig/exporter;
// matrices must already be inverse-bind * current bone pose (System.Numerics row-vector convention).
public readonly record struct SkinBinding(int B0,int B1,int B2,int B3,Vector4 Weights);
public static class GaussianSkinning {
    public static void Deform(ReadOnlySpan<Gaussian> rest,ReadOnlySpan<SkinBinding> bindings,ReadOnlySpan<Matrix4x4> skinMatrices,Span<Gaussian> output) {
        if(rest.Length!=bindings.Length||rest.Length!=output.Length) throw new ArgumentException("Skin binding count mismatch.");
        for(int i=0;i<rest.Length;i++) {
            var g=rest[i]; var b=bindings[i]; var w=b.Weights;
            float sum=w.X+w.Y+w.Z+w.W;
            if(!float.IsFinite(sum)||sum<=0||w.X<0||w.Y<0||w.Z<0||w.W<0) throw new ArgumentException("Invalid skin weights.");
            Vector3 p=default,x=default,y=default,z=default;
            Accumulate(g,skinMatrices,b.B0,w.X/sum,ref p,ref x,ref y,ref z);
            Accumulate(g,skinMatrices,b.B1,w.Y/sum,ref p,ref x,ref y,ref z);
            Accumulate(g,skinMatrices,b.B2,w.Z/sum,ref p,ref x,ref y,ref z);
            Accumulate(g,skinMatrices,b.B3,w.W/sum,ref p,ref x,ref y,ref z);
            output[i]=new(p,x,y,z,g.Rgba);
        }
    }
    private static void Accumulate(Gaussian g,ReadOnlySpan<Matrix4x4> m,int bone,float w,ref Vector3 p,ref Vector3 x,ref Vector3 y,ref Vector3 z) {
        if(w==0) return;
        if((uint)bone>=(uint)m.Length) throw new ArgumentOutOfRangeException(nameof(bone));
        var t=m[bone];
        p+=w*Vector3.Transform(g.Center,t); x+=w*Vector3.TransformNormal(g.AxisX,t); y+=w*Vector3.TransformNormal(g.AxisY,t); z+=w*Vector3.TransformNormal(g.AxisZ,t);
    }
}
