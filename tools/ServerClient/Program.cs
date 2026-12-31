using GaussianSplat.Core;
using GaussianSplat.Core.Remote;
try {
    if(args.Length<2){Console.WriteLine("ServerClient PROFILE_JSON CACHE [test|scene|object] [UUID] [PROFILE_INDEX]");return 2;}
    var profiles=ServerProfiles.Load(args[0]);int index=args.Length>=5?int.Parse(args[4]):0;
    if(profiles[index].TransportWarning() is string warning)Console.Error.WriteLine("WARNING: "+warning);
    using var c=new RemoteClient(profiles[index],args[1]);using var cancel=new CancellationTokenSource();Console.CancelKeyPress+=(s,e)=>{e.Cancel=true;cancel.Cancel();};var ct=cancel.Token;
    string kind=args.Length>=3?args[2]:"test";
    Console.WriteLine(await c.TestConnectionAsync(ct));if(kind=="test")return 0;
    if(args.Length<4){var p=await c.ListAsync(kind,ct:ct);foreach(var m in p.Items)Console.WriteLine($"{m.Id} | {m.Trust} | {m.Format} | {m.GaussianCount:N0} | {m.Name}");Console.WriteLine($"total={p.Total}, rejected={p.Rejected}");return p.Rejected>0?1:0;}
    var detail=await c.DetailAsync(kind,Guid.Parse(args[3]),ct);var d=await c.DownloadAsync(detail,p=>Console.Write($"\r{p.Phase} {p.Received}/{p.Total} bytes   "),ct);Console.WriteLine();
    var model=ViewerModelData.Load(d.Path,ViewerRenderPolicy.ForPlacement(d.Path,kind=="scene"),50000,token:ct);
    Console.WriteLine($"PASS: {d.Manifest.Trust}, {model.Mode}, {model.Count:N0}/{model.SourceCount:N0}, cached={d.Cached}\n{d.Path}");return 0;
}catch(Exception e){Console.Error.WriteLine(e.GetType().Name+": "+(e is InvalidDataException?e.Message:"Server client failed; check connection and settings."));return 1;}
