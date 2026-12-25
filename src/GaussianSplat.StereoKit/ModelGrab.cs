using StereoKit;
using GaussianSplat.Core;
using System.Numerics;

namespace GaussianSplat.StereoKit;

// Capture on a fresh pinch inside the model's approximate bounds. Keep capture
// until release/tracking loss, even when the fingers move outside the bounds.
public sealed class ModelGrab
{
    int held;
    GrabMath.Transform start;
    Vector3 leftStart,rightStart;
    Quaternion palmStart;
    Vector3 min=new(-.4f),max=new(.4f);
    public string Status => held switch {1=>"Left hand",2=>"Right hand",3=>"Two hands",_=>"Ready"};
    public void Reset()=>held=0;
    public void SetBounds(Vector3 lo,Vector3 hi) { min=lo;max=hi;Reset(); }

    bool Hit(Hand hand,Pose pose,Quat adjustment,float scale)
    {
        var q=(Quaternion)(pose.orientation*adjustment);
        var p=Vector3.Transform((Vector3)(hand.pinchPt-pose.position),Quaternion.Inverse(q))/scale;
        // 8cm world-space tolerance; bounds are intentionally not a per-splat collider.
        var margin=new Vector3(.08f/scale);
        var lo=min-margin;var hi=max+margin;
        return p.X>=lo.X&&p.X<=hi.X&&p.Y>=lo.Y&&p.Y<=hi.Y&&p.Z>=lo.Z&&p.Z<=hi.Z;
    }

    public void Step(ref Pose pose,ref float scale,Quat adjustment)
    {
        var left=Input.Hand(Handed.Left);var right=Input.Hand(Handed.Right);
        bool l=left.IsTracked&&left.IsPinched, r=right.IsTracked&&right.IsPinched;
        int next=held & ((l?1:0)|(r?2:0));
        if(l&&left.IsJustPinched&&!UI.IsInteracting(Handed.Left)&&Hit(left,pose,adjustment,scale))next|=1;
        if(r&&right.IsJustPinched&&!UI.IsInteracting(Handed.Right)&&Hit(right,pose,adjustment,scale))next|=2;
        // Avoid singular two-hand transforms when fingertips are nearly touching.
        if(next==3&&(left.pinchPt-right.pinchPt).Length<.04f&&held!=3)
            next=held==2?2:1;
        if(next!=held) {
            held=next;
            if(held==0)return;
            // Rebase at every transition (one -> two -> one): no pose/scale jump.
            start=new((Vector3)pose.position,(Quaternion)pose.orientation,scale);
            leftStart=left.pinchPt;rightStart=right.pinchPt;
            palmStart=(Quaternion)(held==2?right.palm.orientation:left.palm.orientation);
            return;
        }
        if(held==0)return;
        GrabMath.Transform result;
        if(held==3) {
            if((left.pinchPt-right.pinchPt).Length<.04f)return;
            result=GrabMath.Two(start,leftStart,rightStart,left.pinchPt,right.pinchPt);
        } else {
            var hand=held==1?left:right;
            result=GrabMath.One(start,held==1?leftStart:rightStart,palmStart,hand.pinchPt,hand.palm.orientation);
        }
        pose=new Pose(result.Position,result.Rotation);scale=result.Scale;
    }
}
