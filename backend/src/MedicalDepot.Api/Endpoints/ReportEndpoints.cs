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
        group.MapGet("/demand-vs-stock", DemandVsStock);
        group.MapGet("/inquiry-volume", InquiryVolumeReport);
        group.MapGet("/open-inquiries", OpenInquiriesReport);
        return app;
    }

    private static IResult Options(GetReportOptions getReportOptions) => getReportOptions.Execute().ToOk();

    private static async Task<IResult> TopInquired(GetTopInquired getTopInquired, string? range) =>
        (await getTopInquired.ExecuteAsync(range)).ToOk();

    private static async Task<IResult> DemandVsStock(GetDemandVsStock getDemandVsStock, string? range) =>
        (await getDemandVsStock.ExecuteAsync(range)).ToOk();

    private static async Task<IResult> InquiryVolumeReport(GetInquiryVolume getInquiryVolume, string? range) =>
        (await getInquiryVolume.ExecuteAsync(range)).ToOk();

    private static async Task<IResult> OpenInquiriesReport(GetOpenInquiries getOpenInquiries) =>
        (await getOpenInquiries.ExecuteAsync()).ToOk();
}
