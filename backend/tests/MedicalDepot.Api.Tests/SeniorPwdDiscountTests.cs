using System.Net;
using System.Text.Json;
using MedicalDepot.Application.Catalog;
using MedicalDepot.Application.Common;
using MedicalDepot.Application.Inquiries;
using MedicalDepot.Application.Sales;
using MedicalDepot.Domain.Auth;
using MedicalDepot.Domain.Catalog;
using MedicalDepot.Domain.Sales;
using MedicalDepot.Domain.Settings;
using Microsoft.EntityFrameworkCore;

namespace MedicalDepot.Api.Tests;

/// <summary>The senior citizen / PWD discount on recorded sales, and the store details that go with it.</summary>
public class SeniorPwdDiscountTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string Url = WalkInSupport.Url;
    private const string IdNumber = "SC-99887766";

    private static readonly DiscountRequest Senior = new("Senior", "Lola Cruz", IdNumber);

    /// <summary>Sets a setting through the API (which also refreshes the cache the sale rules read).</summary>
    private async Task SetAsync(string name, string value)
    {
        var superAdmin = await factory.ClientAsync(Roles.SuperAdmin);
        var current = await SettingsApi.GetAsync(superAdmin, name);
        var response = await SettingsApi.PutAsync(superAdmin, SettingsApi.Item(current.Id, value, current.Remarks));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    private Task VatAsync(bool registered) => SetAsync(SettingNames.StoreVatRegistered, registered ? "1" : "2");

    private async Task<AdminProductDto> ProductAsync(HttpClient staff, decimal price, bool eligible = true, int stock = 20)
    {
        var category = await TestData.CreateCategoryAsync(staff);
        var product = await TestData.CreateProductAsync(staff, TestData.Product(category.Id) with
        {
            Name = $"Discount item {Guid.NewGuid():N}"[..40],
            Price = price,
            SeniorPwdDiscount = eligible,
        });
        await TestData.AddStockAsync(factory, product.Id, stock);
        return product;
    }

    private static WalkInSaleRequest Sale(DiscountRequest? discount, params (AdminProductDto Product, int Quantity)[] lines) =>
        WalkInSupport.Sale("WalkIn", "Lola Cruz", lines.Select(l => (l.Product.Id, l.Quantity, l.Product.Price)).ToArray())
            with { Discount = discount };

    private async Task<string> SummaryAsync(Guid saleId) =>
        (await factory.WithDbAsync(db => db.AuditEntries.AsNoTracking().SingleAsync(a => a.TargetId == saleId.ToString()))).Summary;

    [Theory]
    [InlineData(true, 112.00, 1, 12.00, 20.00, 80.00)]
    [InlineData(false, 112.00, 1, 0.00, 22.40, 89.60)]
    [InlineData(true, 9.99, 3, 3.21, 5.35, 21.41)]
    public async Task The_sum_is_stored_per_line_and_left_alone_by_later_changes(
        bool vat, double price, int quantity, double vatRemoved, double discount, double net)
    {
        await VatAsync(vat);
        var staff = await factory.ClientAsync(Roles.Staff);
        var product = await ProductAsync(staff, (decimal)price);

        var sale = await WalkInSupport.RecordAsync(staff, Sale(Senior, (product, quantity)));

        var line = Assert.Single(sale.Lines);
        Assert.Equal(new SaleLineDto(product.Id, product.Name, quantity, (decimal)price, (decimal)net, (decimal)vatRemoved, (decimal)discount), line);
        Assert.Equal((DiscountType.Senior, "Lola Cruz", IdNumber, null, (decimal)net, (decimal)vatRemoved, (decimal)discount),
            (sale.DiscountType, sale.DiscountName, sale.DiscountIdNumber, sale.InvoiceNumber, sale.Total, sale.VatRemoved, sale.DiscountAmount));

        // Neither the setting nor the product rewrites a recorded sale.
        await VatAsync(!vat);
        var request = TestData.Product(product.CategoryId, product.Sku) with { Name = product.Name, Price = 1m, SeniorPwdDiscount = false };
        (await staff.PutJsonAsync($"/api/admin/products/{product.Id}", request)).EnsureSuccessStatusCode();
        var stored = await (await staff.GetAsync($"{Url}/{sale.Id}")).ReadAsAsync<SaleDto>();
        Assert.Equal((sale.Total, sale.VatRemoved, sale.DiscountAmount), (stored.Total, stored.VatRemoved, stored.DiscountAmount));
    }

    [Fact]
    public async Task Only_eligible_lines_are_discounted_and_the_id_number_stays_out_of_the_audit_log_and_the_list()
    {
        await VatAsync(true);
        var staff = await factory.ClientAsync(Roles.Staff);
        var medicine = await ProductAsync(staff, 112m);
        var equipment = await ProductAsync(staff, 50m, eligible: false);

        var sale = await WalkInSupport.RecordAsync(staff,
            Sale(new DiscountRequest("pwd", "  Ana Cruz ", $" {IdNumber} "), (medicine, 1), (equipment, 2)) with { InvoiceNumber = "  INV-7  " });

        Assert.Equal((DiscountType.Pwd, "Ana Cruz", IdNumber, "INV-7", 180m, 12m, 20m),
            (sale.DiscountType, sale.DiscountName, sale.DiscountIdNumber, sale.InvoiceNumber, sale.Total, sale.VatRemoved, sale.DiscountAmount));
        Assert.Equal((100m, 0m, 0m), sale.Lines.Where(l => l.ProductId == equipment.Id).Select(l => (l.LineTotal, l.VatRemoved, l.DiscountAmount)).Single());

        Assert.Equal("Recorded a walk-in sale of ₱180.00 to Lola Cruz with PWD discount", await SummaryAsync(sale.Id));
        var audit = await factory.WithDbAsync(db => db.AuditEntries.AsNoTracking().ToListAsync());
        Assert.DoesNotContain(IdNumber, JsonSerializer.Serialize(audit));

        var list = await (await staff.GetAsync($"{Url}?pageSize=100")).Content.ReadAsStringAsync();
        Assert.DoesNotContain(IdNumber, list);
        Assert.Contains("\"discountType\":\"Pwd\"", list);
        var searched = await (await staff.GetAsync($"{Url}?search={IdNumber}")).ReadAsAsync<PagedResult<SaleSummaryDto>>();
        Assert.Empty(searched.Items);
    }

    [Fact]
    public async Task A_resend_returns_the_stored_discounted_sale_even_after_the_answer_is_taken_back()
    {
        await VatAsync(true);
        var staff = await factory.ClientAsync(Roles.Staff);
        var product = await ProductAsync(staff, 112m);
        var request = Sale(Senior, (product, 1));
        var first = await WalkInSupport.RecordAsync(staff, request);
        await SetAsync(SettingNames.StoreVatRegistered, "0");

        var again = await staff.PostJsonAsync(Url, request);

        Assert.Equal(HttpStatusCode.OK, again.StatusCode);
        var sale = await again.ReadAsAsync<SaleDto>();
        Assert.Equal((first.Id, 80m, IdNumber), (sale.Id, sale.Total, sale.DiscountIdNumber));
        Assert.Equal(19, await SalesSupport.OnHandAsync(staff, product.Id));
    }

    [Fact]
    public async Task Each_discount_and_invoice_error_is_keyed_and_records_nothing()
    {
        await VatAsync(true);
        var staff = await factory.ClientAsync(Roles.Staff);
        var medicine = await ProductAsync(staff, 112m);
        var equipment = await ProductAsync(staff, 50m, eligible: false);

        async Task<Dictionary<string, string[]>> ErrorsAsync(WalkInSaleRequest request) =>
            await SettingsApi.ErrorsAsync(await staff.PostJsonAsync(Url, request));

        var blank = await ErrorsAsync(Sale(new DiscountRequest(null, " ", null), (medicine, 1)));
        Assert.Equal(["discount.idNumber", "discount.name", "discount.type"], blank.Keys.Order());

        var tooLong = await ErrorsAsync(
            Sale(new DiscountRequest("2", new string('n', 121), new string('1', 41)), (medicine, 1)) with { InvoiceNumber = new string('i', 41) });
        Assert.Equal(["discount.idNumber", "discount.name", "discount.type", "invoiceNumber"], tooLong.Keys.Order());

        var nothing = await ErrorsAsync(Sale(Senior, (equipment, 1)));
        Assert.Equal(["None of these products gets the discount."], nothing["discount.type"]);

        await SetAsync(SettingNames.StoreVatRegistered, "0");
        var unanswered = await ErrorsAsync(Sale(Senior, (medicine, 1)));
        Assert.Equal(["Set whether the store is VAT-registered in System Config first."], unanswered["discount.type"]);
        Assert.Equal(20, await SalesSupport.OnHandAsync(staff, medicine.Id));

        // At the limits, and without a discount, the sale goes through with the setting unanswered.
        var plain = await WalkInSupport.RecordAsync(staff, Sale(null, (medicine, 1)) with { InvoiceNumber = new string('i', 40) });
        Assert.Equal((null, null, null, 112m, 0m), (plain.DiscountType, plain.DiscountName, plain.DiscountIdNumber, plain.Total, plain.DiscountAmount));

        await VatAsync(true);
        await WalkInSupport.RecordAsync(staff, Sale(new DiscountRequest("Senior", new string('n', 120), new string('1', 40)), (medicine, 1)));
    }

    [Fact]
    public async Task A_sale_from_an_inquiry_takes_the_discount_too()
    {
        await VatAsync(false);
        var (inquiryId, lines) = await SalesSupport.ArrangeAsync(factory, new SaleLineSpec(1, 5, 112m));
        var staff = await factory.ClientAsync(Roles.Staff);
        var url = $"/api/admin/inquiries/{inquiryId}/sale";

        var draft = await (await staff.GetAsync($"/api/admin/inquiries/{inquiryId}/sale-draft")).ReadAsAsync<SaleDraftDto>();
        Assert.True(Assert.Single(draft.Items).DiscountEligible);

        var bad = await SettingsApi.ErrorsAsync(await staff.PostJsonAsync(url,
            new RecordSaleRequest([new SaleLineRequest(lines[0].ItemId, 1, 112m)], new DiscountRequest("Senior", "", ""), new string('i', 41), PaymentMethod: "Cash")));
        Assert.Equal(["discount.idNumber", "discount.name", "invoiceNumber"], bad.Keys.Order());

        var response = await staff.PostJsonAsync(url,
            new RecordSaleRequest([new SaleLineRequest(lines[0].ItemId, 1, 112m)], Senior, "INV-1", PaymentMethod: "Cash"));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var sale = await response.ReadAsAsync<SaleDto>();
        Assert.Equal((89.60m, 0m, 22.40m, IdNumber, "INV-1"),
            (sale.Total, sale.VatRemoved, sale.DiscountAmount, sale.DiscountIdNumber, sale.InvoiceNumber));
        Assert.Equal("Recorded a sale of ₱89.60 to Maria Santos with senior citizen discount", await SummaryAsync(sale.Id));
    }

    [Fact]
    public async Task Without_the_Sales_module_only_todays_id_numbers_are_shown()
    {
        await VatAsync(true);
        // Its own number: other tests record sales today with the shared one, which staff may rightly see.
        const string oldIdNumber = "PWD-OLD-31415926";
        var (inquiryId, lines) = await SalesSupport.ArrangeAsync(factory, new SaleLineSpec(1, 5, 112m));
        var staff = await factory.ClientAsync(Roles.Staff);
        var owner = await factory.ClientAsync(Roles.Owner);
        var response = await staff.PostJsonAsync($"/api/admin/inquiries/{inquiryId}/sale",
            new RecordSaleRequest([new SaleLineRequest(lines[0].ItemId, 1, 112m)], Senior with { IdNumber = oldIdNumber }, PaymentMethod: "Cash"));
        var sale = await response.ReadAsAsync<SaleDto>();

        async Task<string?> OnInquiryAsync(HttpClient client) =>
            (await (await client.GetAsync("/api/admin/inquiries?pageSize=100")).ReadAsAsync<PagedResult<InquiryDto>>())
            .Items.Single(i => i.Id == inquiryId).Sale!.DiscountIdNumber;

        async Task<string> RawAsync(HttpClient client, string url) => await (await client.GetAsync(url)).Content.ReadAsStringAsync();

        Assert.Equal(oldIdNumber, await OnInquiryAsync(staff));
        Assert.Equal(HttpStatusCode.OK, (await staff.GetAsync($"{Url}/{sale.Id}")).StatusCode);

        await factory.WithDbAsync(db => db.Sales.Where(s => s.Id == sale.Id)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.SoldAt, DateTimeOffset.UtcNow.AddDays(-2))));

        Assert.Equal(HttpStatusCode.NotFound, (await staff.GetAsync($"{Url}/{sale.Id}")).StatusCode);
        Assert.Null(await OnInquiryAsync(staff));
        Assert.DoesNotContain(oldIdNumber, await RawAsync(staff, "/api/admin/inquiries/customers?pageSize=100"));
        var status = await staff.PutJsonAsync($"/api/admin/inquiries/{inquiryId}/status", new { status = "Closed" });
        Assert.DoesNotContain(oldIdNumber, await status.Content.ReadAsStringAsync());
        var followUp = await staff.PutJsonAsync($"/api/admin/inquiries/{inquiryId}/follow-up", new { followUpOn = (string?)null });
        Assert.DoesNotContain(oldIdNumber, await followUp.Content.ReadAsStringAsync());
        Assert.Equal(oldIdNumber, await OnInquiryAsync(owner));
        Assert.Contains(oldIdNumber, await RawAsync(owner, $"{Url}/{sale.Id}"));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_product_unticked_while_the_sale_waits_for_it_is_not_recorded_with_an_empty_claim(bool fromInquiry)
    {
        await VatAsync(true);
        var staff = await factory.ClientAsync(Roles.Staff);
        var (inquiryId, lines) = await SalesSupport.ArrangeAsync(factory, new SaleLineSpec(1, 5, 112m));
        var product = lines[0].Product;

        var response = await factory.WithDbAsync(async db =>
        {
            // Hold the product's row, as an edit of it would, until the sale is waiting for it.
            await using var transaction = await db.Database.BeginTransactionAsync();
            await db.LockProductAsync(product.Id);
            var sending = fromInquiry
                ? staff.PostJsonAsync($"/api/admin/inquiries/{inquiryId}/sale",
                    new RecordSaleRequest([new SaleLineRequest(lines[0].ItemId, 1, 112m)], Senior, PaymentMethod: "Cash"))
                : staff.PostJsonAsync(Url, Sale(Senior, (product, 1)));
            for (var tries = 0; !await IsWaitingForALockAsync(); tries++)
            {
                Assert.True(tries < 200 && !sending.IsCompleted, "The sale never waited for the product.");
                await Task.Delay(50);
            }
            await db.Products.Where(p => p.Id == product.Id).ExecuteUpdateAsync(p => p.SetProperty(x => x.SeniorPwdDiscount, false));
            await transaction.CommitAsync();
            return await sending;
        });

        var errors = await SettingsApi.ErrorsAsync(response);
        Assert.Equal(["None of these products gets the discount."], errors["discount.type"]);
        Assert.Equal(5, await SalesSupport.OnHandAsync(staff, product.Id));
    }

    private Task<bool> IsWaitingForALockAsync() =>
        factory.WithDbAsync(async db => await db.Database.SqlQueryRaw<int>(
            "SELECT count(*)::int AS \"Value\" FROM pg_stat_activity WHERE datname = current_database() AND wait_event_type = 'Lock'")
            .SingleAsync() > 0);

    [Fact]
    public async Task The_list_filters_by_discount()
    {
        await VatAsync(true);
        var staff = await factory.ClientAsync(Roles.Staff);
        var product = await ProductAsync(staff, 112m);
        var customer = $"Filter {Guid.NewGuid():N}";
        async Task<Guid> RecordAsync(DiscountRequest? discount) =>
            (await WalkInSupport.RecordAsync(staff, Sale(discount, (product, 1)) with { CustomerName = customer })).Id;
        var none = await RecordAsync(null);
        var senior = await RecordAsync(Senior);
        var pwd = await RecordAsync(Senior with { Type = "Pwd" });

        async Task<List<Guid>> IdsAsync(string filter) =>
            (await (await staff.GetAsync($"{Url}?search={Uri.EscapeDataString(customer)}{filter}")).ReadAsAsync<PagedResult<SaleSummaryDto>>())
            .Items.Select(s => s.Id).Order().ToList();

        Assert.Equal(new[] { none, senior, pwd }.Order(), await IdsAsync(""));
        Assert.Equal([senior], await IdsAsync("&discount=senior"));
        Assert.Equal([pwd], await IdsAsync("&discount=pwd"));
        Assert.Equal(new[] { senior, pwd }.Order(), await IdsAsync("&discount=any"));
        var bad = await SettingsApi.ErrorsAsync(await staff.GetAsync($"{Url}?discount=1"));
        Assert.Equal(["Discount must be senior, pwd or any."], bad["discount"]);
    }

    [Fact]
    public async Task Revenue_profit_and_the_total_sort_use_what_was_charged()
    {
        await VatAsync(true);
        var staff = await factory.ClientAsync(Roles.Staff);
        var owner = await factory.ClientAsync(Roles.Owner);
        var product = await ProductAsync(staff, 112m);
        async Task<SalesSummaryDto> SummaryOfAsync() =>
            await (await owner.GetAsync("/api/admin/sales/summary?period=today")).ReadAsAsync<SalesSummaryDto>();
        var before = await SummaryOfAsync();
        var customer = $"Sort {Guid.NewGuid():N}";

        // 112 charged 80, so it sorts below a plain 100 although its gross is higher.
        var discounted = await WalkInSupport.RecordAsync(staff, Sale(Senior, (product, 1)) with { CustomerName = customer });
        var plain = await WalkInSupport.RecordAsync(staff,
            WalkInSupport.Sale("WalkIn", customer, (product.Id, 1, 100m)));

        var after = await SummaryOfAsync();
        Assert.Equal(180m, after.Revenue - before.Revenue);
        Assert.Equal(180m - 2 * 3.25m, after.Profit - before.Profit);
        var sorted = await (await owner.GetAsync($"{Url}?search={Uri.EscapeDataString(customer)}&sort=total&dir=asc"))
            .ReadAsAsync<PagedResult<SaleSummaryDto>>();
        Assert.Equal([(discounted.Id, 80m), (plain.Id, 100m)], sorted.Items.Select(s => (s.Id, s.Total)));
    }

    [Fact]
    public async Task Product_reads_carry_the_flag_it_follows_the_type_when_left_out_and_changes_are_audited()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var category = await TestData.CreateCategoryAsync(staff);
        var medicine = await TestData.CreateProductAsync(staff, TestData.Product(category.Id));
        var device = await TestData.CreateProductAsync(staff,
            TestData.Product(category.Id) with { ProductType = ProductType.MedicalEquipment });
        Assert.True(medicine.SeniorPwdDiscount);
        Assert.False(device.SeniorPwdDiscount);

        var url = $"/api/admin/products/{device.Id}";
        var request = TestData.Product(category.Id, device.Sku) with { ProductType = ProductType.MedicalEquipment };
        var ticked = await (await staff.PutJsonAsync(url, request with { SeniorPwdDiscount = true })).ReadAsAsync<AdminProductDto>();
        Assert.True(ticked.SeniorPwdDiscount);
        // Left out of an edit, the answer stays.
        var kept = await (await staff.PutJsonAsync(url, request)).ReadAsAsync<AdminProductDto>();
        Assert.True(kept.SeniorPwdDiscount);

        var entries = await factory.WithDbAsync(db =>
            db.AuditEntries.AsNoTracking().Where(a => a.TargetId == device.Id.ToString() && a.Action == "product.updated").ToListAsync());
        var change = Assert.Single(Assert.Single(entries).Changes);
        Assert.Equal(("Senior/PWD discount", "No", "Yes"), (change.Field, change.Before, change.After));

        var published = await (await factory.CreateClient().GetAsync("/api/catalog/products?pageSize=48")).Content.ReadAsStringAsync();
        Assert.DoesNotContain("seniorPwd", published, StringComparison.OrdinalIgnoreCase);

        var options = await (await staff.GetAsync($"{Url}/product-options?search={device.Sku}")).ReadAsAsync<List<SaleProductOptionDto>>();
        Assert.True(Assert.Single(options).DiscountEligible);
    }

    [Fact]
    public async Task Store_info_is_for_whoever_records_a_sale_or_holds_sales()
    {
        const string url = "/api/admin/sales/store-info";
        await SetAsync(SettingNames.StoreVatRegistered, "0");
        var seller = await factory.ClientAsync(Roles.Staff);
        Assert.Equal(new StoreInfoDto("", "", "", null), await (await seller.GetAsync(url)).ReadAsAsync<StoreInfoDto>());

        await SetAsync(SettingNames.StoreName, "  Depot  ");
        await SetAsync(SettingNames.StoreAddress, "1 Rizal St");
        await SetAsync(SettingNames.StoreTin, "123-456");
        await VatAsync(false);

        foreach (var permission in new[] { Permissions.RecordSales, Permissions.Inquiries, Permissions.Sales })
        {
            var role = await factory.CreateCustomRoleAsync(permissions: permission);
            var client = await factory.ClientAsync(role);
            Assert.Equal(new StoreInfoDto("Depot", "1 Rizal St", "123-456", false),
                await (await client.GetAsync(url)).ReadAsAsync<StoreInfoDto>());
        }
        Assert.Equal(HttpStatusCode.Forbidden, (await (await factory.ClientAsync(Roles.Investor)).GetAsync(url)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await factory.CreateClient().GetAsync(url)).StatusCode);

        await SetAsync(SettingNames.StoreName, "");
        Assert.Equal("", (await (await seller.GetAsync(url)).ReadAsAsync<StoreInfoDto>()).StoreName);
    }

    [Fact]
    public async Task A_text_setting_may_be_empty_but_not_over_200_characters()
    {
        var superAdmin = await factory.ClientAsync(Roles.SuperAdmin);
        var row = await SettingsApi.GetAsync(superAdmin, SettingNames.StoreAddress);

        await SetAsync(SettingNames.StoreAddress, new string('a', 200));
        await SetAsync(SettingNames.StoreAddress, "");

        var tooLong = await SettingsApi.ErrorsAsync(await SettingsApi.PutAsync(superAdmin, SettingsApi.Item(row.Id, new string('a', 201), row.Remarks)));
        Assert.Equal(["Value must be 200 characters or fewer."], tooLong["items[0].value"]);
        var missing = await SettingsApi.ErrorsAsync(await SettingsApi.PutAsync(superAdmin, SettingsApi.Item(row.Id, null, row.Remarks)));
        Assert.Equal(["Value is required."], missing["items[0].value"]);
    }
}
