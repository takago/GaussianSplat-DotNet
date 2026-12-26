using System.Numerics;
using System.Text;
using GaussianSplat.Core;

static void Check(bool ok,string name) { if(!ok) throw new Exception("FAIL: "+name); Console.WriteLine("PASS: "+name); }
static bool Near(float a,float b)=>Math.Abs(a-b)<1e-5f;
string[] fields={"x","y","z","f_dc_0","f_dc_1","f_dc_2","opacity","scale_0","scale_1","scale_2","rot_0","rot_1","rot_2","rot_3","f_rest_0"};
string Header(string format)=>"ply\nformat "+format+" 1.0\nelement vertex 2\n"+string.Concat(fields.Select(x=>"property float "+x+"\n"))+"end_header\n";
float[] row1={0,0,-2,0,0,0,0,0,MathF.Log(2),MathF.Log(.5f),1,0,0,0,123};
float[] row2=(float[])row1.Clone(); row2[2]=-1;
using var bin=new MemoryStream(); using(var bw=new BinaryWriter(bin,Encoding.ASCII,true)) { bw.Write(Encoding.ASCII.GetBytes(Header("binary_little_endian"))); foreach(var row in new[]{row1,row2}) foreach(float x in row) bw.Write(x); }
bin.Position=0; var m=GaussianLoader.ReadPly(bin);
Check(m.Splats.Length==2 && m.SourceCount==2,"binary PLY");
Check(Near(m.Splats[0].AxisY.Length(),2) && Near(m.Splats[0].AxisZ.Length(),.5f),"log scale");
Check(Near(m.Splats[0].Rgba.X,.5f) && Near(m.Splats[0].Rgba.W,.5f),"SH0 and sigmoid");
bin.Position=0; Check(GaussianLoader.ReadPly(bin,1).Splats.Length==1,"sampling limit");
string ascii=Header("ascii")+string.Join('\n',new[]{row1,row2}.Select(row=>string.Join(' ',row.Select(x=>x.ToString(System.Globalization.CultureInfo.InvariantCulture)))))+"\n";
using var txt=new MemoryStream(Encoding.ASCII.GetBytes(ascii));
Check(GaussianLoader.ReadPly(txt).Splats[1].Center.Z==-1,"ASCII PLY");
var sorted=new DepthSorter(m.Splats).Sort(-Vector3.UnitZ);
Check(sorted.SequenceEqual(new[]{0,1}),"back-to-front order");
uint[] inds=new uint[12]; DepthSorter.FillIndices(sorted,inds);
Check(inds.SequenceEqual(new uint[]{0,1,2,0,2,3,4,5,6,4,6,7}),"quad indices");
Check(Near(m.Fit(2).Splats[1].Center.Z,1),"model normalization");
var rotated=Gaussian.Create(Vector3.Zero,new Vector3(1,2,3),Quaternion.CreateFromAxisAngle(Vector3.UnitZ,MathF.PI/2),Vector4.One);
Check(Near(rotated.AxisX.Y,1) && Near(rotated.AxisY.X,-2),"quaternion orientation");
using var splat=new MemoryStream(); using(var bw=new BinaryWriter(splat,Encoding.ASCII,true)) { foreach(float f in new float[]{1,2,3,.1f,.2f,.3f}) bw.Write(f); bw.Write(new byte[]{255,128,0,200,255,128,128,128}); }
splat.Position=0; var s=GaussianLoader.ReadSplat(splat).Splats[0];
Check(s.Center==new Vector3(1,2,3) && Near(s.AxisZ.Length(),.3f) && Near(s.Rgba.W,200f/255),"32-byte SPLAT");
Check(GaussianModel.Demo(100).Splats.Length==100,"procedural demo");
Console.WriteLine("CoreSmoke complete.");
// Radix sort comparison including equal depths and negative coordinates.
var random=GaussianModel.Demo(10003); var dir=Vector3.Normalize(new Vector3(.4f,-.6f,.8f));
var radix=new DepthSorter(random.Splats); var order=radix.Sort(dir).ToArray();
float D(int i) { var p=random.Splats[i].Center; return -(p.X*dir.X+p.Y*dir.Y+p.Z*dir.Z); }
Check(order.Distinct().Count()==order.Length && Enumerable.Range(1,order.Length-1).All(i=>D(order[i-1])<=D(order[i])+1e-6f),"radix permutation and depth order");
radix.SetData(m.Splats); Check(radix.Sort(-Vector3.UnitZ).SequenceEqual(new[]{0,1}),"reuse sorter with smaller frame");
var bindings=new[]{new SkinBinding(0,0,0,0,new Vector4(1,0,0,0))}; var deformed=new Gaussian[1];
GaussianSkinning.Deform(new[]{rotated},bindings,new[]{Matrix4x4.CreateTranslation(1,2,3)},deformed);
Check(deformed[0].Center==new Vector3(1,2,3) && deformed[0].AxisX==rotated.AxisX,"skinning transforms center and covariance axes");
Console.WriteLine("Core tests complete.");

// Standard GLB fixtures, generated independently by Python.
string sampleDir=Path.Combine(AppContext.BaseDirectory,"GLB");
var torus=GltfScene.Load(Path.Combine(sampleDir,"torus-static.glb"));
Check(torus.Model.Splats.Length==5000&&torus.Clips.Length==0&&torus.ColorSpace=="lin_rec709_display","static GLB and SH0");
var anim=GltfScene.Load(Path.Combine(sampleDir,"torus-animated.glb"));var player=anim.CreatePlayer();
var original=player.Snapshot();player.Evaluate(0,1,false);var moving=player.Snapshot();
Check(anim.Clips[0].Duration==4&&Near(player.Palette[0].M42,.15f)&&moving.Splats[0].Center!=original.Splats[0].Center,"TRS animation");
player.Evaluate(0,4);Check(Vector3.Distance(player.Snapshot().Splats[0].Center,original.Splats[0].Center)<1e-5f,"glTF looping");
var robot=GltfScene.Load(Path.Combine(sampleDir,"robot-animated.glb"));var rp=robot.CreatePlayer();var rp0=rp.Snapshot();rp.Evaluate(0,1,false);var rp1=rp.Snapshot();
int fore=Array.FindIndex(robot.Nodes,n=>n.Name=="LForearm"),idx=Array.IndexOf(robot.NodeIds,fore);
Check(robot.Model.Splats.Length==6000&&idx>=0&&Vector3.Distance(rp0.Splats[idx].Center,rp1.Splats[idx].Center)>.01f,"hierarchy and articulated animation");
Check(Vector3.Distance(rp1.Splats[idx].Center,Vector3.Transform(robot.Model.Splats[idx].Center,rp.Palette[fore]))<1e-6f,"palette equals transformed center");
Check(GltfScene.Load(Path.Combine(sampleDir,"robot-animated.glb"),123).Model.Splats.Length==123,"global sampling budget");
Check(ViewerRenderPolicy.Resolve("room.ply",ViewerRenderMode.Auto,50001,50000)==ViewerRenderMode.Dynamic,"unified auto large");
Check(ViewerRenderPolicy.Resolve("chair.splat",ViewerRenderMode.Auto,50000,50000)==ViewerRenderMode.Fixed,"unified auto at budget");
Check(ViewerRenderPolicy.Resolve("room.ply",ViewerRenderMode.Fixed,50001,50000)==ViewerRenderMode.Fixed,"unified explicit fixed");
Check(ViewerRenderPolicy.Resolve("chair.splat",ViewerRenderMode.Dynamic,100,50000)==ViewerRenderMode.Dynamic,"unified explicit dynamic");
Check(ViewerRenderPolicy.FixedIds(10,3).SequenceEqual(new[]{0,3,6})&&ViewerRenderPolicy.FixedIds(3,10).SequenceEqual(new[]{0,1,2}),"unified fixed IDs and full count");
var unifiedStatic=ViewerModelData.Load(Path.Combine(sampleDir,"torus-static.glb"),ViewerRenderMode.Auto,10000,.8f,false,0);
var unifiedAnimated=ViewerModelData.Load(Path.Combine(sampleDir,"robot-animated.glb"),ViewerRenderMode.Auto,10000,.8f,false,0);
Check(unifiedStatic.Mode==ViewerRenderMode.Fixed&&unifiedStatic.Count==5000&&unifiedStatic.Scene!=null,"unified static GLB");
Check(unifiedAnimated.Mode==ViewerRenderMode.Animated&&unifiedAnimated.Count==6000&&unifiedAnimated.Player!=null,"unified animated GLB");
var unifiedRestPose=unifiedAnimated.Player!.Snapshot();unifiedAnimated.Player.Evaluate(0,1,false);
Check(unifiedRestPose.Splats.Zip(unifiedAnimated.Player.Snapshot().Splats).Any(p=>Vector3.Distance(p.First.Center,p.Second.Center)>.001f),"unified GLB pose changes");
var dist=new DepthSorter(new[]{Gaussian.Create(new Vector3(3,0,0),Vector3.One,Quaternion.Identity,Vector4.One),Gaussian.Create(new Vector3(0,0,2),Vector3.One,Quaternion.Identity,Vector4.One)});
Check(dist.SortDistance(Vector3.Zero).SequenceEqual(new[]{0,1})&&dist.SortDistance(new Vector3(4,0,0)).SequenceEqual(new[]{1,0}),"camera-distance sort");
var cubic=new GltfTrack(0,"translation","CUBICSPLINE",new[]{0f,1f},new[]{Vector4.Zero,Vector4.Zero,Vector4.Zero,Vector4.Zero,Vector4.One,Vector4.Zero});
Check(Near(cubic.Sample(.5f).X,.5f),"cubic spline interpolation");
var step=new GltfTrack(0,"translation","STEP",new[]{0f,1f},new[]{Vector4.Zero,Vector4.One});Check(step.Sample(.9f)==Vector4.Zero,"STEP interpolation");
Console.WriteLine("dev3 GLB tests complete.");

// Test4: bounded deterministic sampling, no thinning below budget, robust fit.
using var weighted=new MemoryStream();
using(var bw=new BinaryWriter(weighted,Encoding.ASCII,true)) {
    for(int i=0;i<1000;i++) {foreach(float f in new float[]{i,0,0,.01f,.02f,.03f})bw.Write(f);bw.Write(new byte[]{100,100,100,(byte)(i<500?8:240),255,128,128,128});}
}
weighted.Position=0;var ws=GaussianLoader.ReadSplat(weighted,100,GaussianSampling.Opacity);
weighted.Position=0;var ws2=GaussianLoader.ReadSplat(weighted,100,GaussianSampling.Opacity);
Check(ws.Splats.Length==100&&ws.Splats.SequenceEqual(ws2.Splats)&&ws.Splats.Count(g=>g.Rgba.W>.5f)>80,"opacity-weighted deterministic selection");
weighted.Position=0;Check(GaussianLoader.ReadSplat(weighted,2000,GaussianSampling.Opacity).Splats.Length==1000,"no thinning below capacity");
var fitFixture=new GaussianModel(Enumerable.Range(0,101).Select(i=>Gaussian.Create(new Vector3(i==100?10000:i,0,0),new Vector3(.1f),Quaternion.Identity,Vector4.One)).ToArray());
var fitRobust=fitFixture.Fit(1,false,.02f);
Check(fitRobust.Splats.Length==101&&fitRobust.Splats[100].Center.X>10&&fitRobust.Splats[97].Center.X-fitRobust.Splats[2].Center.X>.98f,"robust fit retains outliers but scales central object");

// Quest grab math: pivot preservation, bimanual similarity, degenerate and opposite directions.
var grabBase=new GrabMath.Transform(new Vector3(1,0,0),Quaternion.Identity,1);
var grabQuarter=Quaternion.CreateFromAxisAngle(Vector3.UnitZ,MathF.PI/2);
var grabOne=GrabMath.One(grabBase,Vector3.Zero,Quaternion.Identity,new Vector3(2,0,0),grabQuarter);
Check(Vector3.Distance(grabOne.Position,new Vector3(2,1,0))<1e-5f&&Near(grabOne.Scale,1),"grab one-hand pivot");
var grabTwo=GrabMath.Two(grabBase,-Vector3.UnitX,Vector3.UnitX,new Vector3(0,-2,0),new Vector3(0,2,0));
Check(Vector3.Distance(grabTwo.Position,new Vector3(0,2,0))<1e-5f&&Near(grabTwo.Scale,2),"grab two-hand rotate and scale");
var grabOpp=GrabMath.FromTo(Vector3.UnitX,-Vector3.UnitX);
Check(Vector3.Distance(Vector3.Transform(Vector3.UnitX,grabOpp),-Vector3.UnitX)<1e-5f,"grab opposite axis");
var grabSame=GrabMath.Two(grabBase,-Vector3.UnitX,Vector3.UnitX,-Vector3.UnitX,Vector3.UnitX);
Check(Vector3.Distance(grabSame.Position,grabBase.Position)<1e-5f&&Near(grabSame.Scale,grabBase.Scale),"grab rebase identity");
Check(GrabMath.Two(grabBase,-Vector3.UnitX,Vector3.UnitX,Vector3.Zero,Vector3.Zero)==grabBase,"grab degenerate distance");
Check(Near(GrabMath.Two(grabBase,-Vector3.UnitX,Vector3.UnitX,-Vector3.UnitX*10,Vector3.UnitX*10).Scale,3),"grab clamp scale");

// Bring within reach: preserve approximate angular size without changing quality settings.
Check(Near(GrabMath.ScaleForReach(1,1.4f,.6f),.6f/1.4f),"reach proportional shrink");
Check(Near(GrabMath.ScaleForReach(.6f/1.4f,.6f,.6f),.6f/1.4f),"reach repeated button stable");
Check(Near(GrabMath.ScaleForReach(.4f,4,.6f),.2f),"reach minimum scale");
Check(Near(GrabMath.ScaleForReach(.7f,.3f,.6f),.7f),"reach does not enlarge");
Check(Near(GrabMath.ScaleForReach(1,float.NaN,.6f),1),"reach invalid distance");

var commonFit=ModelNormalization.Compute(m,2);
Check(commonFit.Apply(m).Splats.SequenceEqual(m.Fit(2).Splats),"shared model normalization");
Check(Near(commonFit.Point(commonFit.Center).Length(),0),"fit center maps to origin");

weighted.Position=0;var prefix=GaussianLoader.ReadSplat(weighted,100,GaussianSampling.Prefix);
weighted.Position=0;var fullWeighted=GaussianLoader.ReadSplat(weighted,2000);
Check(prefix.Splats.SequenceEqual(fullWeighted.Splats.Take(100)),"prefix selection preserves source order");
var cameraFile=Path.GetTempFileName();
try {
    File.WriteAllText(cameraFile,"[{\"img_name\":\"test\",\"width\":640,\"height\":480,\"fx\":500,\"fy\":510,\"position\":[1,2,3],\"rotation\":[[1,0,0],[0,1,0],[0,0,1]]}]");
    var c=ReferenceCamera.Load(cameraFile)[0];
    Check(c.Forward==Vector3.UnitZ&&c.Up==-Vector3.UnitY&&Vector3.Transform(Vector3.Zero,c.CameraToWorld)==c.Position,"OpenCV camera conversion");
    Check(Matrix4x4.Invert(c.CameraToWorld,out var cv)&&Vector3.Distance(Vector3.Transform(c.Position+c.Forward,cv),-Vector3.UnitZ)<1e-5f,"camera forward maps to local -Z");
    Check(Near(c.Projection().M11,1000f/640)&&Near(c.Projection().M22,1020f/480),"reference intrinsics");
} finally {File.Delete(cameraFile);}

var visibilityQuality=new RenderQuality(3,1f/255f,false,0,0,0,1);
var visibilityCamera=new ReferenceCamera("test",640,480,500,500,Vector3.Zero,Vector3.UnitX,Vector3.UnitY,Vector3.UnitZ);
Matrix4x4.Invert(visibilityCamera.CameraToWorld,out var visibilityView);
var visibilityVp=visibilityView*visibilityCamera.Projection();
Gaussian At(float x,float z,float scale=.01f)=>Gaussian.Create(new Vector3(x,0,z),new Vector3(scale),Quaternion.Identity,Vector4.One);
Check(ReferenceVisibility.MayBeVisible(At(0,2),visibilityVp,visibilityQuality,640,480),"visible center retained");
Check(!ReferenceVisibility.MayBeVisible(At(20,2),visibilityVp,visibilityQuality,640,480),"far offscreen splat rejected");
Check(ReferenceVisibility.MayBeVisible(At(1.3f,2,.2f),visibilityVp,visibilityQuality,640,480),"ellipse overlaps screen despite center outside");
Check(ReferenceVisibility.MayBeVisible(At(0,0),visibilityVp,visibilityQuality,640,480),"near-plane ambiguous splat retained");

// Importance uses alpha * volume and deterministic source-order ties.
using var importanceFixture=new MemoryStream();
using(var bw=new BinaryWriter(importanceFixture,Encoding.ASCII,true)) {
    for(int i=0;i<4;i++) {
        float sigma=i==1||i==2?2f:1f;
        foreach(float f in new float[]{i,0,0,sigma,sigma,sigma})bw.Write(f);
        bw.Write(new byte[]{100,100,100,(byte)(i==3?255:128),255,128,128,128});
    }
}
importanceFixture.Position=0;
var imp=GaussianLoader.ReadSplat(importanceFixture,1,GaussianSampling.Importance);
Check(imp.Splats.Length==1&&imp.Splats[0].Center.X==1,"importance volume and stable tie");
importanceFixture.Position=0;
Check(GaussianLoader.ReadSplat(importanceFixture,4,GaussianSampling.Importance).Splats.Length==4,"importance full budget preserves input");
var subSorter=new DepthSorter(random.Splats);
int[] chosen=Enumerable.Range(0,random.Splats.Length).Where(i=>i%3==0).ToArray();
var chosenSet=chosen.ToHashSet();
var expectedSubset=subSorter.Sort(dir).ToArray().Where(chosenSet.Contains).ToArray();
Check(subSorter.SortSubset(dir,chosen).SequenceEqual(expectedSubset),"subset order matches full sort filtered");
Check(subSorter.SortSubset(dir,Array.Empty<int>()).Length==0,"empty subset sort");
Check(subSorter.Sort(dir).Length==random.Splats.Length,"full sort after subset");

// Projection guard is opt-in and resolution-relative limits use the shorter edge.
Check(new ProjectionGuard().ResolveSigma(256,1959,1090)==256,"legacy fixed sigma limit");
var relativeGuard=new ProjectionGuard(OversizeMode.Clamp,.2f,1.2f,1f);
Check(Near(relativeGuard.ResolveSigma(0,1959,1090),218)&&Near(relativeGuard.ResolveSigma(0,1090,1959),218),"relative sigma independent of orientation");
Check(Near(relativeGuard.ResolveSigma(0,980,545),109),"relative sigma scales with resolution");
bool RejectGuard(ProjectionGuard guard,float px) {try{guard.ResolveSigma(px,640,480);return false;}catch(ArgumentException){return true;}}
Check(RejectGuard(relativeGuard,128)&&RejectGuard(new ProjectionGuard(CenterMargin:.5f),0)&&RejectGuard(new ProjectionGuard(NearSigma:4),0)&&RejectGuard(new ProjectionGuard(SigmaFraction:float.NaN),0),"invalid projection guards rejected");
// The reference CPU culler ignores optional shader reductions on purpose; it must not introduce false negatives.
Check(ReferenceVisibility.MayBeVisible(At(1.3f,2,.2f),visibilityVp,visibilityQuality with {Guard=relativeGuard},640,480),"CPU culler remains conservative with guards");

// Screen Area uses stable input IDs, the perspective Jacobian and screen overlap.
var selectionCamera = new ReferenceCamera("smoke", 640, 480, 500, 500,
    Vector3.Zero, Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ);
Gaussian SelectionSplat(float x,float z,float sigma,float alpha=1) =>
    Gaussian.Create(new(x,0,z),new(sigma),Quaternion.Identity,new(1,1,1,alpha));
Gaussian[] selectionFixture = [SelectionSplat(0,2,.1f),SelectionSplat(0,2,.1f),
    SelectionSplat(0,4,.1f),SelectionSplat(0,-1,.1f),SelectionSplat(0,2,10),
    SelectionSplat(30,2,.1f),SelectionSplat(0,2,.1f,0)];
var selectionAll = ScreenAreaSelector.Select(selectionFixture,selectionCamera,20);
Check(selectionAll.EligibleCount==3&&selectionAll.SourceIds.SequenceEqual(new[]{0,1,2}),"Screen Area visibility and guards");
Check(ScreenAreaSelector.Select(selectionFixture,selectionCamera,1).SourceIds.SequenceEqual(new[]{0}),"Screen Area stable tie");
// Cost-aware ranking is strictly opt-in. A large faint quad can lose to a small opaque one.
Gaussian[] costFixture = [SelectionSplat(0,2,.1f,.1f),SelectionSplat(0,2,.02f,1)];
var plainCost=ScreenAreaSelector.Select(costFixture,selectionCamera,1,2);
var penalizedCost=ScreenAreaSelector.Select(costFixture,selectionCamera,1,2,costPenalty:1);
Check(plainCost.SourceIds.SequenceEqual(new[]{0})&&penalizedCost.SourceIds.SequenceEqual(new[]{1})&&plainCost.EligibleCount==penalizedCost.EligibleCount,"Cost-aware Screen Area opt-in");
Check(ScreenAreaSelector.EstimateQuadPixels(costFixture,selectionCamera,penalizedCost.SourceIds,2)<ScreenAreaSelector.EstimateQuadPixels(costFixture,selectionCamera,plainCost.SourceIds,2),"Cost-aware projected area reduction");
Check(ScreenAreaSelector.Select(costFixture,selectionCamera,1,2,index:new ScreenAreaIndex(costFixture,4),costPenalty:1).SourceIds.SequenceEqual(penalizedCost.SourceIds),"Cost-aware grid parity");
// Retention must prefer the previous member even when IDs are unordered, repeated
// or invalid. Exercise a second bitset word as well as the stable tie.
var retentionFixture=Enumerable.Repeat(selectionFixture[0],70).ToArray();
var retained=ScreenAreaSelector.Select(retentionFixture,selectionCamera,2,previousIds:[65,-1,33,65,999],retention:.15);
Check(retained.EligibleCount==70&&retained.SourceIds.SequenceEqual(new[]{33,65}),"Screen Area retention bitset and unordered heap export");
var retainedGrid=ScreenAreaSelector.Select(retentionFixture,selectionCamera,2,index:new ScreenAreaIndex(retentionFixture,4),previousIds:[65,33],retention:.15);
Check(retainedGrid.SourceIds.SequenceEqual(retained.SourceIds),"Screen Area retention bitset grid parity");
Check(ScreenAreaSelector.Select(selectionFixture.AsSpan(3),selectionCamera,5).SourceIds.Length==0,"Screen Area empty view");
using var selectionCancellation = new CancellationTokenSource();
selectionCancellation.Cancel();
bool selectionCancelled=false;
try { ScreenAreaSelector.Select(selectionFixture,selectionCamera,2,cancellationToken:selectionCancellation.Token); }
catch(OperationCanceledException) { selectionCancelled=true; }
Check(selectionCancelled,"Screen Area cancellation");
string selectionFile=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N")+".splat");
try {
    File.WriteAllBytes(selectionFile,importanceFixture.ToArray());
    var selectionSource=SplatSelectionSource.Load(selectionFile);
    int[] selectionIds=[0,2];
    using var selectionExport=new MemoryStream();
    selectionSource.WriteSubset(selectionExport,selectionIds);
    byte[] sourceBytes=importanceFixture.ToArray();
    Check(selectionExport.ToArray().SequenceEqual(sourceBytes.Take(32).Concat(sourceBytes.Skip(64).Take(32))),"Screen Area lossless SPLAT export");
    var selectionModel=selectionSource.CreateModel(selectionIds);
    Check(selectionModel.SourceCount==4&&selectionModel.Splats.Length==2&&selectionModel.Splats[1].Center.X==2,"Screen Area stable source IDs");
} finally { File.Delete(selectionFile); }
var gridFixture=new ScreenAreaIndex(selectionFixture,4);
foreach(double r in new[]{2d,3d}) foreach(double margin in new[]{0d,.15}) {
    var a=ScreenAreaSelector.Select(selectionFixture,selectionCamera,2,r,previousIds:[2],retention:.15,margin:margin);
    var b=ScreenAreaSelector.Select(selectionFixture,selectionCamera,2,r,index:gridFixture,previousIds:[2],retention:.15,margin:margin);
    Check(a.EligibleCount==b.EligibleCount&&a.SourceIds.SequenceEqual(b.SourceIds),"Screen Area grid parity with margin and retention");
}

// Live preview: use the exact model transform for selection, including a nonzero origin and head yaw/roll.
var liveReference = selectionCamera with {
    Position=new Vector3(-3,2,4),
    Right=Vector3.Normalize(new Vector3(1,0,-1)),
    Down=Vector3.UnitY,
    Forward=Vector3.Normalize(new Vector3(1,0,1))
};
var liveHeadPosition=new Vector3(.7f,1.6f,-.4f);
var liveHead=Quaternion.CreateFromYawPitchRoll(.83f,-.28f,.37f);
var liveMatrix=LiveViewTransform.Align(liveReference,liveHeadPosition,liveHead);
Check(Matrix4x4.Invert(liveMatrix,out var liveInverse),"live model matrix invertible");
ReferenceCamera LiveCamera(Vector3 pos,Quaternion q)=>LiveViewTransform.Camera(liveReference,liveInverse,pos,
    Vector3.Transform(Vector3.UnitX,q),Vector3.Transform(-Vector3.UnitY,q),Vector3.Transform(-Vector3.UnitZ,q));
var liveAligned=LiveCamera(liveHeadPosition,liveHead);
Check(Vector3.Distance(liveAligned.Position,liveReference.Position)<1e-5f &&
    Vector3.Distance(liveAligned.Forward,liveReference.Forward)<1e-5f &&
    Vector3.Distance(liveAligned.Right,liveReference.Right)<1e-5f &&
    Vector3.Distance(liveAligned.Down,liveReference.Down)<1e-5f,"live initial camera matches reference axes");
var liveTurn=Quaternion.Normalize(liveHead*Quaternion.CreateFromAxisAngle(Vector3.UnitY,MathF.PI/2));
var liveMoved=LiveCamera(liveHeadPosition,liveTurn);
var liveForward=Vector3.Transform(-Vector3.UnitZ,liveTurn);
Check(Math.Abs(LiveViewTransform.AngleDegrees(liveAligned.Forward,liveMoved.Forward)-90)<.01f &&
    Vector3.Distance(Vector3.TransformNormal(liveMoved.Forward,liveMatrix),liveForward)<1e-5f,"live 90-degree head turn matches rendered direction");
var liveTranslated=LiveCamera(liveHeadPosition+liveForward,liveTurn);
Check(Vector3.Distance(Vector3.Transform(liveTranslated.Position-liveReference.Position,liveMatrix),liveHeadPosition+liveForward)<1e-5f,"live head translation matches rendered coordinates");

// Unified Screen Area: known source coordinates, no sidecar, scale-aware clip.
{
    var q=new DynamicQuality(Budget:3,Radius:2,Retention:0,Margin:0,CostPenalty:0);
    var view=new SelectionView(Matrix4x4.Identity,90,1000,1000);
    Gaussian G(float x,float y,float z,float sigma=.02f)=>Gaussian.Create(new Vector3(x,y,z),new Vector3(sigma),Quaternion.Identity,Vector4.One);
    var gs=new[]{G(0,0,-1),G(0,0,1),G(1.8f,0,-1),G(0,0,-2),G(0,0,-.1f,.001f)};
    var src=DynamicGaussianSource.FromModel(new GaussianModel(gs));
    Matrix4x4.Invert(src.SourceToNormalized,out var rawWorld);
    var cv=src.CameraFor(rawWorld,view);
    Check(Math.Abs(cv.Camera.Fx-500)<.001f&&Math.Abs(cv.Near-.05)<1e-6&&Math.Abs(cv.Far-200)<1e-3,"configured intrinsics and clip");
    Check(src.Select(cv,q).SourceIds.SequenceEqual(new[]{0,3,4}),"unified front/behind, offscreen and near selection");
    Check(src.Select(cv,q with {Budget=1}).SourceIds.SequenceEqual(new[]{0}),"unified screen area ranking");
    Check(src.Select(src.CameraFor(rawWorld*Matrix4x4.CreateTranslation(0,0,10),view),q).SourceIds.Length==0,"dynamic empty selection");
    var small=src.CameraFor(rawWorld*Matrix4x4.CreateScale(.01f),view);
    Check(Math.Abs(small.Near-5)<1e-4&&Math.Abs(small.Far-20000)<.1&&src.Select(small,q).SourceIds.Length==0,"world clip maps to raw model units");
    Check(!cv.ChangedFrom(cv)&&src.CameraFor(rawWorld,view with {View=Matrix4x4.CreateRotationY(MathF.PI/2)}).ChangedFrom(cv),"selection motion threshold");
    Check(src.CameraFor(rawWorld*Matrix4x4.CreateTranslation(.1f,0,0),view).ChangedFrom(cv),"model translation triggers selection");
    var normalized=DynamicGaussianSource.FromModel(new GaussianModel(new[]{G(-1,0,0),G(1,0,0)}),size:2);
    Check(normalized.CreateModel(new[]{0}).Splats[0].Center==new Vector3(-1,0,0)&&normalized.CreateModel(new[]{1}).Splats[0].Center==new Vector3(1,0,0),"dynamic subset fixed normalization");
    string temp=Path.Combine(Path.GetTempPath(),"gs-dynamic-"+Guid.NewGuid()+".json");
    try {q.Save(temp);Check(DynamicQuality.Load(temp)==q,"dynamic settings round trip");}finally{File.Delete(temp);}
    using var canceled=new CancellationTokenSource();canceled.Cancel();bool threw=false;
    try {src.Select(cv,q,token:canceled.Token);}catch(OperationCanceledException){threw=true;}
    Check(threw,"dynamic selection cancellation");
}

// Optional reference-camera start for a model normalized around arbitrary bounds.
var referenceStart = new ReferenceCamera("start",640,480,500,500,new Vector3(5,-2,8),Vector3.UnitX,Vector3.UnitY,Vector3.UnitZ);
var referenceFit = new ModelNormalization(new Vector3(2,3,-4),120,.8f,false);
var referenceHead = new Vector3(.4f,1.6f,-.3f);
var referenceHeadRotation = Quaternion.CreateFromYawPitchRoll(.4f,-.2f,.1f);
var estimatedUp=LiveViewTransform.EstimateUp(new[]{referenceStart});
var referencePlacement = LiveViewTransform.AlignNormalizedLevel(referenceStart,referenceFit,estimatedUp,referenceHead,referenceHeadRotation);
Vector3 StartPoint(Vector3 p) => Vector3.Transform(referenceFit.Point(p)*referencePlacement.Scale,referencePlacement.Rotation)+referencePlacement.Position;
Check(Vector3.Distance(StartPoint(referenceStart.Position),referenceHead)<1e-5f,"reference start maps camera position to head");
Check(Vector3.Distance(StartPoint(referenceStart.Position+referenceStart.Forward),referenceHead+Vector3.Normalize(new Vector3(Vector3.Transform(-Vector3.UnitZ,referenceHeadRotation).X,0,Vector3.Transform(-Vector3.UnitZ,referenceHeadRotation).Z)))<1e-5f,"reference start maps forward at original scale");
Check(Vector3.Distance(StartPoint(referenceStart.Position+referenceStart.Up),referenceHead+Vector3.UnitY)<1e-5f,"reference start maps up");
var levelAgain=LiveViewTransform.AlignNormalizedLevel(referenceStart,referenceFit,estimatedUp,referenceHead,Quaternion.CreateFromYawPitchRoll(.4f,.5f,1.2f));
Check(Math.Abs(Quaternion.Dot(levelAgain.Rotation,referencePlacement.Rotation))>1-1e-5f&&Vector3.Distance(levelAgain.Position,referencePlacement.Position)<1e-5f,"head tilt does not change level placement");
var verticalStart=LiveViewTransform.AlignNormalizedLevel(referenceStart,referenceFit,estimatedUp,referenceHead,Quaternion.CreateFromYawPitchRoll(.4f,MathF.PI/2,0));
Check(Vector3.Distance(Vector3.Transform(estimatedUp,verticalStart.Rotation),Vector3.UnitY)<1e-5f,"vertical head direction preserves level");

// RC1 fix4: legacy selection in raw source coordinates, normalized render placement,
// with an upright head to compare the exact original camera selection.
{
    var raw=new GaussianModel(new[]{
        Gaussian.Create(new Vector3(5,-2,9),new Vector3(.02f),Quaternion.Identity,Vector4.One),
        Gaussian.Create(new Vector3(5,-2,8.1f),new Vector3(.01f),Quaternion.Identity,Vector4.One),
        Gaussian.Create(new Vector3(5,-2,10),new Vector3(.03f),Quaternion.Identity,Vector4.One),
        Gaussian.Create(new Vector3(5,-2,7),new Vector3(.01f),Quaternion.Identity,Vector4.One)});
    var src=DynamicGaussianSource.FromModel(raw,.8f);
    var uprightHead=Quaternion.CreateFromYawPitchRoll(.4f,0,0);
    var placement=LiveViewTransform.AlignNormalizedLevel(referenceStart,src.Normalization,estimatedUp,referenceHead,uprightHead);
    var world=Matrix4x4.CreateScale(placement.Scale)*Matrix4x4.CreateFromQuaternion(placement.Rotation)*Matrix4x4.CreateTranslation(placement.Position);
    var eyeWorld=Matrix4x4.CreateFromQuaternion(uprightHead)*Matrix4x4.CreateTranslation(referenceHead);
    Matrix4x4.Invert(eyeWorld,out var eyeView);
    var eye=new SelectionView(eyeView,90,1000,1000);
    var camera=src.CameraFor(world,eye,referenceStart);
    Check(Vector3.Distance(camera.Camera.Position,referenceStart.Position)<1e-4f&&Vector3.Distance(camera.Camera.Forward,referenceStart.Forward)<1e-4f&&Vector3.Distance(camera.Camera.Right,referenceStart.Right)<1e-4f,"reference selector recovers original pose");
    var quality=new DynamicQuality(Budget:3,CostPenalty:1);
    var expected=ScreenAreaSelector.Select(raw.Splats,referenceStart,3,2,.2,costPenalty:1);
    Check(expected.SourceIds.SequenceEqual(src.Select(camera,quality).SourceIds)&&!expected.SourceIds.Contains(1),"reference selector matches legacy depth and ranking");
    Check(camera.Near==.2&&camera.Far==200&&camera.MoveThreshold==.1f,"legacy clip and motion threshold preserved");
}

// rc2 camera convention conversion, discovery, content cache and home placement.
string rc2Temp=Path.Combine(Path.GetTempPath(),"gs-rc2-"+Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(rc2Temp);
try {
    string rc2Model=Path.Combine(rc2Temp,"room.ply"), rc2Transforms=Path.Combine(rc2Temp,"room.transforms.json");
    File.WriteAllText(rc2Transforms,"""
    {"w":800,"h":600,"fl_x":500,"fl_y":510,"cx":400,"cy":300,"frames":[{"file_path":"a.png","transform_matrix":[[1,0,0,1],[0,1,0,2],[0,0,1,3],[0,0,0,1]]}]}
    """);
    var rc2Cache=Path.Combine(rc2Temp,"cache");
    var rc2Camera=CameraImporter.Load(rc2Transforms,rc2Cache).Single();
    Check(rc2Camera.Position==new Vector3(1,2,3)&&rc2Camera.Right==Vector3.UnitX&&rc2Camera.Down==-Vector3.UnitY&&rc2Camera.Forward==-Vector3.UnitZ,"rc2 OpenGL camera to OpenCV convention");
    Check(CameraImporter.Load(rc2Transforms,rc2Cache).Single()==rc2Camera&&Directory.GetFiles(rc2Cache).Length==1,"rc2 camera cache round trip");
    File.WriteAllText(Path.Combine(rc2Temp,"cameras.json"),"[]");
    var rc2Candidates=CameraImporter.Discover(rc2Model);Check(rc2Candidates.Length==2&&!rc2Candidates[0].Shared&&rc2Candidates[1].Shared,"rc2 camera association ordering");
    File.WriteAllText(rc2Transforms,File.ReadAllText(rc2Transforms).Replace("500","550"));
    Check(CameraImporter.Load(rc2Transforms,rc2Cache).Single().Fx==550&&Directory.GetFiles(rc2Cache).Length==2,"rc2 changed camera invalidates cache");
    File.WriteAllText(rc2Transforms,File.ReadAllText(rc2Transforms).Replace("400","4010"));
    bool rc2Rejected=false;try{CameraImporter.Load(rc2Transforms,rc2Cache);}catch(InvalidDataException){rc2Rejected=true;}Check(rc2Rejected,"rc2 reject off-centre projection");
    File.WriteAllText(Path.Combine(rc2Temp,"cameras.txt"),"1 PINHOLE 800 600 500 510 400 300\n");
    string rc2Images=Path.Combine(rc2Temp,"images.txt");File.WriteAllText(rc2Images,"1 1 0 0 0 -1 -2 -3 1 a.png\n\n");
    var rc2Colmap=CameraImporter.Load(rc2Images,rc2Cache).Single();Check(rc2Colmap.Position==new Vector3(1,2,3)&&rc2Colmap.Forward==Vector3.UnitZ,"rc2 COLMAP world-to-camera inversion");
    var rc2Head=new Vector3(1,2,3);var rc2Heading=ViewerHome.Heading(-Vector3.UnitZ,Vector3.UnitX);
    var rc2Home=ViewerHome.Capture(new Vector3(1,2,2),Quaternion.Identity,.5f,2,3,4,true,"stamp",rc2Head,rc2Heading);
    var rc2HomePath=Path.Combine(rc2Temp,"home.json");rc2Home.Save(rc2HomePath);
    var rc2Restored=ViewerHome.Load(rc2HomePath).Restore(Vector3.Zero,ViewerHome.Heading(Vector3.UnitX,Vector3.UnitZ));
    Check(Vector3.Distance(rc2Restored.Position,Vector3.UnitX)<1e-5f&&Vector3.Distance(Vector3.Transform(-Vector3.UnitZ,rc2Restored.Rotation),Vector3.UnitX)<1e-5f,"rc2 Home relative heading and position");
    Check(new DynamicQuality().IntervalSeconds==.2f,"rc2 selection interval default");
    var viewerPreset=DynamicQuality.ViewerDefaults(budget:12345,renderScale:.70f);
    viewerPreset.Validate();
    Check(viewerPreset.Budget==12345&&viewerPreset.RenderScale==.70f&&viewerPreset.PrefetchEnabled&&viewerPreset.DirectionalPrefetch&&viewerPreset.SelectionKernelName=="jacobian"&&viewerPreset.DedicatedSelectionHeap&&!viewerPreset.ProfileSelection,"v0.1.7 recommended viewer preset");
    var libraryPreset=new DynamicQuality();
    Check(!libraryPreset.PrefetchEnabled&&libraryPreset.SelectionKernelName=="legacy"&&!libraryPreset.DedicatedSelectionHeap,"v0.1.7 library defaults unchanged");
} finally {Directory.Delete(rc2Temp,true);}

// Local models, including data retained from older candidates. No network or deletion.
{
    var rc4Dir=Path.Combine(Path.GetTempPath(),"gs-local-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(rc4Dir);
    try {
        var rc4Model=Path.Combine(rc4Dir,"room.ply");File.WriteAllText(rc4Model,"local");
        File.WriteAllText(Path.Combine(rc4Dir,"room.cameras.json"),"[]");
        var rc4Legacy=Path.Combine(rc4Dir,"online-samples","old-model");Directory.CreateDirectory(rc4Legacy);
        var rc4Old=Path.Combine(rc4Legacy,"old.splat");File.WriteAllText(rc4Old,"retained");
        var rc4Tmp=Path.Combine(rc4Dir,"online-samples",".partial");Directory.CreateDirectory(rc4Tmp);File.WriteAllText(Path.Combine(rc4Tmp,"partial.ply"),"incomplete");
        var glb=Path.Combine(rc4Dir,"magic.GLB");File.WriteAllText(glb,"fixture");
        var rc4Found=LocalModelFiles.Discover(rc4Dir);
        Check(rc4Found.Length==2&&rc4Found.Contains(rc4Model)&&rc4Found.Contains(rc4Old),"rc4 local model discovery preserves previous downloads and excludes partial files");
        Check(LocalModelFiles.Discover(rc4Dir,true).Length==3&&LocalModelFiles.Discover(rc4Dir,true).Contains(glb),"unified discovery includes GLB only when enabled");
        Check(File.Exists(rc4Model)&&File.Exists(rc4Old),"rc4 local discovery is non-destructive");
    } finally {Directory.Delete(rc4Dir,true);}
}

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

// v0.1.7-dev4: current ranking protection, bounded reserve, opt-out and parity.
{
    var gs=Enumerable.Range(0,40).Select(i=>Gaussian.Create(new Vector3(i<20?0:3,0,2),new Vector3(.02f),Quaternion.Identity,Vector4.One)).ToArray();
    var src=DynamicGaussianSource.FromModel(new GaussianModel(gs));
    var c=new ReferenceCamera("current",640,480,500,500,Vector3.Zero,Vector3.UnitX,Vector3.UnitY,Vector3.UnitZ);
    var current=new SelectionCamera(c,.2,200,.1f);
    var future=current with {Camera=c with {Position=new Vector3(3,0,0)}};
    var q=new DynamicQuality(Budget:10,Margin:.15f,Retention:0,CostPenalty:0) {PrefetchEnabled=true};
    var prior=src.Select(current,q).SourceIds;
    var expected=src.Select(current,q,prior);
    var r=src.SelectPrefetch(current,future,q,prior);
    Check(r.SourceIds.Length==10&&r.PrefetchCount==1&&r.PrefetchCandidates==20&&r.PrefetchEvaluated==20,"prefetch bounded single reserve");
    Check(expected.SourceIds.Take(9).All(id=>r.SourceIds.Contains(id))&&r.SourceIds.Distinct().Count()==10&&r.SourceIds.SequenceEqual(r.SourceIds.OrderBy(id=>id)),"prefetch preserves current top 90 percent and sorted unique IDs");
    var no=src.SelectPrefetch(current,future,q with {PrefetchEnabled=false},prior);
    Check(no.SourceIds.SequenceEqual(expected.SourceIds)&&no.PrefetchEvaluated==0,"prefetch disabled exact baseline");
    Check(src.SelectPrefetch(current,current,q,prior).SourceIds.SequenceEqual(expected.SourceIds),"identical camera exact baseline");
    Check(src.SelectPrefetch(current,future,q).SourceIds.SequenceEqual(src.Select(current,q).SourceIds),"first selection baseline");
    var profiled=src.SelectPrefetch(current,future,q,prior,profile:new SelectionProfile());
    Check(profiled.SourceIds.SequenceEqual(r.SourceIds)&&profiled.PrefetchCount==r.PrefetchCount,"prefetch profile parity");
    var empty=current with {Camera=c with {Position=new Vector3(-30,0,0)}};
    Check(src.SelectPrefetch(empty,future,q,prior).SourceIds.Length==0,"future-only result cannot replace empty current result");
    using var cancelled=new CancellationTokenSource();cancelled.Cancel();bool caught=false;
    try{src.SelectPrefetch(current,future,q,prior,cancelled.Token);}catch(OperationCanceledException){caught=true;}
    Check(caught,"prefetch cancellation");
    var small=q with {Budget=9};Check(src.SelectPrefetch(current,future,small,prior).PrefetchCount==0,"small budget reserve rounds down");
    var path=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N")+".json");
    try { q.Save(path);Check(DynamicQuality.Load(path)==q,"prefetch settings round trip");File.WriteAllText(path,"{}");Check(!DynamicQuality.Load(path).PrefetchEnabled,"legacy JSON opt-out"); }
    finally {File.Delete(path);}
}

// v0.1.7-dev5: asymmetric one-projection reserve; old dual-camera path unchanged.
{
    var gs=Enumerable.Range(0,60).Select(i=>Gaussian.Create(new Vector3(i<20?0:i<40?1.95f:-1.95f,0,2),new Vector3(.02f),Quaternion.Identity,Vector4.One)).ToArray();
    var src=DynamicGaussianSource.FromModel(new GaussianModel(gs));
    var c=new ReferenceCamera("directional",640,480,500,500,Vector3.Zero,Vector3.UnitX,Vector3.UnitY,Vector3.UnitZ);
    var current=new SelectionCamera(c,.2,200,.1f);
    var right=current with {Camera=c with {Forward=Vector3.Normalize(new Vector3(.5f,0,1))}};
    var left=current with {Camera=c with {Forward=Vector3.Normalize(new Vector3(-.5f,0,1))}};
    var down=c with {Forward=Vector3.Normalize(new Vector3(0,.5f,1))};
    var up=c with {Forward=Vector3.Normalize(new Vector3(0,-.5f,1))};
    var dm=DirectionalMargin.FromCameras(c,right.Camera);
    Check(dm.Right==.35*c.Width&&dm.Left==0&&dm.Top==0&&dm.Bottom==0,"directional right/cap");
    Check(DirectionalMargin.FromCameras(c,left.Camera).Left>0&&DirectionalMargin.FromCameras(c,down).Bottom>0&&DirectionalMargin.FromCameras(c,up).Top>0,"directional axis signs");
    Check(!DirectionalMargin.FromCameras(c,c with {Position=Vector3.One}).Active,"directional translation alone ignored");
    foreach(var cost in new[]{0f,1f})foreach(var retention in new[]{0f,.15f}) {
        var q=new DynamicQuality(Budget:10,Margin:.15f,Retention:retention,CostPenalty:cost){PrefetchEnabled=true};
        var prior=src.Select(current,q).SourceIds;
        var expected=src.Select(current,q,prior);
        var r=src.SelectDirectionalPrefetch(current,right,q,prior);
        var l=src.SelectDirectionalPrefetch(current,left,q,prior);
        Check(r.SourceIds.Length==10&&r.PrefetchCount==1&&r.PrefetchCandidates==20&&r.PrefetchEvaluated==0&&r.DirectionalEvaluated>=20,"single projection bounded right reserve");
        Check(r.SourceIds.Count(id=>id>=20&&id<40)==1&&l.SourceIds.Count(id=>id>=40)==1,"directional only predicted side");
        Check(expected.SourceIds.Take(9).All(id=>r.SourceIds.Contains(id))&&r.SourceIds.Distinct().Count()==10&&r.SourceIds.SequenceEqual(r.SourceIds.OrderBy(id=>id)),"directional preserves top 90 percent, unique sorted IDs");
        var off=src.SelectDirectionalPrefetch(current,right,q with {PrefetchEnabled=false},prior);
        Check(off.SourceIds.SequenceEqual(expected.SourceIds)&&off.DirectionalEvaluated==0,"directional OFF parity");
        Check(src.SelectDirectionalPrefetch(current,current,q,prior).SourceIds.SequenceEqual(expected.SourceIds),"directional stationary exact parity");
        Check(src.SelectDirectionalPrefetch(current,right,q).SourceIds.SequenceEqual(src.Select(current,q).SourceIds),"directional first frame baseline");
        var profiled=src.SelectDirectionalPrefetch(current,right,q,prior,profile:new SelectionProfile());
        Check(profiled.SourceIds.SequenceEqual(r.SourceIds)&&profiled.PrefetchCount==r.PrefetchCount,"directional profiling parity");
        var small=q with {Budget=9};Check(src.SelectDirectionalPrefetch(current,right,small,prior).SourceIds.SequenceEqual(src.Select(current,small,prior).SourceIds),"directional zero reserve parity");
        var filled=q with {Budget=50};var fill=src.SelectDirectionalPrefetch(current,right,filled,prior);
        Check(fill.PrefetchCount==5&&fill.SourceIds.Length==25&&Enumerable.Range(0,20).All(id=>fill.SourceIds.Contains(id)),"directional underfilled current retains all");
        var empty=current with {Camera=c with {Position=new Vector3(-30,0,0)}};
        Check(src.SelectDirectionalPrefetch(empty,right,q,prior).SourceIds.Length==0,"directional empty baseline cannot be replaced");
        using var cancel=new CancellationTokenSource();cancel.Cancel();bool caught=false;
        try{src.SelectDirectionalPrefetch(current,right,q,prior,cancel.Token);}catch(OperationCanceledException){caught=true;}
        Check(caught,"directional cancellation");
    }
    // Vary sizes, opacities and positions. A small nonzero forecast with no extra
    // visible candidates must preserve the entire original ID ranking, not just ties.
    var varied=Enumerable.Range(0,1024).Select(i=>Gaussian.Create(new Vector3((i%32-16)*.01f,(i/32-16)*.01f,2+(i%11)*.02f),new Vector3(.01f+(i%7)*.002f),Quaternion.Identity,new Vector4(1,1,1,.1f+(i%9)*.1f))).ToArray();
    var variedSource=DynamicGaussianSource.FromModel(new GaussianModel(varied));
    var vq=new DynamicQuality(Budget:100,Retention:.15f){PrefetchEnabled=true};var vp=variedSource.Select(current,vq).SourceIds;
    var v0=variedSource.Select(current,vq,vp);var v1=variedSource.SelectDirectionalPrefetch(current,right,vq,vp);
    Check(v0.EligibleCount==v1.EligibleCount&&v0.SourceIds.SequenceEqual(v1.SourceIds)&&v1.PrefetchCount==0,"directional no extra candidates exact non-tie ranking parity");
    var path=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N")+".json");
    try {var q=new DynamicQuality(){PrefetchEnabled=true,DirectionalPrefetch=false};q.Save(path);Check(DynamicQuality.Load(path)==q,"dual camera setting round trip");File.WriteAllText(path,"{}");var legacy=DynamicQuality.Load(path);Check(!legacy.PrefetchEnabled&&legacy.DirectionalPrefetch,"legacy settings default OFF, directional when enabled");}
    finally{File.Delete(path);}
}

// v0.1.7-dev6: same source, camera, prior IDs, reserve and score ordering for both kernels.
{
    var rng=new Random(80617);
    float R(float low,float high)=>low+(high-low)*(float)rng.NextDouble();
    var gs=Enumerable.Range(0,16000).Select(i=>Gaussian.Create(new Vector3(R(-8,8),R(-6,6),R(.01f,12)),
        new Vector3(R(.001f,.8f),R(.001f,.8f),R(.001f,.8f)),Quaternion.CreateFromYawPitchRoll(R(-3,3),R(-3,3),R(-3,3)),
        new Vector4(1,1,1,R(0,1)))).ToList();
    // Ties, near/far, cap and conservative center boundary fixtures.
    foreach(float x in new[]{0f,1.28f,1.664f,2.432f,-2.432f,3f})
    foreach(float z in new[]{.199999f,.2f,.200001f,2f,199.999f,200f,200.001f})
    foreach(float sigma in new[]{.001f,.192f,.383999f,.384f,.384001f})
        gs.Add(Gaussian.Create(new Vector3(x,0,z),new Vector3(sigma),Quaternion.Identity,Vector4.One));
    gs.AddRange(Enumerable.Repeat(Gaussian.Create(new Vector3(0,0,2),new Vector3(.01f),Quaternion.Identity,Vector4.One),100));
    var src=DynamicGaussianSource.FromModel(new GaussianModel(gs.ToArray()));
    var c=new ReferenceCamera("fast parity",640,480,500,500,Vector3.Zero,Vector3.UnitX,Vector3.UnitY,Vector3.UnitZ);
    var current=new SelectionCamera(c,.2,200,.1f);
    var future=current with {Camera=c with {Forward=Vector3.Normalize(new Vector3(.4f,-.1f,1)),Position=new Vector3(.1f,0,0)}};
    void Same(ViewSelectionResult a,ViewSelectionResult b,string what) {
        Check(a.SourceIds.SequenceEqual(b.SourceIds)&&a.EligibleCount==b.EligibleCount&&a.PrefetchCount==b.PrefetchCount&&
            a.PrefetchCandidates==b.PrefetchCandidates&&a.PrefetchEvaluated==b.PrefetchEvaluated&&a.DirectionalEvaluated==b.DirectionalEvaluated&&
            a.DirectionalExtraProjected==b.DirectionalExtraProjected,"fast parity: "+what);
    }
    foreach(int budget in new[]{1,127,5000})foreach(float margin in new[]{0f,.15f,.5f})foreach(float radius in new[]{1f,2f,3f}) {
        var q=new DynamicQuality(Budget:budget,Radius:radius,Margin:margin,Retention:.15f,CostPenalty:1){PrefetchEnabled=true};
        var f=q with {FastSelection=true};var prior=src.Select(current,q).SourceIds;
        Same(src.Select(current,q,prior),src.Select(current,f,prior),"baseline");
        Same(src.SelectProfiled(current,q,new SelectionProfile(),prior),src.SelectProfiled(current,f,new SelectionProfile(),prior),"profiled");
        Same(src.SelectPrefetch(current,future,q,prior),src.SelectPrefetch(current,future,f,prior),"dual");
        Same(src.SelectDirectionalPrefetch(current,future,q,prior),src.SelectDirectionalPrefetch(current,future,f,prior),"directional");
        foreach(var control in new[]{q,f}) {
            var fixedHeap=control with {DedicatedSelectionHeap=true};
            Same(src.Select(current,control,prior),src.Select(current,fixedHeap,prior),"heap baseline");
            var hp0=new SelectionProfile();var hp1=new SelectionProfile();
            Same(src.SelectProfiled(current,control,hp0,prior),src.SelectProfiled(current,fixedHeap,hp1,prior),"heap profiled");
            Check(hp0.HeapInserted==hp1.HeapInserted&&hp0.HeapReplaced==hp1.HeapReplaced,"heap operation counts");
            Same(src.SelectPrefetch(current,future,control,prior),src.SelectPrefetch(current,future,fixedHeap,prior),"heap dual");
            Same(src.SelectDirectionalPrefetch(current,future,control,prior),src.SelectDirectionalPrefetch(current,future,fixedHeap,prior),"heap directional");
        }
    }
    using var cancel=new CancellationTokenSource();cancel.Cancel();bool caught=false;
    try{src.Select(current,new DynamicQuality(){FastSelection=true},token:cancel.Token);}catch(OperationCanceledException){caught=true;}
    Check(caught,"fast cancellation");
    var path=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N")+".json");
    try{var q=new DynamicQuality(){FastSelection=true};q.Save(path);Check(DynamicQuality.Load(path)==q,"fast settings roundtrip");File.WriteAllText(path,"{}");Check(!DynamicQuality.Load(path).FastSelection,"legacy JSON uses legacy kernel");}finally{File.Delete(path);}
}
// Optional paired CPU benchmark: same cameras and prior IDs, alternating execution order.
// Excludes loading, model construction, GPU upload, XR and diagnostic profiling.
if(Environment.GetEnvironmentVariable("GSPLAT_DEV6_MODEL") is {Length:>0} bench6Path) {
    var src=DynamicGaussianSource.Load(bench6Path,size:2);
    var q=new DynamicQuality(Budget:50000){PrefetchEnabled=true};var f=q with {FastSelection=true};
    var cams=Enumerable.Range(0,12).Select(i=>{
        float a=i*MathF.PI/6;var pos=new Vector3(2.4f*MathF.Sin(a),.25f,2.4f*MathF.Cos(a));
        return src.CameraFor(Matrix4x4.Identity,new SelectionView(Matrix4x4.CreateLookAt(pos,Vector3.Zero,Vector3.UnitY),90,2160,1188));
    }).ToArray();
    var prior=src.Select(cams[0],q).SourceIds;
    // Warm up both code paths before timing.
    src.SelectDirectionalPrefetch(cams[0],cams[1],q,prior);src.SelectDirectionalPrefetch(cams[0],cams[1],f,prior);
    double legacy=0,fast=0;int pairs=0;
    for(int i=0;i<cams.Length;i++) {
        var c=cams[i];var p=cams[(i+1)%cams.Length];
        var before=prior;
        ViewSelectionResult Run(DynamicQuality quality,out double ms) {
            long start=System.Diagnostics.Stopwatch.GetTimestamp();var r=src.SelectDirectionalPrefetch(c,p,quality,before);
            ms=System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalMilliseconds;return r;
        }
        ViewSelectionResult a,b;double t0,t1;
        if(i%2==0){a=Run(q,out t0);b=Run(f,out t1);}else{b=Run(f,out t1);a=Run(q,out t0);}
        Check(a.SourceIds.SequenceEqual(b.SourceIds)&&a.EligibleCount==b.EligibleCount&&a.PrefetchCount==b.PrefetchCount&&a.PrefetchCandidates==b.PrefetchCandidates,"paired model benchmark parity");
        Console.WriteLine(FormattableString.Invariant($"KernelBench pair={i} eligible={a.EligibleCount} prefetched={a.PrefetchCount} legacy_ms={t0:F3} fast_ms={t1:F3}"));
        legacy+=t0;fast+=t1;pairs++;prior=a.SourceIds;
    }
    Console.WriteLine(FormattableString.Invariant($"KernelBench summary pairs={pairs} legacy_mean_ms={legacy/pairs:F3} fast_mean_ms={fast/pairs:F3} speedup={legacy/fast:F3}"));
}

// dev7: equal scores, full/underfull queues, cancellation and settings.
{
    var cam=new ReferenceCamera("heap",640,480,500,500,Vector3.Zero,Vector3.UnitX,Vector3.UnitY,Vector3.UnitZ);
    var v=new SelectionCamera(cam,.2,200,.1f);
    var g=Gaussian.Create(new Vector3(0,0,2),new Vector3(.01f),Quaternion.Identity,Vector4.One);
    var src=DynamicGaussianSource.FromModel(new GaussianModel(Enumerable.Repeat(g,257).ToArray()));
    foreach(int k in new[]{1,2,3,4,5,16,17,64,65,257,300}) {
        var q=new DynamicQuality(Budget:k,Retention:0,CostPenalty:0){FastSelection=true,DedicatedSelectionHeap=true};
        var got=src.Select(v,q);
        Check(got.SourceIds.SequenceEqual(Enumerable.Range(0,Math.Min(k,257))),"fixed heap equal-score ID order");
        var control=src.Select(v,q with {DedicatedSelectionHeap=false});
        Check(control.SourceIds.SequenceEqual(got.SourceIds)&&got.EligibleCount==control.EligibleCount,"fixed heap capacity parity");
    }
    using var stop=new CancellationTokenSource();stop.Cancel();bool canceled=false;
    try{src.Select(v,new DynamicQuality(){DedicatedSelectionHeap=true},token:stop.Token);}catch(OperationCanceledException){canceled=true;}
    Check(canceled,"fixed heap cancellation");
    var path=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N")+".json");
    try{var q=new DynamicQuality(){FastSelection=true,DedicatedSelectionHeap=true};q.Save(path);Check(DynamicQuality.Load(path)==q,"fixed heap settings roundtrip");File.WriteAllText(path,"{}");Check(!DynamicQuality.Load(path).DedicatedSelectionHeap,"old settings use standard heap");}finally{File.Delete(path);}
}
// Paired selection-only benchmark; projection kernel fixed to Fast, same prior IDs
// and camera per pair. Alternate order, warm up both paths; no timing assertions.
if(Environment.GetEnvironmentVariable("GSPLAT_DEV7_MODEL") is {Length:>0} bench7Path) {
    var src=DynamicGaussianSource.Load(bench7Path,size:2);
    var standard=new DynamicQuality(Budget:50000){FastSelection=true,PrefetchEnabled=true};
    var fixedHeap=standard with {DedicatedSelectionHeap=true};
    var cams=Enumerable.Range(0,12).Select(i=>{
        float a=i*MathF.PI/6;var pos=new Vector3(2.4f*MathF.Sin(a),.25f,2.4f*MathF.Cos(a));
        return src.CameraFor(Matrix4x4.Identity,new SelectionView(Matrix4x4.CreateLookAt(pos,Vector3.Zero,Vector3.UnitY),90,2160,1188));
    }).ToArray();
    foreach(bool directional in new[]{false,true}) {
        var prior=src.Select(cams[0],standard).SourceIds;
        ViewSelectionResult Run(int i,DynamicQuality q,int[] before,out double ms) {
            long start=System.Diagnostics.Stopwatch.GetTimestamp();
            var r=directional?src.SelectDirectionalPrefetch(cams[i],cams[(i+1)%cams.Length],q,before):src.Select(cams[i],q,before);
            ms=System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalMilliseconds;return r;
        }
        Run(0,standard,prior,out _);Run(0,fixedHeap,prior,out _);
        double aTotal=0,bTotal=0;int pairs=0;
        for(int round=0;round<2;round++)for(int i=0;i<cams.Length;i++) {
            ViewSelectionResult a,b;double t0,t1;
            if((round+i)%2==0){a=Run(i,standard,prior,out t0);b=Run(i,fixedHeap,prior,out t1);}
            else{b=Run(i,fixedHeap,prior,out t1);a=Run(i,standard,prior,out t0);}
            Check(a.SourceIds.SequenceEqual(b.SourceIds)&&a.EligibleCount==b.EligibleCount&&a.PrefetchCount==b.PrefetchCount&&a.PrefetchCandidates==b.PrefetchCandidates&&a.DirectionalEvaluated==b.DirectionalEvaluated&&a.DirectionalExtraProjected==b.DirectionalExtraProjected,"paired heap model parity");
            Console.WriteLine(FormattableString.Invariant($"HeapBench mode={(directional?"directional":"off")} round={round} pair={i} eligible={a.EligibleCount} prefetched={a.PrefetchCount} standard_ms={t0:F3} fixed_ms={t1:F3} speedup={t0/Math.Max(t1,1e-9):F3}"));
            aTotal+=t0;bTotal+=t1;pairs++;prior=a.SourceIds;
        }
        Console.WriteLine(FormattableString.Invariant($"HeapBench summary mode={(directional?"directional":"off")} pairs={pairs} standard_mean_ms={aTotal/pairs:F3} fixed_mean_ms={bTotal/pairs:F3} speedup={aTotal/Math.Max(bTotal,1e-9):F3}"));
    }
}

// dev8: compare the new double-precision Jacobian rows against the dev7 Fast kernel.
static bool SameSelection8(ViewSelectionResult a,ViewSelectionResult b)=>
    a.SourceIds.SequenceEqual(b.SourceIds)&&a.EligibleCount==b.EligibleCount&&a.PrefetchCount==b.PrefetchCount&&
    a.PrefetchCandidates==b.PrefetchCandidates&&a.PrefetchEvaluated==b.PrefetchEvaluated&&
    a.DirectionalEvaluated==b.DirectionalEvaluated&&a.DirectionalExtraProjected==b.DirectionalExtraProjected;
{
    var rng=new Random(81708);
    float R(float lo,float hi)=>lo+(hi-lo)*(float)rng.NextDouble();
    var gs=Enumerable.Range(0,12000).Select(i=>Gaussian.Create(new Vector3(R(-8,8),R(-6,6),R(.01f,12)),
        new Vector3(R(.001f,.8f),R(.001f,.8f),R(.001f,.8f)),Quaternion.CreateFromYawPitchRoll(R(-3,3),R(-3,3),R(-3,3)),
        new Vector4(1,1,1,R(0,1)))).ToArray();
    var src=DynamicGaussianSource.FromModel(new GaussianModel(gs));
    SelectionCamera Cam(float yaw,float pitch,Vector3 position) {
        var q=Quaternion.CreateFromYawPitchRoll(yaw,pitch,.17f);
        return new(new ReferenceCamera("jacobian",640,480,510,465,position,
            Vector3.Transform(Vector3.UnitX,q),Vector3.Transform(Vector3.UnitY,q),Vector3.Transform(Vector3.UnitZ,q)),.2,200,.1f);
    }
    var current=Cam(.23f,-.13f,new Vector3(.3f,-.2f,0));var future=Cam(.51f,-.21f,new Vector3(.4f,-.2f,0));
    foreach(bool fixedHeap in new[]{false,true})foreach(int budget in new[]{1,127,5000})
    foreach(float margin in new[]{0f,.15f,.5f})foreach(float radius in new[]{1f,2f,3f}) {
        var q=new DynamicQuality(Budget:budget,Radius:radius,Margin:margin,Retention:.15f,CostPenalty:1)
            {FastSelection=true,DedicatedSelectionHeap=fixedHeap,PrefetchEnabled=true};
        var j=q with {JacobianSelection=true};var prior=src.Select(current,q).SourceIds;
        Check(SameSelection8(src.Select(current,q),src.Select(current,j)),"Jacobian initial selection parity");
        Check(SameSelection8(src.Select(current,q,prior),src.Select(current,j,prior)),"Jacobian stable selection parity");
        Check(SameSelection8(src.SelectProfiled(current,q,new SelectionProfile(),prior),src.SelectProfiled(current,j,new SelectionProfile(),prior)),"Jacobian profiled parity");
        Check(SameSelection8(src.SelectPrefetch(current,future,q,prior),src.SelectPrefetch(current,future,j,prior)),"Jacobian dual camera parity");
        Check(SameSelection8(src.SelectDirectionalPrefetch(current,future,q,prior),src.SelectDirectionalPrefetch(current,future,j,prior)),"Jacobian directional parity");
    }
    // Identical records must still be tied by source ID, even with rotated camera.
    var tie=Gaussian.Create(new Vector3(0,0,2),new Vector3(.01f),Quaternion.Identity,Vector4.One);
    var ties=DynamicGaussianSource.FromModel(new GaussianModel(Enumerable.Repeat(tie,257).ToArray()));
    foreach(bool fixedHeap in new[]{false,true}) {
        var q=new DynamicQuality(Budget:17,Retention:0,CostPenalty:0){JacobianSelection=true,DedicatedSelectionHeap=fixedHeap};
        Check(ties.Select(current,q).SourceIds.SequenceEqual(Enumerable.Range(0,17)),"Jacobian tie ID order");
        Check(SameSelection8(ties.Select(current,q),ties.Select(current,q with {FastSelection=true,JacobianSelection=false})),"Jacobian ties match Fast with old Fast flag unset");
    }
    // Exact clip limits, sigma cap and opacity thresholds with axis-aligned camera.
    var boundary= new SelectionCamera(new ReferenceCamera("boundary",640,480,500,500,Vector3.Zero,Vector3.UnitX,Vector3.UnitY,Vector3.UnitZ),.2,200,.1f);
    var edge=new List<Gaussian>();
    foreach(float x in new[]{0f,1.28f,1.664f,-2.432f,3f})foreach(float z in new[]{.199999f,.2f,.200001f,2f,200f,200.001f})
    foreach(float sigma in new[]{.001f,.192f,.383999f,.384f,.384001f})foreach(float alpha in new[]{0f,1f/255,1f})
        edge.Add(Gaussian.Create(new Vector3(x,0,z),new Vector3(sigma),Quaternion.Identity,new Vector4(1,1,1,alpha)));
    var edges=DynamicGaussianSource.FromModel(new GaussianModel(edge.ToArray()));
    var eq=new DynamicQuality(Budget:edge.Count,CostPenalty:0){FastSelection=true};
    Check(SameSelection8(edges.Select(boundary,eq),edges.Select(boundary,eq with {JacobianSelection=true})),"Jacobian clip/guard/alpha parity");
    using var stop=new CancellationTokenSource();stop.Cancel();bool canceled=false;
    try{src.Select(current,new DynamicQuality(){JacobianSelection=true},token:stop.Token);}catch(OperationCanceledException){canceled=true;}
    Check(canceled,"Jacobian cancellation");
    var path=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N")+".json");
    try {
        var q=new DynamicQuality(){FastSelection=true,JacobianSelection=true,DedicatedSelectionHeap=true};q.Save(path);
        Check(DynamicQuality.Load(path)==q&&DynamicQuality.Load(path).SelectionKernelName=="jacobian","Jacobian settings roundtrip");
        File.WriteAllText(path,"{\"FastSelection\":true}");Check(DynamicQuality.Load(path).SelectionKernelName=="fast","dev7 JSON retains Fast");
        File.WriteAllText(path,"{}");Check(DynamicQuality.Load(path).SelectionKernelName=="legacy","old JSON retains Legacy");
    }finally{File.Delete(path);}
}
// Paired selection-only A/B: same model, camera and prior IDs. Fixed heap in both arms.
// Report mismatch counts before failing the optional real-model adoption gate.
if(Environment.GetEnvironmentVariable("GSPLAT_DEV8_MODEL") is {Length:>0} bench8Path) {
    var src=DynamicGaussianSource.Load(bench8Path,size:2);
    var fast=new DynamicQuality(Budget:50000){FastSelection=true,DedicatedSelectionHeap=true,PrefetchEnabled=true};
    var jacobian=fast with {JacobianSelection=true};
    var cams=Enumerable.Range(0,12).Select(i=>{
        float a=i*MathF.PI/6;var pos=new Vector3(2.4f*MathF.Sin(a),.25f,2.4f*MathF.Cos(a));
        return src.CameraFor(Matrix4x4.Identity,new SelectionView(Matrix4x4.CreateLookAt(pos,Vector3.Zero,Vector3.UnitY),90,2160,1188));
    }).ToArray();
    int mismatches=0;
    foreach(string mode in new[]{"off","directional","dual"}) {
        var prior=src.Select(cams[0],fast).SourceIds;
        ViewSelectionResult Run(int i,DynamicQuality q,int[] before,out double ms) {
            long start=System.Diagnostics.Stopwatch.GetTimestamp();
            var r=mode=="directional"?src.SelectDirectionalPrefetch(cams[i],cams[(i+1)%cams.Length],q,before):
                mode=="dual"?src.SelectPrefetch(cams[i],cams[(i+1)%cams.Length],q,before):src.Select(cams[i],q,before);
            ms=System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalMilliseconds;return r;
        }
        for(int i=0;i<2;i++){Run(i,fast,prior,out _);Run(i,jacobian,prior,out _);}
        double aTotal=0,bTotal=0;int pairs=0,modeMismatches=0;
        for(int round=0;round<2;round++)for(int i=0;i<cams.Length;i++) {
            ViewSelectionResult a,b;double t0,t1;
            if((round+i)%2==0){a=Run(i,fast,prior,out t0);b=Run(i,jacobian,prior,out t1);}
            else{b=Run(i,jacobian,prior,out t1);a=Run(i,fast,prior,out t0);}
            bool same=SameSelection8(a,b);if(!same){mismatches++;modeMismatches++;}
            int onlyFast=same?0:a.SourceIds.Except(b.SourceIds).Count(),onlyJacobian=same?0:b.SourceIds.Except(a.SourceIds).Count();
            Console.WriteLine(FormattableString.Invariant($"JacobianBench mode={mode} round={round} pair={i} parity={same} only_fast={onlyFast} only_jacobian={onlyJacobian} eligible_fast={a.EligibleCount} eligible_jacobian={b.EligibleCount} prefetched_fast={a.PrefetchCount} prefetched_jacobian={b.PrefetchCount} fast_ms={t0:F3} jacobian_ms={t1:F3} speedup={t0/Math.Max(t1,1e-9):F3}"));
            aTotal+=t0;bTotal+=t1;pairs++;prior=a.SourceIds;
        }
        Console.WriteLine(FormattableString.Invariant($"JacobianBench summary mode={mode} pairs={pairs} mismatches={modeMismatches} fast_mean_ms={aTotal/pairs:F3} jacobian_mean_ms={bTotal/pairs:F3} speedup={aTotal/Math.Max(bTotal,1e-9):F3}"));
    }
    Check(mismatches==0,"paired Jacobian model exact selection parity");
}
