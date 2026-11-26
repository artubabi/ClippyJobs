namespace ClippyJobs.Core.Domain.Candidates;

[Flags]
[System.Diagnostics.CodeAnalysis.SuppressMessage("Naming", "CA1711:Identifiers should not have incorrect suffix", Justification = "CvFlags is the name used in the domain model (arc42 8.4.1)")]
public enum CvFlags
{
    None = 0,
    HiddenText = 1,
    InstructionPattern = 2,
    InvisibleCharacters = 4,
}
