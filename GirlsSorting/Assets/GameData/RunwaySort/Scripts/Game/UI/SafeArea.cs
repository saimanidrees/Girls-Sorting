using UnityEngine;

namespace RunwaySort
{
    /// <summary>
    /// Keeps a stretched RectTransform inside the device safe area (notches, rounded corners, home bar) and, when
    /// <see cref="reserveBanner"/> is on, above the banner ad strip at the bottom (<see cref="BannerSpace"/>).
    /// </summary>
    [RequireComponent(typeof(RectTransform))]
    public sealed class SafeArea : MonoBehaviour
    {
        [Tooltip("Keep clear of the banner ad at the bottom of the screen.")]
        public bool reserveBanner = true;

        RectTransform _rect;
        Rect _applied;
        float _banner = -1f;
        Vector2Int _screen;

        void Awake()
        {
            _rect = (RectTransform)transform;
            Apply();
        }

        void OnEnable()
        {
            BannerSpace.Changed += Apply;
        }

        void OnDisable()
        {
            BannerSpace.Changed -= Apply;
        }

        void Update()
        {
            if (Screen.safeArea != _applied || Screen.width != _screen.x || Screen.height != _screen.y
                || !Mathf.Approximately(Banner(), _banner)) Apply();
        }

        float Banner()
        {
            return reserveBanner ? BannerSpace.BannerPixels : 0f;
        }

        void Apply()
        {
            if (_rect == null) _rect = (RectTransform)transform;
            _applied = Screen.safeArea;
            _banner = Banner();
            _screen = new Vector2Int(Screen.width, Screen.height);
            if (_screen.x <= 0 || _screen.y <= 0) return;
            _rect.anchorMin = new Vector2(_applied.xMin / _screen.x, (_applied.yMin + _banner) / _screen.y);
            _rect.anchorMax = new Vector2(_applied.xMax / _screen.x, _applied.yMax / _screen.y);
            _rect.offsetMin = Vector2.zero;
            _rect.offsetMax = Vector2.zero;
        }
    }
}
