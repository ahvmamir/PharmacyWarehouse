using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.EntityFrameworkCore;
using PharmacyWarehouse.Api.Data;
using PharmacyWarehouse.Domain.Auth;
using PharmacyWarehouse.Domain.Contracts;

namespace PharmacyWarehouse.Api.Stock;

public static class QuickIntakeEndpoints
{
    private const int MaxPhoto = 5 * 1024 * 1024;
    private const string RetentionKey = "quick-intake-retention-days";

    public static void MapQuickIntakeEndpoints(this WebApplication app)
    {
        var group = app.MapGroup("/api/quick-intakes").RequireAuthorization();
        group.MapPost("", CreateAsync);
        group.MapGet("", ListAsync);
        group.MapGet("{id:guid}/photo", PhotoAsync);
        group.MapPost("{id:guid}/reject", RejectAsync);
        group.MapGet("retention", async (WarehouseDbContext db) => new QuickIntakeRetention(await DaysAsync(db)))
            .RequireAuthorization(Permissions.SettingsManage);
        group.MapPut("retention", SaveDaysAsync).RequireAuthorization(Permissions.SettingsManage);
    }

    private static string Permission(bool receipt, bool review) => (receipt, review) switch
    {
        (true, true) => Permissions.StockReceive,
        (true, false) => Permissions.ReceiptSubmit,
        (false, true) => Permissions.WithdrawalReview,
        _ => Permissions.WithdrawalCreate
    };

    private static async Task<bool> CanAsync(HttpContext http, IAuthorizationService auth, bool receipt, bool review) =>
        (await auth.AuthorizeAsync(http.User, Permission(receipt, review))).Succeeded;

    private static async Task<IResult> CreateAsync(HttpContext http, IAuthorizationService auth, WarehouseDbContext db, AuditContext audit)
    {
        // Set the body limit before reading JSON to bound base64 decoding.
        const int maxBody = 7 * 1024 * 1024;
        if (http.Features.Get<IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } limit) limit.MaxRequestBodySize = maxBody;
        if (http.Request.ContentLength > maxBody) return Results.StatusCode(StatusCodes.Status413PayloadTooLarge);
        QuickIntakeRequest? request;
        try { request = await http.Request.ReadFromJsonAsync<QuickIntakeRequest>(); }
        catch (System.Text.Json.JsonException) { return ApiProblems.Validation("Photo", "متن یا تصویر معتبر نیست."); }
        if (request is null) return ApiProblems.Validation("Text", "یک توضیح یا تصویر لازم است.");
        if (audit.UserId is not { } user || !await CanAsync(http, auth, request.IsReceipt, false))
            return ApiProblems.Forbidden("اجازه‌ی ثبت این عملیات را ندارید.");

        var text = request.Text?.Trim();
        if (text?.Length > 1000) return ApiProblems.Validation("Text", "توضیح حداکثر ۱۰۰۰ نویسه است.");
        var photo = request.Photo is { Length: > 0 } bytes ? bytes : null;
        if (photo?.Length > MaxPhoto) return ApiProblems.Validation("Photo", "تصویر حداکثر ۵ مگابایت است.");
        var photoType = PhotoType(photo);
        if (photo is not null && photoType is null) return ApiProblems.Validation("Photo", "تصویر JPEG، PNG یا WebP را انتخاب کنید.");
        if (string.IsNullOrWhiteSpace(text) && photo is null) return ApiProblems.Validation("Text", "یک توضیح یا تصویر لازم است.");

        var item = new QuickIntake
        {
            Id = Guid.NewGuid(), UserId = user, IsReceipt = request.IsReceipt, CreatedAtUtc = DateTime.UtcNow,
            Text = string.IsNullOrWhiteSpace(text) ? null : text, Photo = photo, PhotoType = photoType
        };
        db.QuickIntakes.Add(item);
        await db.SaveChangesAsync();
        return Results.Ok(new QuickIntakeCreated(item.Id));
    }

    private static string? PhotoType(byte[]? bytes) => bytes switch
    {
        [0xff, 0xd8, 0xff, ..] => "image/jpeg",
        [137, 80, 78, 71, 13, 10, 26, 10, ..] => "image/png",
        [82, 73, 70, 70, _, _, _, _, 87, 69, 66, 80, ..] => "image/webp",
        _ => null
    };

    private static async Task<IResult> ListAsync(bool review, bool? receipt, bool? reviewed, WarehouseDbContext db, AuditContext audit,
        HttpContext http, IAuthorizationService auth)
    {
        if (audit.UserId is not { } user) return ApiProblems.Forbidden("کاربر شناخته نشد.");
        var cutoff = DateTime.UtcNow.AddDays(-await DaysAsync(db));
        var query = db.QuickIntakes.AsNoTracking();
        if (review)
        {
            if (receipt is not { } direction || !await CanAsync(http, auth, direction, true))
                return ApiProblems.Forbidden("اجازه‌ی بررسی ندارید.");
            query = query.Where(x => x.IsReceipt == direction && (x.ReviewedAtUtc == null || x.ReviewedAtUtc > cutoff));
        }
        else
        {
            query = query.Where(x => x.UserId == user);
            if (receipt is { } direction) query = query.Where(x => x.IsReceipt == direction);
        }

        if (reviewed is { } finished) query = query.Where(x => (x.ReviewedAtUtc != null) == finished);

        var items = await (from x in query
                           join u in db.Users.AsNoTracking() on x.UserId equals u.Id
                           orderby x.CreatedAtUtc descending, x.Id descending
                           select new QuickIntakeItem(x.Id, x.IsReceipt, x.CreatedAtUtc, u.UserName ?? "",
                               x.ReviewedAtUtc == null || x.ReviewedAtUtc > cutoff ? x.Text : null,
                               (x.ReviewedAtUtc == null || x.ReviewedAtUtc > cutoff) && x.Photo != null,
                               x.ReviewedAtUtc, x.Rejected, x.ReviewNote, x.IsReceipt && x.StockRecordId != null && x.ReviewedAtUtc == null)).Take(100).ToListAsync();
        return Results.Ok(items);
    }

    private static async Task<IResult> PhotoAsync(Guid id, WarehouseDbContext db, AuditContext audit, HttpContext http, IAuthorizationService auth)
    {
        var meta = await db.QuickIntakes.Where(x => x.Id == id)
            .Select(x => new { x.IsReceipt, x.UserId, x.ReviewedAtUtc }).SingleOrDefaultAsync();
        if (meta is null || (audit.UserId != meta.UserId && !await CanAsync(http, auth, meta.IsReceipt, true))) return ApiProblems.NotFound();
        var cutoff = DateTime.UtcNow.AddDays(-await DaysAsync(db));
        var image = await db.QuickIntakes.Where(x => x.Id == id && (x.ReviewedAtUtc == null || x.ReviewedAtUtc > cutoff))
            .Select(x => new { x.Photo, x.PhotoType }).SingleOrDefaultAsync();
        if (image?.Photo is not { } photo || image.PhotoType is not { } type) return ApiProblems.NotFound();
        http.Response.Headers.CacheControl = "no-store";
        http.Response.Headers.XContentTypeOptions = "nosniff";
        return Results.File(photo, type);
    }

    private static async Task<IResult> RejectAsync(Guid id, QuickIntakeReject request, WarehouseDbContext db, AuditContext audit,
        HttpContext http, IAuthorizationService auth)
    {
        var direction = await db.QuickIntakes.Where(x => x.Id == id).Select(x => (bool?)x.IsReceipt).SingleOrDefaultAsync();
        if (direction is not { } receipt) return ApiProblems.NotFound();
        var (item, problem) = await LoadReviewAsync(id, receipt, db, http, auth);
        if (problem is not null) return problem;
        var reason = request.Reason?.Trim();
        if (string.IsNullOrWhiteSpace(reason) || reason.Length > 500) return ApiProblems.Validation("Reason", "دلیل رد را تا ۵۰۰ نویسه وارد کنید.");
        item!.Rejected = true;
        item.ReviewNote = reason;
        item.ReviewedById = audit.UserId;
        item.ReviewedAtUtc = DateTime.UtcNow;
        try { await db.SaveChangesAsync(); }
        catch (DbUpdateConcurrencyException) { return ApiProblems.VersionConflict(); }
        return Results.Ok(new QuickIntakeCreated(id));
    }

    internal static async Task<(QuickIntake? Item, IResult? Problem)> LoadReviewAsync(Guid? id, bool receipt,
        WarehouseDbContext db, HttpContext http, IAuthorizationService auth)
    {
        if (id is null) return (null, null);
        if (!await CanAsync(http, auth, receipt, true)) return (null, ApiProblems.Forbidden("اجازه‌ی بررسی ندارید."));
        var item = await db.QuickIntakes.SingleOrDefaultAsync(x => x.Id == id && x.IsReceipt == receipt);
        if (item is null) return (null, ApiProblems.NotFound());
        return item.ReviewedAtUtc is null && item.StockRecordId is null ? (item, null) : (null, ApiProblems.Conflict("این ثبت فوری قبلاً بررسی شده است."));
    }

    private static async Task<IResult> SaveDaysAsync(QuickIntakeRetention request, WarehouseDbContext db)
    {
        if (request.Days is < 1 or > 365) return ApiProblems.Validation("Days", "مدت نگهداری باید بین ۱ تا ۳۶۵ روز باشد.");
        var setting = await db.AppSettings.SingleOrDefaultAsync(x => x.Key == RetentionKey);
        if (setting is null)
        {
            setting = new AppSetting { Id = Guid.NewGuid(), Key = RetentionKey };
            db.AppSettings.Add(setting);
        }
        setting.Value = request.Days.ToString(System.Globalization.CultureInfo.InvariantCulture);
        try { await db.SaveChangesAsync(); }
        catch (DbUpdateConcurrencyException) { return ApiProblems.VersionConflict(); }
        catch (DbUpdateException ex) when (ApiProblems.IsUniqueViolation(ex)) { return ApiProblems.VersionConflict(); }
        return Results.Ok(request);
    }

    private static async Task<int> DaysAsync(WarehouseDbContext db) =>
        int.TryParse(await db.AppSettings.Where(x => x.Key == RetentionKey).Select(x => x.Value).SingleOrDefaultAsync(), out var days) ? days : 7;

    internal static async Task PurgeAsync(WarehouseDbContext db, CancellationToken token)
    {
        var cutoff = DateTime.UtcNow.AddDays(-await DaysAsync(db));
        while (true)
        {
            var expired = await db.QuickIntakes.Where(x => x.ReviewedAtUtc <= cutoff && (x.Text != null || x.Photo != null))
                .OrderBy(x => x.ReviewedAtUtc).Take(10).ToListAsync(token);
            if (expired.Count == 0) return;
            foreach (var item in expired)
            {
                item.Text = null;
                item.Photo = null;
                item.PhotoType = null;
            }
            await db.SaveChangesAsync(token);
            db.ChangeTracker.Clear();
        }
    }
}

public sealed class QuickIntakeCleanup(IServiceScopeFactory scopes, ILogger<QuickIntakeCleanup> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromHours(1));
        do
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                await QuickIntakeEndpoints.PurgeAsync(scope.ServiceProvider.GetRequiredService<WarehouseDbContext>(), stoppingToken);
            }
            catch (Exception error) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogWarning(error, "Quick intake evidence cleanup will be retried.");
            }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
