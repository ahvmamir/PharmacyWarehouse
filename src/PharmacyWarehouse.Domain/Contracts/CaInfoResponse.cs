namespace PharmacyWarehouse.Domain.Contracts;

// صفحه‌ی «نصب گواهی روی دستگاه‌ها»: آدرس دانلود گواهی CA و QR آن.
public sealed class CaInfoResponse
{
    // false: گواهی CA یا پورت HTTP در تنظیمات سرور نیست (مثلاً سیستم توسعه)؛ Reason علت را می‌گوید.
    public bool Available { get; init; }
    public string? Reason { get; init; }

    // آدرس HTTP صفحه‌ی راهنما، مثلاً http://192.168.1.20/ca
    public string? PageUrl { get; init; }

    // QR همان آدرس، به‌صورت SVG کامل.
    public string? QrSvg { get; init; }

    // اثر انگشت SHA-256 گواهی، برای مقایسه با چیزی که گوشی نشان می‌دهد.
    public string? Fingerprint { get; init; }
    public DateTimeOffset? ExpiresAt { get; init; }
}
