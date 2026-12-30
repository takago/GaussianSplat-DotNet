using GaussianSplat.Core.Remote;

// Capture a JPEG/PNG with any camera program, then explicitly submit it to Idol.
// Reuse TextTo3D's resume command if the wait is interrupted. No camera device/SDK dependency.
try {
    bool xr=args.Length==6&&args[^1]=="--xr";
    if(args.Length!=5&&!xr || args[0]!="generate") {
        Console.Error.WriteLine("CameraTo3D generate SERVICE_UUID NAME PHOTO.jpg ASSETS [--xr]");return 2;
    }
    Guid service=Guid.Parse(args[1]);string photo=args[3];
    var ext=Path.GetExtension(photo).ToLowerInvariant();
    string media=ext switch {".png"=>"image/png",".jpg" or ".jpeg"=>"image/jpeg",_=>throw new ArgumentException("Choose JPEG or PNG.")};
    var quality=SampleHost.Quality(xr,50_000);
    return SampleHost.Run("Camera to 3D",args[4],xr,quality,async (ct,report)=>{
        var profile=HubSamples.Profile(generation:true);
        using var remote=new RemoteClient(profile,HubSamples.Cache());
        report(await remote.TestConnectionAsync(ct));var jobs=new HubGeneration(remote);
        var choice=(await jobs.Choices(ct)).SingleOrDefault(g=>g.Id==service&&g.Model=="idol"&&g.Kind=="object"&&g.Available)
            ??throw new InvalidOperationException("Idol generator unavailable.");
        byte[] image;
        using(var stream=File.OpenRead(photo)) {
            if(stream.Length is <=0 or >32*1024*1024)throw new InvalidDataException("Invalid image size.");
            image=new byte[(int)stream.Length];await stream.ReadExactlyAsync(image,ct);
            if(stream.ReadByte()!=-1)throw new InvalidDataException("Image changed during reading.");
        }
        report(choice.Mock?"Submitting mock generation...":"Submitting one image to Idol...");
        Guid id=await jobs.SubmitImage(choice,args[2],image,media,ct);
        report($"Job ID: {id:D}");
        var result=await jobs.Wait(id,report,ct);
        if(result.Kind!="object"||result.Format!="spz")throw new InvalidDataException("Expected Idol Object SPZ.");
        return await HubSamples.Download(remote,result.Kind,result.Id,quality,ct,report,result.Format);
    });
}catch(OperationCanceledException){return 130;}
catch(Exception e){Console.Error.WriteLine($"CameraTo3D failed: {e.GetType().Name}. Check Hub job history before retrying.");return 1;}
