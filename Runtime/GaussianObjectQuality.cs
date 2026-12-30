using System;
using GaussianSplat.Core;

namespace GaussianSplat.Unity
{
    // Custom=0 preserves the serialized dev1/dev2 budget of existing scenes.
    public enum GaussianObjectQuality { Custom = 0, Auto, Full, Ultra, High, Balanced, Fast }

    public static class GaussianObjectQualities
    {
        public static int Budget(GaussianObjectQuality quality, int custom, bool android)
        {
            switch (quality)
            {
                case GaussianObjectQuality.Auto: return android ? 50000 : 200000;
                case GaussianObjectQuality.Full: return FixedObjectLoader.MaxRenderRecords;
                case GaussianObjectQuality.Ultra: return 200000;
                case GaussianObjectQuality.High: return 100000;
                case GaussianObjectQuality.Balanced: return 50000;
                case GaussianObjectQuality.Fast: return 30000;
                case GaussianObjectQuality.Custom:
                    if (custom < 1 || custom > FixedObjectLoader.MaxRenderRecords)
                        throw new ArgumentOutOfRangeException(nameof(custom));
                    return custom;
                default: throw new ArgumentOutOfRangeException(nameof(quality));
            }
        }
    }
}
