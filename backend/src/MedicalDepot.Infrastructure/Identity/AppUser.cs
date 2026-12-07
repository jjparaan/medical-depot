using Microsoft.AspNetCore.Identity;

namespace MedicalDepot.Infrastructure.Identity;

public class AppUser : IdentityUser
{
    public string FullName { get; set; } = "";
}
