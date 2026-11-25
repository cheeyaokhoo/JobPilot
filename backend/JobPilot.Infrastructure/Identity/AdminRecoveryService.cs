using Microsoft.AspNetCore.Identity;
using JobPilot.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace JobPilot.Infrastructure.Identity;

public sealed class AdminRecoveryService(JobPilotDbContext db, UserManager<ApplicationUser> users)
{
    public async Task<AdminCommandResult> ResetAdminPasswordAsync(string? email, string? password, string? confirmation)
    {
        email = email?.Trim();
        if (string.IsNullOrWhiteSpace(email) || email.Length > 256 || !new System.ComponentModel.DataAnnotations.EmailAddressAttribute().IsValid(email))
            return AdminCommandResult.Failure("A valid Admin email address is required.");
        if (string.IsNullOrEmpty(password) || password.Length < 12)
            return AdminCommandResult.Failure("The password must be at least 12 characters.");
        if (!string.Equals(password, confirmation, StringComparison.Ordinal))
            return AdminCommandResult.Failure("Password confirmation did not match.");

        var admin = await users.FindByEmailAsync(email);
        if (admin is null || !await users.IsInRoleAsync(admin, RoleNames.Admin))
            return AdminCommandResult.Failure("The specified account is not an existing Admin account.");

        await using var transaction = await db.Database.BeginTransactionAsync();
        var token = await users.GeneratePasswordResetTokenAsync(admin);
        var reset = await users.ResetPasswordAsync(admin, token, password);
        if (!reset.Succeeded)
        {
            await transaction.RollbackAsync();
            return AdminCommandResult.Failure("Identity rejected the new password; the password was not changed.");
        }

        var unlock = await users.SetLockoutEndDateAsync(admin, null);
        var resetFailures = await users.ResetAccessFailedCountAsync(admin);
        if (!unlock.Succeeded || !resetFailures.Succeeded)
        {
            await transaction.RollbackAsync();
            return AdminCommandResult.Failure("The password reset could not clear the Admin lockout state; no changes were saved.");
        }

        await transaction.CommitAsync();
        return AdminCommandResult.Success("Admin password reset and lockout cleared. Existing sessions will be rejected when Identity validates their security stamp.");
    }
}
