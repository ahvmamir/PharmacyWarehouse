using Microsoft.EntityFrameworkCore;
using PharmacyWarehouse.Api.Data;
using PharmacyWarehouse.Domain.Import;
using PharmacyWarehouse.Domain.Text;

namespace PharmacyWarehouse.Api.DataTools;

// جایگزینی کامل فهرست مرجع، مشترک بین بارگذاری فایل و دریافت از سامانه (بخش ۱۵.۴ spec).
// یک تراکنش: شکست هر مرحله یعنی فهرست قبلی دست‌نخورده می‌ماند.
public static class CatalogStore
{
    // نام منبع در ردیف CatalogImport برای دریافت از سامانه (به‌جای نام فایل).
    public const string TtacSourceName = "سامانه‌ی TTAC";

    internal static string SearchKeyOf(CatalogRow row) =>
        TextNormalizer.SearchKey(string.Join(" ", new[] { row.PersianBrandName, row.BrandName, row.GenericName }.Where(s => s is not null))) ?? "";

    public static async Task ReplaceAsync(WarehouseDbContext db, CatalogReadResult read, string sourceName, Guid? userId, CancellationToken ct = default)
    {
        if (sourceName.Length > CatalogImport.MaxFileName) sourceName = sourceName[..CatalogImport.MaxFileName];

        db.ChangeTracker.AutoDetectChangesEnabled = false;
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        // CatalogItem عمداً IAudited نیست؛ ExecuteDelete فقط روی همین جدول مجاز است (CLAUDE.md).
        await db.CatalogItems.ExecuteDeleteAsync(ct);
        db.CatalogItems.AddRange(read.Rows.Select(r => new CatalogItem
        {
            Id = Guid.NewGuid(),
            Irc = r.Irc,
            Gtin = r.Gtin,
            GenericCode = r.GenericCode,
            GenericName = r.GenericName,
            BrandName = r.BrandName,
            PersianBrandName = r.PersianBrandName,
            LicenseOwner = r.LicenseOwner,
            Producer = r.Producer,
            ProducerCountry = r.ProducerCountry,
            PackageCount = r.PackageCount,
            ConsumerPrice = r.ConsumerPrice,
            IsTemporaryIrc = r.IsTemporaryIrc,
            SearchKey = SearchKeyOf(r)
        }));
        db.CatalogImports.Add(new CatalogImport
        {
            Id = Guid.NewGuid(), FileName = sourceName, Inserted = read.Rows.Count, Empty = read.Empty, Invalid = read.Invalid,
            DuplicateGtin = read.DuplicateGtin, AtUtc = DateTime.UtcNow, UserId = userId
        });
        db.ChangeTracker.DetectChanges();
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        db.ChangeTracker.Clear();
    }
}
