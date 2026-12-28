using ClippyJobs.IdentityProvider.Infrastructure.Persistence;
using ClippyJobs.IdentityProvider.Infrastructure.Provisioning;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace ClippyJobs.IdentityProvider.Tests;

[Collection(IdpHostDefinition.Name)]
public class DatabaseTests(IdpFactory factory)
{
    private static Task Provision(IServiceScope scope) =>
        scope.ServiceProvider.GetServices<IHostedService>().OfType<ProvisioningHostedService>().Single().StartAsync(CancellationToken.None);

    private int Count(string sql)
    {
        using var connection = factory.Database.OpenConnection();
        using var command = new SqlCommand(sql, connection);
        return (int)command.ExecuteScalar()!;
    }

    [Fact]
    public void Identity_tables_exist_only_in_the_idp_schema()
    {
        var names = "'AspNetUsers','AspNetRoles','AspNetUserRoles','AspNetUserClaims','AspNetRoleClaims','AspNetUserLogins','AspNetUserTokens','OpenIddictApplications','OpenIddictAuthorizations','OpenIddictScopes','OpenIddictTokens'";

        Assert.Equal(11, Count($"SELECT COUNT(*) FROM sys.tables WHERE name IN ({names}) AND SCHEMA_NAME(schema_id) = 'idp'"));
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
    public void The_former_user_tables_are_gone() =>
        Assert.Equal(0, Count("SELECT COUNT(*) FROM sys.tables WHERE name IN ('Users','UserRoles') AND SCHEMA_NAME(schema_id) = 'idp'"));

    [Fact]
    public async Task Provisioning_again_changes_no_client_and_no_user()
    {
        const string users = "SELECT COALESCE(CHECKSUM_AGG(CHECKSUM(Id, UserName, PasswordHash, SecurityStamp, ConcurrencyStamp)), 0) FROM idp.AspNetUsers";
        using var scope = factory.Services.CreateScope();
        var before = Count(users);

        await Provision(scope);
        await Provision(scope);

        Assert.Equal(before, Count(users));
        Assert.Equal((1, 2, 4), (Count("SELECT COUNT(*) FROM idp.AspNetUsers"), Count("SELECT COUNT(*) FROM idp.AspNetUserRoles"), Count("SELECT COUNT(*) FROM idp.OpenIddictApplications")));
    }
}
