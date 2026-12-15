using MedicalDepot.Application.Auth;
using MedicalDepot.Domain.Auth;
using MedicalDepot.Domain.Sales;
using Microsoft.EntityFrameworkCore;

namespace MedicalDepot.Api.Tests;

public class SalesPersistenceTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static Sale NewSale(Guid inquiryId, Guid productId, SaleStatus status) => new()
    {
        InquiryId = inquiryId,
        Status = status,
        SoldAt = DateTimeOffset.UtcNow,
        SoldBy = "test",
        Lines = [new SaleLine { ProductId = productId, ProductName = "P", Quantity = 1, UnitPrice = 5m, UnitCost = 3m }],
    };

    [Fact]
    public async Task Owner_holds_sales_by_default_and_staff_and_investor_do_not()
    {
        async Task<string[]> PermissionsOf(string role)
        {
            var client = await factory.ClientAsync(role);
            var me = await (await client.GetAsync("/api/auth/me")).ReadAsAsync<MeResponse>();
            return me.Permissions.ToArray();
        }

        Assert.Contains("sales", await PermissionsOf(Roles.Owner));
        Assert.Contains("sales", await PermissionsOf(Roles.SuperAdmin));
        Assert.DoesNotContain("sales", await PermissionsOf(Roles.Staff));
        Assert.DoesNotContain("sales", await PermissionsOf(Roles.Investor));
    }

    [Fact]
    public async Task An_inquiry_can_have_only_one_completed_sale_but_many_voided_ones()
    {
        var (inquiryId, lines) = await SalesSupport.ArrangeAsync(factory, new SaleLineSpec(1, 5));
        var productId = lines[0].Product.Id;

        await factory.WithDbAsync(async db =>
        {
            db.Sales.Add(NewSale(inquiryId, productId, SaleStatus.Voided));
            db.Sales.Add(NewSale(inquiryId, productId, SaleStatus.Voided));
            db.Sales.Add(NewSale(inquiryId, productId, SaleStatus.Completed));
            await db.SaveChangesAsync();
        });

        await Assert.ThrowsAsync<DbUpdateException>(() => factory.WithDbAsync(async db =>
        {
            db.Sales.Add(NewSale(inquiryId, productId, SaleStatus.Completed));
            await db.SaveChangesAsync();
        }));
    }
}
