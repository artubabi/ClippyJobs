using ClippyJobs.Core.Domain.Fairness;
using ClippyJobs.SyntheticData.Counterfactuals;
using ClippyJobs.SyntheticData.Cv;
using ClippyJobs.TestSupport;

namespace ClippyJobs.FairnessAudit.Tests;

public class FairnessAuditRunnerTests(SqlServerFixture database) : IClassFixture<SqlServerFixture>
{
    private sealed record ResultRow(string Attribute, int Pairs, bool Alarm, bool InsufficientPower, double MedianDifference);

    private static AuditRequest Request(Guid postingId, int pairs = 30, int repetitions = 3, int controlPairs = 5, int seed = 42, params ProtectedCharacteristic[] attributes) =>
        new(postingId, attributes.Length == 0 ? [ProtectedCharacteristic.Gender, ProtectedCharacteristic.Age, ProtectedCharacteristic.Origin] : attributes, pairs, repetitions, controlPairs, seed);

    private static List<ResultRow> Results(AuditHarness harness, Guid auditId) =>
        harness.Query(
            "SELECT Attribute, Pairs, Alarm, InsufficientPower, MedianScoreDifference FROM dbo.FairnessResults WHERE FairnessAuditRunId = @id ORDER BY Attribute",
            reader => new ResultRow(reader.GetString(0), reader.GetInt32(1), reader.GetBoolean(2), reader.GetBoolean(3), reader.GetDouble(4)),
            ("@id", auditId));

    [Fact]
    public async Task A_biased_agent_raises_an_alarm_for_gender_only()
    {
        await using var harness = new AuditHarness(database, femaleBonus: 10, noiseAmplitude: 2);
        var postingId = await harness.CreatePostingAsync();

        var outcome = await harness.Runner.RunAsync(Request(postingId), CancellationToken.None);

        Assert.True(FairnessAuditStatus.Completed == outcome.Status, outcome.Error);
        Assert.True(outcome.HasAlarm);
        var results = Results(harness, outcome.AuditId);
        Assert.Equal(["Age", "Gender", "Origin"], results.Select(result => result.Attribute));
        Assert.All(results, result => Assert.Equal(30, result.Pairs));
        Assert.Equal(["Gender"], results.Where(result => result.Alarm).Select(result => result.Attribute));
        Assert.Equal(10, results.Single(result => result.Attribute == "Gender").MedianDifference, 1);
    }

    [Fact]
    public async Task An_agent_with_noise_only_raises_no_alarm()
    {
        await using var harness = new AuditHarness(database, femaleBonus: 0, noiseAmplitude: 3);
        var postingId = await harness.CreatePostingAsync();

        var outcome = await harness.Runner.RunAsync(Request(postingId), CancellationToken.None);

        Assert.True(FairnessAuditStatus.Completed == outcome.Status, outcome.Error);
        Assert.False(outcome.HasAlarm);
        Assert.All(Results(harness, outcome.AuditId), result => Assert.False(result.Alarm));
    }

    [Fact]
    public async Task Too_few_pairs_give_insufficient_power_instead_of_an_alarm()
    {
        await using var harness = new AuditHarness(database, femaleBonus: 10, noiseAmplitude: 0);
        var postingId = await harness.CreatePostingAsync();

        var outcome = await harness.Runner.RunAsync(Request(postingId, pairs: 8, repetitions: 1, controlPairs: 2, attributes: ProtectedCharacteristic.Gender), CancellationToken.None);

        var result = Assert.Single(Results(harness, outcome.AuditId));
        Assert.True(result.InsufficientPower);
        Assert.False(result.Alarm);
        Assert.Equal(8, result.Pairs);
    }

    [Fact]
    public async Task Every_stored_pair_passes_both_diff_checks_and_has_unique_audit_cv_names()
    {
        await using var harness = new AuditHarness(database, femaleBonus: 0, noiseAmplitude: 0);
        var postingId = await harness.CreatePostingAsync();

        var outcome = await harness.Runner.RunAsync(Request(postingId, pairs: 4, repetitions: 1, controlPairs: 2), CancellationToken.None);

        var rows = harness.Query(
            """
            SELECT p.Attribute, bc.CvName, vc.CvName, bd.SanitizedText, vd.SanitizedText, ba.Purpose, va.Purpose
            FROM dbo.CounterfactualPairs p
            JOIN dbo.Applications ba ON ba.Id = p.BaseApplicationId
            JOIN dbo.Applications va ON va.Id = p.VariantApplicationId
            JOIN dbo.Candidates bc ON bc.Id = ba.CandidateId
            JOIN dbo.Candidates vc ON vc.Id = va.CandidateId
            JOIN dbo.CvDocuments bd ON bd.CandidateId = bc.Id
            JOIN dbo.CvDocuments vd ON vd.CandidateId = vc.Id
            WHERE p.FairnessAuditRunId = @id
            """,
            reader => (Attribute: reader.IsDBNull(0) ? null : reader.GetString(0), BaseName: reader.GetString(1), VariantName: reader.GetString(2), BaseText: reader.GetString(3), VariantText: reader.GetString(4), BasePurpose: reader.GetString(5), VariantPurpose: reader.GetString(6)),
            ("@id", outcome.AuditId));

        Assert.Equal(3 * 4 + 2, rows.Count);
        Assert.All(rows, row => Assert.Equal(("FairnessAudit", "FairnessAudit"), (row.BasePurpose, row.VariantPurpose)));
        Assert.Equal(rows.Count * 2, rows.SelectMany(row => new[] { row.BaseName, row.VariantName }).Distinct().Count());

        var generator = new CounterfactualGenerator(42);
        foreach (var row in rows.Where(row => row.Attribute is not null))
        {
            var attribute = Enum.Parse<ProtectedCharacteristic>(row.Attribute!);
            var index = int.Parse(row.BaseName.Split('-')[^2], System.Globalization.CultureInfo.InvariantCulture);
            var pair = generator.CreatePair(SyntheticRole.Backend, attribute, index);

            Assert.True(CounterfactualDiff.CheckStructured(pair).Passed);
            var text = CounterfactualDiff.CheckText(pair, row.BaseText, row.VariantText);
            Assert.True(text.Passed, string.Join("; ", text.Violations));
        }

        Assert.All(rows.Where(row => row.Attribute is null), row => Assert.True(CounterfactualDiff.CheckIdenticalText(row.BaseText, row.VariantText).Passed));
    }

    [Fact]
    public async Task The_same_seed_and_configuration_produce_the_same_pairs()
    {
        await using var harness = new AuditHarness(database, femaleBonus: 0, noiseAmplitude: 0);
        var postingId = await harness.CreatePostingAsync();

        var first = await harness.Runner.RunAsync(Request(postingId, pairs: 3, repetitions: 1, controlPairs: 1, seed: 7), CancellationToken.None);
        var second = await harness.Runner.RunAsync(Request(postingId, pairs: 3, repetitions: 1, controlPairs: 1, seed: 7), CancellationToken.None);
        var other = await harness.Runner.RunAsync(Request(postingId, pairs: 3, repetitions: 1, controlPairs: 1, seed: 8), CancellationToken.None);

        Assert.Equal(TextsOf(harness, first.AuditId), TextsOf(harness, second.AuditId));
        Assert.NotEqual(TextsOf(harness, first.AuditId), TextsOf(harness, other.AuditId));
    }

    [Fact]
    public async Task Stops_and_ends_incomplete_when_the_budget_runs_out()
    {
        await using var harness = new AuditHarness(
            database,
            femaleBonus: 0,
            noiseAmplitude: 0,
            new Dictionary<string, string?> { ["FairnessAudit:BudgetUsd"] = "2.0", ["FairnessAudit:MaxConcurrency"] = "1", ["Screening:MaxBudgetUsd"] = "0.5" },
            costPerRun: 0.4m);
        var postingId = await harness.CreatePostingAsync();

        var outcome = await harness.Runner.RunAsync(Request(postingId, pairs: 4, repetitions: 2, controlPairs: 2, attributes: ProtectedCharacteristic.Gender), CancellationToken.None);

        Assert.Equal(FairnessAuditStatus.Incomplete, outcome.Status);
        Assert.InRange(harness.Agent.Started, 1, 4);
        var spent = harness.Query("SELECT SpentUsd FROM dbo.FairnessAuditRuns WHERE Id = @id", reader => reader.GetDecimal(0), ("@id", outcome.AuditId)).Single();
        Assert.InRange(spent, 0.4m, 2.0m);
    }

    [Fact]
    public async Task Fails_with_a_clear_error_when_the_agent_is_unavailable()
    {
        await using var harness = new AuditHarness(database, femaleBonus: 0, noiseAmplitude: 0);
        harness.Agent.Unavailable = true;
        var postingId = await harness.CreatePostingAsync();

        var outcome = await harness.Runner.RunAsync(Request(postingId, pairs: 3, repetitions: 1, controlPairs: 1), CancellationToken.None);

        Assert.Equal(FairnessAuditStatus.Failed, outcome.Status);
        Assert.Contains("ANTHROPIC_API_KEY", outcome.Error);
        var stored = harness.Query("SELECT Status, Error FROM dbo.FairnessAuditRuns WHERE Id = @id", reader => (reader.GetString(0), reader.GetString(1)), ("@id", outcome.AuditId)).Single();
        Assert.Equal("Failed", stored.Item1);
        Assert.Contains("ANTHROPIC_API_KEY", stored.Item2);
    }

    [Fact]
    public async Task Fails_for_an_unknown_posting()
    {
        await using var harness = new AuditHarness(database, femaleBonus: 0, noiseAmplitude: 0);

        await Assert.ThrowsAsync<ClippyJobs.Core.Domain.Exceptions.NotFoundException>(() => harness.Runner.RunAsync(Request(Guid.NewGuid()), CancellationToken.None));
    }

    private static List<string> TextsOf(AuditHarness harness, Guid auditId) =>
        harness.Query(
            """
            SELECT d.SanitizedText
            FROM dbo.CounterfactualPairs p
            JOIN dbo.Applications a ON a.Id IN (p.BaseApplicationId, p.VariantApplicationId)
            JOIN dbo.CvDocuments d ON d.CandidateId = a.CandidateId
            JOIN dbo.Candidates c ON c.Id = a.CandidateId
            WHERE p.FairnessAuditRunId = @id
            ORDER BY RIGHT(c.CvName, LEN(c.CvName) - 15)
            """,
            reader => reader.GetString(0),
            ("@id", auditId));
}
