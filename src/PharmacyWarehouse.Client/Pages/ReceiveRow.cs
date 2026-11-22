using System.Text.Json.Serialization;
using PharmacyWarehouse.Domain.Contracts;

namespace PharmacyWarehouse.Client.Pages;

// یک ردیف فهرست ورود جنس. فیلدهای بدون JsonIgnore پیش‌نویس localStorage را می‌سازند،
// پس با تازه‌سازی صفحه از بین نمی‌روند؛ بقیه هنگام بارگذاری از سرور تازه می‌شوند.
public sealed class ReceiveRow
{
    public Guid Key { get; set; } = Guid.NewGuid();
    public Guid ProductId { get; set; }
    public string ProductName { get; set; } = "";

    // قلم تازه که در همین ورود تعریف می‌شود (بخش ۱۵.۳ spec): ProductId خالی است و سرور قلم را در همان تراکنش می‌سازد.
    public SaveProductRequest? NewProduct { get; set; }
    public string? NewBarcode { get; set; }

    // UID جعبه‌هایی که با کد GS1 در این ردیف اسکن شدند؛ اسکن دوباره‌ی همان جعبه شمرده نمی‌شود.
    public List<string> Serials { get; set; } = [];

    [JsonIgnore] public bool IsNewProduct => NewProduct is not null;

    // null یعنی «بچ تازه».
    public Guid? BatchId { get; set; }
    public string BatchNumber { get; set; } = "";
    public string? Expiry { get; set; }
    public Guid? LocationId { get; set; }
    public string CostText { get; set; } = "";
    public int Quantity { get; set; } = 1;
    public string Note { get; set; } = "";

    [JsonIgnore] public ProductDetail? Detail { get; set; }
    [JsonIgnore] public bool ChangingLocation { get; set; }
    [JsonIgnore] public Dictionary<string, string[]> Errors { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    [JsonIgnore] public string? RowError { get; set; }

    [JsonIgnore] public BatchItem? SelectedBatch => Detail?.Batches.FirstOrDefault(b => b.Id == BatchId);
    [JsonIgnore] public bool HasError => RowError is not null || Errors.Count > 0;

    [JsonIgnore]
    public string? IncompleteReason => this switch
    {
        { Detail: null } => "جزئیات قلم در دسترس نیست",
        { NewProduct: { } product } when string.IsNullOrWhiteSpace(product.Name) => "نام قلم وارد نشده",
        { Quantity: < 1 } => "تعداد باید حداقل ۱ باشد",
        { BatchId: not null, SelectedBatch: null } => "بچ را دوباره انتخاب کنید",
        { BatchId: null } when string.IsNullOrWhiteSpace(BatchNumber) => "شماره‌ی بچ وارد نشده",
        { BatchId: null, Detail.RequiresExpiry: true } when string.IsNullOrWhiteSpace(Expiry) => "انقضا وارد نشده",
        _ => null
    };

    [JsonIgnore] public bool IsComplete => IncompleteReason is null;

    public void ClearErrors()
    {
        Errors = new(StringComparer.OrdinalIgnoreCase);
        RowError = null;
    }
}
