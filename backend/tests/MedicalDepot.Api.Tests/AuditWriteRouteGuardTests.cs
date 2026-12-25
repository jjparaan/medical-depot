using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace MedicalDepot.Api.Tests;

/// <summary>
/// Every write endpoint (anything that is not a GET) is listed here, so adding one forces a human to edit this list
/// and so to see the audit rule: a write use case must take IAuditLog (guarded by the Architecture tests'
/// AuditGuardTests) and record an entry. Same method and route strings as the RBAC matrix.
/// </summary>
public class AuditWriteRouteGuardTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static readonly string[] ExpectedWriteRoutes =
    [
        // Audited by their use cases.
        "POST /api/auth/login", // Login records sign-in success and failure
        "POST /api/admin/categories",
        "POST /api/admin/products",
        "PUT /api/admin/products/{id:guid}",
        "PUT /api/admin/products/{id:guid}/photo",
        "DELETE /api/admin/products/{id:guid}/photo",
        "POST /api/admin/products/{productId:guid}/stock-movements",
        "PUT /api/admin/products/{productId:guid}/batches/{batchId:guid}",
        "POST /api/admin/suppliers",
        "PUT /api/admin/suppliers/{id:guid}",
        "POST /api/admin/purchase-orders",
        "PUT /api/admin/purchase-orders/{id:guid}",
        "POST /api/admin/purchase-orders/{id:guid}/order",
        "POST /api/admin/purchase-orders/{id:guid}/cancel",
        "POST /api/admin/purchase-orders/{id:guid}/close",
        "POST /api/admin/purchase-orders/{id:guid}/receipts",
        "PUT /api/admin/inquiries/status",
        "PUT /api/admin/inquiries/{id:guid}/status",
        "POST /api/admin/inquiries/{id:guid}/notes",
        "PUT /api/admin/inquiries/{id:guid}/follow-up",
        "POST /api/admin/inquiries/{id:guid}/sale",
        "POST /api/admin/sales",
        "POST /api/admin/sales/{id:guid}/void",
        "PUT /api/admin/sales/{id:guid}/payment",
        "PUT /api/admin/cash-counts/today",
        "POST /api/admin/users",
        "PUT /api/admin/users/{id}",
        "POST /api/admin/users/{id}/password",
        "POST /api/admin/users/{id}/unlock",
        "POST /api/admin/settings",
        "PUT /api/admin/settings",
        "PUT /api/admin/roles",
        "POST /api/admin/roles",
        "DELETE /api/admin/roles/{name}",

        // The one justified exemption: a customer's public, anonymous submission has no signed-in actor
        // (SubmitInquiry is on the exemption list in AuditGuardTests); staff actions on it are audited above.
        "POST /api/inquiries",

        // Not audited either (MarkNotificationsRead and MarkAllNotificationsRead are exempt in AuditGuardTests): which
        // notifications a person has read is personal screen state, not a business change.
        "POST /api/notifications/read",
        "POST /api/notifications/read-all",
    ];

    [Fact]
    public void Every_write_route_is_in_the_expected_list_and_the_list_has_no_stale_route()
    {
        _ = factory.Server;
        var actual = factory.Services.GetServices<EndpointDataSource>()
            .SelectMany(s => s.Endpoints)
            .OfType<RouteEndpoint>()
            .SelectMany(endpoint =>
            {
                var pattern = endpoint.RoutePattern.RawText!.TrimEnd('/');
                // An endpoint that accepts any method (no method metadata) can write too: it shows up as "ANY" and must be listed.
                IReadOnlyList<string> methods = endpoint.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods ?? ["ANY"];
                return methods.Where(m => !string.Equals(m, "GET", StringComparison.OrdinalIgnoreCase)).Select(m => $"{m} {pattern}");
            })
            .ToList();

        var added = actual.Except(ExpectedWriteRoutes).Order(StringComparer.Ordinal).ToList();
        var stale = ExpectedWriteRoutes.Except(actual).Order(StringComparer.Ordinal).ToList();

        Assert.True(added.Count == 0 && stale.Count == 0,
            (added.Count == 0 ? "" : $"New write route(s): {string.Join(", ", added)}. Add to ExpectedWriteRoutes and make sure the use case records an audit entry. ")
            + (stale.Count == 0 ? "" : $"Stale route(s): {string.Join(", ", stale)}. Remove from ExpectedWriteRoutes."));
        Assert.Equal(ExpectedWriteRoutes.Order(StringComparer.Ordinal), actual.Order(StringComparer.Ordinal));
    }
}
