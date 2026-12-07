using MedicalDepot.Api.Common;
using MedicalDepot.Application.Dashboard;
using MedicalDepot.Domain.Auth;

namespace MedicalDepot.Api.Endpoints;

public static class DashboardEndpoints
{
    public static IEndpointRouteBuilder MapDashboard(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/admin/dashboard/summary", Summary).RequirePermission(Permissions.Dashboard);
        return app;
    }

    private static async Task<IResult> Summary(GetDashboardSummary getDashboardSummary) =>
        (await getDashboardSummary.ExecuteAsync()).ToOk();
}
