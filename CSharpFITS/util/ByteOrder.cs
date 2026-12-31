#if !NETSTANDARD2_0
#nullable enable
using System;
using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.X86;

namespace nom.tam.util;

/// <summary>
/// The one place samples are turned between the file's big-endian order and the machine's, sixteen bytes at a time.
/// </summary>
/// <remarks>
/// <para><b>What it is for is the program that is published ahead of time.</b> A build is compiled for the processor at hand
/// and shuffles bytes with one instruction whichever way it is written. A program published for any x64 processor may not
/// count on that instruction (PSHUFB, SSSE3), so there <see cref="Vector128.Shuffle(Vector128{byte}, Vector128{byte})"/> is a
/// function call for every sixteen bytes, and so is <see cref="BinaryPrimitives.ReverseEndianness(ReadOnlySpan{int}, Span{int})"/>
/// on the inside: a plane of floats took several times as long to swap as in a program for SSE4.2. But such a program may ASK
/// (<see cref="Ssse3.IsSupported"/> looks at the processor while it runs), so asking comes first here. Nothing of this
/// holds for AVX2, which such a program never uses.</para>
/// <para><b>The masks are written where they are used, not kept in static fields.</b> Compiled ahead of time a field is no
/// constant: each sixteen bytes then asked whether the class was initialised and guarded the mask against indices past 15.</para>
/// </remarks>
internal static class ByteOrder
{
    /// <summary>Turns the bytes of each of eight 16-bit samples round.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector128<byte> Reverse16(Vector128<byte> samples) => Ssse3.IsSupported
        ? Ssse3.Shuffle(samples, Vector128.Create((byte)1, 0, 3, 2, 5, 4, 7, 6, 9, 8, 11, 10, 13, 12, 15, 14))
        : Vector128.Shuffle(samples, Vector128.Create((byte)1, 0, 3, 2, 5, 4, 7, 6, 9, 8, 11, 10, 13, 12, 15, 14));

    /// <summary>Turns the bytes of each of four 32-bit samples round.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector128<byte> Reverse32(Vector128<byte> samples) => Ssse3.IsSupported
        ? Ssse3.Shuffle(samples, Vector128.Create((byte)3, 2, 1, 0, 7, 6, 5, 4, 11, 10, 9, 8, 15, 14, 13, 12))
        : Vector128.Shuffle(samples, Vector128.Create((byte)3, 2, 1, 0, 7, 6, 5, 4, 11, 10, 9, 8, 15, 14, 13, 12));

    /// <summary>Turns the bytes of each of two 64-bit samples round.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector128<byte> Reverse64(Vector128<byte> samples) => Ssse3.IsSupported
        ? Ssse3.Shuffle(samples, Vector128.Create((byte)7, 6, 5, 4, 3, 2, 1, 0, 15, 14, 13, 12, 11, 10, 9, 8))
        : Vector128.Shuffle(samples, Vector128.Create((byte)7, 6, 5, 4, 3, 2, 1, 0, 15, 14, 13, 12, 11, 10, 9, 8));

    /// <summary>Turns every sample of <paramref name="bytes"/> round where it stands; a byte needs none.</summary>
    /// <param name="bytes">Whole samples.</param>
    /// <param name="sampleSize">1, 2, 4 or 8.</param>
    public static void Reverse(Span<byte> bytes, int sampleSize) => Reverse(bytes, bytes, sampleSize);

    /// <summary>Copies every sample of <paramref name="source"/> to <paramref name="destination"/>, its bytes turned round.</summary>
    /// <param name="source">Whole samples.</param>
    /// <param name="destination">As long as <paramref name="source"/> or longer; the same place, or one that does not overlap it.</param>
    /// <param name="sampleSize">1, 2, 4 or 8.</param>
    public static void Reverse(ReadOnlySpan<byte> source, Span<byte> destination, int sampleSize)
    {
        if (source.Length > destination.Length)
        {
            throw new ArgumentException($"{source.Length} bytes do not fit into {destination.Length}", nameof(destination));
        }

        // Where the runtime itself takes 32 bytes or more at a time it is the faster one. It is as good as this for 16 bits in
        // any program, which it turns by shifting.
        var done = sampleSize is 4 or 8 && Ssse3.IsSupported && !Vector256.IsHardwareAccelerated
            ? ReverseSixteenAtATime(source, destination, sampleSize)
            : 0;

        var rest = source[done..];
        var restTo = destination[done..];
        switch (sampleSize)
        {
            case 1:
                rest.CopyTo(restTo);
                break;
            case 2:
                BinaryPrimitives.ReverseEndianness(MemoryMarshal.Cast<byte, short>(rest), MemoryMarshal.Cast<byte, short>(restTo));
                break;
            case 4:
                BinaryPrimitives.ReverseEndianness(MemoryMarshal.Cast<byte, int>(rest), MemoryMarshal.Cast<byte, int>(restTo));
                break;
            case 8:
                BinaryPrimitives.ReverseEndianness(MemoryMarshal.Cast<byte, long>(rest), MemoryMarshal.Cast<byte, long>(restTo));
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(sampleSize), sampleSize, "A sample is 1, 2, 4 or 8 bytes");
        }
    }

    /// <summary>Turns the 32-bit or 64-bit samples of every whole sixteen bytes of <paramref name="source"/> round.</summary>
    /// <remarks>Apart from <see cref="Reverse(ReadOnlySpan{byte}, Span{byte}, int)"/> so that the tests reach it on every
    /// processor: that one comes here only without AVX2, which the computers that run the tests have.</remarks>
    /// <param name="source">Whole samples.</param>
    /// <param name="destination">At least as long as <paramref name="source"/>; it may be the same memory.</param>
    /// <param name="sampleSize">4 or 8.</param>
    /// <returns>The bytes done. The fewer than sixteen after them are left to the caller.</returns>
    internal static int ReverseSixteenAtATime(ReadOnlySpan<byte> source, Span<byte> destination, int sampleSize)
    {
        ref var from = ref MemoryMarshal.GetReference(source);
        ref var to = ref MemoryMarshal.GetReference(destination);
        var last = source.Length - Vector128<byte>.Count;
        var done = 0;
        if (sampleSize == 4)
        {
            for (; done <= last; done += Vector128<byte>.Count)
            {
                Reverse32(Vector128.LoadUnsafe(ref from, (nuint)done)).StoreUnsafe(ref to, (nuint)done);
            }
        }
        else
        {
            for (; done <= last; done += Vector128<byte>.Count)
            {
                Reverse64(Vector128.LoadUnsafe(ref from, (nuint)done)).StoreUnsafe(ref to, (nuint)done);
            }
        }

        return done;
    }
}
#endif
