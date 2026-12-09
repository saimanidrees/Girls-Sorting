using UnityEngine;

namespace RunwaySort
{
    /// <summary>
    /// Background music, looping for the whole session. Lives on the persistent Splash canvas, so it starts at app
    /// launch and keeps playing through the scene switch. Follows the Music switch in Settings (saved in
    /// <see cref="PlayerProgress.music"/>).
    /// </summary>
    [RequireComponent(typeof(AudioSource))]
    public sealed class MusicPlayer : MonoBehaviour
    {
        public AudioClip clip;
        [Range(0f, 1f)] public float volume = 0.35f;

        static MusicPlayer _instance;
        AudioSource _source;

        void Awake()
        {
            if (_instance != null && _instance != this)
            {
                Destroy(this);
                return;
            }
            _instance = this;
            _source = GetComponent<AudioSource>();
            _source.clip = clip;
            _source.loop = true;
            _source.playOnAwake = false;
            _source.spatialBlend = 0f;
            _source.priority = 0;
            _source.volume = volume;
            SetOn(SaveService.Load().music);
        }

        void OnDestroy()
        {
            if (_instance == this) _instance = null;
        }

        void Apply(bool on)
        {
            if (_source == null || _source.clip == null) return;
            if (on && !_source.isPlaying) _source.Play();
            else if (!on && _source.isPlaying) _source.Stop();
        }

        /// <summary>Turns the music on or off. Safe to call from anywhere, including before the player exists.</summary>
        public static void SetOn(bool on)
        {
            if (_instance != null) _instance.Apply(on);
        }
    }
}
