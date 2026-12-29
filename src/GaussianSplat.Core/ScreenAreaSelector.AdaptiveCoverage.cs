namespace GaussianSplat.Core;

/// <summary>Experimental alpha-deficit proxy, not measured image error. Smaller is better.</summary>
public readonly record struct AdaptiveCoverageReport(string Decision,double BaselineDeficit,double SelectedDeficit,int Evaluations);

public static partial class ScreenAreaSelector
{
    // Full view 64x40; only central half of each axis (32x20) is sampled.
    // Approximate subpixel averaging by adding a small isotropic covariance in
    // grid coordinates, preserving untruncated Gaussian integral. No extra
    // projection of the full source, no GPU readback, no reference image.
    private static double CentralAlphaDeficit(ReadOnlySpan<Gaussian> splats,ReadOnlySpan<int> ids,
        ReferenceCamera camera,double radius,CancellationToken token) {
        const int nx=64,ny=40,left=16,top=10,w=32,h=20;
        const double desiredAlpha=.85;
        var transmittance=new double[w*h];Array.Fill(transmittance,1.0);
        double sx=(double)nx/camera.Width,sy=(double)ny/camera.Height;
        int saturated=0;
        for(int i=0;i<ids.Length;i++) {
            if((i&1023)==0)token.ThrowIfCancellationRequested();
            ref readonly var g=ref splats[ids[i]];
            double x=(double)g.Center.X-camera.Position.X,y=(double)g.Center.Y-camera.Position.Y,z=(double)g.Center.Z-camera.Position.Z;
            double depth=x*camera.Forward.X+y*camera.Forward.Y+z*camera.Forward.Z;
            if(!(depth>0))continue;
            double rx=(x*camera.Right.X+y*camera.Right.Y+z*camera.Right.Z)/depth;
            double ry=(x*camera.Down.X+y*camera.Down.Y+z*camera.Down.Z)/depth;
            double cx=.5*nx+camera.Fx*rx*sx,cy=.5*ny+camera.Fy*ry*sy;
            ProjectJacobian(g,camera,rx,ry,camera.Fx/depth,camera.Fy/depth,out double xx,out double yy,out double xy);
            xx*=sx*sx;yy*=sy*sy;xy*=sx*sy;
            double det=xx*yy-xy*xy;
            if(!(det>0)||!double.IsFinite(det))continue;
            // Grid-cell footprint variance. A small smoothing kernel avoids
            // missing all sub-grid splats between sample centers.
            xx+=.25;yy+=.25;
            double smoothDet=xx*yy-xy*xy;
            if(!(smoothDet>0)||!double.IsFinite(smoothDet))continue;
            double opacity=Math.Min(.99,g.Rgba.W*Math.Sqrt(det/smoothDet));
            double ex=radius*Math.Sqrt(xx),ey=radius*Math.Sqrt(yy);
            if(cx+ex<left+.5||cx-ex>left+w-.5||cy+ey<top+.5||cy-ey>top+h-.5)continue;
            int x0=(int)Math.Clamp(Math.Ceiling(cx-ex-.5),left,left+w-1),x1=(int)Math.Clamp(Math.Floor(cx+ex-.5),left,left+w-1);
            int y0=(int)Math.Clamp(Math.Ceiling(cy-ey-.5),top,top+h-1),y1=(int)Math.Clamp(Math.Floor(cy+ey-.5),top,top+h-1);
            for(int iy=y0;iy<=y1;iy++)for(int ix=x0;ix<=x1;ix++) {
                int at=(iy-top)*w+ix-left;double old=transmittance[at];
                // Below 0.15 transmission the cell already meets our criterion;
                // further blending cannot change this deficit metric.
                if(old<=1-desiredAlpha)continue;
                double dx=ix+.5-cx,dy=iy+.5-cy;
                double q=(yy*dx*dx-2*xy*dx*dy+xx*dy*dy)/smoothDet;
                if(q>radius*radius)continue;
                double alpha=opacity*Math.Exp(-.5*Math.Max(0,q));
                double next=old*(1-alpha);transmittance[at]=next;
                if(next<=1-desiredAlpha)saturated++;
            }
            if(saturated==transmittance.Length)return 0;
        }
        double deficit=0;
        foreach(double tr in transmittance)deficit+=Math.Max(0,tr-(1-desiredAlpha));
        return deficit/transmittance.Length;
    }

    private static int[] SelectAdaptiveRoundedRect(ReadOnlySpan<TileCandidate> candidates,int[] counts,
        int sourceCount,int target,bool dedicated,CancellationToken token,ReadOnlySpan<Gaussian> splats,
        ReferenceCamera camera,double radius,out AdaptiveCoverageReport report) {
        // Preserve the exact dev11/12 Weight2 IDs whenever its center is adequate
        // or when narrowing does not measurably improve this proxy. Wider wins ties.
        const double acceptable=.08,minGain=.04,relativeGain=.20;
        var baseline=SelectQuotaFast(candidates,counts,sourceCount,target,32,20,2,75,dedicated,token);
        double original=CentralAlphaDeficit(splats,baseline,camera,radius,token);
        report=new("Weight2",original,original,1);
        if(original<=acceptable)return baseline;
        var wider=AllocateRoundedRect(candidates,counts,sourceCount,target,32,20,2,dedicated,token,extraShells:2);
        double wide=CentralAlphaDeficit(splats,wider,camera,radius,token);
        bool Improves(double before,double after)=>before-after>=Math.Max(minGain,before*relativeGain);
        int[] best=baseline;double bestDeficit=original;string decision="Weight2";
        if(Improves(original,wide)){best=wider;bestDeficit=wide;decision="RoundedWide";}
        report=new(decision,original,bestDeficit,2);
        if(bestDeficit<=acceptable)return best;
        var narrow=AllocateRoundedRect(candidates,counts,sourceCount,target,32,20,2,dedicated,token);
        // When both shells include the full screen there is no third map to compute.
        if(narrow.AsSpan().SequenceEqual(wider))return best;
        double tight=CentralAlphaDeficit(splats,narrow,camera,radius,token);
        if(Improves(bestDeficit,tight)){best=narrow;bestDeficit=tight;decision="RoundedTight";}
        report=new(decision,original,bestDeficit,3);
        return best;
    }
}
