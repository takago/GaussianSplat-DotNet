using GSdnt.ContentRuntime;
using GSdnt.Core;
using GSdnt.StereoKit;
using StereoKit;
using System.Diagnostics;
using N=System.Numerics;

sealed class ContentBackend : IContentBackend
{
    sealed class Entry(GaussianRenderer renderer,GltfPlayer player,double start)
    { public GaussianRenderer Renderer=renderer; public GltfPlayer Player=player; public double Start=start; }
    readonly InstanceRegistry registry;
    readonly Shader shader;
    readonly FrameQueue queue=new();
    readonly Dictionary<Guid,Entry> entries=new();
    readonly GltfScene? circleScene;
    readonly bool effects;
    readonly Dictionary<Guid,(GaussianRenderer Renderer,GltfPlayer Player)> circles=new();
    readonly bool local;
    readonly Stopwatch clock=Stopwatch.StartNew();
    readonly int budget;
    public ContentBackend(InstanceRegistry registry,Shader shader,string circlePath,int budget,bool local,bool effects=true)
    {
        this.registry=registry;this.shader=shader;this.budget=budget;this.local=local;
        this.effects=effects;if(effects)circleScene=GltfScene.Load(circlePath,50000);
    }
    public async Task InstallAsync(Guid id,PreparedContent content,CancellationToken ct)
    {
        var prepared=await Task.Run(()=>{
            ct.ThrowIfCancellationRequested();bool glb=ViewerRenderPolicy.IsGlb(content.Path);
            var scene=glb?GltfScene.Load(content.Path,budget):FixedObjectLoader.ToScene(FixedObjectLoader.Load(content.Path,budget,token:ct));
            if(!local&&scene.Model.SourceCount!=content.GaussianCount)throw new InvalidDataException("Source count mismatch.");
            if(glb&&scene.Model.SourceCount>scene.Model.Splats.Length)throw new InvalidDataException("GLB exceeds budget.");
            var player=scene.CreatePlayer(glb?1f:0);player.Evaluate(scene.Clips.Length>0?0:-1,0);return(scene,player);
        },ct).ConfigureAwait(false);
        await queue.Post(()=>{
            ct.ThrowIfCancellationRequested();if(!registry.List().Any(x=>x.InstanceId==id))throw new OperationCanceledException();
            var r=new GaussianRenderer(prepared.scene.Model,shader,prepared.scene.ColorSpace=="srgb_rec709_display",scene:prepared.scene,player:prepared.player){AsyncSort=false};
            entries.Add(id,new Entry(r,prepared.player,clock.Elapsed.TotalSeconds));return Task.CompletedTask;
        }).ConfigureAwait(false);
    }
    public Task RemoveAsync(Guid id)=>queue.Post(()=>{Remove(id);return Task.CompletedTask;});
    void RemoveCircle(Guid id){if(circles.Remove(id,out var c))c.Renderer.CompleteSort();}
    void Remove(Guid id){if(entries.Remove(id,out var e))e.Renderer.CompleteSort();RemoveCircle(id);}
    void DrawCircle(Guid id,Vec3 pos,float opacity,int width,int height,double now){
        if(circleScene==null)return;
        if(!circles.TryGetValue(id,out var c)){var player=circleScene.CreatePlayer(1.55f);player.Evaluate(circleScene.Clips.Length>0?0:-1,0);c=(new GaussianRenderer(circleScene.Model,shader,circleScene.ColorSpace=="srgb_rec709_display",scene:circleScene,player:player){AsyncSort=false},player);circles.Add(id,c);}
        c.Renderer.SetProjection(width,height);if(circleScene.Clips.Length>0){c.Player.Evaluate(0,now);c.Renderer.SetPose(c.Player);}
        c.Renderer.SetAppearance(new GaussianAppearance(opacity));c.Renderer.Draw(Matrix.TRS(pos,Quat.Identity,1));
    }
    public void Step(int width,int height)
    {
        if(width<=0||height<=0)return;
        queue.Pump();var items=registry.List();
        foreach(var id in entries.Keys.Concat(circles.Keys).Distinct().ToArray())if(!items.Any(x=>x.InstanceId==id))Remove(id);
        double now=clock.Elapsed.TotalSeconds;
        foreach(var item in items){
            var p=item.Position;var pos=new Vec3(p.X,p.Y,-p.Z);var q=item.Orientation;var rot=new Quat(-q.X,-q.Y,q.Z,q.W);
            if(!entries.TryGetValue(item.InstanceId,out var e)) {DrawCircle(item.InstanceId,pos,1,width,height,now);continue;}
            var t=now-e.Start; e.Renderer.SetProjection(width,height);
            if(effects&&t<3.7){
                // Keep rise independent of rotation; conservative bounding radius avoids clipping rotated models.
                var b=e.Player.Bounds();float r=(((b.Min+b.Max)*.5f).Length()+((b.Max-b.Min)*.5f).Length())*item.Scale;
                var f=GaussianSummoning.Evaluate(t,-r,r);float offset=f.OffsetY-r;
                e.Renderer.SetAppearance(f.Clip?new GaussianAppearance(1,new N.Vector4(0,1,0,-pos.y+r)):GaussianAppearance.Normal);
                e.Renderer.Draw(Matrix.TRS(pos+new Vec3(0,offset,0),rot,item.Scale));
                DrawCircle(item.InstanceId,pos-new Vec3(0,r,0),f.CircleOpacity,width,height,now);
            }else{
                RemoveCircle(item.InstanceId);
                e.Renderer.SetAppearance(GaussianAppearance.Normal);
                if(e.Player.Scene.Clips.Length>0){e.Player.Evaluate(0,Math.Max(0,t-(effects?3.7:0)));e.Renderer.SetPose(e.Player);}
                e.Renderer.Draw(Matrix.TRS(pos,rot,item.Scale));
            }
        }
    }
    public void Stop(){queue.Stop();foreach(var id in entries.Keys.Concat(circles.Keys).Distinct().ToArray())Remove(id);}
}
