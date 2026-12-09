namespace RunwaySort.EditorTools
{
    /// <summary>Where the build tools read from and write to.</summary>
    static class BuildPaths
    {
        public const string Root = "Assets/GameData/RunwaySort";
        public const string GeneratedArt = Root + "/Art/Generated";
        public const string Atlases = Root + "/Art/Atlases";
        public const string Materials = Root + "/Art/Materials";
        public const string Data = Root + "/Data";
        public const string Prefabs = Root + "/Prefabs";
        public const string VfxPrefabs = Prefabs + "/Vfx";
        public const string Scenes = Root + "/Scenes";
        public const string Scene = Scenes + "/Game.unity";
        public const string SplashScene = Scenes + "/Splash.unity";

        public const string ModelSprites = "Assets/GameData/Graphics/NewCharacters/sliced"; // UI 2.0 cast (NewCharacters/Slicer~)
        /// <summary>Ramp pieces (carpet, carpetTrim, door*) sliced from the UI 2.0 gameplay mockup; ArtBaker copies them.</summary>
        public const string SlicedBoardArt = "Assets/GameData/Graphics/ui 2.0/Slicer~/board";
        public const string EndingSprites = "Assets/GameData/Graphics/sprites_out/extras_ending";

        public const string LevelDatabase = Data + "/LevelDatabase.asset";
        public const string GameConfig = Data + "/GameConfig.asset";
        public const string DressPalette = Data + "/DressPalette.asset";
        public const string OldDressPalette = Data + "/DressPalette_Old.asset"; // the slim girls, picked by Remote Config
        // Hand-made effects (Assets/GameData/VFX)
        public const string HandmadeVfx = "Assets/GameData/VFX/Prefabs/";
        public const string PlaceBurstFx = HandmadeVfx + "Placing Girls Correctly.prefab";
        public const string BarGlowFx = HandmadeVfx + "Bar_Glow_BG_status.prefab";
        public const string PlacementTrailFx = HandmadeVfx + "Girls Placement trail.prefab";
        public const string CollectTrailFx = HandmadeVfx + "Tube Complete FX.prefab";
        public const string WinConfettiFx = HandmadeVfx + "Paint the flag/Confetti.prefab"; // source of the win confetti's pieces
        public const string ArtLibrary = Data + "/ArtLibrary.asset";

        public const string UrpSpriteUnlit = "Packages/com.unity.render-pipelines.universal/Runtime/Materials/Sprite-Unlit-Default.mat";
    }
}
