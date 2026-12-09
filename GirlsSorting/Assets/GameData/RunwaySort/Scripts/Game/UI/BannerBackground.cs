using UnityEngine;
using UnityEngine.UI;

namespace RunwaySort
{
    /// <summary>
    /// The black strip behind the banner ad: covers the bottom of the screen up to the top of the banner (bottom
    /// safe inset included), swallows touches there, and hides itself when no banner space is reserved.
    /// There is one for the whole app, on the persistent Splash canvas (see <see cref="SplashFlow"/>).
    /// </summary>
    [RequireComponent(typeof(Image))]
    public sealed class BannerBackground : MonoBehaviour
    {
        /// <summary>
        /// Makes sure a strip exists. Normally the Splash canvas brings it; when a scene is played on its own in the
        /// editor (GamePlay without Splash), this builds a stand-in so the layout looks the same.
        /// </summary>
        public static void EnsureExists()
        {
            if (FindAnyObjectByType<BannerBackground>(FindObjectsInactive.Include) != null) return;
            var go = new GameObject("BannerCanvas (fallback)", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            var canvas = go.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = SortOrder.BannerCanvas;
            var scaler = go.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1080f, 1920f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            var strip = new GameObject("BannerBackground", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            strip.transform.SetParent(go.transform, false);
            strip.GetComponent<Image>().color = Color.black;
            strip.AddComponent<BannerBackground>();
            DontDestroyOnLoad(go);
        }

        RectTransform _rect;
        Image _image;
        float _applied = -1f;

        void Awake()
        {
            _rect = (RectTransform)transform;
            _image = GetComponent<Image>();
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
            if (_image == null) _image = GetComponent<Image>();
            _applied = BannerSpace.BottomFraction;
            _rect.anchorMin = Vector2.zero;
            _rect.anchorMax = new Vector2(1f, _applied);
            _rect.offsetMin = Vector2.zero;
            _rect.offsetMax = Vector2.zero;
            _image.enabled = BannerSpace.Reserved;
        }
    }
}
