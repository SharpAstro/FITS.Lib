#if !NETSTANDARD2_0
#nullable enable
using System;
using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.X86;
using nom.tam.util;

namespace nom.tam.fits.compression;

/// <summary>
/// The loops that every pixel of a tile goes through before and after its codec, sixteen bytes at a time: the bytes of a
/// gzipped tile to numbers, and numbers to the image's own type. Each gives what its simple loop gives, bit for bit
/// (<c>TilePixelsTest</c> holds them to those).
/// </summary>
/// <remarks>The netstandard2.0 build has the simple loops themselves, in <see cref="CompressedImageData"/>.</remarks>
internal static class TilePixels
{
    /// <summary>Bytes as they are.</summary>
    public static void Widen(ReadOnlySpan<byte> source, Span<int> destination)
    {
        destination = destination[..source.Length];
        ref var from = ref MemoryMarshal.GetReference(source);
        ref var to = ref MemoryMarshal.GetReference(destination);
        var i = 0;
        for (; i <= source.Length - 16; i += 16)
        {
            var (low, high) = Vector128.Widen(Vector128.LoadUnsafe(ref from, (nuint)i));
            Vector128.WidenLower(low).AsInt32().StoreUnsafe(ref to, (nuint)i);
            Vector128.WidenUpper(low).AsInt32().StoreUnsafe(ref to, (nuint)i + 4);
            Vector128.WidenLower(high).AsInt32().StoreUnsafe(ref to, (nuint)i + 8);
            Vector128.WidenUpper(high).AsInt32().StoreUnsafe(ref to, (nuint)i + 12);
        }

        for (; i < source.Length; i++)
        {
            destination[i] = source[i];
        }
    }

    /// <summary>Signed 16-bit numbers in the file's order.</summary>
    public static void WidenBigEndian16(ReadOnlySpan<byte> source, Span<int> destination)
    {
        var count = source.Length / 2;
        destination = destination[..count];
        ref var from = ref MemoryMarshal.GetReference(source);
        ref var to = ref MemoryMarshal.GetReference(destination);
        var i = 0;
        for (; i <= count - 8; i += 8)
        {
            var (low, high) = Vector128.Widen(ByteOrder.Reverse16(Vector128.LoadUnsafe(ref from, (nuint)i * 2)).AsInt16());
            low.StoreUnsafe(ref to, (nuint)i);
            high.StoreUnsafe(ref to, (nuint)i + 4);
        }

        for (; i < count; i++)
        {
            destination[i] = BinaryPrimitives.ReadInt16BigEndian(source[(i * 2)..]);
        }
    }

    /// <summary>
    /// Signed 16-bit numbers whose high bytes all come first and then all their low ones, as <c>GZIP_2</c> has them.
    /// </summary>
    public static void WidenShuffled16(ReadOnlySpan<byte> source, Span<int> destination)
    {
        var count = source.Length / 2;
        destination = destination[..count];
        var highs = source[..count];
        var lows = source.Slice(count, count);
        ref var high = ref MemoryMarshal.GetReference(highs);
        ref var low = ref MemoryMarshal.GetReference(lows);
        ref var to = ref MemoryMarshal.GetReference(destination);
        var i = 0;
        for (; i <= count - 16; i += 16)
        {
            var (first, second) = Join(Vector128.LoadUnsafe(ref high, (nuint)i), Vector128.LoadUnsafe(ref low, (nuint)i));
            var (a, b) = Vector128.Widen(first.AsInt16());
            var (c, d) = Vector128.Widen(second.AsInt16());
            a.StoreUnsafe(ref to, (nuint)i);
            b.StoreUnsafe(ref to, (nuint)i + 4);
            c.StoreUnsafe(ref to, (nuint)i + 8);
            d.StoreUnsafe(ref to, (nuint)i + 12);
        }

        for (; i < count; i++)
        {
            destination[i] = (short)((highs[i] << 8) | lows[i]);
        }
    }

    /// <summary>32-bit numbers whose highest bytes all come first, then all the next ones, and so on, as <c>GZIP_2</c> has them.</summary>
    public static void Unshuffle32(ReadOnlySpan<byte> source, Span<int> destination)
    {
        var count = source.Length / 4;
        destination = destination[..count];
        var first = source[..count];
        var second = source.Slice(count, count);
        var third = source.Slice(count * 2, count);
        var fourth = source.Slice(count * 3, count);
        ref var b0 = ref MemoryMarshal.GetReference(first);
        ref var b1 = ref MemoryMarshal.GetReference(second);
        ref var b2 = ref MemoryMarshal.GetReference(third);
        ref var b3 = ref MemoryMarshal.GetReference(fourth);
        ref var to = ref MemoryMarshal.GetReference(destination);
        var i = 0;
        for (; i <= count - 16; i += 16)
        {
            var (highA, highB) = Join(Vector128.LoadUnsafe(ref b0, (nuint)i), Vector128.LoadUnsafe(ref b1, (nuint)i));
            var (lowA, lowB) = Join(Vector128.LoadUnsafe(ref b2, (nuint)i), Vector128.LoadUnsafe(ref b3, (nuint)i));
            Join(Vector128.WidenLower(highA), Vector128.WidenLower(lowA)).StoreUnsafe(ref to, (nuint)i);
            Join(Vector128.WidenUpper(highA), Vector128.WidenUpper(lowA)).StoreUnsafe(ref to, (nuint)i + 4);
            Join(Vector128.WidenLower(highB), Vector128.WidenLower(lowB)).StoreUnsafe(ref to, (nuint)i + 8);
            Join(Vector128.WidenUpper(highB), Vector128.WidenUpper(lowB)).StoreUnsafe(ref to, (nuint)i + 12);
        }

        for (; i < count; i++)
        {
            destination[i] = (first[i] << 24) | (second[i] << 16) | (third[i] << 8) | fourth[i];
        }
    }

    // Left to itself the compiler makes this one a call, for every sixteen pixels.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static (Vector128<ushort> Lower, Vector128<ushort> Upper) Join(Vector128<byte> high, Vector128<byte> low)
        => ((Vector128.WidenLower(high) << 8) | Vector128.WidenLower(low), (Vector128.WidenUpper(high) << 8) | Vector128.WidenUpper(low));

    private static Vector128<int> Join(Vector128<uint> high, Vector128<uint> low) => ((high << 16) | low).AsInt32();

    public static void Widen(ReadOnlySpan<float> source, Span<double> destination)
    {
        destination = destination[..source.Length];
        ref var from = ref MemoryMarshal.GetReference(source);
        ref var to = ref MemoryMarshal.GetReference(destination);
        var i = 0;
        for (; i <= source.Length - 4; i += 4)
        {
            var (low, high) = Vector128.Widen(Vector128.LoadUnsafe(ref from, (nuint)i));
            low.StoreUnsafe(ref to, (nuint)i);
            high.StoreUnsafe(ref to, (nuint)i + 2);
        }

        for (; i < source.Length; i++)
        {
            destination[i] = source[i];
        }
    }

    /// <summary>The low 8 bits of each number.</summary>
    public static void Narrow(ReadOnlySpan<int> source, Span<byte> destination)
    {
        destination = destination[..source.Length];
        ref var from = ref MemoryMarshal.GetReference(source);
        ref var to = ref MemoryMarshal.GetReference(destination);
        var i = 0;
        for (; i <= source.Length - 16; i += 16)
        {
            var low = Vector128.Narrow(Vector128.LoadUnsafe(ref from, (nuint)i), Vector128.LoadUnsafe(ref from, (nuint)i + 4));
            var high = Vector128.Narrow(Vector128.LoadUnsafe(ref from, (nuint)i + 8), Vector128.LoadUnsafe(ref from, (nuint)i + 12));
            Vector128.Narrow(low.AsUInt16(), high.AsUInt16()).StoreUnsafe(ref to, (nuint)i);
        }

        for (; i < source.Length; i++)
        {
            destination[i] = unchecked((byte)source[i]);
        }
    }

    /// <summary>The low 16 bits of each number.</summary>
    public static void Narrow(ReadOnlySpan<int> source, Span<short> destination)
    {
        destination = destination[..source.Length];
        ref var from = ref MemoryMarshal.GetReference(source);
        ref var to = ref MemoryMarshal.GetReference(destination);
        var i = 0;
        for (; i <= source.Length - 8; i += 8)
        {
            Vector128.Narrow(Vector128.LoadUnsafe(ref from, (nuint)i), Vector128.LoadUnsafe(ref from, (nuint)i + 4)).StoreUnsafe(ref to, (nuint)i);
        }

        for (; i < source.Length; i++)
        {
            destination[i] = unchecked((short)source[i]);
        }
    }

    public static void Narrow(ReadOnlySpan<double> source, Span<float> destination)
    {
        destination = destination[..source.Length];
        ref var from = ref MemoryMarshal.GetReference(source);
        ref var to = ref MemoryMarshal.GetReference(destination);
        var i = 0;
        for (; i <= source.Length - 4; i += 4)
        {
            Vector128.Narrow(Vector128.LoadUnsafe(ref from, (nuint)i), Vector128.LoadUnsafe(ref from, (nuint)i + 2)).StoreUnsafe(ref to, (nuint)i);
        }

        for (; i < source.Length; i++)
        {
            destination[i] = (float)source[i];
        }
    }

    /// <summary>The lower two of four numbers.</summary>
    public static Vector128<double> LowerToDouble(Vector128<int> numbers) => Sse2.IsSupported
        ? Sse2.ConvertToVector128Double(numbers)
        : Vector128.ConvertToDouble(Vector128.WidenLower(numbers));
}
#endif
