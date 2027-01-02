using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace GSdnt.ContentRuntime;

// No font binaries in the repository. A deployment can provide its own font.
internal static class JapaneseFontPaths
{
    internal static string[] Candidates(string? preferred, string appDirectory, string shaderDirectory,
        string workingDirectory, IEnumerable<string> systemPaths)
    {
        var paths = new List<string>();
        if (!string.IsNullOrWhiteSpace(preferred)) paths.Add(Path.GetFullPath(preferred, workingDirectory));
        foreach (var root in new[] { Path.Combine(appDirectory, "Fonts"), shaderDirectory })
            foreach (var name in new[] { "NotoSansJP-Regular.ttf", "NotoSansCJKjp-Regular.otf", "ipag.ttf" })
                paths.Add(Path.Combine(root, name));
        paths.AddRange(systemPaths);
        return paths.Where(File.Exists).Distinct(StringComparer.Ordinal).ToArray();
    }

    internal static readonly string[] SystemPaths =
    {
        "/usr/share/fonts/opentype/ipafont-gothic/ipag.ttf",
        "/usr/share/fonts/truetype/fonts-japanese-gothic.ttf",
        "/usr/share/fonts/opentype/noto/NotoSansCJK-Regular.ttc",
        "/system/fonts/NotoSansCJK-Regular.ttc",
    };
}
