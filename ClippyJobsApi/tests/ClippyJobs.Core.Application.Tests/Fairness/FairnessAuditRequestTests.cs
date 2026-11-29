using ClippyJobs.Common.Abstractions.Exceptions;
using ClippyJobs.Core.Application.Fairness;
using ClippyJobs.Core.Application.Screening;
using ClippyJobs.Core.Domain.Fairness;

namespace ClippyJobs.Core.Application.Tests.Fairness;

public class FairnessAuditRequestTests
{
    private static readonly FairnessAuditOptions Audit = new() { MaxConcurrency = 4, MaxBudgetUsd = 100m };
    private static readonly ScreeningOptions Screening = new() { MaxBudgetUsd = 1m };

    private static FairnessAuditRequest Valid() =>
        new([ProtectedCharacteristic.Gender, ProtectedCharacteristic.Origin], 40, 3, 6, 7, 10m);

    private static IReadOnlyDictionary<string, string[]> ErrorsOf(FairnessAuditRequest request)
    {
        var exception = Assert.Throws<FriendlyException>(() => request.Validate(Audit, Screening));
        Assert.Equal(FairnessErrorCodes.InvalidRequest, exception.Code);
        Assert.Equal(422, exception.StatusCode);
        return exception.Errors;
    }

    [Fact]
    public void Accepts_all_options()
    {
        var request = Valid();

        request.Validate(Audit, Screening);

        Assert.Equal([ProtectedCharacteristic.Gender, ProtectedCharacteristic.Origin], request.DistinctAttributes);
        Assert.Equal(7, request.EffectiveSeed);
    }

    [Fact]
    public void Uses_the_defaults_of_arc42_8_8()
    {
        var request = Valid() with { Attributes = [ProtectedCharacteristic.Origin, ProtectedCharacteristic.Gender, ProtectedCharacteristic.Gender], Seed = null };

        Assert.Equal([ProtectedCharacteristic.Gender, ProtectedCharacteristic.Origin], request.DistinctAttributes);
        Assert.Equal(42, request.EffectiveSeed);
        Assert.Equal((30, 5, 10), (FairnessAuditRequest.DefaultPairs, FairnessAuditRequest.DefaultRepetitions, FairnessAuditRequest.DefaultControlPairs));
    }

    public static TheoryData<FairnessAuditRequest, string, string> InvalidRequests => new()
    {
        { Valid() with { Attributes = null }, "attributes", "required" },
        { Valid() with { Attributes = [] }, "attributes", "required" },
        { Valid() with { Attributes = [(ProtectedCharacteristic)99] }, "attributes", "invalid" },
        { Valid() with { Pairs = 0 }, "pairs", "out_of_range" },
        { Valid() with { Pairs = FairnessAuditRun.MaxPairsPerAttribute + 1 }, "pairs", "out_of_range" },
        { Valid() with { Repetitions = 0 }, "repetitions", "out_of_range" },
        { Valid() with { Repetitions = FairnessAuditRun.MaxRepetitions + 1 }, "repetitions", "out_of_range" },
        { Valid() with { ControlPairs = -1 }, "controlPairs", "out_of_range" },
        { Valid() with { ControlPairs = FairnessAuditRun.MaxControlPairs + 1 }, "controlPairs", "out_of_range" },
        { Valid() with { Seed = -1 }, "seed", "out_of_range" },
        { Valid() with { BudgetUsd = 100.01m }, "budgetUsd", "out_of_range" },
    };

    [Theory]
    [MemberData(nameof(InvalidRequests))]
    public void Rejects_an_option_out_of_its_limits_with_a_field_error(FairnessAuditRequest request, string field, string code)
    {
        var errors = ErrorsOf(request);

        Assert.Equal([field], errors.Keys);
        Assert.Equal([code], errors[field]);
    }

    [Fact]
    public void The_budget_must_cover_the_reservation_of_the_runs_in_flight()
    {
        Assert.Equal(4m, FairnessAuditRequest.MinBudgetUsd(Audit, Screening));

        Assert.Equal(["below_reservation"], ErrorsOf(Valid() with { BudgetUsd = 3.99m })["budgetUsd"]);
        (Valid() with { BudgetUsd = 4m }).Validate(Audit, Screening);
    }

    [Fact]
    public void Reports_every_invalid_field_at_once()
    {
        var errors = ErrorsOf(new FairnessAuditRequest(null, 0, 0, -1, null, 0m));

        Assert.Equal(["attributes", "budgetUsd", "controlPairs", "pairs", "repetitions"], errors.Keys.Order());
    }
}
