namespace cysirt.foundation
{
    /// <summary>
    /// Shannon entropy of data.
    /// </summary>
    public sealed class CyEntropyShannon
    {
        // 64-bit: a byte value can occur more than int.MaxValue times in large files
        private readonly long[] _histogram = new long[256];

        private long _size;

        /// <summary>
        /// Gets the entropy in bits (0 to 8).
        /// </summary>
        public double GetEntropy()
        {
            if (_size <= 0)
                return 0.0;

            double inverseSize = 1.0 / _size;
            double entropy = 0.0;

            foreach (long count in _histogram)
            {
                if (count == 0)
                    continue;

                double probability = count * inverseSize;

                entropy -= probability * Math.Log2(probability);
            }

            return entropy;
        }

        /// <summary>
        /// Adds a block of data.
        /// </summary>
        public void TransformBlock(ReadOnlySpan<byte> input)
        {
            _size += input.Length;

            foreach (byte value in input)
            {
                _histogram[value]++;
            }
        }

        /// <summary>
        /// Clears the added data.
        /// </summary>
        public void Reset()
        {
            Array.Clear(_histogram);
            _size = 0;
        }
    }
}
