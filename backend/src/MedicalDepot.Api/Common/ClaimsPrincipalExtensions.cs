using System.Security.Claims;
using MedicalDepot.Application.Abstractions;

namespace MedicalDepot.Api.Common;

public static class ClaimsPrincipalExtensions
{
    /// <summary>The caller as the use cases see it, read from the access token's claims (<c>sub</c>, <c>username</c>, <c>name</c>, <c>role</c>).</summary>
    public static CurrentUser ToCurrentUser(this ClaimsPrincipal principal) => new(
        principal.FindFirstValue("sub"),
        principal.FindFirstValue("username"),
        principal.FindFirstValue("name"),
        principal.FindAll("role").Select(c => c.Value).ToArray());
}
