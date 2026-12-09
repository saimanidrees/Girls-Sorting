using UnityEngine;
using UnityEngine.UI;

namespace RunwaySort
{
    /// <summary>A full-screen colored flash on the top-most canvas: camera flashes, level transitions.</summary>
    public sealed class ScreenFlash : MonoBehaviour
    {
        public Image image;

        public static ScreenFlash Instance { get; private set; }

        void Awake()
        {
            Instance = this;
            SetAlpha(0f);
            image.raycastTarget = false;
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        public void Flash(Color color, float peakAlpha, float duration)
        {
            color.a = peakAlpha;
            image.color = color;
            Tween.Alpha(image, 0f, duration, Ease.OutQuad);
        }

        void SetAlpha(float a)
        {
            Color c = image.color;
            c.a = a;
            image.color = c;
        }
    }
}
