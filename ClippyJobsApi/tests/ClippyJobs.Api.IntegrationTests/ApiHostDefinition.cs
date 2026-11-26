namespace ClippyJobs.Api.IntegrationTests;

/// <summary>
/// One shared API host for all integration tests. The tests also run serially: Serilog request logging writes to the
/// static <c>Log.Logger</c>, which parallel hosts would overwrite.
/// </summary>
[CollectionDefinition(Name)]
public sealed class ApiHostDefinition : ICollectionFixture<TestEndpointsFactory>
{
    public const string Name = "Api";
}
