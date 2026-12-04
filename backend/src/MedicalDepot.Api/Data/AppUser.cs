using Microsoft.AspNetCore.Identity;

namespace MedicalDepot.Api.Data;

public class AppUser : IdentityUser
{
    public string FullName { get; set; } = "";
}
