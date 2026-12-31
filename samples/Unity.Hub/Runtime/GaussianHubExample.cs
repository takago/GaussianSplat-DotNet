using System;
using System.Threading;
using System.Threading.Tasks;
using GaussianSplat.Core.Remote;
using UnityEngine;

namespace GaussianSplat.Unity.Samples
{
    // Desktop GUI for catalogue search. The library is also usable without this UI.
    public sealed class GaussianHubExample : MonoBehaviour
    {
        public Shader gaussianShader;
        private string query = "", status = "Search the Hub Object catalogue.";
        private int offset, total;
        public GaussianObjectQuality quality = GaussianObjectQuality.Balanced;
        [Range(1, 1048576)] public int maxGaussians = 50000;
        private string budgetText;
        private Guid displayedId;
        private Vector2 scroll;
        private RemoteManifest[] items = Array.Empty<RemoteManifest>();
        private CancellationTokenSource work;
        private GaussianSplatPlayer current;
        [NonSerialized] private ServerProfile sessionProfile; // pin catalogue and subsequent loads to one Hub
        private async void Run(Func<GaussianHubClient,CancellationToken,Task> action)
        {
            if (work != null) return;
            var request = new CancellationTokenSource(); work = request;
            try {
                sessionProfile ??= GaussianHubClient.ResolveProfile();
                using (var hub = GaussianHubClient.FromProfile(sessionProfile)) await action(hub, request.Token);
            }
            catch (OperationCanceledException) { status = "Cancelled"; }
            catch (Exception e) { status = "Hub operation failed: " + e.GetType().Name + ". Check GaussianSplat > Hub Settings."; }
            finally { work = null; request.Dispose(); }
        }
        private void Search(int start) => Run(async (hub,ct) => {
            status = await hub.TestConnectionAsync(ct);
            var page = await hub.ListAsync(query,start,ct); ct.ThrowIfCancellationRequested();
            items = page.Items; offset = page.Offset; total = page.Total;
            status = $"Total: {total}, rejected: {page.Rejected}";
        });
        private void Show(Guid id) => Run(async (hub,ct) => {
            status = "Verifying and loading...";
            if (current == null) current = await hub.CreateAsync(id,gaussianShader,quality,maxGaussians,transform,ct);
            else await hub.LoadAsync(current,id,quality,maxGaussians,ct);
            displayedId = id;
            status = $"Ready: {current.Count:N0}/{current.SourceCount:N0}";
        });
        private void OnGUI()
        {
            GUILayout.BeginArea(new Rect(12,12,400,Mathf.Max(150,Screen.height-24)),GUI.skin.box);
            GUILayout.Label(sessionProfile == null ? "Hub: saved settings / environment" : "Hub: " + sessionProfile.Name);
            GUILayout.Label(status); GUI.enabled = work == null;
            scroll = GUILayout.BeginScrollView(scroll);
            bool validBudget = GaussianLoadBudgetControls.Draw(ref quality, ref maxGaussians, ref budgetText, current);
            GUI.enabled = work == null && validBudget && current != null && displayedId != Guid.Empty;
            if (GUILayout.Button("Reload displayed Object")) Show(displayedId);
            GUI.enabled = work == null;
            query = GUILayout.TextField(query,200);
            if (GUILayout.Button("Search / refresh Objects")) Search(0);
            GUI.enabled = work == null && validBudget;
            foreach(var item in items) if(GUILayout.Button($"{item.Name} | {item.Format} | {item.GaussianCount:N0}")) { Show(item.Id); break; }
            GUI.enabled = work == null;
            if(offset>0 && GUILayout.Button("Previous")) Search(Math.Max(0,offset-RemoteClient.PageSize));
            if(offset+RemoteClient.PageSize<total && GUILayout.Button("Next")) Search(offset+RemoteClient.PageSize);
            if(GUILayout.Button("Remove displayed Object") && current!=null) { Destroy(current.gameObject);current=null;displayedId=Guid.Empty; }
            GUILayout.EndScrollView();
            GUI.enabled=work!=null;
            if(GUILayout.Button("Cancel wait/load"))work?.Cancel();
            GUI.enabled=true;GUILayout.EndArea();
        }
        private void OnDisable()=>work?.Cancel();
    }
}
