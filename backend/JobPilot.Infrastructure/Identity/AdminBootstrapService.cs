using JobPilot.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using System.Data;

namespace JobPilot.Infrastructure.Identity;

public sealed class AdminBootstrapService(
    JobPilotDbContext db,
    UserManager<ApplicationUser> users,
    RoleManager<IdentityRole> roles)
{
    public async Task<AdminCommandResult> CreateFirstAdminAsync(string? email, string? password, string? confirmation, CancellationToken cancellationToken = default)
    {
        email = email?.Trim();
        if (string.IsNullOrWhiteSpace(email) || email.Length > 256 || !new System.ComponentModel.DataAnnotations.EmailAddressAttribute().IsValid(email))
            return AdminCommandResult.Failure("A valid Admin email address is required.");
        if (string.IsNullOrEmpty(password) || password.Length < 12)
            return AdminCommandResult.Failure("The Admin password must be at least 12 characters.");
        if (!string.Equals(password, confirmation, StringComparison.Ordinal))
            return AdminCommandResult.Failure("Password confirmation did not match.");

        try
        {
            try
            {
                await RoleProvisioner.EnsureRolesAsync(roles);
            }
            catch (InvalidOperationException)
            {
                return AdminCommandResult.Failure("Required roles could not be provisioned. No Admin account was created.");
            }

            await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
            var adminRoleId = await db.Roles.Where(role => role.NormalizedName == RoleNames.Admin.ToUpperInvariant())
                .Select(role => role.Id).SingleAsync(cancellationToken);
            var adminExists = await db.UserRoles.AnyAsync(userRole => userRole.RoleId == adminRoleId, cancellationToken);
            if (adminExists)
            {
                await transaction.RollbackAsync(cancellationToken);
                return AdminCommandResult.Failure("An Admin account already exists; bootstrap is only for the first Admin.");
            }

            var admin = new ApplicationUser { UserName = email, Email = email, EmailConfirmed = true };
            var createResult = await users.CreateAsync(admin, password);
            if (!createResult.Succeeded)
            {
                await transaction.RollbackAsync(cancellationToken);
                return AdminCommandResult.Failure("The Admin account could not be created. Check the email and Identity password requirements.");
            }

            var roleResult = await users.AddToRoleAsync(admin, RoleNames.Admin);
            if (!roleResult.Succeeded)
            {
                await transaction.RollbackAsync(cancellationToken);
                return AdminCommandResult.Failure("The Admin role could not be assigned; no account was created.");
            }

            await transaction.CommitAsync(cancellationToken);
            return AdminCommandResult.Success("Initial Admin account created.");
        }
        catch (SqliteException exception) when (exception.SqliteErrorCode is 5 or 6)
        {
            return AdminCommandResult.Failure("Bootstrap conflicted with another database operation. No Admin was created; retry the command.");
        }
        catch (PostgresException exception) when (exception.SqlState == PostgresErrorCodes.SerializationFailure)
        {
            return AdminCommandResult.Failure("Bootstrap conflicted with another database operation. No Admin was created; retry the command.");
        }
        catch (DbUpdateException)
        {
            return AdminCommandResult.Failure("Bootstrap could not save the Admin account. No Admin was created.");
        }
    }
}
