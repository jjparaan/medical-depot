using MedicalDepot.Application.Abstractions;
using System.Text.Json;
using MedicalDepot.Domain.Audit;
using MedicalDepot.Domain.Auth;
using MedicalDepot.Domain.Catalog;
using MedicalDepot.Domain.Inquiries;
using MedicalDepot.Domain.Inventory;
using MedicalDepot.Domain.Notifications;
using MedicalDepot.Domain.Purchasing;
using MedicalDepot.Domain.Sales;
using MedicalDepot.Domain.Settings;
using MedicalDepot.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Storage;

namespace MedicalDepot.Infrastructure.Persistence;

public class AppDbContext(DbContextOptions<AppDbContext> options) : IdentityDbContext<AppUser>(options), IAppDbContext
{
    public DbSet<Category> Categories => Set<Category>();
    public DbSet<Product> Products => Set<Product>();
    public DbSet<ProductPhoto> ProductPhotos => Set<ProductPhoto>();
    public DbSet<StockMovement> StockMovements => Set<StockMovement>();
    public DbSet<StockBatch> StockBatches => Set<StockBatch>();
    public DbSet<Inquiry> Inquiries => Set<Inquiry>();
    public DbSet<InquiryNote> InquiryNotes => Set<InquiryNote>();
    public DbSet<Sale> Sales => Set<Sale>();
    public DbSet<SaleLine> SaleLines => Set<SaleLine>();
    public DbSet<SaleLineAllocation> SaleLineAllocations => Set<SaleLineAllocation>();
    public DbSet<CashCount> CashCounts => Set<CashCount>();
    public DbSet<SystemSetting> SystemSettings => Set<SystemSetting>();
    public DbSet<RolePermission> RolePermissions => Set<RolePermission>();
    public DbSet<AuditEntry> AuditEntries => Set<AuditEntry>();
    public DbSet<NotificationRead> NotificationReads => Set<NotificationRead>();
    public DbSet<Supplier> Suppliers => Set<Supplier>();
    public DbSet<PurchaseOrder> PurchaseOrders => Set<PurchaseOrder>();
    public DbSet<PurchaseOrderLine> PurchaseOrderLines => Set<PurchaseOrderLine>();

    private static readonly JsonSerializerOptions ChangesJson = new(JsonSerializerDefaults.Web);

    /// <summary>The EF context behind a port (there is no other implementation of <see cref="IAppDbContext"/>).</summary>
    public static AppDbContext From(IAppDbContext db) =>
        db as AppDbContext ?? throw new ArgumentException($"Expected an {nameof(AppDbContext)}.", nameof(db));

    public Task<IDbContextTransaction> BeginTransactionAsync(CancellationToken cancellationToken = default) =>
        Database.BeginTransactionAsync(cancellationToken);

    // PostgreSQL row locks, held until the surrounding transaction ends. FOR NO KEY UPDATE (not FOR UPDATE) still excludes
    // other lockers and updaters of the row, but does not conflict with the FOR KEY SHARE lock a foreign-key check takes
    // when a concurrent insert references the row (for example a public inquiry listing the product), so those inserts
    // can never deadlock with a sale or a void that holds several locks.
    public Task LockProductAsync(Guid productId, CancellationToken cancellationToken = default) =>
        Database.ExecuteSqlInterpolatedAsync($"SELECT 1 FROM \"Products\" WHERE \"Id\" = {productId} FOR NO KEY UPDATE", cancellationToken);

    public Task LockInquiryAsync(Guid inquiryId, CancellationToken cancellationToken = default) =>
        Database.ExecuteSqlInterpolatedAsync($"SELECT 1 FROM \"Inquiries\" WHERE \"Id\" = {inquiryId} FOR NO KEY UPDATE", cancellationToken);

    public Task LockPurchaseOrderAsync(Guid purchaseOrderId, CancellationToken cancellationToken = default) =>
        Database.ExecuteSqlInterpolatedAsync($"SELECT 1 FROM \"PurchaseOrders\" WHERE \"Id\" = {purchaseOrderId} FOR NO KEY UPDATE", cancellationToken);

    public async Task<int> NextPurchaseOrderSequenceAsync(CancellationToken cancellationToken = default) =>
        // Read as a list: nextval must not be wrapped in a subquery that EF composes on top.
        (await Database.SqlQueryRaw<int>("SELECT nextval('\"PurchaseOrderNumbers\"')::int AS \"Value\"").ToListAsync(cancellationToken))[0];

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        builder.Entity<AppUser>().Property(u => u.FullName).HasMaxLength(200);

        builder.Entity<Category>(e =>
        {
            e.Property(c => c.Name).HasMaxLength(100).IsRequired();
            e.Property(c => c.Slug).HasMaxLength(120).IsRequired();
            e.HasIndex(c => c.Name).IsUnique();
            e.HasIndex(c => c.Slug).IsUnique();
        });

        builder.Entity<Product>(e =>
        {
            e.Property(p => p.Sku).HasMaxLength(50).IsRequired();
            e.Property(p => p.Name).HasMaxLength(200).IsRequired();
            e.Property(p => p.Slug).HasMaxLength(260).IsRequired();
            e.Property(p => p.GenericName).HasMaxLength(200);
            e.Property(p => p.Manufacturer).HasMaxLength(200);
            e.Property(p => p.Description).HasMaxLength(4000);
            e.Property(p => p.ImageUrl).HasMaxLength(500);
            e.Property(p => p.ProductType).HasConversion<string>().HasMaxLength(30);
            e.Property(p => p.Price).HasPrecision(12, 2);
            e.Property(p => p.CostPrice).HasPrecision(12, 2);
            e.HasIndex(p => p.Sku).IsUnique();
            e.HasIndex(p => p.Slug).IsUnique();
            e.HasIndex(p => p.CategoryId);
            e.HasOne(p => p.Category).WithMany().HasForeignKey(p => p.CategoryId).OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<ProductPhoto>(e =>
        {
            e.HasKey(p => p.ProductId);
            e.Property(p => p.ContentType).HasMaxLength(20).IsRequired();
            e.HasOne<Product>().WithOne().HasForeignKey<ProductPhoto>(p => p.ProductId).OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<StockMovement>(e =>
        {
            e.Property(m => m.Reason).HasConversion<string>().HasMaxLength(20);
            e.Property(m => m.Note).HasMaxLength(500);
            e.Property(m => m.CreatedBy).HasMaxLength(200).IsRequired();
            e.HasIndex(m => m.ProductId);
            e.HasOne(m => m.Product).WithMany().HasForeignKey(m => m.ProductId).OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(m => m.BatchId);
            e.HasOne(m => m.Batch).WithMany().HasForeignKey(m => m.BatchId).OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(m => m.PurchaseOrderLineId);
            e.HasOne<PurchaseOrderLine>().WithMany().HasForeignKey(m => m.PurchaseOrderLineId).OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<Supplier>(e =>
        {
            e.Property(s => s.Name).HasMaxLength(150).IsRequired();
            e.Property(s => s.NameKey).HasMaxLength(150).IsRequired();
            e.Property(s => s.ContactPerson).HasMaxLength(100);
            e.Property(s => s.Phone).HasMaxLength(30);
            e.Property(s => s.Email).HasMaxLength(254);
            e.Property(s => s.Notes).HasMaxLength(1000);
            e.HasIndex(s => s.NameKey).IsUnique();
        });

        builder.HasSequence<int>("PurchaseOrderNumbers");

        builder.Entity<PurchaseOrder>(e =>
        {
            e.Property(o => o.Sequence).HasDefaultValueSql("nextval('\"PurchaseOrderNumbers\"')");
            e.Property(o => o.Status).HasConversion<string>().HasMaxLength(20);
            e.Property(o => o.ExpectedOn).HasColumnType("date");
            e.Property(o => o.Notes).HasMaxLength(1000);
            e.Property(o => o.CreatedBy).HasMaxLength(200).IsRequired();
            e.HasIndex(o => o.Sequence).IsUnique();
            e.HasIndex(o => o.SupplierId);
            e.HasIndex(o => new { o.Status, o.CreatedAt });
            e.HasOne(o => o.Supplier).WithMany().HasForeignKey(o => o.SupplierId).OnDelete(DeleteBehavior.Restrict);
            e.HasMany(o => o.Lines).WithOne().HasForeignKey(l => l.PurchaseOrderId).OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<PurchaseOrderLine>(e =>
        {
            e.Property(l => l.UnitCost).HasPrecision(12, 2);
            e.HasIndex(l => l.PurchaseOrderId);
            e.HasIndex(l => l.ProductId);
            e.HasOne(l => l.Product).WithMany().HasForeignKey(l => l.ProductId).OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<StockBatch>(e =>
        {
            e.Property(b => b.LotNumber).HasMaxLength(50).IsRequired();
            e.Property(b => b.LotKey).HasMaxLength(50).IsRequired();
            e.Property(b => b.ExpiryDate).HasColumnType("date");
            e.HasIndex(b => new { b.ProductId, b.LotKey }).IsUnique();
            e.HasIndex(b => b.ExpiryDate);
            e.HasOne<Product>().WithMany().HasForeignKey(b => b.ProductId).OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<SaleLineAllocation>(e =>
        {
            e.HasIndex(a => a.SaleLineId);
            e.HasOne<SaleLine>().WithMany(l => l.Allocations).HasForeignKey(a => a.SaleLineId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<StockBatch>().WithMany().HasForeignKey(a => a.BatchId).OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<Inquiry>(e =>
        {
            e.Property(i => i.CustomerName).HasMaxLength(120).IsRequired();
            e.Property(i => i.Phone).HasMaxLength(40).IsRequired();
            e.Property(i => i.Email).HasMaxLength(200);
            e.Property(i => i.Message).HasMaxLength(1000);
            e.Property(i => i.Status).HasConversion<string>().HasMaxLength(20);
            e.HasIndex(i => new { i.Status, i.CreatedAt });
            e.Property(i => i.FollowUpOn).HasColumnType("date");
            e.HasIndex(i => i.FollowUpOn);
            e.HasMany(i => i.Items).WithOne().HasForeignKey(i => i.InquiryId).OnDelete(DeleteBehavior.Cascade);
            e.HasMany(i => i.Notes).WithOne().HasForeignKey(n => n.InquiryId).OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<InquiryNote>(e =>
        {
            e.Property(n => n.Text).HasMaxLength(1000).IsRequired();
            e.Property(n => n.AuthorName).HasMaxLength(200).IsRequired();
            e.HasIndex(n => new { n.InquiryId, n.CreatedAt });
        });

        builder.Entity<SystemSetting>(e =>
        {
            e.Property(s => s.Name).HasMaxLength(100).IsRequired();
            e.Property(s => s.NormalizedName).HasMaxLength(100).IsRequired();
            e.Property(s => s.Value).HasMaxLength(500).IsRequired();
            e.Property(s => s.Remarks).HasMaxLength(500);
            e.HasIndex(s => s.NormalizedName).IsUnique();
        });

        builder.Entity<RolePermission>(e =>
        {
            e.HasKey(r => new { r.RoleName, r.Permission });
            e.Property(r => r.RoleName).HasMaxLength(256).IsRequired();
            e.Property(r => r.Permission).HasMaxLength(100).IsRequired();
        });

        builder.Entity<AuditEntry>(e =>
        {
            e.Property(a => a.ActorId).HasMaxLength(450);
            e.Property(a => a.ActorName).HasMaxLength(200);
            e.Property(a => a.Area).HasMaxLength(30).IsRequired();
            e.Property(a => a.Action).HasMaxLength(60).IsRequired();
            e.Property(a => a.Summary).HasMaxLength(500).IsRequired();
            e.Property(a => a.TargetType).HasMaxLength(40);
            e.Property(a => a.TargetId).HasMaxLength(64);
            e.Property(a => a.TargetLabel).HasMaxLength(200);
            e.Property(a => a.Username).HasMaxLength(100);
            e.Property(a => a.IpAddress).HasMaxLength(64);
            // The list of changes is stored as one jsonb document (the Application project may not reference EF Core Relational).
            e.Property(a => a.Changes)
                .HasColumnType("jsonb")
                .HasDefaultValueSql("'[]'::jsonb")
                .HasConversion(
                    v => JsonSerializer.Serialize(v, ChangesJson),
                    s => JsonSerializer.Deserialize<List<AuditChange>>(s, ChangesJson) ?? new List<AuditChange>(),
                    new ValueComparer<List<AuditChange>>(
                        (a, b) => a!.SequenceEqual(b!),
                        v => v.Aggregate(0, (hash, c) => HashCode.Combine(hash, c)),
                        v => v.ToList()));
            e.HasIndex(a => a.At).IsDescending();
            e.HasIndex(a => new { a.Area, a.At }).IsDescending(false, true);
            e.HasIndex(a => new { a.ActorId, a.At }).IsDescending(false, true);
        });

        builder.Entity<NotificationRead>(e =>
        {
            // One record per person and notification. No foreign keys (see NotificationRead): a stale record is harmless and
            // the bell's housekeeping removes it when its problem clears.
            e.HasKey(r => new { r.UserId, r.Kind, r.SubjectId });
            e.Property(r => r.UserId).IsRequired();
            e.Property(r => r.Kind).HasMaxLength(20).IsRequired();
        });

        builder.Entity<InquiryItem>(e =>
        {
            e.Property(i => i.ProductName).HasMaxLength(200).IsRequired();
            e.HasOne<Product>().WithMany().HasForeignKey(i => i.ProductId).OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<Sale>(e =>
        {
            e.ToTable(t => t.HasCheckConstraint("CK_Sales_InquiryId_Source", "(\"InquiryId\" IS NULL) = (\"Source\" <> 'Inquiry')"));
            e.HasIndex(s => new { s.SoldAt, s.Id }); // the sales list: by period, newest first
            e.Property(s => s.Status).HasConversion<string>().HasMaxLength(20);
            e.Property(s => s.Source).HasConversion<string>().HasMaxLength(20);
            e.Property(s => s.CustomerName).HasMaxLength(120);
            e.Property(s => s.DiscountType).HasConversion<string>().HasMaxLength(10);
            e.Property(s => s.DiscountName).HasMaxLength(120);
            e.Property(s => s.DiscountIdNumber).HasMaxLength(40);
            e.Property(s => s.InvoiceNumber).HasMaxLength(40);
            // A discount claim is recorded whole or not at all.
            e.ToTable(t => t.HasCheckConstraint("CK_Sales_Discount",
                "(\"DiscountType\" IS NULL) = (\"DiscountName\" IS NULL) AND (\"DiscountType\" IS NULL) = (\"DiscountIdNumber\" IS NULL)"));
            e.Property(s => s.PaymentMethod).HasConversion<string>().HasMaxLength(20);
            e.Property(s => s.PaymentReference).HasMaxLength(60);
            // A reference belongs to a payment that leaves one behind: never to cash, nor to no method at all.
            e.ToTable(t => t.HasCheckConstraint("CK_Sales_PaymentReference",
                "\"PaymentReference\" IS NULL OR (\"PaymentMethod\" IS NOT NULL AND \"PaymentMethod\" <> 'Cash')"));
            e.Property(s => s.SoldBy).HasMaxLength(200).IsRequired();
            e.Property(s => s.VoidedBy).HasMaxLength(200);
            e.Property(s => s.VoidReason).HasMaxLength(500);
            // An inquiry has at most one completed sale at a time; it may be sold again after a void.
            // Sales without an inquiry are not limited: nulls never collide in the index.
            e.HasIndex(s => s.InquiryId).IsUnique().HasFilter("\"Status\" = 'Completed'");
            e.HasOne<Inquiry>().WithMany(i => i.Sales).HasForeignKey(s => s.InquiryId).OnDelete(DeleteBehavior.Restrict);
            e.HasMany(s => s.Lines).WithOne().HasForeignKey(l => l.SaleId).OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<CashCount>(e =>
        {
            e.Property(c => c.Date).HasColumnType("date");
            e.HasIndex(c => c.Date).IsUnique();
            e.Property(c => c.Attempt).IsConcurrencyToken();
            e.Property(c => c.Coins).HasPrecision(18, 2);
            e.Property(c => c.StartingCash).HasPrecision(18, 2);
            e.Property(c => c.CashOut).HasPrecision(18, 2);
            e.Property(c => c.CashOutReason).HasMaxLength(200);
            e.Property(c => c.CashSales).HasPrecision(18, 2);
            e.Property(c => c.Refunds).HasPrecision(18, 2);
            e.Property(c => c.CountedBy).HasMaxLength(200).IsRequired();
        });

        builder.Entity<SaleLine>(e =>
        {
            e.Property(l => l.ProductName).HasMaxLength(200).IsRequired();
            e.Property(l => l.UnitPrice).HasPrecision(12, 2);
            e.Property(l => l.UnitCost).HasPrecision(12, 2);
            e.Property(l => l.VatRemoved).HasPrecision(18, 2).HasDefaultValue(0m);
            e.Property(l => l.DiscountAmount).HasPrecision(18, 2).HasDefaultValue(0m);
            e.HasIndex(l => l.SaleId);
            e.HasOne<Product>().WithMany().HasForeignKey(l => l.ProductId).OnDelete(DeleteBehavior.Restrict);
        });
    }
}
