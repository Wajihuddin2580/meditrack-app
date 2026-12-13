using MediTrack.Api.Models;
using MediTrack.Api.Services;

namespace MediTrack.Tests;

public class InventoryRulesTests
{
    private static readonly DateOnly Today = new(2026, 12, 13);

    [Fact]
    public void IsExpired_ReturnsTrue_WhenExpiryDateIsInThePast()
    {
        Assert.True(InventoryRules.IsExpired(Today.AddDays(-1), Today));
        Assert.False(InventoryRules.IsExpired(Today, Today));
        Assert.False(InventoryRules.IsExpired(Today.AddDays(5), Today));
    }

    [Fact]
    public void IsNearExpiry_ReturnsTrue_WithinThresholdInclusive()
    {
        Assert.True(InventoryRules.IsNearExpiry(Today, Today, 30));
        Assert.True(InventoryRules.IsNearExpiry(Today.AddDays(30), Today, 30));
        Assert.False(InventoryRules.IsNearExpiry(Today.AddDays(31), Today, 30));
        Assert.False(InventoryRules.IsNearExpiry(Today.AddDays(-1), Today, 30));
    }

    [Theory]
    [InlineData(-5, BatchExpiryStatus.Expired)]
    [InlineData(0, BatchExpiryStatus.NearExpiry)]
    [InlineData(15, BatchExpiryStatus.NearExpiry)]
    [InlineData(60, BatchExpiryStatus.Valid)]
    public void GetBatchStatus_ClassifiesCorrectly(int offsetDays, BatchExpiryStatus expected)
    {
        var result = InventoryRules.GetBatchStatus(Today.AddDays(offsetDays), Today, 30);
        Assert.Equal(expected, result);
    }

    [Theory]
    [InlineData(0, 10, true)]
    [InlineData(10, 10, true)]
    [InlineData(11, 10, false)]
    public void IsLowStock_EvaluatesReorderThreshold(int totalQty, int reorderLevel, bool expected)
    {
        Assert.Equal(expected, InventoryRules.IsLowStock(totalQty, reorderLevel));
    }

    [Fact]
    public void CalculateStockAfterTransaction_HandlesStockInAndStockOut()
    {
        Assert.Equal(60, InventoryRules.CalculateStockAfterTransaction(50, StockTransactionType.StockIn, 10));
        Assert.Equal(35, InventoryRules.CalculateStockAfterTransaction(50, StockTransactionType.StockOut, 15));
    }

    [Fact]
    public void CalculateStockAfterTransaction_Throws_WhenInsufficientStock()
    {
        Assert.Throws<InvalidOperationException>(() =>
            InventoryRules.CalculateStockAfterTransaction(5, StockTransactionType.StockOut, 10));
    }

    [Fact]
    public void CalculateStockAfterTransaction_Throws_WhenQuantityNotPositive()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            InventoryRules.CalculateStockAfterTransaction(10, StockTransactionType.StockIn, 0));
    }

    [Fact]
    public void PasswordHasher_VerifiesValidAndRejectsInvalidPassword()
    {
        var hash = PasswordHasher.Hash("S3curePharmacy!");
        Assert.True(PasswordHasher.Verify("S3curePharmacy!", hash));
        Assert.False(PasswordHasher.Verify("WrongPassword", hash));
    }
}
