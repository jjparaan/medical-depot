using System.Security.Claims;
using MedicalDepot.Api.Common;
using MedicalDepot.Application.Sales;
using MedicalDepot.Domain.Auth;

namespace MedicalDepot.Api.Endpoints;

public static class SalesEndpoints
{
    public static IEndpointRouteBuilder MapSales(this IEndpointRouteBuilder app)
    {
        var record = app.MapGroup("/api/admin/sales").RequirePermission(Permissions.RecordSales);
        record.MapGet("/", List);
        record.MapPost("/", Record);
        record.MapGet("/product-options", ProductOptions);
        record.MapGet("/{id:guid}", Get);

        // Also for whoever records a sale from an inquiry or reads the sales report, who may not hold record_sales; so it sits outside the group.
        app.MapGet("/api/admin/sales/store-info", StoreInfo).RequirePermission(PermissionPolicy.ReadsStoreInfo);

        var manage = app.MapGroup("/api/admin/sales").RequirePermission(Permissions.Sales);
        manage.MapGet("/summary", Summary);
        manage.MapPost("/{id:guid}/void", Void);
        manage.MapPut("/{id:guid}/payment", ChangePayment);
        return app;
    }

    private static async Task<IResult> List(
        ListSales listSales, ClaimsPrincipal user, string? period, string? source, string? search, int page = 1, int pageSize = 20,
        string? sort = null, string? dir = null, string? discount = null, string? payment = null) =>
        (await listSales.ExecuteAsync(new SalesQuery(period, source, search, page, pageSize, sort, dir, discount, payment), user.ToCurrentUser())).ToOk();

    private static async Task<IResult> StoreInfo(GetStoreInfo getStoreInfo) =>
        (await getStoreInfo.ExecuteAsync()).ToOk();

    /// <summary>201 for a new sale, 200 with the stored one when the same id was already recorded (a resend).</summary>
    private static async Task<IResult> Record(WalkInSaleRequest request, ClaimsPrincipal user, RecordWalkInSale recordWalkInSale) =>
        (await recordWalkInSale.ExecuteAsync(request, user.ToCurrentUser()))
            .ToHttp(r => r.Created ? Results.Created($"/api/admin/sales/{r.Sale.Id}", r.Sale) : Results.Ok(r.Sale));

    private static async Task<IResult> ProductOptions(ListSaleProductOptions listSaleProductOptions, string? search) =>
        (await listSaleProductOptions.ExecuteAsync(search)).ToOk();

    private static async Task<IResult> Get(Guid id, ClaimsPrincipal user, GetSale getSale) =>
        (await getSale.ExecuteAsync(id, user.ToCurrentUser())).ToOk();

    private static async Task<IResult> Void(Guid id, VoidSaleRequest request, ClaimsPrincipal user, VoidSale voidSale) =>
        (await voidSale.ExecuteAsync(id, request, user.ToCurrentUser())).ToOk();

    private static async Task<IResult> ChangePayment(Guid id, SalePaymentRequest request, ClaimsPrincipal user, ChangeSalePayment changeSalePayment) =>
        (await changeSalePayment.ExecuteAsync(id, request, user.ToCurrentUser())).ToOk();

    private static async Task<IResult> Summary(GetSalesSummary getSalesSummary, string? period) =>
        (await getSalesSummary.ExecuteAsync(period)).ToOk();
}
