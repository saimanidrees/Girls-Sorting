using System;
using UnityEngine;

namespace RunwaySort
{
    /// <summary>
    /// Frames the stage for any screen. The world is 10.8 units wide on a 9:16 phone (1 unit = 100 reference pixels);
    /// taller phones see more height, wider screens see more width. That is the same rule the UI canvases use
    /// (Scale With Screen Size, Expand), so world space and UI space always line up.
    /// </summary>
    [RequireComponent(typeof(Camera))]
    public sealed class StageCamera : MonoBehaviour
    {
        public GameConfig config;
        [Tooltip("Height of the reference 9:16 view in world units.")]
        public float referenceHeight = 19.2f;

        public event Action Changed;

        /// <summary>Everything the camera sees, in world units.</summary>
        public Rect WorldRect { get; private set; }
        /// <summary>The part of the view the board may use: inside the safe area, clear of HUD, booster bar and banner ad.</summary>
        public Rect BoardRect { get; private set; }
        public Camera Camera { get { return _camera; } }

        Camera _camera;
        float _extraBottom;
        int _width;
        int _height;
        Rect _safe;
        float _banner;

        void Awake()
        {
            _camera = GetComponent<Camera>();
            Refresh();
        }

        void Update()
        {
            if (Screen.width == _width && Screen.height == _height && Screen.safeArea == _safe
                && Mathf.Approximately(BannerSpace.BannerPixels, _banner)) return;
            Refresh();
            if (Changed != null) Changed();
        }

        public void Refresh()
        {
            if (_camera == null) _camera = GetComponent<Camera>();
            _width = Mathf.Max(1, Screen.width);
            _height = Mathf.Max(1, Screen.height);
            _safe = Screen.safeArea;
            _banner = BannerSpace.BannerPixels;

            float aspect = _width / (float)_height;
            float height = Mathf.Max(config.worldWidth / aspect, referenceHeight);
            float width = height * aspect;
            _camera.orthographic = true;
            _camera.orthographicSize = height * 0.5f;

            Vector3 c = transform.position;
            WorldRect = new Rect(c.x - width * 0.5f, c.y - height * 0.5f, width, height);

            float unitsPerPixel = height / _height;
            float safeTop = (_height - _safe.yMax) * unitsPerPixel;
            float safeBottom = (_safe.yMin + _banner) * unitsPerPixel; // the banner ad sits on the home bar
            float boardWidth = Mathf.Min(width, config.worldWidth * 1.15f) - config.sideMargin * 2f;
            BoardRect = Rect.MinMaxRect(
                c.x - boardWidth * 0.5f,
                WorldRect.yMin + config.bottomInset + _extraBottom + safeBottom,
                c.x + boardWidth * 0.5f,
                WorldRect.yMax - config.topInset - safeTop);
        }

        /// <summary>Reserves extra room under the board, e.g. for a caption that stays on screen.</summary>
        public void SetExtraBottomInset(float units)
        {
            if (Mathf.Approximately(units, _extraBottom)) return;
            _extraBottom = units;
            Refresh();
            if (Changed != null) Changed();
        }

        public Vector2 ScreenToWorld(Vector2 screen)
        {
            return _camera.ScreenToWorldPoint(new Vector3(screen.x, screen.y, -transform.position.z));
        }
    }
}
