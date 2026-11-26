using ClippyJobs.SyntheticData.Cv;
using ClippyJobs.SyntheticData.Pdf;

namespace ClippyJobs.SyntheticData.Catalogue;

public sealed class DemoCv
{
    private readonly Lazy<SyntheticCv> _cv;

    internal DemoCv(string name, SyntheticCvProfile profile, CvRenderOptions options, int seed)
    {
        Name = name;
        Profile = profile;
        Options = options;
        _cv = new Lazy<SyntheticCv>(() => new SyntheticCvGenerator(seed).Generate(profile));
    }

    public string Name { get; }

    public SyntheticCvProfile Profile { get; }

    public CvRenderOptions Options { get; }

    public SyntheticCv Cv => _cv.Value;

    public byte[] Render() => CvPdfRenderer.Render(Cv, Options);
}
