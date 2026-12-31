# Changelog

Newest first. The version is set in one place, `VersionMajorMinor` in
`Directory.Build.props`; CI appends the run number to it.

Releases before 5.0 predate this file; `git log` is their record.

## 7.3

**A published x64 program swaps bytes without a function call.** A program that is published ahead of time and says nothing about
its processor is made for any x64 one, and the runtime's byte shuffle is then a function call for every sixteen bytes. No test or
benchmark showed it, since a build is compiled for the processor at hand. The library asks the processor itself now (`ByteOrder`), so such a
program is nearly as fast as one for SSE4.2 (`IlcInstructionSet` = `x86-64-v2`), which was so fast before.

**Tile-compressed images are decoded faster**, in every program. The `RICE_1` decoder has 64 bits of the tile at once where it had a byte, and counts the
unary prefix by one instruction. The bytes of the gzipped kinds, the dithered values and the pixels on their way into the image go several at
a time, and a pass over integer tiles whose result nobody used is gone. Every pixel is the same to the bit; the tests hold the new loops to the
old ones. A `NOCOMPRESS` tile with too few bytes is refused with a `FitsException` now, in the netstandard2.0 build too, not with an
`IndexOutOfRangeException`.

Images of 2048 x 2048 on an Intel i7-10700, the quickest run in ms, in published programs that took turns (`tools/ReleasedSpeed`):

| | any x64, before | now | SSE4.2, before | now |
| --- | ---: | ---: | ---: | ---: |
| `FitsReader`, 16-bit unsigned | 10.4 | 2.5 | 2.3 | 2.1 |
| `FitsReader`, 32-bit integers | 20.1 | 4.0 | 3.7 | 3.5 |
| `FitsReader`, floats | 16.9 | 3.8 | 3.3 | 3.5 |
| `FitsReader`, doubles | 8.9 | 7.2 | 8.8 | 6.4 |
| `Fits`, floats | 17.7 | 4.7 | 4.0 | 4.0 |
| `FitsWriter`, floats | 15.8 | 2.4 | 2.0 | 1.9 |
| `RICE_1`, 16-bit integers | 46.4 | 29.0 | 45.7 | 28.4 |
| `RICE_1`, dithered floats | 55.2 | 33.8 | 54.6 | 33.0 |
| `GZIP_1`, 16-bit integers | 41.5 | 33.3 | 41.7 | 32.9 |
| `GZIP_2`, 32-bit integers | 53.4 | 35.3 | 53.3 | 35.9 |
| `PLIO_1`, a mask | 9.6 | 4.2 | 9.6 | 3.9 |

Loops that did not change came out up to a tenth apart. On Arm64, where a swap always was one instruction, `RICE_1` takes 42 to 50% less.

**A channel of 2 GB or more is read and written whole** (#17). 7.2 found such an image and fetched its tiles, but refused to
read its pixels into one array (`DataArray`, `ImageTiler.CompleteImage`, `ImageData.Read` on a stream that cannot seek) or to
write one, as the copy counted its bytes in an `int`. The bytes are counted in a `long` now and copied in pieces of at most
1 GB, on net10.0 and on netstandard2.0 alike, so a 30,000 x 40,000 float image (4.8 GB) is read and written as any other; it
needs the memory for its array, and a machine without it gets an `OutOfMemoryException`, as for any other allocation. A
one-axis array of pixels longer than a piece takes the same path; it was read as nothing and not written at all at 2 GB or
more. A whole-array read that ends early now throws `EndOfStreamException` for such an array, as it did for a rectangular one.
The refusals of 7.2 are gone with the guard behind them. The count of bytes `ReadArray` returns is an `int` and stops at
`int.MaxValue` for an array of 2 GB or more.
`ImageData(Object)` sizes its data in a `long` (`ArrayFuncs.ComputeLSize`; `ComputeSize` throws `OverflowException` past 2 GB instead of wrapping), so the
write through `Fits.Write` of such an image has the right size, padding and header (the sizing is covered by a test of a 2.4 GB cube at the `ImageData` level). `BasicHDU.Size` sums in a long too.
`Fits.Write` to a stream that cannot read (a pipe, a write-only file) no longer throws: `BufferedDataStream` makes its `BinaryReader` only for a readable stream.

**`FitsWriter` writes a channel of 2 GB or more**, as `Fits.Write` does since this version. `Write<T>` and `WriteInPlace<T>`
turned the whole span into bytes at once, counted in an `int`, so a span of 2 GB or more (536,870,912 floats and up) threw
`OverflowException` before a byte was written. They take the samples a band or a piece at a time now, looping on the rest of the span so no int index wraps for a byte span over 1 GiB.

## 7.2

**An image of 2 GB or more is read whole, and the part after it is found** (#17). `Fits.ReadHDU` counted the pixels in an `int`
too: the data's `Size` came out wrong and the skip over the pixels wrapped, so the next part was looked for inside the image.
The pixels' size is a `long` for every kind of data now (the `protected internal` field `Data.dataSize` with it). So it is for the
ASCII table's skip and padding, the random groups' size and an undefined extension's size (its bytes are no longer allocated
before a seekable stream skips them). `ImageTiler` finds the pixels of such an image at a `long` offset (`GetOffsetLong`,
and `FillFileData` takes a `long`), so a tile past 2 GB is fetched from the right place. `FillFileData` is
`protected internal virtual`, so a class outside the library that overrides it with `int delta` no longer compiles or loads.
**Breaking for a subclass outside the library:** `Data.dataSize` (`protected internal`) is a `long`
now, and `ImageTiler.FillFileData` (`protected internal virtual`) takes a `long delta`; no repo of the org has such a subclass,
which is why this is 7.2 and not 7.1.x. What is still limited to 2 GB: reading the pixels into ONE array (`DataArray`) and `ImageData.Read` on a
stream that cannot seek. `ReadHDU` on a seekable stream measures and skips such an image and `Tiler.GetTile` fetches its tiles;
a whole-array read of more than 2 GB throws `IOException` now instead of reading a wrapped count of bytes, and so does
writing a rectangular array of 2 GB or more (it wrapped), on net10.0 and on netstandard2.0 alike. `ImageTiler.CompleteImage`
refuses an image whose array (one channel of a 3D+ cube) is over 2 GB before it allocates it and puts the stream position back even when the read fails. An undefined
extension over 2 GB is skipped, not kept, on a stream that cannot seek.

**A little junk after the last part of a gzipped file is let pass**, as in a plain file. To tell up to 64 KB of junk from a
broken file, `Fits.Read` asked the stream how much was left, which a gzipped stream cannot say, so it threw
`NotSupportedException`. Such a stream is read on to its end now, at most 64 KB.

## 7.1

**The headers of a gzipped file can be read without its pixels** (#15). `Fits.ReadHDUHeaderOnly` threw
`NotSupportedException` on a `.fits.gz`: it asked the stream for its position before it skipped the data, and a
`GZipStream` has none. It reads past the data now, as every other skip on such a stream does.

**The data of 2 GB or more is measured whole by its header.** `Header.DataSize` was counted in an `int`, so a larger image's size
came out wrong: a skip over it landed in the middle of its pixels, and `FitsWriter` reserved and expected the wrong number of
bytes for it. `FitsUtil.AddPadding(long)` is new beside the `int` one.

## 7.0

**The package is now `SharpAstro.FITS`** (SharpAstro/.github#20). Up to 6.4 it was published as
`FITS.Lib`, which is deprecated on nuget.org in favour of the new id. Nothing else changed: the
assembly and the `nom.tam` namespaces are the same, so moving is a change of package reference
only. It is a major release because a graph holding `FITS.Lib` beside a package that depends on
`SharpAstro.FITS` would restore the same assembly twice.

## 6.4

**Read one tile of a tile-compressed (`.fz`) image without decoding the whole image.** Additive,
on `CompressedImageData` (`CompressedImageHDU.CompressedData`).

```csharp
var data = ((CompressedImageHDU)fits.ReadHDU()).CompressedData;
for (var n = 0; n < data.TileCount; n++)
{
    var rect = data.GetTileRectangle(n);         // Start and Size per FITS axis, clipped at the edges
    var pixels = new float[rect.PixelCount];
    data.ReadTile(n, pixels);                    // row-major, axis 1 fastest
}
```

- `TileCount`, `GetTileRectangle(n)` and `ReadTile<T>(n, T[])`. A tile decodes exactly as the
  whole-image read would store it: same codecs, `BSCALE`/`BZERO`, `ZSCALE`/`ZZERO`, quantization
  and per-tile-index subtractive dither, bit for bit.
- **Only that tile's bytes are read.** On a `Fits` opened over a file (a seekable source) the table
  stays deferred: `ReadTile(n)` seeks to row n's `COMPRESSED_DATA` / `GZIP_COMPRESSED_DATA` /
  `UNCOMPRESSED_DATA` descriptor and its span of the heap, and to row n's `ZSCALE`/`ZZERO`, and
  reads nothing else. A table already in memory, or a non-seekable input, uses the in-memory path.
- The whole-image read still loads the table in one sequential read, which is faster for all tiles.

### Fixed, in a 6.4 patch

- **A header whose stream ends before its `END` card throws `TruncatedFileException`.** `Header.Read`
  used to add the last card it had read again on every pass and never return, so a truncated file, or a
  caller that handed over one block too few of a header, hung the reader and wrote "multiple occurrences
  of key" for good (28 GB from one archive scan, tianwen#1529). A stream that ends before the FIRST card
  is still the end of the file (`Header.ReadHeader` returns null), not a truncated one. `Fits.Read()`
  throws it for a file whose LAST header is cut; the HDUs before the cut stay reachable (`GetHDU(n)`).
- **Two more loops that waited for a read to return -1 end at the end of the stream** (it returns 0).
  On a stream that cannot seek, a header whose last block is cut inside its padding throws
  `TruncatedFileException`, and `BufferedDataStream.Seek` past the end returns how far it got.
- **A header's cards are counted as cards, not as reads**, so a stream that hands a card over in
  pieces leaves the reader at the next block and not past it.

## 6.2

**`FitsReader` reads the first image of a file into the caller's planes, a band at a time**
(net10.0; the netstandard2.0 build does not have it). Additive: the reading half of `FitsWriter`.

```csharp
if (FitsReader.TryOpen(path, out var reader))                  // false: not an image it can read
{
    using (reader)
    {
        var header = reader.Header;                            // parsed by Header itself
        var plane = new float[reader.Width * reader.Height];
        for (var c = 0; c < reader.Planes; c++)
        {
            reader.ReadPlane(c, plane);                        // BZERO + BSCALE * stored
        }
    }
}
```

- **The image `Fits.ReadHDU` reads.** It walks to the first HDU `ImageHDU.IsHeader` accepts that
  holds a sample, skipping every HDU before it by the data size its header declares, and parses each
  header with `Header.ReadHeader`, so `Hdu` is the header-only HDU `ReadHDUHeaderOnly` gives, cards
  and `FileOffset` included. An empty primary is passed over, and so is the placeholder FITS.Lib
  writes in front of a table (`BasicHDU.DummyHDU`, NAXIS = 1 and NAXIS1 = 0), which is an image HDU
  holding no sample. A tile-compressed first image is declined rather than skipped: skipping it
  would read a later image than `Fits` does.
- **The values the old path's typed array converts to.** For BITPIX 8, 16, 32 and -32 a sample is
  `(float)BSCALE * stored + (float)BZERO`, multiplied and then added in single precision, never
  fused. A float image with no scaling is copied bit for bit, so -0.0 and NaN payloads survive. 64
  and -64 are scaled in double and rounded once. Tests compare every BITPIX with and without
  scaling, a cube, an image past a table, float specials and a plane over several bands against the
  old path, bit for bit.
- **No typed array, no read-ahead buffer.** A plane is read with positional reads into one rented
  2 MB band and decoded from it straight into the caller's span. Opening a 3 MB image and reading
  its plane allocates under 64 KB; the old path allocates the typed array and a read-ahead buffer
  before converting a sample.
- **Positional reads, not a mapping.** Measured on a 26 MP BITPIX 16 image, win-arm64, from the
  page cache and then from disk: 10 ms and 66 ms. A memory mapping of the same file took 25 ms
  and 106 ms, since it pays a page fault per page on every read and, cold, faults the file in a few
  pages at a time. `Fits.ReadHDU` converted into a preallocated float plane took 46 ms (54 MB
  allocated) and 90 ms.
- **Declining is a result, not an exception.** `TryOpen` answers false for what it cannot read
  this way: not FITS, no image, a tile-compressed image, random groups, a plane with no sample or
  too large for one span, data cut short. A file that cannot be opened still throws.
- **`PartialFitsReader` decodes through the same code** (`BigEndianSamples`), so a region and the
  plane it came from hold the same values. It now reads BITPIX 64 as well, and a float image with
  no scaling keeps -0.0.

**Found, not fixed here:** `Header.TrueDataSize` and `FitsUtil.AddPadding` compute in 32 bits, so
the old path's own skipping (`ReadHDUHeaderOnly`, `SkipHDU`) lands in the wrong place after an HDU
of 2 GiB or more. `FitsReader` computes the same sizes in 64 bits.

## 6.1

**`FitsWriter` writes an image forward-only onto any writable stream, with no frame-sized buffer**
(net10.0; the netstandard2.0 build does not have it). Additive.

```csharp
var header = FitsWriter.ImageHeader(bitpix: 16, width, height); // NAXIS1 first
header.AddValue("OBJECT", "M 42", "");
using var writer = FitsWriter.CreateFile(path, header);         // header written
writer.WriteInPlace(band);                                     // as many bands as you like
writer.Finish();                                               // checks the length, pads to 2880
```

- **The same bytes as `Fits.Write`.** The header is formatted by `Header.Write` itself, and
  `ImageHeader` is the primary header the old path writes (the setter that makes a first HDU
  primary is applied, not copied). Tests compare every BITPIX, a cube of planes, a write split into
  any number of calls, a gzip stream and a file against `Fits.Write`, byte for byte.
- **Any writable stream.** A write-only `GZipStream` works; the old path refused one, because it
  builds a `BinaryReader` over any stream it is handed.
- **No frame-sized buffer.** `Write<T>` swaps to big-endian through one rented 2 MB band;
  `WriteInPlace<T>` swaps the caller's own scratch instead. A caller that produces the data band by
  band, such as a quantised copy of a float frame, never holds an array the size of the image.
- **`CreateFile`** opens the file unbuffered and preallocated to its final length. Every write is a
  whole header, a band or the padding, so a buffer would only copy them.
- **Order is enforced.** Data before the header, a second header, a sample type BITPIX does not
  name, more data than the header declares, and a `Finish` short of it all throw.

**The old writer allocates less.** `Fits.Write` swapped a rectangular array to big-endian through
`_outBuf`, a field grown per stream to a 1M-element chunk. A stream is usually made for one write, so
that was 2 to 8 MB of large-object garbage per write, even for a 100 x 100 image. The chunk is now
rented, and no larger than the image.

**A header's bytes no longer depend on when, or where, it was written.** `SIMPLE` and `XTENSION`
carried `C# FITS: <the time of writing>` in their comment, formatted in the current culture. So the
same image and cards never wrote the same file twice, which also made byte comparisons flaky across a
second boundary. A culture with non-ASCII AM/PM designators (Korean's, for one) put bytes outside
FITS's printable ASCII into every header. The comment is now `C# FITS`. Nothing reads it, but a
file's bytes change: compared with a file written before 6.1, that one card differs.

## 6.0

`PartialFitsReader.ReadRegion` no longer takes a `System.Drawing.Rectangle`.

**Breaking.** The rectangle overload is gone and the region is stated as plain edges:

```csharp
// before
reader.ReadRegion(new Rectangle(x, y, width, height), dest);
// after
reader.ReadRegion(x, y, width, height, dest);
```

The old signature forced every caller to name a drawing type purely to carry four
integers. That type is portable in itself, but a consumer that deliberately keeps the
namespace out of its own imaging and device layers could not call this reader without
reintroducing it, and this was the last thing in the library referencing it (through a
`using Rectangle = System.Drawing.Rectangle;` alias, now deleted).

**The pixels a given region returns do not change.** The five decode paths are
untouched: the bounds check, the row loops and the `BZERO`/`BSCALE` arithmetic are
what they were, with an internal `PixelRegion` carrying the same
`X`/`Y`/`Width`/`Height`/`Right`/`Bottom` shape, and `Right`/`Bottom` remain
**exclusive**.

## 5.0

Tile-compressed images (`.fz`) can be read.

A file written by `fpack` -- or by Siril, SharpCap, astropy, or pulled from a
survey archive -- stores its image as a binary table of compressed tiles, with the
real image header carried alongside in `Z`-prefixed keywords. Such an HDU now reads
back as the image it holds:

```csharp
var fits = new Fits("stack.fit.fz");
fits.ReadHDU();                             // the empty primary fpack writes
var hdu = (ImageHDU)fits.ReadHDU();         // a CompressedImageHDU

hdu.BitPix;                                 // -32, from ZBITPIX
hdu.Axes;                                   // { 3, 2160, 3840 }, from ZNAXISn
hdu.Header.GetStringValue("OBJECT");        // the image's own metadata
hdu.GetChannel(0);                          // float[2160, 3840]
```

`BITPIX`, `NAXIS`, `NAXISn` and every metadata card read exactly as they would from
an uncompressed file, and `GetChannel`, `Tiler` and `Data.DataArray` behave
identically, so a reader that already handles FITS images needs no changes to handle
`.fz`. Decompression is deferred until the pixels are asked for, the way an
uncompressed image's read is, so `ReadHDUHeaderOnly` still costs nothing.

- **Algorithms**: `RICE_1`, `GZIP_1`, `GZIP_2`, `PLIO_1` and `NOCOMPRESS`, plus the
  `GZIP_COMPRESSED_DATA` fallback a writer uses for a tile that would not compress.
  Floating-point images are dequantized with `NO_DITHER`, `SUBTRACTIVE_DITHER_1` and
  `SUBTRACTIVE_DITHER_2`, including the exactly-preserved zeros dither 2 exists for,
  and `ZBLANK` pixels come back as NaN.
- **Not supported**: `HCOMPRESS_1`, and images carrying a `NULL_PIXEL_MASK` column.
  Both are recognised and reported by name rather than silently mis-decoded.
- **Writing compresses nothing.** The HDU writes out as the plain image extension it
  presents itself as, so a read followed by a write is a funpack.
- Checked against cfitsio rather than against itself: every fixture under
  `tests/CSharpFITS.Test/testdocs/tilecompress/` is a `.fz` paired with the array
  cfitsio decodes it to, and the tests compare against that. Lossless fixtures must
  match exactly; a quantized one may differ only in the last bit of the float.
  Regenerate them with `tools/make-tilecompress-fixtures.py`.

### Breaking

- A binary table carrying `ZIMAGE = T` now produces a `CompressedImageHDU` (which is
  an `ImageHDU`) instead of a `BinaryTableHDU`. Code that reached into such an HDU as
  a table -- to inspect or copy the compressed form rather than the pixels -- should
  set `FitsFactory.UseTileCompression = false`, which restores the old behaviour.

### Fixed

- **`BasicHDU.ObservationDate` and `CreationDate` threw `NullReferenceException` for a date they
  could not parse.** The getter caught the `FitsException`, assigned `null`, and then cast that to
  `DateTime` -- so the handler written to tolerate a bad date was itself the crash, out of a property
  getter. An absent card already returned `default` (the parser returns early for null input), so the
  unparseable case now agrees with it instead of being fatal. The doc comment promising "either null
  or a Date object" came from the Java original, where these returned a reference; a `DateTime` cannot
  be null, and the comment was describing the bug.

- **An old-style `DD/MM/YY` date with a single-digit day did not parse.** The convention pads the day
  with a space, so a real card reads `DATE-OBS = ' 2/07/96'`, which trims to seven characters -- and
  the parser required eight, a minimum that suits the new `yyyy-mm-dd` style and rejects the old one
  outright. Single-digit days and months are now accepted; a missing day (`/09/79`), missing month
  (`09//79`) or missing year (`20/09/`) is still rejected. Together with the fix above this is what
  made NASA's own reference sample `FOCx38i0101t_c0f.fits` unreadable rather than merely undated.

- `Header.TrueDataSize` reported one 2880-byte block for an HDU with `NAXIS = 0`
  instead of no data at all, because an empty product of axes came out as one pixel.
  Anything skipping data by that size -- `ReadHDUHeaderOnly`, `SkipHDU` -- landed a
  block past the next header. Every `fpack`-compressed file begins with exactly such
  an empty primary HDU, and so does plenty of ordinary FITS.
