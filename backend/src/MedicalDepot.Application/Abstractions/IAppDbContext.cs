using MedicalDepot.Domain.Audit;
using MedicalDepot.Domain.Auth;
using MedicalDepot.Domain.Catalog;
using MedicalDepot.Domain.Inquiries;
using MedicalDepot.Domain.Inventory;
using MedicalDepot.Domain.Notifications;
using MedicalDepot.Domain.Purchasing;
using MedicalDepot.Domain.Sales;
using MedicalDepot.Domain.Settings;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Storage;

namespace MedicalDepot.Application.Abstractions;

/// <summary>
/// The unit of work the use cases read and write through. Implemented by the EF Core context in Infrastructure; the
/// Identity tables are deliberately not exposed (use <see cref="IIdentityService"/>).
/// </summary>
public interface IAppDbContext
{
    DbSet<Category> Categories { get; }
    DbSet<Product> Products { get; }
    DbSet<ProductPhoto> ProductPhotos { get; }
    DbSet<StockMovement> StockMovements { get; }
    DbSet<StockBatch> StockBatches { get; }
    DbSet<Inquiry> Inquiries { get; }
    DbSet<InquiryNote> InquiryNotes { get; }
    DbSet<Sale> Sales { get; }
    DbSet<SaleLine> SaleLines { get; }
    DbSet<SaleLineAllocation> SaleLineAllocations { get; }
    DbSet<CashCount> CashCounts { get; }
    DbSet<SystemSetting> SystemSettings { get; }
    DbSet<RolePermission> RolePermissions { get; }
    DbSet<AuditEntry> AuditEntries { get; }
    DbSet<NotificationRead> NotificationReads { get; }
    DbSet<Supplier> Suppliers { get; }
    DbSet<PurchaseOrder> PurchaseOrders { get; }
    DbSet<PurchaseOrderLine> PurchaseOrderLines { get; }

    ChangeTracker ChangeTracker { get; }

    EntityEntry<TEntity> Entry<TEntity>(TEntity entity) where TEntity : class;

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);

    /// <summary>Starts a database transaction; disposing it without committing rolls back.</summary>
    Task<IDbContextTransaction> BeginTransactionAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Inside a transaction, takes a row lock on the product (held until commit or rollback) so concurrent stock movements,
    /// sales, voids and product updates for the same product are serialised. It is a "no key update" lock: it does not
    /// block the key-share locks that foreign-key checks take, so inserts that merely reference the product never deadlock
    /// with it. Lock order everywhere: inquiry or purchase order rows first, then product rows in ascending id order.
    /// </summary>
    Task LockProductAsync(Guid productId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Inside a transaction, takes a row lock on the inquiry (held until commit or rollback) so a sale and a status change
    /// of the same inquiry are serialised. Take inquiry locks before any product lock (several inquiries in ascending id order).
    /// </summary>
    Task LockInquiryAsync(Guid inquiryId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Inside a transaction, takes a row lock on the purchase order (held until commit or rollback) so edits, status changes
    /// and receipts of the same order are serialised. Take it before any product lock.
    /// </summary>
    Task LockPurchaseOrderAsync(Guid purchaseOrderId, CancellationToken cancellationToken = default);

    /// <summary>Draws the next purchase order number. A number drawn is never handed out again, even if nothing is saved.</summary>
    Task<int> NextPurchaseOrderSequenceAsync(CancellationToken cancellationToken = default);
}
