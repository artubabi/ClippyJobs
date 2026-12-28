using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging;

namespace ClippyJobs.DbMigrator.DemoUsers;

/// <summary>Creates the missing demo users and roles. Runs at every start of the migrator and never changes the password of an existing user.</summary>
public sealed class DemoUserSeeder(UserManager<IdentityUser<Guid>> users, RoleManager<IdentityRole<Guid>> roles, ILogger<DemoUserSeeder> logger)
{
    public async Task SeedAsync()
    {
        foreach (var demoUser in DemoUser.All)
        {
            await EnsureRoleAsync(demoUser.Role);
            var user = await EnsureUserAsync(demoUser.Login);
            if (!await users.IsInRoleAsync(user, demoUser.Role))
            {
                EnsureSucceeded(await users.AddToRoleAsync(user, demoUser.Role), $"Adding a demo user to the role {demoUser.Role}");
            }
        }

        logger.LogInformation("{UserCount} demo users are present", DemoUser.All.Count);
    }

    private async Task EnsureRoleAsync(string role)
    {
        if (!await roles.RoleExistsAsync(role))
        {
            EnsureSucceeded(await roles.CreateAsync(new IdentityRole<Guid>(role)), $"Creating the role {role}");
        }
    }

    private async Task<IdentityUser<Guid>> EnsureUserAsync(string login)
    {
        if (await users.FindByNameAsync(login) is { } existing)
        {
            return existing;
        }

        var user = new IdentityUser<Guid>(login);
        EnsureSucceeded(await users.CreateAsync(user, password: login), "Creating a demo user");
        return user;
    }

    // The managers report errors in the result and do not throw
    private static void EnsureSucceeded(IdentityResult result, string operation)
    {
        if (!result.Succeeded)
        {
            throw new InvalidOperationException($"{operation} failed: {string.Join(", ", result.Errors.Select(error => error.Code))}");
        }
    }
}
