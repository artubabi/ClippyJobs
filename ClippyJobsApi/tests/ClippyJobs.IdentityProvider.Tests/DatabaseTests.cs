using ClippyJobs.IdentityProvider.Infrastructure.Persistence;
using ClippyJobs.IdentityProvider.Infrastructure.Provisioning;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace ClippyJobs.IdentityProvider.Tests;

[Collection(IdpHostDefinition.Name)]
public class DatabaseTests(IdpFactory factory)
{
    private int Count(string sql)
    {
        using var connection = factory.Database.OpenConnection();
        using var command = new SqlCommand(sql, connection);
        return (int)command.ExecuteScalar()!;
    }

    [Fact]
    public void Identity_tables_exist_only_in_the_idp_schema()
    {
        var names = "'Users','UserRoles','OpenIddictApplications','OpenIddictAuthorizations','OpenIddictScopes','OpenIddictTokens'";

        Assert.Equal(6, Count($"SELECT COUNT(*) FROM sys.tables WHERE name IN ({names}) AND SCHEMA_NAME(schema_id) = 'idp'"));
        Assert.Equal(0, Count($"SELECT COUNT(*) FROM sys.tables WHERE name IN ({names}) AND SCHEMA_NAME(schema_id) <> 'idp'"));
    }

    [Fact]
    public void Every_mapped_table_and_column_exists_in_the_migrated_schema()
    {
        using var scope = factory.Services.CreateScope();
        var model = scope.ServiceProvider.GetRequiredService<IdpDbContext>().GetService<Microsoft.EntityFrameworkCore.Metadata.IDesignTimeModel>().Model;

        var missing = new List<string>();
        foreach (var entityType in model.GetEntityTypes())
        {
            var table = Microsoft.EntityFrameworkCore.Metadata.StoreObjectIdentifier.Create(entityType, Microsoft.EntityFrameworkCore.Metadata.StoreObjectType.Table);
            foreach (var property in entityType.GetProperties())
            {
                var column = property.GetColumnName(table!.Value);
                var exists = Count(
                    $"SELECT COUNT(*) FROM INFORMATION_SCHEMA.COLUMNS WHERE TABLE_SCHEMA = '{table.Value.Schema}' AND TABLE_NAME = '{table.Value.Name}' AND COLUMN_NAME = '{column}'");
                if (exists == 0)
                {
                    missing.Add($"{table.Value.Schema}.{table.Value.Name}.{column}");
                }
            }
        }

        Assert.Empty(missing);
    }

    [Fact]
    public async Task Provisioning_twice_changes_nothing()
    {
        using var scope = factory.Services.CreateScope();
        var provisioner = scope.ServiceProvider.GetRequiredService<IdentityProvisioner>();
        var before = (Count("SELECT COUNT(*) FROM idp.Users"), Count("SELECT COUNT(*) FROM idp.UserRoles"), Count("SELECT COUNT(*) FROM idp.OpenIddictApplications"));

        await provisioner.ProvisionAsync(CancellationToken.None);
        await provisioner.ProvisionAsync(CancellationToken.None);

        var after = (Count("SELECT COUNT(*) FROM idp.Users"), Count("SELECT COUNT(*) FROM idp.UserRoles"), Count("SELECT COUNT(*) FROM idp.OpenIddictApplications"));
        Assert.Equal(before, after);
        Assert.Equal((1, 2, 1), after);
    }

    [Fact]
    public async Task Provisioning_applies_changed_roles_and_removed_roles_to_existing_users()
    {
        using var scope = factory.Services.CreateScope();
        var options = scope.ServiceProvider.GetRequiredService<IOptions<IdpOptions>>().Value;
        var user = options.Users.Single();
        var original = user.Roles.ToList();
        try
        {
            user.Roles = ["Operator", "Auditor"];
            await scope.ServiceProvider.GetRequiredService<IdentityProvisioner>().ProvisionAsync(CancellationToken.None);

            await using var verifyContext = new IdpDbContext(
                new DbContextOptionsBuilder<IdpDbContext>().UseSqlServer(factory.Database.ConnectionString).Options);
            var roles = await verifyContext.Users.Include(u => u.Roles).Where(u => u.Login == user.Login).SelectMany(u => u.Roles).Select(r => r.Role).ToListAsync();
            Assert.Equal(["Auditor", "Operator"], roles.Order());
        }
        finally
        {
            user.Roles = original;
            await scope.ServiceProvider.GetRequiredService<IdentityProvisioner>().ProvisionAsync(CancellationToken.None);
        }
    }
}
