using MedicalDepot.Api.Common;
using MedicalDepot.Application.Notifications;

namespace MedicalDepot.Api.Endpoints;

public static class NotificationEndpoints
{
    /// <summary>Not under /api/admin: those routes each need exactly one module permission, and this one only needs a sign-in.</summary>
    public static IEndpointRouteBuilder MapNotifications(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/notifications", Get).RequireAuthorization();
        return app;
    }

    private static async Task<IResult> Get(System.Security.Claims.ClaimsPrincipal user, GetNotifications getNotifications) =>
        (await getNotifications.ExecuteAsync(user.ToCurrentUser().Roles)).ToOk();
}
