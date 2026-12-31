using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using nom.tam.util;
using NUnit.Framework;

namespace nom.tam.fits.compression;

/// <summary>
/// Holds the loops that take sixteen bytes at a time to the simple loop for one, bit for bit, at every length from none to a
/// few vectors and with every value that could go wrong at an edge.
/// </summary>
[TestFixture]
public class TilePixelsTest
{
    private const int Longest = 70;

    private static byte[] Bytes(int length, int seed = 1)
    {
        var bytes = new byte[length];
        new Random(seed).NextBytes(bytes);
        return bytes;
    }

    private static readonly double[] OddDoubles =
        [0.0, -0.0, double.NaN, double.PositiveInfinity, double.NegativeInfinity, double.MaxValue, double.Epsilon, float.MaxValue, 1.0 + 1e-9, -3.4028235677973366e38, 1e-46, 16777217.0];

    // Is.EqualTo takes -0.0 for 0.0, and one NaN for another.
    private static ulong[] Bits(double[] values) => [.. values.Select(BitConverter.DoubleToUInt64Bits)];

    private static uint[] Bits(float[] values) => [.. values.Select(BitConverter.SingleToUInt32Bits)];

    [Test]
    public void SamplesAreTurnedRound([Values(1, 2, 4, 8)] int size)
    {
        for (var count = 0; count < Longest; count++)
        {
            var bytes = Bytes(count * size);
            byte[] expected = [.. bytes.Chunk(size).SelectMany(sample => sample.Reverse())];

            // Longer than it has to be, and nothing past the samples is touched.
            var copy = Enumerable.Repeat((byte)0xA5, bytes.Length + 20).ToArray();
            ByteOrder.Reverse(bytes, copy, size);
            Assert.That(copy, Is.EqualTo(expected.Concat(Enumerable.Repeat((byte)0xA5, 20))), $"{count} samples");

            ByteOrder.Reverse(bytes, size);
            Assert.That(bytes, Is.EqualTo(expected), $"{count} samples, in place");
        }
    }

    // Reverse comes to this loop only without AVX2, so it is held here by itself.
    [Test]
    public void SamplesAreTurnedRoundSixteenBytesAtATime([Values(4, 8)] int size)
    {
        for (var count = 0; count < Longest; count++)
        {
            var bytes = Bytes(count * size);
            var whole = bytes.Length & ~15;
            byte[] turned = [.. bytes.Chunk(size).SelectMany(sample => sample.Reverse()).Take(whole)];

            var copy = Enumerable.Repeat((byte)0xA5, bytes.Length + 20).ToArray();
            Assert.That(ByteOrder.ReverseSixteenAtATime(bytes, copy, size), Is.EqualTo(whole), $"{count} samples");
            Assert.That(copy, Is.EqualTo(turned.Concat(Enumerable.Repeat((byte)0xA5, copy.Length - whole))), $"{count} samples");

            byte[] expected = [.. turned, .. bytes.Skip(whole)];
            Assert.That(ByteOrder.ReverseSixteenAtATime(bytes, bytes, size), Is.EqualTo(whole), $"{count} samples, in place");
            Assert.That(bytes, Is.EqualTo(expected), $"{count} samples, in place");
        }
    }

    [Test]
    public void SamplesThatDoNotFitAreRefused()
    {
        Assert.That(() => ByteOrder.Reverse(new byte[32], new byte[16], 4), Throws.ArgumentException);
        Assert.That(() => ByteOrder.Reverse(new byte[32], 3), Throws.InstanceOf<ArgumentOutOfRangeException>());
    }

    [Test]
    public void BytesBecomeNumbers()
    {
        for (var count = 0; count < Longest; count++)
        {
            var numbers = new int[count];

            var bytes = Bytes(count);
            TilePixels.Widen(bytes, numbers);
            Assert.That(numbers, Is.EqualTo(bytes.Select(b => (int)b)), $"{count} bytes");

            bytes = Bytes(count * 2);
            TilePixels.WidenBigEndian16(bytes, numbers);
            Assert.That(numbers, Is.EqualTo(bytes.Chunk(2).Select(b => (int)BinaryPrimitives.ReadInt16BigEndian(b))), $"{count} of 16 bits");

            TilePixels.WidenShuffled16(bytes, numbers);
            Assert.That(numbers, Is.EqualTo(GzipCodec.Unshuffle(bytes, 2).Chunk(2).Select(b => (int)BinaryPrimitives.ReadInt16BigEndian(b))), $"{count} shuffled of 16 bits");

            bytes = Bytes(count * 4);
            TilePixels.Unshuffle32(bytes, numbers);
            Assert.That(numbers, Is.EqualTo(GzipCodec.Unshuffle(bytes, 4).Chunk(4).Select(b => BinaryPrimitives.ReadInt32BigEndian(b))), $"{count} shuffled of 32 bits");
        }
    }

    [Test]
    public void NumbersBecomePixels()
    {
        for (var count = 0; count < Longest; count++)
        {
            var numbers = MemoryMarshal.Cast<byte, int>(Bytes(count * 4)).ToArray();

            var bytes = new byte[count];
            TilePixels.Narrow(numbers, bytes);
            Assert.That(bytes, Is.EqualTo(numbers.Select(n => unchecked((byte)n))));

            var shorts = new short[count];
            TilePixels.Narrow(numbers, shorts);
            Assert.That(shorts, Is.EqualTo(numbers.Select(n => unchecked((short)n))));

            var random = new Random(count);
            var doubles = Enumerable.Range(0, count).Select(i => i % 3 == 0 ? OddDoubles[(i / 3 + count) % OddDoubles.Length] : (random.NextDouble() - 0.5) * 1e6).ToArray();
            var floats = new float[count];
            TilePixels.Narrow(doubles, floats);
            Assert.That(Bits(floats), Is.EqualTo(Bits(doubles.Select(d => (float)d).ToArray())));

            var back = new double[count];
            TilePixels.Widen(floats, back);
            Assert.That(Bits(back), Is.EqualTo(Bits(floats.Select(f => (double)f).ToArray())));
        }
    }

    private static IEnumerable<TestCaseData> Ditherings() =>
        from method in new[] { QuantizationMethod.NoDither, QuantizationMethod.SubtractiveDither1, QuantizationMethod.SubtractiveDither2 }
        from hasBlank in new[] { false, true }
        select new TestCaseData(method, hasBlank);

    [TestCaseSource(nameof(Ditherings))]
    public void ADitheredTileComesOutAsPixelByPixel(QuantizationMethod method, bool hasBlank)
    {
        // Tiles longer than the table of random numbers, which start near its end, and short ones of every length.
        foreach (var (tileIndex, count) in new[] { (0, 25_000), (9_998, 21_001), (123_456, 9_501) }.Concat(Enumerable.Range(0, 20).Select(n => (n * 517, n))))
        {
            var random = new Random(count);
            var stored = Enumerable.Range(0, count).Select(i => (i % 11) switch
            {
                3 => Quantizer.NullValue,
                5 => Quantizer.ZeroValue,
                7 => random.Next(int.MinValue, int.MaxValue),
                _ => random.Next(-5000, 5000),
            }).ToArray();
            var actual = new double[count];
            Quantizer.Unquantize(tileIndex, stored, count, 0.0123, 987.6, method, 7, hasBlank, Quantizer.NullValue, actual);
            Assert.That(Bits(actual), Is.EqualTo(Bits(OldUnquantize(tileIndex, stored, 0.0123, 987.6, method, 7, hasBlank, Quantizer.NullValue))), $"tile {tileIndex} of {count}");
        }
    }

    // The loop up to 7.3, over the table as the convention makes it.
    private static double[] OldUnquantize(int tileIndex, int[] src, double scale, double zero, QuantizationMethod method, int ditherSeed, bool hasBlank, int blank)
    {
        var table = new double[Quantizer.RandomCount];
        var seed = 1.0;
        for (var i = 0; i < table.Length; i++)
        {
            var temp = 16807.0 * seed;
            seed = temp - 2147483647.0 * (int)(temp / 2147483647.0);
            table[i] = seed / 2147483647.0;
        }

        var dst = new double[src.Length];
        if (method == QuantizationMethod.NoDither)
        {
            for (var i = 0; i < src.Length; i++) dst[i] = hasBlank && src[i] == blank ? double.NaN : src[i] * scale + zero;
            return dst;
        }

        var seedIndex = (tileIndex + ditherSeed - 1) % table.Length;
        var next = (int)(table[seedIndex] * 500);
        for (var i = 0; i < src.Length; i++)
        {
            if (hasBlank && src[i] == blank) dst[i] = double.NaN;
            else if (method == QuantizationMethod.SubtractiveDither2 && src[i] == Quantizer.ZeroValue) dst[i] = 0.0;
            else dst[i] = (src[i] - table[next] + 0.5) * scale + zero;

            next++;
            if (next == table.Length)
            {
                seedIndex++;
                if (seedIndex == table.Length) seedIndex = 0;
                next = (int)(table[seedIndex] * 500);
            }
        }

        return dst;
    }
}
