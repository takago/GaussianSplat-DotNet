using GaussianSplat.Core.Remote;
using StereoKit;

namespace GaussianSplat.StereoKit;

public sealed partial class DynamicViewer
{
    private bool remoteMode,remoteSettings,editNew;
    private ServerProfile[] serverProfiles=[];
    private int serverIndex,remoteOffset;
    private string remoteQuery="",remoteStatus="",editName="",editUrl="",editKey="",editPem="";
    private bool editTls=true,editHttp;
    private SignaturePolicy editSignature=SignaturePolicy.Optional;
    private RemotePage? remotePage;
    private RemoteManifest? remoteSelected;
    private Sprite? remoteThumbnail;
    private readonly Dictionary<string,string> remoteNames=new(StringComparer.Ordinal);
    private string DisplayName(string path)=>remoteNames.TryGetValue(path,out var name)?name:Path.GetFileName(path);
    private Task<RemoteUiResult>? remoteWork;
    private CancellationTokenSource? remoteCancel;
    private volatile RemoteProgress? remoteProgress;
    private bool remoteDiscard;
    private sealed record RemoteUiResult(string Status,RemotePage? Page=null,RemoteDownload? Download=null,string? Thumbnail=null);
    private string ServerSettingsFile=>Path.Combine(Path.GetDirectoryName(Path.GetFullPath(settingsPath))!,"servers.json");
    private string ServerCache=>Path.Combine(Path.GetDirectoryName(Path.GetFullPath(settingsPath))!,"server-cache");
    private ServerProfile? CurrentServer=>serverIndex>=0&&serverIndex<serverProfiles.Length?serverProfiles[serverIndex]:null;
    private void ResetRemoteSelection(){remotePage=null;remoteSelected=null;remoteThumbnail=null;remoteOffset=0;remoteStatus="";}
    private void CancelRemote(){if(remoteWork!=null){remoteDiscard=true;remoteCancel?.Cancel();}}
    private void CloseRemote(){CancelRemote();remoteMode=remoteSettings=false;ResetRemoteSelection();}
    private void OpenRemote(){remoteMode=true;remoteSettings=false;selectedPath=null;ResetRemoteSelection();try{serverProfiles=ServerProfiles.Load(ServerSettingsFile);serverIndex=Math.Clamp(serverIndex,0,Math.Max(0,serverProfiles.Length-1));}catch(Exception){serverProfiles=[];remoteStatus="Invalid servers.json; edit or import settings.";}}
    private void StartRemote(Func<RemoteClient,CancellationToken,Task<RemoteUiResult>> action,ServerProfile? requested=null)
    {
        if(remoteWork!=null)return;var profile=requested??CurrentServer;if(profile==null){remoteStatus="Add a server first.";return;}
        remoteCancel=new();var token=remoteCancel.Token;remoteDiscard=false;remoteProgress=null;remoteStatus="Connecting...";
        remoteWork=Task.Run(async()=>{using var client=new RemoteClient(profile,ServerCache);return await action(client,token).ConfigureAwait(false);});
    }
    private void FinishRemote()
    {
        if(remoteWork is not {IsCompleted:true})return;
        try {
            var result=remoteWork.GetAwaiter().GetResult();if(remoteDiscard||!remoteMode||!showModels)return;
            remoteStatus=result.Status;
            if(result.Page!=null){remotePage=result.Page;remoteSelected=null;remoteThumbnail=null;}
            if(result.Thumbnail!=null)remoteThumbnail=Sprite.FromFile(result.Thumbnail,SpriteType.Single);
            if(result.Download!=null){remoteMode=false;remoteSettings=false;remoteNames[result.Download.Path]=result.Download.Manifest.Name;pickerCounts.Remove(result.Download.Path);pickerGeneration++;SelectModel(result.Download.Path);status="Downloaded: "+result.Download.Manifest.Name;report("Remote model ready: "+result.Download.Manifest.Id+" | "+result.Download.Manifest.Trust+(result.Download.Cached?" | cache hit":""));}
        }catch(OperationCanceledException){if(!remoteDiscard)remoteStatus="Cancelled or timed out.";}
        catch(Exception e){if(!remoteDiscard){remoteStatus=e is HttpRequestException?"Connection failed: "+ShortName(e.Message,100):e is InvalidDataException?ShortName(e.Message,100):"Remote error: "+e.GetType().Name;report("Remote operation failed: "+e.GetType().Name);}}
        finally{remoteWork=null;remoteCancel?.Dispose();remoteCancel=null;remoteProgress=null;remoteDiscard=false;}
    }
    private void StartList(int offset)
    {
        remoteOffset=offset;remotePage=null;remoteSelected=null;remoteThumbnail=null;string kind=selectedScene?"scene":"object",query=remoteQuery;
        StartRemote(async(c,ct)=>{var p=await c.ListAsync(kind,query,offset,ct);return new($"{p.Total} results | {p.Rejected} rejected on page",p);});
    }
    private void EditServer(ServerProfile? p)
    {
        remoteSettings=true;editNew=p==null;editName=p?.Name??"Server";editUrl=p?.Url??"https://";editKey=p?.ApiKey??"";editPem=p?.PublicKeyPem??"";editTls=p?.VerifyTls??true;editHttp=p?.AllowInsecureHttp??false;editSignature=p?.Signature??SignaturePolicy.Optional;
    }
    private ServerProfile Edited()=>new(){Name=editName,Url=editUrl,ApiKey=editKey,PublicKeyPem=editPem,VerifyTls=editTls,AllowInsecureHttp=editHttp,Signature=editSignature};
    private void SaveServer(bool append)
    {
        try{var p=Edited();p.BaseUri();var list=serverProfiles.ToList();if(append||editNew||CurrentServer==null){list.Add(p);serverIndex=list.Count-1;}else list[serverIndex]=p;ServerProfiles.Save(ServerSettingsFile,list);serverProfiles=list.ToArray();remoteSettings=false;ResetRemoteSelection();remoteStatus="Settings saved.";}
        catch(Exception){remoteStatus="Invalid settings or unable to save. Check URL/key/policy.";}
    }
    private void DrawRemoteSettings()
    {
        UI.Label("Server name");UI.Input("server-name",ref editName,new Vec2(.30f,0));
        UI.Label("Server URL");UI.Input("server-url",ref editUrl,new Vec2(.30f,0));
        UI.Label("API key (optional)");UI.Input("server-api-key",ref editKey,new Vec2(.30f,0),TextContext.Password);
        if(UI.Button(editTls?"Verify TLS: ON":"Verify TLS: OFF"))editTls=!editTls;
        if(UI.Button(editHttp?"Allow HTTP: ON":"Allow HTTP: OFF"))editHttp=!editHttp;
        if(UI.Button("Signature: "+editSignature))editSignature=editSignature switch{SignaturePolicy.Optional=>SignaturePolicy.Required,SignaturePolicy.Required=>SignaturePolicy.Disabled,_=>SignaturePolicy.Optional};
        UI.Label(editPem.Length>0?"Trusted public key installed":"No trusted public key");
        UI.Label("Import PEM via servers.json");
        if(editPem.Length>0&&UI.Button("Remove trusted key"))editPem="";
        if(!editTls||editHttp)UI.Label("Unsafe transport: API key may leak");
        if(UI.Button("Test settings"))StartRemote(async(c,ct)=>new(await c.TestConnectionAsync(ct)),Edited());
        if(UI.Button("Save settings"))SaveServer(false);if(!editNew){UI.SameLine();if(UI.Button("Save as new"))SaveServer(true);}
        if(UI.Button("Cancel settings")){remoteSettings=false;remoteStatus="";}
    }
    private void ImportServers()
    {
        try{string path=Path.Combine(modelDirectory!,"servers.json");if(!File.Exists(path))throw new FileNotFoundException();var list=ServerProfiles.Load(path);if(list.Length==0)throw new InvalidDataException();ServerProfiles.Save(ServerSettingsFile,list);serverProfiles=list;serverIndex=0;remoteSettings=false;ResetRemoteSelection();remoteStatus="Imported server profiles.";}
        catch(Exception){remoteStatus="Import failed: check models/servers.json.";}
    }
    private void DrawRemotePicker()
    {
        if(remoteWork!=null){UI.Label(remoteStatus);var p=remoteProgress;if(p!=null)UI.Label($"{p.Phase}: {p.Received/1048576.0:F1}/{p.Total/1048576.0:F1} MiB ({(p.Total>0?100.0*p.Received/p.Total:0):F0}%)");if(UI.Button("Cancel transfer"))remoteCancel?.Cancel();return;}
        if(remoteSettings){DrawRemoteSettings();if(remoteStatus.Length>0)UI.Label(remoteStatus);return;}
        if(UI.Button("Local models")){CloseRemote();Refresh();return;}
        if(CurrentServer!=null){UI.Label("Server: "+ShortName(CurrentServer.Name,30));if(serverProfiles.Length>1&&UI.Button("Next server")){serverIndex=(serverIndex+1)%serverProfiles.Length;ResetRemoteSelection();}if(UI.Button("Server settings"))EditServer(CurrentServer);UI.SameLine();if(UI.Button("New"))EditServer(null);}
        else if(UI.Button("Add server"))EditServer(null);
        if(UI.Button("Import servers.json (replace)"))ImportServers();
        if(CurrentServer is { } current){
            UI.Label(current.VerifyTls&&!current.AllowInsecureHttp?"TLS verification ON":"Check transport security");
            if(UI.Button("Test connection"))StartRemote(async(c,ct)=>new(await c.TestConnectionAsync(ct)));
            if(remoteSelected is { } selected){
                UI.Label(ShortName(selected.Name,30));UI.Label($"{selected.Format.ToUpperInvariant()} | {selected.GaussianCount:N0} | {selected.Trust}");
                if(remoteThumbnail!=null)UI.Image(remoteThumbnail,new Vec2(.16f,.16f));
                if(UI.Button("Download model"))StartRemote(async(c,ct)=>{var d=await c.DownloadAsync(selected,p=>remoteProgress=p,ct);return new(d.Cached?"Cache verified":"Download verified",Download:d);});
                if(UI.Button("Back to results")){remoteSelected=null;remoteThumbnail=null;}
            }else{
                UI.Label("Search name");UI.Input("remote-search",ref remoteQuery,new Vec2(.30f,0));if(UI.Button("Search / refresh"))StartList(0);
                if(remotePage is { } page){
                    UI.Label("Model | source Gaussians");
                    for(int i=0;i<page.Items.Length;i++){var item=page.Items[i];if(UI.Button($"{i+1}. {ShortName(item.Name,16)} | {item.GaussianCount:N0} | {item.Format}")){remoteSelected=item;remoteThumbnail=null;if(item.Assets.Any(a=>a.Role=="thumbnail"))StartRemote(async(c,ct)=>new("Thumbnail verified",Thumbnail:await c.ThumbnailAsync(item,ct)));}}
                    if(page.Offset>0&&UI.Button("Previous results"))StartList(Math.Max(0,page.Offset-RemoteClient.PageSize));
                    if(page.Offset+RemoteClient.PageSize<page.Total&&UI.Button("Next results"))StartList(page.Offset+RemoteClient.PageSize);
                }
            }
        }
        if(remoteStatus.Length>0)UI.Label(remoteStatus);
    }
}
