using System.Globalization;

namespace PharmacyWarehouse.Domain.Import;

// اعتبارسنجی مشترک ردیف مرجع برای هر دو منبع (فایل CSV و API سامانه‌ی TTAC، بخش ۱۵.۴ spec).
// cell نام ستون را می‌گیرد (همان نام سرستون CSV که با نام فیلد JSON سامانه یکی است) و متن خام را برمی‌گرداند.
public sealed class CatalogRowCollector
{
    private readonly List<CatalogRow> _rows = [];
    private readonly HashSet<string> _seen = new(StringComparer.Ordinal);
    private int _empty, _invalid, _duplicate;

    public int Count => _rows.Count;

    public void AddEmpty() => _empty++;

    public void Add(Func<string, string?> cell)
    {
        string? Cell(string column) => CatalogCsvReader.Text(cell(column));

        if (CatalogCsvReader.NormalizeGtin(Cell("GTIN")) is not { } gtin) { _invalid++; return; }
        if (!_seen.Add(gtin)) _duplicate++;

        _rows.Add(new CatalogRow(
            Cell("Irc"), gtin, Cell("GenericCode"), Cell("DrugGenericName"), Cell("BrandName"), Cell("PersianBrandName"),
            Cell("LicenseOwnerCompanyName"), Cell("ProducerCompanyName"), Cell("ProducerCountryName"),
            int.TryParse(Cell("PackageCount"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var pack) && pack > 0 ? pack : null,
            long.TryParse(Cell("ConsumerPrice"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var price) && price >= 0 ? price : null,
            string.Equals(Cell("IsTemporaryIRC"), "TRUE", StringComparison.OrdinalIgnoreCase)));
    }

    public CatalogReadResult Result() => new(_rows, _empty, _invalid, _duplicate, null);
}
