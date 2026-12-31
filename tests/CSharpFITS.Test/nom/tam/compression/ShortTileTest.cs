using System;
using System.IO;
using System.Linq;
using System.Text;
using NUnit.Framework;

namespace nom.tam.fits.compression;

/// <summary>A <c>NOCOMPRESS</c> tile that holds fewer bytes than its pixels take is refused.</summary>
[TestFixture]
public class ShortTileTest
{
    private const int Pixels = 8;

    [Test]
    public void AShortTileIsRefused([Values(8, 16, 32, 64, -32, -64)] int bitpix)
    {
        var size = Math.Abs(bitpix) / 8;

        Assert.That(() => Read(bitpix, Pixels * size), Throws.Nothing);
        Assert.That(() => Read(bitpix, (Pixels - 3) * size),
            Throws.InstanceOf<FitsException>().With.Message.Contains($"has {(Pixels - 3) * size} bytes, expected {Pixels * size}"));
    }

    /// <summary>Reads an image of one tile, made in memory, whose tile holds <paramref name="bytes"/> bytes.</summary>
    private static object Read(int bitpix, int bytes)
    {
        var file = new MemoryStream();
        Write(file, Header("SIMPLE  = T", "BITPIX  = 8", "NAXIS   = 0", "EXTEND  = T"), ' ');
        Write(file, Header("XTENSION= 'BINTABLE'", "BITPIX  = 8", "NAXIS   = 2", "NAXIS1  = 8", "NAXIS2  = 1", $"PCOUNT  = {bytes}", "GCOUNT  = 1",
            "TFIELDS = 1", "TTYPE1  = 'COMPRESSED_DATA'", $"TFORM1  = '1PB({bytes})'", "ZIMAGE  = T", "ZCMPTYPE= 'NOCOMPRESS'", $"ZBITPIX = {bitpix}",
            "ZNAXIS  = 1", $"ZNAXIS1 = {Pixels}", $"ZTILE1  = {Pixels}"), ' ');

        // The row says how many bytes its tile has and where in the heap they start, which is right after it.
        var data = new byte[8 + bytes];
        data[3] = (byte)bytes;
        Write(file, data, '\0');

        file.Position = 0;
        var fits = new Fits(file);
        fits.ReadHDU();
        return ((ImageHDU)fits.ReadHDU()).Data.DataArray;
    }

    private static byte[] Header(params string[] cards) =>
        Encoding.ASCII.GetBytes(string.Concat(cards.Append("END").Select(card => card.PadRight(80))));

    private static void Write(Stream file, byte[] block, char fill)
    {
        file.Write(block);
        file.Write(Enumerable.Repeat((byte)fill, (2880 - block.Length % 2880) % 2880).ToArray());
    }
}
