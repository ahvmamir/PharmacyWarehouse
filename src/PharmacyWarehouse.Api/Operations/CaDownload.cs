using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Microsoft.Extensions.Options;
using PharmacyWarehouse.Domain.Contracts;
using QRCoder;

namespace PharmacyWarehouse.Api.Operations;

// دریافت گواهی CA روی گوشی‌ها (بخش ۱۳ spec). گوشی تا گواهی را نصب نکرده به HTTPS اعتماد ندارد، پس گواهی
// روی یک پورت HTTP ساده هم سرو می‌شود. روی آن پورت فقط /ca و فایل گواهی جواب می‌گیرند؛ بقیه به HTTPS هدایت می‌شوند.
// گواهی CA عمومی است (کلید خصوصی ندارد)، پس سرو کردنش بی‌رمز و بی‌ورود اشکالی ندارد.
public sealed class CaDownloadOptions
{
    public const string Section = "CaDownload";

    // فایل .cer یا .crt گواهی CA؛ install.ps1 آن را در DataDir\cert می‌گذارد. خالی = این قابلیت خاموش.
    public string? CertificatePath { get; set; }

    // پورت HTTP دانلود گواهی (معمولاً ۸۰). صفر = خاموش.
    public int HttpPort { get; set; }

    // پورت HTTPS برنامه، برای هدایت درخواست‌های HTTP.
    public int HttpsPort { get; set; } = 443;
}

public static class CaDownload
{
    private const string CertContentType = "application/x-x509-ca-cert";

    public static bool IsCaPath(PathString path) =>
        path.Equals(ApiRoutes.CaPage, StringComparison.OrdinalIgnoreCase)
        || path.Equals(ApiRoutes.CaPage + "/", StringComparison.OrdinalIgnoreCase)
        || path.Equals(ApiRoutes.CaFile, StringComparison.OrdinalIgnoreCase);

    // درخواستی که از پورت HTTP آمده و مسیر گواهی نیست: آدرس HTTPS همان صفحه. null = کاری نکن.
    // فقط درخواست‌های پورت HTTP پیکربندی‌شده بررسی می‌شوند، تا تست‌ها (TestServer روی http) دست نخورند.
    public static string? RedirectFor(HttpRequest request, int localPort, CaDownloadOptions options)
    {
        if (request.IsHttps || options.HttpPort <= 0 || localPort != options.HttpPort || IsCaPath(request.Path))
        {
            return null;
        }

        var port = options.HttpsPort == 443 ? "" : $":{options.HttpsPort}";
        return $"https://{request.Host.Host}{port}{request.PathBase}{request.Path}{request.QueryString}";
    }

    public static IApplicationBuilder UseCaDownloadHttpGuard(this IApplicationBuilder app) =>
        app.Use(async (context, next) =>
        {
            var options = context.RequestServices.GetRequiredService<IOptions<CaDownloadOptions>>().Value;
            var target = RedirectFor(context.Request, context.Connection.LocalPort, options);
            if (target is null)
            {
                await next(context);
                return;
            }

            // فقط GET و HEAD هدایت می‌شوند؛ فرم یا درخواست Api روی HTTP هیچ‌وقت پردازش نمی‌شود.
            if (HttpMethods.IsGet(context.Request.Method) || HttpMethods.IsHead(context.Request.Method))
            {
                context.Response.Redirect(target, permanent: false);
            }
            else
            {
                context.Response.StatusCode = StatusCodes.Status400BadRequest;
            }
        });

    public static void MapCaDownloadEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet(ApiRoutes.CaFile, (IOptions<CaDownloadOptions> options) =>
            Load(options.Value) is { } cert
                ? Results.File(cert.RawData, CertContentType, "pharmacywarehouse-root.crt")
                : Results.NotFound());

        app.MapGet(ApiRoutes.CaPage, (HttpContext context, IOptions<CaDownloadOptions> options) =>
            Load(options.Value) is { } cert
                ? Results.Content(PageHtml(cert, HttpsUrl(context.Request, options.Value)), "text/html; charset=utf-8")
                : Results.NotFound());

        // هر کاربر واردشده می‌تواند QR را ببیند؛ چیز محرمانه‌ای در آن نیست.
        app.MapGet(ApiRoutes.CaInfo, (HttpContext context, IOptions<CaDownloadOptions> options) =>
        {
            var o = options.Value;
            var cert = Load(o);
            if (cert is null)
            {
                return Results.Ok(new CaInfoResponse
                {
                    Available = false,
                    Reason = "گواهی CA در تنظیمات سرور معرفی نشده است (CaDownload:CertificatePath). در نصب با 1-install.bat خودکار تنظیم می‌شود."
                });
            }

            if (o.HttpPort <= 0)
            {
                return Results.Ok(new CaInfoResponse
                {
                    Available = false,
                    Reason = "پورت HTTP دانلود گواهی خاموش است (CaDownload:HttpPort). فایل گواهی را از پوشه‌ی Darubar-Certificates روی سرور به گوشی منتقل کنید.",
                    Fingerprint = Fingerprint(cert),
                    ExpiresAt = ExpiresAt(cert)
                });
            }

            var port = o.HttpPort == 80 ? "" : $":{o.HttpPort}";
            var url = $"http://{context.Request.Host.Host}{port}{ApiRoutes.CaPage}";
            return Results.Ok(new CaInfoResponse
            {
                Available = true,
                PageUrl = url,
                QrSvg = QrSvg(url),
                Fingerprint = Fingerprint(cert),
                ExpiresAt = ExpiresAt(cert)
            });
        }).RequireAuthorization();
    }

    // هر بار از فایل خوانده می‌شود: کوچک است و این‌طوری جایگزینی فایل بدون ریستارت سرویس اثر می‌کند.
    // همیشه DER سرو می‌شود (cert.RawData)، حتی اگر فایل PEM باشد؛ اندروید و آیفون هر دو DER را می‌پذیرند.
    private static X509Certificate2? Load(CaDownloadOptions options)
    {
        if (string.IsNullOrWhiteSpace(options.CertificatePath) || !File.Exists(options.CertificatePath))
        {
            return null;
        }

        try
        {
            return X509CertificateLoader.LoadCertificateFromFile(options.CertificatePath);
        }
        catch (CryptographicException)
        {
            return null;
        }
    }

    public static string Fingerprint(X509Certificate2 cert) =>
        string.Join(':', Convert.ToHexString(cert.GetCertHash(HashAlgorithmName.SHA256)).Chunk(2).Select(c => new string(c)));

    private static DateTimeOffset ExpiresAt(X509Certificate2 cert) => new(cert.NotAfter.ToUniversalTime(), TimeSpan.Zero);

    public static string QrSvg(string text)
    {
        using var generator = new QRCodeGenerator();
        using var data = generator.CreateQrCode(text, QRCodeGenerator.ECCLevel.M);
        return new SvgQRCode(data).GetGraphic(8);
    }

    private static string HttpsUrl(HttpRequest request, CaDownloadOptions options)
    {
        var port = options.HttpsPort == 443 ? "" : $":{options.HttpsPort}";
        return $"https://{request.Host.Host}{port}/";
    }

    // صفحه‌ی ساده‌ی بی‌Blazor: گوشی هنوز به HTTPS اعتماد ندارد و برنامه‌ی اصلی را باز نمی‌کند. بدون فایل یا فونت بیرونی.
    private static string PageHtml(X509Certificate2 cert, string appUrl)
    {
        var app = WebUtility.HtmlEncode(appUrl);
        var fingerprint = WebUtility.HtmlEncode(Fingerprint(cert));
        return $$"""
            <!doctype html>
            <html lang="fa" dir="rtl">
            <head>
            <meta charset="utf-8">
            <meta name="viewport" content="width=device-width, initial-scale=1">
            <title>نصب گواهی داروبار</title>
            <style>
              body { font-family: Tahoma, "Segoe UI", sans-serif; margin: 0; padding: 16px; background: #f6f7f9; color: #1d232b; line-height: 1.9; }
              main { max-width: 640px; margin: 0 auto; }
              h1 { font-size: 1.3rem; }
              h2 { font-size: 1.05rem; margin-top: 1.6rem; }
              section { background: #fff; border: 1px solid #dde1e6; border-radius: 10px; padding: 12px 16px; margin-bottom: 12px; }
              .btn { display: block; text-align: center; background: #0f766e; color: #fff; padding: 14px; border-radius: 10px; text-decoration: none; font-weight: bold; font-size: 1.05rem; }
              code { direction: ltr; unicode-bidi: embed; font-size: .8rem; word-break: break-all; }
              ol { padding-right: 20px; }
            </style>
            </head>
            <body>
            <main>
            <h1>نصب گواهی امنیتی داروبار</h1>
            <p>این کار روی هر گوشی یا کامپیوتر فقط یک بار لازم است. بعد از آن، برنامه بدون هشدار امنیتی باز می‌شود.</p>
            <a class="btn" href="{{ApiRoutes.CaFile}}">دریافت گواهی</a>

            <section>
            <h2>اندروید</h2>
            <ol>
              <li>دکمه‌ی «دریافت گواهی» را بزنید تا فایل دانلود شود.</li>
              <li>به Settings بروید و در جست‌وجوی تنظیمات بنویسید: <b>CA certificate</b> (یا «گواهی CA»).</li>
              <li>گزینه‌ی Install anyway یا «نصب در هر صورت» را بزنید و فایل <code>pharmacywarehouse-root.crt</code> را از Downloads انتخاب کنید.</li>
            </ol>
            <p>نام دقیق منوها بسته به برند گوشی فرق دارد (معمولاً Security یا Encryption and credentials).</p>
            </section>

            <section>
            <h2>آیفون</h2>
            <ol>
              <li>این صفحه را در <b>Safari</b> باز کنید و «دریافت گواهی» را بزنید، سپس Allow.</li>
              <li>Settings را باز کنید؛ بالای صفحه <b>Profile Downloaded</b> را بزنید و Install.</li>
              <li><b>مهم:</b> Settings › General › About › Certificate Trust Settings، و کلید PharmacyWarehouse را روشن کنید.</li>
            </ol>
            </section>

            <section>
            <h2>کامپیوتر ویندوز</h2>
            <p>ساده‌ترین راه: فایل <b>install-ca.bat</b> از پوشه‌ی <b>for-devices</b> (روی دسکتاپ سرور، داخل Darubar-Certificates) را روی این کامپیوتر اجرا کنید.</p>
            </section>

            <section>
            <h2>بعد از نصب</h2>
            <p>برنامه را از این آدرس باز کنید: <a href="{{app}}"><code>{{app}}</code></a></p>
            <p>اثر انگشت SHA-256 گواهی (برای مقایسه با چیزی که گوشی نشان می‌دهد):<br><code>{{fingerprint}}</code></p>
            </section>
            </main>
            </body>
            </html>
            """;
    }
}
