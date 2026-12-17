using System;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;
using NUnit.Framework;

namespace nom.tam.fits
{
    /// <summary>
    /// FitsWriter must write the SAME bytes as <see cref="Fits.Write(System.IO.Stream)"/> for the same
    /// image and cards: that is what lets a caller switch writers without a single file changing. The
    /// old path is the reference in every test here.
    /// </summary>
    [TestFixture]
    public class FitsWriterTest
    {
        private const int Width = 37, Height = 23;

        [Test]
        public void EveryBitpixWritesTheSameBytesAsTheOldPath()
        {
            AssertSameBytes(Fill<byte>((y, x) => (byte)((y * 7) + x)), 8);
            AssertSameBytes(Fill<short>((y, x) => (short)((y * 1301) - (x * 977))), 16);
            AssertSameBytes(Fill<int>((y, x) => (y * 1_000_003) - (x * 77_777)), 32);
            AssertSameBytes(Fill<long>((y, x) => ((long)y << 40) - (x * 123_456_789L)), 64);
            AssertSameBytes(Fill<float>((y, x) => (y * 0.37f) - (x * 11.5f)), -32);
            AssertSameBytes(Fill<double>((y, x) => (y * 1e-7) - (x * 3.25)), -64);
        }

        [Test]
        public void ACubeOfPlanesWritesTheSameBytesAsTheOldPath()
        {
            var planes = new float[3][,];
            for (var c = 0; c < planes.Length; c++)
            {
                var channel = c;
                planes[c] = Fill<float>((y, x) => (channel * 1000f) + (y * Width) + x);
            }

            var reference = WriteOldPath(planes);

            var header = FitsWriter.ImageHeader(-32, Width, Height, planes.Length);
            AddCards(header);
            var written = WriteNewPath(header, writer =>
            {
                foreach (var plane in planes)
                {
                    writer.Write<float>(Flat(plane));
                }
            });

            Assert.That(written, Is.EqualTo(reference));
        }

        [Test]
        public void WritingInPlaceWritesTheSameBytesAndSwapsTheCallersSamples()
        {
            var image = Fill<short>((y, x) => (short)((y * 300) + x));
            var reference = WriteOldPath(image);

            var scratch = (short[,])image.Clone();
            var header = FitsWriter.ImageHeader(16, Width, Height);
            AddCards(header);
            var written = WriteNewPath(header, writer => writer.WriteInPlace(MemoryMarshal.CreateSpan(ref scratch[0, 0], scratch.Length)));

            Assert.That(written, Is.EqualTo(reference));
            if (BitConverter.IsLittleEndian)
            {
                Assert.That(scratch[1, 1], Is.EqualTo(System.Buffers.Binary.BinaryPrimitives.ReverseEndianness(image[1, 1])),
                    "the caller's span now holds big-endian samples");
            }
        }

        [Test]
        public void AnImageLargerThanOneBandWritesTheSameBytesInAnyNumberOfWrites()
        {
            // 1500 x 1000 floats is 6 MB, three bands of 2 MB. Written in one call, then row by row: the
            // band boundaries and the caller's boundaries must both be invisible in the output.
            const int width = 1500, height = 1000;
            var image = new float[height, width];
            for (var y = 0; y < height; y++)
            {
                for (var x = 0; x < width; x++)
                {
                    image[y, x] = (y * 0.5f) + (x * 0.25f);
                }
            }

            var reference = WriteOldPath(image);

            var header = FitsWriter.ImageHeader(-32, width, height);
            AddCards(header);
            Assert.That(WriteNewPath(header, writer => writer.Write<float>(Flat(image))), Is.EqualTo(reference), "one call");

            header = FitsWriter.ImageHeader(-32, width, height);
            AddCards(header);
            Assert.That(WriteNewPath(header, writer =>
            {
                for (var y = 0; y < height; y++)
                {
                    writer.Write<float>(MemoryMarshal.CreateReadOnlySpan(ref image[y, 0], width));
                }
            }), Is.EqualTo(reference), "row by row");
        }

        [Test]
        public void AWriteOnlyGzipStreamIsWrittenStraightThrough()
        {
            // The old path wraps any stream in a BufferedDataStream, which builds a BinaryReader over
            // it, and a compressing GZipStream cannot be read: it throws before a byte is written.
            var image = Fill<short>((y, x) => (short)((y * 11) + x));
            var reference = WriteOldPath(image);

            var compressed = new MemoryStream();
            using (var gzip = new GZipStream(compressed, CompressionLevel.Fastest, leaveOpen: true))
            using (var writer = new FitsWriter(gzip))
            {
                var header = FitsWriter.ImageHeader(16, Width, Height);
                AddCards(header);
                writer.WriteHeader(header);
                writer.Write<short>(Flat(image));
                writer.Finish();
            }

            compressed.Position = 0;
            using var inflated = new MemoryStream();
            using (var gunzip = new GZipStream(compressed, CompressionMode.Decompress))
            {
                gunzip.CopyTo(inflated);
            }

            Assert.That(inflated.ToArray(), Is.EqualTo(reference));
        }

        [Test]
        public void CreateFileWritesAPreallocatedFileOfExactlyTheRightLength()
        {
            var image = Fill<float>((y, x) => y - x);
            var reference = WriteOldPath(image);
            var path = Path.Combine(Path.GetTempPath(), $"fitswriter-{Guid.NewGuid():N}.fits");
            try
            {
                var header = FitsWriter.ImageHeader(-32, Width, Height);
                AddCards(header);
                using (var writer = FitsWriter.CreateFile(path, header))
                {
                    writer.Write<float>(Flat(image));
                    writer.Finish();
                }

                var bytes = File.ReadAllBytes(path);
                Assert.That(bytes.Length % FitsWriter.BlockSize, Is.EqualTo(0), "whole 2880-byte blocks");
                Assert.That(bytes, Is.EqualTo(reference));
            }
            finally
            {
                File.Delete(path);
            }
        }

        [Test]
        public void TheImageHeaderIsThePrimaryHeaderTheOldPathWrites()
        {
            // Making an HDU primary drops PCOUNT and GCOUNT: the old path writes that form, so the writer's
            // header must be it too, not the factory's raw one.
            var hdu = FitsFactory.HDUFactory(new short[Height, Width]);
            new Fits().AddHDU(hdu);
            var fromWriter = FitsWriter.ImageHeader(16, Width, Height);
            Assert.That(HeaderBytes(fromWriter), Is.EqualTo(HeaderBytes(hdu.Header)));
            Assert.That(fromWriter.ContainsKey("PCOUNT"), Is.False);
            Assert.That(fromWriter.ContainsKey("EXTEND"), Is.True);
        }

        [Test]
        public void AHeaderIsPlainAsciiAndTheSameWhateverTheCulture()
        {
            // The SIMPLE comment used to carry DateTime.Now, formatted in the CURRENT culture: a header's
            // bytes then depended on the second it was built (which made every comparison in this
            // fixture fail whenever a second ticked over between its two headers) and on the machine's
            // locale, and a culture whose AM/PM designators are not ASCII, as Korean's are, put bytes
            // outside the 32 to 126 FITS allows into every header written there.
            var korean = (CultureInfo)CultureInfo.InvariantCulture.Clone();
            korean.DateTimeFormat.AMDesignator = "오전";
            korean.DateTimeFormat.PMDesignator = "오후";
            korean.DateTimeFormat.LongTimePattern = "tt h:mm:ss";

            var invariant = HeaderBytes(FitsWriter.ImageHeader(16, Width, Height));
            var saved = CultureInfo.CurrentCulture;
            CultureInfo.CurrentCulture = korean;
            try
            {
                var bytes = HeaderBytes(FitsWriter.ImageHeader(16, Width, Height));
                Assert.That(Array.FindAll(bytes, b => b is < 32 or > 126), Is.Empty, "printable ASCII only");
                Assert.That(bytes, Is.EqualTo(invariant), "the culture does not reach the header");
            }
            finally
            {
                CultureInfo.CurrentCulture = saved;
            }
        }

        [Test]
        public void MisuseIsRefusedBeforeABadFileExists()
        {
            using var stream = new MemoryStream();
            using var writer = new FitsWriter(stream, leaveOpen: true);
            Assert.Throws<InvalidOperationException>(() => writer.Write<short>(new short[4]), "data before the header");

            writer.WriteHeader(FitsWriter.ImageHeader(16, 2, 2));
            Assert.Throws<InvalidOperationException>(() => writer.WriteHeader(FitsWriter.ImageHeader(16, 2, 2)), "a second header");
            Assert.Throws<ArgumentException>(() => writer.Write<float>(new float[4]), "floats for BITPIX 16");
            Assert.Throws<ArgumentException>(() => writer.Write<ushort>(new ushort[4]), "FITS has no unsigned 16-bit type");
            Assert.Throws<InvalidOperationException>(() => writer.Write<short>(new short[5]), "more data than the header declares");

            writer.Write<short>(new short[3]);
            Assert.Throws<InvalidOperationException>(() => writer.Finish(), "one sample short");
            writer.Write<short>(new short[1]);
            writer.Finish();
            Assert.That(stream.Length % FitsWriter.BlockSize, Is.EqualTo(0));
            Assert.Throws<ArgumentOutOfRangeException>(() => FitsWriter.ImageHeader(12, 2, 2), "no such BITPIX");
            Assert.Throws<ArgumentOutOfRangeException>(() => FitsWriter.ImageHeader(16, 2, 0), "an empty axis");
        }

        /// <summary>
        /// One channel of 2.4 GB, 600,000,000 floats (20,000 x 30,000), is written whole by <see cref="FitsWriter.Write{T}"/> and
        /// by <see cref="FitsWriter.WriteInPlace{T}"/>: the bytes of the whole span did not fit an int, so both threw an
        /// OverflowException before a byte was written. Needs the 2.4 GB array, so it runs when asked for.
        /// </summary>
        [Test]
        [Explicit("Needs 2.6 GB of free memory.")]
        [Category("Heavy")]
        public void AChannelOfMoreThanTwoGigabytesIsWrittenWhole([Values] bool inPlace)
        {
            const int Columns = 20_000, Rows = 30_000;
            var samples = new float[(long)Columns * Rows];
            using var writer = new FitsWriter(Stream.Null);
            writer.WriteHeader(FitsWriter.ImageHeader(-32, Columns, Rows));

            if (inPlace)
            {
                writer.WriteInPlace<float>(samples);
            }
            else
            {
                writer.Write<float>(samples);
            }
            writer.Finish();

            Assert.That(writer.DataBytesWritten, Is.EqualTo(4L * Columns * Rows));
        }

        /// <summary>
        /// A band or piece of a few samples makes <see cref="FitsWriter.Write{T}"/> and <see cref="FitsWriter.WriteInPlace{T}"/>
        /// loop on the rest of the span, so the second and later band and piece run on a small image: the bytes must equal those
        /// of a default writer, which writes the whole span in one band. Bands of 8, 16 and 24 bytes and pieces of 8, 40 and 72
        /// bytes put a boundary inside the data for every sample size (the image is 37 x 23 samples).
        /// </summary>
        [Test]
        public void BandsAndPiecesWriteTheBytesOfOneWholeWrite(
            [Values(8, 16, 24)] int bandBytes, [Values(8, 40, 72)] int pieceBytes)
        {
            AssertBandsAndPieces(Fill<byte>((y, x) => (byte)((y * 7) + x)), 8, bandBytes, pieceBytes);
            AssertBandsAndPieces(Fill<short>((y, x) => (short)((y * 1301) - (x * 977))), 16, bandBytes, pieceBytes);
            AssertBandsAndPieces(Fill<int>((y, x) => (y * 1_000_003) - (x * 77_777)), 32, bandBytes, pieceBytes);
            AssertBandsAndPieces(Fill<long>((y, x) => ((long)y << 40) - (x * 123_456_789L)), 64, bandBytes, pieceBytes);
            AssertBandsAndPieces(Fill<float>((y, x) => (y * 0.37f) - (x * 11.5f)), -32, bandBytes, pieceBytes);
            AssertBandsAndPieces(Fill<double>((y, x) => (y * 1e-7) - (x * 3.25)), -64, bandBytes, pieceBytes);
        }

        /// <summary>
        /// A byte span of 1.5 GiB is written in place whole: with the default 1 GiB piece the second piece ends past
        /// int.MaxValue, where an int index (start += samplesPerPiece) wrapped and threw ArgumentOutOfRangeException after two
        /// pieces. The array is never zeroed and never swapped (bytes have no byte order) and Stream.Null reads nothing, so the
        /// pages are never touched: it costs commit charge, not memory, and runs in milliseconds.
        /// </summary>
        [Test]
        public void AByteSpanOfOneAndAHalfGiBIsWrittenInPlaceWhole()
        {
            const int Columns = 49_152, Rows = 32_768;
            var samples = GC.AllocateUninitializedArray<byte>(1_610_612_736);
            var counter = new CountingStream();
            using var writer = new FitsWriter(counter);
            writer.WriteHeader(FitsWriter.ImageHeader(8, Columns, Rows));
            var headerBytes = counter.Count;

            writer.WriteInPlace<byte>(samples);
            writer.Finish();

            var data = (long)Columns * Rows;
            Assert.That(writer.DataBytesWritten, Is.EqualTo(data));
            // DataBytesWritten is computed from the span, so count what reached the stream too.
            var padded = (data + FitsWriter.BlockSize - 1) / FitsWriter.BlockSize * FitsWriter.BlockSize;
            Assert.That(counter.Count, Is.EqualTo(headerBytes + padded), "the stream received every byte and the block padding");
        }

        /// <summary>
        /// A byte span of 2,146,000,000 bytes, past the 2,145,386,496 an int band index reached, goes through
        /// <see cref="FitsWriter.Write{T}"/>, which reads every source page, so it runs when asked for.
        /// </summary>
        [Test]
        [Explicit("Needs 2.1 GB of free memory and reads every page of it.")]
        [Category("Heavy")]
        public void AByteSpanPastTheIntBandIndexIsWrittenWhole()
        {
            const int Columns = 2_000, Rows = 1_073_000; // 2,146,000,000 bytes
            var samples = new byte[(long)Columns * Rows];
            var counter = new CountingStream();
            using var writer = new FitsWriter(counter);
            writer.WriteHeader(FitsWriter.ImageHeader(8, Columns, Rows));
            var headerBytes = counter.Count;

            writer.Write<byte>(samples);
            writer.Finish();

            var data = (long)Columns * Rows;
            Assert.That(writer.DataBytesWritten, Is.EqualTo(data));
            var padded = (data + FitsWriter.BlockSize - 1) / FitsWriter.BlockSize * FitsWriter.BlockSize;
            Assert.That(counter.Count, Is.EqualTo(headerBytes + padded));
        }

        /// <summary>A write-only stream that discards its bytes and counts them in a long.</summary>
        private sealed class CountingStream : Stream
        {
            public long Count { get; private set; }

            public override bool CanRead => false;
            public override bool CanSeek => false;
            public override bool CanWrite => true;
            public override long Length => throw new NotSupportedException();
            public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
            public override void Flush() { }
            public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
            public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
            public override void SetLength(long value) => throw new NotSupportedException();
            public override void Write(byte[] buffer, int offset, int count) => Count += count;
#if NET
            public override void Write(ReadOnlySpan<byte> buffer) => Count += buffer.Length;
#endif
        }

        private static void AssertBandsAndPieces<T>(T[,] image, int bitpix, int bandBytes, int pieceBytes) where T : unmanaged
        {
            var expected = WriteNewPath(FitsWriter.ImageHeader(bitpix, Width, Height), w => w.Write<T>(Flat(image)));

            var banded = new MemoryStream();
            using (var writer = new FitsWriter(banded, true, bandBytes, pieceBytes))
            {
                writer.WriteHeader(FitsWriter.ImageHeader(bitpix, Width, Height));
                writer.Write<T>(Flat(image));
                writer.Finish();
            }

            Assert.That(banded.ToArray(), Is.EqualTo(expected), $"Write, BITPIX {bitpix}, band {bandBytes}");

            var pieced = new MemoryStream();
            using (var writer = new FitsWriter(pieced, true, bandBytes, pieceBytes))
            {
                writer.WriteHeader(FitsWriter.ImageHeader(bitpix, Width, Height));
                writer.WriteInPlace<T>(Flat(image).ToArray());
                writer.Finish();
            }

            Assert.That(pieced.ToArray(), Is.EqualTo(expected), $"WriteInPlace, BITPIX {bitpix}, piece {pieceBytes}");
        }

        private static T[,] Fill<T>(Func<int, int, T> value)
        {
            var image = new T[Height, Width];
            for (var y = 0; y < Height; y++)
            {
                for (var x = 0; x < Width; x++)
                {
                    image[y, x] = value(y, x);
                }
            }

            return image;
        }

        private static ReadOnlySpan<T> Flat<T>(T[,] image) => MemoryMarshal.CreateReadOnlySpan(ref image[0, 0], image.Length);

        private static void AddCards(Header header)
        {
            header.AddValue("OBJECT", "M 42", "");
            header.AddValue("EXPTIME", 120.0, "seconds");
            header.AddValue("GAIN", 100, "");
        }

        private static byte[] WriteOldPath(object image)
        {
            var fits = new Fits();
            var hdu = FitsFactory.HDUFactory(image);
            AddCards(hdu.Header);
            fits.AddHDU(hdu);
            var output = new MemoryStream();
            fits.Write(output);
            return output.ToArray();
        }

        private static byte[] WriteNewPath(Header header, Action<FitsWriter> writeData)
        {
            var output = new MemoryStream();
            using (var writer = new FitsWriter(output, leaveOpen: true))
            {
                writer.WriteHeader(header);
                writeData(writer);
                writer.Finish();
            }

            return output.ToArray();
        }

        private static void AssertSameBytes<T>(T[,] image, int bitpix) where T : unmanaged
        {
            var reference = WriteOldPath(image);
            var header = FitsWriter.ImageHeader(bitpix, Width, Height);
            AddCards(header);
            var written = WriteNewPath(header, writer => writer.Write<T>(Flat(image)));
            Assert.That(written, Is.EqualTo(reference), $"BITPIX {bitpix}");
        }

        private static byte[] HeaderBytes(Header header)
        {
            var memory = new MemoryStream();
            var output = new nom.tam.util.BufferedDataStream(memory);
            header.Write(output);
            output.Flush();
            return memory.ToArray();
        }
    }
}
