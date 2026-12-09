using UnityEngine;

namespace RunwaySort
{
    /// <summary>Every tunable number in one asset, so balance and feel changes never touch code.</summary>
    [CreateAssetMenu(menuName = "Runway Sort/Game Config", fileName = "GameConfig")]
    public sealed class GameConfig : ScriptableObject
    {
        [Header("Stage (world units; 1 unit = 100 reference pixels of a 1080-wide screen)")]
        public float worldWidth = 10.8f;
        [Tooltip("Space kept clear for the HUD above the board.")]
        public float topInset = 3.0f;
        [Tooltip("Space kept clear for the booster bar below the board.")]
        public float bottomInset = 2.6f;
        public float sideMargin = 0.2f;
        [Tooltip("Extra room kept under the board while the level-1 caption is on screen.")]
        public float tutorialCaptionInset = 1.25f;

        [Header("Board layout")]
        public float maxPitch = 2.35f;
        [Range(0.5f, 1f)] public float rampWidthRatio = 0.86f;
        [Tooltip("Model width relative to her carpet. Above 1 lets hair and skirts spill over the edge.")]
        public float modelWidthRatio = 1.1f;
        [Tooltip("Preferred gap between two models in a line, as a share of model height.")]
        [Range(0.3f, 1f)] public float preferredSpacing = 0.72f;
        [Tooltip("Tightest allowed gap before models start shrinking instead.")]
        [Range(0.3f, 1f)] public float minSpacing = 0.42f;

        [Header("Feel")]
        public float moveDuration = 0.24f;
        public float moveStagger = 0.035f;
        public float returnDuration = 0.2f;
        public float dragLift = 0.55f;
        public float dragScale = 1.1f;
        [Tooltip("Pointer travel (world units) before a press counts as a drag rather than a tap.")]
        public float dragThreshold = 0.18f;
        public float celebrateDuration = 0.45f;
        public float walkoutDuration = 0.5f;
        public float rampSlideDuration = 0.32f;

        [Header("Economy")]
        public int baseReward = 20;
        public int rewardPerCollection = 2;
        public int hardRewardMultiplier = 2;
        public int superHardRewardMultiplier = 3;
        public int streakBonusPercent = 10;
        public int maxStreakBonusPercent = 50;
        public int flawlessBonus = 20;
        public int legendaryBonus = 10;
        public int hintPrice = 60;
        public int extraRampPrice = 120;
        public int startingHints = 3;
        public int startingExtraRamps = 1;

        [Header("Unlock levels")]
        public int undoUnlockLevel = 5;
        public int hintUnlockLevel = 6;
        public int extraRampUnlockLevel = 8;

        [Header("Hints")]
        [Tooltip("Positions the hint search may examine. About 85 bytes each; 20000 is ~1.7 MB while a hint is computed.")]
        public int hintSolverNodes = 20000;
        public int undoHistory = 64;

        [Header("Settings links")]
        [Tooltip("Opened by Settings > Privacy Policy. Empty shows a 'coming soon' note.")]
        public string privacyPolicyUrl = "";
        [Tooltip("Opened by Settings > Terms of Service. Empty shows a 'coming soon' note.")]
        public string termsOfServiceUrl = "";
    }
}
