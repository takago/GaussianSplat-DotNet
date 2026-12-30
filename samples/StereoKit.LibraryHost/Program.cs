using GaussianSplat.Core;
using GaussianSplat.StereoKit;
using StereoKit;

// Minimal host integration: no DynamicViewer, no UI, no Android Activity ownership.
if(args.Length<2){Console.Error.WriteLine("LibraryHost MODEL.splat|MODEL.ply COMPILED_SHADER_ASSETS_DIRECTORY [--xr]");return 1;}
var source=DynamicGaussianSource.Load(args[0]);
bool xr=args.Contains("--xr");
if(!SK.Initialize(new SKSettings{appName="Gaussian library host",assetsFolder=Path.GetFullPath(args[1]),mode=xr?AppMode.XR:AppMode.Simulator}))return 2;
try{
    if(!xr)Renderer.SetFOV(60);
    Renderer.SetClip(.05f,200);
    var shader=Shader.FromFile("gaussian.hlsl.sks")??Shader.FromFile("gaussian.sks")??throw new InvalidOperationException("Gaussian shader missing; run make build first.");
    using var engine=new DynamicGaussianRenderer(source,shader,new DynamicQuality(Budget:50000));
    var camera=new DynamicCamera();
    Matrix placement=Matrix.TRS(new Vec3(0,0,-1),Quat.Identity,1);
    bool placed=false;
    while(SK.Step(()=>{
        var info=SK.System;if(info.displayWidth<=0||info.displayHeight<=0)return;
        if(!placed){var head=Input.Head;placement=Matrix.TRS(head.position+head.Forward*1.2f,Quat.Identity,1);placed=true;}
        engine.Update(placement,camera.Capture(xr,info.displayWidth,info.displayHeight,60));
        engine.Draw();
    })){}
    return 0;
}finally{SK.Shutdown();}
