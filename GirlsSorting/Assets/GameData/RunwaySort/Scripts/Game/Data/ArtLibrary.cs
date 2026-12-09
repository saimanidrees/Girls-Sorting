using UnityEngine;

namespace RunwaySort
{
    /// <summary>
    /// The stage, UI and effect art. Every sprite here is baked by "Runway Sort ▸ Build ▸ Bake Placeholder Art" into
    /// Assets/GameData/RunwaySort/Art/Generated, one PNG per field, file name = field name. To replace a placeholder with
    /// final art, overwrite the PNG (keep the name and 9-slice borders) or point the field at another sprite.
    /// </summary>
    [CreateAssetMenu(menuName = "Runway Sort/Art Library", fileName = "ArtLibrary")]
    public sealed class ArtLibrary : ScriptableObject
    {
        [Header("Shapes")]
        public Sprite white;
        public Sprite softCircle;
        public Sprite sparkle;
        public Sprite circle;
        public Sprite ring;
        public Sprite roundRect;
        public Sprite roundRectOutline;
        public Sprite softShadow;
        public Sprite glowRect;

        [Header("Stage")]
        public Sprite backdrop;
        public Sprite vignette;
        public Sprite spotlight;
        public Sprite carpet;
        public Sprite carpetTrim;
        public Sprite carpetRoll;
        public Sprite doorFrame;
        public Sprite doorPanel;
        public Sprite doorLight;
        public Sprite ropePost;
        public Sprite ropeSwag;
        public Sprite badge;
        public Sprite pointer;

        [Header("Icons")]
        public Sprite iconUndo;
        public Sprite iconHint;
        public Sprite iconRamp;
        public Sprite iconGear;
        public Sprite iconRestart;
        public Sprite iconCoin;
        public Sprite iconCamera;
        public Sprite iconFlame;
        public Sprite iconLock;
        public Sprite iconHanger;
        public Sprite iconClose;
        public Sprite iconBook;
        public Sprite iconStar;
        public Sprite iconSound;

        [Header("Materials")]
        [Tooltip("URP Sprite-Unlit: cheaper than the lit default, and the stage needs no 2D lights.")]
        public Material spriteMaterial;
        public Material additiveSpriteMaterial;
    }
}
