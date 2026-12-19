
using PharmacyWarehouse.Domain.Stock;

namespace PharmacyWarehouse.Api.Data;

// هر موجودیتی که تغییرش باید در تاریخچه بیاید. Version توکن هم‌زمانی است و رهگیر آن را زیاد می‌کند.
public interface IAudited
{
    Guid Id { get; }
    int Version { get; set; }
}

// گره درخت محل. ParentKey همان ParentId به‌صورت متن است ("" برای ریشه)، چون SQLite در unique index
// مقدارهای NULL را برابر نمی‌داند و دو ریشه‌ی هم‌نام را می‌پذیرفت.
public class StorageLocation : IAudited
{
    // تنها جای ساختن ParentKey: "" برای ریشه، در غیر این صورت شناسه‌ی پدر.
    public static string KeyOf(Guid? parentId) => parentId?.ToString() ?? "";

    public Guid Id { get; set; }
    public Guid? ParentId { get; set; }
    public string ParentKey { get; set; } = "";
    public string Name { get; set; } = "";
    public string NameKey { get; set; } = "";
    public int SortOrder { get; set; }
    public bool IsActive { get; set; } = true;
    public int Version { get; set; } = 1;
}

// قلم (دارو یا کالا). کلیدهای خالی رشته‌ی خالی‌اند، نه NULL (همان دلیل ParentKey)؛ BrandKey و PackKey برای «بی‌برند» و «بی‌بسته‌بندی».
public class Product : IAudited
{
    public Guid Id { get; set; }
    public string Name { get; set; } = "";
    public string NameKey { get; set; } = "";
    public string? Brand { get; set; }
    public string BrandKey { get; set; } = "";
    public string? PackDescription { get; set; }
    public string PackKey { get; set; } = "";
    public Guid? LocationId { get; set; }
    public Guid? CategoryId { get; set; }
    public int? MinStock { get; set; }
    public int UnitsPerPack { get; set; } = 1;
    public bool RequiresExpiry { get; set; } = true;
    public bool AllowExpiredWithdrawal { get; set; }
    public bool IsActive { get; set; } = true;
    // قلمی که پرسنل با نام آزاد ساخته و انباردار هنوز تکمیل یا یکی نکرده است.
    public bool IsProvisional { get; set; }
    public string SearchText { get; set; } = "";
    public DateTime CreatedAtUtc { get; set; }
    public int Version { get; set; } = 1;
}

// دسته‌ی قلم، تعریف‌شده توسط کاربر (بخش ۱۵.۳ spec). تخت، نه درختی؛ هر قلم حداکثر یک دسته.
// فقط وقتی حذف می‌شود که قلمی به آن وصل نباشد.
public class ProductCategory : IAudited
{
    public Guid Id { get; set; }
    public string Name { get; set; } = "";
    public string NameKey { get; set; } = "";
    public bool IsActive { get; set; } = true;
    public int Version { get; set; } = 1;
}

public class ProductBarcode : IAudited
{
    public Guid Id { get; set; }
    public Guid ProductId { get; set; }
    public string Code { get; set; } = "";
    public string CodeKey { get; set; } = "";
    public int Version { get; set; } = 1;
}

// OnHand فقط از طریق StockLedger عوض می‌شود و همیشه برابر جمع Quantity حرکت‌های این بچ است.
public class Batch : IAudited
{
    public Guid Id { get; set; }
    public Guid ProductId { get; set; }
    public string BatchNumber { get; set; } = "";
    public string BatchKey { get; set; } = "";
    public DateOnly? ExpiryDate { get; set; }
    public ExpiryPrecision ExpiryPrecision { get; set; }
    public CalendarKind ExpiryCalendar { get; set; }
    public Guid? LocationId { get; set; }
    public long? UnitCost { get; set; }
    public int OnHand { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public int Version { get; set; } = 1;
}

// دفتر حرکت؛ IAudited نیست چون خودش تاریخچه است. فقط اضافه‌شونده (trigger).
public class StockMovement
{
    public Guid Id { get; set; }
    public Guid BatchId { get; set; }
    public StockMovementKind Kind { get; set; }
    public int Quantity { get; set; }
    public DateTime AtUtc { get; set; }
    public DateTime OccurredAtUtc { get; set; }
    public Guid? UserId { get; set; }
    public Guid? WithdrawalId { get; set; }
    public Guid? StocktakeCountId { get; set; }
    public Guid? ReversesId { get; set; }
    public string? Note { get; set; }
}

// یک برداشت = یک قلم، یک یا چند بچ. حرکت‌های برداشت با WithdrawalId به آن وصل‌اند. حذف ندارد.
public class Withdrawal : IAudited
{
    public const int MaxReviewNote = 500;

    public Guid Id { get; set; }
    public Guid ProductId { get; set; }
    public Guid UserId { get; set; }
    public DateTime AtUtc { get; set; }
    public DateTime OccurredAtUtc { get; set; }
    public bool IsLate { get; set; }
    public bool AfterStocktake { get; set; }
    public WithdrawalStatus Status { get; set; } = WithdrawalStatus.Pending;
    public Guid? ReviewedById { get; set; }
    public DateTime? ReviewedAtUtc { get; set; }
    public string? ReviewNote { get; set; }
    public bool SelfReviewed { get; set; }
    public int Version { get; set; } = 1;
}

// ورود جنس ساده توسط پرسنل (بخش ۱۵.۲ spec): موجودی همان لحظه زیاد می‌شود و انباردار بعداً بررسی می‌کند. حذف ندارد.
public class Receipt : IAudited
{
    public const int MaxNote = 500;

    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public DateTime AtUtc { get; set; }
    public string? Note { get; set; }
    public ReceiptStatus Status { get; set; } = ReceiptStatus.Pending;
    public Guid? ReviewedById { get; set; }
    public DateTime? ReviewedAtUtc { get; set; }
    public string? ReviewNote { get; set; }
    public int Version { get; set; } = 1;
}

// Quantity مقدار فعلی ورود این ردیف است (بعد از اصلاح انباردار)؛ MovementId حرکت Receipt اولیه برای Reversal هنگام رد.
public class ReceiptLine : IAudited
{
    public Guid Id { get; set; }
    public Guid ReceiptId { get; set; }
    public int Position { get; set; }
    public Guid ProductId { get; set; }
    public Guid BatchId { get; set; }
    public Guid MovementId { get; set; }
    public int Quantity { get; set; }
    public int Version { get; set; } = 1;
}

// دوره‌ی انبارگردانی (بخش ۱۵.۳ spec): دامنه = محل‌ها (و زیرشاخه‌هایشان) و دسته‌ها؛ فهرست خالی یعنی «همه».
// اختلاف‌ها در سطح دوره رفع می‌شوند. حذف ندارد.
public class StocktakePeriod : IAudited
{
    // دوره‌ی ساختگیِ نوبت‌های پیش از دوره‌بندی؛ migration آن را می‌سازد.
    public static readonly Guid LegacyId = new("B0000000-0000-0000-0000-000000000001");

    public Guid Id { get; set; }
    public string Name { get; set; } = "";
    public Guid StartedById { get; set; }
    public DateTime StartedAtUtc { get; set; }
    public DateTime? ClosedAtUtc { get; set; }
    public Guid? ClosedById { get; set; }
    public int Version { get; set; } = 1;
}

public class StocktakePeriodLocation : IAudited
{
    public Guid Id { get; set; }
    public Guid PeriodId { get; set; }
    public Guid LocationId { get; set; }
    public int Version { get; set; } = 1;
}

public class StocktakePeriodCategory : IAudited
{
    public Guid Id { get; set; }
    public Guid PeriodId { get; set; }
    public Guid CategoryId { get; set; }
    public int Version { get; set; } = 1;
}

// نوبت انبارگردانی برای یک محل و زیرشاخه‌هایش (بخش ۷.۶ spec)، همیشه زیر یک دوره؛ CategoryId اختیاری دامنه را باریک‌تر می‌کند. حذف ندارد.
public class Stocktake : IAudited
{
    public Guid Id { get; set; }
    public Guid PeriodId { get; set; }
    public Guid? CategoryId { get; set; }
    public Guid LocationId { get; set; }
    public Guid StartedById { get; set; }
    public DateTime StartedAtUtc { get; set; }
    public DateTime? ClosedAtUtc { get; set; }
    public Guid? ClosedById { get; set; }
    public int Version { get; set; } = 1;
}

// یک شمارش از یک بچ. شمارش دوباره ردیف تازه است و آخرین ردیف معتبر است. حذف ندارد.
// ExpectedOnHand موجودی در لحظه‌ی همین شمارش است، چون برداشت در حین نوبت ادامه دارد.
public class StocktakeCount : IAudited
{
    public Guid Id { get; set; }
    public Guid StocktakeId { get; set; }
    public Guid BatchId { get; set; }
    public int ExpectedOnHand { get; set; }
    public int Counted { get; set; }
    public DateTime AtUtc { get; set; }
    public Guid UserId { get; set; }
    public Guid? AdjustmentId { get; set; }
    // «صرف‌نظر» از اختلاف با یادداشت (مثلاً خطای شمارش)؛ موجودی عوض نمی‌شود.
    public DateTime? DismissedAtUtc { get; set; }
    public Guid? DismissedById { get; set; }
    public string? DismissNote { get; set; }
    public int Version { get; set; } = 1;
}

// جعبه‌هایی از یک بچ که در انبارگردانی جای دیگری (FoundAtLocationId) پیدا شد (بخش ۱۵.۳ spec).
// فقط اطلاع است: در اختلاف حساب نمی‌شود و حرکت نمی‌سازد، چون موجودی هر بچ یک محل دارد و شمارش آن را خراب می‌کرد.
// رفع: «برگرداندن» (فقط علامت) یا «انتقال» (محل بچ = محل پیداشده). حذف ندارد.
public class MisplacedCount : IAudited
{
    public Guid Id { get; set; }
    public Guid StocktakeId { get; set; }
    public Guid BatchId { get; set; }
    public Guid FoundAtLocationId { get; set; }
    public int Counted { get; set; }
    public DateTime AtUtc { get; set; }
    public Guid UserId { get; set; }
    public DateTime? ResolvedAtUtc { get; set; }
    public Guid? ResolvedById { get; set; }
    public MisplacedResolution? Resolution { get; set; }
    public int Version { get; set; } = 1;
}

// ردیف فهرست مرجع TTAC (بخش ۱۵.۴ spec). عمداً IAudited نیست: هر بارگذاری ده‌ها هزار ردیف دارد و داده‌ی بیرونی است، نه رکورد داروخانه.
// هر بارگذاری کل جدول را با ExecuteDelete جایگزین می‌کند (تنها جدولی که این مجاز است)؛ ردپا همان CatalogImport است.
public class CatalogItem
{
    public Guid Id { get; set; }
    public string? Irc { get; set; }
    public string Gtin { get; set; } = "";
    public string? GenericCode { get; set; }
    public string? GenericName { get; set; }
    public string? BrandName { get; set; }
    public string? PersianBrandName { get; set; }
    public string? LicenseOwner { get; set; }
    public string? Producer { get; set; }
    public string? ProducerCountry { get; set; }
    public int? PackageCount { get; set; }
    public long? ConsumerPrice { get; set; }
    public bool IsTemporaryIrc { get; set; }
    public string SearchKey { get; set; } = "";
}

// یک ردیف برای هر بارگذاری فایل یا دریافت موفق از سامانه. حذف ندارد.
public class CatalogImport : IAudited
{
    public const int MaxFileName = 200;

    public Guid Id { get; set; }
    public string FileName { get; set; } = "";
    public int Inserted { get; set; }
    public int Empty { get; set; }
    public int Invalid { get; set; }
    public int DuplicateGtin { get; set; }
    public DateTime AtUtc { get; set; }
    // خالی یعنی دریافت خودکار زمان‌بند از سامانه.
    public Guid? UserId { get; set; }
    public int Version { get; set; } = 1;
}

// تنظیم کلید/مقدار؛ مقدار متن است و معنایش را DashboardRules تعیین می‌کند. ردیف‌ها با migration ساخته می‌شوند، پس Version همیشه هست.
public class AppSetting : IAudited
{
    public const int MaxKey = 50;
    public const int MaxValue = 200;

    public Guid Id { get; set; }
    public string Key { get; set; } = "";
    public string Value { get; set; } = "";
    public int Version { get; set; } = 1;
}

// فقط اضافه‌شونده؛ trigger جلوی UPDATE و DELETE را می‌گیرد.
public class AuditEntry
{
    public const int MaxReason = 500;

    public Guid Id { get; set; }
    public Guid ChangeSetId { get; set; }
    public DateTime AtUtc { get; set; }
    public Guid? UserId { get; set; }
    public string UserName { get; set; } = "";
    public string EntityType { get; set; } = "";
    public Guid EntityId { get; set; }
    // رکوردی که این ردیف در تاریخچه‌ی آن می‌آید (AuditSubject.Of)؛ مثلاً بچ در تاریخچه‌ی قلمش.
    public Guid? SubjectId { get; set; }

    // برچسب کوتاه برای ردیف‌های فرعی؛ فعلاً خالی.
    public string? EntityLabel { get; set; }
    public string Action { get; set; } = "";
    public string? Field { get; set; }
    public string? OldValue { get; set; }
    public string? NewValue { get; set; }
    public string? Reason { get; set; }
}

public static class AuditActions
{
    public const string Created = "Created";
    public const string Updated = "Updated";
    public const string Deleted = "Deleted";
}

// Temporary evidence must not be copied into the permanent audit payload.
public class QuickIntake
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public bool IsReceipt { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public string? Text { get; set; }
    public byte[]? Photo { get; set; }
    public string? PhotoType { get; set; }
    public DateTime? ReviewedAtUtc { get; set; }
    public Guid? ReviewedById { get; set; }
    public Guid? StockRecordId { get; set; }
    public bool Rejected { get; set; }
    public string? ReviewNote { get; set; }
}
