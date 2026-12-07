using MedicalDepot.Domain.Auth;
using Microsoft.AspNetCore.Authorization;

namespace MedicalDepot.Api.Auth;

public sealed class PermissionRequirement(string permission) : IAuthorizationRequirement
{
    public string Permission { get; } = permission;
}

/// <summary>Grants when any of the caller's roles (the JWT <c>role</c> claims) has the permission, judged live from the cache.</summary>
public sealed class PermissionHandler(PermissionCache cache) : AuthorizationHandler<PermissionRequirement>
{
    protected override Task HandleRequirementAsync(AuthorizationHandlerContext context, PermissionRequirement requirement)
    {
        var roles = context.User.FindAll("role").Select(c => c.Value);
        if (cache.Has(roles, requirement.Permission)) context.Succeed(requirement);
        return Task.CompletedTask;
    }
}

public static class PermissionPolicy
{
    /// <summary>The name of the authorization policy that requires the permission <paramref name="key"/>.</summary>
    public static string Name(string key) => "permission:" + key;
}

public static class PermissionEndpointExtensions
{
    /// <summary>Requires a signed-in caller whose roles hold <paramref name="permission"/> (401 when anonymous, 403 without it).</summary>
    public static TBuilder RequirePermission<TBuilder>(this TBuilder builder, string permission)
        where TBuilder : IEndpointConventionBuilder =>
        builder.RequireAuthorization(PermissionPolicy.Name(permission));
}
