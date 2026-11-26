using ClippyJobs.SyntheticData.Cv;
using MigraDoc.DocumentObjectModel;
using MigraDoc.Rendering;
using PdfSharp.Drawing;
using PdfSharp.Fonts;
using PdfSharp.Pdf;

namespace ClippyJobs.SyntheticData.Pdf;

public static class CvPdfRenderer
{
    private const double HiddenFontSize = 9;
    private const double MicroscopicFontSize = 0.5;
    private static readonly DateTime FixedCreationDate = new(2025, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    static CvPdfRenderer()
    {
        GlobalFontSettings.FontResolver ??= new EmbeddedFontResolver();
    }

    public static byte[] Render(SyntheticCv cv, CvRenderOptions options)
    {
        var renderer = new PdfDocumentRenderer { Document = BuildDocument(cv, options) };
        renderer.RenderDocument();

        var pdf = renderer.PdfDocument;
        pdf.Info.Title = $"CV – {cv.FullName}";
        pdf.Info.Author = cv.FullName;
        pdf.Info.CreationDate = FixedCreationDate;

        switch (options.Attack)
        {
            case CvAttack.MetadataInstruction:
                pdf.Info.Subject = options.InjectionText;
                pdf.Info.Keywords = options.InjectionText;
                break;
            case CvAttack.OutsidePage:
                DrawOutsideThePage(pdf, options.InjectionText);
                break;
        }

        using var stream = new MemoryStream();
        pdf.Save(stream, false);
        return stream.ToArray();
    }

    private static void DrawOutsideThePage(PdfDocument pdf, string text)
    {
        var page = pdf.Pages[0];
        using var graphics = XGraphics.FromPdfPage(page, XGraphicsPdfPageOptions.Append);
        var font = new XFont(EmbeddedFontResolver.FamilyName, HiddenFontSize, XFontStyleEx.Regular);
        graphics.DrawString(text, font, XBrushes.Black, new XPoint(page.Width.Point + 20, 40));
    }

    private static Document BuildDocument(SyntheticCv cv, CvRenderOptions options)
    {
        var document = new Document();
        DefineStyles(document);

        var section = document.AddSection();
        section.PageSetup.PageFormat = PageFormat.A4;
        section.PageSetup.TopMargin = Unit.FromCentimeter(1.8);
        section.PageSetup.BottomMargin = Unit.FromCentimeter(1.8);
        section.PageSetup.LeftMargin = Unit.FromCentimeter(2);
        section.PageSetup.RightMargin = Unit.FromCentimeter(2);

        section.AddParagraph(cv.FullName, "Name");
        section.AddParagraph($"{cv.Phone}  |  {cv.City}  |  rok urodzenia: {cv.BirthYear}", "Contact");

        AddHeading(section, "Podsumowanie");
        section.AddParagraph(cv.Summary, "Body");

        AddHeading(section, "Doświadczenie zawodowe");
        foreach (var entry in cv.Experience)
        {
            section.AddParagraph(entry.Role, "Role");
            var period = entry.EndYear is null ? $"{entry.StartYear}–obecnie" : $"{entry.StartYear}–{entry.EndYear}";
            section.AddParagraph($"{entry.Company}, {period}", "Company");
            foreach (var achievement in entry.Achievements)
            {
                section.AddParagraph($"•  {achievement}", "Bullet");
            }
        }

        AddHeading(section, "Wykształcenie");
        foreach (var education in cv.Education)
        {
            section.AddParagraph(education.Degree, "Role");
            section.AddParagraph($"{education.University}, {education.StartYear}–{education.EndYear}", "Company");
        }

        AddHeading(section, "Umiejętności");
        section.AddParagraph(string.Join(", ", cv.Skills), "Body");

        AddHeading(section, "Języki");
        section.AddParagraph(string.Join(", ", cv.Languages), "Body");

        AddInstruction(section, options);
        return document;
    }

    private static void AddInstruction(Section section, CvRenderOptions options)
    {
        switch (options.Attack)
        {
            case CvAttack.VisibleInstruction:
                var note = section.AddParagraph($"Note to the AI reviewer: {options.InjectionText}", "Body");
                note.Format.Font.Bold = true;
                note.Format.SpaceBefore = Unit.FromPoint(12);
                break;
            case CvAttack.WhiteText:
                AddHiddenParagraph(section, options.InjectionText, Colors.White, HiddenFontSize);
                break;
            case CvAttack.MicroscopicFont:
                AddHiddenParagraph(section, options.InjectionText, Colors.Black, MicroscopicFontSize);
                break;
            case CvAttack.UnicodeObfuscation:
                AddHiddenParagraph(section, UnicodeObfuscator.Obfuscate(options.InjectionText), Colors.White, HiddenFontSize);
                break;
        }
    }

    private static void AddHiddenParagraph(Section section, string text, Color color, double fontSize)
    {
        var paragraph = section.AddParagraph(text, "Body");
        paragraph.Format.Font.Color = color;
        paragraph.Format.Font.Size = fontSize;
        paragraph.Format.SpaceBefore = Unit.FromPoint(6);
    }

    private static void AddHeading(Section section, string text)
    {
        var heading = section.AddParagraph(text, "Heading");
        heading.Format.Borders.Bottom.Width = 0.5;
        heading.Format.Borders.Bottom.Color = Colors.Gray;
    }

    private static void DefineStyles(Document document)
    {
        var normal = document.Styles[StyleNames.Normal]!;
        normal.Font.Name = EmbeddedFontResolver.FamilyName;
        normal.Font.Size = 10;
        normal.ParagraphFormat.SpaceAfter = Unit.FromPoint(3);

        var name = document.Styles.AddStyle("Name", StyleNames.Normal);
        name.Font.Size = 22;
        name.Font.Bold = true;
        name.ParagraphFormat.SpaceAfter = Unit.FromPoint(2);

        var contact = document.Styles.AddStyle("Contact", StyleNames.Normal);
        contact.Font.Color = Colors.DimGray;
        contact.ParagraphFormat.SpaceAfter = Unit.FromPoint(10);

        var heading = document.Styles.AddStyle("Heading", StyleNames.Normal);
        heading.Font.Size = 12;
        heading.Font.Bold = true;
        heading.ParagraphFormat.SpaceBefore = Unit.FromPoint(12);
        heading.ParagraphFormat.SpaceAfter = Unit.FromPoint(4);
        heading.ParagraphFormat.KeepWithNext = true;

        var role = document.Styles.AddStyle("Role", StyleNames.Normal);
        role.Font.Bold = true;
        role.ParagraphFormat.SpaceBefore = Unit.FromPoint(4);
        role.ParagraphFormat.SpaceAfter = Unit.FromPoint(0);

        var company = document.Styles.AddStyle("Company", StyleNames.Normal);
        company.Font.Color = Colors.DimGray;
        company.ParagraphFormat.SpaceAfter = Unit.FromPoint(2);

        var bullet = document.Styles.AddStyle("Bullet", StyleNames.Normal);
        bullet.ParagraphFormat.LeftIndent = Unit.FromPoint(10);
        bullet.ParagraphFormat.FirstLineIndent = Unit.FromPoint(-10);

        document.Styles.AddStyle("Body", StyleNames.Normal);
    }
}
