using System;
using System.Threading;
using System.Threading.Tasks;
using GaussianAIWorld;
using UnityEditor;
using UnityEngine;
using VoiceEngine.Core.Realtime;

namespace GaussianSplat.Unity
{
    // Drafts are deliberately not serialized into Editor layouts or scene assets.
    public sealed class GaussianWorldSettingsWindow : EditorWindow
    {
        [NonSerialized] private WorldSettings draft;
        [NonSerialized] private CancellationTokenSource probe;
        private bool local, dirty, failed, advanced;
        private int tab;
        private Vector2 scroll;
        private string status = "";

        [MenuItem("GaussianSplat/AI World Connection Settings")]
        public static void Open() => GetWindow<GaussianWorldSettingsWindow>("AI World Settings");
        private void OnEnable() { minSize = new Vector2(440, 380); EditorApplication.playModeStateChanged += PlayModeChanged; Reload(); }
        private void OnDisable() { EditorApplication.playModeStateChanged -= PlayModeChanged; probe?.Cancel(); draft = null; }
        private void PlayModeChanged(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.ExitingEditMode) probe?.Cancel();
            if (state == PlayModeStateChange.EnteredEditMode)
            {
                if (!dirty) Reload();
                else status = "Unsaved draft predates Play. Reload saved settings if they changed during Play.";
                Repaint();
            }
        }
        private void Reload()
        {
            try { draft = GaussianWorldController.LoadLocalSettings(); local = GaussianWorldController.LocalModeSelected; failed = false; dirty = false; status = "Saved settings loaded."; }
            catch (Exception e) { draft = null; failed = true; status = "Settings load failed: " + e.GetType().Name; }
        }
        private bool ConfirmTransport(bool unsafeTransport)
        {
            return !unsafeTransport || EditorUtility.DisplayDialog("Unsafe transport", "TLS verification is disabled or HTTP/WS is enabled. Use only on a controlled development network; API keys can be intercepted.", "Continue", "Cancel");
        }
        private static bool UnsafeUrl(string url) => (url ?? "").StartsWith("http://", StringComparison.OrdinalIgnoreCase) || (url ?? "").StartsWith("ws://", StringComparison.OrdinalIgnoreCase);
        private bool UnsafeSettings() => !draft.Hub.VerifyTls || !draft.Llm.VerifyTls || !draft.Voice.VerifyTls || UnsafeUrl(draft.Hub.Url) || UnsafeUrl(draft.Llm.Url) || UnsafeUrl(draft.Voice.Url);
        private void Save()
        {
            try
            {
                if (!ConfirmTransport(UnsafeSettings())) return;
                GaussianWorldController.SaveLocalSettings(draft);
                GaussianWorldController.SetLocalMode(local);
                dirty = false; status = "Saved locally. Next Play uses these settings (environment overrides still apply).";
            }
            catch (Exception e) { status = "Save failed: " + e.GetType().Name + ". Check URL, model, generator and key."; }
        }
        private async void Test()
        {
            if (probe != null || draft == null) return;
            var request = new CancellationTokenSource(TimeSpan.FromSeconds(20));
            probe = request;
            try
            {
                status = "Testing connection (no generation or microphone)..."; Repaint();
                if (tab == 0)
                {
                    if (string.IsNullOrWhiteSpace(draft.Hub.Url))
                    {
                        var profile = GaussianHubClient.ResolveProfile();
                        if (!ConfirmTransport(profile.TransportWarning() != null)) { status = "Cancelled."; return; }
                        using (var client = GaussianHubClient.FromProfile(profile)) await client.TestConnectionAsync(request.Token);
                        status = "Hub /v1/info reachable. Generation not tested.";
                    }
                    else
                    {
                        if (!ConfirmTransport(!draft.Hub.VerifyTls || UnsafeUrl(draft.Hub.Url))) { status = "Cancelled."; return; }
                        // Never display arbitrary server-provided model names or exception strings here.
                        using (var client = GaussianHubClient.FromProfile(draft.Hub.Profile())) await client.TestConnectionAsync(request.Token);
                        status = "Hub /v1/info reachable. Generation not tested.";
                    }
                }
                else if (tab == 1)
                {
                    draft.Llm.Validate();
                    if (!ConfirmTransport(!draft.Llm.VerifyTls || UnsafeUrl(draft.Llm.Url))) { status = "Cancelled."; return; }
                    // Read-only /models probe, independent of a live world or registered tools.
                    using (var dialogue = draft.Llm.Connect(null)) status = await dialogue.TestConnectionAsync(request.Token);
                }
                else
                {
                    draft.Voice.Validate();
                    if (!ConfirmTransport(!draft.Voice.VerifyTls || UnsafeUrl(draft.Voice.Url))) { status = "Cancelled."; return; }
                    status = await TestRealtime(draft.Voice, request.Token);
                }
            }
            catch (OperationCanceledException) { status = "Test cancelled or timed out."; }
            catch (Exception e) { status = "Test failed: " + e.GetType().Name + ". Check URL, key, model and certificate trust."; }
            finally { probe = null; request.Cancel(); request.Dispose(); if (this != null) Repaint(); }
        }
        // No microphone, AudioSource, world tools or response.create. Connect only
        // long enough for the Realtime session to acknowledge its configuration.
        private static async Task<string> TestRealtime(VoiceSettings v, CancellationToken ct)
        {
            using (var engine = new RealtimeEngine(new RealtimeSettings {
                Url=v.Url, Model=v.Model, ApiKey=v.ApiKey, Voice=v.Voice,
                TranscriptionLanguage=v.Language, TranscriptionModel=v.NormalizedTranscriptionModel(),
                SkipTlsVerification=!v.VerifyTls, HalfDuplex=true, AecRecordWav=false, AecLogEvents=false }))
            {
                var connect = engine.ConnectAsync();
                try
                {
                    if (await Task.WhenAny(connect, Task.Delay(Timeout.Infinite, ct)) != connect) ct.ThrowIfCancellationRequested();
                    await connect;
                    if (!engine.Connected) throw new InvalidOperationException("Session not ready.");
                    return "Realtime session ready. Microphone, inference and generation not tested.";
                }
                finally
                {
                    _ = connect.ContinueWith(t => { _ = t.Exception; }, CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.Default);
                    _ = engine.Completion.ContinueWith(t => { _ = t.Exception; }, CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.Default);
                }
            }
        }
        private void OnGUI()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                probe?.Cancel();
                EditorGUILayout.HelpBox("Exit Play mode to edit these settings. Runtime controls are available in the sample.", MessageType.Info); return;
            }
            scroll = EditorGUILayout.BeginScrollView(scroll);
            try
            {
                EditorGUILayout.LabelField("Gaussian AI World", EditorStyles.boldLabel);
                EditorGUILayout.HelpBox("Configure before Play. API keys are masked, saved as local plaintext outside Assets (not encrypted), never embedded in scenes or prefabs. Hub and LLM environment overrides take priority at runtime; tests use the draft shown here.", MessageType.Info);
                EditorGUILayout.LabelField(status, EditorStyles.wordWrappedLabel);
                if (failed || draft == null) { if (GUILayout.Button("Retry loading settings")) Reload(); return; }
                using (new EditorGUI.DisabledScope(probe != null))
                {
                    EditorGUI.BeginChangeCheck();
                    local = EditorGUILayout.Toggle("Local robot only (offline)", local);
                    tab = GUILayout.Toolbar(tab, new[]{"Hub", "Text LLM", "Realtime voice"});
                    advanced = EditorGUILayout.Foldout(advanced, "Advanced / transport settings", true);
                    if (tab == 0) DrawHub();
                    else if (tab == 1) DrawLlm();
                    else DrawVoice();
                    if (EditorGUI.EndChangeCheck()) dirty = true;
                    if (UnsafeSettings()) EditorGUILayout.HelpBox("Unsafe transport configuration. Use trusted HTTPS/WSS with TLS validation by default.", MessageType.Warning);
                    if (GUILayout.Button("Test connection")) Test();
                    if (GUILayout.Button(dirty ? "Save changes" : "Save settings")) Save();
                    if (GUILayout.Button("Reload saved settings") && (!dirty || EditorUtility.DisplayDialog("Discard changes?", "Reload saved settings?", "Reload", "Cancel"))) Reload();
                }
                if (probe != null && GUILayout.Button("Cancel test")) probe.Cancel();
                EditorGUILayout.Space();
                EditorGUILayout.LabelField("Local file (do not share)", EditorStyles.miniLabel);
                EditorGUILayout.SelectableLabel(GaussianWorldController.LocalSettingsPath, EditorStyles.textField, GUILayout.Height(EditorGUIUtility.singleLineHeight));
            }
            finally { EditorGUILayout.EndScrollView(); }
        }
        private void DrawHub()
        {
            var s = draft.Hub;
            string url = EditorGUILayout.TextField("Server URL", s.Url);
            if (url != s.Url) { s.Url = url; s.ApiKey = ""; s.Service = ""; }
            if (string.IsNullOrWhiteSpace(s.Url))
            {
                EditorGUILayout.HelpBox("Blank uses the active Hub profile (or configured environment fallback).", MessageType.Info);
                if (GUILayout.Button("Open shared Hub profiles")) GaussianHubSettingsWindow.Open();
            }
            else s.ApiKey = EditorGUILayout.PasswordField("API key", s.ApiKey);
            var names = new[]{"auto", "idol", "gaussianart-static", "gaussianart-animated"};
            int current = Array.IndexOf(names, s.Generator);
            int next = EditorGUILayout.Popup("Generator", Math.Max(0,current), names);
            if (next != current) s.Generator = names[next];
            if (advanced) { s.Service = EditorGUILayout.TextField("Service UUID (optional)", s.Service); s.VerifyTls = EditorGUILayout.Toggle("Verify TLS", s.VerifyTls); s.AllowLoopbackHttp = EditorGUILayout.Toggle("Allow loopback HTTP", s.AllowLoopbackHttp); }
        }
        private void DrawLlm()
        {
            var s = draft.Llm;
            string url = EditorGUILayout.TextField("Base URL (/v1)", s.Url);
            if (url != s.Url) { s.Url = url; s.Key = ""; }
            s.Model = EditorGUILayout.TextField("Model", s.Model);
            s.Key = EditorGUILayout.PasswordField("API key", s.Key);
            s.Effort = EditorGUILayout.TextField("Reasoning effort", s.Effort);
            if (advanced) s.VerifyTls = EditorGUILayout.Toggle("Verify TLS", s.VerifyTls);
            EditorGUILayout.HelpBox("Optional for voice-only or direct C# API applications. Test queries /models, not inference.", MessageType.Info);
        }
        private void DrawVoice()
        {
            var s = draft.Voice;
            string url = EditorGUILayout.TextField("Realtime WSS URL", s.Url);
            if (url != s.Url) { s.Url = url; s.ApiKey = ""; }
            s.Model = EditorGUILayout.TextField("Model / profile", s.Model);
            s.ApiKey = EditorGUILayout.PasswordField("API key", s.ApiKey);
            s.Voice = EditorGUILayout.TextField("Voice", s.Voice);
            s.Language = EditorGUILayout.TextField("Transcription language", s.Language);
            s.TranscriptionModel = EditorGUILayout.TextField("Transcription model (optional)", s.TranscriptionModel);
            if (advanced) s.VerifyTls = EditorGUILayout.Toggle("Verify TLS", s.VerifyTls);
            EditorGUILayout.HelpBox("Blank transcription model uses the Gateway profile default (Gateway v1.6.0+). Test opens a Realtime session without microphone or inference. Voice starts only when requested in Play.", MessageType.Info);
        }
    }
}
