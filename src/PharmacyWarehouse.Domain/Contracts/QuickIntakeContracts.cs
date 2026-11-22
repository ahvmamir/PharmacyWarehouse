namespace PharmacyWarehouse.Domain.Contracts;

public sealed record QuickIntakeRequest(bool IsReceipt, string? Text, byte[]? Photo);
public sealed record QuickIntakeCreated(Guid Id);
public sealed record QuickIntakeItem(Guid Id, bool IsReceipt, DateTime CreatedAtUtc, string UserName,
    string? Text, bool HasPhoto, DateTime? ReviewedAtUtc, bool Rejected, string? ReviewNote, bool AwaitingReceiptReview);
public sealed record QuickIntakeReject(string? Reason);
public sealed record QuickIntakeRetention(int Days);
