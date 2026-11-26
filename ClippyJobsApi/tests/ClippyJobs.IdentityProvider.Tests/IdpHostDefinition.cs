namespace ClippyJobs.IdentityProvider.Tests;

// Serial on purpose: tests share one database, and the CLI tests redirect Console.Out
[CollectionDefinition(Name)]
public sealed class IdpHostDefinition : ICollectionFixture<IdpFactory>
{
    public const string Name = "Idp";
}
