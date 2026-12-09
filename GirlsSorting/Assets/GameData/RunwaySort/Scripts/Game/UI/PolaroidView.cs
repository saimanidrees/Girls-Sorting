using RunwaySort.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace RunwaySort
{
    /// <summary>A Polaroid of one star: white frame, tinted photo, her portrait and a caption.</summary>
    public sealed class PolaroidView : MonoBehaviour
    {
        public Image photoBackground;
        public Image portrait;
        public TMP_Text caption;
        public TMP_Text corner;

        public void Show(DressPalette palette, DressColor color, string cornerText, bool unlocked = true)
        {
            StarLook look = palette.Get(color);
            Color dress = palette.Dress(color);
            photoBackground.color = unlocked ? Color.Lerp(dress, Color.white, 0.6f) : new Color(0.62f, 0.5f, 0.78f); // UI 2.0: lilac locked card
            portrait.sprite = palette.EndingSprite(color, ModelPose.Idle);
            portrait.color = unlocked ? Color.white : new Color(0.15f, 0.08f, 0.26f, 1f);  // violet silhouette
            caption.text = look != null ? look.starName : string.Empty;
            if (corner != null)
            {
                corner.gameObject.SetActive(!string.IsNullOrEmpty(cornerText));
                corner.text = cornerText ?? string.Empty;
            }
        }
    }
}
