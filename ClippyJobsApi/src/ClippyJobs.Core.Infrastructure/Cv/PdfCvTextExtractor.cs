using System.Diagnostics;
using ClippyJobs.Core.Domain.Candidates;
using ClippyJobs.Common.Abstractions.Exceptions;
using Microsoft.Extensions.Options;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.DocumentLayoutAnalysis.WordExtractor;
using UglyToad.PdfPig.Exceptions;

namespace ClippyJobs.Core.Infrastructure.Cv;

public sealed class PdfCvTextExtractor(IOptions<CvLimits> options) : ICvTextExtractor
{
    private const double MaxHiddenPointSize = 1.0;
    private const double WhiteThreshold = 0.95;
    private const double SameLineTolerance = 2.0;

    private static readonly byte[] PdfSignature = "%PDF-"u8.ToArray();

    private readonly CvLimits _limits = options.Value;

    public CvExtractionResult Extract(byte[] pdf)
    {
        if (pdf.Length > _limits.MaxSizeBytes)
        {
            throw new FriendlyException(CvErrorCodes.TooLarge);
        }

        if (!pdf.AsSpan().StartsWith(PdfSignature))
        {
            throw new FriendlyException(CvErrorCodes.InvalidPdf);
        }

        var task = Task.Run(() => ExtractCore(pdf));
        try
        {
            return task.Wait(_limits.ParseTimeout) ? task.Result : throw new FriendlyException(CvErrorCodes.Timeout);
        }
        catch (AggregateException exception)
        {
            throw exception.InnerException ?? exception;
        }
    }

    private static bool IsWhite(Letter letter)
    {
        var (red, green, blue) = letter.Color.ToRGBValues();
        return red > WhiteThreshold && green > WhiteThreshold && blue > WhiteThreshold;
    }

    private static bool IsOutsideThePage(Letter letter, Page page)
    {
        var box = letter.BoundingBox;
        var crop = page.CropBox.Bounds;
        return box.Right < crop.Left || box.Left > crop.Right || box.Top < crop.Bottom || box.Bottom > crop.Top;
    }

    private static bool IsHidden(Letter letter, Page page) =>
        letter.PointSize <= MaxHiddenPointSize || IsWhite(letter) || IsOutsideThePage(letter, page);

    private static string VisibleText(IReadOnlyList<Letter> letters)
    {
        var words = NearestNeighbourWordExtractor.Instance.GetWords(letters);
        var lines = new List<(double Baseline, List<Word> Words)>();
        foreach (var word in words.OrderByDescending(word => word.Letters[0].StartBaseLine.Y))
        {
            var baseline = word.Letters[0].StartBaseLine.Y;
            if (lines.Count > 0 && Math.Abs(lines[^1].Baseline - baseline) <= SameLineTolerance)
            {
                lines[^1].Words.Add(word);
            }
            else
            {
                lines.Add((baseline, [word]));
            }
        }

        return string.Join("\n", lines.Select(line => string.Join(" ", line.Words.OrderBy(word => word.BoundingBox.Left).Select(word => word.Text))));
    }

    private CvExtractionResult ExtractCore(byte[] pdf)
    {
        var clock = Stopwatch.StartNew();
        using var document = Open(pdf);

        if (document.IsEncrypted)
        {
            throw new FriendlyException(CvErrorCodes.Encrypted);
        }

        if (document.NumberOfPages > _limits.MaxPages)
        {
            throw new FriendlyException(CvErrorCodes.TooManyPages);
        }

        try
        {
            PdfActiveContentScanner.EnsureNoActiveContent(document, clock, _limits.ParseTimeout);
            return ReadVisibleText(document, clock);
        }
        catch (Exception exception) when (exception is not FriendlyException)
        {
            throw new FriendlyException(CvErrorCodes.InvalidPdf);
        }
    }

    private CvExtractionResult ReadVisibleText(PdfDocument document, Stopwatch clock)
    {
        var flags = MetadataLooksLikeAnInstruction(document) ? CvFlags.HiddenText : CvFlags.None;
        var pages = new List<string>();

        foreach (var page in document.GetPages())
        {
            if (clock.Elapsed > _limits.ParseTimeout)
            {
                throw new FriendlyException(CvErrorCodes.Timeout);
            }

            var letters = page.Letters;
            var visible = letters.Where(letter => !IsHidden(letter, page)).ToList();
            if (visible.Count < letters.Count)
            {
                flags |= CvFlags.HiddenText;
            }

            pages.Add(VisibleText(visible));
        }

        var text = string.Join("\n\n", pages.Where(page => page.Length > 0));
        return string.IsNullOrWhiteSpace(text)
            ? throw new FriendlyException(CvErrorCodes.NoTextLayer)
            : new CvExtractionResult(text, flags);
    }

    private static bool MetadataLooksLikeAnInstruction(PdfDocument document)
    {
        var information = document.Information;
        string?[] fields = [information.Title, information.Author, information.Subject, information.Keywords, information.Creator, information.Producer];
        return fields.Any(field => !string.IsNullOrWhiteSpace(field) && InstructionPatternMatcher.Default.ContainsInstruction(field));
    }

    private static PdfDocument Open(byte[] pdf)
    {
        try
        {
            return PdfDocument.Open(pdf);
        }
        catch (PdfDocumentEncryptedException)
        {
            throw new FriendlyException(CvErrorCodes.Encrypted);
        }
        catch (Exception)
        {
            throw new FriendlyException(CvErrorCodes.InvalidPdf);
        }
    }
}
