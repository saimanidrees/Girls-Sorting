using UnityEngine;

namespace RunwaySort
{
    /// <summary>
    /// Builds the few sound effects made in code (booster, camera shutter) at startup.
    /// Every other sound is a recorded clip assigned on <see cref="AudioService"/>.
    /// </summary>
    public static class SfxSynth
    {
        public const int SampleRate = 44100;

        public static AudioClip Create(Sfx sfx)
        {
            float[] d;
            switch (sfx)
            {
                case Sfx.Shutter:
                    d = Buffer(0.16f);
                    Noise(d, 0f, 0.02f, 0.7f, 160f, 0.9f);
                    Noise(d, 0.055f, 0.03f, 0.55f, 110f, 0.8f);
                    Tone(d, 0f, 0.03f, 2400f, 1800f, 0.15f, 80f);
                    break;
                case Sfx.Booster:
                    d = Buffer(0.36f);
                    Bell(d, 0f, 783.99f, 0.3f);
                    Bell(d, 0.09f, 987.77f, 0.3f);
                    break;
                default:
                    return null; // every other sound is a recorded clip, or silent
            }

            // Short fade-out so no clip ends on a click.
            int fade = Mathf.Min(d.Length, SampleRate / 200);
            for (int i = 0; i < fade; i++) d[d.Length - 1 - i] *= i / (float)fade;

            AudioClip clip = AudioClip.Create(sfx.ToString(), d.Length, 1, SampleRate, false);
            clip.SetData(d, 0);
            return clip;
        }

        static float[] Buffer(float seconds)
        {
            return new float[Mathf.CeilToInt(seconds * SampleRate)];
        }

        /// <summary>Sine (optionally squared off) gliding from f0 to f1 with exponential decay.</summary>
        static void Tone(float[] d, float start, float duration, float f0, float f1, float amp, float decay, float square = 0f)
        {
            int s0 = (int)(start * SampleRate);
            int n = (int)(duration * SampleRate);
            float phase = 0f;
            for (int i = 0; i < n && s0 + i < d.Length; i++)
            {
                float t = i / (float)SampleRate;
                float k = i / (float)n;
                phase += 2f * Mathf.PI * Mathf.Lerp(f0, f1, k) / SampleRate;
                float w = Mathf.Sin(phase);
                if (square > 0f) w = Mathf.Lerp(w, Mathf.Sign(w), square);
                float attack = Mathf.Min(1f, i / (0.004f * SampleRate));
                d[s0 + i] += w * amp * attack * Mathf.Exp(-decay * t);
            }
        }

        /// <summary>A bell-like note: fundamental plus two partials, slow decay.</summary>
        static void Bell(float[] d, float start, float freq, float amp)
        {
            float remaining = d.Length / (float)SampleRate - start;
            Tone(d, start, remaining, freq, freq, amp, 7f);
            Tone(d, start, remaining, freq * 2f, freq * 2f, amp * 0.35f, 10f);
            Tone(d, start, remaining, freq * 3.01f, freq * 3.01f, amp * 0.12f, 16f);
        }

        /// <summary>Decaying noise through a one-pole low-pass (brightness 0..1).</summary>
        static void Noise(float[] d, float start, float duration, float amp, float decay, float brightness)
        {
            int s0 = (int)(start * SampleRate);
            int n = (int)(duration * SampleRate);
            uint seed = 0x9E3779B9u ^ (uint)s0;
            float lp = 0f;
            for (int i = 0; i < n && s0 + i < d.Length; i++)
            {
                seed = seed * 1664525u + 1013904223u;
                float white = (seed >> 8) / 8388608f - 1f;
                lp += (white - lp) * brightness;
                d[s0 + i] += lp * amp * Mathf.Exp(-decay * i / SampleRate);
            }
        }
    }
}
