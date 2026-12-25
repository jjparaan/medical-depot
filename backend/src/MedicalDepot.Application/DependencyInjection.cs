using MedicalDepot.Application.Audit;
using MedicalDepot.Application.Abstractions;
using MedicalDepot.Application.Auth;
using MedicalDepot.Application.Catalog;
using MedicalDepot.Application.Dashboard;
using MedicalDepot.Application.Inquiries;
using MedicalDepot.Application.Inventory;
using MedicalDepot.Application.Notifications;
using MedicalDepot.Application.Purchasing;
using MedicalDepot.Application.Rbac;
using MedicalDepot.Application.Reports;
using MedicalDepot.Application.Sales;
using MedicalDepot.Application.Settings;
using MedicalDepot.Application.Users;
using Microsoft.Extensions.DependencyInjection;

namespace MedicalDepot.Application;

public static class DependencyInjection
{
    /// <summary>Registers every use case (scoped, like the unit of work they use). The ports are registered by Infrastructure.</summary>
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        // Audit log
        services.AddScoped<IAuditLog, AuditLog>();
        services.AddScoped<ListAuditEntries>();
        services.AddScoped<GetAuditFilters>();

        // Auth
        services.AddScoped<Login>();
        services.AddScoped<GetMe>();

        // Catalog (public)
        services.AddScoped<ListPublicCategories>();
        services.AddScoped<ListPublicProducts>();
        services.AddScoped<GetPublicProduct>();

        // Catalog (admin)
        services.AddScoped<ListCategories>();
        services.AddScoped<CreateCategory>();
        services.AddScoped<ListProducts>();
        services.AddScoped<GetProduct>();
        services.AddScoped<CreateProduct>();
        services.AddScoped<UpdateProduct>();
        services.AddScoped<SetProductPhoto>();
        services.AddScoped<RemoveProductPhoto>();
        services.AddScoped<GetProductPhoto>();

        // Inventory
        services.AddScoped<ListStockMovements>();
        services.AddScoped<RecordStockMovement>();
        services.AddScoped<ListBatches>();
        services.AddScoped<UpdateBatch>();

        // Purchasing
        services.AddScoped<ListSuppliers>();
        services.AddScoped<CreateSupplier>();
        services.AddScoped<UpdateSupplier>();
        services.AddScoped<ListPurchaseOrders>();
        services.AddScoped<GetPurchaseOrder>();
        services.AddScoped<ListProductOptions>();
        services.AddScoped<SavePurchaseOrder>();
        services.AddScoped<ChangePurchaseOrderStatus>();
        services.AddScoped<ReceivePurchaseOrder>();

        // Inquiries
        services.AddScoped<SubmitInquiry>();
        services.AddScoped<ListInquiries>();
        services.AddScoped<UpdateInquiryStatus>();
        services.AddScoped<UpdateInquiriesStatus>();
        services.AddScoped<ListInquiryCustomers>();
        services.AddScoped<AddInquiryNote>();
        services.AddScoped<SetInquiryFollowUp>();
        services.AddScoped<GetFollowUpCount>();

        // Sales
        services.AddScoped<GetSaleDraft>();
        services.AddScoped<RecordSale>();
        services.AddScoped<RecordWalkInSale>();
        services.AddScoped<ListSales>();
        services.AddScoped<GetSale>();
        services.AddScoped<ListSaleProductOptions>();
        services.AddScoped<VoidSale>();
        services.AddScoped<ChangeSalePayment>();
        services.AddScoped<GetSalesSummary>();
        services.AddScoped<GetStoreInfo>();
        services.AddScoped<SaleIdVisibility>();
        services.AddScoped<GetTodaysCashCount>();
        services.AddScoped<SaveCashCount>();
        services.AddScoped<ListCashCounts>();

        // Dashboard
        services.AddScoped<GetDashboardSummary>();

        // Notifications (the bell)
        services.AddScoped<GetNotifications>();
        services.AddScoped<MarkNotificationsRead>();
        services.AddScoped<MarkAllNotificationsRead>();

        // Reports
        services.AddScoped<GetReportOptions>();
        services.AddScoped<GetTopInquired>();
        services.AddScoped<GetDailySales>();
        services.AddScoped<GetSalesDay>();
        services.AddScoped<GetDemandVsStock>();
        services.AddScoped<GetInquiryVolume>();
        services.AddScoped<GetOpenInquiries>();

        // Users
        services.AddScoped<ListUsers>();
        services.AddScoped<GetAssignableRoles>();
        services.AddScoped<CreateUser>();
        services.AddScoped<UpdateUser>();
        services.AddScoped<ResetUserPassword>();
        services.AddScoped<UnlockUser>();

        // System settings
        services.AddScoped<ListSettings>();
        services.AddScoped<CreateSetting>();
        services.AddScoped<UpdateSettings>();

        // Roles
        services.AddScoped<GetRoleMatrix>();
        services.AddScoped<UpdateRoleMatrix>();
        services.AddScoped<CreateRole>();
        services.AddScoped<DeleteRole>();

        return services;
    }
}
