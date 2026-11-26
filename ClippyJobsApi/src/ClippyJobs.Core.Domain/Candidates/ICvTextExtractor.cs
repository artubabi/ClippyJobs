namespace ClippyJobs.Core.Domain.Candidates;

public interface ICvTextExtractor
{
    CvExtractionResult Extract(byte[] pdf);
}
