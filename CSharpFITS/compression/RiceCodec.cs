namespace nom.tam.fits.compression
{
    using System;
    using System.Runtime.CompilerServices;

    /// <summary>
    /// Decoder for the <c>RICE_1</c> tile compression algorithm, the default of
    /// <c>fpack</c> and of every writer that follows it (Siril, SharpCap, astropy,
    /// the survey archives).
    /// <para>
    /// Rice coding splits the tile into blocks of <c>BLOCKSIZE</c> pixels, stores the
    /// first pixel verbatim and then codes each successive difference as a unary
    /// prefix plus <c>fs</c> trailing bits. This is a bit-exact port of cfitsio's
    /// <c>fits_rdecomp</c> family, including the deliberate unsigned wrap-around in
    /// the differencing, which is what makes the round trip lossless.
    /// </para>
    /// <para>
    /// The three cfitsio entry points (<c>fits_rdecomp</c>, <c>_short</c>, <c>_byte</c>)
    /// differ only in the width of the first pixel, the size of the <c>fs</c> field and
    /// the width the running value is truncated to, so they are one method here
    /// parameterised by <paramref name="bytePix"/>. Values are produced in their
    /// UNSIGNED representation; the caller casts to the signed FITS type.
    /// </para>
    /// </summary>
    internal static class RiceCodec
    {
#if NETSTANDARD2_0
        /// <summary>Position of the highest set bit, i.e. the number of significant
        /// bits in a byte. cfitsio ships this as a literal 256-entry table; deriving
        /// it keeps the two in step by construction.</summary>
        private static readonly byte[] NonzeroCount = BuildNonzeroCount();

        private static byte[] BuildNonzeroCount()
        {
            var t = new byte[256];
            for (int i = 1; i < 256; i++)
            {
                int n = 0;
                for (int v = i; v != 0; v >>= 1)
                {
                    n++;
                }
                t[i] = (byte)n;
            }
            return t;
        }

        private static int LeadingZeroCount(ulong bits)
        {
            if (bits == 0)
            {
                return 64;
            }

            int zeros = 0;
            while (bits >> 56 == 0)
            {
                bits <<= 8;
                zeros += 8;
            }
            return zeros + 8 - NonzeroCount[bits >> 56];
        }
#else
        private static int LeadingZeroCount(ulong bits) => System.Numerics.BitOperations.LeadingZeroCount(bits);
#endif

        /// <summary>Tops the reservoir up to 56 bits or more, or to all that is left of the tile.</summary>
        /// <param name="src">Buffer holding the compressed tile.</param>
        /// <param name="p">The first byte that is not counted in <paramref name="held"/> yet.</param>
        /// <param name="end">The end of the tile.</param>
        /// <param name="bits">The tile's next bits from the highest down. Below the <paramref name="held"/> ones
        /// there may be bits of the bytes at <paramref name="p"/>, which are the same when they are put there again.</param>
        /// <param name="held">How many bits count.</param>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static void Fill(byte[] src, ref int p, int end, ref ulong bits, ref int held)
        {
#if !NETSTANDARD2_0
            if (end - p >= 8)
            {
                bits |= System.Buffers.Binary.BinaryPrimitives.ReadUInt64BigEndian(src.AsSpan(p)) >> held;
                p += (63 - held) >> 3;
                held |= 56;
                return;
            }
#endif
            while (held <= 56 && p < end)
            {
                bits |= (ulong)src[p++] << (56 - held);
                held += 8;
            }
        }

        /// <summary>Decode one Rice-compressed tile.</summary>
        /// <param name="src">Buffer holding the compressed tile.</param>
        /// <param name="srcOffset">Offset of the tile within <paramref name="src"/>.</param>
        /// <param name="srcLength">Length in bytes of the compressed tile.</param>
        /// <param name="dst">Destination, receiving <paramref name="count"/> values.</param>
        /// <param name="count">Number of pixels in the tile.</param>
        /// <param name="blockSize">The <c>BLOCKSIZE</c> compression parameter (normally 32).</param>
        /// <param name="bytePix">The <c>BYTEPIX</c> compression parameter: 1, 2 or 4 bytes per pixel.</param>
        internal static void Decompress(byte[] src, int srcOffset, int srcLength,
                                        int[] dst, int count, int blockSize, int bytePix)
        {
            if (count <= 0)
            {
                return;
            }
            if (blockSize <= 0)
            {
                throw new FitsException($"Invalid Rice BLOCKSIZE: {blockSize}");
            }

            int fsBits, fsMax;
            uint mask;
            switch (bytePix)
            {
                case 1: fsBits = 3; fsMax = 6; mask = 0xFFu; break;
                case 2: fsBits = 4; fsMax = 14; mask = 0xFFFFu; break;
                case 4: fsBits = 5; fsMax = 25; mask = 0xFFFFFFFFu; break;
                default: throw new FitsException($"Invalid Rice BYTEPIX: {bytePix}");
            }
            int bBits = 1 << fsBits;

            if (srcLength < bytePix + 1)
            {
                throw new FitsException(
                    $"Truncated Rice tile: {srcLength} bytes cannot hold a {bytePix}-byte first pixel");
            }

            int p = srcOffset;
            int end = srcOffset + srcLength;

            // The first pixel is stored verbatim, big-endian, in bytePix bytes.
            uint lastPix = 0;
            for (int k = 0; k < bytePix; k++)
            {
                lastPix = (lastPix << 8) | src[p++];
            }

            // cfitsio holds the bits of one byte and goes back to the tile for each of the next. A reservoir of 64
            // has the whole of nearly every pixel at once, and the unary prefix is counted by one instruction.
            ulong bits = 0;
            int held = 0;

            for (int i = 0; i < count; )
            {
                // Read the fs value from the next fsBits bits.
                Fill(src, ref p, end, ref bits, ref held);
                if (held < fsBits) throw Truncated();
                int fs = (int)(bits >> (64 - fsBits)) - 1;
                bits <<= fsBits;
                held -= fsBits;

                int imax = count - i < blockSize ? count : i + blockSize;

                if (fs < 0)
                {
                    // Low-entropy block: every difference is zero.
                    for (; i < imax; i++)
                    {
                        dst[i] = (int)lastPix;
                    }
                }
                else if (fs == fsMax)
                {
                    // High-entropy block: differences are stored directly, bBits wide.
                    for (; i < imax; i++)
                    {
                        if (held < bBits)
                        {
                            Fill(src, ref p, end, ref bits, ref held);
                            if (held < bBits) throw Truncated();
                        }
                        uint diff = (uint)(bits >> (64 - bBits));
                        bits <<= bBits;
                        held -= bBits;

                        lastPix = Undo(diff, lastPix, mask);
                        dst[i] = (int)lastPix;
                    }
                }
                else
                {
                    // Normal case: unary-coded high bits, then fs low bits.
                    for (; i < imax; i++)
                    {
                        if (held < 32)
                        {
                            Fill(src, ref p, end, ref bits, ref held);
                        }

                        int nZero = 0;
                        int zeros = LeadingZeroCount(bits);
                        while (zeros >= held)
                        {
                            // The prefix goes on past what is held.
                            nZero += held;
                            bits = 0;
                            held = 0;
                            Fill(src, ref p, end, ref bits, ref held);
                            if (held == 0) throw Truncated();
                            zeros = LeadingZeroCount(bits);
                        }
                        nZero += zeros;
                        bits = bits << zeros << 1;      // and the one-bit that ends it: 64 at once would shift by none
                        held -= zeros + 1;

                        if (held < fs)
                        {
                            Fill(src, ref p, end, ref bits, ref held);
                            if (held < fs) throw Truncated();
                        }
                        uint diff = ((uint)nZero << fs) | (uint)(bits >> 1 >> (63 - fs));
                        bits <<= fs;
                        held -= fs;

                        lastPix = Undo(diff, lastPix, mask);
                        dst[i] = (int)lastPix;
                    }
                }
            }
        }

        /// <summary>Undo the zig-zag mapping of signed differences onto unsigned
        /// values, then undo the differencing. The addition is deliberately allowed
        /// to wrap: the encoder relied on it, so the decoder must too.</summary>
        private static uint Undo(uint diff, uint lastPix, uint mask)
        {
            diff = (diff & 1) == 0 ? diff >> 1 : ~(diff >> 1);
            return unchecked(diff + lastPix) & mask;
        }

        private static FitsException Truncated()
            => new FitsException("Rice decompression error: hit the end of the compressed byte stream");
    }
}
