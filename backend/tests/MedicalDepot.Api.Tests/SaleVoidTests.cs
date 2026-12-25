using System.Net;
using MedicalDepot.Application.Common;
using MedicalDepot.Application.Inquiries;
using MedicalDepot.Application.Sales;
using MedicalDepot.Domain.Auth;
using MedicalDepot.Domain.Inquiries;
using MedicalDepot.Domain.Inventory;
using MedicalDepot.Domain.Sales;
using Microsoft.EntityFrameworkCore;

namespace MedicalDepot.Api.Tests;

public class SaleVoidTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static string SaleUrl(Guid inquiryId) => $"/api/admin/inquiries/{inquiryId}/sale";
    private static string StatusUrl(Guid inquiryId) => $"/api/admin/inquiries/{inquiryId}/status";
    private static string VoidUrl(Guid saleId) => $"/api/admin/sales/{saleId}/void";

    private Task<InquiryStatus> InquiryStatusAsync(Guid inquiryId) =>
        factory.WithDbAsync(db => db.Inquiries.Where(i => i.Id == inquiryId).Select(i => i.Status).SingleAsync());

    private Task<SaleStatus> SaleStatusAsync(Guid saleId) =>
        factory.WithDbAsync(db => db.Sales.Where(s => s.Id == saleId).Select(s => s.Status).SingleAsync());

    /// <summary>Arranges one product (stock 10, asked 2), sells <paramref name="quantity"/> of it at 6.00 and returns the sale.</summary>
    private async Task<(Guid InquiryId, Guid ItemId, Guid ProductId, SaleDto Sale)> ArrangeSaleAsync(HttpClient staff, int quantity = 2)
    {
        var (inquiryId, lines) = await SalesSupport.ArrangeAsync(factory, new SaleLineSpec(Asked: 2, Stock: 10));
        var response = await staff.PostJsonAsync(SaleUrl(inquiryId),
            new RecordSaleRequest([new SaleLineRequest(lines[0].ItemId, quantity, 6.00m)], PaymentMethod: "Cash"));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (inquiryId, lines[0].ItemId, lines[0].Product.Id, await response.ReadAsAsync<SaleDto>());
    }

    [Fact]
    public async Task Voiding_restores_stock_exactly_and_keeps_the_inquiry_closed()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var owner = await factory.ClientAsync(Roles.Owner);
        var (inquiryId, _, productId, sale) = await ArrangeSaleAsync(staff);
        Assert.Equal(8, await SalesSupport.OnHandAsync(staff, productId));

        var response = await owner.PostJsonAsync(VoidUrl(sale.Id), new VoidSaleRequest("Wrong customer"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var voided = await response.ReadAsAsync<SaleDto>();
        Assert.Equal(SaleStatus.Voided, voided.Status);
        Assert.Equal("Wrong customer", voided.VoidReason);
        Assert.False(string.IsNullOrWhiteSpace(voided.VoidedBy));
        Assert.NotNull(voided.VoidedAt);
        Assert.Equal(10, await SalesSupport.OnHandAsync(staff, productId));

        var movements = await factory.WithDbAsync(db =>
            db.StockMovements.Where(m => m.ProductId == productId && (m.Reason == StockReason.Sold || m.Reason == StockReason.Returned))
                .OrderBy(m => m.CreatedAt).ToListAsync());
        Assert.Equal(2, movements.Count);
        Assert.Equal((StockReason.Sold, -2), (movements[0].Reason, movements[0].QuantityChange));
        Assert.Equal((StockReason.Returned, 2), (movements[1].Reason, movements[1].QuantityChange));
        Assert.StartsWith("Void of sale of inquiry ", movements[1].Note);
        Assert.Equal(InquiryStatus.Closed, await InquiryStatusAsync(inquiryId));
    }

    [Fact]
    public async Task A_voided_sale_no_longer_shows_on_the_inquiry()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var owner = await factory.ClientAsync(Roles.Owner);
        var (inquiryId, _, _, sale) = await ArrangeSaleAsync(staff);
        Assert.Equal(HttpStatusCode.OK, (await owner.PostJsonAsync(VoidUrl(sale.Id), new VoidSaleRequest("Mistake"))).StatusCode);

        var list = await (await staff.GetAsync("/api/admin/inquiries?pageSize=100")).ReadAsAsync<PagedResult<InquiryDto>>();

        Assert.Null(Assert.Single(list.Items, i => i.Id == inquiryId).Sale);
    }

    [Fact]
    public async Task A_voided_inquiry_can_be_reopened_and_sold_again()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var owner = await factory.ClientAsync(Roles.Owner);
        var (inquiryId, itemId, productId, sale) = await ArrangeSaleAsync(staff);
        Assert.Equal(HttpStatusCode.OK, (await owner.PostJsonAsync(VoidUrl(sale.Id), new VoidSaleRequest("Mistake"))).StatusCode);
        Assert.Equal(10, await SalesSupport.OnHandAsync(staff, productId));

        var reopened = await staff.PutJsonAsync(StatusUrl(inquiryId), new UpdateInquiryStatusRequest(InquiryStatus.New));
        Assert.Equal(HttpStatusCode.OK, reopened.StatusCode);
        var again = await staff.PostJsonAsync(SaleUrl(inquiryId),
            new RecordSaleRequest([new SaleLineRequest(itemId, 1, 6.00m)], PaymentMethod: "Cash"));

        Assert.Equal(HttpStatusCode.Created, again.StatusCode);
        Assert.Equal(9, await SalesSupport.OnHandAsync(staff, productId));
        Assert.Equal(2, await factory.WithDbAsync(db => db.Sales.CountAsync(s => s.InquiryId == inquiryId)));
    }

    public static TheoryData<string?, bool, int> Reasons => new()
    {
        { null, false, 400 },
        { "", false, 400 },
        { "   ", false, 400 },
        { new string('x', 501), false, 400 },
        { new string('x', 500), true, 200 },
    };

    [Theory]
    [MemberData(nameof(Reasons))]
    public async Task Reason_is_required_and_capped(string? reason, bool accepted, int expectedStatus)
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var owner = await factory.ClientAsync(Roles.Owner);
        var (_, _, productId, sale) = await ArrangeSaleAsync(staff);

        var response = await owner.PostJsonAsync(VoidUrl(sale.Id), new VoidSaleRequest(reason));

        Assert.Equal((HttpStatusCode)expectedStatus, response.StatusCode);
        if (accepted)
        {
            Assert.Equal(10, await SalesSupport.OnHandAsync(staff, productId));
            Assert.Equal(SaleStatus.Voided, await SaleStatusAsync(sale.Id));
        }
        else
        {
            Assert.Contains("\"reason\"", await response.Content.ReadAsStringAsync());
            Assert.Equal(8, await SalesSupport.OnHandAsync(staff, productId));
            Assert.Equal(SaleStatus.Completed, await SaleStatusAsync(sale.Id));
        }
    }

    [Fact]
    public async Task Voiding_twice_is_a_conflict()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var owner = await factory.ClientAsync(Roles.Owner);
        var (_, _, productId, sale) = await ArrangeSaleAsync(staff);

        var first = await owner.PostJsonAsync(VoidUrl(sale.Id), new VoidSaleRequest("Mistake"));
        var second = await owner.PostJsonAsync(VoidUrl(sale.Id), new VoidSaleRequest("Mistake again"));

        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
        Assert.Contains("already voided", await second.Content.ReadAsStringAsync());
        Assert.Equal(10, await SalesSupport.OnHandAsync(staff, productId));
    }

    [Fact]
    public async Task Unknown_sale_is_404()
    {
        var owner = await factory.ClientAsync(Roles.Owner);

        var response = await owner.PostJsonAsync(VoidUrl(Guid.NewGuid()), new VoidSaleRequest("Mistake"));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Staff_cannot_void()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var (_, _, productId, sale) = await ArrangeSaleAsync(staff);

        var response = await staff.PostJsonAsync(VoidUrl(sale.Id), new VoidSaleRequest("Mistake"));

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal(SaleStatus.Completed, await SaleStatusAsync(sale.Id));
        Assert.Equal(8, await SalesSupport.OnHandAsync(staff, productId));
    }

    [Fact]
    public async Task Two_parallel_voids_restore_stock_once()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var owner = await factory.ClientAsync(Roles.Owner);
        var (_, _, productId, sale) = await ArrangeSaleAsync(staff);

        var responses = await Task.WhenAll(
            owner.PostJsonAsync(VoidUrl(sale.Id), new VoidSaleRequest("First")),
            owner.PostJsonAsync(VoidUrl(sale.Id), new VoidSaleRequest("Second")));

        Assert.Equal(1, responses.Count(r => r.StatusCode == HttpStatusCode.OK));
        Assert.Equal(1, responses.Count(r => r.StatusCode == HttpStatusCode.Conflict));
        Assert.Equal(10, await SalesSupport.OnHandAsync(staff, productId));
        Assert.Equal(1, await factory.WithDbAsync(db =>
            db.StockMovements.CountAsync(m => m.ProductId == productId && m.Reason == StockReason.Returned)));
    }

    [Fact]
    public async Task Voiding_a_multi_line_sale_returns_every_line()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var owner = await factory.ClientAsync(Roles.Owner);
        var (inquiryId, lines) = await SalesSupport.ArrangeAsync(factory,
            new SaleLineSpec(Asked: 3, Stock: 10), new SaleLineSpec(Asked: 4, Stock: 7));
        var recorded = await staff.PostJsonAsync(SaleUrl(inquiryId),
            new RecordSaleRequest([new SaleLineRequest(lines[0].ItemId, 3, 6.00m), new SaleLineRequest(lines[1].ItemId, 4, 9.00m)], PaymentMethod: "Cash"));
        Assert.Equal(HttpStatusCode.Created, recorded.StatusCode);
        var sale = await recorded.ReadAsAsync<SaleDto>();
        Assert.Equal(7, await SalesSupport.OnHandAsync(staff, lines[0].Product.Id));
        Assert.Equal(3, await SalesSupport.OnHandAsync(staff, lines[1].Product.Id));

        var response = await owner.PostJsonAsync(VoidUrl(sale.Id), new VoidSaleRequest("Mistake"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(10, await SalesSupport.OnHandAsync(staff, lines[0].Product.Id));
        Assert.Equal(7, await SalesSupport.OnHandAsync(staff, lines[1].Product.Id));
        var returned = await factory.WithDbAsync(db =>
            db.StockMovements.Where(m => m.Reason == StockReason.Returned && (m.ProductId == lines[0].Product.Id || m.ProductId == lines[1].Product.Id)).ToListAsync());
        Assert.Equal(2, returned.Count);
        Assert.Equal(3, returned.Single(m => m.ProductId == lines[0].Product.Id).QuantityChange);
        Assert.Equal(4, returned.Single(m => m.ProductId == lines[1].Product.Id).QuantityChange);
    }
}
