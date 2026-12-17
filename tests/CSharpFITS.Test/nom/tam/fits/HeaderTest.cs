using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.IO.Compression;
using NUnit.Framework;
using nom.tam.util;

namespace nom.tam.fits
{
    /// <summary> summary description for HeaderTest.</summary>
    [TestFixture]
    public class HeaderTest
    {
        /// <summary> Check out header manipulation.</summary>
        [Test]
        public void TestSimpleImages()
        {
            float[][] img = new float[300][];
            for (int i = 0; i < 300; i++)
                img[i] = new float[300];

            Fits f = new Fits();

            ImageHDU hdu = (ImageHDU)Fits.MakeHDU(img);

            BufferedFile bf = new BufferedFile("ht1.fits", FileAccess.ReadWrite, FileShare.ReadWrite);
            f.AddHDU(hdu);
            f.Write(bf);
            bf.Close();

            f = new Fits("ht1.fits");
            hdu = (ImageHDU)f.GetHDU(0);
            Header hdr = hdu.Header;

            Assertion.AssertEquals("NAXIS", 2, hdr.GetIntValue("NAXIS"));
            Assertion.AssertEquals("NAXIS1", 300, hdr.GetIntValue("NAXIS1"));
            Assertion.AssertEquals("NAXIS2", 300, hdr.GetIntValue("NAXIS2"));
            Assertion.AssertEquals("NAXIS2a", 300, hdr.GetIntValue("NAXIS2", -1));
            Assertion.AssertEquals("NAXIS3", -1, hdr.GetIntValue("NAXIS3", -1));

            Assertion.AssertEquals("BITPIX", -32, hdr.GetIntValue("BITPIX"));


            Cursor c = hdr.GetCursor();
            c.MoveNext();
            HeaderCard hc = (HeaderCard)((DictionaryEntry)c.Current).Value;
            Assertion.AssertEquals("SIMPLE_1", "SIMPLE", hc.Key);

            c.MoveNext();
            hc = (HeaderCard)((DictionaryEntry)c.Current).Value;
            Assertion.AssertEquals("BITPIX_2", "BITPIX", hc.Key);

            c.MoveNext();
            hc = (HeaderCard)((DictionaryEntry)c.Current).Value;
            Assertion.AssertEquals("NAXIS_3", "NAXIS", hc.Key);

            c.MoveNext();
            hc = (HeaderCard)((DictionaryEntry)c.Current).Value;
            Assertion.AssertEquals("NAXIS1_4", "NAXIS1", hc.Key);

            c.MoveNext();
            hc = (HeaderCard)((DictionaryEntry)c.Current).Value;
            Assertion.AssertEquals("NAXIS2_5", "NAXIS2", hc.Key);
            f.Close();
        }

        [Test]
        public void TestCursor()
        {
            Fits f = new Fits("testdocs/ht1.fits");
            ImageHDU hdu = (ImageHDU)f.GetHDU(0);
            Header hdr = hdu.Header;
            Cursor c = hdr.GetCursor();

            c.Key = "XXX";
            c.Add("CTYPE1", new HeaderCard("CTYPE1", "GLON-CAR", "Galactic Longitude"));
            c.Add("CTYPE2", new HeaderCard("CTYPE2", "GLAT-CAR", "Galactic Latitude"));

            c.Key = "CTYPE1";  // Move before CTYPE1
            c.Add("CRVAL1", new HeaderCard("CRVAL1", 0f, "Longitude at reference"));

            c.Key = "CTYPE2"; // Move before CTYPE2
            c.Add("CRVAL2", new HeaderCard("CRVAL2", -90f, "Latitude at reference"));

            c.Key = "CTYPE1";  // Just practicing moving around!!
            c.Add("CRPIX1", new HeaderCard("CRPIX1", 150.0, "Reference Pixel X"));

            c.Key = "CTYPE2";
            c.Add("CRPIX2", new HeaderCard("CRPIX2", 0f, "Reference pixel Y"));
            c.Add("INV2", new HeaderCard("INV2", true, "Invertible axis"));
            c.Add("SYM2", new HeaderCard("SYM2", "YZ SYMMETRIC", "Symmetries..."));

            Assertion.AssertEquals("CTYPE1", "GLON-CAR", hdr.GetStringValue("CTYPE1"));
            Assertion.AssertEquals("CRPIX2", 0f, hdr.GetDoubleValue("CRPIX2", -2f));


            c.Key = "CRVAL1";
            HeaderCard hc = (HeaderCard)((DictionaryEntry)c.Current).Value;
            c.MoveNext();
            Assertion.AssertEquals("CRVAL1_c", "CRVAL1", hc.Key);

            hc = (HeaderCard)((DictionaryEntry)c.Current).Value;
            c.MoveNext();
            Assertion.AssertEquals("CRPIX1_c", "CRPIX1", hc.Key);

            hc = (HeaderCard)((DictionaryEntry)c.Current).Value;
            c.MoveNext();
            Assertion.AssertEquals("CTYPE1_c", "CTYPE1", hc.Key);

            hc = (HeaderCard)((DictionaryEntry)c.Current).Value;
            c.MoveNext();
            Assertion.AssertEquals("CRVAL2_c", "CRVAL2", hc.Key);

            hc = (HeaderCard)((DictionaryEntry)c.Current).Value;
            c.MoveNext();
            Assertion.AssertEquals("CRPIX2_c", "CRPIX2", hc.Key);

            hc = (HeaderCard)((DictionaryEntry)c.Current).Value;
            c.MoveNext();
            Assertion.AssertEquals("INV2_c", "INV2", hc.Key);

            hc = (HeaderCard)((DictionaryEntry)c.Current).Value;
            c.MoveNext();
            Assertion.AssertEquals("SYM2_c", "SYM2", hc.Key);

            hc = (HeaderCard)((DictionaryEntry)c.Current).Value;
            c.MoveNext();
            Assertion.AssertEquals("CTYPE2_c", "CTYPE2", hc.Key);


            hdr.FindCard("CRPIX1");
            hdr.AddValue("INTVAL1", 1, "An integer value");
            hdr.AddValue("LOG1", true, "A true value");
            hdr.AddValue("LOGB1", false, "A false value");
            hdr.AddValue("FLT1", 1.34, "A float value");
            hdr.AddValue("FLT2", -1.234567890e-134, "A very long float");
            hdr.AddValue("COMMENT", null, "Comment after flt2");


            c.Key = "INTVAL1";

            hc = (HeaderCard)((DictionaryEntry)c.Current).Value;
            c.MoveNext();
            Assertion.AssertEquals("INTVAL1", "INTVAL1", hc.Key);

            hc = (HeaderCard)((DictionaryEntry)c.Current).Value;
            c.MoveNext();
            Assertion.AssertEquals("LOG1", "LOG1", hc.Key);

            hc = (HeaderCard)((DictionaryEntry)c.Current).Value;
            c.MoveNext();
            Assertion.AssertEquals("LOGB1", "LOGB1", hc.Key);

            hc = (HeaderCard)((DictionaryEntry)c.Current).Value;
            c.MoveNext();
            Assertion.AssertEquals("FLT1", "FLT1", hc.Key);

            hc = (HeaderCard)((DictionaryEntry)c.Current).Value;
            c.MoveNext();
            Assertion.AssertEquals("FLT2", "FLT2", hc.Key);

            c.MoveNext(); // Skip comment
            hc = (HeaderCard)((DictionaryEntry)c.Current).Value;
            c.MoveNext();
            Assertion.AssertEquals("CRPIX1x", "CRPIX1", hc.Key);

            Assertion.AssertEquals("FLT1", 1.34, hdr.GetDoubleValue("FLT1", 0));


            c.Key = "FLT1";
            c.Remove();
            Assertion.AssertEquals("FLT1", 0f, hdr.GetDoubleValue("FLT1", 0));


            c.Key = "LOGB1";
            hc = (HeaderCard)((DictionaryEntry)c.Current).Value;
            Assertion.AssertEquals("AftDel1", "LOGB1", hc.Key);
            c.MoveNext();

            hc = (HeaderCard)((DictionaryEntry)c.Current).Value;
            Assertion.AssertEquals("AftDel2", "FLT2", hc.Key);
            c.MoveNext();

            hc = (HeaderCard)((DictionaryEntry)c.Current).Value;
            Assertion.AssertEquals("AftDel3", "Comment after flt2", hc.Comment);
            c.MoveNext();

            f.Close();
        }

        [Test]
        public void TestBadHeader()
        {
            Fits f = new Fits("testdocs/ht1.fits");
            ImageHDU hdu = (ImageHDU)f.GetHDU(0);
            Header hdr = hdu.Header;
            Cursor c = hdr.GetCursor();

            c = hdr.GetCursor();
            c.MoveNext();
            c.MoveNext();
            c.Remove();
            bool thrown = false;
            try
            {
                hdr.Rewrite();
            }
            catch (Exception)
            {
                thrown = true;
            }

            Assertion.AssertEquals("BITPIX delete", true, thrown);
            f.Close();

        }

        [Test]
        public void TestRewrite()
        {

            // Should be rewriteable until we add enough cards to
            // start a new block.

            Fits f = new Fits("testdocs/ht1.fits");
            ImageHDU hdu = (ImageHDU)f.GetHDU(0);
            Header hdr = hdu.Header;
            Cursor c = hdr.GetCursor();
            c.MoveNext();

            int nc = hdr.NumberOfCards;
            int nb = (nc - 1) / 36;

            while (hdr.Rewriteable)
            {
                int nbx = (hdr.NumberOfCards - 1) / 36;
                Assertion.AssertEquals($"Rewrite:{nbx}", nb == nbx, hdr.Rewriteable);
                c.Add(new HeaderCard($"DUMMY{nbx}", null, null));
            }
            f.Close();
        }

        /// <summary>
        /// A header's stream for these tests. It may be read at its end a few times and then refuses: a reader that
        /// keeps asking for more after the end fails at once with this stream's own exception, where over a plain
        /// stream it would spin and the test would never end. The refusal has to be made HERE and not in the stream
        /// beneath: <see cref="BufferedDataStream"/> answers any failure of the stream it wraps with "0 bytes read".
        /// It can also hand its bytes over a few at a time, as a pipe does, and sit on a stream that cannot seek.
        /// </summary>
        private sealed class TestStream : BufferedDataStream
        {
            private readonly int _chunk;
            private int _left;
            private int _readsAtTheEnd;

            public TestStream(byte[] bytes, int chunk = int.MaxValue, bool seekable = true)
                : base(seekable ? new MemoryStream(bytes, false) : new NoSeek(bytes))
            {
                _chunk = chunk;
                _left = bytes.Length;
            }

            public override int Read(byte[] buf, int offset, int size)
            {
                // The stream beneath gives all it is asked for or nothing, so a short tail is asked for by its size.
                int take = Math.Min(Math.Min(size, _chunk), _left);
                int read = take > 0 ? base.Read(buf, offset, take) : 0;
                _left -= read;
                if (read == 0 && size > 0 && ++_readsAtTheEnd > 8)
                {
                    throw new InvalidOperationException("read at the end of the stream again and again");
                }
                return read;
            }
        }

        /// <summary>A file of any size that holds only its two ends: what is between them reads as zeros and takes no memory.</summary>
        private sealed class HoledStream : Stream
        {
            private readonly byte[] _start;
            private readonly byte[] _end;
            private readonly long _endAt;

            public HoledStream(byte[] start, long hole, byte[] end)
            {
                (_start, _end, _endAt) = (start, end, start.Length + hole);
            }

            public override bool CanRead => true;
            public override bool CanSeek => true;
            public override bool CanWrite => false;
            public override long Length => _endAt + _end.Length;
            public override long Position { get; set; }

            public override int Read(byte[] buffer, int offset, int count)
            {
                int read = (int)Math.Max(0, Math.Min(count, Length - Position));
                for (int i = 0; i < read; i++, Position++)
                {
                    buffer[offset + i] = Position < _start.Length ? _start[Position] : Position >= _endAt ? _end[Position - _endAt] : (byte)0;
                }
                return read;
            }

            public override long Seek(long offset, SeekOrigin origin)
                => Position = offset + (origin == SeekOrigin.Begin ? 0 : origin == SeekOrigin.Current ? Position : Length);

            public override void Flush() { }
            public override void SetLength(long value) => throw new NotSupportedException();
            public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        }

        /// <summary>Bytes that can only be read forward, and that refuse to be read at their end again and again.</summary>
        private sealed class NoSeek : Stream
        {
            private readonly MemoryStream _bytes;
            private int _readsAtTheEnd;

            public NoSeek(byte[] bytes)
            {
                _bytes = new MemoryStream(bytes, false);
            }

            public override bool CanRead => true;
            public override bool CanSeek => false;
            public override bool CanWrite => false;
            public override long Length => throw new NotSupportedException();
            public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

            public override int Read(byte[] buffer, int offset, int count)
            {
                int read = _bytes.Read(buffer, offset, count);
                if (read == 0 && count > 0 && ++_readsAtTheEnd > 8)
                {
                    throw new InvalidOperationException("read at the end of the stream again and again");
                }
                return read;
            }

            public override void Flush() { }
            public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
            public override void SetLength(long value) => throw new NotSupportedException();
            public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        }

        /// <summary><paramref name="bytes"/> of cards, the first three a header's own; with its END card and the
        /// padding of its last block when <paramref name="withEnd"/>, and <paramref name="padding"/> says how much of that.</summary>
        private static byte[] Cards(int bytes, bool withEnd, int padding = int.MaxValue, string first = "SIMPLE  =                    T")
        {
            var text = new System.Text.StringBuilder();
            text.Append(first.PadRight(80));
            text.Append("BITPIX  =                   16".PadRight(80));
            text.Append("NAXIS   =                    0".PadRight(80));
            for (int i = 0; text.Length < bytes; i++)
            {
                text.Append($"CARD{i,-4}=                    {i % 10}".PadRight(80));
            }
            text.Length = bytes;
            if (withEnd)
            {
                text.Append("END".PadRight(80));
                text.Append(' ', Math.Min(padding, (2880 - text.Length % 2880) % 2880));
            }
            return System.Text.Encoding.ASCII.GetBytes(text.ToString());
        }

        /// <summary>
        /// A header whose stream ends before its END card is a truncated file (tianwen#1529). It used to add the
        /// last card it had read again on every pass and never return. Cut after three cards, and at the end of a
        /// whole block, which is how a cache that held one block too few of a header cut it.
        /// </summary>
        [TestCase(240)]
        [TestCase(2880)]
        public void AHeaderThatEndsBeforeItsEndCardIsATruncatedFile(int bytes)
        {
            Assert.Throws<TruncatedFileException>(() => Header.ReadHeader(new TestStream(Cards(bytes, withEnd: false))));
        }

        /// <summary>
        /// Cut in the MIDDLE of a card. Over a stream that gives all it is asked for or nothing this is the case
        /// above (the ten bytes are lost and the read returns nothing), so the stream here hands over what it has:
        /// ten bytes of the fourth card arrive, and then the end.
        /// </summary>
        [Test]
        public void AHeaderCutInTheMiddleOfACardIsATruncatedFile()
        {
            Assert.Throws<TruncatedFileException>(() => Header.ReadHeader(new TestStream(Cards(250, withEnd: false), chunk: 80)));
        }

        /// <summary>The same cards with their END are a header, through the header's own read and through
        /// <see cref="Fits"/>; and a stream with no card at all is still the end of the file, not a truncated one.</summary>
        [Test]
        public void AHeaderWithItsEndCardIsReadAndAnEmptyStreamIsTheEndOfTheFile()
        {
            Header header = Header.ReadHeader(new TestStream(Cards(240, withEnd: true)));
            Assert.That(header, Is.Not.Null);
            Assert.That(header.GetIntValue("BITPIX"), Is.EqualTo(16));

            BasicHDU hdu = new Fits(new MemoryStream(Cards(240, withEnd: true), false)).ReadHDUHeaderOnly();
            Assert.That(hdu, Is.Not.Null);
            Assert.That(hdu.Header.GetIntValue("NAXIS"), Is.EqualTo(0));

            Assert.That(Header.ReadHeader(new TestStream(new byte[0])), Is.Null);
        }

        /// <summary>
        /// A stream that cannot seek is read through the padding of the header's last block. One that ended inside
        /// that padding was read for ever: the loop waited for a read to return -1, and the end of a stream is 0.
        /// </summary>
        [Test]
        public void AHeaderWhoseLastBlockIsCutShortOnAStreamThatCannotSeekIsATruncatedFile()
        {
            byte[] cut = Cards(240, withEnd: true, padding: 100);
            Assert.Throws<TruncatedFileException>(() => Header.ReadHeader(new TestStream(cut, seekable: false)));

            // The whole block is read to its end, and the next header starts where it should.
            byte[] whole = Cards(240, withEnd: true);
            byte[] two = new byte[whole.Length * 2];
            whole.CopyTo(two, 0);
            Cards(240, withEnd: true, first: "XTENSION= 'IMAGE   '").CopyTo(two, whole.Length);
            var stream = new TestStream(two, seekable: false);
            Assert.That(Header.ReadHeader(stream).GetIntValue("BITPIX"), Is.EqualTo(16));
            Assert.That(Header.ReadHeader(stream).GetStringValue("XTENSION"), Is.EqualTo("IMAGE"));
        }

        /// <summary>
        /// A header's cards are counted as cards, not as reads. A stream that hands a card over in pieces was
        /// counted once per piece, the padding was worked out for a header that long, and the header after it was
        /// looked for in the wrong place.
        /// </summary>
        [TestCase(true)]
        [TestCase(false)]
        public void AHeaderReadInPiecesLeavesTheStreamAtItsNextBlock(bool seekable)
        {
            byte[] whole = Cards(240, withEnd: true);
            byte[] two = new byte[whole.Length * 2];
            whole.CopyTo(two, 0);
            Cards(240, withEnd: true, first: "XTENSION= 'IMAGE   '").CopyTo(two, whole.Length);

            var stream = new TestStream(two, chunk: 50, seekable: seekable);
            Assert.That(Header.ReadHeader(stream).GetIntValue("BITPIX"), Is.EqualTo(16));
            Assert.That(Header.ReadHeader(stream).GetStringValue("XTENSION"), Is.EqualTo("IMAGE"));
        }

        /// <summary>
        /// A skip on a stream that cannot seek is made by reading, and ends at the end of the stream with how far
        /// it got. It waited for a read to return -1 and never returned.
        /// </summary>
        [Test]
        public void ASkipPastTheEndOfAStreamThatCannotSeekReturnsHowFarItGot()
        {
            var stream = new BufferedDataStream(new NoSeek(new byte[3000]));
            Assert.That(stream.Seek(2880), Is.EqualTo(2880));
            Assert.That(stream.Seek(2880), Is.EqualTo(120), "only 120 bytes were left");
            Assert.That(stream.Seek(2880), Is.EqualTo(0));
        }

        /// <summary>
        /// A gzipped file is read forward only, and a header-only read gets past its pixels to the next header all the same. It asked the
        /// stream for its position, which a GZipStream refuses, so no header of a .fits.gz could be read without its pixels (#15).
        /// </summary>
        [Test]
        public void TheHeadersOfAGzippedFileAreReadWithoutItsPixels()
        {
            var image = new short[30][];
            for (int y = 0; y < image.Length; y++)
            {
                image[y] = new short[70];
            }
            var written = new MemoryStream();
            var file = new Fits();
            file.AddHDU(Fits.MakeHDU(image));
            file.AddHDU(Fits.MakeHDU(new float[][] { new float[5], new float[5] }));
            file.Write(new BufferedDataStream(written));
            var gzipped = new MemoryStream();
            using (var gzip = new GZipStream(gzipped, CompressionLevel.Fastest, leaveOpen: true))
            {
                gzip.Write(written.ToArray(), 0, (int)written.Length);
            }
            Fits Open() => new Fits(new MemoryStream(gzipped.ToArray(), false), compressed: true);

            var fits = Open();
            Assert.That(fits.ReadHDUHeaderOnly()?.Axes, Is.EqualTo(new[] { 30, 70 }));
            Assert.That(fits.ReadHDUHeaderOnly()?.Axes, Is.EqualTo(new[] { 2, 5 }));
            Assert.That(fits.ReadHDUHeaderOnly(), Is.Null, "the end of the file");

            fits = Open();
            fits.SkipHDU();
            Assert.That(fits.ReadHDUHeaderOnly()?.Axes, Is.EqualTo(new[] { 2, 5 }), "a part skipped whole");
        }

        /// <summary>An image of 2 GB or more has more bytes than an int counts: its size came out wrong, or negative, and a skip with it.</summary>
        [Test]
        public void TheDataOfAnImageOverTwoGigabytesIsCountedWhole()
        {
            var written = new MemoryStream();
            var writer = new FitsWriter(written);
            writer.WriteHeader(FitsWriter.ImageHeader(-32, 40_000, 30_000));
            written.Position = 0;

            var header = Header.ReadHeader(new BufferedDataStream(written));

            // 4.8 GB, filled up to a whole block of 2,880 bytes.
            Assert.That(header.DataSize, Is.EqualTo(4_800_000_960L));
            Assert.That(writer.DataBytesExpected, Is.EqualTo(4_800_000_000L), "the writer expects the whole size, not an int's wrap");
        }

        /// <summary>The header after 4.8 GB of data is found, by a header-only read and by a skip of the whole part before it.</summary>
        [Test]
        public void TheHeaderAfterAnImageOverTwoGigabytesIsFound()
        {
            var first = new MemoryStream();
            new FitsWriter(first).WriteHeader(FitsWriter.ImageHeader(-32, 40_000, 30_000));
            // The second part as a file of two small ones holds it: after one block of header and one of data.
            var written = new MemoryStream();
            var file = new Fits();
            file.AddHDU(Fits.MakeHDU(new short[][] { new short[3] }));
            file.AddHDU(Fits.MakeHDU(new float[][] { new float[5], new float[5] }));
            file.Write(new BufferedDataStream(written));
            var second = written.ToArray()[(2 * 2880)..];
            Fits Open() => new Fits(new HoledStream(first.ToArray(), 4_800_000_960L, second), compressed: false);

            var fits = Open();
            Assert.That(fits.ReadHDUHeaderOnly()?.Axes, Is.EqualTo(new[] { 30_000, 40_000 }));
            Assert.That(fits.ReadHDUHeaderOnly()?.Axes, Is.EqualTo(new[] { 2, 5 }));

            fits = Open();
            fits.SkipHDU();
            Assert.That(fits.ReadHDUHeaderOnly()?.Axes, Is.EqualTo(new[] { 2, 5 }), "a part skipped whole");
        }

        /// <summary>
        /// An image of 2 GB or more read whole: its data counts all its bytes, and the read goes on past them to the part after it.
        /// The pixels' own count was an int, so the skip over them wrapped and the next part was looked for inside the image (#17).
        /// </summary>
        [Test]
        public void TheImageOverTwoGigabytesIsReadAndThePartAfterItIsFound()
        {
            var fits = new Fits(new HoledStream(HeaderOfABigImage(), 4_800_000_960L, TheSmallPartAfterIt()), compressed: false);

            var big = fits.ReadHDU();
            Assert.That(big?.Axes, Is.EqualTo(new[] { 30_000, 40_000 }));
            Assert.That(big?.Data.Size, Is.EqualTo(4_800_000_960L), "the data's size, filled up to a whole block");
            Assert.That(fits.ReadHDU()?.Axes, Is.EqualTo(new[] { 2, 5 }), "the part after it");
        }

        private static byte[] HeaderOfABigImage()
        {
            var first = new MemoryStream();
            new FitsWriter(first).WriteHeader(FitsWriter.ImageHeader(-32, 40_000, 30_000));
            return first.ToArray();
        }

        /// <summary>A file of two small parts, less its first block of header and its first of data: the 2 x 5 part alone.</summary>
        private static byte[] TheSmallPartAfterIt()
        {
            var written = new MemoryStream();
            var file = new Fits();
            file.AddHDU(Fits.MakeHDU(new short[][] { new short[3] }));
            file.AddHDU(Fits.MakeHDU(new float[][] { new float[5], new float[5] }));
            file.Write(new BufferedDataStream(written));
            return written.ToArray()[(2 * 2880)..];
        }

        /// <summary>
        /// A little junk after the last HDU is let pass, as some writers leave it, in a gzipped file as in a plain one. The
        /// tolerance asked the stream how much was left, which a gzipped stream cannot say, so the read threw
        /// <see cref="NotSupportedException"/> there instead (#17).
        /// </summary>
        [TestCase(false)]
        [TestCase(true)]
        public void JunkAfterTheLastHduIsLetPassInAGzippedFileAsInAPlainOne(bool gzipped)
        {
            byte[] whole = Cards(240, withEnd: true);
            byte[] file = new byte[whole.Length + 100];
            whole.CopyTo(file, 0);
            for (int i = whole.Length; i < file.Length; i++)
            {
                file[i] = (byte)'x';
            }
            var bytes = new MemoryStream();
            if (gzipped)
            {
                using var zip = new System.IO.Compression.GZipStream(bytes, System.IO.Compression.CompressionLevel.Fastest, leaveOpen: true);
                zip.Write(file, 0, file.Length);
            }
            else
            {
                bytes.Write(file, 0, file.Length);
            }

            var fits = new Fits(new MemoryStream(bytes.ToArray(), false), compressed: gzipped);
            fits.Read();
            Assert.That(fits.NumberOfHDUs, Is.EqualTo(1));
        }

        /// <summary>
        /// 64 KB or more of junk after the last HDU is no little junk: the read throws <see cref="FitsException"/>, in a gzipped
        /// file too, where the stream cannot say how much is left and is read on, at most that far.
        /// </summary>
        [Test]
        public void MoreThan64KbOfJunkAfterTheLastHduInAGzippedFileThrows()
        {
            byte[] whole = Cards(240, withEnd: true);
            byte[] file = new byte[whole.Length + 70_000];
            whole.CopyTo(file, 0);
            Array.Fill(file, (byte)'x', whole.Length, 70_000);
            var bytes = new MemoryStream();
            using (var zip = new GZipStream(bytes, CompressionLevel.Fastest, leaveOpen: true))
            {
                zip.Write(file, 0, file.Length);
            }

            var fits = new Fits(new MemoryStream(bytes.ToArray(), false), compressed: true);
            Assert.Throws<FitsException>(() => fits.Read());
        }

        /// <summary>An undefined extension of 2 GB or more is measured in a long, and its header allocates no bytes for it.</summary>
        [Test]
        public void AnUndefinedExtensionOverTwoGigabytesIsMeasuredInALong()
        {
            var header = new Header();
            header.Xtension = "UNKNOWN";
            header.Bitpix = 8;
            header.Naxes = 1;
            header.AddValue("NAXIS1", 3_000_000_000L, null);
            header.AddValue("PCOUNT", 0, null);
            header.AddValue("GCOUNT", 1, null);

            Assert.That(new UndefinedData(header).TrueSize, Is.EqualTo(3_000_000_000L));
        }

        /// <summary>
        /// The pixels of the last row of an image of 4.8 GB are fetched from the right place by the tiler: the offset of a tile past
        /// 2 GB is a long (with the int offset back, the tile reads from the wrapped offset and comes out as zeros).
        /// The other half, <c>DataArray</c> of such an image, is read whole in pieces: the pieces are tested below on small
        /// arrays, and on a real channel of 2.2 GB by an explicit test, as a default run cannot allocate one.
        /// </summary>
        [Test]
        public void TheLastRowOfAnImageOverTwoGigabytesIsFetchedByTheTiler()
        {
            float[] row = new float[40_000];
            for (int k = 0; k < row.Length; k++)
            {
                row[k] = k + 0.5f;
            }
            using var rowBytes = new MemoryStream();
            using (var o = new BufferedDataStream(rowBytes))
            {
                o.Write(row);
                o.Flush();
            }
            // The last row, the 960 bytes that fill the data up to a block, then the part after it.
            byte[] end = rowBytes.ToArray().Concat(new byte[960]).Concat(TheSmallPartAfterIt()).ToArray();
            var fits = new Fits(new HoledStream(HeaderOfABigImage(), 4_800_000_000L - 160_000L, end), compressed: false);

            var hdu = (ImageHDU)fits.ReadHDU();
            var tile = (float[])hdu.Tiler.GetTile(new[] { 29_999, 0 }, new[] { 1, 40_000 });

            Assert.That(tile, Is.EqualTo(row));
        }

        /// <summary>
        /// A whole array goes in pieces of <see cref="BufferedDataStream.PieceBytes"/>, so one channel of 2 GB or more is read and
        /// written (FITS.Lib#17: its byte count wrapped, then 7.2 refused it). Here a small piece makes a small array go in many
        /// pieces: the file is the same, byte for byte, as one written in a single piece, and it reads back the same, for every
        /// pixel type, an array of one, two and three axes, a piece that does not divide the array, and a read that goes past the
        /// stream's buffer (more than 128 KB).
        /// </summary>
        [TestCase(typeof(byte), new[] { 37, 101 })]
        [TestCase(typeof(sbyte), new[] { 37, 101 })]
        [TestCase(typeof(short), new[] { 37, 101 })]
        [TestCase(typeof(int), new[] { 37, 101 })]
        [TestCase(typeof(long), new[] { 37, 101 })]
        [TestCase(typeof(float), new[] { 37, 101 })]
        [TestCase(typeof(double), new[] { 37, 101 })]
        [TestCase(typeof(float), new[] { 3737 })]
        [TestCase(typeof(short), new[] { 3, 37, 101 })]
        [TestCase(typeof(double), new[] { 200, 300 })]
        public void AWholeArrayGoesInPiecesAndComesBackTheSame(Type elementType, int[] dims)
        {
            Array written = ArrayFuncs.NewRectangularInstance(elementType, dims);
            FillWithKnownBytes(written, new Random(dims.Sum()));

            byte[] inOnePiece = WriteWhole(written, pieceBytes: null);
            byte[] inPieces = WriteWhole(written, pieceBytes: 64);
            Assert.That(inPieces, Is.EqualTo(inOnePiece), "the pieces change nothing in the file");

            Array read = ArrayFuncs.NewRectangularInstance(elementType, dims);
            var input = new BufferedDataStream(new MemoryStream(inPieces, false)) { PieceBytes = 64 };
            input.ReadArray(read);
            Assert.That(BytesOf(read), Is.EqualTo(BytesOf(written)));
        }

        /// <summary>
        /// A one-axis array of pixels longer than a piece is read in pieces too, as a two-axis one is: the one-axis read counted
        /// its bytes in an int, so one of 2 GB or more was read as nothing. That read lets a cut stream pass in silence, the read
        /// in pieces says so, which is how this test tells which of the two read the array.
        /// </summary>
        [Test]
        public void AOneAxisArrayLongerThanAPieceIsReadInPiecesAndACutStreamSaysSo()
        {
            byte[] half = WriteWhole(new float[50], pieceBytes: null);
            var input = new BufferedDataStream(new MemoryStream(half, false)) { PieceBytes = 64 };

            Assert.Throws<EndOfStreamException>(() => input.ReadArray(new float[100]));
        }

        /// <summary>A piece is a positive multiple of 8 bytes, so no element is split between two pieces.</summary>
        [TestCase(0)]
        [TestCase(-8)]
        [TestCase(12)]
        public void APieceThatWouldSplitAnElementIsRefused(int pieceBytes)
        {
            var stream = new BufferedDataStream(new MemoryStream());
            Assert.Throws<ArgumentOutOfRangeException>(() => stream.PieceBytes = pieceBytes);
        }

        /// <summary>
        /// A real channel of 2.2 GB, 33,000 x 33,334 shorts, goes through the public path: Fits.Write of an ImageHDU into a file,
        /// then Fits.ReadHDU and DataArray, and the pixels are checked. The case of FITS.Lib#17 itself, which a default run cannot
        /// hold (it needs about 4.5 GB of memory, two arrays, and 2.2 GB of disk), so it runs when asked for.
        /// </summary>
        [Test]
        [Explicit("Needs 4.5 GB of free memory and 2.2 GB of disk.")]
        [Category("Heavy")]
        public void AChannelOfMoreThanTwoGigabytesIsWrittenAndReadBackWholeByFits()
        {
            const int Rows = 33_000, Columns = 33_334;
            var channel = new short[Rows, Columns];
            for (int y = 0; y < Rows; y++)
            {
                for (int x = 0; x < Columns; x++)
                {
                    channel[y, x] = (short)(y * 31 + x);
                }
            }
            string file = Path.Combine(Path.GetTempPath(), $"fitslib-2gb-{Guid.NewGuid():N}.fits");
            try
            {
                using (var output = new FileStream(file, FileMode.CreateNew, FileAccess.Write))
                {
                    var fits = new Fits();
                    fits.AddHDU(FitsFactory.HDUFactory(channel));
                    fits.Write(output);
                }
                Assert.That(new FileInfo(file).Length % 2880, Is.EqualTo(0), "a whole number of FITS blocks");
                Assert.That(new FileInfo(file).Length, Is.GreaterThan(2L * Rows * Columns), "the header and the padding are there");

                channel = null;
                using var input = new Fits(file, FileAccess.Read);
                var hdu = (ImageHDU)input.ReadHDU();
                var read = (short[,])hdu.Data.DataArray;
                for (int y = 0; y < Rows; y++)
                {
                    for (int x = 0; x < Columns; x++)
                    {
                        if (read[y, x] != (short)(y * 31 + x))
                        {
                            Assert.Fail($"pixel ({y}, {x}) read back as {read[y, x]}, not {(short)(y * 31 + x)}");
                        }
                    }
                }
            }
            finally
            {
                File.Delete(file);
            }
        }

        /// <summary>
        /// An ImageData made from an array of 2 GB or more sizes it in a long: with an int the size wrapped (to a negative
        /// number, or to exactly 0 for 4 GiB, so nothing was written) and the padding after the write threw. The cube
        /// repeats ONE small channel, so the test allocates under 5 MB, not 2 GB.
        /// </summary>
        [TestCase(3000, 1000, 200, 2_400_000_000L)]
        [TestCase(1024, 1024, 1024, 4_294_967_296L)]
        public void AnImageDataOfMoreThanTwoGigabytesIsSizedInALong(int channels, int rows, int columns, long expectedBytes)
        {
            var cube = new Array[channels];
            Array.Fill(cube, new float[rows, columns]);

            Assert.That(ArrayFuncs.ComputeLSize(cube), Is.EqualTo(expectedBytes));
            Assert.Throws<OverflowException>(() => ArrayFuncs.ComputeSize(cube), "an int cannot hold it, and says so");
            var data = new ImageData(cube);
            Assert.That(data.TrueSize, Is.EqualTo(expectedBytes));
            Assert.That(data.Size % 2880, Is.EqualTo(0), "a whole number of FITS blocks");
            Assert.That(data.Size - data.TrueSize, Is.InRange(0L, 2879L));
        }

        /// <summary>A rectangular array of more than int.MaxValue elements is counted without Array.Length throwing.</summary>
        [Test]
        [Explicit("Allocates a 2.15 GB array.")]
        [Category("Heavy")]
        public void ARectangularArrayOfMoreThanIntMaxElementsIsSized()
        {
            var array = new byte[46_341, 46_341]; // 2,147,488,281 bytes
            Assert.That(ArrayFuncs.ComputeLSize(array), Is.EqualTo(46_341L * 46_341L));
        }

        /// <summary>
        /// The public path: a 2.4 GB cube (3,000 references to one 800 KB channel) goes through Fits.Write into a stream that
        /// discards and counts its bytes: header, all the pixels and the padding arrive, a multiple of 2880. It writes 2.4 GB
        /// from memory, so it runs when asked for.
        /// </summary>
        [Test]
        [Explicit("Writes 2.4 GB through a discarding stream.")]
        [Category("Heavy")]
        public void ACubeOfMoreThanTwoGigabytesIsWrittenByFitsWithItsPadding()
        {
            var cube = new Array[3000];
            Array.Fill(cube, new float[1000, 200]);
            var fits = new Fits();
            fits.AddHDU(FitsFactory.HDUFactory(cube));
            var counter = new CountingStream();
            fits.Write(counter);
            Assert.That(counter.Count, Is.GreaterThan(2_400_000_000L));
            Assert.That(counter.Count % 2880, Is.EqualTo(0));
        }

        /// <summary>Fits.Write to a stream that cannot read (a pipe, a write-only file) must not throw from the BinaryReader.</summary>
        [Test]
        public void FitsWriteToAStreamThatCannotReadWorks()
        {
            var image = new float[10, 10];
            for (int y = 0; y < 10; y++)
            {
                for (int x = 0; x < 10; x++)
                {
                    image[y, x] = y * 10 + x;
                }
            }
            var fits = new Fits();
            fits.AddHDU(FitsFactory.HDUFactory(image));
            var sink = new MemoryStream();
            fits.Write(new WriteOnlyStream(sink));
            Assert.That(sink.Length % 2880, Is.EqualTo(0));

            sink.Position = 0;
            using var input = new Fits(sink);
            var hdu = (ImageHDU)input.ReadHDU();
            Assert.That((float[,])hdu.Data.DataArray, Is.EqualTo(image));
        }

        /// <summary>A stream that writes to another and cannot read, as a pipe or a file opened FileAccess.Write.</summary>
        private sealed class WriteOnlyStream(Stream inner) : Stream
        {
            public override bool CanRead => false;
            public override bool CanSeek => false;
            public override bool CanWrite => true;
            public override long Length => inner.Length;
            public override long Position { get => inner.Position; set => throw new NotSupportedException(); }
            public override void Flush() => inner.Flush();
            public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
            public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
            public override void SetLength(long value) => throw new NotSupportedException();
            public override void Write(byte[] buffer, int offset, int count) => inner.Write(buffer, offset, count);
            // Closing the wrapper must not close the sink the test reads back.
            protected override void Dispose(bool disposing) { }
        }

        /// <summary>An HDU of more than 2 GB reports its size without wrapping.</summary>
        [Test]
        public void AnHduOfMoreThanTwoGigabytesReportsItsSizeInALong()
        {
            var cube = new Array[3000];
            Array.Fill(cube, new float[1000, 200]);
            var hdu = FitsFactory.HDUFactory(cube);
            Assert.That(hdu.Size, Is.GreaterThan(2_400_000_000L));
        }

        private sealed class CountingStream : Stream
        {
            public long Count { get; private set; }
            public override bool CanRead => false;
            public override bool CanSeek => false;
            public override bool CanWrite => true;
            public override long Length => Count;
            public override long Position { get => Count; set => throw new NotSupportedException(); }
            public override void Flush() { }
            public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
            public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
            public override void SetLength(long value) => throw new NotSupportedException();
            public override void Write(byte[] buffer, int offset, int count) => Count += count;
        }

        private static byte[] WriteWhole(Array array, int? pieceBytes)
        {
            var bytes = new MemoryStream();
            var output = new BufferedDataStream(bytes);
            if (pieceBytes is { } piece)
            {
                output.PieceBytes = piece;
            }
            output.WriteArray(array);
            output.Flush();
            return bytes.ToArray();
        }

        /// <summary>The array's own bytes, in the machine's order, for a comparison that a NaN cannot fool (an array of
        /// arrays, as a three-axis image is, gives its arrays' bytes one after the other).</summary>
        private static byte[] BytesOf(Array array)
        {
            if (!array.GetType().GetElementType().IsPrimitive)
            {
                return array.Cast<Array>().SelectMany(BytesOf).ToArray();
            }
            var bytes = new byte[array.LongLength * BufferedDataStream.ElementSizeOf(array.GetType().GetElementType())];
            System.Runtime.InteropServices.MemoryMarshal.CreateSpan(
                ref System.Runtime.InteropServices.MemoryMarshal.GetArrayDataReference(array), bytes.Length).CopyTo(bytes);
            return bytes;
        }

        private static void FillWithKnownBytes(Array array, Random random)
        {
            if (!array.GetType().GetElementType().IsPrimitive)
            {
                foreach (Array inner in array)
                {
                    FillWithKnownBytes(inner, random);
                }
                return;
            }
            var bytes = new byte[array.LongLength * BufferedDataStream.ElementSizeOf(array.GetType().GetElementType())];
            random.NextBytes(bytes);
            bytes.CopyTo(System.Runtime.InteropServices.MemoryMarshal.CreateSpan(
                ref System.Runtime.InteropServices.MemoryMarshal.GetArrayDataReference(array), bytes.Length));
        }

        /// <summary>
        /// What <see cref="Fits.Read"/> does with a file whose LAST header is cut: it throws, as the Java original
        /// does and as a cut data block does, and does not pass it off as junk after the last HDU (that tolerance is
        /// for bytes that are no header at all). The HDUs before the cut have been read and stay reachable.
        /// </summary>
        [Test]
        public void AFileWhoseLastHeaderIsCutThrowsFromReadAndKeepsTheHdusBeforeIt()
        {
            byte[] whole = Cards(240, withEnd: true);
            byte[] cut = Cards(240, withEnd: false, first: "XTENSION= 'IMAGE   '");
            byte[] file = new byte[whole.Length + cut.Length];
            whole.CopyTo(file, 0);
            cut.CopyTo(file, whole.Length);

            var fits = new Fits(new MemoryStream(file, false));
            Assert.Throws<TruncatedFileException>(() => fits.Read());
            Assert.That(fits.NumberOfHDUs, Is.EqualTo(1));
            Assert.That(fits.GetHDU(0).Header.GetIntValue("BITPIX"), Is.EqualTo(16));
        }

    }
}
