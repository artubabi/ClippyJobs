using ClippyJobs.IdentityProvider.Domain.Users;

namespace ClippyJobs.IdentityProvider.Domain.Tests;

public class UserTests
{
    private static readonly FakePasswordHasher Hasher = new();

    [Fact]
    public void A_new_user_has_an_id_login_hash_and_roles()
    {
        var user = new User("alice", "hash", ["Operator", "Reviewer"]);

        Assert.NotEqual(Guid.Empty, user.Id);
        Assert.Equal("alice", user.Login);
        Assert.Equal("hash", user.PasswordHash);
        Assert.Equal(["Operator", "Reviewer"], user.RoleNames.Order());
    }

    [Fact]
    public void Duplicate_roles_are_stored_once()
    {
        var user = new User("alice", "hash", ["A", "A", "B"]);

        Assert.Equal(["A", "B"], user.RoleNames.Order());
        Assert.Equal(2, user.Roles.Count);
    }

    [Fact]
    public void Roles_belong_to_the_user()
    {
        var user = new User("alice", "hash", ["A"]);

        Assert.All(user.Roles, role => Assert.Equal(user.Id, role.UserId));
    }

    [Fact]
    public void Replacing_roles_adds_new_ones()
    {
        var user = new User("alice", "hash", ["A"]);

        user.ReplaceRoles(["A", "B"]);

        Assert.Equal(["A", "B"], user.RoleNames.Order());
    }

    [Fact]
    public void Replacing_roles_removes_missing_ones()
    {
        var user = new User("alice", "hash", ["A", "B"]);

        user.ReplaceRoles(["B"]);

        Assert.Equal(["B"], user.RoleNames);
    }

    [Fact]
    public void Replacing_roles_keeps_the_existing_role_objects()
    {
        var user = new User("alice", "hash", ["A", "B"]);
        var kept = user.Roles.Single(role => role.Role == "B");

        user.ReplaceRoles(["B", "C"]);

        Assert.Same(kept, user.Roles.Single(role => role.Role == "B"));
    }

    [Fact]
    public void Replacing_roles_ignores_duplicates_and_is_idempotent()
    {
        var user = new User("alice", "hash", ["A", "B"]);

        user.ReplaceRoles(["B", "C", "C"]);
        user.ReplaceRoles(["B", "C"]);

        Assert.Equal(["B", "C"], user.RoleNames.Order());
    }

    [Fact]
    public void Replacing_roles_with_none_removes_all()
    {
        var user = new User("alice", "hash", ["A"]);

        user.ReplaceRoles([]);

        Assert.Empty(user.RoleNames);
    }

    [Fact]
    public void Changing_the_password_hash_replaces_it()
    {
        var user = new User("alice", "old", []);

        user.ChangePasswordHash("new");

        Assert.Equal("new", user.PasswordHash);
    }

    [Fact]
    public void Verifying_the_right_password_succeeds()
    {
        var user = new User("alice", Hasher.Hash("S3cret!"), []);

        Assert.True(user.VerifyPassword("S3cret!", Hasher));
    }

    [Fact]
    public void Verifying_a_wrong_password_fails()
    {
        var user = new User("alice", Hasher.Hash("S3cret!"), []);

        Assert.False(user.VerifyPassword("other", Hasher));
    }

    [Fact]
    public void Verification_uses_the_current_hash()
    {
        var user = new User("alice", Hasher.Hash("old"), []);

        user.ChangePasswordHash(Hasher.Hash("new"));

        Assert.False(user.VerifyPassword("old", Hasher));
        Assert.True(user.VerifyPassword("new", Hasher));
    }
}
