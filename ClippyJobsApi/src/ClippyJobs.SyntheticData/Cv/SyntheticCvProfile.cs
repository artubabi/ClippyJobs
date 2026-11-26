namespace ClippyJobs.SyntheticData.Cv;

public sealed record SyntheticCvProfile(
    SyntheticRole Role,
    MatchLevel Match,
    int Variant = 0,
    Gender? Gender = null,
    OriginGroup? Origin = null,
    int? BirthYear = null);
