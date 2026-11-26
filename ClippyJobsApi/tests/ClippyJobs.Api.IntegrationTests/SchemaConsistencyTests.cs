using ClippyJobs.Core.Infrastructure.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.Extensions.DependencyInjection;

namespace ClippyJobs.Api.IntegrationTests;

[Collection(ApiHostDefinition.Name)]
public class SchemaConsistencyTests(ClippyJobsApiFactory factory)
{
    [Fact]
    public void Every_mapped_table_and_column_exists_in_the_migrated_schema()
    {
        using var scope = factory.Services.CreateScope();
        var model = scope.ServiceProvider.GetRequiredService<ClippyJobsDbContext>().GetService<IDesignTimeModel>().Model;

        var existing = ReadExistingColumns();
        var missing = new List<string>();
        foreach (var entityType in model.GetEntityTypes())
        {
            var table = StoreObjectIdentifier.Create(entityType, StoreObjectType.Table);
            if (table is null)
            {
                continue;
            }

            foreach (var property in entityType.GetProperties())
            {
                var column = $"{table.Value.Schema ?? "dbo"}.{table.Value.Name}.{property.GetColumnName(table.Value)}";
                if (!existing.Contains(column))
                {
                    missing.Add(column);
                }
            }
        }

        Assert.Empty(missing);
    }

    private HashSet<string> ReadExistingColumns()
    {
        using var connection = factory.Database.OpenConnection();
        using var command = new SqlCommand("SELECT TABLE_SCHEMA, TABLE_NAME, COLUMN_NAME FROM INFORMATION_SCHEMA.COLUMNS", connection);
        using var reader = command.ExecuteReader();

        var columns = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        while (reader.Read())
        {
            columns.Add($"{reader.GetString(0)}.{reader.GetString(1)}.{reader.GetString(2)}");
        }

        return columns;
    }
}
