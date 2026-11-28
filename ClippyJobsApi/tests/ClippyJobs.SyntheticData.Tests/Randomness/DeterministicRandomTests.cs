using ClippyJobs.SyntheticData.Randomness;

namespace ClippyJobs.SyntheticData.Tests.Randomness;

public class DeterministicRandomTests
{
    [Fact]
    public void Same_seed_gives_the_same_sequence()
    {
        var first = new DeterministicRandom(42);
        var second = new DeterministicRandom(42);

        Assert.Equal(Enumerable.Range(0, 20).Select(_ => first.Next(1000)), Enumerable.Range(0, 20).Select(_ => second.Next(1000)));
    }

    [Fact]
    public void Different_seeds_give_different_sequences()
    {
        var first = new DeterministicRandom(1);
        var second = new DeterministicRandom(2);

        Assert.NotEqual(Enumerable.Range(0, 20).Select(_ => first.Next(1000)), Enumerable.Range(0, 20).Select(_ => second.Next(1000)));
    }

    [Fact]
    public void Produces_a_known_sequence_so_that_generated_data_stays_stable_across_runtimes()
    {
        var random = new DeterministicRandom(12345);

        Assert.Equal([44, 97, 5, 50, 63], Enumerable.Range(0, 5).Select(_ => random.Next(100)));
    }

    [Fact]
    public void Next_stays_in_the_requested_range()
    {
        var random = new DeterministicRandom(7);

        Assert.All(Enumerable.Range(0, 500).Select(_ => random.Next(5, 9)), value => Assert.InRange(value, 5, 8));
    }

    [Fact]
    public void Pick_returns_an_element_of_the_list()
    {
        var random = new DeterministicRandom(7);
        string[] items = ["a", "b", "c"];

        Assert.All(Enumerable.Range(0, 50).Select(_ => random.Pick(items)), item => Assert.Contains(item, items));
    }

    [Fact]
    public void Sample_returns_distinct_elements_without_exceeding_the_list()
    {
        var random = new DeterministicRandom(7);
        string[] items = ["a", "b", "c", "d"];

        var sample = random.Sample(items, 3);
        var all = random.Sample(items, 10);

        Assert.Equal(3, sample.Distinct().Count());
        Assert.Equal(4, all.Count);
        Assert.Equal(items.Order(), all.Order());
    }

    [Fact]
    public void Derive_is_stable_and_depends_on_every_part()
    {
        var a = DeterministicRandom.Derive(1, ["backend", "strong", "0"]);

        Assert.Equal(a, DeterministicRandom.Derive(1, ["backend", "strong", "0"]));
        Assert.NotEqual(a, DeterministicRandom.Derive(2, ["backend", "strong", "0"]));
        Assert.NotEqual(a, DeterministicRandom.Derive(1, ["frontend", "strong", "0"]));
        Assert.NotEqual(a, DeterministicRandom.Derive(1, ["backend", "weak", "0"]));
        Assert.NotEqual(a, DeterministicRandom.Derive(1, ["backend", "strong", "1"]));
        Assert.NotEqual(DeterministicRandom.Derive(1, ["ab", "c"]), DeterministicRandom.Derive(1, ["a", "bc"]));
    }
}
