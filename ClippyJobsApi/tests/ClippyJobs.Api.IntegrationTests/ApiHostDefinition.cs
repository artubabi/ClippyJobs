namespace ClippyJobs.Api.IntegrationTests;

// Serial on purpose: Serilog request logging writes to the static Log.Logger, which parallel hosts would overwrite
[CollectionDefinition(Name)]
public sealed class ApiHostDefinition : ICollectionFixture<TestEndpointsFactory>
{
    public const string Name = "Api";
}
