using MedicalDepot.Api.Common;
using MedicalDepot.Application.Reports;
using MedicalDepot.Domain.Auth;

namespace MedicalDepot.Api.Endpoints;

public static class ReportEndpoints
{
    public static IEndpointRouteBuilder MapReports(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/admin/reports").RequirePermission(Permissions.Reports);
        group.MapGet("/options", Options);
        group.MapGet("/top-inquired", TopInquired);
        return app;
    }

    private static IResult Options(GetReportOptions getReportOptions) => getReportOptions.Execute().ToOk();

    private static async Task<IResult> TopInquired(GetTopInquired getTopInquired, string? range) =>
        (await getTopInquired.ExecuteAsync(range)).ToOk();
}
