using GaussianSplat.Core;
using GaussianSplat.StereoKit;
using StereoKit;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

internal static class ReferenceCapture {
    public static void Run(GaussianRenderer renderer,ReferenceCamera camera,string path,RenderQuality quality,bool cpuCull,float near=.2f,float far=200f) {
        if(cpuCull&&(near!=.2f||far!=200f))throw new ArgumentException("Custom clip range requires unculled capture.");
        var output=Path.GetFullPath(path);Directory.CreateDirectory(Path.GetDirectoryName(output)!);
        if(File.Exists(output))throw new IOException("Capture already exists: "+output);
        var cam=camera.CameraToWorld;var proj=camera.Projection(near,far);
        byte[]? pixels=null;int w=0,h=0;bool submitted=false;Exception? failure=null;
        var clock=Stopwatch.StartNew();
        while(pixels==null&&failure==null&&clock.Elapsed.TotalSeconds<15&&SK.Step(()=>{
            if(submitted)return;
            submitted=true;renderer.DrawReference(camera,quality,cpuCull);
            Renderer.Screenshot((ptr,width,height)=>{
                try { w=width;h=height;var data=new byte[checked(w*h*4)];Marshal.Copy(ptr,data,0,data.Length);pixels=data; }
                catch(Exception e){failure=e;}
            },new Matrix(cam),new Matrix(proj),camera.Width,camera.Height,texFormat:TexFormat.Rgba32);
        })) { }
        if(failure!=null)throw new IOException("Capture failed",failure);
        if(pixels==null||w!=camera.Width||h!=camera.Height)throw new IOException("No capture or unexpected dimensions.");
        using(var fs=new FileStream(output,FileMode.CreateNew)) {
            fs.Write(Encoding.ASCII.GetBytes($"P6\n{w} {h}\n255\n"));
            var rgb=new byte[checked(w*3)];
            for(int y=0;y<h;y++){for(int x=0;x<w;x++){int i=(y*w+x)*4,j=x*3;rgb[j]=pixels[i];rgb[j+1]=pixels[i+1];rgb[j+2]=pixels[i+2];}fs.Write(rgb);}
        }
        Console.WriteLine(FormattableString.Invariant($"Reference {camera.Name}: {w}x{h} N={renderer.Count} submitted={renderer.LastReferenceDrawCount} cull={renderer.LastCullMilliseconds:F2} ms sort={renderer.LastSortMilliseconds:F2} ms upload={renderer.LastUploadMilliseconds:F2} ms; {output}"));
    }
}
