using System.Numerics;
using GaussianSplat.Core;
using GaussianSplat.StereoKit;

static void Check(bool ok,string name) { if(!ok)throw new Exception(name); }
static void Reject(Action action) {
    try { action(); } catch(ArgumentException) { return; }
    throw new Exception("Invalid budget accepted");
}
// Actual viewer preset policy, with no StereoKit/GPU dependency.
foreach(bool xr in new[]{false,true}) {
    var fast=ViewerQualityPresets.Create(ViewerQualityPreset.Fast,xr);
    var balanced=ViewerQualityPresets.Create(ViewerQualityPreset.Balanced,xr);
    var high=ViewerQualityPresets.Create(ViewerQualityPreset.High,xr);
    Check(fast.Budget==30_000&&balanced.Budget==50_000&&high.Budget==100_000,"preset budgets");
    Check(fast.RenderScale==(xr ? .60f : 1f)&&balanced.RenderScale==(xr ? .75f : 1f)&&high.RenderScale==(xr ? .75f : 1f),"preset render scales");
    foreach(var q in new[]{fast,balanced,high}) {
        q.Validate();
        Check(q.SceneSelection==SceneSelectionMode.AdaptiveRoundedRect&&q.AdaptiveObjectSelection,"v0.2.3 viewer algorithms");
        Check(q.Radius==2&&q.IntervalSeconds==.2f&&q.PrefetchEnabled&&q.DirectionalPrefetch&&q.JacobianSelection&&q.DedicatedSelectionHeap&&!q.ProfileSelection,"common preset algorithm");
        Check(q.PrefetchFraction==.10f&&q.PredictionGain==.75f&&q.Enabled&&q.StaticShader&&q.TightBounds,"common preset tuning");
        string file=Path.Combine(Path.GetTempPath(),Guid.NewGuid()+".json");
        try{q.Save(file);Check(DynamicQuality.Load(file)==q,"preset settings roundtrip");}finally{File.Delete(file);}
    }
    Check(ViewerQualityPresets.Name(fast,xr)=="Fast"&&ViewerQualityPresets.Name(balanced,xr)=="Balanced"&&ViewerQualityPresets.Name(high,xr)=="High","preset names");
    Check(ViewerQualityPresets.Name(balanced with {JacobianSelection=false},xr)=="Custom","legacy/custom kernel not mislabelled");
    Check(ViewerQualityPresets.Name(balanced with {Budget=12345},xr)=="Custom","explicit override not mislabelled");
    Check(ViewerQualityPresets.SceneCap(fast,xr)==75_000&&ViewerQualityPresets.SceneCap(balanced,xr)==75_000&&ViewerQualityPresets.SceneCap(high,xr)==125_000,"scene headroom");
    Check(ViewerQualityPresets.SceneCap(balanced with {Budget=200_000},xr)==200_000,"custom scene cap");
    Check(ViewerSceneBudget.Remaining(ViewerQualityPresets.SceneCap(high,xr),0,high.Budget,true)==25_000,"High leaves object headroom");
    Check(ViewerStartupQuality.Default(xr)==high,"new install default");
    var oldFast=DynamicQuality.ViewerDefaults(30_000,xr ? .60f : 1f);
    var oldBalanced=DynamicQuality.ViewerDefaults(50_000,xr ? .70f : 1f);
    var oldHigh=DynamicQuality.ViewerDefaults(75_000,1f);
    Check(ViewerStartupQuality.Upgrade(oldFast,xr)==fast,"old fast preserves low budget");
    Check(ViewerStartupQuality.Upgrade(oldBalanced,xr)==high&&ViewerStartupQuality.Upgrade(oldHigh,xr)==high,"upgrade exact old presets");
    var custom=oldBalanced with {Radius=1.5f,SceneSelection=SceneSelectionMode.Weight4};
    Check(ViewerStartupQuality.Upgrade(custom,xr)==custom,"custom settings retained");
    Check(ViewerStartupQuality.Upgrade(high,xr)==high,"upgrade idempotent");
    string path=Path.Combine(Path.GetTempPath(),Guid.NewGuid()+".json");
    try {
        Check(ViewerStartupQuality.Load(path,xr)==high,"no settings default");
        oldBalanced.Save(path);string original=File.ReadAllText(path);
        Check(ViewerStartupQuality.Load(path,xr)==high&&File.ReadAllText(path)==original,"upgrade does not rewrite settings");
        custom.Save(path);Check(ViewerStartupQuality.Load(path,xr)==custom,"load custom");
    } finally {File.Delete(path);}

}
Console.WriteLine("ViewerQualityPresets PASS: budgets, scales, tuning, roundtrip, custom detection and capacity.");

int total=ViewerSceneBudget.Total(50_000);
Check(total==75_000,"Quest default total");
Check(ViewerSceneBudget.Total(100_000)==100_000,"large startup override");
Check(ViewerSceneBudget.Remaining(total,0,50_000,true)==25_000,"add to train");
Check(ViewerSceneBudget.LoadBudget(50_000,25_000)==25_000,"cap additional allocation");
Check(ViewerSceneBudget.Remaining(total,50_000,16_400,true)==8_600,"sample2 fits beside train");
Check(ViewerSceneBudget.Remaining(total,50_000,16_400,false)==25_000,"replace only selected object");
Check(ViewerSceneBudget.Remaining(total,16_400,50_000,false)==58_600,"replace only selected train");
Check(ViewerSceneBudget.Remaining(total,0,75_000,true)==0,"full scene cannot add");
Check(ViewerSceneBudget.LoadBudget(50_000,0)==0,"no empty allocation");
Check(ViewerSceneBudget.Remaining(total,50_000,0,true)==25_000,"remove object releases reservation");
Check(ViewerSceneBudget.AdjustTotal(total,66_400,1)==100_000,"raise total without resizing train");
Check(ViewerSceneBudget.AdjustTotal(total,66_400,-1)==75_000,"do not reduce below reserved capacity");
Check(ViewerSceneBudget.AdjustTotal(100_000,66_400,-1)==75_000,"reduce when reservations fit");
Check(ViewerSceneBudget.AdjustTotal(300_000,50_000,1)==300_000,"maximum cap");
Check(ViewerSceneBudget.MaxModels==4,"development model limit");
Reject(()=>ViewerSceneBudget.Total(0));Reject(()=>ViewerSceneBudget.Total(300_001));
Reject(()=>ViewerSceneBudget.Remaining(total,50_000,26_000,false));
Reject(()=>ViewerSceneBudget.Remaining(total,-1,0,true));
Reject(()=>ViewerSceneBudget.LoadBudget(0,25_000));
Console.WriteLine("ViewerSceneSmoke PASS: aggregate capacity, add/replace/remove and invalid budgets.");

// Actual hit math is shared with the XR ModelGrab, without a graphics runtime.
var lo=new Vector3(-.1f);var hi=new Vector3(.1f);var identity=Quaternion.Identity;
Check(ViewerObjectHit.TryScore(Vector3.Zero,Vector3.Zero,identity,1,lo,hi,2,out var center),"inside object");
Check(ViewerObjectHit.TryScore(new(.15f,0,0),Vector3.Zero,identity,1,lo,hi,1,out var margin),"8 cm tolerance");
Check(!ViewerObjectHit.TryScore(new(.19f,0,0),Vector3.Zero,identity,1,lo,hi,1,out _),"outside tolerance");
Check(ViewerObjectHit.Prefer(center,margin),"actual bounds before tolerance");
Check(ViewerObjectHit.TryScore(new(.09f,0,0),Vector3.Zero,identity,1,lo,hi,1,out var edge),"inside edge");
Check(ViewerObjectHit.Prefer(center,edge),"overlapping bounds prefer closest center");
Check(ViewerObjectHit.TryScore(Vector3.Zero,Vector3.Zero,identity,1,lo,hi,1,out var tie),"identical boxes");
Check(ViewerObjectHit.Prefer(tie,center)&&!ViewerObjectHit.Prefer(center,tie),"stable tie by ID");
var rot=Quaternion.CreateFromAxisAngle(Vector3.UnitY,MathF.PI/2);
var origin=new Vector3(1,2,3);var localPoint=new Vector3(.25f,0,0);
var worldPoint=origin+Vector3.Transform(localPoint*2,rot);
Check(ViewerObjectHit.TryScore(worldPoint,origin,rot,2,new(-.3f,-.05f,-.05f),new(.3f,.05f,.05f),3,out _),"rotated scaled object");
Check(!ViewerObjectHit.TryScore(worldPoint,origin,identity,2,new(-.3f,-.05f,-.05f),new(.3f,.05f,.05f),3,out _),"rotation affects bounds");
Check(ViewerObjectHit.TryScore(new(.25f,0,0),Vector3.Zero,identity,2,lo,hi,1,out _),"world tolerance at larger scale");
Check(!ViewerObjectHit.TryScore(new(.29f,0,0),Vector3.Zero,identity,2,lo,hi,1,out _),"world tolerance does not scale up");
Check(!ViewerObjectHit.TryScore(Vector3.Zero,Vector3.Zero,identity,0,lo,hi,1,out _),"reject zero scale");
Check(ViewerObjectHit.Eligible(false,true,true)&&!ViewerObjectHit.Eligible(true,true,true)
    &&!ViewerObjectHit.Eligible(false,false,true)&&!ViewerObjectHit.Eligible(false,true,false),"object eligibility");
Console.WriteLine("ViewerObjectHit PASS: oriented bounds, world tolerance, overlap ranking and eligibility.");

// The actual CPU-only policy used by the unified Quest picker.
foreach(string path in new[]{"train.splat","room.PLY","room.SPZ"}) {
    foreach(int count in new[]{1000,50000,1000000}) {
        Check(ViewerRenderPolicy.Resolve(path,ViewerRenderPolicy.ForPlacement(path,true),count,50000)==ViewerRenderMode.Dynamic,"Scene stays Dynamic regardless of count");
        Check(ViewerRenderPolicy.Resolve(path,ViewerRenderPolicy.ForPlacement(path,false),count,50000)==ViewerRenderMode.Fixed,"Object stays Fixed regardless of count");
    }
    Check(ViewerRenderPolicy.ForPlacement(path,true,ViewerRenderMode.Fixed)==ViewerRenderMode.Fixed,"explicit Scene Fixed");
    Check(ViewerRenderPolicy.ForPlacement(path,false,ViewerRenderMode.Dynamic)==ViewerRenderMode.Dynamic,"explicit Object Dynamic");
    Check(ViewerRenderPolicy.ForPlacement(path,true,ViewerRenderMode.Auto)==ViewerRenderMode.Auto,"explicit count-based Auto");
    Reject(()=>ViewerRenderPolicy.ForPlacement(path,true,ViewerRenderMode.Animated));
}
foreach(bool scene in new[]{false,true}) {
    Check(ViewerRenderPolicy.ForPlacement("magic.GLB",scene)==ViewerRenderMode.Auto,"GLB auto detection");
    Check(ViewerRenderPolicy.ForPlacement("magic.GLB",scene,ViewerRenderMode.Dynamic)==ViewerRenderMode.Auto,"GLB ignores override");
    Check(ViewerRenderPolicy.Resolve("magic.GLB",ViewerRenderPolicy.ForPlacement("magic.GLB",scene),1000,50000,true)==ViewerRenderMode.Animated,"GLB animation preserved");
    Check(ViewerRenderPolicy.Resolve("room.glb",ViewerRenderPolicy.ForPlacement("room.glb",scene),1000,50000)==ViewerRenderMode.Fixed,"static GLB fixed");
}
Console.WriteLine("ViewerRenderPolicy PASS: placement defaults, explicit overrides, GLB clip detection.");

// The selected object must not be replaced when the background is changed.
var entries=new (int Id,bool Scene,int Reserved)[]{(1,true,50000),(2,false,16400),(3,false,8000)};
var scenePlan=ViewerPlacementPlan.Create(true,75000,entries);
Check(scenePlan.ReplaceId==1&&scenePlan.RetainedCount==2&&scenePlan.Remaining==50600&&scenePlan.CanLoad,"replace background while retaining objects");
var objectPlan=ViewerPlacementPlan.Create(false,75000,entries);
Check(objectPlan.ReplaceId==0&&objectPlan.RetainedCount==3&&objectPlan.Remaining==600&&objectPlan.CanLoad,"add object without replacing background");
var full=entries.Append((4,false,600)).ToArray();
Check(!ViewerPlacementPlan.Create(false,75000,full).CanLoad,"full model count or budget");
Check(ViewerPlacementPlan.Create(true,75000,full).CanLoad,"replace background at full capacity");
Check(ViewerPlacementPlan.Create(true,75000,new[]{(2,false,16400)}).ReplaceId==0,"first background keeps existing object");
Check(ViewerPlacementPlan.Create(true,75000,Array.Empty<(int,bool,int)>()).Remaining==75000,"empty scene");
string catalogRoot=Path.Combine(Path.GetTempPath(),"gs-catalog-"+Guid.NewGuid().ToString("N"));
try {
    Directory.CreateDirectory(catalogRoot);
    Check(ViewerModelCatalog.Discover(catalogRoot,true).Length==0&&ViewerModelCatalog.Discover(catalogRoot,false).Length==0,"missing category folders");
    Directory.CreateDirectory(Path.Combine(catalogRoot,"scenes"));Directory.CreateDirectory(Path.Combine(catalogRoot,"objects"));
    Directory.CreateDirectory(Path.Combine(catalogRoot,"online-samples","old"));
    foreach(string name in new[]{"train.splat","magic.glb","scenes/room.glb","scenes/garden.SPLAT","objects/statue.ply","objects/magic2.GLB","scenes/room.cameras.json","objects/ignore.txt","scenes/room.spz","objects/plush.SPZ","objects/partial.spz.part","online-samples/old/old.ply"})File.WriteAllText(Path.Combine(catalogRoot,name),"");
    string[] Names(bool scene)=>ViewerModelCatalog.Discover(catalogRoot,scene).Select(p=>Path.GetFileName(p)).ToArray();
    Check(Names(true).SequenceEqual(new[]{"garden.SPLAT","room.glb","room.spz"}),"scene folder only, no flat or online samples");
    Check(Names(false).SequenceEqual(new[]{"magic2.GLB","plush.SPZ","statue.ply"}),"object folder only, no flat or online samples");
    Check(File.Exists(Path.Combine(catalogRoot,"train.splat"))&&File.Exists(Path.Combine(catalogRoot,"online-samples/old/old.ply")),"discovery never deletes old files");
    Check(ViewerModelCatalog.SuggestedScene(catalogRoot,Path.Combine(catalogRoot,"scenes/room.glb")),"explicit GLB scene");
    Check(!ViewerModelCatalog.SuggestedScene(catalogRoot,Path.Combine(catalogRoot,"objects/statue.ply")),"explicit PLY object");
    Check(ViewerModelCatalog.ResolveStartup(catalogRoot,"statue.ply")==Path.Combine(catalogRoot,"objects/statue.ply"),"startup object folder");
    Check(ViewerModelCatalog.ResolveStartup(catalogRoot,"plush.SPZ")==Path.Combine(catalogRoot,"objects/plush.SPZ"),"startup SPZ object folder");
    Check(ViewerModelCatalog.ResolveStartup(catalogRoot,"train.splat")==Path.Combine(catalogRoot,"train.splat"),"explicit legacy startup retained");
    File.WriteAllText(Path.Combine(catalogRoot,"scenes/statue.ply"),"");
    Reject(()=>ViewerModelCatalog.ResolveStartup(catalogRoot,"statue.ply"));
    Reject(()=>ViewerModelCatalog.ResolveStartup(catalogRoot,"../train.splat"));
} finally {if(Directory.Exists(catalogRoot))Directory.Delete(catalogRoot,true);}
Console.WriteLine("ViewerPlacementPlan and catalog PASS: background replacement, strict category listing, explicit startup compatibility.");

// Capture camera navigation is independent of selected Object and wraps at both ends.
Check(ViewerCameraNavigation.Offset(0,12,-1)==11,"previous wraps to last camera");
Check(ViewerCameraNavigation.Offset(11,12,1)==0,"next wraps to first camera");
Check(ViewerCameraNavigation.Offset(5,12,-1)==4&&ViewerCameraNavigation.Offset(5,12,1)==6,"adjacent cameras");
Check(ViewerCameraNavigation.Offset(0,1,-1)==0&&ViewerCameraNavigation.Offset(0,1,1)==0,"single camera");
Reject(()=>ViewerCameraNavigation.Offset(0,0,1));Reject(()=>ViewerCameraNavigation.Offset(12,12,1));
Reject(()=>ViewerCameraNavigation.Offset(-1,12,-1));Reject(()=>ViewerCameraNavigation.Offset(0,12,0));
Console.WriteLine("ViewerCameraNavigation PASS: previous/next wrap, single camera and invalid indices.");

// v0.2.1-dev3 production Object quality policy (no XR/GPU dependency).
foreach(var (model,device,expected) in new (string?,string?,ViewerDeviceProfile)[]{
    ("Quest 2","hollywood",ViewerDeviceProfile.Quest2),
    ("Meta Quest 3","eureka",ViewerDeviceProfile.Quest3),
    (" Quest 3S ","PANTHER",ViewerDeviceProfile.Quest3S),
    (null,"eureka",ViewerDeviceProfile.Quest3),
    ("Oculus Quest 3S",null,ViewerDeviceProfile.Quest3S),
    ("Quest 30","unknown",ViewerDeviceProfile.Baseline),
    ("Quest Pro","seacliff",ViewerDeviceProfile.Baseline),
    ("Quest 3","hollywood",ViewerDeviceProfile.Baseline),
    (null,null,ViewerDeviceProfile.Baseline)})
    Check(ViewerObjectQuality.Detect(model,device)==expected,"dev3 device classification");
foreach(var profile in Enum.GetValues<ViewerDeviceProfile>()) {
    int mult=profile is ViewerDeviceProfile.Quest3 or ViewerDeviceProfile.Quest3S?2:1;
    int[] expected={30_000*mult,50_000*mult,75_000*mult,100_000*mult};
    Check(Enum.GetValues<ObjectQualityPreset>().Select(p=>ViewerObjectQuality.Budget(p,profile)).SequenceEqual(expected),"dev3 preset budgets");
    Check(ViewerObjectQuality.InitialTotal(profile,50_000)==100_000*mult,"dev3 initial total");
    Check(ViewerObjectQuality.InitialTotal(profile,300_000)==300_000,"dev3 explicit upper bound");
    var plan=ViewerPlacementPlan.Create(false,100_000*mult,new[]{(1,true,50_000)});
    Check(ViewerObjectQuality.EffectiveBudget(ObjectQualityPreset.Ultra,profile,plan.Remaining)==plan.Remaining,"dev3 shared reservation clamp");
    Check(ViewerObjectQuality.EffectiveBudget(ObjectQualityPreset.Fast,profile,plan.Remaining,12_345)==12_345,"dev3 exact CLI override not multiplied");
    Check(ViewerObjectQuality.EffectiveBudget(ObjectQualityPreset.Balanced,profile,0)==0,"dev3 zero available");
    Reject(()=>ViewerObjectQuality.EffectiveBudget(ObjectQualityPreset.Fast,profile,plan.Remaining,300_001));
}
Console.WriteLine("ViewerObjectQuality PASS: device detection, 2x budgets, safe fallback, explicit overrides and aggregate reservation.");

// dev5: the same choices drive display and load admission.
static void ExpectChoices(ViewerDeviceProfile profile,int remaining,int? count,string expected,int? custom=null,bool glb=false) {
    var options=ViewerObjectQuality.Choices(profile,remaining,count,custom,glb);
    Check(string.Join(",",options.Select(o=>$"{o.Label}:{o.Budget}"))==expected,"dev5 choices: "+expected);
}
var q2=ViewerDeviceProfile.Quest2;var q3=ViewerDeviceProfile.Quest3;
ExpectChoices(q2,100_000,5_000,"Full:5000");
ExpectChoices(q2,100_000,30_000,"Full:30000");
ExpectChoices(q2,100_000,42_000,"Fast:30000,Full:42000");
ExpectChoices(q2,100_000,50_000,"Fast:30000,Full:50000");
ExpectChoices(q2,100_000,82_000,"Fast:30000,Balanced:50000,High:75000,Full:82000");
ExpectChoices(q2,100_000,100_000,"Fast:30000,Balanced:50000,High:75000,Full:100000");
ExpectChoices(q2,100_000,1_048_576,"Fast:30000,Balanced:50000,High:75000,Ultra:100000");
ExpectChoices(q3,200_000,42_000,"Full:42000");
ExpectChoices(q3,200_000,82_000,"Fast:60000,Full:82000");
ExpectChoices(ViewerDeviceProfile.Quest3S,200_000,1_048_576,"Fast:60000,Balanced:100000,High:150000,Ultra:200000");
ExpectChoices(q2,40_000,1_048_576,"Fast:30000,Available:40000");
ExpectChoices(q2,2_000,5_000,"Available:2000");
ExpectChoices(q2,0,5_000,"");
ExpectChoices(q2,100_000,null,"Fast:30000,Balanced:50000,High:75000,Ultra:100000");
ExpectChoices(q2,100_000,0,"Fast:30000,Balanced:50000,High:75000,Ultra:100000");
ExpectChoices(q2,100_000,42_000,"Custom:12345,Fast:30000,Full:42000",12_345);
ExpectChoices(q2,150_000,1_048_576,"Fast:30000,Balanced:50000,High:75000,Ultra:100000,Custom:150000",150_000);
ExpectChoices(q2,100_000,5_000,"Full:5000",null,true);
ExpectChoices(q2,40_000,42_000,"",null,true);
ExpectChoices(q2,40_000,null,"Full:40000",null,true);
Check(ViewerObjectQuality.ResolveChoice(ViewerObjectQuality.Choices(q2,100_000,42_000),q2,"Balanced")?.Label=="Full","dev5 default Full under Balanced");
Check(ViewerObjectQuality.ResolveChoice(ViewerObjectQuality.Choices(q2,100_000,82_000),q2,"Balanced")?.Budget==50_000,"dev5 default Balanced");
Check(ViewerObjectQuality.ResolveChoice(ViewerObjectQuality.Choices(q2,40_000,1_048_576),q2,"High")?.Budget==40_000,"dev5 cap fallback");
Check(ViewerObjectQuality.ResolveChoice(ViewerObjectQuality.Choices(q2,100_000,42_000,12_345),q2,"Custom",12_345)?.Budget==12_345,"dev5 explicit experiment budget");
Check(ViewerObjectQuality.ResolveChoice([],q2,"Balanced")==null,"dev5 no selection");
Reject(()=>ViewerObjectQuality.Choices(q2,-1,5000));Reject(()=>ViewerObjectQuality.Choices(q2,100_000,5000,300_001));
foreach(var profile in Enum.GetValues<ViewerDeviceProfile>())
foreach(int remaining in new[]{0,1,5000,29_999,30_000,40_000,50_000,75_000,100_000,200_000,300_000})
foreach(int? count in new int?[]{null,1,5000,30_000,42_000,50_000,75_000,82_000,100_000,200_000,1_048_576}) {
    var options=ViewerObjectQuality.Choices(profile,remaining,count);
    Check(options.All(o=>o.Budget>0&&o.Budget<=remaining&&(!count.HasValue||o.Budget<=count.Value)),"dev5 bounds");
    Check(options.Select(o=>o.Budget).SequenceEqual(options.Select(o=>o.Budget).Distinct().Order()),"dev5 unique sorted counts");
    Check(options.All(o=>o.Label!="Full"||o.Budget==count),"dev5 Full exact count");
    Check((options.Length==0)==(remaining==0),"dev5 empty only at zero capacity");
}
Console.WriteLine("ViewerObjectQuality dev5 PASS: source-sized options, Full, available cap, GLB, unknown metadata, custom and default choice.");
