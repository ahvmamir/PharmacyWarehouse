using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using PharmacyWarehouse.Domain.Contracts;
using PharmacyWarehouse.Domain.Import;
using PharmacyWarehouse.Domain.Stock;
using PharmacyWarehouse.Domain.Storage;

namespace PharmacyWarehouse.Api.Data;

public class WarehouseDbContext : IdentityDbContext<AppUser, IdentityRole<Guid>, Guid>
{
    public WarehouseDbContext(DbContextOptions<WarehouseDbContext> options) : base(options)
    {
    }

    public DbSet<StorageLocation> StorageLocations => Set<StorageLocation>();
    public DbSet<ProductCategory> ProductCategories => Set<ProductCategory>();
    public DbSet<Product> Products => Set<Product>();
    public DbSet<ProductBarcode> ProductBarcodes => Set<ProductBarcode>();
    public DbSet<Batch> Batches => Set<Batch>();
    public DbSet<StockMovement> StockMovements => Set<StockMovement>();
    public DbSet<Withdrawal> Withdrawals => Set<Withdrawal>();
    public DbSet<QuickIntake> QuickIntakes => Set<QuickIntake>();
    public DbSet<Receipt> Receipts => Set<Receipt>();
    public DbSet<ReceiptLine> ReceiptLines => Set<ReceiptLine>();
    public DbSet<StocktakePeriod> StocktakePeriods => Set<StocktakePeriod>();
    public DbSet<StocktakePeriodLocation> StocktakePeriodLocations => Set<StocktakePeriodLocation>();
    public DbSet<StocktakePeriodCategory> StocktakePeriodCategories => Set<StocktakePeriodCategory>();
    public DbSet<Stocktake> Stocktakes => Set<Stocktake>();
    public DbSet<StocktakeCount> StocktakeCounts => Set<StocktakeCount>();
    public DbSet<MisplacedCount> MisplacedCounts => Set<MisplacedCount>();
    public DbSet<CatalogItem> CatalogItems => Set<CatalogItem>();
    public DbSet<CatalogImport> CatalogImports => Set<CatalogImport>();
    public DbSet<AppSetting> AppSettings => Set<AppSetting>();
    public DbSet<AuditEntry> AuditEntries => Set<AuditEntry>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        builder.Entity<QuickIntake>(item =>
        {
            item.Property(x => x.ReviewedAtUtc).IsConcurrencyToken();
            item.Property(x => x.StockRecordId).IsConcurrencyToken();
            item.HasIndex(x => x.ReviewedAtUtc);
            item.HasIndex(x => new { x.UserId, x.CreatedAtUtc });
            item.HasIndex(x => x.StockRecordId).IsUnique();
        });

        builder.Entity<StorageLocation>(location =>
        {
            location.Property(l => l.Name).IsRequired().HasMaxLength(LocationTree.MaxName);
            location.Property(l => l.NameKey).IsRequired().HasMaxLength(LocationTree.MaxName);
            location.Property(l => l.ParentKey).IsRequired().HasMaxLength(36);
            location.Property(l => l.Version).IsConcurrencyToken();
            location.HasOne<StorageLocation>().WithMany().HasForeignKey(l => l.ParentId).OnDelete(DeleteBehavior.Restrict);
            location.HasIndex(l => new { l.ParentKey, l.NameKey }).IsUnique();
        });

        builder.Entity<Product>(product =>
        {
            product.Property(p => p.Name).IsRequired().HasMaxLength(ProductRules.MaxName);
            product.Property(p => p.NameKey).IsRequired().HasMaxLength(ProductRules.MaxName);
            product.Property(p => p.Brand).HasMaxLength(ProductRules.MaxBrand);
            product.Property(p => p.BrandKey).IsRequired().HasMaxLength(ProductRules.MaxBrand);
            product.Property(p => p.PackDescription).HasMaxLength(ProductRules.MaxPack);
            product.Property(p => p.PackKey).IsRequired().HasMaxLength(ProductRules.MaxPack);
            product.Property(p => p.SearchText).IsRequired();
            product.Property(p => p.Version).IsConcurrencyToken();
            product.HasOne<StorageLocation>().WithMany().HasForeignKey(p => p.LocationId).OnDelete(DeleteBehavior.Restrict);
            product.HasOne<ProductCategory>().WithMany().HasForeignKey(p => p.CategoryId).OnDelete(DeleteBehavior.Restrict);
            product.HasIndex(p => new { p.NameKey, p.BrandKey, p.PackKey }).IsUnique();
        });

        builder.Entity<ProductCategory>(category =>
        {
            category.Property(c => c.Name).IsRequired().HasMaxLength(CategoryRules.MaxName);
            category.Property(c => c.NameKey).IsRequired().HasMaxLength(CategoryRules.MaxName);
            category.Property(c => c.Version).IsConcurrencyToken();
            category.HasIndex(c => c.NameKey).IsUnique();
        });

        builder.Entity<ProductBarcode>(barcode =>
        {
            barcode.Property(b => b.Code).IsRequired().HasMaxLength(ProductRules.MaxCode);
            barcode.Property(b => b.CodeKey).IsRequired().HasMaxLength(ProductRules.MaxCode);
            barcode.Property(b => b.Version).IsConcurrencyToken();
            barcode.HasOne<Product>().WithMany().HasForeignKey(b => b.ProductId).OnDelete(DeleteBehavior.Restrict);
            barcode.HasIndex(b => b.CodeKey).IsUnique();
        });

        builder.Entity<Batch>(batch =>
        {
            batch.ToTable(t => t.HasCheckConstraint("CK_Batches_OnHand", "OnHand >= 0"));
            batch.Property(b => b.BatchNumber).IsRequired().HasMaxLength(ProductRules.MaxBatch);
            batch.Property(b => b.BatchKey).IsRequired().HasMaxLength(ProductRules.MaxBatch);
            batch.Property(b => b.ExpiryPrecision).HasConversion<string>().HasMaxLength(10);
            batch.Property(b => b.ExpiryCalendar).HasConversion<string>().HasMaxLength(10);
            batch.Property(b => b.Version).IsConcurrencyToken();
            batch.HasOne<Product>().WithMany().HasForeignKey(b => b.ProductId).OnDelete(DeleteBehavior.Restrict);
            batch.HasOne<StorageLocation>().WithMany().HasForeignKey(b => b.LocationId).OnDelete(DeleteBehavior.Restrict);
            batch.HasIndex(b => new { b.ProductId, b.BatchKey }).IsUnique();
            batch.HasIndex(b => b.LocationId);
        });

        builder.Entity<StockMovement>(movement =>
        {
            movement.Property(m => m.Kind).HasConversion<string>().HasMaxLength(20);
            movement.Property(m => m.Note).HasMaxLength(ProductRules.MaxNote);
            movement.HasOne<Batch>().WithMany().HasForeignKey(m => m.BatchId).OnDelete(DeleteBehavior.Restrict);
            movement.HasOne<StockMovement>().WithMany().HasForeignKey(m => m.ReversesId).OnDelete(DeleteBehavior.Restrict);
            movement.HasIndex(m => new { m.BatchId, m.AtUtc });
            // هر حرکت حداکثر یک بار برگشت می‌خورد و هر شمارش حداکثر یک اصلاح دارد؛ درخواست هم‌زمان دوم در دیتابیس رد می‌شود.
            movement.HasIndex(m => m.ReversesId).IsUnique().HasFilter("\"ReversesId\" IS NOT NULL");
            movement.HasIndex(m => m.StocktakeCountId).IsUnique().HasFilter("\"StocktakeCountId\" IS NOT NULL");
        });

        builder.Entity<Withdrawal>(withdrawal =>
        {
            withdrawal.Property(w => w.Status).HasConversion<string>().HasMaxLength(10);
            withdrawal.Property(w => w.ReviewNote).HasMaxLength(Withdrawal.MaxReviewNote);
            withdrawal.Property(w => w.Version).IsConcurrencyToken();
            withdrawal.HasOne<Product>().WithMany().HasForeignKey(w => w.ProductId).OnDelete(DeleteBehavior.Restrict);
            withdrawal.HasIndex(w => new { w.UserId, w.OccurredAtUtc });
            withdrawal.HasIndex(w => new { w.Status, w.AtUtc });
        });

        builder.Entity<StockMovement>().HasOne<Withdrawal>().WithMany().HasForeignKey(m => m.WithdrawalId).OnDelete(DeleteBehavior.Restrict);

        builder.Entity<Receipt>(receipt =>
        {
            receipt.Property(r => r.Status).HasConversion<string>().HasMaxLength(10);
            receipt.Property(r => r.Note).HasMaxLength(Receipt.MaxNote);
            receipt.Property(r => r.ReviewNote).HasMaxLength(Receipt.MaxNote);
            receipt.Property(r => r.Version).IsConcurrencyToken();
            receipt.HasIndex(r => new { r.Status, r.AtUtc });
            receipt.HasIndex(r => new { r.UserId, r.AtUtc });
        });

        builder.Entity<ReceiptLine>(line =>
        {
            line.Property(l => l.Version).IsConcurrencyToken();
            line.HasOne<Receipt>().WithMany().HasForeignKey(l => l.ReceiptId).OnDelete(DeleteBehavior.Restrict);
            line.HasOne<Product>().WithMany().HasForeignKey(l => l.ProductId).OnDelete(DeleteBehavior.Restrict);
            line.HasOne<Batch>().WithMany().HasForeignKey(l => l.BatchId).OnDelete(DeleteBehavior.Restrict);
            line.HasOne<StockMovement>().WithMany().HasForeignKey(l => l.MovementId).OnDelete(DeleteBehavior.Restrict);
            line.HasIndex(l => l.ReceiptId);
            line.HasIndex(l => l.ProductId);
            line.HasIndex(l => l.BatchId);
        });

        builder.Entity<StocktakePeriod>(period =>
        {
            period.Property(p => p.Name).IsRequired().HasMaxLength(StocktakeRules.MaxPeriodName);
            period.Property(p => p.Version).IsConcurrencyToken();
            period.HasIndex(p => p.ClosedAtUtc);
        });
        builder.Entity<StocktakePeriodLocation>(scope =>
        {
            scope.Property(s => s.Version).IsConcurrencyToken();
            scope.HasOne<StocktakePeriod>().WithMany().HasForeignKey(s => s.PeriodId).OnDelete(DeleteBehavior.Restrict);
            scope.HasOne<StorageLocation>().WithMany().HasForeignKey(s => s.LocationId).OnDelete(DeleteBehavior.Restrict);
            scope.HasIndex(s => new { s.PeriodId, s.LocationId }).IsUnique();
        });
        builder.Entity<StocktakePeriodCategory>(scope =>
        {
            scope.Property(s => s.Version).IsConcurrencyToken();
            scope.HasOne<StocktakePeriod>().WithMany().HasForeignKey(s => s.PeriodId).OnDelete(DeleteBehavior.Restrict);
            scope.HasOne<ProductCategory>().WithMany().HasForeignKey(s => s.CategoryId).OnDelete(DeleteBehavior.Restrict);
            scope.HasIndex(s => new { s.PeriodId, s.CategoryId }).IsUnique();
        });

        builder.Entity<Stocktake>(stocktake =>
        {
            stocktake.Property(s => s.Version).IsConcurrencyToken();
            // پیش‌فرض ستون برای ردیف‌های پیش از دوره‌بندی است؛ کد همیشه PeriodId را خودش می‌دهد.
            stocktake.Property(s => s.PeriodId).HasDefaultValue(StocktakePeriod.LegacyId);
            stocktake.HasOne<StocktakePeriod>().WithMany().HasForeignKey(s => s.PeriodId).OnDelete(DeleteBehavior.Restrict);
            stocktake.HasOne<ProductCategory>().WithMany().HasForeignKey(s => s.CategoryId).OnDelete(DeleteBehavior.Restrict);
            stocktake.HasOne<StorageLocation>().WithMany().HasForeignKey(s => s.LocationId).OnDelete(DeleteBehavior.Restrict);
            // دو نوبت باز روی یک محل ممکن نیست؛ هم‌پوشانی با والد و فرزند را endpoint می‌سنجد.
            stocktake.HasIndex(s => s.LocationId).IsUnique().HasFilter("\"ClosedAtUtc\" IS NULL").HasDatabaseName("IX_Stocktakes_OpenLocation");
            stocktake.HasIndex(s => s.ClosedAtUtc);
        });

        builder.Entity<StocktakeCount>(count =>
        {
            count.Property(c => c.Version).IsConcurrencyToken();
            count.HasOne<Stocktake>().WithMany().HasForeignKey(c => c.StocktakeId).OnDelete(DeleteBehavior.Restrict);
            count.HasOne<Batch>().WithMany().HasForeignKey(c => c.BatchId).OnDelete(DeleteBehavior.Restrict);
            count.HasOne<StockMovement>().WithMany().HasForeignKey(c => c.AdjustmentId).OnDelete(DeleteBehavior.Restrict);
            count.HasIndex(c => new { c.BatchId, c.AtUtc });
            count.Property(c => c.DismissNote).HasMaxLength(ProductRules.MaxNote);
            count.HasIndex(c => c.StocktakeId);
        });

        builder.Entity<StockMovement>().HasOne<StocktakeCount>().WithMany().HasForeignKey(m => m.StocktakeCountId).OnDelete(DeleteBehavior.Restrict);

        builder.Entity<MisplacedCount>(found =>
        {
            found.Property(f => f.Version).IsConcurrencyToken();
            found.Property(f => f.Resolution).HasConversion<string>().HasMaxLength(10);
            found.HasOne<Stocktake>().WithMany().HasForeignKey(f => f.StocktakeId).OnDelete(DeleteBehavior.Restrict);
            found.HasOne<Batch>().WithMany().HasForeignKey(f => f.BatchId).OnDelete(DeleteBehavior.Restrict);
            found.HasOne<StorageLocation>().WithMany().HasForeignKey(f => f.FoundAtLocationId).OnDelete(DeleteBehavior.Restrict);
            found.HasIndex(f => f.StocktakeId);
            found.HasIndex(f => new { f.BatchId, f.AtUtc });
        });

        builder.Entity<CatalogItem>(item =>
        {
            item.Property(c => c.Gtin).IsRequired().HasMaxLength(14);
            item.Property(c => c.Irc).HasMaxLength(CatalogCsvReader.MaxText);
            item.Property(c => c.GenericCode).HasMaxLength(CatalogCsvReader.MaxText);
            item.Property(c => c.GenericName).HasMaxLength(CatalogCsvReader.MaxText);
            item.Property(c => c.BrandName).HasMaxLength(CatalogCsvReader.MaxText);
            item.Property(c => c.PersianBrandName).HasMaxLength(CatalogCsvReader.MaxText);
            item.Property(c => c.LicenseOwner).HasMaxLength(CatalogCsvReader.MaxText);
            item.Property(c => c.Producer).HasMaxLength(CatalogCsvReader.MaxText);
            item.Property(c => c.ProducerCountry).HasMaxLength(CatalogCsvReader.MaxText);
            item.Property(c => c.SearchKey).IsRequired();
            // GTIN در فایل ممکن است تکراری باشد (یکتایی دیده نشده)؛ نمایه غیریکتا است.
            item.HasIndex(c => c.Gtin);
            item.HasIndex(c => c.SearchKey);
        });

        builder.Entity<CatalogImport>(import =>
        {
            import.Property(i => i.FileName).IsRequired().HasMaxLength(CatalogImport.MaxFileName);
            import.Property(i => i.Version).IsConcurrencyToken();
            import.HasIndex(i => i.AtUtc);
        });

        builder.Entity<AppSetting>(setting =>
        {
            setting.Property(s => s.Key).IsRequired().HasMaxLength(AppSetting.MaxKey);
            setting.Property(s => s.Value).IsRequired().HasMaxLength(AppSetting.MaxValue);
            setting.Property(s => s.Version).IsConcurrencyToken();
            setting.HasIndex(s => s.Key).IsUnique();
            setting.HasData(
                new AppSetting { Id = new Guid("6f3b1c52-0a11-4d7e-9c10-3a5e7d210001"), Key = DashboardRules.NearMonthsKey, Value = "3" },
                new AppSetting { Id = new Guid("6f3b1c52-0a11-4d7e-9c10-3a5e7d210002"), Key = DashboardRules.FarMonthsKey, Value = "6" });
        });

        builder.Entity<AuditEntry>(entry =>
        {
            entry.Property(a => a.UserName).IsRequired().HasMaxLength(256);
            entry.Property(a => a.EntityType).IsRequired().HasMaxLength(20);
            entry.Property(a => a.EntityLabel).HasMaxLength(50);
            entry.Property(a => a.Action).IsRequired().HasMaxLength(20);
            entry.Property(a => a.Field).HasMaxLength(50);
            entry.Property(a => a.Reason).HasMaxLength(AuditEntry.MaxReason);
            entry.HasIndex(a => new { a.SubjectId, a.AtUtc });
            entry.HasIndex(a => a.EntityId);
        });
    }
}
