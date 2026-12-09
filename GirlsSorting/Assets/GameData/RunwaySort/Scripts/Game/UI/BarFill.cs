using UnityEngine;
using UnityEngine.UI;

namespace RunwaySort
{
    /// <summary>
    /// A progress bar fill drawn with a 9-sliced capsule: instead of cutting the sprite (Image.Filled leaves a flat,
    /// hard end) the fill grows in width, so both rounded caps always show. Never narrower than it is tall.
    /// </summary>
    [RequireComponent(typeof(Image))]
    public sealed class BarFill : MonoBehaviour
    {
        [Range(0f, 1f)] public float value;
        [Tooltip("Gap between the track's edge and the fill, in canvas pixels.")]
        public float inset = 6f;

        Image _image;
        bool _applying;
        Vector2 _trackSize;

        public void Set(float amount)
        {
            value = Mathf.Clamp01(amount);
            Apply();
        }

        void OnEnable()
        {
            Apply();
        }

        void LateUpdate()
        {
            // Follow the track if the screen (and so the track) changes size. Changing this rect itself must not
            // re-trigger a layout pass, so there is no OnRectTransformDimensionsChange here.
            var track = transform.parent as RectTransform;
            if (track != null && track.rect.size != _trackSize) Apply();
        }

        void Apply()
        {
            if (_applying) return;
            _applying = true;
            try { ApplyNow(); }
            finally { _applying = false; }
        }

        void ApplyNow()
        {
            if (_image == null) _image = GetComponent<Image>();
            var rt = (RectTransform)transform;
            var track = rt.parent as RectTransform;
            if (track == null) return;
            _trackSize = track.rect.size;
            float full = Mathf.Max(0f, track.rect.width - inset * 2f);
            float height = Mathf.Max(0f, track.rect.height - inset * 2f);
            float width = Mathf.Max(full * value, height);
            _image.enabled = value > 0.001f;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 0.5f);
            rt.offsetMin = new Vector2(inset, inset);
            rt.offsetMax = new Vector2(inset + width, -inset);
        }
    }
}
