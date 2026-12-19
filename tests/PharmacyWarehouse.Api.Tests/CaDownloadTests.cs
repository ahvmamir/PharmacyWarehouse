using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using PharmacyWarehouse.Api.Operations;
using PharmacyWarehouse.Domain.Contracts;

namespace PharmacyWarehouse.Api.Tests;

// دانلود گواهی CA برای گوشی‌ها (بخش ۱۳ spec). گواهی ساختگی همین‌جا ساخته می‌شود.
public class CaDownloadTests : ApiTestBase, IDisposable
{
    private readonly string _certPath = Path.Combine(Path.GetTempPath(), $"pharmacywarehouse-test-ca-{Guid.NewGuid():N}.cer");
    private readonly X509Certificate2 _cert;

    public CaDownloadTests()
    {
        using var key = RSA.Create(2048);
        var request = new CertificateRequest("CN=TEST CA", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, false, 0, true));
        _cert = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddYears(1));
        File.WriteAllBytes(_certPath, _cert.Export(X509ContentType.Cert));
    }

    public override Task InitializeAsync() => Start(_certPath, httpPort: 80);

    private Task Start(string? certPath, int httpPort) => InitializeWithAsync(builder =>
    {
        builder.UseSetting("CaDownload:CertificatePath", certPath ?? "");
        builder.UseSetting("CaDownload:HttpPort", httpPort.ToString());
    });

    private async Task Restart(string? certPath, int httpPort)
    {
        await App.DisposeAsync();
        await Start(certPath, httpPort);
    }

    public void Dispose()
    {
        _cert.Dispose();
        File.Delete(_certPath);
    }

    [Fact]
    public async Task Certificate_file_is_served_without_login()
    {
        var response = await App.NewClient().GetAsync(ApiRoutes.CaFile);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/x-x509-ca-cert", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal(_cert.RawData, await response.Content.ReadAsByteArrayAsync());
    }

    [Fact]
    public async Task Help_page_is_served_without_login_and_shows_fingerprint()
    {
        var response = await App.NewClient().GetAsync(ApiRoutes.CaPage);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/html", response.Content.Headers.ContentType?.MediaType);
        var html = await response.Content.ReadAsStringAsync();
        Assert.Contains(ApiRoutes.CaFile, html);
        Assert.Contains(CaDownload.Fingerprint(_cert), html);
    }

    [Fact]
    public async Task Info_requires_login()
    {
        var response = await App.NewClient().GetAsync(ApiRoutes.CaInfo);
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Info_gives_http_url_qr_and_fingerprint()
    {
        await App.AddStaffAsync("staff-ca");
        var client = await LoggedInAsync("staff-ca", TestApp.StaffPassword);

        var info = await client.GetFromJsonAsync<CaInfoResponse>(ApiRoutes.CaInfo);

        Assert.NotNull(info);
        Assert.True(info.Available);
        Assert.Equal("http://localhost/ca", info.PageUrl);
        Assert.Contains("<svg", info.QrSvg);
        Assert.Equal(CaDownload.Fingerprint(_cert), info.Fingerprint);
    }

    [Fact]
    public async Task Without_certificate_setting_nothing_is_served()
    {
        await Restart(certPath: null, httpPort: 80);
        await App.AddStaffAsync("staff-ca");
        var client = await LoggedInAsync("staff-ca", TestApp.StaffPassword);

        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(ApiRoutes.CaFile)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(ApiRoutes.CaPage)).StatusCode);
        var info = await client.GetFromJsonAsync<CaInfoResponse>(ApiRoutes.CaInfo);
        Assert.False(info!.Available);
        Assert.Null(info.QrSvg);
    }

    [Fact]
    public async Task Http_port_off_gives_no_qr_but_fingerprint()
    {
        await Restart(_certPath, httpPort: 0);
        await App.AddStaffAsync("staff-ca");
        var client = await LoggedInAsync("staff-ca", TestApp.StaffPassword);

        var info = await client.GetFromJsonAsync<CaInfoResponse>(ApiRoutes.CaInfo);

        Assert.False(info!.Available);
        Assert.Null(info.QrSvg);
        Assert.Equal(CaDownload.Fingerprint(_cert), info.Fingerprint);
    }

    // TestServer پورت محلی ندارد، پس تصمیم هدایت جدا آزموده می‌شود.
    private static HttpRequest Request(string scheme, string path, string query = "")
    {
        var context = new DefaultHttpContext();
        context.Request.Scheme = scheme;
        context.Request.Host = new HostString("192.168.1.20");
        context.Request.Path = path;
        context.Request.QueryString = new QueryString(query);
        return context.Request;
    }

    private static readonly CaDownloadOptions Http80 = new() { HttpPort = 80, HttpsPort = 443 };

    [Theory]
    [InlineData("/ca")]
    [InlineData("/ca/")]
    [InlineData("/CA/pharmacywarehouse-root.crt")]
    public void Http_port_serves_only_certificate_paths(string path) =>
        Assert.Null(CaDownload.RedirectFor(Request("http", path), 80, Http80));

    [Fact]
    public void Http_port_redirects_everything_else_to_https() =>
        Assert.Equal("https://192.168.1.20/api/health?x=1",
            CaDownload.RedirectFor(Request("http", "/api/health", "?x=1"), 80, Http80));

    [Fact]
    public void Redirect_keeps_non_default_https_port() =>
        Assert.Equal("https://192.168.1.20:8443/",
            CaDownload.RedirectFor(Request("http", "/"), 80, new CaDownloadOptions { HttpPort = 80, HttpsPort = 8443 }));

    [Fact]
    public void Https_and_other_ports_are_left_alone()
    {
        Assert.Null(CaDownload.RedirectFor(Request("https", "/"), 80, Http80));
        Assert.Null(CaDownload.RedirectFor(Request("http", "/"), 443, Http80));
        Assert.Null(CaDownload.RedirectFor(Request("http", "/"), 80, new CaDownloadOptions { HttpPort = 0 }));
    }
}
