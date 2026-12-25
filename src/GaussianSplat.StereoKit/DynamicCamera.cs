using GaussianSplat.Core;
using StereoKit;
using System.Numerics;
using System.Runtime.InteropServices;

namespace GaussianSplat.StereoKit;

/// <summary>Read-only access to the host's active OpenXR session. No session/space ownership.
/// Valid only on the frame thread. Fallback is explicitly labelled, not reported as actual stereo.</summary>
public sealed class DynamicCamera
{
    // OpenXR core ABI (64-bit): XrViewLocateInfo, XrViewState, XrView, two contiguous XrViews.
    [StructLayout(LayoutKind.Sequential)] private struct LocateInfo {public int Type;public IntPtr Next;public int Configuration;public long Time;public ulong Space;}
    [StructLayout(LayoutKind.Sequential)] private struct ViewState {public int Type;public IntPtr Next;public ulong Flags;}
    [StructLayout(LayoutKind.Sequential)] private struct XrView {public int Type;public IntPtr Next;public Quaternion Orientation;public Vector3 Position;public float Left,Right,Up,Down;}
    [StructLayout(LayoutKind.Sequential)] private struct ViewPair {public XrView Left,Right;}
    [UnmanagedFunctionPointer(CallingConvention.Winapi)] private delegate int LocateViews(ulong session,ref LocateInfo info,ref ViewState state,uint capacity,out uint count,ref ViewPair views);
    private LocateViews? locate;
    private bool resolved;
    public string Mode {get;private set;}="Not ready";
    private static Matrix4x4 View(Pose pose) {var world=DynamicGaussianRenderer.Numerics(Matrix.TRS(pose.position,pose.orientation,1));if(!Matrix4x4.Invert(world,out var view))throw new InvalidOperationException("Invalid head pose");return view;}
    public PerspectiveView[] Capture(bool xr,int width,int height,float desktopFov=60,float near=.05f,float far=200,bool stereo=true) {
        if(width<=0||height<=0)return [];
        if(xr&&stereo&&TryStereo(width,height,near,far,out var eyes)){Mode="OpenXR stereo";return eyes;}
        Mode=xr?"Head approximation":"Desktop configured FOV";
        return [PerspectiveView.Symmetric(View(Input.Head),xr?100:desktopFov,width,height,near,far)];
    }
    private bool TryStereo(int width,int height,float near,float far,out PerspectiveView[] eyes) {
        eyes=[];
        if(IntPtr.Size!=8||Backend.XRType!=BackendXRType.OpenXR)return false;
        try {
            // Refuse mismatched marshalling layout before entering native code.
            if(Marshal.SizeOf<LocateInfo>()!=40||Marshal.SizeOf<ViewState>()!=24||Marshal.SizeOf<XrView>()!=64||Marshal.SizeOf<ViewPair>()!=128)return false;
            if(!resolved){resolved=true;locate=Backend.OpenXR.GetFunction<LocateViews>("xrLocateViews");}
            if(locate==null||Backend.OpenXR.Session==0||Backend.OpenXR.Space==0||Backend.OpenXR.Time<=0)return false;
            var info=new LocateInfo{Type=6,Configuration=2,Time=Backend.OpenXR.Time,Space=Backend.OpenXR.Space};
            var state=new ViewState{Type=11};var pair=new ViewPair{Left=new XrView{Type=7},Right=new XrView{Type=7}};
            int result=locate(Backend.OpenXR.Session,ref info,ref state,2,out uint count,ref pair);
            if(result<0||count!=2||(state.Flags&3)!=3)return false;
            var root=DynamicGaussianRenderer.Numerics(Renderer.CameraRoot);
            PerspectiveView Convert(XrView v) {
                if(!float.IsFinite(v.Orientation.LengthSquared())||v.Orientation.LengthSquared()<.5f)throw new InvalidDataException("Invalid XR orientation");
                var world=Matrix4x4.CreateFromQuaternion(Quaternion.Normalize(v.Orientation))*Matrix4x4.CreateTranslation(v.Position)*root;
                if(!Matrix4x4.Invert(world,out var view))throw new InvalidDataException("Invalid XR view");
                var eye=new PerspectiveView(view,MathF.Tan(v.Left),MathF.Tan(v.Right),MathF.Tan(v.Down),MathF.Tan(v.Up),width,height,near,far);eye.Validate();return eye;
            }
            eyes=[Convert(pair.Left),Convert(pair.Right)];return true;
        }catch(Exception){return false;}
    }
}
