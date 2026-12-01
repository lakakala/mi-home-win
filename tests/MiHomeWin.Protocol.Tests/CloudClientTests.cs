using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json.Nodes;
using MiHomeWin.Protocol.Cloud;
using MiHomeWin.Protocol.Crypto;
using Xunit;

namespace MiHomeWin.Protocol.Tests;

public sealed class CloudClientTests
{
    private const string TestSsecurity = "c3NlY3VyaXR5LXJlZmVyZW5jZS12YWx1ZS0wMTIzNDU2Nzg5YWJjZGVm";

    private static MiCloudCredentials CreateCreds(string country = "cn") => new()
    {
        UserId = "10002000",
        Ssecurity = TestSsecurity,
        ServiceToken = "svc_tok_abc123",
        Country = country
    };

    private sealed class StubHttpHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> responder)
        : HttpMessageHandler
    {
        public List<HttpRequestMessage> Requests { get; } = [];
        public List<string> RequestBodies { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(request);
            var body = request.Content is not null
                ? await request.Content.ReadAsStringAsync(cancellationToken)
                : string.Empty;
            RequestBodies.Add(body);
            return await responder(request, cancellationToken);
        }
    }

    private static Dictionary<string, string> ParseForm(string body)
    {
        var map = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var pair in body.Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var idx = pair.IndexOf('=');
            if (idx <= 0) continue;
            var k = Uri.UnescapeDataString(pair[..idx]);
            var v = Uri.UnescapeDataString(pair[(idx + 1)..]);
            map[k] = v;
        }
        return map;
    }

    private static HttpResponseMessage BuildEncryptedCloudResponse(
        string requestFormBody,
        string responseJson,
        bool gzip = false)
    {
        var form = ParseForm(requestFormBody);
        var nonce = form["_nonce"];
        var ssecurity = form["ssecurity"];
        var signedNonce = CloudSigner.ComputeSignedNonce(ssecurity, nonce);

        var payloadBytes = Encoding.UTF8.GetBytes(responseJson);
        if (gzip)
        {
            using var ms = new MemoryStream();
            using (var gz = new GZipStream(ms, CompressionLevel.Fastest, leaveOpen: true))
            {
                gz.Write(payloadBytes, 0, payloadBytes.Length);
            }
            payloadBytes = ms.ToArray();
        }

        var rc4 = new Rc4Cipher(Convert.FromBase64String(signedNonce));
        rc4.Drop(CloudSigner.Rc4DropBytes);
        var encrypted = rc4.Transform(payloadBytes);
        var b64 = Convert.ToBase64String(encrypted);

        var resp = new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new ByteArrayContent(Encoding.ASCII.GetBytes(b64))
        };
        if (gzip)
        {
            resp.Headers.TryAddWithoutValidation("MIOT-CONTENT-ENCODING", "GZIP");
        }
        return resp;
    }

    private static readonly byte[] SamplePngBytes =
    [
        0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A,
        0x00, 0x00, 0x00, 0x0D, 0x49, 0x48, 0x44, 0x52
    ];

    [Fact]
    public async Task QrLoginSession_CompletesThreeStepFlowIncludingRedirectCookieCapture()
    {
        var handler = new StubHttpHandler((req, _) =>
        {
            var url = req.RequestUri!.ToString();
            if (url.Contains("/longPolling/loginUrl", StringComparison.Ordinal))
            {
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(
                        """&&&START&&&{"code":0,"qr":"https://account.xiaomi.com/pass/qr/login?ticket=lp_1&_qrsize=0&_hasLogo=false","lp":"https://c3.lp.account.xiaomi.com/lp/s?k=lp_1","loginUrl":"https://c3.account.xiaomi.com/longPolling/login?ticket=lp_1","timeout":300}""")
                });
            }

            if (url.Contains("/pass/qr/login", StringComparison.Ordinal))
            {
                var imgResp = new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new ByteArrayContent(SamplePngBytes)
                };
                imgResp.Content.Headers.ContentType = new MediaTypeHeaderValue("image/png") { CharSet = "UTF-8" };
                return Task.FromResult(imgResp);
            }

            if (url.Contains("/lp/s?k=lp_1", StringComparison.Ordinal))
            {
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(
                        """&&&START&&&{"code":0,"userId":"88889999","ssecurity":"c3NlY3VyaXR5","cUserId":"c888","passToken":"PT_XYZ","location":"https://sts.api.io.mi.com/sts?d=1"}""")
                });
            }

            if (url.Contains("sts.api.io.mi.com/sts", StringComparison.Ordinal))
            {
                var redirect = new HttpResponseMessage(HttpStatusCode.Found);
                redirect.Headers.Location = new Uri("https://sts.api.io.mi.com/done");
                redirect.Headers.TryAddWithoutValidation("Set-Cookie", "serviceToken=REAL_SVC_TOKEN_999; Path=/; HttpOnly");
                return Task.FromResult(redirect);
            }

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("ok")
            });
        });

        using var session = await MiQrLoginSession.BeginAsync("sg", handler);
        Assert.Equal("https://account.xiaomi.com/pass/qr/login?ticket=lp_1&_qrsize=0&_hasLogo=false", session.QrImageUrl);
        Assert.Equal("https://c3.account.xiaomi.com/longPolling/login?ticket=lp_1", session.LoginUrl);

        var qrImage = await session.DownloadQrImageAsync();
        Assert.Equal(SamplePngBytes, qrImage);

        var status = await session.PollAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(QrLoginStatus.Confirmed, status);
        Assert.Equal("88889999", session.Credentials.UserId);
        Assert.Equal("REAL_SVC_TOKEN_999", session.Credentials.ServiceToken);
        Assert.Equal("sg", session.Credentials.Country);
        Assert.True(session.Credentials.IsValid);
    }

    [Fact]
    public async Task QrLoginSession_DownloadQrImageAsync_FollowsRedirectsAndReturnsPngBytes()
    {
        var handler = new StubHttpHandler((req, _) =>
        {
            var url = req.RequestUri!.ToString();
            if (url.Contains("/longPolling/loginUrl", StringComparison.Ordinal))
            {
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(
                        """&&&START&&&{"code":0,"qr":"https://account.xiaomi.com/pass/qr/login?ticket=lp_redir","lp":"https://c3.lp.account.xiaomi.com/lp/s?k=lp_redir","loginUrl":"https://c3.account.xiaomi.com/login","timeout":300}""")
                });
            }

            if (url.Contains("ticket=lp_redir", StringComparison.Ordinal))
            {
                var redirect = new HttpResponseMessage(HttpStatusCode.Found);
                redirect.Headers.Location = new Uri("https://cdn.account.xiaomi.com/qr/lp_redir.png");
                return Task.FromResult(redirect);
            }

            if (url.Contains("/qr/lp_redir.png", StringComparison.Ordinal))
            {
                var imgResp = new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new ByteArrayContent(SamplePngBytes)
                };
                imgResp.Content.Headers.ContentType = new MediaTypeHeaderValue("image/png");
                return Task.FromResult(imgResp);
            }

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
        });

        using var session = await MiQrLoginSession.BeginAsync("cn", handler);
        var bytes = await session.DownloadQrImageAsync();
        Assert.Equal(SamplePngBytes, bytes);
    }

    [Fact]
    public async Task QrLoginSession_DownloadQrImageAsync_AcceptsOctetStreamWithValidPngMagic()
    {
        var handler = new StubHttpHandler((req, _) =>
        {
            var url = req.RequestUri!.ToString();
            if (url.Contains("/longPolling/loginUrl", StringComparison.Ordinal))
            {
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(
                        """&&&START&&&{"code":0,"qr":"https://account.xiaomi.com/pass/qr/login?ticket=lp_bin","lp":"https://c3.lp.account.xiaomi.com/lp/s?k=lp_bin","loginUrl":"https://c3.account.xiaomi.com/login","timeout":300}""")
                });
            }

            var imgResp = new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new ByteArrayContent(SamplePngBytes)
            };
            imgResp.Content.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
            return Task.FromResult(imgResp);
        });

        using var session = await MiQrLoginSession.BeginAsync("cn", handler);
        var bytes = await session.DownloadQrImageAsync();
        Assert.Equal(SamplePngBytes, bytes);
    }

    [Fact]
    public async Task QrLoginSession_DownloadQrImageAsync_ThrowsOnHttpErrorOrNonImageBody()
    {
        var call = 0;
        var handler = new StubHttpHandler((req, _) =>
        {
            var url = req.RequestUri!.ToString();
            if (url.Contains("/longPolling/loginUrl", StringComparison.Ordinal))
            {
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(
                        """&&&START&&&{"code":0,"qr":"https://account.xiaomi.com/pass/qr/login?ticket=lp_bad","lp":"https://c3.lp.account.xiaomi.com/lp/s?k=lp_bad","loginUrl":"https://c3.account.xiaomi.com/login","timeout":300}""")
                });
            }

            call++;
            if (call == 1)
            {
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.InternalServerError));
            }

            if (call == 2)
            {
                var htmlResp = new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent("<html><body>error</body></html>", Encoding.UTF8, "text/html")
                };
                return Task.FromResult(htmlResp);
            }

            var emptyImg = new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new ByteArrayContent([])
            };
            emptyImg.Content.Headers.ContentType = new MediaTypeHeaderValue("image/png");
            return Task.FromResult(emptyImg);
        });

        using var session = await MiQrLoginSession.BeginAsync("cn", handler);
        await Assert.ThrowsAsync<MiHomeException>(() => session.DownloadQrImageAsync());
        await Assert.ThrowsAsync<MiHomeException>(() => session.DownloadQrImageAsync());
        await Assert.ThrowsAsync<MiHomeException>(() => session.DownloadQrImageAsync());
    }

    [Fact]
    public async Task QrLoginSession_ReturnsCancelledWhenTokenCancelled()
    {
        var handler = new StubHttpHandler(async (req, ct) =>
        {
            if (req.RequestUri!.ToString().Contains("/longPolling/loginUrl", StringComparison.Ordinal))
            {
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(
                        """&&&START&&&{"code":0,"qr":"https://qr","lp":"https://lp/wait","loginUrl":"https://login","timeout":300}""")
                };
            }

            await Task.Delay(TimeSpan.FromSeconds(30), ct);
            return new HttpResponseMessage(HttpStatusCode.OK);
        });

        using var session = await MiQrLoginSession.BeginAsync("cn", handler);
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(40));
        var status = await session.PollAsync(TimeSpan.FromSeconds(10), cts.Token);
        Assert.Equal(QrLoginStatus.Cancelled, status);
    }

    [Fact]
    public async Task CloudClient_SignsEncryptsRequests_AndDecryptsPlainAndGzipResponses()
    {
        var callCount = 0;
        var handler = new StubHttpHandler(async (req, ct) =>
        {
            callCount++;
            Assert.Equal("ENCRYPT-RC4", req.Headers.GetValues("MIOT-ENCRYPT-ALGORITHM").Single());
            Assert.Equal("PROTOCAL-HTTP2", req.Headers.GetValues("x-xiaomi-protocal-flag-cli").Single());
            var cookie = req.Headers.GetValues("Cookie").Single();
            Assert.Contains("userId=10002000", cookie);
            Assert.Contains("serviceToken=svc_tok_abc123", cookie);

            var rawBody = await req.Content!.ReadAsStringAsync(ct);
            var form = ParseForm(rawBody);
            var signedNonce = CloudSigner.ComputeSignedNonce(form["ssecurity"], form["_nonce"]);

            // Decrypt client-sent data param to prove wire-level encryption correctness
            var decryptedData = Encoding.UTF8.GetString(
                CloudSigner.Rc4Decrypt(signedNonce, Convert.FromBase64String(form["data"])));
            Assert.Contains("12345", decryptedData);

            // Second call returns GZIP-compressed encrypted response
            return BuildEncryptedCloudResponse(
                rawBody,
                """{"code":0,"result":[{"did":"12345","siid":2,"piid":1,"code":0,"value":true}]}""",
                gzip: callCount == 2);
        });

        using var client = MiCloudClient.FromCredentials(CreateCreds(), handler);

        using var doc1 = await client.GetPropertiesRawAsync("12345", [new SpecProperty(2, 1)]);
        Assert.Equal(0, doc1.RootElement.GetProperty("code").GetInt32());
        Assert.True(doc1.RootElement.GetProperty("result")[0].GetProperty("value").GetBoolean());

        using var doc2 = await client.GetPropertiesRawAsync("12345", [new SpecProperty(2, 1)]);
        Assert.True(doc2.RootElement.GetProperty("result")[0].GetProperty("value").GetBoolean());
    }

    [Fact]
    public async Task CloudClient_GetDevicesAsync_HandlesAutoPagination()
    {
        var page = 0;
        var handler = new StubHttpHandler(async (req, ct) =>
        {
            var body = await req.Content!.ReadAsStringAsync(ct);
            page++;
            if (page == 1)
            {
                return BuildEncryptedCloudResponse(body, """
                {
                  "code": 0,
                  "result": {
                    "has_more": true,
                    "next_start_did": "did_1",
                    "list": [
                      {"did":"did_1","model":"yeelink.light.ceiling1","name":"客厅吸顶灯","isOnline":true,"spec_type":"urn:miot-spec-v2:device:light:0000A001:yeelink-ceil1:1"}
                    ]
                  }
                }
                """);
            }

            return BuildEncryptedCloudResponse(body, """
            {
              "code": 0,
              "result": {
                "has_more": false,
                "list": [
                  {"did":"did_2","model":"chuangmi.plug.m3","name":"书房插座","isOnline":false}
                ]
              }
            }
            """);
        });

        using var client = MiCloudClient.FromCredentials(CreateCreds(), handler);
        var devices = await client.GetDevicesAsync();

        Assert.Equal(2, page);
        Assert.Equal(2, devices.Count);
        Assert.Equal("客厅吸顶灯", devices[0].Name);
        Assert.True(devices[0].IsOnline);
        Assert.Equal("did_2", devices[1].Did);
        Assert.False(devices[1].IsOnline);
    }

    [Fact]
    public async Task CloudClient_GetPropertiesBatchAsync_ChunksRequestsOver20Items()
    {
        var requestCount = 0;
        var handler = new StubHttpHandler(async (req, ct) =>
        {
            requestCount++;
            var body = await req.Content!.ReadAsStringAsync(ct);
            return BuildEncryptedCloudResponse(body, """{"code":0,"result":[{"did":"d1","siid":2,"piid":1,"code":0,"value":1}]}""");
        });

        using var client = MiCloudClient.FromCredentials(CreateCreds(), handler);
        var items = Enumerable.Range(1, 25)
            .Select(i => new SpecPropertyReadItem($"d{i}", 2, 1))
            .ToList();

        var results = await client.GetPropertiesBatchAsync(items);
        Assert.Equal(2, requestCount);
        Assert.Equal(2, results.Count);
    }

    [Fact]
    public async Task CloudClient_ThrowsAuthExceptionOnHttp403()
    {
        var handler = new StubHttpHandler((_, _) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.Forbidden)));

        using var client = MiCloudClient.FromCredentials(CreateCreds(), handler);
        await Assert.ThrowsAsync<MiHomeAuthException>(() =>
            client.DeviceRpcAsync("12345", "miIO.info", new JsonArray()));
    }
}
