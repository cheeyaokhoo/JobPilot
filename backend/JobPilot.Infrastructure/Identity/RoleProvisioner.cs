using Microsoft.AspNetCore.Identity;

namespace JobPilot.Infrastructure.Identity;

public static class RoleProvisioner
{
    public static async Task EnsureRolesAsync(RoleManager<IdentityRole> roleManager)
    {
        foreach (var role in new[] { RoleNames.Admin, RoleNames.User })
        {
            if (!await roleManager.RoleExistsAsync(role))
            {
                var result = await roleManager.CreateAsync(new IdentityRole(role));
                if (!result.Succeeded && !await roleManager.RoleExistsAsync(role))
                {
                    throw new InvalidOperationException($"Could not provision the {role} role.");
                }
            }
        }
    }
}
