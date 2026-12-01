namespace MiHomeWin.Protocol.Crypto;

/// <summary>
/// Pure managed RC4 keystream cipher matching the Xiaomi Cloud ENCRYPT-RC4 implementation
/// (including keystream burn / drop of 1024 bytes).
/// </summary>
public sealed class Rc4Cipher
{
    private readonly byte[] _s = new byte[256];
    private int _i;
    private int _j;

    public Rc4Cipher(ReadOnlySpan<byte> key)
    {
        if (key.IsEmpty)
        {
            throw new ArgumentException("RC4 key must not be empty.", nameof(key));
        }

        for (var i = 0; i < 256; i++)
        {
            _s[i] = (byte)i;
        }

        var j = 0;
        for (var i = 0; i < 256; i++)
        {
            j = (j + _s[i] + key[i % key.Length]) & 0xff;
            (_s[i], _s[j]) = (_s[j], _s[i]);
        }
    }

    /// <summary>
    /// Discard <paramref name="count"/> bytes of keystream (Xiaomi Cloud discards 1024 bytes).
    /// </summary>
    public void Drop(int count)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        for (var k = 0; k < count; k++)
        {
            _i = (_i + 1) & 0xff;
            _j = (_j + _s[_i]) & 0xff;
            (_s[_i], _s[_j]) = (_s[_j], _s[_i]);
        }
    }

    /// <summary>
    /// XOR <paramref name="data"/> in place with the RC4 keystream.
    /// </summary>
    public void TransformInPlace(Span<byte> data)
    {
        for (var n = 0; n < data.Length; n++)
        {
            _i = (_i + 1) & 0xff;
            _j = (_j + _s[_i]) & 0xff;
            (_s[_i], _s[_j]) = (_s[_j], _s[_i]);
            data[n] ^= _s[(_s[_i] + _s[_j]) & 0xff];
        }
    }

    /// <summary>
    /// Return a new buffer containing <paramref name="data"/> XORed with the RC4 keystream.
    /// </summary>
    public byte[] Transform(ReadOnlySpan<byte> data)
    {
        var output = data.ToArray();
        TransformInPlace(output);
        return output;
    }
}
