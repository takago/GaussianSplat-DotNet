using System;
using GSdnt.Core;

namespace GSdnt
{
    // Custom=0 preserves the serialized dev1/dev2 budget of existing scenes.
    public enum ObjectQuality { Custom = 0, Auto, Full, Ultra, High, Balanced, Fast }

    public static class GaussianObjectQualities
    {
        public static int Budget(ObjectQuality quality, int custom, bool android)
        {
            switch (quality)
            {
                case ObjectQuality.Auto: return android ? 50000 : 200000;
                case ObjectQuality.Full: return FixedObjectLoader.MaxRenderRecords;
                case ObjectQuality.Ultra: return 200000;
                case ObjectQuality.High: return 100000;
                case ObjectQuality.Balanced: return 50000;
                case ObjectQuality.Fast: return 30000;
                case ObjectQuality.Custom:
                    if (custom < 1 || custom > FixedObjectLoader.MaxRenderRecords)
                        throw new ArgumentOutOfRangeException(nameof(custom));
                    return custom;
                default: throw new ArgumentOutOfRangeException(nameof(quality));
            }
        }
    }
}
