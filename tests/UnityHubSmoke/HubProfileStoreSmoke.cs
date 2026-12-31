using System.Text.Json;
using GaussianSplat.Core.Remote;

internal static class HubProfileStoreSmoke
{
    public static void Run(string root, ServerProfile signedProfile)
    {
        static void Check(bool ok, string name)
        { if (!ok) throw new Exception(name); Console.WriteLine("PASS: Hub settings / " + name); }
        static void Reject(Action action, string name)
        {
            try { action(); }
            catch (Exception e) when (e is IOException or InvalidDataException or ArgumentException or InvalidOperationException or
                Newtonsoft.Json.JsonException or System.Security.Cryptography.CryptographicException)
            { Check(true, name); return; }
            throw new Exception("Accepted: " + name);
        }
        string dir = Path.Combine(root, "settings-private"), path = Path.Combine(dir, "hub-profiles.json");
        var plain = new ServerProfile { Name = "Fixture HTTPS", Url = "https://hub.invalid:37750",
            ApiKey = "fixture-key", Signature = SignaturePolicy.Disabled };
        var pinned = signedProfile with { Name = "Fixture signed", ApiKey = "fixture-other-key" };
        Check(HubProfileStore.Load(path).Active == null && !Directory.Exists(dir), "missing store does not create files");
        HubProfileStore.Save(path, new[] { plain, pinned }, 1);
        var saved = HubProfileStore.Load(path);
        Check(saved.ActiveIndex == 1 && saved.Active == pinned && saved.Profiles[0] == plain, "round-trip profiles, selection and policies");
        if (OperatingSystem.IsLinux() || OperatingSystem.IsMacOS())
        {
            Check(File.GetUnixFileMode(dir) == (UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute), "directory mode 0700");
            Check(File.GetUnixFileMode(path) == (UnixFileMode.UserRead | UnixFileMode.UserWrite), "file mode 0600");
        }
        HubProfileStore.Save(path, new[] { plain }, 0);
        Check(HubProfileStore.Load(path).Active == plain, "replace existing settings");
        byte[] before = File.ReadAllBytes(path);
        Reject(() => HubProfileStore.Save(path, new[] { plain with { ApiKey = "" } }, 0), "missing API key rejected");
        Reject(() => HubProfileStore.Save(path, new[] { plain with { Signature = SignaturePolicy.Required } }, 0), "Required without key rejected");
        Reject(() => HubProfileStore.Save(path, new[] { plain }, 3), "bad active index rejected");
        Reject(() => HubProfileStore.Save(path, new[] { plain with { PublicKeyPem = "-----BEGIN PRIVATE KEY-----\nfixture\n-----END PRIVATE KEY-----" } }, 0), "private signing key rejected even in Disabled");
        Check(File.ReadAllBytes(path).SequenceEqual(before), "failed validation preserves prior settings");
        string import = Path.Combine(root, "import-profile.json");
        File.WriteAllText(import, JsonSerializer.Serialize(new[] { new { name = "Import", url = plain.Url, apiKey = plain.ApiKey,
            verifyTls = false, allowInsecureHttp = false, signature = "disabled", publicKeyPem = "" } }));
        byte[] original = File.ReadAllBytes(import);
        var profiles = HubProfileStore.Import(import);
        Check(profiles.Length == 1 && !profiles[0].VerifyTls && profiles[0].Signature == SignaturePolicy.Disabled && profiles[0].ApiKey == plain.ApiKey, "StereoKit import preserves explicit TLS and signature policy");
        Check(File.ReadAllBytes(import).SequenceEqual(original) && File.ReadAllBytes(path).SequenceEqual(before), "import is read-only until Save");
        File.WriteAllText(import, "[{\"url\":\"https://hub.invalid\",\"apiKey\":\"fixture-key\",\"verifyTls\":\"false\"}]");
        Reject(() => HubProfileStore.Import(import), "invalid boolean rejected");
        File.WriteAllText(import, "[{\"url\":\"https://hub.invalid\",\"apiKey\":\"fixture-key\",\"verifyTLS\":false}]");
        Reject(() => HubProfileStore.Import(import), "unknown security field rejected");
        File.WriteAllText(import, "[{\"url\":\"https://hub.invalid\",\"apiKey\":\"fixture-key\",\"verifyTls\":true,\"verifyTls\":false}]");
        Reject(() => HubProfileStore.Import(import), "duplicate security field rejected");
        File.WriteAllText(import, "[{\"url\":\"https://hub.invalid\",\"apiKey\":\"fixture-key\"}]");
        var defaults = HubProfileStore.Import(import)[0];
        Check(defaults.VerifyTls && defaults.Signature == SignaturePolicy.Optional && !defaults.AllowInsecureHttp, "import defaults fail closed");
        var names = new[] { "GS_HUB_URL", "GS_API_KEY", "GS_HUB_SIGNATURE", "GS_HUB_PUBLIC_KEY", "GS_HUB_VERIFY_TLS", "GS_HUB_ALLOW_LOOPBACK_HTTP" };
        var previous = names.Select(Environment.GetEnvironmentVariable).ToArray();
        try
        {
            foreach (var n in names) Environment.SetEnvironmentVariable(n, null);
            Environment.SetEnvironmentVariable("GS_HUB_URL", "https://fallback.invalid");
            Environment.SetEnvironmentVariable("GS_API_KEY", "fallback-fixture");
            Check(HubProfileStore.Resolve(path) == plain, "saved profile takes precedence over environment");
            File.WriteAllText(path, "invalid JSON");
            Reject(() => HubProfileStore.Resolve(path), "corrupt settings do not silently fall back");
            HubProfileStore.Save(path, Array.Empty<ServerProfile>(), -1);
            Check(HubProfileStore.Resolve(path).Url == "https://fallback.invalid", "empty store retains environment route");
        }
        finally { for (int i = 0; i < names.Length; i++) Environment.SetEnvironmentVariable(names[i], previous[i]); }
        if (OperatingSystem.IsLinux() || OperatingSystem.IsMacOS())
        {
            File.Delete(path);
            string sentinel = Path.Combine(root, "do-not-overwrite.txt"); File.WriteAllText(sentinel, "fixture");
            File.CreateSymbolicLink(path, sentinel);
            Reject(() => HubProfileStore.Save(path, new[] { plain }, 0), "symlink destination rejected");
            Check(File.ReadAllText(sentinel) == "fixture", "symlink target unchanged");
            File.Delete(path);
        }
    }
}
