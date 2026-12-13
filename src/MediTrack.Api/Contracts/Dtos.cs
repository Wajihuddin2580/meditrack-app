using MediTrack.Api.Models;

namespace MediTrack.Api.Contracts;

public record LoginRequest(string Username, string Password);
public record LoginResponse(int UserId, string Username, string Email, string Role);

public record RegisterUserRequest(string Username, string Email, string Password, UserRole Role);

public record CreateSupplierRequest(string Name, string? ContactName, string? Phone, string? Email, string? Address);

public record CreateMedicineRequest(string Name, string Category, string UnitOfMeasure, int ReorderLevel);

public record CreateBatchRequest(int MedicineId, int SupplierId, string BatchNumber, int Quantity, DateOnly ExpiryDate);

public record CreateTransactionRequest(int BatchId, StockTransactionType Type, int Quantity, string? Note, string? PerformedBy);

public record MedicineSummaryDto(
    int Id,
    string Name,
    string Category,
    string UnitOfMeasure,
    int ReorderLevel,
    int TotalQuantity,
    bool IsLowStock);

public record BatchDto(
    int Id,
    int MedicineId,
    string MedicineName,
    int SupplierId,
    string SupplierName,
    string BatchNumber,
    int Quantity,
    DateOnly ExpiryDate,
    string Status);

public record DashboardSummaryDto(
    int TotalMedicines,
    int TotalSuppliers,
    int TotalStockUnits,
    int ExpiredBatchCount,
    int NearExpiryBatchCount,
    int LowStockMedicineCount,
    IReadOnlyList<StockTransactionDto> RecentTransactions);

public record StockTransactionDto(
    int Id,
    int MedicineId,
    string MedicineName,
    int BatchId,
    string BatchNumber,
    string Type,
    int Quantity,
    string? Note,
    string? PerformedBy,
    DateTime CreatedAt);
