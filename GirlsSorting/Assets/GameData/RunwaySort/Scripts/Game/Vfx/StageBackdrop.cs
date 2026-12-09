using UnityEngine;

namespace RunwaySort
{
    /// <summary>
    /// The "Neon Night" stage behind the board: a dark gradient that always covers the view, a vignette, and
    /// additive spotlights that sway slowly and flare in the color of each completed collection.
    /// </summary>
    public sealed class StageBackdrop : MonoBehaviour
    {
        public StageCamera stage;
        public SpriteRenderer background;
        [Tooltip("On for painted art: scale evenly and crop the overflow. Off: stretch to fit (fine for a plain gradient).")]
        public bool preserveAspect;
        public SpriteRenderer vignette;
        public SpriteRenderer[] spotlights = new SpriteRenderer[0];
        public ParticleSystem bokeh;
        public Color spotlightColor = new Color(0.8f, 0.62f, 1f, 0.2f);
        public float swayDegrees = 9f;
        public float swaySpeed = 0.35f;

        float _flare;
        Color _flareColor;

        void OnEnable()
        {
            if (stage != null) stage.Changed += Fit;
        }

        void OnDisable()
        {
            if (stage != null) stage.Changed -= Fit;
        }

        void Start()
        {
            Fit();
        }

        /// <summary>Stretches the backdrop over whatever the camera currently shows.</summary>
        public void Fit()
        {
            if (stage == null) return;
            Rect view = stage.WorldRect;
            Cover(background, view, preserveAspect);
            Cover(vignette, view, false);

            for (int i = 0; i < spotlights.Length; i++)
            {
                float k = spotlights.Length == 1 ? 0.5f : i / (float)(spotlights.Length - 1);
                Transform t = spotlights[i].transform;
                t.position = new Vector3(Mathf.Lerp(view.xMin + view.width * 0.12f, view.xMax - view.width * 0.12f, k), view.yMax + 0.4f, 0f);
                float length = view.height * 1.05f / spotlights[i].sprite.bounds.size.y;
                t.localScale = new Vector3(length * 0.75f, length, 1f);
            }

            if (bokeh != null)
            {
                bokeh.transform.position = new Vector3(view.center.x, view.center.y, 0f);
                ParticleSystem.ShapeModule shape = bokeh.shape;
                shape.scale = new Vector3(view.width, view.height, 1f);
            }
        }

        static void Cover(SpriteRenderer renderer, Rect view, bool keepAspect)
        {
            if (renderer == null || renderer.sprite == null) return;
            Vector2 size = renderer.sprite.bounds.size;
            renderer.transform.position = new Vector3(view.center.x, view.center.y, 0f);
            float sx = view.width / size.x * 1.02f, sy = view.height / size.y * 1.02f;
            if (keepAspect) sx = sy = Mathf.Max(sx, sy);
            renderer.transform.localScale = new Vector3(sx, sy, 1f);
        }

        /// <summary>Tints the spotlights for a moment, e.g. in the color of the collection that just walked out.</summary>
        public void Flare(Color color)
        {
            _flareColor = color;
            _flare = 1f;
        }

        void Update()
        {
            float time = Time.time * swaySpeed;
            if (_flare > 0f) _flare = Mathf.Max(0f, _flare - Time.deltaTime * 1.1f);
            Color flare = _flareColor;
            flare.a = 0.5f;
            Color color = Color.Lerp(spotlightColor, flare, _flare * _flare);

            for (int i = 0; i < spotlights.Length; i++)
            {
                float lean = Mathf.Lerp(-14f, 14f, spotlights.Length == 1 ? 0.5f : i / (float)(spotlights.Length - 1));
                float sway = Mathf.Sin(time * (1f + i * 0.37f) + i * 1.9f) * swayDegrees;
                spotlights[i].transform.localEulerAngles = new Vector3(0f, 0f, lean + sway);
                spotlights[i].color = color;
            }
        }
    }
}
