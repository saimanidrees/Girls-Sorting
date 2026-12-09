using UnityEngine;

namespace RunwaySort
{
    /// <summary>
    /// Keeps a full-screen RectTransform's bottom edge above the banner ad strip (<see cref="BannerSpace"/>); its top
    /// stays at the top of the screen. Children anchored to the bottom ride up with it.
    /// </summary>
    [RequireComponent(typeof(RectTransform))]
    public sealed class BannerInset : MonoBehaviour
    {
        RectTransform _rect;
        float _applied = -1f;

        void Awake()
        {
            _rect = (RectTransform)transform;
            Apply();
        }

        void OnEnable()
        {
            BannerSpace.Changed += Apply;
            Apply();
        }

        void OnDisable()
        {
            BannerSpace.Changed -= Apply;
        }

        void Update()
        {
            if (!Mathf.Approximately(BannerSpace.BottomFraction, _applied)) Apply();
        }

        void Apply()
        {
            if (_rect == null) _rect = (RectTransform)transform;
            _applied = BannerSpace.BottomFraction;
            _rect.anchorMin = new Vector2(0f, _applied);
            _rect.anchorMax = Vector2.one;
            _rect.offsetMin = Vector2.zero;
            _rect.offsetMax = Vector2.zero;
        }
    }
}
