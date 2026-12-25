using System.Net;
using MedicalDepot.Application.Inquiries;
using MedicalDepot.Application.Sales;
using MedicalDepot.Domain.Auth;
using MedicalDepot.Domain.Inquiries;
using Microsoft.EntityFrameworkCore;

namespace MedicalDepot.Api.Tests;

public class InquiryFollowUpCloseTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static readonly DateOnly FollowUp = new(2026, 12, 28);

    private static string StatusUrl(Guid inquiryId) => $"/api/admin/inquiries/{inquiryId}/status";

    private Task SetFollowUpAsync(Guid inquiryId, DateOnly? date) => factory.WithDbAsync(async db =>
    {
        var inquiry = await db.Inquiries.SingleAsync(i => i.Id == inquiryId);
        inquiry.FollowUpOn = date;
        await db.SaveChangesAsync();
    });

    private Task<DateOnly?> FollowUpOfAsync(Guid inquiryId) =>
        factory.WithDbAsync(db => db.Inquiries.Where(i => i.Id == inquiryId).Select(i => i.FollowUpOn).SingleAsync());

    /// <summary>Arranges an inquiry (one product, stock 10, asked 2) that has a follow-up date; returns the inquiry id and its item id.</summary>
    private async Task<(Guid InquiryId, Guid ItemId)> ArrangeWithFollowUpAsync()
    {
        var (inquiryId, lines) = await SalesSupport.ArrangeAsync(factory, new SaleLineSpec(Asked: 2, Stock: 10));
        await SetFollowUpAsync(inquiryId, FollowUp);
        return (inquiryId, lines[0].ItemId);
    }

    [Fact]
    public async Task Closing_an_inquiry_clears_its_follow_up()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var (inquiryId, _) = await ArrangeWithFollowUpAsync();

        var response = await staff.PutJsonAsync(StatusUrl(inquiryId), new UpdateInquiryStatusRequest(InquiryStatus.Closed));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var dto = await response.ReadAsAsync<InquiryDto>();
        Assert.Null(dto.FollowUpOn);
        Assert.Null(await FollowUpOfAsync(inquiryId));
    }

    [Fact]
    public async Task Closing_several_inquiries_clears_every_follow_up()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var (first, _) = await ArrangeWithFollowUpAsync();
        var (second, _) = await ArrangeWithFollowUpAsync();
        var (untouched, _) = await ArrangeWithFollowUpAsync();

        var response = await staff.PutJsonAsync("/api/admin/inquiries/status",
            new UpdateInquiriesStatusRequest([first, second], InquiryStatus.Closed));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Null(await FollowUpOfAsync(first));
        Assert.Null(await FollowUpOfAsync(second));
        Assert.Equal(FollowUp, await FollowUpOfAsync(untouched));
    }

    [Fact]
    public async Task Recording_a_sale_clears_the_follow_up()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var (inquiryId, itemId) = await ArrangeWithFollowUpAsync();

        var response = await staff.PostJsonAsync($"/api/admin/inquiries/{inquiryId}/sale",
            new RecordSaleRequest([new SaleLineRequest(itemId, 2, 6.00m)], PaymentMethod: "Cash"));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Null(await FollowUpOfAsync(inquiryId));
    }

    [Fact]
    public async Task Marking_an_inquiry_contacted_keeps_its_follow_up()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var (inquiryId, _) = await ArrangeWithFollowUpAsync();

        var response = await staff.PutJsonAsync(StatusUrl(inquiryId), new UpdateInquiryStatusRequest(InquiryStatus.Contacted));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(FollowUp, (await response.ReadAsAsync<InquiryDto>()).FollowUpOn);
        Assert.Equal(FollowUp, await FollowUpOfAsync(inquiryId));

        var bulk = await staff.PutJsonAsync("/api/admin/inquiries/status",
            new UpdateInquiriesStatusRequest([inquiryId], InquiryStatus.Contacted));
        Assert.Equal(HttpStatusCode.OK, bulk.StatusCode);
        Assert.Equal(FollowUp, await FollowUpOfAsync(inquiryId));
    }

    [Fact]
    public async Task Reopening_a_closed_inquiry_leaves_the_follow_up_empty()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var (inquiryId, _) = await ArrangeWithFollowUpAsync();
        var closed = await staff.PutJsonAsync(StatusUrl(inquiryId), new UpdateInquiryStatusRequest(InquiryStatus.Closed));
        Assert.Equal(HttpStatusCode.OK, closed.StatusCode);

        var reopened = await staff.PutJsonAsync(StatusUrl(inquiryId), new UpdateInquiryStatusRequest(InquiryStatus.New));

        Assert.Equal(HttpStatusCode.OK, reopened.StatusCode);
        Assert.Null((await reopened.ReadAsAsync<InquiryDto>()).FollowUpOn);
        Assert.Null(await FollowUpOfAsync(inquiryId));
    }
}
