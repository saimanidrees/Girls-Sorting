using RunwaySort.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace RunwaySort
{
    /// <summary>The album: one Polaroid per star, with how many photos of her the player has collected.</summary>
    public sealed class LookbookView : MonoBehaviour
    {
        public CanvasGroup group;
        public RectTransform card;
        public Button closeButton;
        [Tooltip("Nine cells, Red first.")]
        public PolaroidView[] cells = new PolaroidView[0];
        public TMP_Text totalLabel;

        bool _open;

        void Awake()
        {
            closeButton.onClick.AddListener(Close);
            gameObject.SetActive(false);
        }

        public void Show(PlayerProgress progress, DressPalette palette)
        {
            int total = 0;
            for (int i = 0; i < cells.Length; i++)
            {
                var color = (DressColor)(i + 1);
                int photos = progress.lookbook[i + 1];
                total += photos;
                cells[i].Show(palette, color, photos > 0 ? "x" + photos : "?", photos > 0);
            }
            totalLabel.text = total + (total == 1 ? " photo" : " photos");

            _open = true;
            gameObject.SetActive(true);
            group.alpha = 0f;
            group.blocksRaycasts = true;
            card.localScale = new Vector3(0.85f, 0.85f, 1f);
            Tween.Fade(group, 1f, 0.18f);
            Tween.Scale(card, 1f, 0.3f, Ease.OutBack);
        }

        public void Close()
        {
            if (!_open) return;
            _open = false;
            group.blocksRaycasts = false;
            Tween.Fade(group, 0f, 0.15f, Ease.OutQuad, 0f, () => { if (!_open) gameObject.SetActive(false); });
        }
    }
}
