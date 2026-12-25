using System.Security.Claims;
using MedicalDepot.Api.Common;
using MedicalDepot.Application.Sales;
using MedicalDepot.Domain.Auth;

namespace MedicalDepot.Api.Endpoints;

public static class CashCountEndpoints
{
    public static IEndpointRouteBuilder MapCashCounts(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/admin/cash-counts").RequirePermission(Permissions.RecordSales);
        group.MapGet("/today", Today);
        group.MapPut("/today", Save);
        // The earlier counts are for whoever runs sales, so they need Sales as well as the group's permission.
        group.MapGet("/", List).RequirePermission(Permissions.Sales);
        return app;
    }

    private static async Task<IResult> Today(GetTodaysCashCount getTodaysCashCount) =>
        (await getTodaysCashCount.ExecuteAsync()).ToOk();

    private static async Task<IResult> Save(CashCountRequest request, ClaimsPrincipal user, SaveCashCount saveCashCount) =>
        (await saveCashCount.ExecuteAsync(request, user.ToCurrentUser())).ToOk();

    private static async Task<IResult> List(
        ListCashCounts listCashCounts, string? from, string? to, int page = 1, int pageSize = 20, string? sort = null, string? dir = null) =>
        (await listCashCounts.ExecuteAsync(new CashCountsQuery(from, to, page, pageSize, sort, dir))).ToOk();
}
