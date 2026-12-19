using MedicalDepot.Application.Catalog;
using MedicalDepot.Application.Common;
using MedicalDepot.Application.Dashboard;
using MedicalDepot.Domain.Auth;

namespace MedicalDepot.Api.Tests;

public class ExpiryAlertsTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static DateOnly Today => BatchSupport.Today;

    /// <summary>Arranges one tracked product with an expired batch (4 units), one expiring in 90 days (3), one in 91 days (2) and one far off (1).</summary>
    private async Task<(HttpClient Owner, AdminProductDto Product)> ArrangeAsync()
    {
        var owner = await factory.ClientAsync(Roles.Owner);
        var product = await BatchSupport.TrackedProductAsync(owner);
        await BatchSupport.ReceiveAsync(owner, product.Id, 4, "EXP", Today.AddDays(10));
        await BatchSupport.ReceiveAsync(owner, product.Id, 3, "EDGE", Today.AddDays(90));
        await BatchSupport.ReceiveAsync(owner, product.Id, 2, "PAST-EDGE", Today.AddDays(91));
        await BatchSupport.ReceiveAsync(owner, product.Id, 1, "FAR", Today.AddDays(500));
        var exp = (await BatchSupport.BatchesAsync(owner, product.Id)).Single(b => b.LotNumber == "EXP");
        await BatchSupport.SetExpiryAsync(owner, product.Id, exp, Today.AddDays(-2));
        return (owner, product);
    }

    private static async Task<DashboardSummary> SummaryAsync(HttpClient client) =>
        await (await client.GetAsync("/api/admin/dashboard/summary")).ReadAsAsync<DashboardSummary>();

    [Fact]
    public async Task The_dashboard_counts_expired_and_expiring_soon_batches_with_their_units_and_lists_them_soonest_first()
    {
        var (owner, product) = await ArrangeAsync();

        var summary = await SummaryAsync(owner);

        var mine = summary.ExpiryList.Where(i => i.ProductId == product.Id).ToList();
        Assert.Equal(["EXP", "EDGE"], mine.Select(i => i.LotNumber)); // 91 days out and FAR are not flagged
        Assert.Equal(-2, mine[0].DaysLeft);
        Assert.Equal(90, mine[1].DaysLeft);
        Assert.True(summary.ExpiredBatches >= 1 && summary.ExpiredUnits >= 4);
        Assert.True(summary.ExpiringSoonBatches >= 1 && summary.ExpiringSoonUnits >= 3);
    }

    [Fact]
    public async Task An_empty_batch_is_not_flagged()
    {
        var (owner, product) = await ArrangeAsync();
        var exp = (await BatchSupport.BatchesAsync(owner, product.Id)).Single(b => b.LotNumber == "EXP");
        await owner.PostJsonAsync(BatchSupport.StockUrl(product.Id),
            new Application.Inventory.StockMovementRequest(-4, Domain.Inventory.StockReason.Expired, null, BatchId: exp.Id));

        var summary = await SummaryAsync(owner);

        Assert.DoesNotContain(summary.ExpiryList, i => i.ProductId == product.Id && i.LotNumber == "EXP");
    }

    [Fact]
    public async Task The_products_list_filters_by_expired_and_by_expiring_soon()
    {
        var (owner, product) = await ArrangeAsync();

        var expired = await (await owner.GetAsync("/api/admin/products?expiry=expired&pageSize=100")).ReadAsAsync<PagedResult<AdminProductDto>>();
        var soon = await (await owner.GetAsync("/api/admin/products?expiry=soon&pageSize=100")).ReadAsAsync<PagedResult<AdminProductDto>>();
        var ignored = await (await owner.GetAsync("/api/admin/products?expiry=nonsense&pageSize=100")).ReadAsAsync<PagedResult<AdminProductDto>>();

        Assert.Contains(expired.Items, p => p.Id == product.Id);
        Assert.Contains(soon.Items, p => p.Id == product.Id);
        Assert.True(ignored.Total >= expired.Total);
    }

    [Fact]
    public async Task The_alert_window_comes_from_the_expiry_alert_days_setting()
    {
        var (owner, product) = await ArrangeAsync();
        var superAdmin = await factory.ClientAsync(Roles.SuperAdmin);
        await using var _ = await SettingsApi.OverrideAsync(superAdmin, "expiry_alert_days", "100");

        var summary = await SummaryAsync(owner);

        Assert.Contains(summary.ExpiryList, i => i.ProductId == product.Id && i.LotNumber == "PAST-EDGE"); // 91 days now counts
        Assert.DoesNotContain(summary.ExpiryList, i => i.ProductId == product.Id && i.LotNumber == "FAR");
    }

    [Fact]
    public async Task The_list_is_capped_by_the_dashboard_expiry_list_size_setting()
    {
        var (owner, _) = await ArrangeAsync();
        var superAdmin = await factory.ClientAsync(Roles.SuperAdmin);
        await using var _ = await SettingsApi.OverrideAsync(superAdmin, "dashboard_expiry_list_size", "1");

        Assert.Single((await SummaryAsync(owner)).ExpiryList);
    }
}
