using System.Text.Json.Serialization;
using MediTrack.Api.Contracts;
using MediTrack.Api.Data;
using MediTrack.Api.Models;
using MediTrack.Api.Services;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

builder.Services.ConfigureHttpJsonOptions(options =>
{
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter());
});

var connectionString = builder.Configuration.GetConnectionString("DefaultConnection")
    ?? Environment.GetEnvironmentVariable("DATABASE_URL")
    ?? string.Empty;

if (string.IsNullOrWhiteSpace(connectionString))
{
    builder.Logging.AddConsole();
    Console.WriteLine("WARNING: ConnectionStrings:DefaultConnection is empty. Set ConnectionStrings__DefaultConnection for Supabase or local PostgreSQL.");
}

builder.Services.AddDbContext<MediTrackDbContext>(options =>
{
    options.UseNpgsql(string.IsNullOrWhiteSpace(connectionString)
        ? "Host=localhost;Port=5432;Database=meditrack;Username=meditrack;Password=placeholder"
        : connectionString);
});

builder.Services.AddOpenApi();
builder.Services.AddCors(options =>
{
    options.AddDefaultPolicy(policy =>
        policy.AllowAnyOrigin().AllowAnyHeader().AllowAnyMethod());
});

var app = builder.Build();

app.UseCors();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

// Track basic request count for Prometheus scraping (/metrics)
long totalRequests = 0;
app.Use(async (ctx, next) =>
{
    Interlocked.Increment(ref totalRequests);
    await next();
});

// Optional schema creation + safe demo seeding when DB is configured
var autoCreate = builder.Configuration.GetValue("Database:AutoCreateSchema", true);
var seedDemo = builder.Configuration.GetValue("Database:SeedDemoData", false);
if (autoCreate && !string.IsNullOrWhiteSpace(connectionString))
{
    using var scope = app.Services.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<MediTrackDbContext>();
    var logger = scope.ServiceProvider.GetRequiredService<ILogger<Program>>();
    try
    {
        await db.Database.EnsureCreatedAsync();

        if (seedDemo && !await db.Users.AnyAsync())
        {
            var demoPassword = Environment.GetEnvironmentVariable("MEDITRACK_SEED_PASSWORD");
            if (!string.IsNullOrWhiteSpace(demoPassword))
            {
                db.Users.AddRange(
                    new AppUser { Username = "admin", Email = "admin@meditrack.local", PasswordHash = PasswordHasher.Hash(demoPassword), Role = UserRole.Administrator },
                    new AppUser { Username = "pharmacist", Email = "pharmacist@meditrack.local", PasswordHash = PasswordHasher.Hash(demoPassword), Role = UserRole.Pharmacist }
                );
                await db.SaveChangesAsync();
            }
        }
    }
    catch (Exception ex)
    {
        logger.LogWarning(ex, "Database initialization skipped or failed at startup. Check Supabase/PostgreSQL connection string.");
    }
}

// --- Health & Observability Endpoints ---
app.MapGet("/health", () => Results.Ok(new
{
    status = "healthy",
    service = "meditrack-api",
    timestamp = DateTime.UtcNow
}));

app.MapGet("/health/ready", async (MediTrackDbContext db) =>
{
    try
    {
        var canConnect = await db.Database.CanConnectAsync();
        return canConnect
            ? Results.Ok(new { status = "ready", database = "connected" })
            : Results.StatusCode(StatusCodes.Status503ServiceUnavailable);
    }
    catch (Exception ex)
    {
        return Results.Json(new { status = "unready", error = ex.Message }, statusCode: StatusCodes.Status503ServiceUnavailable);
    }
});

app.MapGet("/metrics", () =>
{
    var count = Interlocked.Read(ref totalRequests);
    var body = $"# HELP meditrack_http_requests_total Total HTTP requests handled by MediTrack API.\n" +
               $"# TYPE meditrack_http_requests_total counter\n" +
               $"meditrack_http_requests_total {count}\n";
    return Results.Text(body, "text/plain; version=0.0.4");
});

app.MapGet("/", () => Results.Ok(new
{
    name = "MediTrack API",
    description = "Smart Pharmacy Inventory & Expiry Management System",
    endpoints = new[] { "/health", "/health/ready", "/metrics", "/api/dashboard", "/api/medicines", "/api/suppliers", "/api/batches", "/api/transactions", "/api/alerts/low-stock" }
}));

// --- Auth Endpoints ---
app.MapPost("/api/auth/register", async (RegisterUserRequest req, MediTrackDbContext db) =>
{
    if (string.IsNullOrWhiteSpace(req.Username) || string.IsNullOrWhiteSpace(req.Email) || string.IsNullOrWhiteSpace(req.Password))
        return Results.BadRequest(new { error = "Username, email, and password are required." });

    var exists = await db.Users.AnyAsync(u => u.Username == req.Username || u.Email == req.Email);
    if (exists)
        return Results.Conflict(new { error = "Username or email already exists." });

    var user = new AppUser
    {
        Username = req.Username.Trim(),
        Email = req.Email.Trim().ToLowerInvariant(),
        PasswordHash = PasswordHasher.Hash(req.Password),
        Role = req.Role
    };

    db.Users.Add(user);
    await db.SaveChangesAsync();

    return Results.Created($"/api/users/{user.Id}", new LoginResponse(user.Id, user.Username, user.Email, user.Role.ToString()));
});

app.MapPost("/api/auth/login", async (LoginRequest req, MediTrackDbContext db) =>
{
    var user = await db.Users.FirstOrDefaultAsync(u => u.Username == req.Username);
    if (user is null || !PasswordHasher.Verify(req.Password, user.PasswordHash))
        return Results.Unauthorized();

    return Results.Ok(new LoginResponse(user.Id, user.Username, user.Email, user.Role.ToString()));
});

// --- Dashboard ---
app.MapGet("/api/dashboard", async (MediTrackDbContext db, int nearExpiryDays = InventoryRules.DefaultNearExpiryDays) =>
{
    var today = DateOnly.FromDateTime(DateTime.UtcNow);
    var medicines = await db.Medicines.Include(m => m.Batches).AsNoTracking().ToListAsync();
    var batches = medicines.SelectMany(m => m.Batches).ToList();
    var totalSuppliers = await db.Suppliers.CountAsync();

    var recentTransactions = await db.StockTransactions
        .Include(t => t.Medicine)
        .Include(t => t.Batch)
        .OrderByDescending(t => t.CreatedAt)
        .Take(10)
        .AsNoTracking()
        .Select(t => new StockTransactionDto(
            t.Id,
            t.MedicineId,
            t.Medicine != null ? t.Medicine.Name : string.Empty,
            t.BatchId,
            t.Batch != null ? t.Batch.BatchNumber : string.Empty,
            t.Type.ToString(),
            t.Quantity,
            t.Note,
            t.PerformedBy,
            t.CreatedAt))
        .ToListAsync();

    var summary = new DashboardSummaryDto(
        TotalMedicines: medicines.Count,
        TotalSuppliers: totalSuppliers,
        TotalStockUnits: batches.Sum(b => b.Quantity),
        ExpiredBatchCount: batches.Count(b => b.Quantity > 0 && InventoryRules.IsExpired(b.ExpiryDate, today)),
        NearExpiryBatchCount: batches.Count(b => b.Quantity > 0 && InventoryRules.IsNearExpiry(b.ExpiryDate, today, nearExpiryDays)),
        LowStockMedicineCount: medicines.Count(m => InventoryRules.IsLowStock(m.Batches.Sum(b => b.Quantity), m.ReorderLevel)),
        RecentTransactions: recentTransactions);

    return Results.Ok(summary);
});

// --- Suppliers CRUD ---
app.MapGet("/api/suppliers", async (MediTrackDbContext db) =>
    Results.Ok(await db.Suppliers.OrderBy(s => s.Name).AsNoTracking().ToListAsync()));

app.MapGet("/api/suppliers/{id:int}", async (int id, MediTrackDbContext db) =>
{
    var supplier = await db.Suppliers.AsNoTracking().FirstOrDefaultAsync(s => s.Id == id);
    return supplier is null ? Results.NotFound() : Results.Ok(supplier);
});

app.MapPost("/api/suppliers", async (CreateSupplierRequest req, MediTrackDbContext db) =>
{
    if (string.IsNullOrWhiteSpace(req.Name))
        return Results.BadRequest(new { error = "Supplier name is required." });

    var supplier = new Supplier
    {
        Name = req.Name.Trim(),
        ContactName = req.ContactName?.Trim(),
        Phone = req.Phone?.Trim(),
        Email = req.Email?.Trim(),
        Address = req.Address?.Trim()
    };

    db.Suppliers.Add(supplier);
    await db.SaveChangesAsync();
    return Results.Created($"/api/suppliers/{supplier.Id}", supplier);
});

app.MapPut("/api/suppliers/{id:int}", async (int id, CreateSupplierRequest req, MediTrackDbContext db) =>
{
    var supplier = await db.Suppliers.FindAsync(id);
    if (supplier is null) return Results.NotFound();

    supplier.Name = req.Name.Trim();
    supplier.ContactName = req.ContactName?.Trim();
    supplier.Phone = req.Phone?.Trim();
    supplier.Email = req.Email?.Trim();
    supplier.Address = req.Address?.Trim();
    await db.SaveChangesAsync();
    return Results.Ok(supplier);
});

app.MapDelete("/api/suppliers/{id:int}", async (int id, MediTrackDbContext db) =>
{
    var supplier = await db.Suppliers.FindAsync(id);
    if (supplier is null) return Results.NotFound();

    var hasBatches = await db.MedicineBatches.AnyAsync(b => b.SupplierId == id);
    if (hasBatches)
        return Results.Conflict(new { error = "Cannot delete supplier linked to existing batches." });

    db.Suppliers.Remove(supplier);
    await db.SaveChangesAsync();
    return Results.NoContent();
});

// --- Medicines CRUD ---
app.MapGet("/api/medicines", async (MediTrackDbContext db) =>
{
    var medicines = await db.Medicines
        .Include(m => m.Batches)
        .OrderBy(m => m.Name)
        .AsNoTracking()
        .ToListAsync();

    var result = medicines.Select(m =>
    {
        var total = m.Batches.Sum(b => b.Quantity);
        return new MedicineSummaryDto(m.Id, m.Name, m.Category, m.UnitOfMeasure, m.ReorderLevel, total, InventoryRules.IsLowStock(total, m.ReorderLevel));
    });

    return Results.Ok(result);
});

app.MapGet("/api/medicines/{id:int}", async (int id, MediTrackDbContext db) =>
{
    var medicine = await db.Medicines.Include(m => m.Batches).AsNoTracking().FirstOrDefaultAsync(m => m.Id == id);
    if (medicine is null) return Results.NotFound();

    var total = medicine.Batches.Sum(b => b.Quantity);
    return Results.Ok(new MedicineSummaryDto(medicine.Id, medicine.Name, medicine.Category, medicine.UnitOfMeasure, medicine.ReorderLevel, total, InventoryRules.IsLowStock(total, medicine.ReorderLevel)));
});

app.MapPost("/api/medicines", async (CreateMedicineRequest req, MediTrackDbContext db) =>
{
    if (string.IsNullOrWhiteSpace(req.Name) || string.IsNullOrWhiteSpace(req.Category) || string.IsNullOrWhiteSpace(req.UnitOfMeasure))
        return Results.BadRequest(new { error = "Name, category, and unit of measure are required." });

    if (req.ReorderLevel < 0)
        return Results.BadRequest(new { error = "Reorder level cannot be negative." });

    var medicine = new Medicine
    {
        Name = req.Name.Trim(),
        Category = req.Category.Trim(),
        UnitOfMeasure = req.UnitOfMeasure.Trim(),
        ReorderLevel = req.ReorderLevel
    };

    db.Medicines.Add(medicine);
    await db.SaveChangesAsync();
    return Results.Created($"/api/medicines/{medicine.Id}", medicine);
});

app.MapPut("/api/medicines/{id:int}", async (int id, CreateMedicineRequest req, MediTrackDbContext db) =>
{
    var medicine = await db.Medicines.FindAsync(id);
    if (medicine is null) return Results.NotFound();

    medicine.Name = req.Name.Trim();
    medicine.Category = req.Category.Trim();
    medicine.UnitOfMeasure = req.UnitOfMeasure.Trim();
    medicine.ReorderLevel = req.ReorderLevel;
    await db.SaveChangesAsync();
    return Results.Ok(medicine);
});

app.MapDelete("/api/medicines/{id:int}", async (int id, MediTrackDbContext db) =>
{
    var medicine = await db.Medicines.FindAsync(id);
    if (medicine is null) return Results.NotFound();

    db.Medicines.Remove(medicine);
    await db.SaveChangesAsync();
    return Results.NoContent();
});

// --- Batches & Expiry Endpoints ---
app.MapGet("/api/batches", async (MediTrackDbContext db, int nearExpiryDays = InventoryRules.DefaultNearExpiryDays) =>
{
    var today = DateOnly.FromDateTime(DateTime.UtcNow);
    var batches = await db.MedicineBatches
        .Include(b => b.Medicine)
        .Include(b => b.Supplier)
        .OrderBy(b => b.ExpiryDate)
        .AsNoTracking()
        .ToListAsync();

    return Results.Ok(batches.Select(b => new BatchDto(
        b.Id,
        b.MedicineId,
        b.Medicine?.Name ?? string.Empty,
        b.SupplierId,
        b.Supplier?.Name ?? string.Empty,
        b.BatchNumber,
        b.Quantity,
        b.ExpiryDate,
        InventoryRules.GetBatchStatus(b.ExpiryDate, today, nearExpiryDays).ToString())));
});

app.MapGet("/api/batches/expired", async (MediTrackDbContext db) =>
{
    var today = DateOnly.FromDateTime(DateTime.UtcNow);
    var batches = await db.MedicineBatches
        .Include(b => b.Medicine)
        .Include(b => b.Supplier)
        .Where(b => b.ExpiryDate < today && b.Quantity > 0)
        .OrderBy(b => b.ExpiryDate)
        .AsNoTracking()
        .ToListAsync();

    return Results.Ok(batches.Select(b => new BatchDto(
        b.Id, b.MedicineId, b.Medicine?.Name ?? string.Empty, b.SupplierId, b.Supplier?.Name ?? string.Empty,
        b.BatchNumber, b.Quantity, b.ExpiryDate, BatchExpiryStatus.Expired.ToString())));
});

app.MapGet("/api/batches/near-expiry", async (MediTrackDbContext db, int days = InventoryRules.DefaultNearExpiryDays) =>
{
    var today = DateOnly.FromDateTime(DateTime.UtcNow);
    var cutoff = today.AddDays(days);
    var batches = await db.MedicineBatches
        .Include(b => b.Medicine)
        .Include(b => b.Supplier)
        .Where(b => b.ExpiryDate >= today && b.ExpiryDate <= cutoff && b.Quantity > 0)
        .OrderBy(b => b.ExpiryDate)
        .AsNoTracking()
        .ToListAsync();

    return Results.Ok(batches.Select(b => new BatchDto(
        b.Id, b.MedicineId, b.Medicine?.Name ?? string.Empty, b.SupplierId, b.Supplier?.Name ?? string.Empty,
        b.BatchNumber, b.Quantity, b.ExpiryDate, BatchExpiryStatus.NearExpiry.ToString())));
});

app.MapPost("/api/batches", async (CreateBatchRequest req, MediTrackDbContext db) =>
{
    if (req.Quantity < 0)
        return Results.BadRequest(new { error = "Quantity cannot be negative." });

    var medicineExists = await db.Medicines.AnyAsync(m => m.Id == req.MedicineId);
    var supplierExists = await db.Suppliers.AnyAsync(s => s.Id == req.SupplierId);
    if (!medicineExists || !supplierExists)
        return Results.BadRequest(new { error = "Valid MedicineId and SupplierId are required." });

    var batch = new MedicineBatch
    {
        MedicineId = req.MedicineId,
        SupplierId = req.SupplierId,
        BatchNumber = req.BatchNumber.Trim(),
        Quantity = req.Quantity,
        ExpiryDate = req.ExpiryDate
    };

    db.MedicineBatches.Add(batch);
    await db.SaveChangesAsync();

    if (req.Quantity > 0)
    {
        db.StockTransactions.Add(new StockTransaction
        {
            MedicineId = req.MedicineId,
            BatchId = batch.Id,
            Type = StockTransactionType.StockIn,
            Quantity = req.Quantity,
            Note = "Initial batch intake"
        });
        await db.SaveChangesAsync();
    }

    return Results.Created($"/api/batches/{batch.Id}", batch);
});

// --- Stock Transactions ---
app.MapGet("/api/transactions", async (MediTrackDbContext db) =>
{
    var list = await db.StockTransactions
        .Include(t => t.Medicine)
        .Include(t => t.Batch)
        .OrderByDescending(t => t.CreatedAt)
        .Take(100)
        .AsNoTracking()
        .Select(t => new StockTransactionDto(
            t.Id,
            t.MedicineId,
            t.Medicine != null ? t.Medicine.Name : string.Empty,
            t.BatchId,
            t.Batch != null ? t.Batch.BatchNumber : string.Empty,
            t.Type.ToString(),
            t.Quantity,
            t.Note,
            t.PerformedBy,
            t.CreatedAt))
        .ToListAsync();

    return Results.Ok(list);
});

app.MapPost("/api/transactions", async (CreateTransactionRequest req, MediTrackDbContext db) =>
{
    var batch = await db.MedicineBatches.FindAsync(req.BatchId);
    if (batch is null) return Results.NotFound(new { error = "Batch not found." });

    try
    {
        batch.Quantity = InventoryRules.CalculateStockAfterTransaction(batch.Quantity, req.Type, req.Quantity);
    }
    catch (Exception ex) when (ex is ArgumentOutOfRangeException or InvalidOperationException)
    {
        return Results.BadRequest(new { error = ex.Message });
    }

    var tx = new StockTransaction
    {
        MedicineId = batch.MedicineId,
        BatchId = batch.Id,
        Type = req.Type,
        Quantity = req.Quantity,
        Note = req.Note?.Trim(),
        PerformedBy = req.PerformedBy?.Trim()
    };

    db.StockTransactions.Add(tx);
    await db.SaveChangesAsync();
    return Results.Created($"/api/transactions/{tx.Id}", new { tx.Id, batch.BatchNumber, newQuantity = batch.Quantity });
});

// --- Low Stock Alerts ---
app.MapGet("/api/alerts/low-stock", async (MediTrackDbContext db) =>
{
    var medicines = await db.Medicines.Include(m => m.Batches).AsNoTracking().ToListAsync();
    var alerts = medicines
        .Select(m => new
        {
            m.Id,
            m.Name,
            m.Category,
            m.ReorderLevel,
            TotalQuantity = m.Batches.Sum(b => b.Quantity)
        })
        .Where(x => InventoryRules.IsLowStock(x.TotalQuantity, x.ReorderLevel))
        .OrderBy(x => x.TotalQuantity)
        .ToList();

    return Results.Ok(alerts);
});

app.Run();
