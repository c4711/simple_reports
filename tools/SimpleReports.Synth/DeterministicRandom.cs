using System;

namespace SimpleReports.Synth
{
    /// <summary>
    /// Deterministic 64-bit PRNG (SplitMix64) independent of .NET runtime internals (T-SYN-01).
    /// </summary>
    public sealed class DeterministicRandom
    {
        private ulong _state;

        public DeterministicRandom(int seed)
        {
            _state = unchecked((ulong)(long)seed) + 0x9E3779B97F4A7C15UL;
        }

        public ulong NextUInt64()
        {
            _state += 0x9E3779B97F4A7C15UL;
            ulong z = _state;
            z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
            z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
            return z ^ (z >> 31);
        }

        public int NextInt(int minInclusive, int maxExclusive)
        {
            if (maxExclusive <= minInclusive)
                return minInclusive;
            ulong range = (ulong)((long)maxExclusive - (long)minInclusive);
            ulong value = NextUInt64() % range;
            return (int)((long)minInclusive + (long)value);
        }

        public long NextInt64(long minInclusive, long maxInclusive)
        {
            if (maxInclusive <= minInclusive)
                return minInclusive;
            ulong range = (ulong)(maxInclusive - minInclusive) + 1UL;
            if (range == 0)
                return (long)NextUInt64();
            return minInclusive + (long)(NextUInt64() % range);
        }

        public double NextDouble()
        {
            // 53 bits of precision in [0, 1)
            return (NextUInt64() >> 11) * (1.0 / (1UL << 53));
        }

        public bool NextBool(double probabilityTrue = 0.5)
        {
            if (probabilityTrue <= 0.0) return false;
            if (probabilityTrue >= 1.0) return true;
            return NextDouble() < probabilityTrue;
        }

        public byte[] NextBytes(int length)
        {
            var bytes = new byte[length];
            int i = 0;
            while (i < length)
            {
                ulong v = NextUInt64();
                for (int b = 0; b < 8 && i < length; b++)
                {
                    bytes[i++] = (byte)(v & 0xFF);
                    v >>= 8;
                }
            }
            return bytes;
        }

        public Guid NextGuid() => new Guid(NextBytes(16));
    }
}
