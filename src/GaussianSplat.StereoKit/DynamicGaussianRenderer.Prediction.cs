using GaussianSplat.Core;
using StereoKit;
using System.Diagnostics;
using System.Numerics;

namespace GaussianSplat.StereoKit;

public sealed partial class DynamicGaussianRenderer
{
    // The viewer installs a reporter for each model instance. Library callers opt in.
    public Action<string>? PredictionReporter {get;set;}
    // Keep the existing opt-in library reporter behavior; bundled viewers disable verbose pose comparisons by default.
    public bool DetailedPredictionDiagnostics {get;set;}=true;
    private readonly ViewMotionEstimator motion=new();
    private HeadPoseSample? latestPose;
    private bool prefetchAllowed=true,hasModelPose;
    private Matrix4x4 lastModelPose;
    private long modelStableSince;
    public void SetPrefetchAllowed(bool allowed) {
        if(prefetchAllowed==allowed)return;
        prefetchAllowed=allowed;
        if(quality.PrefetchEnabled)RefreshSelection();
    }
    private SelectionCamera? FutureCamera(Matrix4x4 model,SelectionView view) {
        if(!prefetchAllowed||!quality.Enabled||!quality.PrefetchEnabled||quality.PrefetchFraction<=0||quality.PredictionGain<=0||ids.Length==0||
            !hasModelPose||Stopwatch.GetElapsedTime(modelStableSince).TotalSeconds<.15||
            !motion.TryPredict(horizonSeconds,out var f))return null;
        float gain=quality.PredictionGain;
        var p=Vector3.Lerp(f.Origin.Position,f.Predicted.Position,gain);
        var q=Quaternion.Normalize(Quaternion.Slerp(f.Origin.Rotation,f.Predicted.Rotation,gain));
        if(Vector3.Distance(p,f.Origin.Position)<.015f&&ViewMotionEstimator.AngleDegrees(f.Origin.Rotation,q)<2f)return null;
        var world=Matrix4x4.CreateFromQuaternion(q)*Matrix4x4.CreateTranslation(p);
        if(!Matrix4x4.Invert(world,out var predictedView))return null;
        return source.CameraFor(model,view with {View=predictedView},selectionReference);
    }
    private double horizonSeconds=.25,observedLatencySeconds=.25;
    private long requestSequence;
    private sealed record PredictionTrial(long Id,int Epoch,HeadForecast? Forecast,
        HeadForecast? Confidence,HeadForecast? Adaptive,float Gain,float Accel,float Agreement,float StableSeconds);
    private void PredictionLog(FormattableString message) {
        // Diagnostic reporting must not interrupt rendering.
        try {PredictionReporter?.Invoke(message.ToString(System.Globalization.CultureInfo.InvariantCulture));} catch(Exception) {}
    }
    private void ObserveMotion(SelectionView view) {
        if(PredictionReporter==null&&(!quality.PrefetchEnabled||!prefetchAllowed))return;
        double seconds=Stopwatch.GetTimestamp()/(double)Stopwatch.Frequency;
        latestPose=motion.Observe(view,seconds,out var pose)?pose:null;
    }
    private PredictionTrial? StartPrediction() {
        if(PredictionReporter==null&&(!quality.PrefetchEnabled||!prefetchAllowed))return null;
        // A lightweight trial still tracks request IDs and updates the real prefetch horizon in EndPrediction.
        if(PredictionReporter==null||!DetailedPredictionDiagnostics)
            return new PredictionTrial(++requestSequence,motion.Epoch,null,null,null,0,0,0,0);
        bool hasForecast=motion.TryPredict(horizonSeconds,out var forecast);
        bool hasConfidence=motion.TryConfidencePredict(horizonSeconds,observedLatencySeconds,out var confidence,out var adaptive);
        var trial=new PredictionTrial(++requestSequence,motion.Epoch,hasForecast?forecast:null,
            hasConfidence?confidence:null,hasConfidence?adaptive:null,motion.AngularConfidence,motion.AngularAccelerationDegrees,motion.DirectionAgreement,motion.StableSeconds);
        if(trial.Forecast is {} f) {
            PredictionLog($"PredictionRequest request={trial.Id} valid=true horizon_ms={f.HorizonSeconds*1000:F1} speed_mps={f.LinearSpeed:F4} angular_dps={f.AngularSpeedDegrees:F2} offset_deg={ViewMotionEstimator.AngleDegrees(f.Origin.Rotation,f.Predicted.Rotation):F3} offset_m={Vector3.Distance(f.Origin.Position,f.Predicted.Position):F4} origin={PoseText(f.Origin)} forecast={PoseText(f.Predicted)} confidence={trial.Gain:F3} angular_accel_dps2={trial.Accel:F1} direction_cos={trial.Agreement:F3} stable_ms={trial.StableSeconds*1000:F1} latency_ema_ms={observedLatencySeconds*1000:F1} adaptive_horizon_ms={(trial.Adaptive?.HorizonSeconds??0)*1000:F1}");
        } else PredictionLog($"PredictionRequest request={trial.Id} valid=false horizon_ms={horizonSeconds*1000:F1}");
        return trial;
    }
    private static string PoseText(HeadPoseSample p)=>FormattableString.Invariant($"{p.Time:F6},{p.Position.X:F5},{p.Position.Y:F5},{p.Position.Z:F5},{p.Rotation.X:F7},{p.Rotation.Y:F7},{p.Rotation.Z:F7},{p.Rotation.W:F7}");
    private void EndPrediction(Request r,string outcome,double submitAge=-1) {
        if(r.Trial is not {} trial)return;
        // Compare predicted and original pose with the SAME actual Update sample.
        // The sample precedes Draw; neither this nor the submit age is display latency.
        if(submitAge>=0&&r.Version==version) {
            double measured=Math.Clamp(submitAge/1000,.05,.30);
            horizonSeconds=.8*horizonSeconds+.2*measured;
        }
        if(PredictionReporter==null||!DetailedPredictionDiagnostics)return;
        if(submitAge>=0&&r.Version==version&&trial.Epoch==motion.Epoch&&trial.Forecast is {} f&&latestPose is {} actual&&actual.Time>=f.Origin.Time) {
            double actualHorizon=(actual.Time-f.Origin.Time)*1000;
            observedLatencySeconds=.8*observedLatencySeconds+.2*Math.Clamp(actualHorizon/1000,.05,.50);
            float RotationError(float gain)=>ViewMotionEstimator.AngleDegrees(Quaternion.Slerp(f.Origin.Rotation,f.Predicted.Rotation,gain),actual.Rotation);
            float PositionError(float gain)=>Vector3.Distance(Vector3.Lerp(f.Origin.Position,f.Predicted.Position,gain),actual.Position);
            if(trial.Confidence is {} c&&trial.Adaptive is {} a)
                PredictionLog($"PredictionCompare request={trial.Id} outcome={outcome} valid=true confidence={trial.Gain:F3} angular_accel_dps2={trial.Accel:F1} direction_cos={trial.Agreement:F3} stable_ms={trial.StableSeconds*1000:F1} actual_sample_ms={actualHorizon:F1} horizon_ms={f.HorizonSeconds*1000:F1} adaptive_horizon_ms={a.HorizonSeconds*1000:F1} baseline_deg={RotationError(0):F3} gain50_deg={RotationError(.5f):F3} gain75_deg={RotationError(.75f):F3} gain100_deg={RotationError(1):F3} confidence_deg={ViewMotionEstimator.AngleDegrees(c.Predicted.Rotation,actual.Rotation):F3} adaptive_deg={ViewMotionEstimator.AngleDegrees(a.Predicted.Rotation,actual.Rotation):F3} baseline_m={PositionError(0):F5} gain50_m={PositionError(.5f):F5} gain75_m={PositionError(.75f):F5} gain100_m={PositionError(1):F5}");
            PredictionLog($"PredictionResult request={trial.Id} outcome={outcome} valid=true submit_age_ms={submitAge:F1} horizon_ms={f.HorizonSeconds*1000:F1} actual_sample_ms={actualHorizon:F1} horizon_error_ms={actualHorizon-f.HorizonSeconds*1000:F1} baseline_deg={ViewMotionEstimator.AngleDegrees(f.Origin.Rotation,actual.Rotation):F3} predicted_deg={ViewMotionEstimator.AngleDegrees(f.Predicted.Rotation,actual.Rotation):F3} baseline_m={Vector3.Distance(f.Origin.Position,actual.Position):F5} predicted_m={Vector3.Distance(f.Predicted.Position,actual.Position):F5} actual={PoseText(actual)} next_horizon_ms={horizonSeconds*1000:F1}");
        } else PredictionLog($"PredictionResult request={trial.Id} outcome={outcome} valid=false submit_age_ms={submitAge:F1} next_horizon_ms={horizonSeconds*1000:F1}");
    }
}
