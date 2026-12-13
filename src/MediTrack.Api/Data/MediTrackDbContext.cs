using MediTrack.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace MediTrack.Api.Data;

public class MediTrackDbContext(DbContextOptions<MediTrackDbContext> options) : DbContext(options)
{
    public DbSet<AppUser> Users => Set<AppUser>();
    public DbSet<Supplier> Suppliers => Set<Supplier>();
    public DbSet<Medicine> Medicines => Set<Medicine>();
    public DbSet<MedicineBatch> MedicineBatches => Set<MedicineBatch>();
    public DbSet<StockTransaction> StockTransactions => Set<StockTransaction>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<AppUser>(entity =>
        {
            entity.ToTable("users");
            entity.HasKey(x => x.Id);
            entity.HasIndex(x => x.Username).IsUnique();
            entity.HasIndex(x => x.Email).IsUnique();
            entity.Property(x => x.Role).HasConversion<string>();
        });

        modelBuilder.Entity<Supplier>(entity =>
        {
            entity.ToTable("suppliers");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Name).HasMaxLength(200);
        });

        modelBuilder.Entity<Medicine>(entity =>
        {
            entity.ToTable("medicines");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Name).HasMaxLength(200);
            entity.Property(x => x.Category).HasMaxLength(120);
            entity.Property(x => x.UnitOfMeasure).HasMaxLength(50);
        });

        modelBuilder.Entity<MedicineBatch>(entity =>
        {
            entity.ToTable("medicine_batches");
            entity.HasKey(x => x.Id);
            entity.HasIndex(x => new { x.MedicineId, x.BatchNumber }).IsUnique();
            entity.HasOne(x => x.Medicine)
                  .WithMany(m => m.Batches)
                  .HasForeignKey(x => x.MedicineId)
                  .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(x => x.Supplier)
                  .WithMany(s => s.Batches)
                  .HasForeignKey(x => x.SupplierId)
                  .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<StockTransaction>(entity =>
        {
            entity.ToTable("stock_transactions");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Type).HasConversion<string>();
            entity.HasOne(x => x.Medicine)
                  .WithMany(m => m.Transactions)
                  .HasForeignKey(x => x.MedicineId)
                  .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(x => x.Batch)
                  .WithMany()
                  .HasForeignKey(x => x.BatchId)
                  .OnDelete(DeleteBehavior.Cascade);
        });
    }
}
