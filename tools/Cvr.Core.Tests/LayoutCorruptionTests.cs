using System.Buffers.Binary;
using System.Text;
using Cvr.Core.Formats;
using Xunit;

namespace Cvr.Core.Tests;

public class LayoutCorruptionTests
{
    private static byte[] Header() => Encoding.ASCII.GetBytes("CVRMAP");

    private static byte[] Record(string name, int x, int z, bool save)
    {
        var bytes = new List<byte> { (byte)name.Length };
        bytes.AddRange(Encoding.ASCII.GetBytes(name));

        Span<byte> field = stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(field, x);
        bytes.AddRange(field.ToArray());
        BinaryPrimitives.WriteInt32BigEndian(field, z);
        bytes.AddRange(field.ToArray());

        bytes.Add(save ? (byte)1 : (byte)0);
        return bytes.ToArray();
    }

    private static byte[] Join(params byte[][] parts) => parts.SelectMany(part => part).ToArray();

    [Fact]
    public void An_empty_file_is_rejected()
    {
        LayoutFormatException error = Assert.Throws<LayoutFormatException>(() => CvrLayoutReader.Read(Array.Empty<byte>(), "empty.cvr"));

        Assert.Equal(0, error.Offset);
        Assert.Contains("0 bytes", error.Message, StringComparison.Ordinal);
        Assert.Contains("CVRMAP", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_header_that_is_too_short_is_rejected()
    {
        LayoutFormatException error = Assert.Throws<LayoutFormatException>(() => CvrLayoutReader.Read(Encoding.ASCII.GetBytes("CVR"), "short.cvr"));

        Assert.Equal(0, error.Offset);
        Assert.Contains("3 bytes", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_wrong_header_is_rejected()
    {
        LayoutFormatException error = Assert.Throws<LayoutFormatException>(() => CvrLayoutReader.Read(Encoding.ASCII.GetBytes("NOTMAP"), "wrong.cvr"));

        Assert.Equal(0, error.Offset);
        Assert.Contains("NOTMAP", error.Message, StringComparison.Ordinal);
        Assert.Contains("CVRMAP", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_cut_name_is_rejected()
    {
        byte[] bytes = Join(Header(), new byte[] { 10 }, Encoding.ASCII.GetBytes("DAC"));

        LayoutFormatException error = Assert.Throws<LayoutFormatException>(() => CvrLayoutReader.Read(bytes, "cut-name.cvr"));

        Assert.Equal(Header().Length, error.Offset);
        Assert.Contains("cut short", error.Message, StringComparison.Ordinal);
        Assert.Contains("needs 20 bytes", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Cut_coordinates_are_rejected()
    {
        byte[] bytes = Join(Header(), new byte[] { 3 }, Encoding.ASCII.GetBytes("DAC"), new byte[] { 0, 0 });

        LayoutFormatException error = Assert.Throws<LayoutFormatException>(() => CvrLayoutReader.Read(bytes, "cut-coordinates.cvr"));

        Assert.Equal(Header().Length, error.Offset);
        Assert.Contains("cut short", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_name_length_that_claims_more_than_the_file_holds_is_rejected()
    {
        byte[] bytes = Join(Header(), new byte[] { 200 }, new byte[] { 0, 0, 0, 0 });

        LayoutFormatException error = Assert.Throws<LayoutFormatException>(() => CvrLayoutReader.Read(bytes, "absurd.cvr"));

        Assert.Equal(Header().Length, error.Offset);
        Assert.Contains("needs 210 bytes", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Trailing_garbage_is_rejected_at_the_record_it_starts()
    {
        byte[] record = Record("DAC_000", 1, 2, false);
        byte[] bytes = Join(Header(), record, new byte[] { 0 });

        LayoutFormatException error = Assert.Throws<LayoutFormatException>(() => CvrLayoutReader.Read(bytes, "trailing.cvr"));

        Assert.Equal(Header().Length + record.Length, error.Offset);
        Assert.Contains("cut short", error.Message, StringComparison.Ordinal);
        Assert.Contains("only 1 are left", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_non_ascii_name_byte_is_rejected_at_that_byte()
    {
        byte[] bytes = Join(
            Header(),
            new byte[] { 3, (byte)'D', (byte)'A', 0xE9 },
            new byte[8],
            new byte[] { 0 });

        LayoutFormatException error = Assert.Throws<LayoutFormatException>(() => CvrLayoutReader.Read(bytes, "high-byte.cvr"));

        Assert.Equal(Header().Length + 3, error.Offset);
        Assert.Contains("ASCII", error.Message, StringComparison.Ordinal);
    }
}
