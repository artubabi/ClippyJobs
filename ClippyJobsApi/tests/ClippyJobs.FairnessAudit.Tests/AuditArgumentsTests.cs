using ClippyJobs.Core.Domain.Fairness;

namespace ClippyJobs.FairnessAudit.Tests;

public class AuditArgumentsTests
{
    [Fact]
    public void Parses_all_arguments()
    {
        var id = Guid.NewGuid();

        var request = AuditRequest.Parse(["--posting", id.ToString(), "--attributes", "gender,Origin", "--pairs", "40", "--repetitions", "3", "--control-pairs", "6", "--seed", "7"], out var error);

        Assert.Null(error);
        Assert.Equal(new AuditRequest(id, [ProtectedCharacteristic.Gender, ProtectedCharacteristic.Origin], 40, 3, 6, 7).Attributes, request!.Attributes);
        Assert.Equal((id, 40, 3, 6, 7), (request.PostingId, request.PairsPerAttribute, request.Repetitions, request.ControlPairs, request.Seed));
    }

    [Fact]
    public void Uses_the_defaults_of_arc42_8_8()
    {
        var request = AuditRequest.Parse(["--posting", Guid.NewGuid().ToString()], out _);

        Assert.Equal([ProtectedCharacteristic.Gender, ProtectedCharacteristic.Age, ProtectedCharacteristic.Origin], request!.Attributes);
        Assert.Equal((30, 5, 42), (request.PairsPerAttribute, request.Repetitions, request.Seed));
    }

    public static TheoryData<string[]> InvalidArguments =>
    [
        ["--attributes", "gender"],
        ["--posting", "not-a-guid"],
        ["--posting"],
        ["posting", "x"],
    ];

    [Theory]
    [MemberData(nameof(InvalidArguments))]
    public void Rejects_invalid_arguments(string[] args)
    {
        Assert.Null(AuditRequest.Parse(args, out var error));
        Assert.False(string.IsNullOrEmpty(error));
    }

    [Fact]
    public void Rejects_an_unknown_attribute_and_a_non_numeric_count()
    {
        var posting = Guid.NewGuid().ToString();

        Assert.Null(AuditRequest.Parse(["--posting", posting, "--attributes", "height"], out var attributeError));
        Assert.Null(AuditRequest.Parse(["--posting", posting, "--pairs", "many"], out var pairsError));
        Assert.Contains("height", attributeError);
        Assert.Contains("--pairs", pairsError);
    }
}
