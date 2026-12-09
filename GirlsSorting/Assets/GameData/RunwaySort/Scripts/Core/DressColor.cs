namespace RunwaySort.Core
{
    /// <summary>The nine dress colors. <see cref="None"/> doubles as "white door" / "no color".</summary>
    public enum DressColor : byte
    {
        None = 0,
        Red = 1,
        Orange = 2,
        Yellow = 3,
        Green = 4,
        LightBlue = 5,
        Blue = 6,
        Purple = 7,
        Lavender = 8,
        Pink = 9
    }

    public enum LockType : byte
    {
        None = 0,
        /// <summary>VIP lock: opens when a collection of a given color is completed.</summary>
        Color = 1,
        /// <summary>Backstage lock: opens after N collections of any color.</summary>
        Count = 2
    }

    public enum LevelDifficulty : byte
    {
        Normal = 0,
        Hard = 1,
        SuperHard = 2
    }

    /// <summary>The mechanic a level introduces; drives the intro card shown before play.</summary>
    public enum LevelIntro : byte
    {
        None = 0,
        Tutorial = 1,
        Undo = 2,
        Hint = 3,
        ExtraRamp = 4,
        Covered = 5,
        VipLock = 6,
        ColoredDoors = 7, // no longer introduced: every level has colored doors (kept so saved flags stay valid)
        CountLock = 8,
        BothLocks = 9
    }

    public static class DressColors
    {
        public const int Count = 9;

        static readonly string[] DisplayNames =
            { "Neutral", "Red", "Orange", "Yellow", "Green", "Light Blue", "Blue", "Purple", "Lavender", "Pink" };

        static readonly string[] StarNames =
            { "", "Ruby", "Amber", "Goldie", "Jade", "Sky", "Sapphire", "Violet", "Lilac", "Rosa" };

        // One-letter codes used by the level sheet transcription (K = pinK, C = light blue / Cyan, L = Lavender).
        const string Codes = "-ROYGCBPLK";

        public static string DisplayName(DressColor c) { return DisplayNames[(int)c]; }

        /// <summary>The star model who wears this color in the photo shoot.</summary>
        public static string StarName(DressColor c) { return StarNames[(int)c]; }

        public static char Code(DressColor c) { return Codes[(int)c]; }

        public static DressColor FromCode(char code)
        {
            int i = Codes.IndexOf(char.ToUpperInvariant(code));
            return i <= 0 ? DressColor.None : (DressColor)i;
        }
    }
}
