using System.Collections.Generic;

namespace RunwaySort.Core
{
    /// <summary>
    /// Small deterministic PRNG (xorshift64*). Unlike System.Random it gives identical sequences on every runtime,
    /// so a level baked in the editor is byte-identical to one generated on a device.
    /// </summary>
    public sealed class Rng
    {
        ulong _state;

        public Rng(ulong seed)
        {
            _state = seed * 0x9E3779B97F4A7C15UL + 0xD1B54A32D192ED03UL;
            if (_state == 0) _state = 0x2545F4914F6CDD1DUL;
            for (int i = 0; i < 4; i++) NextULong();
        }

        public ulong NextULong()
        {
            ulong x = _state;
            x ^= x >> 12;
            x ^= x << 25;
            x ^= x >> 27;
            _state = x;
            return x * 0x2545F4914F6CDD1DUL;
        }

        /// <summary>Uniform in [0, maxExclusive). Returns 0 when maxExclusive is 1 or less.</summary>
        public int Range(int maxExclusive)
        {
            return maxExclusive <= 1 ? 0 : (int)((NextULong() >> 33) % (ulong)maxExclusive);
        }

        public int Range(int minInclusive, int maxExclusive)
        {
            return minInclusive + Range(maxExclusive - minInclusive);
        }

        public bool Chance(int percent)
        {
            return Range(100) < percent;
        }

        public void Shuffle<T>(IList<T> list)
        {
            for (int i = list.Count - 1; i > 0; i--)
            {
                int j = Range(i + 1);
                T t = list[i];
                list[i] = list[j];
                list[j] = t;
            }
        }

        /// <summary>Index picked with probability proportional to its weight; -1 if every weight is zero.</summary>
        public int PickWeighted(IList<int> weights)
        {
            int total = 0;
            for (int i = 0; i < weights.Count; i++) total += weights[i];
            if (total <= 0) return -1;
            int roll = Range(total);
            for (int i = 0; i < weights.Count; i++)
            {
                roll -= weights[i];
                if (roll < 0) return i;
            }
            return weights.Count - 1;
        }
    }
}
