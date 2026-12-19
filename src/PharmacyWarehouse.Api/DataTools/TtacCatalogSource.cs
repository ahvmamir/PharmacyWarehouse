using System.Net.Http.Headers;

namespace PharmacyWarehouse.Api.DataTools;

// تنظیم‌های دریافت خودکار فهرست مرجع از سامانه‌ی TTAC (بخش ۱۵.۴ spec، بخش Catalog:Ttac در appsettings).
// نشانی سامانه عمداً در تنظیم‌ها نیست و در کد ثابت است تا تغییر فایل تنظیم نتواند درخواست را به جای دیگری بفرستد.
public sealed class CatalogSyncOptions
{
    public const string Section = "Catalog:Ttac";

    public bool Enabled { get; set; }
    public int IntervalDays { get; set; } = 7;
    // مکث بین دو درخواست، تا سامانه زیر فشار نرود.
    public int DelayMs { get; set; } = 1000;
    // مکث پیش از تلاش دوباره‌ی یک صفحه‌ی ناموفق (۳ تلاش؛ مکث هر بار سه برابر).
    public int RetryDelayMs { get; set; } = 5000;
}

// فقط یک کار: گرفتن یک صفحه از فهرست الفبایی. در تست با نسخه‌ی ساختگی جایگزین می‌شود.
public interface ITtacCatalogSource
{
    Task<string> GetLetterPageAsync(char letter, int page, CancellationToken ct);
}

public sealed class TtacCatalogSource : ITtacCatalogSource
{
    public const string Host = "nfi.ttac.ir";
    public static readonly Uri BaseAddress = new($"https://{Host}/");
    public const int MaxResponseBytes = 1024 * 1024;

    private readonly HttpClient _http;

    public TtacCatalogSource(HttpClient http) => _http = http;

    // فقط GET، فقط یک مسیر، فقط حرف لاتین و شماره‌ی صفحه. هیچ داده‌ای از داروخانه فرستاده نمی‌شود.
    public async Task<string> GetLetterPageAsync(char letter, int page, CancellationToken ct)
    {
        if (!char.IsAsciiLetterUpper(letter)) throw new ArgumentOutOfRangeException(nameof(letter));
        if (page < 1) throw new ArgumentOutOfRangeException(nameof(page));

        var uri = new Uri(BaseAddress, $"api/Search/ByLetter?letter={letter}&lang=en&pageNumber={page}");
        using var request = new HttpRequestMessage(HttpMethod.Get, uri);
        using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseContentRead, ct);

        // تغییر مسیر خودکار خاموش است؛ هر پاسخ غیر ۲۰۰ (از جمله تغییر مسیر) شکست است.
        if (response.StatusCode != System.Net.HttpStatusCode.OK) throw new HttpRequestException($"TTAC status {(int)response.StatusCode}");
        if (response.Content.Headers.ContentType?.MediaType != "application/json") throw new InvalidDataException("TTAC response is not JSON");

        // MaxResponseContentBufferSize روی HttpClient پاسخ بزرگ‌تر از سقف را رد می‌کند.
        return await response.Content.ReadAsStringAsync(ct);
    }

    // ثبت در Program.cs: نشانی ثابت، HTTPS با اعتبارسنجی پیش‌فرض گواهی، بدون تغییر مسیر و کوکی، با سقف زمان و اندازه.
    public static void Register(IServiceCollection services)
    {
        services.AddHttpClient<ITtacCatalogSource, TtacCatalogSource>(client =>
            {
                client.BaseAddress = BaseAddress;
                client.Timeout = TimeSpan.FromSeconds(30);
                client.MaxResponseContentBufferSize = MaxResponseBytes;
                client.DefaultRequestHeaders.UserAgent.ParseAdd("Darubar-Catalog/1.0");
                client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            })
            .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler
            {
                AllowAutoRedirect = false,
                UseCookies = false,
                AutomaticDecompression = System.Net.DecompressionMethods.All,
                PooledConnectionLifetime = TimeSpan.FromMinutes(5)
            });
    }
}
