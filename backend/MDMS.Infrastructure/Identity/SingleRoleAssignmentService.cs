using MDMS.Domain.Constants;
using MDMS.Domain.Entities;
using MDMS.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;

namespace MDMS.Infrastructure.Identity;

/// <summary>
/// Enforces MDMS's single-effective-role-per-user invariant across ASP.NET Core Identity roles.
/// </summary>
public sealed class SingleRoleAssignmentService(
    UserManager<User> userManager,
    RoleManager<IdentityRole<int>> roleManager,
    MdmsDbContext dbContext)
{
    public async Task EnsureRolesExistAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        foreach (var roleName in MdmsRoles.All)
        {
            if (!await roleManager.RoleExistsAsync(roleName))
            {
                var result = await roleManager.CreateAsync(new IdentityRole<int>(roleName));
                if (!result.Succeeded)
                {
                    var errors = string.Join("; ", result.Errors.Select(e => e.Description));
                    throw new InvalidOperationException($"Failed to create Identity role '{roleName}': {errors}");
                }
            }
        }
    }

    public async Task<IdentityResult> SetSingleRoleAsync(
        User user,
        string role,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(user);
        cancellationToken.ThrowIfCancellationRequested();

        var normalizedRole = MdmsRoles.Normalize(role)
            ?? throw new ArgumentException($"Invalid MDMS role '{role}'. Expected one of: {string.Join(", ", MdmsRoles.All)}.", nameof(role));

        if (!await roleManager.RoleExistsAsync(normalizedRole))
        {
            var roleResult = await roleManager.CreateAsync(new IdentityRole<int>(normalizedRole));
            if (!roleResult.Succeeded)
            {
                return roleResult;
            }
        }

        var currentRoles = await userManager.GetRolesAsync(user);
        if (currentRoles.Count == 1 && string.Equals(currentRoles[0], normalizedRole, StringComparison.Ordinal))
        {
            return IdentityResult.Success;
        }

        var ownsTransaction = dbContext.Database.CurrentTransaction is null;
        await using var transaction = ownsTransaction
            ? await dbContext.Database.BeginTransactionAsync(cancellationToken)
            : null;

        if (currentRoles.Count > 0)
        {
            var removeResult = await userManager.RemoveFromRolesAsync(user, currentRoles);
            if (!removeResult.Succeeded)
            {
                if (transaction is not null)
                {
                    await transaction.RollbackAsync(cancellationToken);
                }
                return removeResult;
            }
        }

        var addResult = await userManager.AddToRoleAsync(user, normalizedRole);
        if (!addResult.Succeeded)
        {
            if (transaction is not null)
            {
                await transaction.RollbackAsync(cancellationToken);
            }
            return addResult;
        }

        if (transaction is not null)
        {
            await transaction.CommitAsync(cancellationToken);
        }

        return IdentityResult.Success;
    }
}
