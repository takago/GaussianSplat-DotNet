using System;
using UnityEngine;

namespace GaussianSplat.Unity.Samples
{
    // Shared IMGUI controls for the three Hub samples. A budget is a load-time upper bound,
    // not a promise that the source contains that many valid records.
    internal static class GaussianLoadBudgetControls
    {
        private static readonly GaussianObjectQuality[] Presets = {
            GaussianObjectQuality.Auto, GaussianObjectQuality.Full, GaussianObjectQuality.Ultra,
            GaussianObjectQuality.High, GaussianObjectQuality.Balanced, GaussianObjectQuality.Fast,
            GaussianObjectQuality.Custom
        };
        private static readonly string[] DesktopLabels = { "Auto 200k", "Full", "Ultra 200k", "High 100k", "Balanced 50k", "Fast 30k", "Custom" };
        private static readonly string[] AndroidLabels = { "Auto 50k", "Full", "Ultra 200k", "High 100k", "Balanced 50k", "Fast 30k", "Custom" };

        public static bool Draw(ref GaussianObjectQuality quality, ref int maxGaussians, ref string text, GaussianSplatPlayer current)
        {
            bool android = Application.platform == RuntimePlatform.Android;
            GUILayout.Label("Load quality / Gaussian budget");
            int index = Array.IndexOf(Presets, quality);
            index = GUILayout.SelectionGrid(Math.Max(0, index), android ? AndroidLabels : DesktopLabels, 3);
            quality = Presets[index];
            bool valid = true;
            if (quality == GaussianObjectQuality.Custom) {
                if (text == null) text = maxGaussians.ToString(System.Globalization.CultureInfo.InvariantCulture);
                GUILayout.BeginHorizontal(); GUILayout.Label("Max Gaussians (1-1048576)");
                text = GUILayout.TextField(text, 7, GUILayout.Width(90)); GUILayout.EndHorizontal();
                valid = int.TryParse(text, System.Globalization.NumberStyles.None,
                    System.Globalization.CultureInfo.InvariantCulture, out int parsed) && parsed >= 1 && parsed <= 1048576;
                if (valid) maxGaussians = parsed;
                else GUILayout.Label("Enter an integer from 1 to 1,048,576.");
            }
            if (valid) {
                int limit = GaussianObjectQualities.Budget(quality, maxGaussians, android);
                GUILayout.Label($"Next load limit: {limit:N0}" + (quality == GaussianObjectQuality.Full ? " (all or reject)" : ""));
            }
            if (current != null) {
                GUILayout.Label($"Displayed: {current.Count:N0} / {current.SourceCount:N0}");
                GUILayout.Label("Reload to apply the selected quality.");
            }
            return valid;
        }
    }
}
