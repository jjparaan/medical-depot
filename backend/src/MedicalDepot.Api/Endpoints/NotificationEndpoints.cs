using System.Security.Claims;
using MedicalDepot.Api.Common;
using MedicalDepot.Application.Notifications;

namespace MedicalDepot.Api.Endpoints;

public static class NotificationEndpoints
{
    /// <summary>
    /// Not under /api/admin: those routes each need exactly one module permission, and these only need a sign-in (each use case
    /// limits itself to the kinds the caller's permissions cover). The two POSTs are not audited: read marks are personal screen state.
    /// </summary>
    public static IEndpointRouteBuilder MapNotifications(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/notifications", Get).RequireAuthorization();
        app.MapPost("/api/notifications/read", MarkRead).RequireAuthorization();
        app.MapPost("/api/notifications/read-all", MarkAllRead).RequireAuthorization();
        return app;
    }

    private static async Task<IResult> Get(ClaimsPrincipal user, GetNotifications getNotifications) =>
        (await getNotifications.ExecuteAsync(user.ToCurrentUser())).ToOk();

    private static async Task<IResult> MarkRead(NotificationReadRequest request, ClaimsPrincipal user, MarkNotificationsRead markRead) =>
        (await markRead.ExecuteAsync(request, user.ToCurrentUser())).ToHttp(_ => Results.NoContent());

    private static async Task<IResult> MarkAllRead(ClaimsPrincipal user, MarkAllNotificationsRead markAllRead) =>
        (await markAllRead.ExecuteAsync(user.ToCurrentUser())).ToHttp(_ => Results.NoContent());
}
