using System.Numerics;

namespace GaussianSplat.Core;

// World-space head pose; time is monotonic seconds, independent of XR runtime.
public readonly record struct HeadPoseSample(double Time, Vector3 Position, Quaternion Rotation);
public readonly record struct HeadForecast(HeadPoseSample Origin, HeadPoseSample Predicted,
    float LinearSpeed, float AngularSpeedDegrees, double HorizonSeconds);

/// <summary>Diagnostic-only constant-velocity predictor. No XR or selection dependencies.</summary>
public sealed class ViewMotionEstimator
{
    private const float Deg = 180f / MathF.PI;
    private HeadPoseSample last;
    private bool hasLast, ready;
    private Vector3 velocity, angular;
    private Vector3 previousRawAngular;
    private bool hasRawAngular;
    public float AngularConfidence {get;private set;}
    public float AngularAccelerationDegrees {get;private set;}
    public float DirectionAgreement {get;private set;}
    public float StableSeconds {get;private set;}
    public int Epoch { get; private set; }
    public void Reset() {
        hasLast=false;ready=false;velocity=angular=Vector3.Zero;Epoch++;
        hasRawAngular=false;previousRawAngular=Vector3.Zero;
        AngularConfidence=AngularAccelerationDegrees=DirectionAgreement=StableSeconds=0;
    }
    private static bool Finite(Vector3 v)=>float.IsFinite(v.X)&&float.IsFinite(v.Y)&&float.IsFinite(v.Z);
    private static bool Finite(Quaternion q)=>float.IsFinite(q.X)&&float.IsFinite(q.Y)&&float.IsFinite(q.Z)&&float.IsFinite(q.W);
    // q and -q represent the same orientation. Shortest world-space rotation vector.
    private static Vector3 RotationVector(Quaternion from,Quaternion to) {
        var d=Quaternion.Normalize(to*Quaternion.Conjugate(from));
        if(d.W<0)d=new(-d.X,-d.Y,-d.Z,-d.W);
        var v=new Vector3(d.X,d.Y,d.Z);float n=v.Length();
        return n<1e-7f?2*v:v*(2*MathF.Atan2(n,Math.Clamp(d.W,0f,1f))/n);
    }
    public static float AngleDegrees(Quaternion a,Quaternion b)=>RotationVector(a,b).Length()*Deg;
    public bool Observe(SelectionView view,double seconds,out HeadPoseSample pose) {
        pose=default;
        if(!Matrix4x4.Invert(view.View,out var world)||!Matrix4x4.Decompose(world,out var scale,out var q,out var p)||
            Vector3.DistanceSquared(scale,Vector3.One)>1e-4f){Reset();return false;}
        pose=new(seconds,p,q);
        return Observe(pose);
    }
    public bool Observe(HeadPoseSample pose) {
        if(!double.IsFinite(pose.Time)||!Finite(pose.Position)||!Finite(pose.Rotation)||
            !float.IsFinite(pose.Rotation.LengthSquared())||pose.Rotation.LengthSquared()<1e-8f){Reset();return false;}
        pose=pose with {Rotation=Quaternion.Normalize(pose.Rotation)};
        if(!hasLast){last=pose;hasLast=true;return true;}
        double dt=pose.Time-last.Time;
        if(dt<=0||dt>.15){Reset();last=pose;hasLast=true;return true;}
        var shift=pose.Position-last.Position;
        var turn=RotationVector(last.Rotation,pose.Rotation);
        var v=shift/(float)dt;var w=turn/(float)dt;
        // A long gap, nonfinite velocity or tracking jump is not physical motion.
        if(!Finite(v)||!Finite(w)||shift.Length()>.30f||v.Length()>5f||w.Length()*Deg>720f){
            Reset();last=pose;hasLast=true;return true;
        }
        float blend=1-MathF.Exp(-(float)dt/.08f);
        velocity=Filter(velocity,v,blend,.02f,ready);
        ObserveAngularConfidence(w,(float)dt);
        angular=Filter(angular,w,blend,5f/Deg,ready);
        last=pose;ready=true;return true;
    }
    // Causal diagnostics: compare consecutive raw world-space angular velocities.
    // Confidence recovers gradually after a stop/reversal; no future samples are used.
    private void ObserveAngularConfidence(Vector3 raw,float dt) {
        float speed=raw.Length(), previous=previousRawAngular.Length();
        float blend=1-MathF.Exp(-dt/.10f);
        if(hasRawAngular) {
            float accel=(raw-previousRawAngular).Length()*Deg/dt;
            AngularAccelerationDegrees+=blend*(accel-AngularAccelerationDegrees);
        }
        if(!hasRawAngular||speed<5f/Deg||previous<5f/Deg) {
            StableSeconds=AngularConfidence=DirectionAgreement=0;
        } else {
            float cosine=Math.Clamp(Vector3.Dot(raw,previousRawAngular)/(speed*previous),-1f,1f);
            float ratio=Math.Min(speed,previous)/Math.Max(speed,previous);
            DirectionAgreement=cosine;
            if(cosine<.75f||ratio<.50f) StableSeconds=0;
            else StableSeconds=Math.Min(.50f,StableSeconds+dt);
            float consistency=Math.Clamp((cosine-.30f)/.70f,0,1)*ratio;
            float confidence=consistency*Math.Clamp(StableSeconds/.12f,0,1);
            // Drop confidence immediately on uncertainty, rise smoothly.
            AngularConfidence=confidence<AngularConfidence?confidence:
                AngularConfidence+blend*(confidence-AngularConfidence);
        }
        previousRawAngular=raw;hasRawAngular=true;
    }
    public bool TryConfidencePredict(double horizonSeconds,double observedLatencySeconds,
        out HeadForecast confidence,out HeadForecast adaptive) {
        confidence=adaptive=default;
        if(!TryPredict(horizonSeconds,out var baseline)||!double.IsFinite(observedLatencySeconds))return false;
        // Keep dev2 translation unchanged; compare rotation policies independently.
        float gain=AngularConfidence;
        confidence=baseline with {Predicted=baseline.Predicted with {
            Rotation=Quaternion.Normalize(Quaternion.Slerp(baseline.Origin.Rotation,baseline.Predicted.Rotation,gain))}};
        // Only stable motion may extend beyond the legacy 300 ms cap.
        double t=Math.Clamp(observedLatencySeconds,.05,.50);
        t=baseline.HorizonSeconds+gain*(t-baseline.HorizonSeconds);
        var turn=Limit(angular*(float)t*gain,25f/Deg);
        float angle=turn.Length();
        var delta=angle>1e-7f?Quaternion.CreateFromAxisAngle(turn/angle,angle):Quaternion.Identity;
        adaptive=baseline with {HorizonSeconds=t,Predicted=baseline.Predicted with {
            Time=baseline.Origin.Time+t,Rotation=Quaternion.Normalize(delta*baseline.Origin.Rotation)}};
        return true;
    }
    private static Vector3 Filter(Vector3 old,Vector3 raw,float blend,float dead,bool initialized) {
        if(raw.Length()<dead)return Vector3.Zero; // stop immediately, rather than coast
        if(!initialized||Vector3.Dot(old,raw)<=0)return raw; // reversal / start
        return Vector3.Lerp(old,raw,blend);
    }
    private static Vector3 Limit(Vector3 v,float max) {float n=v.Length();return n>max?v*(max/n):v;}
    public bool TryPredict(double horizonSeconds,out HeadForecast forecast) {
        forecast=default;
        if(!ready||!double.IsFinite(horizonSeconds)||horizonSeconds<=0)return false;
        double t=Math.Clamp(horizonSeconds,.05,.30);
        var shift=Limit(velocity*(float)t,.15f);var turn=Limit(angular*(float)t,25f/Deg);
        float angle=turn.Length();
        var delta=angle>1e-7f?Quaternion.CreateFromAxisAngle(turn/angle,angle):Quaternion.Identity;
        var predicted=new HeadPoseSample(last.Time+t,last.Position+shift,Quaternion.Normalize(delta*last.Rotation));
        forecast=new(last,predicted,velocity.Length(),angular.Length()*Deg,t);return true;
    }
}
