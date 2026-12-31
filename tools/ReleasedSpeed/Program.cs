using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.X86;
using nom.tam.fits;
using nom.tam.util;

// ReleasedSpeed <folder of make-files.py> [--seconds S] [--rounds R] [--only words] [--list]
// Does the library's work part by part, each for S seconds R times over, and prints for each: the processor time one run takes, the least of the rounds; the time of
// the quickest run, both in ms; and a number that stands for the result, so that two programs can be seen to read the same. compare.py runs several programs in turns.
if (args.Length == 0)
{
    Console.Error.WriteLine("usage: ReleasedSpeed <folder of make-files.py> [--seconds S] [--rounds R] [--only words] [--list]");
    return 2;
}

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
var folder = args[0];
var (seconds, rounds, only, list) = (0.5, 3, "", args.Contains("--list"));
for (var i = 1; i + 1 < args.Length; i++)
{
    if (args[i] == "--seconds") seconds = double.Parse(args[i + 1]);
    else if (args[i] == "--rounds") rounds = int.Parse(args[i + 1]);
    else if (args[i] == "--only") only = args[i + 1];
}

if (!list)
{
    Console.WriteLine($"# {RuntimeInformation.RuntimeIdentifier}, {(AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") is null ? "published ahead of time" : "a build")}: SSSE3 {Ssse3.IsSupported}, "
        + $"SSE4.2 {Sse42.IsSupported}, AVX2 {Avx2.IsSupported}, Vector<byte> of {Vector<byte>.Count}, Vector256 {Vector256.IsHardwareAccelerated}");
}

// FitsReader: a plane as floats, swapped, widened and scaled a band at a time.
foreach (var name in new[] { "u8", "i16", "u16", "i32", "i64", "f32", "f32-scaled", "f64" })
{
    Part($"plane {name}", () =>
    {
        if (!FitsReader.TryOpen(FileOf($"plain-{name}.fits"), out var reader)) throw new InvalidOperationException($"plain-{name}.fits is declined");
        var plane = new float[reader.Width * reader.Height];
        return (() =>
        {
            reader.ReadPlane(0, plane);
            return () => Of(MemoryMarshal.AsBytes<float>(plane));
        }, reader);
    });
}

// Fits: the typed array of an image, swapped in place.
foreach (var name in new[] { "i16", "f32", "f64" })
{
    Part($"array {name}", () =>
    {
        var path = FileOf($"plain-{name}.fits");
        return (() => Pixels(path), null);
    });
}

// Fits: a tile-compressed image, decoded whole.
foreach (var name in new[] { "rice-i16", "rice-i32", "rice-f32", "rice-f32-dither", "gzip1-i16", "gzip2-i16", "gzip2-i32", "gzip2-f32", "plio-mask" })
{
    Part($"compressed {name}", () =>
    {
        var path = FileOf($"{name}.fz");
        return (() => Pixels(path), null);
    });
}

// FitsWriter: a plane to a stream that keeps nothing.
Part("write i16", () => Written<short>(16));
Part("write f32", () => Written<float>(-32));
return 0;

string FileOf(string name) => Path.Combine(folder, name);

static Func<ulong> Pixels(string path)
{
    using var file = new BufferedFile(path, FileAccess.Read, FileShare.Read);
    var fits = new Fits(file);
    while (fits.ReadHDU() is { } hdu)
    {
        if (hdu is ImageHDU { Axes.Length: > 0 } image && image.Data.DataArray is Array { Length: > 0 } pixels)
        {
            return () => Of(MemoryMarshal.CreateReadOnlySpan(ref MemoryMarshal.GetArrayDataReference(pixels), Buffer.ByteLength(pixels)));
        }
    }

    throw new InvalidOperationException($"{path} holds no image");
}

static (Func<Func<ulong>> Run, IDisposable? Open) Written<T>(int bitpix) where T : unmanaged, INumber<T>
{
    const int Side = 2048;
    var values = new T[Side * Side];
    for (var i = 0; i < values.Length; i++) values[i] = T.CreateTruncating((i * 7919L) % 32749);
    var header = FitsWriter.ImageHeader(bitpix, Side, Side);
    void WriteTo(Stream stream)
    {
        using var writer = new FitsWriter(stream, leaveOpen: true);
        writer.WriteHeader(header);
        writer.Write<T>(values);
        writer.Finish();
    }

    // The timed write keeps nothing, so what stands for the result is one more write, into memory.
    ulong Kept()
    {
        using var kept = new MemoryStream();
        WriteTo(kept);
        return Of(kept.ToArray());
    }

    return (() =>
    {
        WriteTo(Stream.Null);
        return Kept;
    }, null);
}

// What a part needs is made ready first, by the function that gives the run to time. A run gives the function that sums up its result, which is not timed.
void Part(string name, Func<(Func<Func<ulong>> Run, IDisposable? Open)> prepare)
{
    if (!name.Contains(only, StringComparison.OrdinalIgnoreCase)) return;
    if (list)
    {
        Console.WriteLine(name);
        return;
    }

    var (run, open) = prepare();
    using (open)
    {
        // A build compiles what runs often a second time, so it is given the time for that first.
        var warm = Stopwatch.StartNew();
        var result = run()();
        while (warm.Elapsed.TotalSeconds < seconds) run();
        var (least, quickest) = (double.MaxValue, double.MaxValue);
        for (var round = 0; round < rounds; round++)
        {
            var before = Environment.CpuUsage.TotalTime;
            var clock = Stopwatch.StartNew();
            var runs = 0;
            while (clock.Elapsed.TotalSeconds < seconds)
            {
                var start = Stopwatch.GetTimestamp();
                run();
                quickest = Math.Min(quickest, Stopwatch.GetElapsedTime(start).TotalMilliseconds);
                runs++;
            }

            least = Math.Min(least, (Environment.CpuUsage.TotalTime - before).TotalMilliseconds / runs);
        }

        Console.WriteLine($"{name,-32} {least,10:0.000} {quickest,10:0.000} {result:x16}");
    }
}

// FNV-1a over whole words, enough to tell two results apart. A multiply by an odd number keeps a difference in the top bit of a word in the top bit, where a second
// such difference cancels it (in floats, the signs of every other pixel), so each step folds the upper half into the lower one.
static ulong Of(ReadOnlySpan<byte> bytes)
{
    var hash = 14695981039346656037UL;
    foreach (var word in MemoryMarshal.Cast<byte, ulong>(bytes))
    {
        hash = (hash ^ word) * 1099511628211UL;
        hash ^= hash >> 32;
    }
    foreach (var b in bytes[(bytes.Length & ~7)..]) hash = (hash ^ b) * 1099511628211UL;
    return hash;
}
