using UnityEngine;

namespace RunwaySort
{
    public enum Vfx
    {
        /// <summary>Small additive star burst: pick-up, landing, unlock.</summary>
        Sparkle,
        /// <summary>Big celebratory burst in the collection's color.</summary>
        Confetti,
        /// <summary>Grey cloth puff when a garment bag comes off.</summary>
        Poof,
        /// <summary>Soft dust at a model's feet when she lands.</summary>
        Dust,
        /// <summary>Light spilling out of an opening door.</summary>
        DoorBurst,
        /// <summary>A photographer's flash.</summary>
        FlashBulb,
        /// <summary>Confetti falling across the whole stage on a win.</summary>
        ConfettiRain,
        /// <summary>Sparkle and glow where a girl lands after a move (VFX/Prefabs/Placing Girls Correctly).</summary>
        PlaceBurst,
        /// <summary>Glow over the goal bar when a sorted line reaches it (VFX/Prefabs/Bar_Glow_BG_status). Drawn over the HUD.</summary>
        BarGlow,
        /// <summary>Level win: confetti falling across the whole stage, made of the hand-made confetti pieces
        /// (Prefabs/Vfx/WinConfettiRain, built from VFX/Prefabs/Paint the flag/Confetti). Played at the top of the stage.</summary>
        WinConfetti
    }

    /// <summary>
    /// Pooled particle effects. Each effect is a prefab with one ParticleSystem; a few instances of each are created
    /// up front and reused round-robin, so playing an effect never instantiates or allocates.
    /// </summary>
    public sealed class VfxService : MonoBehaviour
    {
        [Tooltip("One prefab per Vfx enum value, in enum order.")]
        public ParticleSystem[] prefabs = new ParticleSystem[0];
        [Tooltip("Instances kept per effect.")]
        public int[] poolSizes = { 8, 4, 6, 8, 3, 8, 1 };

        public static VfxService Instance { get; private set; }

        ParticleSystem[][] _pools;
        int[] _next;

        void Awake()
        {
            Instance = this;
            _pools = new ParticleSystem[prefabs.Length][];
            _next = new int[prefabs.Length];
            for (int i = 0; i < prefabs.Length; i++)
            {
                int size = i < poolSizes.Length ? Mathf.Max(1, poolSizes[i]) : 4;
                _pools[i] = new ParticleSystem[size];
                if (prefabs[i] == null) continue;
                int order = SortingFor((Vfx)i);
                for (int k = 0; k < size; k++)
                {
                    ParticleSystem ps = Instantiate(prefabs[i], transform);
                    ps.gameObject.name = prefabs[i].name;
                    if (order != int.MinValue)
                        foreach (Renderer r in ps.GetComponentsInChildren<Renderer>(true)) r.sortingOrder = order;
                    _pools[i][k] = ps;
                }
            }
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        /// <summary>The hand-made effects are colored by their artist: the tint passed to Play is ignored.</summary>
        static bool KeepsOwnColors(Vfx vfx)
        {
            return vfx == Vfx.PlaceBurst || vfx == Vfx.BarGlow || vfx == Vfx.WinConfetti;
        }

        /// <summary>The VFX-folder prefabs come at sorting order 0: lift them over the girls (or the HUD). MinValue = keep the prefab's.</summary>
        static int SortingFor(Vfx vfx)
        {
            if (vfx == Vfx.PlaceBurst) return SortOrder.WorldVfx;
            if (vfx == Vfx.BarGlow) return SortOrder.OverlayVfx;
            return int.MinValue;
        }

        /// <summary>Plays an effect at a world position, tinted. <paramref name="color2"/> gives a two-color random mix.</summary>
        public void Play(Vfx vfx, Vector3 position, Color color, Color? color2 = null, float scale = 1f)
        {
            Play(vfx, position, color, color2, new Vector3(scale, scale, scale));
        }

        /// <summary>As above, stretched per axis (for effects shaped to fit something, like the glow over the goal bar).</summary>
        public void Play(Vfx vfx, Vector3 position, Color color, Color? color2, Vector3 scale)
        {
            int i = (int)vfx;
            if (_pools == null || i >= _pools.Length) return;
            ParticleSystem[] pool = _pools[i];
            ParticleSystem ps = pool[_next[i]];
            _next[i] = (_next[i] + 1) % pool.Length;
            if (ps == null) return;

            Transform t = ps.transform;
            t.position = position;
            t.localScale = scale;
            if (!KeepsOwnColors(vfx))
            {
                ParticleSystem.MainModule main = ps.main;
                main.startColor = color2.HasValue
                    ? new ParticleSystem.MinMaxGradient(color, color2.Value)
                    : new ParticleSystem.MinMaxGradient(color);
            }
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            ps.Play(true);
        }

        public static void PlayAt(Vfx vfx, Vector3 position, Color color, Color? color2 = null, float scale = 1f)
        {
            if (Instance != null) Instance.Play(vfx, position, color, color2, scale);
        }

        /// <summary>True when this effect has a prefab, so callers can fall back to another one.</summary>
        public static bool Has(Vfx vfx)
        {
            int i = (int)vfx;
            return Instance != null && Instance._pools != null && i < Instance._pools.Length && Instance._pools[i].Length > 0 && Instance._pools[i][0] != null;
        }

        public static void PlayAt(Vfx vfx, Vector3 position, Color color, Vector3 scale)
        {
            if (Instance != null) Instance.Play(vfx, position, color, null, scale);
        }
    }
}
