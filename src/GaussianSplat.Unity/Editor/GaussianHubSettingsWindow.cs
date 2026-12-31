using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using GaussianSplat.Core.Remote;
using UnityEditor;
using UnityEngine;

namespace GaussianSplat.Unity
{
    // Deliberately not a ScriptableObject asset or serialized EditorWindow fields.
    // The private draft and API key never enter a scene, prefab or project settings.
    public sealed class GaussianHubSettingsWindow : EditorWindow
    {
        private sealed class Draft
        {
            public string Name = "Hub", Url = "https://", Key = "", Pem = "";
            public bool VerifyTls = true, AllowHttp;
            public SignaturePolicy Signature = SignaturePolicy.Disabled;
            public Draft() { }
            public Draft(ServerProfile p)
            { Name = p.Name; Url = p.Url; Key = p.ApiKey; Pem = p.PublicKeyPem;
                VerifyTls = p.VerifyTls; AllowHttp = p.AllowInsecureHttp; Signature = p.Signature; }
            public ServerProfile Profile() => new ServerProfile { Name = Name.Trim(), Url = Url.Trim(), ApiKey = Key,
                VerifyTls = VerifyTls, AllowInsecureHttp = AllowHttp, Signature = Signature,
                PublicKeyPem = Signature == SignaturePolicy.Disabled ? "" : Pem.Trim() };
        }
        [NonSerialized] private List<Draft> drafts = new List<Draft>();
        private int selected = -1;
        private bool advanced, revealKey, loadFailed, dirty;
        private string status = "";
        private Vector2 scroll;
        [NonSerialized] private CancellationTokenSource test;

        [MenuItem("GaussianSplat/Hub Settings")]
        public static void Open() => GetWindow<GaussianHubSettingsWindow>("Hub Settings");
        private void OnEnable() { minSize = new Vector2(420, 340); Reload(); }
        private void OnDisable() { test?.Cancel(); drafts?.Clear(); }
        private void Reload()
        {
            try
            {
                var saved = HubProfileStore.Load(HubProfileStore.DefaultPath());
                drafts = saved.Profiles.Select(p => new Draft(p)).ToList();
                selected = saved.ActiveIndex; loadFailed = false; dirty = false; revealKey = false;
                status = drafts.Count == 0 ? "No saved profiles. Add a Hub or import servers.json." : "Saved settings loaded.";
            }
            catch (Exception e)
            { drafts = new List<Draft>(); selected = -1; loadFailed = true; dirty = false; status = "Settings could not be read (" + e.GetType().Name + ")."; }
        }
        private void Add()
        {
            if (drafts.Count >= HubProfileStore.MaxProfiles) return;
            drafts.Add(new Draft()); selected = drafts.Count - 1; dirty = true; revealKey = false;
        }
        private void Import()
        {
            string path = EditorUtility.OpenFilePanel("Import StereoKit servers.json", "", "json");
            if (string.IsNullOrEmpty(path)) return;
            try
            {
                var profiles = HubProfileStore.Import(path);
                if (!EditorUtility.DisplayDialog("Replace draft profiles?", "Import " + profiles.Length +
                    " profile(s). Current saved settings are unchanged until Save. The source file is not modified.", "Import", "Cancel")) return;
                drafts = profiles.Select(p => new Draft(p)).ToList(); selected = drafts.Count == 0 ? -1 : 0;
                dirty = true; revealKey = false; status = "Imported into draft. Review the selected server and save.";
            }
            catch (Exception e) { status = "Import rejected (" + e.GetType().Name + "). Check servers.json fields, API key and signature policy."; }
        }
        private static bool ConfirmUnsafe(IEnumerable<ServerProfile> profiles)
        {
            if (!profiles.Any(p => p.TransportWarning() != null)) return true;
            return EditorUtility.DisplayDialog("Unsafe Hub transport", "TLS verification is off or HTTP is enabled. " +
                "API keys and requests can be intercepted. Use only in a controlled development environment.", "Continue", "Cancel");
        }
        private void Save()
        {
            try
            {
                var profiles = drafts.Select(p => p.Profile()).ToArray();
                foreach (var p in profiles) HubProfileStore.Validate(p);
                if (!ConfirmUnsafe(profiles)) return;
                HubProfileStore.Save(HubProfileStore.DefaultPath(), profiles, selected);
                dirty = false; status = "Saved. Stop and restart Play mode to use the selected Hub.";
            }
            catch (Exception e) { status = "Save failed (" + e.GetType().Name + "). Check all profiles, URL, API key, public key and file access."; }
        }
        private async void TestConnection()
        {
            if (test != null || selected < 0 || selected >= drafts.Count) return;
            CancellationTokenSource request = null;
            try
            {
                var p = drafts[selected].Profile(); HubProfileStore.Validate(p);
                if (!ConfirmUnsafe(new[] { p })) return;
                request = new CancellationTokenSource(TimeSpan.FromSeconds(20)); test = request;
                status = "Testing HTTPS / Hub authentication..."; Repaint();
                using (var client = GaussianHubClient.FromProfile(p))
                    status = await client.TestConnectionAsync(request.Token);
            }
            catch (OperationCanceledException) { status = "Connection test cancelled or timed out."; }
            catch (Exception e) { status = "Connection test failed (" + e.GetType().Name + "). Check URL, API key, CA trust and signature policy."; }
            finally { if (request != null) { test = null; request.Dispose(); } if (this != null) Repaint(); }
        }
        private void OnGUI()
        {
            scroll = EditorGUILayout.BeginScrollView(scroll);
            EditorGUILayout.LabelField("GaussianSplat Hub Settings", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox("Settings are shared by this OS user, outside Unity projects. API keys are masked here but stored as local plaintext, not encrypted. Do not share the settings file. Stop/restart Play mode after changing servers.", MessageType.Info);
            EditorGUILayout.LabelField(status, EditorStyles.wordWrappedLabel);
            if (loadFailed)
            {
                EditorGUILayout.HelpBox("The current settings could not be loaded. Fix the file or explicitly replace it; no automatic overwrite or environment fallback.", MessageType.Error);
                if (GUILayout.Button("Retry load")) Reload();
                if (GUILayout.Button("Replace unreadable settings with new draft...") && EditorUtility.DisplayDialog("Replace settings?", "Saving a new draft will replace the existing settings. Back up the old file manually if needed.", "New draft", "Cancel"))
                { loadFailed = false; Add(); }
                EditorGUILayout.EndScrollView(); return;
            }
            using (new EditorGUI.DisabledScope(test != null))
            {
                EditorGUILayout.BeginHorizontal();
                using (new EditorGUI.DisabledScope(drafts.Count >= HubProfileStore.MaxProfiles)) if (GUILayout.Button("Add")) Add();
                if (GUILayout.Button("Import servers.json...")) Import();
                if (GUILayout.Button("Reload") && (!dirty || EditorUtility.DisplayDialog("Discard edits?", "Reload saved settings?", "Reload", "Cancel"))) Reload();
                EditorGUILayout.EndHorizontal();
                if (drafts.Count > 0)
                {
                    var labels = drafts.Select((p, i) => (i + 1) + ". " + p.Name).ToArray();
                    int next = EditorGUILayout.Popup("Active server", selected, labels);
                    if (next != selected) { selected = next; dirty = true; revealKey = false; }
                    var p = drafts[selected];
                    EditorGUI.BeginChangeCheck();
                    p.Name = EditorGUILayout.TextField("Name", p.Name);
                    p.Url = EditorGUILayout.TextField("Server URL", p.Url);
                    p.Key = revealKey ? EditorGUILayout.TextField("API key", p.Key) : EditorGUILayout.PasswordField("API key", p.Key);
                    revealKey = EditorGUILayout.Toggle("Show API key", revealKey);
                    advanced = EditorGUILayout.Foldout(advanced, "Advanced security settings", true);
                    if (advanced)
                    {
                        p.VerifyTls = EditorGUILayout.Toggle("Verify TLS certificate", p.VerifyTls);
                        p.AllowHttp = EditorGUILayout.Toggle("Allow insecure HTTP", p.AllowHttp);
                        p.Signature = (SignaturePolicy)EditorGUILayout.EnumPopup("Content signatures", p.Signature);
                        if (p.Signature != SignaturePolicy.Disabled)
                        {
                            EditorGUILayout.LabelField("Trusted SPKI public key PEM (not private key)");
                            p.Pem = EditorGUILayout.TextArea(p.Pem, GUILayout.MinHeight(65));
                        }
                    }
                    if (EditorGUI.EndChangeCheck()) dirty = true;
                    if (!p.VerifyTls || p.Url.StartsWith("http://", StringComparison.OrdinalIgnoreCase))
                        EditorGUILayout.HelpBox("Unsafe transport: API keys can be intercepted.", MessageType.Warning);
                    if (p.Signature == SignaturePolicy.Disabled)
                        EditorGUILayout.HelpBox("Content signature checks disabled. HTTPS verification and SHA-256 checks are independent and remain enabled unless explicitly changed.", MessageType.Info);
                    else if (p.Signature == SignaturePolicy.Optional && string.IsNullOrWhiteSpace(p.Pem))
                        EditorGUILayout.HelpBox("Optional without a trusted public key accepts unsigned content only. Signed content requires a trusted key.", MessageType.Info);
                    EditorGUILayout.BeginHorizontal();
                    if (GUILayout.Button("Test connection")) TestConnection();
                    if (GUILayout.Button("Remove selected") && EditorUtility.DisplayDialog("Remove profile?", "Remove from draft? Save to apply.", "Remove", "Cancel"))
                    { drafts.RemoveAt(selected); selected = Math.Min(selected, drafts.Count - 1); dirty = true; revealKey = false; }
                    EditorGUILayout.EndHorizontal();
                }
                else EditorGUILayout.HelpBox("With no saved profiles, samples use GS_HUB_URL and GS_API_KEY from the process environment.", MessageType.Info);
                if (GUILayout.Button(dirty ? "Save changes / active server" : "Save / active server")) Save();
            }
            if (test != null && GUILayout.Button("Cancel test")) test.Cancel();
            EditorGUILayout.EndScrollView();
        }
    }
}
