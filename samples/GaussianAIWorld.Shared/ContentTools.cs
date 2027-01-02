using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Numerics;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace GSdnt.ContentRuntime;

// No renderer or engine calls here. Capture the user frame on the host thread.
public sealed class ContentTools
{
    readonly ContentOperations world;
    readonly bool generation;
    readonly Action<string> report;
    public JArray Schema { get; }
    public ContentTools(ContentOperations world,bool generation,Action<string>? report=null)
    {
        this.world=world;this.generation=generation;this.report=report??(_=>{});
        using var stream=typeof(ContentTools).Assembly.GetManifestResourceStream("GSdnt.ContentRuntime.functions.json") ?? throw new InvalidOperationException("Missing tool schema.");
        using var reader=new StreamReader(stream);
        Schema=JArray.Parse(reader.ReadToEnd());
        var generate=Schema.First(x=>(string?)x["function"]?["name"]=="generate_and_place");
        if(!generation)Schema.Remove(generate);
        else {
            var models=world.AllowedGeneratorModels;
            if(models.Length==0)((JObject)generate["function"]!["parameters"]!["properties"]!).Remove("generator");
            else generate["function"]!["parameters"]!["properties"]!["generator"]!["enum"]=new JArray(models);
        }
    }
    static JObject Vec(Vector3 v)=>new JObject{["x"]=v.X,["y"]=v.Y,["z"]=v.Z};
    static JObject Item(ContentInstance o)=>new JObject{["instance_id"]=o.InstanceId.ToString(),["content_id"]=o.ContentId?.ToString(),["name"]=o.Name,["position"]=Vec(o.Position),["rotation_degrees"]=Vec(o.RotationDegrees),["scale"]=o.Scale,["state"]=o.State.ToString()};
    static void Validate(JToken value,JToken schema)
    {
        var type=(string?)schema["type"];
        if(type=="object"){
            if(!(value is JObject obj))throw new ArgumentException("Expected object.");
            var props=(JObject)schema["properties"]!;
            foreach(var p in obj.Properties()){if(!props.TryGetValue(p.Name,out var s))throw new ArgumentException("Unknown argument: "+p.Name);Validate(p.Value,s);}
            foreach(var r in (JArray)schema["required"]!)if(obj[(string)r!]==null)throw new ArgumentException("Missing argument: "+r);
        }else if(type=="string"){
            if(value.Type!=JTokenType.String)throw new ArgumentException("Expected string.");var s=(string)value!;
            if(s.Length<((int?)schema["minLength"]??0)||s.Length>((int?)schema["maxLength"]??4096))throw new ArgumentException("String length.");
            if(schema["enum"] is JArray choices&&!choices.Any(x=>(string?)x==s))throw new ArgumentException("Invalid choice.");
            if((string?)schema["format"]=="uuid"&&(!Guid.TryParse(s,out var id)||id==Guid.Empty))throw new ArgumentException("Invalid UUID.");
        }else if(type=="number"||type=="integer"){
            if(value.Type!=JTokenType.Integer&&(type=="integer"||value.Type!=JTokenType.Float))throw new ArgumentException("Expected number.");
            double n=(double)value;if(double.IsNaN(n)||double.IsInfinity(n)||n<((double?)schema["minimum"]??-double.MaxValue)||n>((double?)schema["maximum"]??int.MaxValue))throw new ArgumentException("Number out of range.");
        }else throw new ArgumentException("Unsupported schema.");
    }
    public async Task<JObject> ExecuteAsync(string name,string arguments,UserFrame frame,Action<Guid> jobStarted,CancellationToken ct)
    {
        Guid? job=null;
        try{
            ct.ThrowIfCancellationRequested();
            if(arguments.Length>20000)throw new ArgumentException("Arguments too large.");
            var spec=Schema.FirstOrDefault(x=>(string?)x["function"]?["name"]==name)?["function"]?["parameters"]??throw new ArgumentException("Unavailable tool.");
            var a=JObject.Parse(arguments,new JsonLoadSettings{DuplicatePropertyNameHandling=DuplicatePropertyNameHandling.Error});Validate(a,spec);
            string S(string k)=>(string)a[k]!;
            Guid Id(string k)=>Guid.Parse(S(k));
            Vector3 V(string k){var p=a[k]!;return new Vector3((float)p["x"]!,(float)p["y"]!,(float)p["z"]!);}
            Vector3 Position()=>S("frame")=="user"?frame.Resolve(V("position")):V("position");
            JToken result;
            switch(name){
                case "list_instances":result=new JArray(world.ListInstances().Select(Item));break;
                case "search_content":result=new JArray((await world.SearchContentAsync(S("query"),(int)a["offset"]!,ct).ConfigureAwait(false)).Take(30).Select(o=>new JObject{["content_id"]=o.Id.ToString(),["name"]=o.Name}));break;
                case "place_content":result=Item(await world.PlaceAsync(Id("content_id"),S("name"),Position(),(float)a["scale"]!,ct).ConfigureAwait(false));break;
                case "generate_and_place":
                    if(!generation)throw new InvalidOperationException("Generation disabled.");
                    Action<Guid> started=id=>{job=id;jobStarted(id);};
                    result=Item(await (a["generator"]==null
                        ? world.GenerateAndPlaceAsync(S("name"),S("prompt"),Position(),started,(float)a["scale"]!,ct)
                        : world.GenerateAndPlaceWithModelAsync(S("name"),S("prompt"),S("generator"),Position(),started,(float)a["scale"]!,ct)).ConfigureAwait(false));break;
                case "move_instance":result=Item(world.MoveInstance(Id("instance_id"),Position()));break;
                case "rotate_instance":result=Item(world.RotateInstance(Id("instance_id"),V("rotation_degrees")));break;
                case "scale_instance":result=Item(world.ScaleInstance(Id("instance_id"),(float)a["scale"]!));break;
                case "remove_instance":result=new JValue(await world.RemoveInstanceAsync(Id("instance_id")).ConfigureAwait(false));break;
                default:throw new ArgumentException("Unknown tool.");
            }
            return new JObject{["ok"]=true,["result"]=result};
        }catch(OperationCanceledException){throw;}catch(ContentStageException e){
            var jobId=e.JobId??job;
            bool generated=name=="generate_and_place"&&e.ContentId.HasValue;
            var message=generated?"Generation succeeded, but local placement failed. Reuse content_id with place_content; do not regenerate.":"Operation failed at "+e.Stage+". Check Hub history before retrying.";
            report(e.Message+"; job="+jobId+"; content="+e.ContentId);
            return new JObject{["ok"]=false,["error"]=message,["stage"]=e.Stage,["exception_type"]=e.InnerException?.GetType().Name,["diagnostic"]=e.Diagnostic,["job_id"]=jobId?.ToString(),["content_id"]=e.ContentId?.ToString(),["generation_completed"]=generated};
        }catch(ArgumentException){return new JObject{["ok"]=false,["error"]="Invalid arguments or transform."};}catch(KeyNotFoundException){return new JObject{["ok"]=false,["error"]="Instance not found."};}catch(Exception e){report("Tool failure: "+e.GetType().Name);return new JObject{["ok"]=false,["error"]="Operation failed. Inspect host/Hub status before retrying; generation may already have been submitted."};}
    }
}
