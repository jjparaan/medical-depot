using MedicalDepot.Api.Common;
using MedicalDepot.Application.Inquiries;
using MedicalDepot.Domain.Auth;
using MedicalDepot.Domain.Inquiries;

namespace MedicalDepot.Api.Endpoints;

public static class InquiryEndpoints
{
    public static IEndpointRouteBuilder MapInquiries(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/inquiries", Create).AllowAnonymous().RequireRateLimiting(RateLimitPolicies.Inquiries);

        var admin = app.MapGroup("/api/admin/inquiries").RequirePermission(Permissions.Inquiries);
        admin.MapGet("/", List);
        admin.MapPut("/{id:guid}/status", UpdateStatus);
        return app;
    }

    // 201 without a Location header: a visitor has no route to read an inquiry back.
    private static async Task<IResult> Create(CreateInquiryRequest request, SubmitInquiry submitInquiry) =>
        (await submitInquiry.ExecuteAsync(request))
            .ToHttp(created => Results.Json(created, statusCode: StatusCodes.Status201Created));

    private static async Task<IResult> List(ListInquiries listInquiries, InquiryStatus? status, int page = 1, int pageSize = 20) =>
        (await listInquiries.ExecuteAsync(new InquiryQuery(status, page, pageSize))).ToOk();

    private static async Task<IResult> UpdateStatus(Guid id, UpdateInquiryStatusRequest request, UpdateInquiryStatus updateInquiryStatus) =>
        (await updateInquiryStatus.ExecuteAsync(id, request)).ToOk();
}
