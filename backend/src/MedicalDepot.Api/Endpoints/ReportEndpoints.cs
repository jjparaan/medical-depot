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
        // Cost and profit are shown, so these need Sales as well as the group's Reports.
        group.MapGet("/sales", DailySales).RequirePermission(Permissions.Sales);
        group.MapGet("/sales/{day}", SalesDay).RequirePermission(Permissions.Sales);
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

    private static async Task<IResult> DailySales(GetDailySales getDailySales, string? from, string? to) =>
        (await getDailySales.ExecuteAsync(from, to)).ToOk();

    private static async Task<IResult> SalesDay(string day, GetSalesDay getSalesDay) =>
        (await getSalesDay.ExecuteAsync(day)).ToOk();
}
