namespace ClippyJobs.Api.IntegrationTests;

// Serial on purpose: all tests share one database
[CollectionDefinition(Name)]
public sealed class ApiHostDefinition : ICollectionFixture<ClippyJobsApiFactory>
{
    public const string Name = "Api";
}
