namespace MediTrack.Api.Models;

public enum UserRole
{
    Administrator,
    Pharmacist
}

public enum StockTransactionType
{
    StockIn,
    StockOut
}

public class AppUser
{
    public int Id { get; set; }
    public required string Username { get; set; }
    public required string Email { get; set; }
    public required string PasswordHash { get; set; }
    public UserRole Role { get; set; } = UserRole.Pharmacist;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public class Supplier
{
    public int Id { get; set; }
    public required string Name { get; set; }
    public string? ContactName { get; set; }
    public string? Phone { get; set; }
    public string? Email { get; set; }
    public string? Address { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public ICollection<MedicineBatch> Batches { get; set; } = new List<MedicineBatch>();
}

public class Medicine
{
    public int Id { get; set; }
    public required string Name { get; set; }
    public required string Category { get; set; }
    public required string UnitOfMeasure { get; set; }
    public int ReorderLevel { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public ICollection<MedicineBatch> Batches { get; set; } = new List<MedicineBatch>();
    public ICollection<StockTransaction> Transactions { get; set; } = new List<StockTransaction>();
}

public class MedicineBatch
{
    public int Id { get; set; }
    public int MedicineId { get; set; }
    public Medicine? Medicine { get; set; }
    public int SupplierId { get; set; }
    public Supplier? Supplier { get; set; }
    public required string BatchNumber { get; set; }
    public int Quantity { get; set; }
    public DateOnly ExpiryDate { get; set; }
    public DateTime ReceivedAt { get; set; } = DateTime.UtcNow;
}

public class StockTransaction
{
    public int Id { get; set; }
    public int MedicineId { get; set; }
    public Medicine? Medicine { get; set; }
    public int BatchId { get; set; }
    public MedicineBatch? Batch { get; set; }
    public StockTransactionType Type { get; set; }
    public int Quantity { get; set; }
    public string? Note { get; set; }
    public string? PerformedBy { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
