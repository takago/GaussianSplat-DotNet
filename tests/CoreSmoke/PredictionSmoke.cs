using System.Numerics;
using System.Text;
using GaussianSplat.Core;

internal static class PredictionSmoke
{
    public static void Run()
    {
        static void Check(bool ok,string name) { if(!ok) throw new Exception("FAIL: "+name); Console.WriteLine("PASS: "+name); }
        // v0.1.7-dev2: deterministic head-motion tests; no StereoKit / XR required.
        {
            var estimator=new ViewMotionEstimator();
            HeadPoseSample Pose(double t,float yaw,float x=0)=>new(t,new Vector3(x,0,0),Quaternion.CreateFromAxisAngle(Vector3.UnitY,yaw*MathF.PI/180));
            Check(estimator.Observe(Pose(0,0))&&!estimator.TryPredict(.25,out _),"prediction warmup");
            Check(estimator.Observe(Pose(.02,2,.002f))&&estimator.TryPredict(.20,out _),"prediction constant motion available");
            estimator.TryPredict(.20,out var pred);
            Check(ViewMotionEstimator.AngleDegrees(pred.Predicted.Rotation,Pose(.22,22).Rotation)<.02f&&
                Math.Abs(pred.Predicted.Position.X-.022f)<1e-5f,"prediction constant yaw and translation");
            Check(ViewMotionEstimator.AngleDegrees(pred.Origin.Rotation,Pose(.22,22).Rotation)>19.9f,"prediction baseline error");
            estimator.Observe(Pose(.04,2,.002f));estimator.TryPredict(.2,out pred);
            Check(pred.AngularSpeedDegrees==0&&pred.LinearSpeed==0,"prediction immediate stop");
            estimator.Observe(Pose(.06,0,0));estimator.TryPredict(.2,out pred);
            Check(ViewMotionEstimator.AngleDegrees(pred.Predicted.Rotation,Pose(.26,-20).Rotation)<.02f,"prediction reversal");
            estimator.TryPredict(1,out pred);
            Check(Math.Abs(pred.HorizonSeconds-.30)<1e-9&&ViewMotionEstimator.AngleDegrees(pred.Origin.Rotation,pred.Predicted.Rotation)<=25.01f,"prediction horizon and angle clamp");
            int epoch=estimator.Epoch;estimator.Observe(Pose(.5,0));
            Check(estimator.Epoch>epoch&&!estimator.TryPredict(.2,out _),"prediction tracking gap reset");
            estimator.Observe(Pose(.52,0));estimator.TryPredict(.2,out pred);
            var sign=Pose(.54,0);sign=sign with {Rotation=new Quaternion(0,0,0,-1)};estimator.Observe(sign);estimator.TryPredict(.2,out pred);
            Check(pred.AngularSpeedDegrees<.001f,"prediction quaternion sign invariance");
            epoch=estimator.Epoch;estimator.Observe(Pose(.56,90));
            Check(estimator.Epoch>epoch&&!estimator.TryPredict(.2,out _),"prediction discontinuous rotation reset");
            estimator.Reset();var initial=Quaternion.CreateFromYawPitchRoll(.5f,.3f,.2f);
            var next=Quaternion.CreateFromAxisAngle(Vector3.UnitX,.02f)*initial;
            estimator.Observe(new HeadPoseSample(0,Vector3.Zero,initial));estimator.Observe(new HeadPoseSample(.02,Vector3.Zero,next));estimator.TryPredict(.2,out pred);
            var expected=Quaternion.CreateFromAxisAngle(Vector3.UnitX,.22f)*initial;
            Check(ViewMotionEstimator.AngleDegrees(expected,pred.Predicted.Rotation)<.02f,"prediction world-axis rotation with nonidentity initial pose");
            estimator.Reset();var matrix=Matrix4x4.CreateFromQuaternion(initial)*Matrix4x4.CreateTranslation(1,2,3);Matrix4x4.Invert(matrix,out var viewMatrix);
            Check(estimator.Observe(new SelectionView(viewMatrix,90,100,100),0,out var sample)&&
                Vector3.Distance(sample.Position,new Vector3(1,2,3))<1e-5f&&ViewMotionEstimator.AngleDegrees(initial,sample.Rotation)<.02f,"prediction world pose extracted from view");
            estimator.Reset();estimator.Observe(Pose(0,0));estimator.Observe(Pose(.02,0,.04f));estimator.TryPredict(.3,out pred);
            Check(Vector3.Distance(pred.Origin.Position,pred.Predicted.Position)<=.15001f,"prediction translation cap");
        }

        // v0.1.7-dev3: causal confidence, independent candidates, and instrumented ranking parity.
        {
            var estimator=new ViewMotionEstimator();
            HeadPoseSample Pose(double t,float yaw)=>new(t,Vector3.Zero,Quaternion.CreateFromAxisAngle(Vector3.UnitY,yaw*MathF.PI/180));
            for(int i=0;i<=30;i++) estimator.Observe(Pose(i*.02,i*1.2f));
            Check(estimator.AngularConfidence>.8f,"confidence rises for stable rotation");
            Check(estimator.TryConfidencePredict(.25,.45,out var c,out var a),"confidence and adaptive candidates available");
            estimator.TryPredict(.25,out var legacy);
            Check(a.HorizonSeconds>.30&&a.HorizonSeconds<=.50&&ViewMotionEstimator.AngleDegrees(a.Origin.Rotation,a.Predicted.Rotation)<=25.01f,"adaptive horizon bounded for stable rotation");
            Check(c.Predicted.Position==legacy.Predicted.Position&&a.Predicted.Position==legacy.Predicted.Position,"confidence leaves translation baseline unchanged");
            Check(ViewMotionEstimator.AngleDegrees(c.Origin.Rotation,c.Predicted.Rotation)<=ViewMotionEstimator.AngleDegrees(legacy.Origin.Rotation,legacy.Predicted.Rotation)+.001f,"confidence does not amplify legacy rotation");
            estimator.Observe(Pose(.62,36));
            Check(estimator.AngularConfidence==0,"confidence immediate stop");
            estimator.Observe(Pose(.64,34));
            Check(estimator.AngularConfidence==0,"confidence reversal warmup");
            estimator.TryConfidencePredict(.25,.45,out c,out a);
            Check(ViewMotionEstimator.AngleDegrees(c.Origin.Rotation,c.Predicted.Rotation)<.001f,"uncertain motion uses no rotation forecast");
            estimator.Observe(Pose(1,34));
            Check(!estimator.TryConfidencePredict(.25,.45,out _,out _)&&estimator.AngularConfidence==0,"confidence tracking gap reset");
        }
        {
            var gs=Enumerable.Range(0,1024).Select(i=>Gaussian.Create(new Vector3((i%32-16)*.02f,(i/32-16)*.02f,-3),new Vector3(.02f+(i%5)*.001f),Quaternion.Identity,Vector4.One)).ToArray();
            var src=DynamicGaussianSource.FromModel(new GaussianModel(gs));
            var view=new SelectionView(Matrix4x4.Identity,90,640,480);
            var camera=src.CameraFor(Matrix4x4.CreateTranslation(0,0,-3),view);
            foreach(var penalty in new[]{0f,1f}) {
                var q=new DynamicQuality(Budget:100,CostPenalty:penalty);
                var first=src.Select(camera,q);var prior=first.SourceIds;
                var expected=src.Select(camera,q,prior);var profile=new SelectionProfile();
                var measured=src.SelectProfiled(camera,q,profile,prior);
                Check(expected.EligibleCount==measured.EligibleCount&&expected.SourceIds.SequenceEqual(measured.SourceIds),"profiled selection exact ID parity");
                Check(profile.Visited==1024&&profile.ScoreSamples==4&&profile.Eligible==measured.EligibleCount&&profile.HeapInserted==measured.SourceIds.Length,"selection profile counters");
                Check(profile.HeapSamples<=profile.ScoreSamples&&profile.ScanMilliseconds>=0&&profile.ExportMilliseconds>=0,"selection profile timings valid");
            }
        }
    }
}
