using ClippyJobs.Core.Domain.Abstractions;

namespace ClippyJobs.Core.Domain.Tests.Abstractions;

public class EntityTests
{
    private sealed class First(Guid id) : Entity<Guid>(id);

    private sealed class Second(Guid id) : Entity<Guid>(id);

    [Fact]
    public void Entities_with_the_same_type_and_id_are_equal()
    {
        var id = Guid.NewGuid();

        Assert.Equal(new First(id), new First(id));
        Assert.True(new First(id) == new First(id));
        Assert.Equal(new First(id).GetHashCode(), new First(id).GetHashCode());
    }

    [Fact]
    public void Entities_with_different_ids_are_not_equal()
    {
        Assert.NotEqual(new First(Guid.NewGuid()), new First(Guid.NewGuid()));
        Assert.True(new First(Guid.NewGuid()) != new First(Guid.NewGuid()));
    }

    [Fact]
    public void Entities_of_different_types_are_not_equal_even_with_the_same_id()
    {
        var id = Guid.NewGuid();

        Assert.False(new First(id).Equals(new Second(id)));
    }

    [Fact]
    public void Entity_is_not_equal_to_null()
    {
        Assert.False(new First(Guid.NewGuid()).Equals(null));
    }
}
