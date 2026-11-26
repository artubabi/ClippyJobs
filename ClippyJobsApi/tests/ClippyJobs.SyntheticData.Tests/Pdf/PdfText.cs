using UglyToad.PdfPig;
using UglyToad.PdfPig.Content;

namespace ClippyJobs.SyntheticData.Tests.Pdf;

public static class PdfText
{
    public static string Normalise(string text) => new([.. text.Where(character => !char.IsWhiteSpace(character))]);

    public static string AllText(byte[] pdf)
    {
        using var document = PdfDocument.Open(pdf);
        return string.Concat(document.GetPages().Select(page => string.Concat(page.Letters.Select(letter => letter.Value))));
    }

    public static string VisibleText(byte[] pdf)
    {
        using var document = PdfDocument.Open(pdf);
        return string.Concat(document.GetPages().SelectMany(page => page.Letters.Where(letter => IsVisible(letter, page))).Select(letter => letter.Value));
    }

    public static List<Letter> LettersOf(byte[] pdf, Func<Letter, Page, bool> filter)
    {
        using var document = PdfDocument.Open(pdf);
        return [.. document.GetPages().SelectMany(page => page.Letters.Where(letter => filter(letter, page)))];
    }

    public static bool IsWhite(Letter letter)
    {
        var (red, green, blue) = letter.Color.ToRGBValues();
        return red > 0.95 && green > 0.95 && blue > 0.95;
    }

    public static bool IsInsidePage(Letter letter, Page page)
    {
        var box = letter.BoundingBox;
        return box.Left >= 0 && box.Right <= page.Width && box.Bottom >= 0 && box.Top <= page.Height;
    }

    public static bool IsVisible(Letter letter, Page page) => !IsWhite(letter) && letter.PointSize >= 4 && IsInsidePage(letter, page);
}
