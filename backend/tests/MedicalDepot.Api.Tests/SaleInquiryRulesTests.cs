using System.Net;
using MedicalDepot.Application.Common;
using MedicalDepot.Application.Inquiries;
using MedicalDepot.Application.Sales;
using MedicalDepot.Domain.Auth;
using MedicalDepot.Domain.Inquiries;
using MedicalDepot.Domain.Sales;
using Microsoft.EntityFrameworkCore;

namespace MedicalDepot.Api.Tests;

public class SaleInquiryRulesTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static string SaleUrl(Guid inquiryId) => $"/api/admin/inquiries/{inquiryId}/sale";
    private static string StatusUrl(Guid inquiryId) => $"/api/admin/inquiries/{inquiryId}/status";

    private Task<InquiryStatus> InquiryStatusAsync(Guid inquiryId) =>
        factory.WithDbAsync(db => db.Inquiries.Where(i => i.Id == inquiryId).Select(i => i.Status).SingleAsync());

    /// <summary>Arranges an inquiry for one product (stock 10, asked 2) and sells all of it at 6.00; returns the inquiry id.</summary>
    private async Task<Guid> ArrangeSoldInquiryAsync(HttpClient staff)
    {
        var (inquiryId, lines) = await SalesSupport.ArrangeAsync(factory, new SaleLineSpec(Asked: 2, Stock: 10));
        var response = await staff.PostJsonAsync(SaleUrl(inquiryId),
            new RecordSaleRequest([new SaleLineRequest(lines[0].ItemId, 2, 6.00m)], PaymentMethod: "Cash"));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return inquiryId;
    }

    [Fact]
    public async Task A_sold_inquiry_shows_its_sale_in_both_lists()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var soldId = await ArrangeSoldInquiryAsync(staff);
        var (unsoldId, _) = await SalesSupport.ArrangeAsync(factory, new SaleLineSpec(Asked: 1, Stock: 3));

        var list = await (await staff.GetAsync("/api/admin/inquiries?pageSize=100")).ReadAsAsync<PagedResult<InquiryDto>>();
        var customers = await (await staff.GetAsync("/api/admin/inquiries/customers?pageSize=100")).ReadAsAsync<PagedResult<InquiryCustomerDto>>();
        var inCustomers = customers.Items.SelectMany(c => c.Inquiries).ToList();

        foreach (var inquiries in new[] { list.Items.ToList(), inCustomers })
        {
            var sold = Assert.Single(inquiries, i => i.Id == soldId);
            var sale = Assert.IsType<SaleDto>(sold.Sale);
            Assert.Equal(soldId, sale.InquiryId);
            Assert.Equal(SaleStatus.Completed, sale.Status);
            Assert.Equal(12.00m, sale.Total);
            var line = Assert.Single(sale.Lines);
            Assert.Equal(2, line.Quantity);
            Assert.Equal(6.00m, line.UnitPrice);
            Assert.Null(Assert.Single(inquiries, i => i.Id == unsoldId).Sale);
        }
    }

    [Fact]
    public async Task Reopening_a_sold_inquiry_is_a_conflict()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var inquiryId = await ArrangeSoldInquiryAsync(staff);

        foreach (var status in new[] { InquiryStatus.New, InquiryStatus.Contacted })
        {
            var response = await staff.PutJsonAsync(StatusUrl(inquiryId), new UpdateInquiryStatusRequest(status));
            Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
            Assert.Contains("Void the sale before reopening this inquiry.", await response.Content.ReadAsStringAsync());
        }

        Assert.Equal(InquiryStatus.Closed, await InquiryStatusAsync(inquiryId));
        var closed = await staff.PutJsonAsync(StatusUrl(inquiryId), new UpdateInquiryStatusRequest(InquiryStatus.Closed));
        Assert.Equal(HttpStatusCode.OK, closed.StatusCode);
    }

    // Fires a sale and a reopen of the same inquiry together. The requests may not overlap on every run (then it passes
    // trivially); when they do overlap, the inquiry row lock must keep a completed sale from ever sitting on an open inquiry.
    [Fact]
    public async Task A_sale_racing_a_reopen_never_leaves_a_sold_inquiry_open()
    {
        var staff = await factory.ClientAsync(Roles.Staff);

        for (var round = 0; round < 5; round++)
        {
            var (inquiryId, lines) = await SalesSupport.ArrangeAsync(factory, new SaleLineSpec(Asked: 1, Stock: 5));

            var responses = await Task.WhenAll(
                staff.PostJsonAsync(SaleUrl(inquiryId), new RecordSaleRequest([new SaleLineRequest(lines[0].ItemId, 1, 6.00m)], PaymentMethod: "Cash")),
                staff.PutJsonAsync(StatusUrl(inquiryId), new UpdateInquiryStatusRequest(InquiryStatus.New)));

            Assert.Equal(HttpStatusCode.Created, responses[0].StatusCode);
            Assert.Contains(responses[1].StatusCode, new[] { HttpStatusCode.OK, HttpStatusCode.Conflict });

            var sold = await factory.WithDbAsync(db =>
                db.Sales.AnyAsync(s => s.InquiryId == inquiryId && s.Status == SaleStatus.Completed));
            Assert.True(sold);
            Assert.Equal(InquiryStatus.Closed, await InquiryStatusAsync(inquiryId));
        }
    }

    [Fact]
    public async Task Bulk_refuses_the_whole_batch_when_any_inquiry_is_sold()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var soldId = await ArrangeSoldInquiryAsync(staff);
        var (unsoldId, _) = await SalesSupport.ArrangeAsync(factory, new SaleLineSpec(Asked: 1, Stock: 3));

        var refused = await staff.PutJsonAsync("/api/admin/inquiries/status",
            new UpdateInquiriesStatusRequest([soldId, unsoldId], InquiryStatus.Contacted));

        Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
        Assert.Contains("1 of the selected inquiries are sold. Void their sales before reopening.", await refused.Content.ReadAsStringAsync());
        Assert.Equal(InquiryStatus.New, await InquiryStatusAsync(unsoldId));
        Assert.Equal(InquiryStatus.Closed, await InquiryStatusAsync(soldId));

        var closed = await staff.PutJsonAsync("/api/admin/inquiries/status",
            new UpdateInquiriesStatusRequest([soldId, unsoldId], InquiryStatus.Closed));
        Assert.Equal(HttpStatusCode.OK, closed.StatusCode);
        Assert.Equal(InquiryStatus.Closed, await InquiryStatusAsync(unsoldId));
    }
}
