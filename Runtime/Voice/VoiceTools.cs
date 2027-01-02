using System;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using GSdnt.ContentRuntime;
using Newtonsoft.Json;
using VoiceEngine.Core.Realtime;

namespace GSdnt
{
    /// <summary>Optional binding to an application-owned RealtimeEngine. Register before ConnectAsync.
    /// The application may register VRM or other tools on the same engine. No second LLM session is created.</summary>
    public static class VoiceTools
    {
        public static void Register(RealtimeEngine engine, ContentManager world, VoiceGenerationPermit permit)
        {
            if(engine==null||world==null||permit==null)throw new ArgumentNullException();
            var dispatch=world.CreateToolDispatcher();
            foreach(var entry in world.GetToolSchema()){
                var f=entry["function"];string name=(string)f["name"];
                using(var doc=JsonDocument.Parse(f["parameters"].ToString(Formatting.None))){
                    engine.Register(new RealtimeTool(name,(string)f["description"]??name,doc.RootElement.Clone(),
                        (args,ct)=>Execute(dispatch,permit,name,args,ct)));
                }
            }
        }
        static async Task<object> Execute(Func<string,string,CancellationToken,Task<Newtonsoft.Json.Linq.JObject>> dispatch,
            VoiceGenerationPermit permit,string name,JsonElement args,CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            if(name=="generate_and_place"&&!permit.TryConsume())
                return new{ok=false,error="Generation grant consumed. Ask the operator to allow next generation. Never retry automatically."};
            var result=await dispatch(name,args.GetRawText(),ct).ConfigureAwait(false);
            using(var doc=JsonDocument.Parse(result.ToString(Formatting.None)))return doc.RootElement.Clone();
        }
    }
}
