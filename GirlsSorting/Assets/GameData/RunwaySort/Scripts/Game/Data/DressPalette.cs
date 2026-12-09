using System;
using RunwaySort.Core;
using UnityEngine;

namespace RunwaySort
{
    public enum ModelPose
    {
        Idle,
        Drag,
        Walkout,
        Celebrate
    }

    /// <summary>Everything visual about one dress color: its star model, her sprites and the tints used around her.</summary>
    [Serializable]
    public sealed class StarLook
    {
        public DressColor color;
        public string starName;
        [Tooltip("The dress color, used for doors, badges, confetti and UI.")]
        public Color dress = Color.white;
        [Tooltip("Darker shade used for the carpet under a door of this color.")]
        public Color carpet = Color.gray;
        public Sprite idle;
        public Sprite drag;
        public Sprite walkout;
        public Sprite celebrate;

        [Header("Photo-shoot overrides (optional)")]
        public Sprite endingIdle;
        public Sprite endingDrag;
        public Sprite endingCelebrate;
    }

    /// <summary>The nine stars plus the neutral colors of the stage. Swap this asset to re-skin the cast.</summary>
    [CreateAssetMenu(menuName = "Runway Sort/Dress Palette", fileName = "DressPalette")]
    public sealed class DressPalette : ScriptableObject
    {
        [Tooltip("Index 0 = Red ... index 8 = Pink (DressColor value minus one).")]
        public StarLook[] stars = new StarLook[DressColors.Count];
        public Sprite covered;

        [Header("Figure size")]
        [Tooltip("Average width of a painted girl inside her 500x680 sprite, in units (100 px each). The board sizes girls from it.")]
        public float figureWidth = 3.27f;
        [Tooltip("Average height of a painted girl, feet to top of hair, in units (100 px each).")]
        public float figureHeight = 6.0f;

        [Header("Neutral stage colors")]
        [Tooltip("Carpet under a white door (a holding ramp that never clears).")]
        public Color neutralCarpet = new Color(0.97f, 0.96f, 0.99f);
        [Tooltip("Panel of a white door.")]
        public Color whiteDoor = new Color(0.94f, 0.93f, 0.97f);
        [Tooltip("Frame and carpet trim of a white door: quieter than the gold of colored doors.")]
        public Color whiteTrim = Color.white;
        public Color gold = new Color(1f, 0.82f, 0.42f);

        public StarLook Get(DressColor color)
        {
            int i = (int)color - 1;
            return i >= 0 && i < stars.Length ? stars[i] : null;
        }

        public Color Dress(DressColor color)
        {
            StarLook look = Get(color);
            return look != null ? look.dress : whiteDoor;
        }

        public Color Carpet(DressColor color)
        {
            StarLook look = Get(color);
            return look != null ? look.carpet : neutralCarpet;
        }

        public Sprite GetSprite(DressColor color, ModelPose pose)
        {
            StarLook look = Get(color);
            if (look == null) return covered;
            switch (pose)
            {
                case ModelPose.Drag: return look.drag;
                case ModelPose.Walkout: return look.walkout;
                case ModelPose.Celebrate: return look.celebrate;
                default: return look.idle;
            }
        }

        /// <summary>Sprite for the photo shoot: the red-carpet variant if the star has one, else her runway sprite.</summary>
        public Sprite EndingSprite(DressColor color, ModelPose pose)
        {
            StarLook look = Get(color);
            if (look == null) return covered;
            Sprite special = pose == ModelPose.Celebrate ? look.endingCelebrate
                : pose == ModelPose.Drag ? look.endingDrag
                : look.endingIdle;
            return special != null ? special : GetSprite(color, pose == ModelPose.Walkout ? ModelPose.Idle : pose);
        }
    }
}
