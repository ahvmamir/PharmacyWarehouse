using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using PharmacyWarehouse.Api.Data;
using PharmacyWarehouse.Domain.Import;

namespace PharmacyWarehouse.Api.DataTools;

// دریافت کل فهرست مرجع از سامانه‌ی TTAC (بخش ۱۵.۴ spec). یک اجرا در هر زمان؛ وضعیت در حافظه.
// هر شکست (شبکه، قالب پاسخ، کاهش مشکوک تعداد) کل دریافت را لغو می‌کند و فهرست قبلی دست نمی‌خورد.
public sealed class CatalogSyncRunner
{
    public const string Letters = "ABCDEFGHIJKLMNOPQRSTUVWXYZ";
    // سقف‌های ایمنی در برابر پاسخ بی‌پایان: سامانه حدود ۳۴ هزار ردیف و برای بزرگ‌ترین حرف حدود ۴۰۰ صفحه دارد.
    public const int MaxPagesPerLetter = 2000;
    public const int MaxRows = 200_000;
    // فهرست تازه کمتر از این نسبت فهرست فعلی ← احتمالاً پاسخ ناقص است، جایگزین نمی‌شود.
    public const double MinRatioOfCurrent = 0.8;

    private readonly IServiceScopeFactory _scopes;
    private readonly IOptionsMonitor<CatalogSyncOptions> _options;
    private readonly ILogger<CatalogSyncRunner> _logger;
    private readonly CancellationToken _stopping;
    private readonly object _gate = new();

    public CatalogSyncRunner(IServiceScopeFactory scopes, IOptionsMonitor<CatalogSyncOptions> options, ILogger<CatalogSyncRunner> logger, IHostApplicationLifetime lifetime)
    {
        _scopes = scopes;
        _options = options;
        _logger = logger;
        _stopping = lifetime.ApplicationStopping;
    }

    public bool Enabled => _options.CurrentValue.Enabled;
    public bool Running { get; private set; }
    public string? Progress { get; private set; }
    public DateTime? LastErrorAtUtc { get; private set; }
    public string? LastError { get; private set; }

    // false یعنی اجرای دیگری در جریان است.
    public bool TryStart(Guid? userId)
    {
        lock (_gate)
        {
            if (Running) return false;
            Running = true;
            Progress = "در حال شروع";
            _ = Task.Run(() => RunAsync(userId));
            return true;
        }
    }

    private async Task RunAsync(Guid? userId)
    {
        try
        {
            var read = await FetchAllAsync(_stopping);
            using var scope = _scopes.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<WarehouseDbContext>();
            var current = await db.CatalogItems.CountAsync(_stopping);
            if (read.Rows.Count == 0) throw new SyncFailure("سامانه هیچ ردیف معتبری برنگرداند؛ فهرست قبلی دست نخورد.");
            if (current > 0 && read.Rows.Count < current * MinRatioOfCurrent)
                throw new SyncFailure($"سامانه فقط {read.Rows.Count} ردیف داد، در حالی که فهرست فعلی {current} ردیف دارد؛ احتمالاً پاسخ ناقص است و فهرست قبلی دست نخورد.");

            Progress = "ذخیره";
            await CatalogStore.ReplaceAsync(db, read, CatalogStore.TtacSourceName, userId, _stopping);
            LastError = null;
            LastErrorAtUtc = null;
            _logger.LogInformation("Catalog synced from TTAC by {UserId}: {Inserted} rows", userId, read.Rows.Count);
        }
        catch (OperationCanceledException) when (_stopping.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            LastErrorAtUtc = DateTime.UtcNow;
            LastError = ex is SyncFailure ? ex.Message : "ارتباط با سامانه یا پاسخ آن ناموفق بود؛ فهرست قبلی دست نخورد.";
            _logger.LogWarning(ex, "Catalog sync from TTAC failed");
        }
        finally
        {
            lock (_gate)
            {
                Running = false;
                Progress = null;
            }
        }
    }

    private async Task<CatalogReadResult> FetchAllAsync(CancellationToken ct)
    {
        var options = _options.CurrentValue;
        var collector = new CatalogRowCollector();
        var seenIrc = new HashSet<string>(StringComparer.Ordinal);
        var received = 0;
        var first = true;

        using var scope = _scopes.CreateScope();
        var source = scope.ServiceProvider.GetRequiredService<ITtacCatalogSource>();

        foreach (var letter in Letters)
        {
            var fetched = 0;
            for (var page = 1; ; page++)
            {
                if (page > MaxPagesPerLetter || received > MaxRows) throw new SyncFailure("پاسخ سامانه بیش از حد انتظار بزرگ بود؛ فهرست قبلی دست نخورد.");
                if (!first && options.DelayMs > 0) await Task.Delay(options.DelayMs, ct);
                first = false;

                var parsed = TtacPageReader.Parse(await GetWithRetryAsync(source, letter, page, options, ct))
                    ?? throw new SyncFailure("قالب پاسخ سامانه تغییر کرده است؛ دریافت لغو شد و فهرست قبلی دست نخورد.");
                if (parsed.Items.Count == 0) break;

                foreach (var item in parsed.Items)
                {
                    // رکوردی که با همین IRC قبلاً آمده (مثلاً زیر حرف دیگر) دوباره درج نمی‌شود.
                    if (item.GetValueOrDefault("Irc") is { Length: > 0 } irc && !seenIrc.Add(irc)) continue;
                    collector.Add(column => item.GetValueOrDefault(column));
                }

                fetched += parsed.Items.Count;
                received += parsed.Items.Count;
                Progress = $"حرف {letter}، {received} ردیف";
                if (fetched >= parsed.RecordsTotal) break;
            }
        }

        return collector.Result();
    }

    private static async Task<string> GetWithRetryAsync(ITtacCatalogSource source, char letter, int page, CatalogSyncOptions options, CancellationToken ct)
    {
        var delay = options.RetryDelayMs;
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                return await source.GetLetterPageAsync(letter, page, ct);
            }
            catch (Exception ex) when (attempt < 3 && !ct.IsCancellationRequested && ex is HttpRequestException or TaskCanceledException or InvalidDataException)
            {
                if (delay > 0) await Task.Delay(delay, ct);
                delay *= 3;
            }
        }
    }

    private sealed class SyncFailure(string message) : Exception(message);
}

// زمان‌بند: هر ساعت بررسی می‌کند؛ اگر آخرین دریافت موفق از سامانه قدیمی‌تر از IntervalDays باشد، دریافت را شروع می‌کند.
// پس از شکست ۶ ساعت صبر می‌کند. فقط در نصب واقعی ثبت می‌شود (Program.cs) و Catalog:Ttac:Enabled را هر بار می‌خواند.
public sealed class CatalogSyncScheduler : BackgroundService
{
    private static readonly TimeSpan CheckEvery = TimeSpan.FromHours(1);
    private static readonly TimeSpan RetryAfterFailure = TimeSpan.FromHours(6);

    private readonly CatalogSyncRunner _runner;
    private readonly IServiceScopeFactory _scopes;
    private readonly IOptionsMonitor<CatalogSyncOptions> _options;
    private readonly ILogger<CatalogSyncScheduler> _logger;

    public CatalogSyncScheduler(CatalogSyncRunner runner, IServiceScopeFactory scopes, IOptionsMonitor<CatalogSyncOptions> options, ILogger<CatalogSyncScheduler> logger)
    {
        _runner = runner;
        _scopes = scopes;
        _options = options;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await Task.Delay(TimeSpan.FromMinutes(10), stoppingToken);
            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    if (await DueAsync(stoppingToken)) _runner.TryStart(null);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    _logger.LogWarning(ex, "Catalog sync schedule check failed");
                }

                await Task.Delay(CheckEvery, stoppingToken);
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    private async Task<bool> DueAsync(CancellationToken ct)
    {
        var options = _options.CurrentValue;
        if (!options.Enabled || _runner.Running) return false;
        if (_runner.LastErrorAtUtc is { } failed && DateTime.UtcNow - failed < RetryAfterFailure) return false;

        using var scope = _scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<WarehouseDbContext>();
        var last = await db.CatalogImports.AsNoTracking()
            .Where(i => i.FileName == CatalogStore.TtacSourceName)
            .OrderByDescending(i => i.AtUtc).Select(i => (DateTime?)i.AtUtc).FirstOrDefaultAsync(ct);
        return last is null || DateTime.UtcNow - last.Value > TimeSpan.FromDays(Math.Max(1, options.IntervalDays));
    }
}
