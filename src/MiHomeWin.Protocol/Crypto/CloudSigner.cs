using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace MiHomeWin.Protocol.Crypto;

/// <summary>
/// Xiaomi Cloud (api.io.mi.com) ENCRYPT-RC4 signing and encryption primitives,
/// wire-compatible with com.xiaomi.smarthome and miio-cpp.
/// </summary>
public static class CloudSigner
{
    /// <summary>
    /// Number of RC4 keystream bytes discarded before encrypting/decrypting (app g7c constant).
    /// </summary>
    public const int Rc4DropBytes = 1024;

    /// <summary>
    /// Generates base64(8 random bytes || uint32 big-endian unix minutes).
    /// </summary>
    public static string GenerateNonce(DateTimeOffset? utcNow = null)
    {
        Span<byte> random8 = stackalloc byte[8];
        RandomNumberGenerator.Fill(random8);
        var unixSeconds = (utcNow ?? DateTimeOffset.UtcNow).ToUnixTimeSeconds();
        var minutes = unchecked((uint)(unixSeconds / 60));
        return GenerateNonce(random8, minutes);
    }

    internal static string GenerateNonce(ReadOnlySpan<byte> random8, uint unixMinutes)
    {
        if (random8.Length != 8)
        {
            throw new ArgumentException("Nonce random prefix must be exactly 8 bytes.", nameof(random8));
        }

        Span<byte> nonce = stackalloc byte[12];
        random8.CopyTo(nonce[..8]);
        BinaryPrimitives.WriteUInt32BigEndian(nonce[8..12], unixMinutes);
        return Convert.ToBase64String(nonce);
    }

    /// <summary>
    /// Computes base64(SHA256(base64_decode(ssecurity) || base64_decode(nonce))).
    /// </summary>
    public static string ComputeSignedNonce(string ssecurityBase64, string nonceBase64)
    {
        var sec = Convert.FromBase64String(ssecurityBase64);
        var nonce = Convert.FromBase64String(nonceBase64);
        var combined = new byte[sec.Length + nonce.Length];
        Buffer.BlockCopy(sec, 0, combined, 0, sec.Length);
        Buffer.BlockCopy(nonce, 0, combined, sec.Length, nonce.Length);
        var digest = SHA256.HashData(combined);
        return Convert.ToBase64String(digest);
    }

    /// <summary>
    /// Extracts the URL path and strips the leading "/app" prefix, matching ys2.OooO0O0 / micloud.
    /// </summary>
    public static string ExtractSignPath(string url)
    {
        var path = url;
        var schemeIdx = path.IndexOf("//", StringComparison.Ordinal);
        if (schemeIdx >= 0)
        {
            path = path[(schemeIdx + 2)..];
            var slashIdx = path.IndexOf('/');
            path = slashIdx < 0 ? "/" : path[slashIdx..];
        }

        var queryIdx = path.IndexOf('?');
        if (queryIdx >= 0)
        {
            path = path[..queryIdx];
        }

        if (path.StartsWith("/app/", StringComparison.Ordinal))
        {
            path = path[4..];
        }
        else if (path == "/app")
        {
            path = "/";
        }

        return path;
    }

    /// <summary>
    /// Computes base64(SHA1(UPPER(method) &amp; sign_path &amp; k=v... (Ordinal sorted) &amp; signed_nonce)).
    /// Used for both "rc4_hash__" (over plaintext params) and final "signature" (over encrypted params).
    /// </summary>
    public static string ComputeEncSignature(
        string url,
        string method,
        string signedNonceBase64,
        IReadOnlyDictionary<string, string> parameters)
    {
        var sb = new StringBuilder(128);
        sb.Append(method.ToUpperInvariant());
        sb.Append('&');
        sb.Append(ExtractSignPath(url));

        if (parameters is SortedDictionary<string, string> sorted &&
            ReferenceEquals(sorted.Comparer, StringComparer.Ordinal))
        {
            foreach (var (key, value) in sorted)
            {
                sb.Append('&').Append(key).Append('=').Append(value);
            }
        }
        else
        {
            foreach (var (key, value) in parameters.OrderBy(kv => kv.Key, StringComparer.Ordinal))
            {
                sb.Append('&').Append(key).Append('=').Append(value);
            }
        }

        sb.Append('&');
        sb.Append(signedNonceBase64);

        var hash = SHA1.HashData(Encoding.UTF8.GetBytes(sb.ToString()));
        return Convert.ToBase64String(hash);
    }

    /// <summary>
    /// Encrypts a UTF-8 parameter value with RC4(base64_decode(signedNonce), drop 1024) and returns Base64.
    /// </summary>
    public static string Rc4EncryptParam(string signedNonceBase64, string value)
    {
        var key = Convert.FromBase64String(signedNonceBase64);
        var rc4 = new Rc4Cipher(key);
        rc4.Drop(Rc4DropBytes);
        var bytes = Encoding.UTF8.GetBytes(value);
        rc4.TransformInPlace(bytes);
        return Convert.ToBase64String(bytes);
    }

    /// <summary>
    /// Decrypts raw cipher bytes with RC4(base64_decode(signedNonce), drop 1024).
    /// </summary>
    public static byte[] Rc4Decrypt(string signedNonceBase64, ReadOnlySpan<byte> cipherBytes)
    {
        var key = Convert.FromBase64String(signedNonceBase64);
        var rc4 = new Rc4Cipher(key);
        rc4.Drop(Rc4DropBytes);
        return rc4.Transform(cipherBytes);
    }

    /// <summary>
    /// Builds the full ENCRYPT-RC4 form dictionary: encrypted params, encrypted rc4_hash__,
    /// final signature, raw ssecurity, and _nonce.
    /// </summary>
    public static SortedDictionary<string, string> SignAndEncryptRequest(
        string url,
        string method,
        string ssecurityBase64,
        string nonceBase64,
        IReadOnlyDictionary<string, string>? plainParameters)
    {
        var signedNonce = ComputeSignedNonce(ssecurityBase64, nonceBase64);
        var plain = new SortedDictionary<string, string>(StringComparer.Ordinal);
        if (plainParameters is not null)
        {
            foreach (var (k, v) in plainParameters)
            {
                plain[k] = v;
            }
        }

        var encrypted = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (var (k, v) in plain)
        {
            encrypted[k] = Rc4EncryptParam(signedNonce, v);
        }

        var plainSignature = ComputeEncSignature(url, method, signedNonce, plain);
        encrypted["rc4_hash__"] = Rc4EncryptParam(signedNonce, plainSignature);
        encrypted["signature"] = ComputeEncSignature(url, method, signedNonce, encrypted);
        encrypted["ssecurity"] = ssecurityBase64;
        encrypted["_nonce"] = nonceBase64;
        return encrypted;
    }

    /// <summary>
    /// Encodes form parameters using RFC 3986 percent-encoding (identical to miio-cpp http.cpp url_encode).
    /// </summary>
    public static string EncodeFormBody(IReadOnlyDictionary<string, string> parameters)
    {
        var sb = new StringBuilder(256);
        var first = true;
        foreach (var (key, value) in parameters)
        {
            if (!first) sb.Append('&');
            first = false;
            sb.Append(UrlEncode(key)).Append('=').Append(UrlEncode(value));
        }
        return sb.ToString();
    }

    /// <summary>
    /// RFC 3986 percent-encoding (unreserved: A-Z a-z 0-9 - _ . ~; uppercase hex).
    /// </summary>
    public static string UrlEncode(string value)
    {
        const string Hex = "0123456789ABCDEF";
        var utf8 = Encoding.UTF8.GetBytes(value);
        var sb = new StringBuilder(utf8.Length * 2);
        foreach (var b in utf8)
        {
            if ((b >= 'a' && b <= 'z') ||
                (b >= 'A' && b <= 'Z') ||
                (b >= '0' && b <= '9') ||
                b == '-' || b == '_' || b == '.' || b == '~')
            {
                sb.Append((char)b);
            }
            else
            {
                sb.Append('%');
                sb.Append(Hex[b >> 4]);
                sb.Append(Hex[b & 0x0f]);
            }
        }
        return sb.ToString();
    }
}
