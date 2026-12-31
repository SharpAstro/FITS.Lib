using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;

namespace nom.tam.fits.compression;

/// <summary>
/// Holds the Rice decoder, which has 64 bits of the tile at once, to what was encoded and to the byte-at-a-time port of
/// cfitsio that it replaced, on whole tiles and on tiles that end early.
/// </summary>
[TestFixture]
public class RiceCodecTest
{
    private static readonly int[] Widths = [1, 2, 4];

    [Test]
    public void EveryKindOfBlockComesBack([ValueSource(nameof(Widths))] int bytePix, [Values(1, 7, 32, 33)] int blockSize)
    {
        foreach (var (name, pixels) in Tiles(bytePix))
        {
            var tile = Encode(pixels, blockSize, bytePix);
            Assert.That(Decode(tile, pixels.Length, blockSize, bytePix), Is.EqualTo(pixels), name);
            Assert.That(OldDecode(tile, pixels.Length, blockSize, bytePix), Is.EqualTo(pixels), $"{name}, the old decoder");
        }
    }

    [Test]
    public void ATileThatEndsEarlyIsRefusedAtTheSameByte([ValueSource(nameof(Widths))] int bytePix)
    {
        foreach (var (name, all) in Tiles(bytePix))
        {
            var pixels = all[..Math.Min(all.Length, 70)];
            var tile = Encode(pixels, 32, bytePix);
            for (var length = 0; length <= tile.Length; length++)
            {
                var cut = tile[..length];
                Assert.That(Outcome(() => Decode(cut, pixels.Length, 32, bytePix)),
                    Is.EqualTo(Outcome(() => OldDecode(cut, pixels.Length, 32, bytePix))), $"{name}, {length} of {tile.Length} bytes");
            }
        }
    }

    [Test]
    public void ATileIsReadFromItsPlaceAndNoFurther()
    {
        var pixels = Tiles(2).First(t => t.Name == "noise").Pixels;
        var tile = Encode(pixels, 32, 2);
        var around = Enumerable.Repeat((byte)0xFF, tile.Length + 40).ToArray();
        tile.CopyTo(around, 13);
        var decoded = new int[pixels.Length];
        RiceCodec.Decompress(around, 13, tile.Length, decoded, pixels.Length, 32, 2);
        Assert.That(decoded, Is.EqualTo(pixels));

        // One byte less, with the right bytes still behind it: what is behind the tile is not the tile's.
        Assert.That(() => RiceCodec.Decompress(around, 13, tile.Length - 2, decoded, pixels.Length, 32, 2), Throws.TypeOf<FitsException>());
    }

    [Test]
    public void AnyBytesAreReadAsBefore([Values(1, 2)] int bytePix)
    {
        // Not for 4 bytes a pixel: random bytes ask there for more low bits than any encoder writes (26 to 30), of which
        // the old decoder lost some in its 32 bits.
        var random = new Random(20261231);
        for (var round = 0; round < 2000; round++)
        {
            var tile = new byte[random.Next(1, 120)];
            random.NextBytes(tile);
            if (round % 2 == 0)
            {
                // Long runs of zero bits, so that prefixes go on past all that is held.
                tile.AsSpan(tile.Length / 3, tile.Length / 2).Clear();
            }

            var count = random.Next(1, 200);
            Assert.That(Outcome(() => Decode(tile, count, 32, bytePix)), Is.EqualTo(Outcome(() => OldDecode(tile, count, 32, bytePix))), $"round {round}");
        }
    }

    private static string Outcome(Func<int[]> decode)
    {
        try
        {
            return string.Join(' ', decode());
        }
        catch (FitsException e)
        {
            return e.Message;
        }
    }

    private static int[] Decode(byte[] tile, int count, int blockSize, int bytePix)
    {
        var pixels = new int[count];
        RiceCodec.Decompress(tile, 0, tile.Length, pixels, count, blockSize, bytePix);
        return pixels;
    }

    private static IEnumerable<(string Name, int[] Pixels)> Tiles(int bytePix)
    {
        var mask = bytePix == 4 ? uint.MaxValue : (1u << (bytePix * 8)) - 1;
        var random = new Random(4711);
        int[] Of(Func<int, long> value) => [.. Enumerable.Range(0, 300).Select(i => (int)((uint)value(i) & mask))];
        yield return ("flat", Of(_ => 7));
        yield return ("one pixel", [(int)(200 & mask)]);
        yield return ("ramp", Of(i => i * 3));
        yield return ("noise", Of(_ => 1200 + random.Next(-40, 40)));
        yield return ("stars", Of(i => i % 37 == 0 ? random.Next(0, 60000) : 1000 + random.Next(-5, 5)));
        yield return ("anything", Of(_ => random.NextInt64()));
        yield return ("a lone spike in a flat block", Of(i => i == 150 ? mask : 0));
        yield return ("flat, then anything", Of(i => i < 100 ? 0 : i < 200 ? random.NextInt64() : i));
    }

    // cfitsio's fits_rcomp, by the book rather than for speed.
    private static byte[] Encode(int[] pixels, int blockSize, int bytePix)
    {
        var (fsBits, fsMax) = bytePix switch { 1 => (3, 6), 2 => (4, 14), _ => (5, 25) };
        var width = bytePix * 8;
        var bits = new List<bool>();
        void Put(ulong value, int count)
        {
            for (var b = count - 1; b >= 0; b--) bits.Add((value >> b & 1) != 0);
        }

        Put((uint)pixels[0], width);
        var last = (uint)pixels[0];
        for (var start = 0; start < pixels.Length; start += blockSize)
        {
            var differences = new List<uint>();
            foreach (var pixel in pixels.Skip(start).Take(blockSize))
            {
                // The difference in the width of a pixel, signs folded in: 0, -1, 1, -2, ...
                var difference = (int)(((uint)pixel - last) << (32 - width)) >> (32 - width);
                differences.Add((uint)((difference << 1) ^ (difference >> 31)) & (width == 32 ? uint.MaxValue : (1u << width) - 1));
                last = (uint)pixel;
            }

            var sum = differences.Sum(d => (double)d);
            var mean = Math.Max(0, (sum - differences.Count / 2 - 1) / differences.Count);
            var fs = 0;
            for (var half = (ulong)mean >> 1; half > 0; half >>= 1) fs++;
            if (fs >= fsMax)
            {
                Put((uint)fsMax + 1, fsBits);
                foreach (var d in differences) Put(d, width);
            }
            else if (sum == 0)
            {
                Put(0, fsBits);
            }
            else
            {
                Put((uint)fs + 1, fsBits);
                foreach (var d in differences)
                {
                    Put(0, (int)(d >> fs));
                    Put(1, 1);
                    Put(d & ((1u << fs) - 1), fs);
                }
            }
        }

        while (bits.Count % 8 != 0) bits.Add(false);
        return [.. bits.Chunk(8).Select(b => (byte)b.Aggregate(0, (sum, bit) => sum * 2 + (bit ? 1 : 0)))];
    }

    // The decoder up to 7.3, a byte at a time.
    private static int[] OldDecode(byte[] src, int count, int blockSize, int bytePix)
    {
        static FitsException Truncated() => new("Rice decompression error: hit the end of the compressed byte stream");
        var dst = new int[count];
        var (fsBits, fsMax, mask) = bytePix switch { 1 => (3, 6, 0xFFu), 2 => (4, 14, 0xFFFFu), _ => (5, 25, 0xFFFFFFFFu) };
        var bBits = 1 << fsBits;
        if (src.Length < bytePix + 1)
        {
            throw new FitsException($"Truncated Rice tile: {src.Length} bytes cannot hold a {bytePix}-byte first pixel");
        }

        int p = 0, end = src.Length;
        uint lastPix = 0;
        for (var k = 0; k < bytePix; k++) lastPix = (lastPix << 8) | src[p++];
        uint b = src[p++];
        var nBits = 8;
        for (var i = 0; i < count;)
        {
            nBits -= fsBits;
            while (nBits < 0)
            {
                if (p >= end) throw Truncated();
                b = (b << 8) | src[p++];
                nBits += 8;
            }

            var fs = (int)(b >> nBits) - 1;
            b &= (1u << nBits) - 1;
            var imax = Math.Min(i + blockSize, count);
            if (fs < 0)
            {
                for (; i < imax; i++) dst[i] = (int)lastPix;
            }
            else if (fs == fsMax)
            {
                for (; i < imax; i++)
                {
                    var k = bBits - nBits;
                    var diff = k >= 32 ? 0u : b << k;
                    for (k -= 8; k >= 0; k -= 8)
                    {
                        if (p >= end) throw Truncated();
                        b = src[p++];
                        diff |= b << k;
                    }

                    if (nBits > 0)
                    {
                        if (p >= end) throw Truncated();
                        b = src[p++];
                        diff |= b >> -k;
                        b &= (1u << nBits) - 1;
                    }
                    else
                    {
                        b = 0;
                    }

                    lastPix = Undo(diff, lastPix, mask);
                    dst[i] = (int)lastPix;
                }
            }
            else
            {
                for (; i < imax; i++)
                {
                    while (b == 0)
                    {
                        if (p >= end) throw Truncated();
                        nBits += 8;
                        b = src[p++];
                    }

                    var nZero = nBits - (32 - System.Numerics.BitOperations.LeadingZeroCount(b));
                    nBits -= nZero + 1;
                    b ^= 1u << nBits;
                    nBits -= fs;
                    while (nBits < 0)
                    {
                        if (p >= end) throw Truncated();
                        b = (b << 8) | src[p++];
                        nBits += 8;
                    }

                    var diff = ((uint)nZero << fs) | (b >> nBits);
                    b &= (1u << nBits) - 1;
                    lastPix = Undo(diff, lastPix, mask);
                    dst[i] = (int)lastPix;
                }
            }
        }

        return dst;
    }

    private static uint Undo(uint diff, uint lastPix, uint mask) => unchecked(((diff & 1) == 0 ? diff >> 1 : ~(diff >> 1)) + lastPix) & mask;
}
