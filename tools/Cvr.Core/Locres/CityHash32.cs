namespace Cvr.Core.Locres;

/// <summary>
/// The CityHash64 hash of a UTF-16 name, folded to 32 bits the way Unreal's
/// optimized localization resource folds it. Version 3 locres files keep this
/// value beside each namespace name and key, so a wrong value can be refused.
/// </summary>
public static class CityHash32
{
    private const ulong K0 = 0xc3a5c85c97cb3127UL;
    private const ulong K1 = 0xb492b66fbe98f273UL;
    private const ulong K2 = 0x9ae16a3b2f90404fUL;
    private const ulong Mul = 0x9ddfea08eb382d69UL;

    private static ulong Rotate(ulong value, int shift) => shift == 0 ? value : (value >> shift) | (value << (64 - shift));

    private static ulong ShiftMix(ulong value) => value ^ (value >> 47);

    private static ulong Swap(ulong value) =>
        ((value >> 56) & 0x00000000000000ffUL) |
        ((value >> 40) & 0x000000000000ff00UL) |
        ((value >> 24) & 0x0000000000ff0000UL) |
        ((value >> 8) & 0x00000000ff000000UL) |
        ((value << 8) & 0x000000ff00000000UL) |
        ((value << 24) & 0x0000ff0000000000UL) |
        ((value << 40) & 0x00ff000000000000UL) |
        ((value << 56) & 0xff00000000000000UL);

    private static ulong Fetch64(ReadOnlySpan<byte> data, int offset) => BitConverter.ToUInt64(data.Slice(offset, 8));

    private static ulong Fetch32(ReadOnlySpan<byte> data, int offset) => BitConverter.ToUInt32(data.Slice(offset, 4));

    private static ulong HashLen16(ulong u, ulong v) => HashLen16(u, v, Mul);

    private static ulong HashLen16(ulong u, ulong v, ulong mul)
    {
        ulong a = (u ^ v) * mul;
        a ^= a >> 47;
        ulong b = (v ^ a) * mul;
        b ^= b >> 47;
        b *= mul;

        return b;
    }

    private static ulong HashLen0To16(ReadOnlySpan<byte> data)
    {
        int length = data.Length;

        if (length >= 8)
        {
            ulong mul = K2 + (ulong)length * 2;
            ulong a = Fetch64(data, 0) + K2;
            ulong b = Fetch64(data, length - 8);
            ulong c = Rotate(b, 37) * mul + a;
            ulong d = (Rotate(a, 25) + b) * mul;

            return HashLen16(c, d, mul);
        }

        if (length >= 4)
        {
            ulong mul = K2 + (ulong)length * 2;
            ulong a = Fetch32(data, 0);

            return HashLen16((ulong)length + (a << 3), Fetch32(data, length - 4), mul);
        }

        if (length > 0)
        {
            ulong a = data[0];
            ulong b = data[length >> 1];
            ulong c = data[length - 1];
            ulong y = a + (b << 8);
            ulong z = (ulong)length + (c << 2);

            return ShiftMix((y * K2) ^ (z * K0)) * K2;
        }

        return K2;
    }

    private static ulong HashLen17To32(ReadOnlySpan<byte> data)
    {
        int length = data.Length;
        ulong mul = K2 + (ulong)length * 2;
        ulong a = Fetch64(data, 0) * K1;
        ulong b = Fetch64(data, 8);
        ulong c = Fetch64(data, length - 8) * mul;
        ulong d = Fetch64(data, length - 16) * K2;

        return HashLen16(Rotate(a + b, 43) + Rotate(c, 30) + d, a + Rotate(b + K2, 18) + c, mul);
    }

    private static ulong HashLen33To64(ReadOnlySpan<byte> data)
    {
        int length = data.Length;
        ulong mul = K2 + (ulong)length * 2;
        ulong a = Fetch64(data, 0) * K2;
        ulong b = Fetch64(data, 8);
        ulong c = Fetch64(data, length - 24);
        ulong d = Fetch64(data, length - 32);
        ulong e = Fetch64(data, 16) * K2;
        ulong f = Fetch64(data, 24) * 9;
        ulong g = Fetch64(data, length - 8);
        ulong h = Fetch64(data, length - 16) * mul;
        ulong u = Rotate(a + g, 43) + (Rotate(b, 30) + c) * 9;
        ulong v = ((a + g) ^ d) + f + 1;
        ulong w = Swap((u + v) * mul) + h;
        ulong x = Rotate(e + f, 42) + c;
        ulong y = (Swap((v + w) * mul) + g) * mul;
        ulong z = e + f + c;
        a = Swap((x + z) * mul + y) + b;
        b = ShiftMix((z + a) * mul + d + h) * mul;

        return b + x;
    }

    private static (ulong A, ulong B) Weak(ulong w, ulong x, ulong y, ulong z, ulong a, ulong b)
    {
        a += w;
        b = Rotate(b + a + z, 21);
        ulong c = a;
        a += x;
        a += y;
        b += Rotate(a, 44);

        return (a + z, b + c);
    }

    private static (ulong A, ulong B) Weak(ReadOnlySpan<byte> data, int offset, ulong a, ulong b) =>
        Weak(Fetch64(data, offset), Fetch64(data, offset + 8), Fetch64(data, offset + 16), Fetch64(data, offset + 24), a, b);

    /// <summary>The 64-bit hash of a name, over its UTF-16 bytes.</summary>
    public static ulong Hash64(string name)
    {
        ArgumentNullException.ThrowIfNull(name);

        byte[] bytes = System.Text.Encoding.Unicode.GetBytes(name);
        ReadOnlySpan<byte> data = bytes;
        int length = data.Length;

        if (length <= 32) return length <= 16 ? HashLen0To16(data) : HashLen17To32(data);

        if (length <= 64) return HashLen33To64(data);

        ulong x = Fetch64(data, length - 40);
        ulong y = Fetch64(data, length - 16) + Fetch64(data, length - 56);
        ulong z = HashLen16(Fetch64(data, length - 48) + (ulong)length, Fetch64(data, length - 24));
        (ulong v0, ulong v1) = Weak(data, length - 64, (ulong)length, z);
        (ulong w0, ulong w1) = Weak(data, length - 32, y + K1, x);
        x = x * K1 + Fetch64(data, 0);

        int chunk = (length - 1) & ~63;
        int offset = 0;

        while (chunk != 0)
        {
            x = Rotate(x + y + v0 + Fetch64(data, offset + 8), 37) * K1;
            y = Rotate(y + v1 + Fetch64(data, offset + 48), 42) * K1;
            x ^= w1;
            y += v0 + Fetch64(data, offset + 40);
            z = Rotate(z + w0, 33) * K1;
            (v0, v1) = Weak(data, offset, v1 * K1, x + w0);
            (w0, w1) = Weak(data, offset + 32, z + w1, y + Fetch64(data, offset + 16));
            (z, x) = (x, z);
            offset += 64;
            chunk -= 64;
        }

        return HashLen16(HashLen16(v0, w0) + ShiftMix(y) * K1 + z, HashLen16(v1, w1) + x);
    }

    /// <summary>The value a version 3 locres file keeps beside a name.</summary>
    public static uint Fold(string name)
    {
        if (string.IsNullOrEmpty(name)) return 0;

        ulong hash = Hash64(name);

        return (uint)((hash & 0xffffffff) + (((hash >> 32) & 0xffffffff) * 23));
    }
}
