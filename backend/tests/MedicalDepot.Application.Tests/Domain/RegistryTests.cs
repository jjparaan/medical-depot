using MedicalDepot.Domain.Auth;
using MedicalDepot.Domain.Common;

namespace MedicalDepot.Application.Tests.Domain;

public class RegistryTests
{
    [Fact]
    public void Only_system_config_and_roles_are_reserved_for_superadmin()
    {
        Assert.Equal([Permissions.SystemConfig, Permissions.Roles], Permissions.All.Where(p => p.SuperAdminOnly).Select(p => p.Key));
        Assert.True(Permissions.IsSuperAdminOnly(Permissions.Roles));
        Assert.False(Permissions.IsSuperAdminOnly(Permissions.Products));
        Assert.False(Permissions.IsSuperAdminOnly("unknown"));
    }

    [Fact]
    public void Only_users_is_reserved_for_owner_and_superadmin()
    {
        Assert.Equal([Permissions.Users], Permissions.All.Where(p => p.OwnerOrAbove).Select(p => p.Key));
        Assert.DoesNotContain(Permissions.All, p => p.OwnerOrAbove && p.SuperAdminOnly);
    }

    [Theory]
    [InlineData("users", "Owner", true)]
    [InlineData("users", "Staff", false)]
    [InlineData("users", "Investor", false)]
    [InlineData("users", "Head Cashier", false)]
    [InlineData("roles", "Owner", false)]
    [InlineData("system_config", "Staff", false)]
    [InlineData("products", "Staff", true)]
    [InlineData("products", "Head Cashier", true)]
    [InlineData("sales", "Owner", true)]
    [InlineData("audit", "Owner", true)]
    [InlineData("audit", "Staff", true)]
    [InlineData("audit", "Investor", true)]
    [InlineData("audit", "Head Cashier", true)]
    [InlineData("unknown", "Owner", false)]
    public void A_stored_grant_counts_only_when_the_role_may_hold_the_module(string permission, string role, bool counts)
    {
        Assert.Equal(counts, Permissions.IsGrantable(permission, role));
    }

    [Fact]
    public void Permission_keys_are_unique_and_known()
    {
        Assert.Equal(Permissions.All.Count, Permissions.All.Select(p => p.Key).Distinct().Count());
        Assert.All(Permissions.All, p => Assert.True(Permissions.IsKnown(p.Key)));
        Assert.False(Permissions.IsKnown("Dashboard")); // keys are case-sensitive
    }

    [Fact]
    public void The_four_roles_are_listed_superadmin_first()
    {
        Assert.Equal(["SuperAdmin", "Owner", "Staff", "Investor"], Roles.BuiltIn);
    }

    [Fact]
    public void Reports_follows_inquiries_in_the_registry_and_is_not_reserved_for_superadmin()
    {
        Assert.Equal(
            ["dashboard", "products", "purchasing", "inquiries", "record_sales", "sales", "reports", "users", "system_config", "roles", "audit"],
            Permissions.All.Select(p => p.Key));
        Assert.Equal("reports", Permissions.Reports);
        var reports = Permissions.All.Single(p => p.Key == Permissions.Reports);
        Assert.Equal("Reports", reports.Label);
        Assert.Equal("Inquiry demand and stock reports.", reports.Description);
        Assert.False(reports.SuperAdminOnly);
        var recordSales = Permissions.All.Single(p => p.Key == Permissions.RecordSales);
        Assert.Equal(("Record sales", "Record sales that did not come from an inquiry, see the sales list and count the cash at the end of the day."), (recordSales.Label, recordSales.Description));
        Assert.False(recordSales.SuperAdminOnly || recordSales.OwnerOrAbove);
        Assert.Equal("sales", Permissions.Sales);
        Assert.Equal(
            "Void sales, correct how a sale was paid, see revenue and profit, and see earlier days on the Sales page and earlier cash counts.",
            Permissions.All.Single(p => p.Key == Permissions.Sales).Description);
        Assert.False(Permissions.IsSuperAdminOnly(Permissions.Sales));
    }

    [Theory]
    [InlineData("  Ibuprofen 200mg (Tablet)  ", "ibuprofen-200mg-tablet")]
    [InlineData("Ácido", "cido")]
    [InlineData("---", "")]
    public void Slugs_are_lowercase_ascii_with_single_dashes(string text, string slug)
    {
        Assert.Equal(slug, Slugger.From(text));
    }

    [Fact]
    public void Audit_is_listed_after_roles_and_is_grantable_to_any_role()
    {
        Assert.Equal("audit", Permissions.Audit);
        Assert.Equal("audit", Permissions.All[^1].Key);
        var audit = Permissions.All.Single(p => p.Key == Permissions.Audit);
        Assert.Equal("Audit log", audit.Label);
        Assert.Equal("Who did what, and when.", audit.Description);
        Assert.False(audit.SuperAdminOnly);
        Assert.False(audit.OwnerOrAbove);
        Assert.True(Permissions.IsKnown("audit"));
    }
}
