using System.Numerics;
using System.Text;
using GaussianSplat.Core;

static void Check(bool ok,string name) { if(!ok) throw new Exception("FAIL: "+name); Console.WriteLine("PASS: "+name); }
static bool Near(float a,float b)=>Math.Abs(a-b)<1e-5f;
var summon0=GaussianSummoning.Evaluate(0,-.2f,.8f);
var summon1=GaussianSummoning.Evaluate(1.5,-.2f,.8f);
var summon2=GaussianSummoning.Evaluate(3,-.2f,.8f);
var summon3=GaussianSummoning.Evaluate(4,-.2f,.8f);
Check(summon0.Clip && summon0.OffsetY<-.8f && Near(summon0.CircleOpacity,1),"summon begins below plane");
Check(summon1.Clip && summon1.OffsetY>summon0.OffsetY && summon1.OffsetY<summon2.OffsetY,"summon monotonic rise");
Check(!summon2.Clip && Near(summon2.OffsetY,.2f) && !summon2.Complete,"summon rests on plane");
Check(summon3.Complete && Near(summon3.CircleOpacity,0),"summon fade completion");
var appearance=new GaussianAppearance(.5f,new Vector4(0,2,0,-4));
Check(appearance.ClipEnabled && Near(appearance.Plane.Y,1) && Near(appearance.Plane.W,-2) && Near(appearance.Opacity,.5f),"world plane normalization");
Check(!GaussianAppearance.Normal.ClipEnabled && Near(GaussianAppearance.Normal.Opacity,1),"normal appearance unchanged");
try { _=new GaussianAppearance(1,new Vector4(0,0,0,1)); throw new Exception("Accepted zero plane"); } catch(ArgumentException) {}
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
foreach(var (name,count) in new[]{("torus-static.glb",5000),("torus-animated.glb",5000),("robot-animated.glb",6000)})
    Check(ViewerModelCount.TryRead(Path.Combine(sampleDir,name))==count,"GLB picker metadata count: "+name);
string pickerTmp=Path.Combine(Path.GetTempPath(),"gs-count-"+Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(pickerTmp);
try {
    string path=Path.Combine(pickerTmp,"test.PLY");
    File.WriteAllText(path,"ply\r\nformat binary_little_endian 1.0\r\ncomment metadata only\r\nelement vertex 1048576\r\nproperty float x\r\nend_header\r\n");
    Check(ViewerModelCount.TryRead(path)==1048576,"PLY source count without payload");
    File.WriteAllText(path,"ply\nformat ascii 1.0\nelement vertex 5\nelement vertex 6\nend_header\n");
    Check(ViewerModelCount.TryRead(path)==null,"duplicate PLY vertex count");
    File.WriteAllText(path,"ply\nformat ascii 1.0\nelement vertex 5\ncomment "+new string('x',300000)+"\nend_header\n");
    Check(ViewerModelCount.TryRead(path)==null,"bounded PLY metadata");
    path=Path.Combine(pickerTmp,"test.splat");File.WriteAllBytes(path,new byte[32*42]);
    Check(ViewerModelCount.TryRead(path)==42,"SPLAT count by length");
    File.WriteAllBytes(path,new byte[33]);Check(ViewerModelCount.TryRead(path)==null,"invalid SPLAT length");
    path=Path.Combine(pickerTmp,"test.glb");File.WriteAllBytes(path,new byte[20]);
    Check(ViewerModelCount.TryRead(path)==null,"bad GLB header");
    path=Path.Combine(pickerTmp,"bad.spz");File.WriteAllBytes(path,new byte[32]);
    Check(ViewerModelCount.TryRead(path)==null,"bad SPZ header");
    Check(ViewerModelCount.TryRead(Path.Combine(pickerTmp,"missing.ply"))==null,"missing metadata file");
} finally {Directory.Delete(pickerTmp,true);}
Console.WriteLine("PASS: bounded model picker counts (PLY, SPLAT, GLB and invalid files).");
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

PredictionSmoke.Run();
PrefetchSmoke.Run();
FastKernelSmoke.Run();
FixedHeapSmoke.Run();
JacobianSmoke.Run();
SceneCoverageSmoke.Run();
LiveTileSmoke.Run();
SceneScaleSmoke.Run();

// v0.2.1-dev1: exact bounded importance, canonical screen selection, and opt-in settings.
{
    var expSource=DynamicGaussianSource.FromModel(new GaussianModel(new[]{
        Gaussian.Create(new(-.25f,0,0),new(.02f),Quaternion.Identity,Vector4.One),
        Gaussian.Create(new(0,0,0),new(.08f),Quaternion.Identity,Vector4.One),
        Gaussian.Create(new(.25f,0,0),new(.08f),Quaternion.Identity,Vector4.One),
        Gaussian.Create(new(.1f,.2f,0),new(.04f),Quaternion.Identity,new(1,1,1,.5f))}));
    var expQuality=DynamicQuality.ViewerDefaults(2);
    Check(expSource.ImportanceIds(1).SequenceEqual(new[]{1}),"dev1 importance stable tie");
    Check(expSource.ImportanceIds(2).SequenceEqual(new[]{1,2})&&expSource.ImportanceIds(2,false).SequenceEqual(new[]{1,2}),"dev1 importance heap parity");
    Check(ObjectExperiment.Select(expSource,ObjectSelectionMode.Uniform,expQuality).Ids.SequenceEqual(new[]{0,2}),"dev1 uniform parity");
    var expFixed=ObjectExperiment.Select(expSource,ObjectSelectionMode.FixedScreenArea,expQuality);
    Check(expFixed.Ids.Length==2&&expFixed.Ids.SequenceEqual(ObjectExperiment.Select(expSource,ObjectSelectionMode.FixedScreenArea,expQuality,180).Ids),"dev1 fixed screen canonical view");
    var expFull=ObjectExperiment.Select(expSource,ObjectSelectionMode.Full,expQuality with {Budget=4});
    Check(expFull.Ids.SequenceEqual(new[]{0,1,2,3}),"dev1 full within budget");
    bool rejected=false;try{ObjectExperiment.Select(expSource,ObjectSelectionMode.Full,expQuality);}catch(InvalidOperationException){rejected=true;}
    Check(rejected,"dev1 reject over-budget full");
    var expCam=ObjectExperiment.Camera(expSource);var expSel=ObjectExperiment.SelectionViewFor(expSource,expCam);
    Check(Vector3.Distance(expSource.Normalization.Point(expSel.Camera.Position),expCam.Position)<1e-5f,"dev1 camera normalization roundtrip");
    rejected=false;try{expSource.ImportanceIds(2,token:new CancellationToken(true));}catch(OperationCanceledException){rejected=true;}
    Check(rejected,"dev1 cancelled importance");
    var expDir=Path.Combine(Path.GetTempPath(),"gs-exp-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(expDir);
    try {
        Check(ObjectExperiment.LoadOptional(expDir)==null,"dev1 missing settings preserves defaults");
        var expFile=Path.Combine(expDir,ObjectExperiment.FileName);
        File.WriteAllText(expFile,"{\"Mode\":\"Importance\",\"MatchDynamicGuard\":true}");
        Check(ObjectExperiment.LoadOptional(expDir)==new ObjectExperiment(ObjectSelectionMode.Importance,true),"dev1 settings roundtrip");
        var expPly=Path.Combine(expDir,"test.ply");File.WriteAllText(expPly,ascii);
        var expOriginal=ViewerModelData.Load(expPly,ViewerRenderMode.Fixed,1);
        var expUniform=ViewerModelData.LoadExperimental(expPly,DynamicQuality.ViewerDefaults(1),new ObjectExperiment());
        Check(expOriginal.Model!.Splats.SequenceEqual(expUniform.Model!.Splats)&&expOriginal.Normalization==expUniform.Normalization,"dev1 default fixed exact parity");
        File.WriteAllText(expFile,"{\"Mode\":\"bogus\"}");rejected=false;try{ObjectExperiment.LoadOptional(expDir);}catch(System.Text.Json.JsonException){rejected=true;}
        Check(rejected,"dev1 invalid settings rejected");
    } finally {Directory.Delete(expDir,true);}
}

// v0.2.1-dev2: view-independent area ranking, bounded heap and load integration.
{
    var flat=Gaussian.Create(new(.1f,0,0),new(2,2,.1f),Quaternion.Identity,Vector4.One);
    var sphere=Gaussian.Create(Vector3.Zero,Vector3.One,Quaternion.Identity,Vector4.One);
    var src=DynamicGaussianSource.FromModel(new GaussianModel(new[]{sphere,flat}));
    var q=DynamicQuality.ViewerDefaults(1);
    Check(ObjectExperiment.Select(src,ObjectSelectionMode.Importance,q).Ids.SequenceEqual(new[]{0}),"dev2 volume prefers sphere");
    Check(ObjectExperiment.Select(src,ObjectSelectionMode.ImportanceArea,q).Ids.SequenceEqual(new[]{0}),"dev2 volume power prefers sphere");
    Check(ObjectExperiment.Select(src,ObjectSelectionMode.SurfaceArea,q).Ids.SequenceEqual(new[]{1}),"dev2 area prefers thin surface");
    var faint=Gaussian.Create(Vector3.Zero,Vector3.One,Quaternion.Identity,new(1,1,1,.1f));
    var compact=Gaussian.Create(new(.1f,0,0),new(.5f),Quaternion.Identity,new(1,1,1,.6f));
    var opacitySource=DynamicGaussianSource.FromModel(new GaussianModel(new[]{faint,compact}));
    Check(ObjectExperiment.Select(opacitySource,ObjectSelectionMode.Importance,q).Ids.SequenceEqual(new[]{0}),"dev2 opacity-volume tradeoff");
    Check(ObjectExperiment.Select(opacitySource,ObjectSelectionMode.ImportanceArea,q).Ids.SequenceEqual(new[]{1}),"dev2 opacity-area tradeoff");
    var rotatedFlat=Gaussian.Create(flat.Center,new(2,2,.1f),Quaternion.CreateFromYawPitchRoll(.7f,.9f,.2f),Vector4.One);
    var rotatedSource=DynamicGaussianSource.FromModel(new GaussianModel(new[]{sphere,rotatedFlat}));
    var tieSource=DynamicGaussianSource.FromModel(new GaussianModel(new[]{sphere,sphere,flat,flat}));
    var rng=new Random(712);
    var sizes=Enumerable.Range(0,1024).Select(_=>new Vector3(.001f+(float)rng.NextDouble(),.001f+(float)rng.NextDouble(),.001f+(float)rng.NextDouble())).ToArray();
    var gs=sizes.Select((s,i)=>Gaussian.Create(new(i*.001f,0,0),s,Quaternion.CreateFromYawPitchRoll(i*.37f,i*.22f,i*.19f),new(1,1,1,.01f+(float)rng.NextDouble()*.99f))).ToArray();
    var randomSource=DynamicGaussianSource.FromModel(new GaussianModel(gs));
    foreach(var mode in new[]{ObjectSelectionMode.ImportanceArea,ObjectSelectionMode.SurfaceArea}) {
        double Oracle(int i) { var s=sizes[i]; double a=s.X,b=s.Y,c=s.Z;return gs[i].Rgba.W*(mode==ObjectSelectionMode.ImportanceArea?Math.Pow(a*b*c,2.0/3.0):a*b+b*c+c*a); }
        int[] expected=Enumerable.Range(0,gs.Length).OrderByDescending(Oracle).ThenBy(i=>i).Take(57).Order().ToArray();
        var quality=q with {Budget=57};
        Check(ObjectExperiment.Select(randomSource,mode,quality).Ids.SequenceEqual(expected),$"dev2 {mode} oracle top-K");
        Check(ObjectExperiment.Select(randomSource,mode,quality with {DedicatedSelectionHeap=false}).Ids.SequenceEqual(expected),$"dev2 {mode} standard heap parity");
        Check(ObjectExperiment.Select(randomSource,mode,quality,180).Ids.SequenceEqual(expected),$"dev2 {mode} yaw independent");
        Check(ObjectExperiment.Select(src,mode,q).Ids.SequenceEqual(ObjectExperiment.Select(rotatedSource,mode,q).Ids),$"dev2 {mode} axis rotation invariant");
        Check(ObjectExperiment.Select(tieSource,mode,q).Ids.SequenceEqual(new[]{mode==ObjectSelectionMode.SurfaceArea?2:0}),$"dev2 {mode} source-order ties");
        Check(ObjectExperiment.Select(src,mode,q with {Budget=2}).Ids.SequenceEqual(new[]{0,1}),$"dev2 {mode} full within budget");
        bool cancelled=false;try{ObjectExperiment.Select(src,mode,q,token:new CancellationToken(true));}catch(OperationCanceledException){cancelled=true;}
        Check(cancelled,$"dev2 {mode} cancellation");
    }
    string dev2Dir=Path.Combine(Path.GetTempPath(),"gs-dev2-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(dev2Dir);
    try {
        string settings=Path.Combine(dev2Dir,ObjectExperiment.FileName),ply=Path.Combine(dev2Dir,"test.ply");File.WriteAllText(ply,ascii);
        foreach(var mode in new[]{ObjectSelectionMode.ImportanceArea,ObjectSelectionMode.SurfaceArea}) {
            File.WriteAllText(settings,"{\"Mode\":\""+mode+"\",\"MatchDynamicGuard\":false}");
            var exp=ObjectExperiment.LoadOptional(dev2Dir)!;
            var loaded=ViewerModelData.LoadExperimental(ply,q,exp);
            Check(exp.Mode==mode&&loaded.Experiment==exp&&loaded.Mode==ViewerRenderMode.Fixed&&loaded.Source==null&&loaded.Count==1,$"dev2 {mode} fixed load and source release");
            Check(loaded.Normalization==ViewerModelData.Load(ply,ViewerRenderMode.Fixed,1).Normalization,$"dev2 {mode} full-source normalization");
        }
    } finally {Directory.Delete(dev2Dir,true);}
}

// v0.2.1-dev3: default Object is SurfaceArea without experiment flag; generic API unchanged.
{
    string path=Path.Combine(Path.GetTempPath(),"gs-dev3-"+Guid.NewGuid().ToString("N")+".ply");
    try {
        File.WriteAllText(path,ascii);
        var q=DynamicQuality.ViewerDefaults(1);
        var actual=ViewerModelData.LoadObject(path,q);
        var reference=ViewerModelData.LoadExperimental(path,q,new ObjectExperiment(ObjectSelectionMode.SurfaceArea));
        Check(actual.ObjectSelection==ObjectSelectionMode.SurfaceArea&&actual.Experiment==null&&actual.Mode==ViewerRenderMode.Fixed&&actual.Source==null,"dev3 production fixed mode");
        Check(actual.Model!.Splats.SequenceEqual(reference.Model!.Splats)&&actual.Normalization==reference.Normalization,"dev3 default matches SurfaceArea experiment");
        var adaptive=ViewerModelData.LoadObject(path,q with {AdaptiveObjectSelection=true});
        var adaptiveReference=ViewerModelData.LoadExperimental(path,q,new ObjectExperiment(ObjectSelectionMode.LocalCoverageFineAdaptive));
        Check(adaptive.ObjectSelection==ObjectSelectionMode.LocalCoverageFineAdaptive&&adaptive.Experiment==null&&adaptive.Model!.Splats.SequenceEqual(adaptiveReference.Model!.Splats),"dev11 production adaptive matches experiment");
        var fullAdaptive=ViewerModelData.LoadObject(path,q with {Budget=10,AdaptiveObjectSelection=true});
        var full=ViewerModelData.LoadObject(path,q with {Budget=10});
        Check(fullAdaptive.Model!.Splats.SequenceEqual(full.Model!.Splats),"dev11 full Object attributes unchanged");
        var legacy=ViewerModelData.Load(path,ViewerRenderMode.Fixed,10);
        Check(full.Count==full.ValidCount&&full.Model!.Splats.SequenceEqual(legacy.Model!.Splats),"dev3 all valid records within budget");
        Check(legacy.ObjectSelection==null&&legacy.Experiment==null,"dev3 library fixed unchanged");
        var scene=ViewerModelData.Load(path,ViewerRenderMode.Dynamic,1);
        Check(scene.Mode==ViewerRenderMode.Dynamic&&scene.Source!=null&&scene.ObjectSelection==null,"dev3 Scene still Dynamic");
    } finally { File.Delete(path); }
}

// v0.2.3-dev2: coverage experiments are fixed selections, not production defaults.
{
    var modes=new[]{ObjectSelectionMode.SpatialSurfaceArea,ObjectSelectionMode.LocalCoverage,ObjectSelectionMode.LocalCoverageFine,ObjectSelectionMode.LocalCoverageUltraFine};
    var q=DynamicQuality.ViewerDefaults(4);
    Gaussian Make(float x,float size,float alpha=1)=>Gaussian.Create(new(x,0,0),new(size),Quaternion.Identity,new(1,1,1,alpha));
    // Many identical large Gaussians at one position; smaller Gaussians elsewhere.
    var clustered=Enumerable.Repeat(Make(0,1),10).Concat(new[]{Make(1,.9f),Make(2,.8f),Make(3,.7f)}).ToArray();
    var src=DynamicGaussianSource.FromModel(new GaussianModel(clustered));
    Check(ObjectExperiment.Select(src,ObjectSelectionMode.SurfaceArea,q).Ids.SequenceEqual(new[]{0,1,2,3}),"v023 SurfaceArea baseline concentrates");
    Check(ObjectExperiment.Select(src,ObjectSelectionMode.SpatialSurfaceArea,q).Ids.SequenceEqual(new[]{0,1,2,10}),"v023 spatial representative then global fill");
    foreach(var mode in modes.Skip(1))
        Check(ObjectExperiment.Select(src,mode,q).Ids.SequenceEqual(new[]{0,1,10,11}),$"v023 {mode} local rank penalty");
    var same=DynamicGaussianSource.FromModel(new GaussianModel(Enumerable.Repeat(Make(0,1),11).ToArray()));
    var zero=DynamicGaussianSource.FromModel(new GaussianModel(Enumerable.Repeat(Make(0,1,0),11).ToArray()));
    var rng=new Random(1234);
    var spatialRandom=Enumerable.Range(0,2048).Select(i=>Gaussian.Create(new(rng.Next(16)/16f,rng.Next(4)/4f,rng.Next(9)/9f),
        new(.001f+(float)rng.NextDouble()*.1f,.001f+(float)rng.NextDouble()*.1f,.001f+(float)rng.NextDouble()*.1f),Quaternion.Identity,new(1,1,1,1))).ToArray();
    var randomSource=DynamicGaussianSource.FromModel(new GaussianModel(spatialRandom));
    // Independent LINQ full-sort oracle (not the bounded heap or compact sorted array).
    int[] Oracle(ObjectSelectionMode mode,int budget) {
        int grid=mode==ObjectSelectionMode.LocalCoverageUltraFine?256:mode==ObjectSelectionMode.LocalCoverageFine?128:64;
        var lo=spatialRandom.Select(g=>g.Center).Aggregate(Vector3.Min);var hi=spatialRandom.Select(g=>g.Center).Aggregate(Vector3.Max);
        double span=Math.Max((double)hi.X-lo.X,Math.Max((double)hi.Y-lo.Y,(double)hi.Z-lo.Z));
        int Axis(float x,float min)=>Math.Clamp((int)(((double)x-min)*(grid/span)),0,grid-1);
        int Cell(int i){var c=spatialRandom[i].Center;return (Axis(c.X,lo.X)*grid+Axis(c.Y,lo.Y))*grid+Axis(c.Z,lo.Z);}
        // With identity rotation, axes are orthogonal and principal-plane areas are products.
        double Score(int i){var g=spatialRandom[i];double x=g.AxisX.X,y=g.AxisY.Y,z=g.AxisZ.Z;return g.Rgba.W*(x*y+y*z+z*x);}
        var groups=Enumerable.Range(0,spatialRandom.Length).GroupBy(Cell).Select(g=>g.OrderByDescending(Score).ThenBy(i=>i).ToArray()).ToArray();
        var local=groups.SelectMany(g=>g.Select((id,rank)=>(Id:id,Score:Score(id)/(rank+1)))).OrderByDescending(x=>x.Score).ThenBy(x=>x.Id).Select(x=>x.Id).ToArray();
        if(mode!=ObjectSelectionMode.SpatialSurfaceArea)return local.Take(budget).Order().ToArray();
        int reserve=(budget+1)/2;
        var chosen=groups.Select(g=>g[0]).OrderByDescending(Score).ThenBy(i=>i).Take(reserve).ToHashSet();
        chosen.UnionWith(local.Where(i=>!chosen.Contains(i)).Take(reserve-chosen.Count).ToArray());
        chosen.UnionWith(Enumerable.Range(0,spatialRandom.Length).OrderByDescending(Score).ThenBy(i=>i).Where(i=>!chosen.Contains(i)).Take(budget-chosen.Count).ToArray());
        return chosen.Order().ToArray();
    }
    foreach(var mode in modes) {
        foreach(int budget in new[]{1,57,1000,2047,2048}) {
            var quality=q with {Budget=budget};
            var ids=ObjectExperiment.Select(randomSource,mode,quality).Ids;
            Check(ids.Length==budget&&ids.Distinct().Count()==budget&&ids.SequenceEqual(ids.Order())&&ids.All(i=>i>=0&&i<spatialRandom.Length),$"v023 {mode} exact sorted unique IDs {budget}");
            Check(ids.SequenceEqual(Oracle(mode,budget)),$"v023 {mode} full-sort oracle {budget}");
            Check(ids.SequenceEqual(ObjectExperiment.Select(randomSource,mode,quality with {DedicatedSelectionHeap=false},180).Ids),$"v023 {mode} heap parity and yaw independence {budget}");
        }
        Check(ObjectExperiment.Select(same,mode,q).Ids.SequenceEqual(new[]{0,1,2,3}),$"v023 {mode} degenerate bounds and ties");
        Check(ObjectExperiment.Select(zero,mode,q).Ids.SequenceEqual(new[]{0,1,2,3}),$"v023 {mode} zero scores");
        bool cancelled=false;try{ObjectExperiment.Select(src,mode,q,token:new CancellationToken(true));}catch(OperationCanceledException){cancelled=true;}
        Check(cancelled,$"v023 {mode} cancellation");
    }
    string spatialDir=Path.Combine(Path.GetTempPath(),"gs-v023-dev2-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(spatialDir);
    try {
        string path=Path.Combine(spatialDir,"test.ply");File.WriteAllText(path,ascii);
        foreach(var mode in modes) {
            File.WriteAllText(Path.Combine(spatialDir,ObjectExperiment.FileName),"{\"Mode\":\""+mode+"\",\"MatchDynamicGuard\":false}");
            var exp=ObjectExperiment.LoadOptional(spatialDir)!;
            var loaded=ViewerModelData.LoadExperimental(path,q with {Budget=1},exp);
            Check(exp.Mode==mode&&loaded.Mode==ViewerRenderMode.Fixed&&loaded.Source==null&&loaded.Count==1&&loaded.ObjectSelection==mode,$"v023 {mode} fixed load and full-source release");
            Check(loaded.Normalization==ViewerModelData.LoadObject(path,q with {Budget=1}).Normalization,$"v023 {mode} normalization unchanged");
        }
        Check(ViewerModelData.LoadObject(path,q with {Budget=1}).ObjectSelection==ObjectSelectionMode.SurfaceArea,"v023 default Object unchanged");
        Check(ViewerModelData.Load(path,ViewerRenderMode.Dynamic,1).Mode==ViewerRenderMode.Dynamic,"v023 Scene unchanged");
    } finally {Directory.Delete(spatialDir,true);}
}

// v0.2.3-dev3: identical selected IDs, scale attributes only, no correction at Full.
{
    var q=DynamicQuality.ViewerDefaults(2);
    var g=Gaussian.Create(Vector3.Zero,new(.1f,.2f,.01f),Quaternion.Identity,new(.2f,.5f,.7f,.8f));
    var splats=Enumerable.Repeat(g,8).ToArray();
    var src=DynamicGaussianSource.FromModel(new GaussianModel(splats));
    var ids=ObjectExperiment.Select(src,ObjectSelectionMode.LocalCoverageFine,q).Ids;
    var baseline=src.CreateModel(ids);
    var cases=new[]{(ObjectSelectionMode.LocalCoverageFineScale125,1.25f,false),
        (ObjectSelectionMode.LocalCoverageFineScale150,1.5f,false),
        (ObjectSelectionMode.LocalCoverageFineScale200,2f,false),
        (ObjectSelectionMode.LocalCoverageFineAdaptive,2f,false),
        (ObjectSelectionMode.LocalCoverageFineTangential,2f,true)};
    foreach(var (mode,factor,tangent) in cases) {
        var actual=ObjectExperiment.Select(src,mode,q).Ids;
        Check(actual.SequenceEqual(ids),$"dev3 {mode} uses identical Fine IDs");
        var corrected=src.CreateObjectModel(actual,mode);
        for(int i=0;i<corrected.Splats.Length;i++) {
            var a=baseline.Splats[i];var b=corrected.Splats[i];
            Check(a.Center==b.Center&&a.Rgba==b.Rgba&&b.AxisX==a.AxisX*factor&&b.AxisY==a.AxisY*factor&&b.AxisZ==a.AxisZ*(tangent?1:factor),$"dev3 {mode} only scales intended axes");
        }
        var all=ViewerRenderPolicy.FixedIds(src.Count,src.Count);
        Check(src.CreateObjectModel(all,mode).Splats.SequenceEqual(src.CreateModel(all).Splats),$"dev3 {mode} Full untouched");
        Check(src.CreateModel(ids).Splats.SequenceEqual(baseline.Splats),$"dev3 {mode} source untouched");
        bool cancelled=false;try{src.CreateObjectModel(ids,mode,new CancellationToken(true));}catch(OperationCanceledException){cancelled=true;}
        Check(cancelled,$"dev3 {mode} cancellation");
    }
    // No global scale or guard changes; equal local mass in an isolated cell means factor 1.
    var sparse=DynamicGaussianSource.FromModel(new GaussianModel(new[]{g,g with {Center=new Vector3(10,0,0)}}));
    var single=new[]{0};
    Check(sparse.CreateObjectModel(single,ObjectSelectionMode.LocalCoverageFineAdaptive).Splats.SequenceEqual(sparse.CreateModel(single).Splats),"dev3 isolated retained region remains unchanged");
}

// dev9: covariance moments, deterministic reduction, conservative pairing and stable normalization.
{
    var a=Gaussian.Create(new(-.05f,0,0),new(.1f,.1f,.01f),Quaternion.Identity,new(.5f,.5f,.5f,.3f));
    var b=a with {Center=new(.05f,0,0)};
    // Fit bounds yield a grid finer than this separation; include far, incompatible anchors
    // so the compatible pair is in one cell in a later offset pass.
    var anchors=new[]{a with {Center=new(-50,0,0),Rgba=new(1,0,0,1)},a with {Center=new(50,0,0),Rgba=new(0,1,0,1)}};
    var input=new GaussianModel(new[]{a,b,anchors[0],anchors[1]},8);
    var reduced=SceneGaussianMerge.Reduce(input,3,out var stats);
    Check(stats.Input==4&&stats.Output==3&&stats.Target==3&&reduced.SourceCount==8,"dev9 bounded pair reduction and original count");
    var g=reduced.Splats[0];
    float Cov(Vector3 u,Vector3 v)=>Vector3.Dot(g.AxisX,u)*Vector3.Dot(g.AxisX,v)+Vector3.Dot(g.AxisY,u)*Vector3.Dot(g.AxisY,v)+Vector3.Dot(g.AxisZ,u)*Vector3.Dot(g.AxisZ,v);
    Check(g.Center.Length()<1e-6f&&Near(Cov(Vector3.UnitX,Vector3.UnitX),.0125f)&&Near(Cov(Vector3.UnitY,Vector3.UnitY),.01f)&&Near(Cov(Vector3.UnitZ,Vector3.UnitZ),.0001f),"dev9 equal-weight covariance moment");
    Check(Near(Cov(Vector3.UnitX,Vector3.UnitY),0)&&Near(Cov(Vector3.UnitX,Vector3.UnitZ),0)&&g.Rgba.W>=.3f&&g.Rgba.W<=1,"dev9 orthogonal covariance and alpha bounds");
    var again=SceneGaussianMerge.Reduce(input,3,out var repeat);
    Check(again.Splats.SequenceEqual(reduced.Splats)&&repeat.Sha256==stats.Sha256&&input.Splats[0]==a&&input.Splats[1]==b,"dev9 deterministic and nonmutating");
    var source=DynamicGaussianSource.FromModel(input,8);var smaller=source.MergeSceneExperiment(75,out _);
    Check(smaller.Normalization==source.Normalization&&smaller.Minimum==source.Minimum&&smaller.Maximum==source.Maximum,"dev9 unchanged source transform");
    var red=a with {Rgba=new(1,0,0,.3f)};var blue=a with {Rgba=new(0,0,1,.3f)};
    Check(SceneGaussianMerge.Reduce(new GaussianModel(new[]{red,blue}),1,out _).Splats.Length==2,"dev9 color edge not merged");
    var back=a with {Center=a.Center+new Vector3(0,0,.05f)};
    Check(SceneGaussianMerge.Reduce(new GaussianModel(new[]{a,back}),1,out _).Splats.Length==2,"dev9 distinct depth layer not merged");
    bool cancelled=false;try{SceneGaussianMerge.Reduce(input,3,out _,new CancellationToken(true));}catch(OperationCanceledException){cancelled=true;}
    Check(cancelled,"dev9 cancellation");
}

// dev10: projected opacity overlap, bounded diagnostics, and nonmutating repeatability.
{
    var a=Gaussian.Create(Vector3.Zero,new(.1f,.1f,.01f),Quaternion.Identity,new(.5f,.5f,.5f,.5f));
    var input=new GaussianModel(new[]{a,a});
    var old=SceneGaussianMerge.Reduce(input,1,out var legacy);
    var overlap=SceneGaussianMerge.Reduce(input,1,SceneMergePolicy.Overlap,out var stats);
    Check(old.Splats.Length==1&&Near(old.Splats[0].Rgba.W,1)&&overlap.Splats.Length==1&&Near(overlap.Splats[0].Rgba.W,.875f),"dev10 coincident planar pair integrated alpha");
    Check(stats.Probes==1&&stats.Rejections!.Sum()==0&&stats.AlphaClamped==0&&stats.Policy==SceneMergePolicy.Overlap,"dev10 accepted probe accounting");
    var mixed=new GaussianModel(new[]{a,a with {Rgba=new(1,0,0,.5f)}});
    var unchanged=SceneGaussianMerge.Reduce(mixed,1,SceneMergePolicy.Wide,out var rejected);
    Check(unchanged.Splats.SequenceEqual(mixed.Splats)&&rejected.EarlyStopped&&rejected.Passes==4&&rejected.Rejections![(int)SceneMergeRejection.Color]==4&&rejected.Probes==4,"dev10 early stop and rejection accounting");
    var repeated=SceneGaussianMerge.Reduce(input,1,SceneMergePolicy.Overlap,out var again);
    Check(repeated.Splats.SequenceEqual(overlap.Splats)&&again.Sha256==stats.Sha256&&input.Splats.All(g=>g==a),"dev10 deterministic and nonmutating overlap");
    var many=new GaussianModel(Enumerable.Repeat(a,32).ToArray());
    var compact=SceneGaussianMerge.Reduce(many,8,SceneMergePolicy.Wide,out var wide);
    Check(compact.Splats.Length>=8&&wide.Probes==wide.Rejections!.Sum()+wide.Input-wide.Output&&compact.Splats.All(g=>g.Rgba.W>0&&g.Rgba.W<=1),"dev10 multipass compaction accounting");
}
