// SPDX-License-Identifier: MIT
// OpenXR FB passthrough integration based on StereoKit v0.3.11's
// Examples/StereoKitTest/Tools/PassthroughFBExt.cs.
// Copyright (c) 2024 Nick Klingensmith
// Copyright (c) 2024 Qualcomm Technologies, Inc.
// MIT permission notice: see docs/QUEST-PASSTHROUGH.md.
using System.Runtime.InteropServices;
using StereoKit;

namespace GaussianSplat.Quest;

/// <summary>Optional host-owned OpenXR underlay. All calls on the XR frame thread.
/// No camera image access, native library dependency, or SK lifecycle ownership.</summary>
internal sealed class QuestPassthrough : IDisposable
{
    private const string Extension = "XR_FB_passthrough";
    private const int CreateType=1000118001, LayerCreateType=1000118002, CompositionType=1000118003;
    private const ulong BlendTextureSourceAlpha=2;
    private readonly Action<string> report;
    private CreatePassthrough? create;
    private CreateLayer? createLayer;
    private HandleCall? destroy, destroyLayer, start, resume, pause, pauseLayer;
    private ulong passthrough, layer;
    private Color previousClear;
    private bool previousSky, enabled, disposed, available;
    private string status="Unavailable";

    public static void Request(Action<string> report)
    {
        try { Backend.OpenXR.RequestExt(Extension); }
        catch(Exception e) { report("Passthrough request failed; VR retained: "+e.Message); }
    }

    public QuestPassthrough(Action<string> report)
    {
        this.report=report;
        try {
            if(Backend.XRType!=BackendXRType.OpenXR||!Backend.OpenXR.ExtEnabled(Extension)) {
                report("Passthrough unavailable: extension not enabled");return;
            }
            create=Backend.OpenXR.GetFunction<CreatePassthrough>("xrCreatePassthroughFB");
            createLayer=Backend.OpenXR.GetFunction<CreateLayer>("xrCreatePassthroughLayerFB");
            destroy=Backend.OpenXR.GetFunction<HandleCall>("xrDestroyPassthroughFB");
            destroyLayer=Backend.OpenXR.GetFunction<HandleCall>("xrDestroyPassthroughLayerFB");
            start=Backend.OpenXR.GetFunction<HandleCall>("xrPassthroughStartFB");
            resume=Backend.OpenXR.GetFunction<HandleCall>("xrPassthroughLayerResumeFB");
            pause=Backend.OpenXR.GetFunction<HandleCall>("xrPassthroughPauseFB");
            pauseLayer=Backend.OpenXR.GetFunction<HandleCall>("xrPassthroughLayerPauseFB");
            available=create!=null&&createLayer!=null&&destroy!=null&&destroyLayer!=null&&start!=null&&resume!=null&&pause!=null&&pauseLayer!=null;
            status=available?"Ready":"Missing OpenXR functions";
            report("Passthrough: "+status);
        }catch(Exception e){status="Initialization failed";report("Passthrough unavailable: "+e.Message);}
    }

    public void DrawControls()
    {
        if(!available){UI.Label("Passthrough: unavailable");return;}
        if(UI.Button(enabled?"Passthrough: ON":"Passthrough: OFF")) {
            if(enabled) Disable(); else Enable();
        }
        if(status!="Ready"&&status!="Active")UI.Label(status);
    }

    private static void Check(int result,string name)
    {
        if(result!=0)throw new InvalidOperationException($"{name}: XrResult {result}");
    }
    private void Enable()
    {
        if(!available||enabled||disposed)return;
        // Save VR state before any mutation. Create lazily so startup remains VR.
        previousClear=Renderer.ClearColor;previousSky=Renderer.EnableSky;
        try {
            var info=new PassthroughInfo{Type=CreateType};
            int result=create!(Backend.OpenXR.Session,ref info,out ulong p);
            Check(result,"xrCreatePassthroughFB");passthrough=p;
            if(passthrough==0)throw new InvalidOperationException("Null passthrough handle");
            var li=new LayerInfo{Type=LayerCreateType,Passthrough=passthrough,Purpose=0}; // reconstruction
            result=createLayer!(Backend.OpenXR.Session,ref li,out ulong l);
            Check(result,"xrCreatePassthroughLayerFB");layer=l;
            if(layer==0)throw new InvalidOperationException("Null passthrough layer handle");
            Check(start!(passthrough),"xrPassthroughStartFB");
            Check(resume!(layer),"xrPassthroughLayerResumeFB");
            Renderer.EnableSky=false;Renderer.ClearColor=Color.BlackTransparent;
            enabled=true;status="Active";report("Passthrough ON");
        }catch(Exception e){
            RestoreVr();ReleaseHandles();status="Start failed; retry in VR";
            report("Passthrough start failed: "+e.Message);
        }
    }

    public void Submit()
    {
        if(!enabled||disposed)return;
        try {
            // -1: camera reconstruction under StereoKit's projection layer.
            Backend.OpenXR.AddCompositionLayer(new CompositionLayer{Type=CompositionType,Flags=BlendTextureSourceAlpha,Layer=layer},-1);
        }catch(Exception e){Disable();status="Submit failed; retry in VR";report("Passthrough submit failed: "+e.Message);}
    }

    private void RestoreVr()
    {
        enabled=false;
        Renderer.ClearColor=previousClear;Renderer.EnableSky=previousSky;
    }
    private void Disable()
    {
        if(enabled)RestoreVr();
        ReleaseHandles();status="Ready";report("Passthrough OFF");
    }
    private void ReleaseHandles()
    {
        // Stop submitting before destroying. Attempt every cleanup operation,
        // including after a partially successful Enable or failed pause.
        void Try(HandleCall? call,ulong handle,string name) {
            if(call==null||handle==0)return;
            try {int result=call(handle);if(result!=0)report($"{name}: XrResult {result}");}
            catch(Exception e){report(name+": "+e.Message);}
        }
        if(layer!=0){Try(pauseLayer,layer,"xrPassthroughLayerPauseFB");Try(destroyLayer,layer,"xrDestroyPassthroughLayerFB");layer=0;}
        if(passthrough!=0){Try(pause,passthrough,"xrPassthroughPauseFB");Try(destroy,passthrough,"xrDestroyPassthroughFB");passthrough=0;}
    }
    public void Dispose()
    {
        if(disposed)return;
        try{Disable();}finally{disposed=true;}
    }

    // OpenXR 64-bit ABI (Quest arm64). Native create-info arguments are pointers.
    [StructLayout(LayoutKind.Sequential)]
    private struct PassthroughInfo {public int Type;public IntPtr Next;public ulong Flags;}
    [StructLayout(LayoutKind.Sequential)]
    private struct LayerInfo {public int Type;public IntPtr Next;public ulong Passthrough,Flags;public int Purpose;}
    [StructLayout(LayoutKind.Sequential)]
    private struct CompositionLayer {public int Type;public IntPtr Next;public ulong Flags,Space,Layer;}
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int CreatePassthrough(ulong session,ref PassthroughInfo info,out ulong handle);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int CreateLayer(ulong session,ref LayerInfo info,out ulong handle);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int HandleCall(ulong handle);
}
