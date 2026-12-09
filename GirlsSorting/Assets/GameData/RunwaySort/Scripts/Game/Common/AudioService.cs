using UnityEngine;

namespace RunwaySort
{
    public enum Sfx
    {
        Pick,
        Drop,
        Invalid,
        Reveal,
        Collect, // a ramp is sorted
        Unlock,
        Unused, // free slot (was the new-ramp slide-in); kept so the clips after it keep their places
        Shutter,
        Button,
        Coin,
        Win,
        Fail,
        Booster, // Undo, Hint and Extra Ramp share one sound
        Deselect // new sounds go last: the inspector's clip list is indexed by this enum
    }

    /// <summary>
    /// One-shot sound effects on a small ring of AudioSources (so each play can have its own pitch).
    /// Clips left empty in the inspector are synthesized by <see cref="SfxSynth"/> on startup.
    /// </summary>
    public sealed class AudioService : MonoBehaviour
    {
        const int Voices = 6;

        [Tooltip("Optional recorded clips, indexed by the Sfx enum. Empty slots are synthesized.")]
        public AudioClip[] overrides = new AudioClip[0];
        [Range(0f, 1f)] public float volume = 0.8f;

        public static AudioService Instance { get; private set; }

        AudioSource[] _sources;
        AudioClip[] _clips;
        int _next;
        bool _muted;

        void Awake()
        {
            Instance = this;
            _sources = new AudioSource[Voices];
            for (int i = 0; i < Voices; i++)
            {
                AudioSource source = gameObject.AddComponent<AudioSource>();
                source.playOnAwake = false;
                source.spatialBlend = 0f;
                _sources[i] = source;
            }

            int count = System.Enum.GetValues(typeof(Sfx)).Length;
            _clips = new AudioClip[count];
            for (int i = 0; i < count; i++)
                _clips[i] = i < overrides.Length && overrides[i] != null ? overrides[i] : SfxSynth.Create((Sfx)i);
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        public bool Muted
        {
            get { return _muted; }
            set { _muted = value; }
        }

        public void Play(Sfx sfx, float pitch = 1f, float gain = 1f)
        {
            if (_muted || _clips == null || _clips[(int)sfx] == null) return;
            AudioSource source = _sources[_next];
            _next = (_next + 1) % Voices;
            source.pitch = pitch;
            source.volume = volume * gain;
            source.clip = _clips[(int)sfx];
            source.Play();
        }

        /// <summary>Safe to call from anywhere, including before the service exists.</summary>
        public static void PlaySfx(Sfx sfx, float pitch = 1f, float gain = 1f)
        {
            if (Instance != null) Instance.Play(sfx, pitch, gain);
        }
    }
}
