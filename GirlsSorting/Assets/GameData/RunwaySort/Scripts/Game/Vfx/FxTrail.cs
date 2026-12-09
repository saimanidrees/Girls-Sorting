using UnityEngine;

namespace RunwaySort
{
    /// <summary>
    /// A moving trail effect (the VFX folder's trail prefabs: TrailRenderers plus sparkle particle systems).
    /// <see cref="Begin"/> starts it fresh at a point without drawing a streak from wherever it was last, optionally
    /// tinted; <see cref="End"/> stops emitting and lets what is already drawn fade out.
    /// </summary>
    public sealed class FxTrail : MonoBehaviour
    {
        TrailRenderer[] _trails;
        Gradient[] _trailColors;
        ParticleSystem[] _particles;
        ParticleSystem.MinMaxGradient[] _particleColors;

        /// <summary>
        /// Makes a trail from a prefab, drawn at <paramref name="sortingOrder"/> and at <paramref name="scale"/> times the
        /// prefab's size, idle until <see cref="Begin"/>.
        /// </summary>
        public static FxTrail Create(GameObject prefab, Transform parent, int sortingOrder, float scale = 1f)
        {
            GameObject go = Instantiate(prefab, parent);
            go.name = prefab.name;
            FxTrail fx = go.AddComponent<FxTrail>();
            fx._trails = go.GetComponentsInChildren<TrailRenderer>(true);
            fx._particles = go.GetComponentsInChildren<ParticleSystem>(true);
            foreach (Renderer r in go.GetComponentsInChildren<Renderer>(true)) r.sortingOrder = sortingOrder;

            // Trail width is in world units and ignores the transform, so it is scaled on its own.
            go.transform.localScale = Vector3.Scale(go.transform.localScale, new Vector3(scale, scale, scale));
            fx._trailColors = new Gradient[fx._trails.Length];
            for (int i = 0; i < fx._trails.Length; i++)
            {
                fx._trails[i].widthMultiplier *= scale;
                fx._trailColors[i] = fx._trails[i].colorGradient;
            }
            fx._particleColors = new ParticleSystem.MinMaxGradient[fx._particles.Length];
            for (int i = 0; i < fx._particles.Length; i++)
            {
                ParticleSystem.MainModule main = fx._particles[i].main;
                main.scalingMode = ParticleSystemScalingMode.Hierarchy;
                fx._particleColors[i] = main.startColor;
            }
            fx.End();
            return fx;
        }

        /// <summary>
        /// Starts the trail at a point. A <paramref name="tint"/> other than white recolors it in that color (keeping the
        /// prefab's fades); white keeps the prefab's own colors.
        /// </summary>
        public void Begin(Vector3 position, Color tint)
        {
            transform.position = position;
            for (int i = 0; i < _trails.Length; i++)
            {
                _trails[i].colorGradient = Tinted(_trailColors[i], tint);
                _trails[i].Clear();
                _trails[i].emitting = true;
            }
            for (int i = 0; i < _particles.Length; i++)
            {
                ParticleSystem.MainModule main = _particles[i].main;
                main.startColor = Tinted(_particleColors[i], tint);
                _particles[i].Clear(false);
                _particles[i].Play(false);
            }
        }

        public void Begin(Vector3 position)
        {
            Begin(position, Color.white);
        }

        public void End()
        {
            for (int i = 0; i < _trails.Length; i++) _trails[i].emitting = false;
            for (int i = 0; i < _particles.Length; i++) _particles[i].Stop(false, ParticleSystemStopBehavior.StopEmitting);
        }

        static Gradient Tinted(Gradient source, Color tint)
        {
            if (tint == Color.white) return source;
            GradientColorKey[] keys = source.colorKeys;
            for (int i = 0; i < keys.Length; i++) keys[i].color = tint;
            var result = new Gradient { mode = source.mode };
            result.SetKeys(keys, source.alphaKeys);
            return result;
        }

        static ParticleSystem.MinMaxGradient Tinted(ParticleSystem.MinMaxGradient source, Color tint)
        {
            if (tint == Color.white) return source;
            switch (source.mode)
            {
                case ParticleSystemGradientMode.Color:
                    return new ParticleSystem.MinMaxGradient(WithAlpha(tint, source.color.a));
                case ParticleSystemGradientMode.TwoColors:
                    return new ParticleSystem.MinMaxGradient(WithAlpha(tint, source.colorMin.a), WithAlpha(tint, source.colorMax.a));
                case ParticleSystemGradientMode.Gradient:
                    return new ParticleSystem.MinMaxGradient(Tinted(source.gradient, tint));
                case ParticleSystemGradientMode.TwoGradients:
                    return new ParticleSystem.MinMaxGradient(Tinted(source.gradientMin, tint), Tinted(source.gradientMax, tint));
                default:
                    return new ParticleSystem.MinMaxGradient(tint);
            }
        }

        static Color WithAlpha(Color color, float alpha)
        {
            color.a = alpha;
            return color;
        }
    }
}
