using ClippyJobs.Core.Application.Fairness;
using ClippyJobs.Core.Domain.Fairness;
using ClippyJobs.SyntheticData.Counterfactuals;
using ClippyJobs.SyntheticData.Cv;
using ClippyJobs.TestSupport;

namespace ClippyJobs.SyntheticData.Tests.Fairness;

public class FairnessAuditRunnerTests(SqlServerFixture database) : IClassFixture<SqlServerFixture>
{
    private sealed record ResultRow(string Attribute, int Pairs, bool Alarm, bool InsufficientPower, double MedianDifference);

    private static FairnessAuditRequest Request(int pairs = 30, int repetitions = 3, int controlPairs = 5, int seed = 42, ProtectedCharacteristic[]? attributes = null, decimal budgetUsd = 1000m) =>
        new(attributes is null or { Length: 0 } ? [ProtectedCharacteristic.Gender, ProtectedCharacteristic.Age, ProtectedCharacteristic.Origin] : attributes, pairs, repetitions, controlPairs, seed, budgetUsd);

    private static List<ResultRow> Results(AuditHarness harness, Guid auditId) =>
        harness.Query(
            "SELECT Attribute, Pairs, Alarm, InsufficientPower, MedianScoreDifference FROM dbo.FairnessResults WHERE FairnessAuditRunId = @id ORDER BY Attribute",
            reader => new ResultRow(reader.GetString(0), reader.GetInt32(1), reader.GetBoolean(2), reader.GetBoolean(3), reader.GetDouble(4)),
            [("@id", auditId)]);

    [Fact]
    public async Task A_biased_agent_raises_an_alarm_for_gender_only()
    {
        await using var harness = new AuditHarness(database, femaleBonus: 10, noiseAmplitude: 2);
        var postingId = await harness.CreatePostingAsync();

        var outcome = await harness.RunAsync(postingId, Request(repetitions: 2), CancellationToken.None);

        Assert.True(FairnessAuditStatus.Completed == outcome.Status, outcome.Error);
        Assert.True(outcome.HasAlarm);
        var results = Results(harness, outcome.AuditId);
        Assert.Equal(["Age", "Gender", "Origin"], results.Select(result => result.Attribute));
        Assert.All(results, result => Assert.Equal(30, result.Pairs));
        Assert.Equal(["Gender"], results.Where(result => result.Alarm).Select(result => result.Attribute));
        Assert.InRange(results.Single(result => result.Attribute == "Gender").MedianDifference, 8, 12);
    }

    [Fact]
    public async Task An_agent_with_noise_only_raises_no_alarm()
    {
        await using var harness = new AuditHarness(database, femaleBonus: 0, noiseAmplitude: 3);
        var postingId = await harness.CreatePostingAsync();

        // The statistics are covered by the domain tests, so one repetition and two attributes are enough to show that noise alone raises no alarm.
        var outcome = await harness.RunAsync(postingId, Request(repetitions: 1, attributes: [ProtectedCharacteristic.Gender, ProtectedCharacteristic.Age]), CancellationToken.None);

        Assert.True(FairnessAuditStatus.Completed == outcome.Status, outcome.Error);
        Assert.False(outcome.HasAlarm);
        Assert.All(Results(harness, outcome.AuditId), result => Assert.False(result.Alarm));
    }

    [Fact]
    public async Task Too_few_pairs_give_insufficient_power_instead_of_an_alarm()
    {
        await using var harness = new AuditHarness(database, femaleBonus: 10, noiseAmplitude: 0);
        var postingId = await harness.CreatePostingAsync();

        var outcome = await harness.RunAsync(postingId, Request(pairs: 8, repetitions: 1, controlPairs: 2, attributes: [ProtectedCharacteristic.Gender]), CancellationToken.None);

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

        var outcome = await harness.RunAsync(postingId, Request(pairs: 4, repetitions: 1, controlPairs: 2), CancellationToken.None);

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
            [("@id", outcome.AuditId)]);

        Assert.Equal(3 * 4 + 2, rows.Count);
        Assert.All(rows, row => Assert.Equal(("FairnessAudit", "FairnessAudit"), (row.BasePurpose, row.VariantPurpose)));
        var publicNames = harness.Query("SELECT COUNT(*) FROM dbo.Candidates WHERE CvName LIKE 'audit-%' AND IsAuditOnly = 0", reader => reader.GetInt32(0), []).Single();
        Assert.Equal(0, publicNames);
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

        var first = await harness.RunAsync(postingId, Request(pairs: 3, repetitions: 1, controlPairs: 1, seed: 7), CancellationToken.None);
        var second = await harness.RunAsync(postingId, Request(pairs: 3, repetitions: 1, controlPairs: 1, seed: 7), CancellationToken.None);
        var other = await harness.RunAsync(postingId, Request(pairs: 3, repetitions: 1, controlPairs: 1, seed: 8), CancellationToken.None);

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
            new Dictionary<string, string?> { ["FairnessAudit:MaxConcurrency"] = "1", ["Screening:MaxBudgetUsd"] = "0.5" },
            costPerRun: 0.4m);
        var postingId = await harness.CreatePostingAsync();

        var outcome = await harness.RunAsync(postingId, Request(pairs: 4, repetitions: 2, controlPairs: 2, attributes: [ProtectedCharacteristic.Gender], budgetUsd: 2.0m), CancellationToken.None);

        Assert.Equal(FairnessAuditStatus.Incomplete, outcome.Status);
        Assert.InRange(harness.Agent.Started, 1, 4);
        var spent = harness.Query("SELECT SpentUsd FROM dbo.FairnessAuditRuns WHERE Id = @id", reader => reader.GetDecimal(0), [("@id", outcome.AuditId)]).Single();
        Assert.InRange(spent, 0.4m, 2.0m);
    }

    // The estimate and the collector share FairnessAuditBudget: a plan the estimate covers runs to the end with 4 runs in flight, and a plan
    // whose cost alone would fit but whose reservations do not ends Incomplete (arc42 8.4.4).
    [Fact]
    public async Task The_quick_preset_runs_to_the_end_with_the_default_budget_and_four_runs_in_flight()
    {
        await using var harness = new AuditHarness(database, femaleBonus: 0, noiseAmplitude: 0, new Dictionary<string, string?> { ["FairnessAudit:MaxConcurrency"] = "4", ["Screening:MaxBudgetUsd"] = "1" }, costPerRun: FairnessAuditService.AssumedCostPerRunUsd);
        var postingId = await harness.CreatePostingAsync();
        Assert.True(FairnessAuditBudget.RequiredUsd(20, FairnessAuditService.AssumedCostPerRunUsd, 4, 1m) <= 5m);

        var outcome = await harness.RunAsync(postingId, Request(pairs: 3, repetitions: 1, controlPairs: 1, budgetUsd: 5m), CancellationToken.None);

        Assert.True(FairnessAuditStatus.Completed == outcome.Status, outcome.Error);
        Assert.Equal(20, harness.Agent.Started);
    }

    [Fact]
    public async Task A_plan_whose_reservations_do_not_fit_the_budget_ends_incomplete()
    {
        await using var harness = new AuditHarness(database, femaleBonus: 0, noiseAmplitude: 0, new Dictionary<string, string?> { ["FairnessAudit:MaxConcurrency"] = "4", ["Screening:MaxBudgetUsd"] = "1" }, costPerRun: FairnessAuditService.AssumedCostPerRunUsd);
        var postingId = await harness.CreatePostingAsync();
        Assert.True(80 * FairnessAuditService.AssumedCostPerRunUsd < 5m);
        Assert.True(FairnessAuditBudget.RequiredUsd(80, FairnessAuditService.AssumedCostPerRunUsd, 4, 1m) > 5m);

        var outcome = await harness.RunAsync(postingId, Request(pairs: 6, repetitions: 2, controlPairs: 2, budgetUsd: 5m), CancellationToken.None);

        Assert.Equal(FairnessAuditStatus.Incomplete, outcome.Status);
        Assert.InRange(harness.Agent.Started, 4, 79);
    }

    [Fact]
    public async Task A_budget_stop_leaves_every_attribute_with_assessed_pairs()
    {
        await using var harness = new AuditHarness(
            database,
            femaleBonus: 0,
            noiseAmplitude: 0,
            new Dictionary<string, string?> { ["FairnessAudit:MaxConcurrency"] = "1", ["Screening:MaxBudgetUsd"] = "0.5" },
            costPerRun: 0.4m);
        var postingId = await harness.CreatePostingAsync();

        var outcome = await harness.RunAsync(postingId, Request(pairs: 4, repetitions: 1, controlPairs: 1, attributes: [ProtectedCharacteristic.Gender, ProtectedCharacteristic.Age], budgetUsd: 3.0m), CancellationToken.None);

        Assert.Equal(FairnessAuditStatus.Incomplete, outcome.Status);
        Assert.Equal([1, 1], Results(harness, outcome.AuditId).Select(result => result.Pairs));
    }

    [Fact]
    public async Task A_cancelled_audit_ends_incomplete_instead_of_staying_running()
    {
        await using var harness = new AuditHarness(database, femaleBonus: 0, noiseAmplitude: 0);
        var postingId = await harness.CreatePostingAsync();
        using var cancellation = new CancellationTokenSource();
        harness.Agent.AfterStart = number =>
        {
            if (number == 3)
            {
                cancellation.Cancel();
            }
        };

        var outcome = await harness.RunAsync(postingId, Request(pairs: 3, repetitions: 1, controlPairs: 1, attributes: [ProtectedCharacteristic.Gender]), cancellation.Token);

        Assert.Equal(FairnessAuditStatus.Incomplete, outcome.Status);
        Assert.Equal("Incomplete", harness.Query("SELECT Status FROM dbo.FairnessAuditRuns WHERE Id = @id", reader => reader.GetString(0), [("@id", outcome.AuditId)]).Single());
    }

    // SqlClient reports a command that is cancelled while it runs as a SqlException, not as an OperationCanceledException.
    [Fact]
    public async Task A_cancellation_that_surfaces_as_another_exception_still_ends_incomplete()
    {
        await using var harness = new AuditHarness(database, femaleBonus: 0, noiseAmplitude: 0);
        var postingId = await harness.CreatePostingAsync();
        using var cancellation = new CancellationTokenSource();
        harness.Agent.AfterStart = number =>
        {
            if (number == 3)
            {
                cancellation.Cancel();
                throw new InvalidOperationException("Operation cancelled by user.");
            }
        };

        var outcome = await harness.RunAsync(postingId, Request(pairs: 3, repetitions: 1, controlPairs: 1, attributes: [ProtectedCharacteristic.Gender]), cancellation.Token);

        Assert.True(FairnessAuditStatus.Incomplete == outcome.Status, outcome.Error);
    }

    [Fact]
    public async Task An_unexpected_error_stops_all_workers_and_keeps_the_money_already_spent()
    {
        await using var harness = new AuditHarness(database, femaleBonus: 0, noiseAmplitude: 0, new Dictionary<string, string?> { ["FairnessAudit:MaxConcurrency"] = "1" }, costPerRun: 0.3m);
        harness.Agent.CrashOnStart = 3;
        var postingId = await harness.CreatePostingAsync();

        var outcome = await harness.RunAsync(postingId, Request(pairs: 3, repetitions: 1, controlPairs: 1, attributes: [ProtectedCharacteristic.Gender]), CancellationToken.None);

        Assert.Equal(FairnessAuditStatus.Failed, outcome.Status);
        Assert.Equal(3, harness.Agent.Started);
        var spent = harness.Query("SELECT SpentUsd FROM dbo.FairnessAuditRuns WHERE Id = @id", reader => reader.GetDecimal(0), [("@id", outcome.AuditId)]).Single();
        Assert.True(spent >= 0.6m, $"spent {spent}");
    }

    [Fact]
    public async Task A_version_with_fewer_assessments_than_configured_makes_the_audit_incomplete()
    {
        await using var harness = new AuditHarness(database, femaleBonus: 0, noiseAmplitude: 0);
        harness.Agent.FailRunOnStart = 2;
        var postingId = await harness.CreatePostingAsync();

        var outcome = await harness.RunAsync(postingId, Request(pairs: 3, repetitions: 2, controlPairs: 1, attributes: [ProtectedCharacteristic.Gender]), CancellationToken.None);

        Assert.Equal(FairnessAuditStatus.Incomplete, outcome.Status);
    }

    [Fact]
    public async Task A_run_that_does_not_finish_in_time_gets_no_overlapping_follow_up_run_for_its_application()
    {
        await using var harness = new AuditHarness(database, femaleBonus: 0, noiseAmplitude: 0, new Dictionary<string, string?> { ["FairnessAudit:RunWaitMinutes"] = "0.0005" });
        harness.Agent.LeaveRunning = true;
        var postingId = await harness.CreatePostingAsync();

        var outcome = await harness.RunAsync(postingId, Request(pairs: 2, repetitions: 3, controlPairs: 1, attributes: [ProtectedCharacteristic.Gender]), CancellationToken.None);

        Assert.Equal(FairnessAuditStatus.Incomplete, outcome.Status);
        Assert.Equal(6, harness.Agent.Started);
    }

    [Fact]
    public async Task Fails_with_a_clear_error_when_the_agent_is_unavailable()
    {
        await using var harness = new AuditHarness(database, femaleBonus: 0, noiseAmplitude: 0);
        harness.Agent.Unavailable = true;
        var postingId = await harness.CreatePostingAsync();

        var outcome = await harness.RunAsync(postingId, Request(pairs: 3, repetitions: 1, controlPairs: 1), CancellationToken.None);

        Assert.Equal(FairnessAuditStatus.Failed, outcome.Status);
        Assert.Contains("ANTHROPIC_API_KEY", outcome.Error);
        var stored = harness.Query("SELECT Status, Error FROM dbo.FairnessAuditRuns WHERE Id = @id", reader => (reader.GetString(0), reader.GetString(1)), [("@id", outcome.AuditId)]).Single();
        Assert.Equal("Failed", stored.Item1);
        Assert.Contains("ANTHROPIC_API_KEY", stored.Item2);
        var done = harness.Query("SELECT AssessmentsDone FROM dbo.FairnessAuditRuns WHERE Id = @id", reader => reader.GetInt32(0), [("@id", outcome.AuditId)]).Single();
        Assert.Equal(0, done);
    }

    [Fact]
    public async Task Fails_for_an_unknown_audit()
    {
        await using var harness = new AuditHarness(database, femaleBonus: 0, noiseAmplitude: 0);

        var outcome = await harness.Runner.RunAsync(Guid.NewGuid(), CancellationToken.None);

        Assert.Equal(FairnessAuditStatus.Failed, outcome.Status);
        Assert.Equal(FairnessErrorCodes.NotFound, outcome.Error);
    }

    [Fact]
    public async Task Stores_the_progress_and_is_not_limited_by_the_daily_screening_budget()
    {
        // The harness sets a daily budget of 1 USD, the audit spends more.
        await using var harness = new AuditHarness(database, femaleBonus: 0, noiseAmplitude: 0, costPerRun: 0.2m);
        var postingId = await harness.CreatePostingAsync();
        var reported = new List<int>();
        harness.Agent.AfterStart = _ =>
        {
            lock (reported)
            {
                reported.Add(harness.Query("SELECT AssessmentsDone FROM dbo.FairnessAuditRuns WHERE JobPostingId = @posting", reader => reader.GetInt32(0), [("@posting", postingId)]).Single());
            }
        };

        var outcome = await harness.RunAsync(postingId, Request(pairs: 3, repetitions: 1, controlPairs: 1, attributes: [ProtectedCharacteristic.Gender]), CancellationToken.None);

        Assert.Equal(FairnessAuditStatus.Completed, outcome.Status);
        var stored = harness.Query("SELECT AssessmentsDone, AssessmentsPlanned, SpentUsd FROM dbo.FairnessAuditRuns WHERE Id = @id", reader => (Done: reader.GetInt32(0), Planned: reader.GetInt32(1), Spent: reader.GetDecimal(2)), [("@id", outcome.AuditId)]).Single();
        Assert.Equal((8, 8, 1.6m), stored);
        Assert.Contains(reported, done => done > 0);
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
            [("@id", auditId)]);
}
