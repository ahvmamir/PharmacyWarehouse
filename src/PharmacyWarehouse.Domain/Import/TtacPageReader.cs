using System.Text.Json;

namespace PharmacyWarehouse.Domain.Import;

// یک صفحه‌ی پاسخ /api/Search/ByLetter سامانه‌ی TTAC (بخش ۱۵.۴ spec).
// Items: هر رکورد به‌صورت نام فیلد ← متن خام؛ فیلدهای تودرتو (مثل تصویر) نادیده گرفته می‌شوند.
public sealed record TtacPage(int RecordsTotal, IReadOnlyList<IReadOnlyDictionary<string, string?>> Items);

public static class TtacPageReader
{
    // سقف‌ها جلوی پاسخ غیرعادی را می‌گیرند؛ صفحه‌ی واقعی ۱۰ رکورد دارد.
    public const int MaxItemsPerPage = 200;
    private static readonly JsonDocumentOptions Options = new() { MaxDepth = 8 };

    // null یعنی پاسخ قالب مورد انتظار را ندارد یا IsSuccess نادرست است؛ فراخواننده کل دریافت را لغو می‌کند.
    public static TtacPage? Parse(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json, Options);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return null;
            if (!root.TryGetProperty("IsSuccess", out var ok) || ok.ValueKind != JsonValueKind.True) return null;
            if (!root.TryGetProperty("RecordsTotal", out var totalElement) || !totalElement.TryGetInt32(out var total) || total < 0) return null;
            if (!root.TryGetProperty("Data", out var data) || data.ValueKind != JsonValueKind.Object) return null;
            if (!data.TryGetProperty("$values", out var values) || values.ValueKind != JsonValueKind.Array) return null;
            if (values.GetArrayLength() > MaxItemsPerPage) return null;

            var items = new List<IReadOnlyDictionary<string, string?>>();
            foreach (var value in values.EnumerateArray())
            {
                if (value.ValueKind != JsonValueKind.Object) return null;
                var fields = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
                foreach (var property in value.EnumerateObject())
                {
                    fields[property.Name] = property.Value.ValueKind switch
                    {
                        JsonValueKind.String => property.Value.GetString(),
                        JsonValueKind.Number => property.Value.GetRawText(),
                        JsonValueKind.True => "TRUE",
                        JsonValueKind.False => "FALSE",
                        _ => null
                    };
                }

                items.Add(fields);
            }

            return new TtacPage(total, items);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
