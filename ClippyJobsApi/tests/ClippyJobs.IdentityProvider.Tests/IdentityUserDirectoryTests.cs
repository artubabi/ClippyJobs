using ClippyJobs.IdentityProvider.Infrastructure;
using ClippyJobs.IdentityProvider.Infrastructure.Users;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;

namespace ClippyJobs.IdentityProvider.Tests;

[Collection(IdpHostDefinition.Name)]
public sealed class IdentityUserDirectoryTests : IDisposable
{
    private readonly CountingPasswordHasher _hasher = new();
    private readonly ServiceProvider _provider;

    public IdentityUserDirectoryTests(IdpFactory factory)
    {
        _provider = new ServiceCollection()
            .AddLogging()
            .AddSingleton<IPasswordHasher<IdentityUser<Guid>>>(_hasher)
            .AddIdentityProviderUsers(IdpFactory.IdpConnection(factory.Database.ConnectionString))
            .AddScoped<IdentityUserDirectory>()
            .BuildServiceProvider();
    }

    public void Dispose() => _provider.Dispose();

    [Fact]
    public async Task The_right_password_returns_the_id_and_the_roles()
    {
        await using var scope = _provider.CreateAsyncScope();
        var expected = await scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser<Guid>>>().FindByNameAsync(IdpFactory.UserLogin);

        var user = await scope.ServiceProvider.GetRequiredService<IdentityUserDirectory>().AuthenticateAsync(IdpFactory.UserLogin, IdpFactory.UserPassword, CancellationToken.None);

        Assert.Equal(expected!.Id, user!.Id);
        Assert.Equal(["Operator", "Reviewer"], user.Roles.Order());
    }

    [Theory]
    [InlineData(IdpFactory.UserLogin, "wrong")]
    [InlineData("nobody", "wrong")]
    [InlineData("nobody", "")]
    public async Task A_wrong_password_and_an_unknown_login_return_nothing_and_verify_exactly_one_hash(string login, string password)
    {
        await using var scope = _provider.CreateAsyncScope();

        var user = await scope.ServiceProvider.GetRequiredService<IdentityUserDirectory>().AuthenticateAsync(login, password, CancellationToken.None);

        Assert.Null(user);
        Assert.Equal((1, 0), (_hasher.Verifications, _hasher.Hashes));
    }

    private sealed class CountingPasswordHasher : IPasswordHasher<IdentityUser<Guid>>
    {
        private readonly PasswordHasher<IdentityUser<Guid>> _inner = new();

        public int Hashes { get; private set; }

        public int Verifications { get; private set; }

        public string HashPassword(IdentityUser<Guid> user, string password)
        {
            Hashes++;
            return _inner.HashPassword(user, password);
        }

        public PasswordVerificationResult VerifyHashedPassword(IdentityUser<Guid> user, string hashedPassword, string providedPassword)
        {
            Verifications++;
            return _inner.VerifyHashedPassword(user, hashedPassword, providedPassword);
        }
    }
}
