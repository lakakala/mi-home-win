using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using MiHomeWin.Protocol.Cloud;
using MiHomeWin.Protocol.Crypto;
using Xunit;

namespace MiHomeWin.Protocol.Tests;

/// <summary>
/// Byte-for-byte cross-validation against miio-cpp/tests/cloud_vectors.json (generated from micloud).
/// </summary>
public sealed class CryptoAndSigningVectorTests
{
    private const string VectorSsecurity = "c3NlY3VyaXR5LXJlZmVyZW5jZS12YWx1ZS0wMTIzNDU2Nzg5YWJjZGVm";
    private const string VectorNonce = "kSIzRFVmd4gBsFUV";
    private const string VectorSignedNonce = "SQa2oTq4kpjAr7baSVqwEFpoLmdbjbPs+cepemCHejw=";

    [Fact]
    public void Sha1AndSha256AndBase64_MatchOfficialVectors()
    {
        Assert.Equal(
            "a9993e364706816aba3e25717850c26c9cd0d89d",
            Convert.ToHexString(SHA1.HashData("abc"u8)).ToLowerInvariant());

        Assert.Equal(
            "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad",
            Convert.ToHexString(SHA256.HashData("abc"u8)).ToLowerInvariant());

        Assert.Equal(
            "e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855",
            Convert.ToHexString(SHA256.HashData(ReadOnlySpan<byte>.Empty)).ToLowerInvariant());

        var helloBytes = Convert.FromHexString("48656c6c6f2c206d69696f21");
        Assert.Equal("SGVsbG8sIG1paW8h", Convert.ToBase64String(helloBytes));
        Assert.Equal(helloBytes, Convert.FromBase64String("SGVsbG8sIG1paW8h"));
    }

    [Fact]
    public void Rc4Cipher_MatchesRfc6229Drop1536Vector_AndRoundTrips()
    {
        var key = Convert.FromHexString("0102030405060708090a0b0c0d0e0f101112131415161718191a1b1c1d1e1f20");
        var rc4 = new Rc4Cipher(key);
        rc4.Drop(1536);

        var zeros = new byte[64];
        rc4.TransformInPlace(zeros);

        Assert.Equal(
            "3e34135c79db010200767651cf2630735f81980cb7138e377c0bc405858042c3ca4c330ab41b62bfb19184335996c29d3cdb2841437668767308641bb5df9454",
            Convert.ToHexString(zeros).ToLowerInvariant());

        var enc = new Rc4Cipher("secret-key"u8);
        var dec = new Rc4Cipher("secret-key"u8);
        var plain = "hello-mi-home"u8.ToArray();
        var cipher = enc.Transform(plain);
        var recovered = dec.Transform(cipher);
        Assert.Equal(plain, recovered);
    }

    [Fact]
    public void CloudSigner_SignedNonce_MatchesMicLoudVector()
    {
        Assert.Equal(VectorSignedNonce, CloudSigner.ComputeSignedNonce(VectorSsecurity, VectorNonce));

        var rawNonce = Convert.FromBase64String(VectorNonce);
        Assert.Equal(12, rawNonce.Length);
        var minutes = BinaryPrimitives.ReadUInt32BigEndian(rawNonce.AsSpan(8, 4));
        Assert.Equal(0x01b05515u, minutes);
    }

    [Fact]
    public void CloudSigner_FullEncryptRc4Pipeline_MatchesMicLoudVectorByteForByte()
    {
        const string url = "https://api.io.mi.com/app/miotspec/prop/set";
        var plainParams = new Dictionary<string, string>
        {
            ["data"] = """{"did":"123456789","siid":2,"piid":1,"value":true}""",
            ["key2"] = "value2"
        };

        var rc4Hash = CloudSigner.ComputeEncSignature(url, "POST", VectorSignedNonce, plainParams);
        Assert.Equal("VT2gcbTysRAp7XbV8nwVWZwBLqg=", rc4Hash);

        var enc = CloudSigner.SignAndEncryptRequest(url, "POST", VectorSsecurity, VectorNonce, plainParams);

        Assert.Equal(6, enc.Count);
        Assert.Equal("wLcaowKrqvoFNiEmsLs6pgDcsWoKQ/HAEP1YC83Ue9EgQ7TWAwY/A6jePU03DRUumYc=", enc["data"]);
        Assert.Equal("zfQSvwO7", enc["key2"]);
        Assert.Equal("7cFMrQXrxKFHVlNistVvyAGQ6h4ucO/mfrYNGg==", enc["rc4_hash__"]);
        Assert.Equal("jihn+8sJTjYZM3qRMflwYIBP+E0=", enc["signature"]);
        Assert.Equal(VectorSsecurity, enc["ssecurity"]);
        Assert.Equal(VectorNonce, enc["_nonce"]);

        // Response decryption round-trip vector
        var cipherBytes = Convert.FromBase64String(
            "wLcaowKrqvoFNiEmsLs6pgDcsWoKQ/HAEP1YC83Ue9EgQ7TWAwY/A6jePU03DRUumYc=");
        var decrypted = CloudSigner.Rc4Decrypt(VectorSignedNonce, cipherBytes);
        Assert.Equal(
            """{"did":"123456789","siid":2,"piid":1,"value":true}""",
            Encoding.UTF8.GetString(decrypted));
    }

    [Fact]
    public void CloudSigner_GenerateNonce_EncodesEightRandomBytesAndBigEndianUnixMinutes()
    {
        var fixedTime = DateTimeOffset.FromUnixTimeSeconds(1_700_000_040);
        var nonce = CloudSigner.GenerateNonce(fixedTime);
        var raw = Convert.FromBase64String(nonce);

        Assert.Equal(12, raw.Length);
        var minutes = BinaryPrimitives.ReadUInt32BigEndian(raw.AsSpan(8, 4));
        Assert.Equal((uint)(1_700_000_040 / 60), minutes);
    }

    [Fact]
    public void CloudSigner_ExtractSignPath_AndUrlEncode_MatchMiioCpp()
    {
        Assert.Equal("/miotspec/prop/set", CloudSigner.ExtractSignPath("https://api.io.mi.com/app/miotspec/prop/set"));
        Assert.Equal("/home/device_list", CloudSigner.ExtractSignPath("https://de.api.io.mi.com/app/home/device_list?foo=1"));
        Assert.Equal("/", CloudSigner.ExtractSignPath("https://api.io.mi.com/app"));
        Assert.Equal("a%20b%26c%3Dd", CloudSigner.UrlEncode("a b&c=d"));
    }

    [Fact]
    public void QrLoginResultParser_HandlesStringAndNumericUserIdAndRejectsErrors()
    {
        using (var ok = JsonDocument.Parse(
            """{"code":0,"userId":"123456","passToken":"PT","cUserId":"c123","ssecurity":"c3NlY3VyaXR5","location":"https://sts.api.io.mi.com/sts?x=1"}"""))
        {
            var creds = MiQrLoginSession.ParseQrLoginResult(ok.RootElement);
            Assert.NotNull(creds);
            Assert.Equal("123456", creds!.UserId);
            Assert.Equal("c3NlY3VyaXR5", creds.Ssecurity);
            Assert.Equal("c123", creds.CUserId);
            Assert.Equal("PT", creds.PassToken);
        }

        using (var numericUid = JsonDocument.Parse(
            """{"code":0,"userId":987654,"ssecurity":"c3NlY3VyaXR5"}"""))
        {
            var creds = MiQrLoginSession.ParseQrLoginResult(numericUid.RootElement);
            Assert.NotNull(creds);
            Assert.Equal("987654", creds!.UserId);
        }

        using (var expired = JsonDocument.Parse("""{"code":80101,"desc":"expired"}"""))
        {
            Assert.Null(MiQrLoginSession.ParseQrLoginResult(expired.RootElement));
        }

        using (var incomplete = JsonDocument.Parse("""{"code":0,"userId":"123"}"""))
        {
            Assert.Null(MiQrLoginSession.ParseQrLoginResult(incomplete.RootElement));
        }
    }

    [Fact]
    public void CloudRegion_MapsHostCorrectly()
    {
        Assert.Equal("api.io.mi.com", MiCloudRegion.GetApiHost("cn"));
        Assert.Equal("api.io.mi.com", MiCloudRegion.GetApiHost("CN"));
        Assert.Equal("api.io.mi.com", MiCloudRegion.GetApiHost(""));
        Assert.Equal("de.api.io.mi.com", MiCloudRegion.GetApiHost("DE"));
        Assert.Equal("sg.api.io.mi.com", MiCloudRegion.GetApiHost("sg"));
    }
}
