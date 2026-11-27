using System.Text.RegularExpressions;
using ClippyJobs.Core.Domain.Abstractions;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace ClippyJobs.Core.Infrastructure.Persistence;

public class ClippyJobsDbContext(DbContextOptions<ClippyJobsDbContext> options) : DbContext(options), IUnitOfWork
{
    private const int UniqueIndexViolation = 2601;
    private const int UniqueConstraintViolation = 2627;

    private static readonly Regex ConstraintName = new(@"(?:constraint|unique index) '([^']+)'", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    public override async Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        try
        {
            return await base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
        }
        catch (DbUpdateConcurrencyException exception)
        {
            throw new ConcurrencyConflictException(exception, [.. exception.Entries.Select(entry => entry.Entity)]);
        }
        catch (DbUpdateException exception) when (exception.InnerException is SqlException { Number: UniqueIndexViolation or UniqueConstraintViolation } sqlException)
        {
            throw new UniqueConstraintViolationException(ConstraintName.Match(sqlException.Message).Groups[1].Value, exception);
        }
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(ClippyJobsDbContext).Assembly);
    }
}
