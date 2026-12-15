using System.Security.Claims;
using MedicalDepot.Api.Common;
using MedicalDepot.Application.Sales;
using MedicalDepot.Domain.Auth;

namespace MedicalDepot.Api.Endpoints;

public static class SalesEndpoints
{
    public static IEndpointRouteBuilder MapSales(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/admin/sales").RequirePermission(Permissions.Sales);
        group.MapGet("/summary", Summary);
        group.MapPost("/{id:guid}/void", Void);
        return app;
    }

    private static async Task<IResult> Void(Guid id, VoidSaleRequest request, ClaimsPrincipal user, VoidSale voidSale) =>
        (await voidSale.ExecuteAsync(id, request, user.ToCurrentUser())).ToOk();

    private static async Task<IResult> Summary(GetSalesSummary getSalesSummary, string? period) =>
        (await getSalesSummary.ExecuteAsync(period)).ToOk();
}
