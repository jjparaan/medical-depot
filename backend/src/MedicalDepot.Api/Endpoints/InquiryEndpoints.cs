using System.Security.Claims;
using MedicalDepot.Api.Common;
using MedicalDepot.Application.Inquiries;
using MedicalDepot.Application.Sales;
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
        admin.MapGet("/customers", ListCustomers);
        admin.MapGet("/follow-up-count", FollowUpCount); // before the {id:guid} routes
        admin.MapPut("/status", UpdateManyStatus);
        admin.MapPut("/{id:guid}/status", UpdateStatus);
        admin.MapPost("/{id:guid}/notes", AddNote);
        admin.MapPut("/{id:guid}/follow-up", SetFollowUp);
        admin.MapGet("/{id:guid}/sale-draft", SaleDraft);
        admin.MapPost("/{id:guid}/sale", RecordSaleHandler);
        return app;
    }

    // 201 without a Location header: a visitor has no route to read an inquiry back.
    private static async Task<IResult> Create(CreateInquiryRequest request, SubmitInquiry submitInquiry) =>
        (await submitInquiry.ExecuteAsync(request))
            .ToHttp(created => Results.Json(created, statusCode: StatusCodes.Status201Created));

    private static async Task<IResult> List(
        ListInquiries listInquiries, SaleIdVisibility ids, ClaimsPrincipal user, InquiryStatus? status, string? search, string? followUp,
        int page = 1, int pageSize = 20) =>
        (await listInquiries.ExecuteAsync(new InquiryQuery(status, page, pageSize, search, IsDue(followUp))))
            .ToHttp(result => Results.Ok(result with { Items = result.Items.Select(i => ids.Apply(i, user.ToCurrentUser())).ToList() }));

    private static async Task<IResult> ListCustomers(
        ListInquiryCustomers listInquiryCustomers, SaleIdVisibility ids, ClaimsPrincipal user, InquiryStatus? status, string? search,
        string? followUp, int page = 1, int pageSize = 20) =>
        (await listInquiryCustomers.ExecuteAsync(new InquiryCustomerQuery(status, search, page, pageSize, IsDue(followUp))))
            .ToHttp(result => Results.Ok(result with
            {
                Items = result.Items
                    .Select(c => c with { Inquiries = c.Inquiries.Select(i => ids.Apply(i, user.ToCurrentUser())).ToList() })
                    .ToList(),
            }));

    /// <summary><c>followUp=due</c> (any case) asks for the inquiries due for a call; any other value is ignored.</summary>
    private static bool IsDue(string? followUp) => string.Equals(followUp, "due", StringComparison.OrdinalIgnoreCase);

    private static async Task<IResult> FollowUpCount(GetFollowUpCount getFollowUpCount) =>
        (await getFollowUpCount.ExecuteAsync()).ToOk();

    private static async Task<IResult> UpdateManyStatus(
        UpdateInquiriesStatusRequest request, UpdateInquiriesStatus updateInquiriesStatus) =>
        (await updateInquiriesStatus.ExecuteAsync(request)).ToOk();

    private static async Task<IResult> UpdateStatus(
        Guid id, UpdateInquiryStatusRequest request, ClaimsPrincipal user, SaleIdVisibility ids, UpdateInquiryStatus updateInquiryStatus) =>
        (await updateInquiryStatus.ExecuteAsync(id, request)).ToHttp(i => Results.Ok(ids.Apply(i, user.ToCurrentUser())));

    private static async Task<IResult> SaleDraft(Guid id, GetSaleDraft getSaleDraft) =>
        (await getSaleDraft.ExecuteAsync(id)).ToOk();

    // 201 without a Location header: reading the sale back needs record_sales, which this caller may not hold (the inquiry carries it).
    private static async Task<IResult> RecordSaleHandler(Guid id, RecordSaleRequest request, ClaimsPrincipal user, RecordSale recordSale) =>
        (await recordSale.ExecuteAsync(id, request, user.ToCurrentUser()))
            .ToHttp(sale => Results.Json(sale, statusCode: StatusCodes.Status201Created));

    // 201 without a Location header: there is no route to read a single note back (the inquiry carries them).
    private static async Task<IResult> AddNote(Guid id, AddInquiryNoteRequest request, ClaimsPrincipal user, AddInquiryNote addInquiryNote) =>
        (await addInquiryNote.ExecuteAsync(id, request, user.ToCurrentUser()))
            .ToHttp(note => Results.Json(note, statusCode: StatusCodes.Status201Created));

    private static async Task<IResult> SetFollowUp(
        Guid id, SetInquiryFollowUpRequest request, ClaimsPrincipal user, SaleIdVisibility ids, SetInquiryFollowUp setInquiryFollowUp) =>
        (await setInquiryFollowUp.ExecuteAsync(id, request)).ToHttp(i => Results.Ok(ids.Apply(i, user.ToCurrentUser())));
}
