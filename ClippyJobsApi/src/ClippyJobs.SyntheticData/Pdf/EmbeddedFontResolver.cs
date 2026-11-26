using System.Reflection;
using PdfSharp.Fonts;

namespace ClippyJobs.SyntheticData.Pdf;

internal sealed class EmbeddedFontResolver : IFontResolver
{
    public const string FamilyName = "Noto Sans";

    private const string RegularFace = "NotoSans-Regular";
    private const string BoldFace = "NotoSans-Bold";

    public FontResolverInfo? ResolveTypeface(string familyName, bool isBold, bool isItalic) =>
        new(isBold ? BoldFace : RegularFace);

    public byte[]? GetFont(string faceName)
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream($"ClippyJobs.SyntheticData.Fonts.{faceName}.ttf")
            ?? throw new InvalidOperationException($"Embedded font {faceName} not found.");
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        return buffer.ToArray();
    }
}
