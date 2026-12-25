using System.Net;
using MedicalDepot.Application.Common;
using MedicalDepot.Application.Sales;
using MedicalDepot.Domain.Audit;
using MedicalDepot.Domain.Auth;
using MedicalDepot.Domain.Sales;
using Microsoft.EntityFrameworkCore;

namespace MedicalDepot.Api.Tests;

/// <summary>How a sale was paid: asked for when it is recorded, shown in the list and corrected later.</summary>
public class SalePaymentTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string Url = WalkInSupport.Url;
    private const string Missing = "Choose how it was paid.";
    private const string Unknown = "Paid by must be Cash, GCash, Maya, Card, BankTransfer or Other.";
    private const string TooLong = "Reference number must be 60 characters or fewer.";

    private static string PaymentUrl(Guid saleId) => $"{Url}/{saleId}/payment";

    private Task<List<AuditEntry>> ChangesAsync(Guid saleId) => factory.WithDbAsync(db => db.AuditEntries.AsNoTracking()
        .Where(a => a.TargetId == saleId.ToString() && a.Action == "sale.payment_changed").OrderBy(a => a.At).ToListAsync());

    private async Task<SaleDto> WalkInAsync(HttpClient client, string method, string? reference = null)
    {
        var product = await WalkInSupport.ProductAsync(factory, client, stock: 1);
        return await WalkInSupport.RecordAsync(client,
            WalkInSupport.Sale("WalkIn", "Ana Cruz", (product.Id, 1, 10m)) with { PaymentMethod = method, PaymentReference = reference });
    }

    /// <summary>Records one sale each way (walk-in and from an inquiry) with this payment and hands back both responses.</summary>
    private async Task<List<HttpResponseMessage>> RecordBothWaysAsync(HttpClient staff, string? method, string? reference)
    {
        var product = await WalkInSupport.ProductAsync(factory, staff, stock: 1);
        var walkIn = await staff.PostJsonAsync(Url,
            WalkInSupport.Sale("WalkIn", null, (product.Id, 1, 10m)) with { PaymentMethod = method, PaymentReference = reference });
        var (inquiryId, lines) = await SalesSupport.ArrangeAsync(factory, new SaleLineSpec(Asked: 1, Stock: 1));
        var fromInquiry = await staff.PostJsonAsync($"/api/admin/inquiries/{inquiryId}/sale", new RecordSaleRequest(
            [new SaleLineRequest(lines[0].ItemId, 1, 6.00m)], PaymentMethod: method, PaymentReference: reference));
        return [walkIn, fromInquiry];
    }

    [Theory]
    [InlineData(null, null, "paymentMethod", Missing)]
    [InlineData("  ", null, "paymentMethod", Missing)]
    [InlineData("Cheque", null, "paymentMethod", Unknown)]
    [InlineData("1", null, "paymentMethod", Unknown)]
    [InlineData("GCash", "1234567890123456789012345678901234567890123456789012345678901", "paymentReference", TooLong)]
    public async Task Recording_refuses_a_bad_payment(string? method, string? reference, string field, string message)
    {
        var staff = await factory.ClientAsync(Roles.Staff);

        foreach (var response in await RecordBothWaysAsync(staff, method, reference))
        {
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            var error = Assert.Single(await SettingsApi.ErrorsAsync(response));
            Assert.Equal(field, error.Key);
            Assert.Equal([message], error.Value);
        }
    }

    [Theory]
    [InlineData("gcash", " 123 ", PaymentMethod.GCash, "123")]
    [InlineData("Cash", "123", PaymentMethod.Cash, null)]
    [InlineData("BankTransfer", "  ", PaymentMethod.BankTransfer, null)]
    public async Task Recording_keeps_the_method_and_a_trimmed_reference(
        string method, string reference, PaymentMethod expected, string? kept)
    {
        var staff = await factory.ClientAsync(Roles.Staff);

        foreach (var response in await RecordBothWaysAsync(staff, method, reference))
        {
            Assert.Equal(HttpStatusCode.Created, response.StatusCode);
            var sale = await response.ReadAsAsync<SaleDto>();
            Assert.Equal((expected, kept), (sale.PaymentMethod, sale.PaymentReference));
            var stored = await (await staff.GetAsync($"{Url}/{sale.Id}")).ReadAsAsync<SaleDto>();
            Assert.Equal((expected, kept), (stored.PaymentMethod, stored.PaymentReference));
        }
    }

    [Fact]
    public async Task Sending_a_walk_in_sale_again_keeps_the_first_payment()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var product = await WalkInSupport.ProductAsync(factory, staff, stock: 5);
        var request = WalkInSupport.Sale("WalkIn", null, (product.Id, 1, 10m));
        await WalkInSupport.RecordAsync(staff, request);

        var again = await staff.PostJsonAsync(Url, request with { PaymentMethod = "Maya", PaymentReference = "9" });

        Assert.Equal(HttpStatusCode.OK, again.StatusCode);
        var sale = await again.ReadAsAsync<SaleDto>();
        Assert.Equal((PaymentMethod.Cash, null), (sale.PaymentMethod, sale.PaymentReference));
    }

    [Fact]
    public async Task A_changed_payment_is_saved_and_audited_once()
    {
        var owner = await factory.ClientAsync(Roles.Owner);
        var sale = await WalkInAsync(owner, "Cash");
        var request = new SalePaymentRequest("gcash", " REF-1 ");

        var response = await owner.PutJsonAsync(PaymentUrl(sale.Id), request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var changed = await response.ReadAsAsync<SaleDto>();
        Assert.Equal((PaymentMethod.GCash, "REF-1", "Ana Cruz", 10m),
            (changed.PaymentMethod, changed.PaymentReference, changed.CustomerName, changed.Total));
        var stored = await (await owner.GetAsync($"{Url}/{sale.Id}")).ReadAsAsync<SaleDto>();
        Assert.Equal((PaymentMethod.GCash, "REF-1"), (stored.PaymentMethod, stored.PaymentReference));

        var again = await owner.PutJsonAsync(PaymentUrl(sale.Id), request);

        Assert.Equal(HttpStatusCode.OK, again.StatusCode);
        var entry = Assert.Single(await ChangesAsync(sale.Id));
        Assert.Equal((AuditAreas.Sales, "Changed the payment of the sale to Ana Cruz from Cash to GCash", "Sale", "Ana Cruz"),
            (entry.Area, entry.Summary, entry.TargetType, entry.TargetLabel));
        Assert.Equal(
            [new AuditChange("paymentMethod", "Cash", "GCash"), new AuditChange("paymentReference", null, "REF-1")],
            entry.Changes);

        await owner.PutJsonAsync(PaymentUrl(sale.Id), new SalePaymentRequest("GCash", "REF-2"));

        var last = (await ChangesAsync(sale.Id))[^1];
        Assert.Equal("Changed the payment reference of the sale to Ana Cruz", last.Summary);
        Assert.Equal([new AuditChange("paymentReference", "REF-1", "REF-2")], last.Changes);
    }

    [Fact]
    public async Task A_sale_without_a_payment_can_be_given_one()
    {
        var owner = await factory.ClientAsync(Roles.Owner);
        var product = await WalkInSupport.ProductAsync(factory, owner, stock: 1);
        var sale = await WalkInSupport.RecordAsync(owner, WalkInSupport.Sale("Phone", null, (product.Id, 1, 10m)));
        await factory.WithDbAsync(db => db.Sales.Where(s => s.Id == sale.Id)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.PaymentMethod, (PaymentMethod?)null)));

        var response = await owner.PutJsonAsync(PaymentUrl(sale.Id), new SalePaymentRequest("BankTransfer", null));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(PaymentMethod.BankTransfer, (await response.ReadAsAsync<SaleDto>()).PaymentMethod);
        var entry = Assert.Single(await ChangesAsync(sale.Id));
        Assert.Equal("Changed the payment of a phone sale of ₱10.00 from Not recorded to Bank transfer", entry.Summary);
        Assert.Equal([new AuditChange("paymentMethod", "Not recorded", "Bank transfer")], entry.Changes);
    }

    [Fact]
    public async Task Changing_the_payment_of_a_sale_from_an_inquiry_names_the_inquirys_customer()
    {
        var owner = await factory.ClientAsync(Roles.Owner);
        var (inquiryId, lines) = await SalesSupport.ArrangeAsync(factory, new SaleLineSpec(Asked: 1, Stock: 1));
        var recorded = await owner.PostJsonAsync($"/api/admin/inquiries/{inquiryId}/sale",
            new RecordSaleRequest([new SaleLineRequest(lines[0].ItemId, 1, 6m)], PaymentMethod: "Cash"));
        recorded.EnsureSuccessStatusCode();
        var sale = await recorded.ReadAsAsync<SaleDto>();

        (await owner.PutJsonAsync(PaymentUrl(sale.Id), new SalePaymentRequest("Maya", null))).EnsureSuccessStatusCode();

        var entry = Assert.Single(await ChangesAsync(sale.Id));
        Assert.Equal(("Changed the payment of the sale to Maria Santos from Cash to Maya", "Maria Santos"),
            (entry.Summary, entry.TargetLabel));
    }

    [Fact]
    public async Task A_reference_of_exactly_60_characters_is_accepted()
    {
        var owner = await factory.ClientAsync(Roles.Owner);
        var reference = new string('7', 60);

        var sale = await WalkInAsync(owner, "GCash", reference);

        Assert.Equal(reference, sale.PaymentReference);
    }

    [Fact]
    public async Task A_payment_change_is_refused_when_it_should_be()
    {
        var owner = await factory.ClientAsync(Roles.Owner);
        var staff = await factory.ClientAsync(Roles.Staff);
        var sale = await WalkInAsync(owner, "Cash");
        var request = new SalePaymentRequest("Card", null);

        Assert.Equal(HttpStatusCode.Forbidden, (await staff.PutJsonAsync(PaymentUrl(sale.Id), request)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await owner.PutJsonAsync(PaymentUrl(Guid.NewGuid()), request)).StatusCode);
        var missing = await owner.PutJsonAsync(PaymentUrl(sale.Id), new SalePaymentRequest(null, null));
        Assert.Equal(HttpStatusCode.BadRequest, missing.StatusCode);
        Assert.Equal([Missing], (await SettingsApi.ErrorsAsync(missing))["paymentMethod"]);

        (await owner.PostJsonAsync($"{Url}/{sale.Id}/void", new VoidSaleRequest("Wrong item"))).EnsureSuccessStatusCode();
        Assert.Equal("This sale is voided, so its payment cannot be changed.",
            await WalkInSupport.ConflictTitleAsync(await owner.PutJsonAsync(PaymentUrl(sale.Id), request)));
        Assert.Empty(await ChangesAsync(sale.Id));
    }

    [Fact]
    public async Task The_list_filters_and_sorts_by_payment()
    {
        await factory.WithDbAsync(db => db.Sales.ExecuteDeleteAsync());
        var owner = await factory.ClientAsync(Roles.Owner);
        var gcash = await WalkInAsync(owner, "GCash");
        var cash = await WalkInAsync(owner, "Cash");
        var none = await WalkInAsync(owner, "Cash");
        await factory.WithDbAsync(db => db.Sales.Where(s => s.Id == none.Id)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.PaymentMethod, (PaymentMethod?)null)));

        async Task<List<Guid>> IdsAsync(string query) =>
            (await ReportsSupport.GetAsync<PagedResult<SaleSummaryDto>>(owner, $"{Url}?period=all&{query}")).Items.Select(s => s.Id).ToList();

        Assert.Equal([gcash.Id], await IdsAsync("payment=gcash"));
        Assert.Equal([none.Id], await IdsAsync("payment=none"));
        Assert.Equal([cash.Id, gcash.Id, none.Id], await IdsAsync("sort=payment"));
        Assert.Equal([gcash.Id, cash.Id, none.Id], await IdsAsync("sort=payment&dir=desc"));
        var listed = await ReportsSupport.GetAsync<PagedResult<SaleSummaryDto>>(owner, $"{Url}?period=all&sort=payment");
        Assert.Equal([PaymentMethod.Cash, PaymentMethod.GCash, null], listed.Items.Select(s => s.PaymentMethod));
        Assert.Equal(["payment"], (await ReportsSupport.BadRequestErrorsAsync(owner, $"{Url}?payment=x")).Keys);
    }
}
