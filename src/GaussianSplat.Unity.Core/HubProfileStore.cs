using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace GaussianSplat.Core.Remote;

/// <summary>Desktop Unity's local, user-scoped Hub settings. Not a credential vault.</summary>
public sealed class HubProfileSettings
{
    public ServerProfile[] Profiles { get; }
    public int ActiveIndex { get; }
    public ServerProfile? Active => ActiveIndex < 0 ? null : Profiles[ActiveIndex];
    internal HubProfileSettings(ServerProfile[] profiles, int activeIndex)
    { Profiles = profiles; ActiveIndex = activeIndex; }
}

public static class HubProfileStore
{
    public const int MaxProfiles = 20;
    private const int MaxBytes = 128 * 1024;
    private static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);
    private static bool Linux => RuntimeInformation.IsOSPlatform(OSPlatform.Linux);
    private static bool Mac => RuntimeInformation.IsOSPlatform(OSPlatform.OSX);
    private static bool Windows => RuntimeInformation.IsOSPlatform(OSPlatform.Windows);
    [DllImport("libc", EntryPoint = "chmod", SetLastError = true)]
    private static extern int LinuxChmod(string path, uint mode);
    [DllImport("libSystem.B.dylib", EntryPoint = "chmod", SetLastError = true)]
    private static extern int MacChmod(string path, uint mode);

    public static string DefaultPath()
    {
        string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        string root = Windows ? Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)
            : Linux ? Path.Combine(home, ".config") : Mac ? Path.Combine(home, "Library", "Application Support")
            : throw new PlatformNotSupportedException("Hub Settings targets desktop Unity.");
        if (string.IsNullOrEmpty(root) || !Path.IsPathRooted(root))
            throw new InvalidOperationException("User settings directory is unavailable.");
        return Path.Combine(root, "GaussianSplat-DotNet", "Unity", "hub-profiles.json");
    }

    private static bool ExistsNoLink(string path)
    {
        try
        {
            if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
                throw new IOException("Refusing a symlinked Hub settings path.");
            return true;
        }
        catch (FileNotFoundException) { return false; }
        catch (DirectoryNotFoundException) { return false; }
    }

    private static bool FileExistsNoLink(string path)
    {
        if (!ExistsNoLink(path)) return false;
        if ((File.GetAttributes(path) & FileAttributes.Directory) != 0)
            throw new IOException("Expected a Hub settings file, not a directory.");
        return true;
    }

    private static void PrivateMode(string path, uint mode)
    {
        if (Linux || Mac)
        {
            int result = Linux ? LinuxChmod(path, mode) : MacChmod(path, mode);
            if (result != 0) throw new IOException("Could not restrict Hub settings permissions.");
        }
        else if (!Windows) throw new PlatformNotSupportedException("Hub Settings targets desktop Unity.");
    }

    private static void PrivateDirectory(string path)
    {
        ExistsNoLink(path);
        Directory.CreateDirectory(path);
        ExistsNoLink(path);
        PrivateMode(path, 448); // 0700: restrict before creating any credential file
    }

    private static JToken ReadJson(string path)
    {
        if (new FileInfo(path).Length > MaxBytes) throw new InvalidDataException("Hub settings too large.");
        var bytes = File.ReadAllBytes(path);
        if (bytes.Length > MaxBytes) throw new InvalidDataException("Hub settings too large.");
        // Accept UTF-8 BOM from external editors, reject malformed encoding/duplicate keys/trailing JSON.
        string text = Utf8.GetString(bytes).TrimStart('\uFEFF');
        using var sr = new StringReader(text);
        using var reader = new JsonTextReader(sr) { MaxDepth = 16, DateParseHandling = DateParseHandling.None };
        var token = JToken.Load(reader, new JsonLoadSettings { DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error });
        if (reader.Read()) throw new InvalidDataException("Unexpected trailing JSON.");
        return token;
    }

    private static string StringValue(JObject obj, string key, string fallback = "")
    {
        var token = obj[key];
        if (token == null) return fallback;
        if (token.Type != JTokenType.String) throw new InvalidDataException("Invalid profile string field.");
        return token.Value<string>()!;
    }

    private static bool BoolValue(JObject obj, string key, bool fallback)
    {
        var token = obj[key];
        if (token == null) return fallback;
        if (token.Type != JTokenType.Boolean) throw new InvalidDataException("Invalid profile boolean field.");
        return token.Value<bool>();
    }

    public static void Validate(ServerProfile profile)
    {
        if (profile == null || string.IsNullOrEmpty(profile.ApiKey) || profile.Url == null || profile.Url.Length > 2048)
            throw new InvalidDataException("Enter a valid server URL and API key.");
        // Never keep a private signing key even when signature checks are disabled.
        if (!string.IsNullOrWhiteSpace(profile.PublicKeyPem) &&
            (!profile.PublicKeyPem.Trim().StartsWith("-----BEGIN PUBLIC KEY-----", StringComparison.Ordinal) ||
             !profile.PublicKeyPem.Trim().EndsWith("-----END PUBLIC KEY-----", StringComparison.Ordinal) ||
             profile.PublicKeyPem.Contains("PRIVATE KEY")))
            throw new InvalidDataException("Only an SPKI public key is allowed.");
        _ = profile.BaseUri();
    }

    private static ServerProfile ParseProfile(JToken token)
    {
        if (token is not JObject obj) throw new InvalidDataException("Expected a profile object.");
        // Fail on misspelled security fields instead of silently using different defaults.
        string[] fields = { "name", "url", "apiKey", "verifyTls", "allowInsecureHttp", "signature", "publicKeyPem" };
        if (obj.Properties().Any(p => !fields.Contains(p.Name))) throw new InvalidDataException("Unknown profile field.");
        var signature = StringValue(obj, "signature", "optional").ToLowerInvariant() switch
        {
            "optional" => SignaturePolicy.Optional,
            "required" => SignaturePolicy.Required,
            "disabled" => SignaturePolicy.Disabled,
            _ => throw new InvalidDataException("Invalid signature policy.")
        };
        var p = new ServerProfile
        {
            Name = StringValue(obj, "name", "Server"), Url = StringValue(obj, "url"),
            ApiKey = StringValue(obj, "apiKey"), VerifyTls = BoolValue(obj, "verifyTls", true),
            AllowInsecureHttp = BoolValue(obj, "allowInsecureHttp", false), Signature = signature,
            PublicKeyPem = StringValue(obj, "publicKeyPem")
        };
        Validate(p);
        return p;
    }

    private static ServerProfile[] ParseProfiles(JToken? token)
    {
        if (token is not JArray array || array.Count > MaxProfiles)
            throw new InvalidDataException("Expected at most 20 profiles.");
        return array.Select(ParseProfile).ToArray();
    }

    private static void CheckIndex(ServerProfile[] profiles, int active)
    {
        if (profiles.Length == 0 ? active != -1 : active < 0 || active >= profiles.Length)
            throw new InvalidDataException("Invalid active Hub profile index.");
    }

    /// <summary>Read a StereoKit servers.json array without changing it or the current settings.</summary>
    public static ServerProfile[] Import(string path) => ParseProfiles(ReadJson(path));

    public static HubProfileSettings Load(string path)
    {
        path = Path.GetFullPath(path);
        if (!FileExistsNoLink(path)) return new HubProfileSettings(Array.Empty<ServerProfile>(), -1);
        PrivateDirectory(Path.GetDirectoryName(path)!);
        PrivateMode(path, 384); // 0600; do not read a file we cannot protect
        if (ReadJson(path) is not JObject obj || obj["version"]?.Type != JTokenType.Integer ||
            obj["version"]!.Value<int>() != 1 || obj["activeIndex"]?.Type != JTokenType.Integer ||
            obj.Properties().Any(p => p.Name != "version" && p.Name != "activeIndex" && p.Name != "profiles"))
            throw new InvalidDataException("Invalid Hub settings format.");
        var profiles = ParseProfiles(obj["profiles"]);
        int active = obj["activeIndex"]!.Value<int>();
        CheckIndex(profiles, active);
        return new HubProfileSettings(profiles, active);
    }

    private static JObject Encode(ServerProfile p) => new JObject
    {
        ["name"] = p.Name, ["url"] = p.Url, ["apiKey"] = p.ApiKey,
        ["verifyTls"] = p.VerifyTls, ["allowInsecureHttp"] = p.AllowInsecureHttp,
        ["signature"] = p.Signature.ToString().ToLowerInvariant(), ["publicKeyPem"] = p.PublicKeyPem
    };

    /// <summary>Save to a dedicated user-private directory, not a Unity project.</summary>
    public static void Save(string path, ServerProfile[] profiles, int activeIndex)
    {
        if (profiles == null || profiles.Length > MaxProfiles) throw new InvalidDataException("Too many profiles.");
        CheckIndex(profiles, activeIndex);
        foreach (var p in profiles) Validate(p);
        var obj = new JObject { ["version"] = 1, ["activeIndex"] = activeIndex,
            ["profiles"] = new JArray(profiles.Select(Encode)) };
        var bytes = Utf8.GetBytes(obj.ToString(Formatting.Indented) + "\n");
        if (bytes.Length > MaxBytes) throw new InvalidDataException("Hub settings too large.");
        path = Path.GetFullPath(path);
        PrivateDirectory(Path.GetDirectoryName(path)!);
        bool existed = FileExistsNoLink(path);
        if (existed) PrivateMode(path, 384);
        string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                PrivateMode(temp, 384);
                stream.Write(bytes, 0, bytes.Length);
                stream.Flush(true);
            }
            if (existed) { FileExistsNoLink(path); File.Replace(temp, path, null); }
            else File.Move(temp, path);
            PrivateMode(path, 384);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }

    /// <summary>Saved active profile takes precedence; an empty store uses the explicit environment convention.</summary>
    public static ServerProfile Resolve(string path)
    {
        return Load(path).Active ?? ServerProfile.FromHubEnvironment("Unity Hub");
    }
}
