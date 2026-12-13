using MediTrack.Api.Models;

namespace MediTrack.Api.Services;

public enum BatchExpiryStatus
{
    Valid,
    NearExpiry,
    Expired
}

public static class InventoryRules
{
    public const int DefaultNearExpiryDays = 30;

    public static bool IsExpired(DateOnly expiryDate, DateOnly today) =>
        expiryDate < today;

    public static bool IsNearExpiry(DateOnly expiryDate, DateOnly today, int thresholdDays = DefaultNearExpiryDays)
    {
        if (thresholdDays < 0)
            throw new ArgumentOutOfRangeException(nameof(thresholdDays), "Threshold days must be non-negative.");

        return expiryDate >= today && expiryDate <= today.AddDays(thresholdDays);
    }

    public static BatchExpiryStatus GetBatchStatus(
        DateOnly expiryDate,
        DateOnly today,
        int thresholdDays = DefaultNearExpiryDays)
    {
        if (IsExpired(expiryDate, today))
            return BatchExpiryStatus.Expired;

        if (IsNearExpiry(expiryDate, today, thresholdDays))
            return BatchExpiryStatus.NearExpiry;

        return BatchExpiryStatus.Valid;
    }

    public static bool IsLowStock(int totalQuantity, int reorderLevel) =>
        totalQuantity <= reorderLevel;

    public static int CalculateStockAfterTransaction(int currentQuantity, StockTransactionType type, int quantity)
    {
        if (quantity <= 0)
            throw new ArgumentOutOfRangeException(nameof(quantity), "Transaction quantity must be greater than zero.");

        return type switch
        {
            StockTransactionType.StockIn => currentQuantity + quantity,
            StockTransactionType.StockOut when quantity > currentQuantity =>
                throw new InvalidOperationException($"Insufficient stock. Available: {currentQuantity}, requested: {quantity}."),
            StockTransactionType.StockOut => currentQuantity - quantity,
            _ => throw new ArgumentOutOfRangeException(nameof(type), "Unsupported transaction type.")
        };
    }
}
