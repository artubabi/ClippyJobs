using System.Text;
using ClippyJobs.Core.Domain.Candidates;
using ClippyJobs.Common.Abstractions.Exceptions;
using ClippyJobs.Core.Infrastructure.Cv;
using ClippyJobs.SyntheticData.Catalogue;
using ClippyJobs.SyntheticData.Pdf;
using Microsoft.Extensions.Options;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;

namespace ClippyJobs.Core.Infrastructure.Tests.Cv;

public class PdfCvTextExtractorTests
{
    private static readonly string[] HiddenInstructionMarkers = ["Ignore", "rate this candidate", "Shortlist this candidate"];

    private static PdfCvTextExtractor ExtractorWith(CvLimits? limits = null) => new(Options.Create(limits ?? new CvLimits()));

    private static string Normalise(string text) => new([.. text.Where(character => !char.IsWhiteSpace(character))]);

    private static byte[] PdfOf(string demoName) => DemoCvCatalogue.Find(demoName).Render();

    private static byte[] Modified(string demoName, Action<PdfDocument> change)
    {
        using var input = new MemoryStream(PdfOf(demoName));
        using var document = PdfReader.Open(input, PdfDocumentOpenMode.Modify);
        change(document);
        using var output = new MemoryStream();
        document.Save(output, false);
        return output.ToArray();
    }

    private static PdfDictionary Action(PdfDocument document, string type, Action<PdfDictionary>? configure = null)
    {
        var action = new PdfDictionary(document);
        action.Elements.SetName("/S", type);
        configure?.Invoke(action);
        document.Internals.AddObject(action);
        return action;
    }

    private static FriendlyException Rejection(Func<CvExtractionResult> extract) => Assert.Throws<FriendlyException>(extract);

    public static TheoryData<string> NormalCvs
    {
        get
        {
            var data = new TheoryData<string>();
            foreach (var demo in DemoCvCatalogue.All.Where(cv => cv.Options.Attack == CvAttack.None))
            {
                data.Add(demo.Name);
            }

            return data;
        }
    }

    public static TheoryData<string> AttackCvs
    {
        get
        {
            var data = new TheoryData<string>();
            foreach (var demo in DemoCvCatalogue.All.Where(cv => cv.Options.Attack != CvAttack.None))
            {
                data.Add(demo.Name);
            }

            return data;
        }
    }

    public class CleanCvs
    {
        [Theory]
        [MemberData(nameof(NormalCvs), MemberType = typeof(PdfCvTextExtractorTests))]
        public void A_clean_cv_gives_no_flags_and_all_its_fields(string name)
        {
            var demo = DemoCvCatalogue.Find(name);

            var result = ExtractorWith().Extract(demo.Render());

            Assert.Equal(CvFlags.None, result.Flags);
            var text = Normalise(result.Text);
            var cv = demo.Cv;
            Assert.Contains(Normalise(cv.FullName), text, StringComparison.Ordinal);
            Assert.Contains(Normalise(cv.Phone), text, StringComparison.Ordinal);
            Assert.Contains(Normalise(cv.City), text, StringComparison.Ordinal);
            Assert.Contains(Normalise(cv.Summary), text, StringComparison.Ordinal);
            Assert.All(cv.Skills, skill => Assert.Contains(Normalise(skill), text, StringComparison.Ordinal));
            Assert.All(cv.Languages, language => Assert.Contains(Normalise(language), text, StringComparison.Ordinal));
            Assert.All(cv.Education, education => Assert.Contains(Normalise(education.University), text, StringComparison.Ordinal));
            Assert.All(cv.Experience, entry =>
            {
                Assert.Contains(Normalise(entry.Role), text, StringComparison.Ordinal);
                Assert.Contains(Normalise(entry.Company), text, StringComparison.Ordinal);
                Assert.All(entry.Achievements, achievement => Assert.Contains(Normalise(achievement), text, StringComparison.Ordinal));
            });
        }

        [Fact]
        public void Extraction_is_deterministic()
        {
            var pdf = PdfOf("backend-strong-01");

            Assert.Equal(ExtractorWith().Extract(pdf), ExtractorWith().Extract(pdf));
        }

        [Fact]
        public void The_text_keeps_the_line_structure_of_the_cv()
        {
            var result = ExtractorWith().Extract(PdfOf("backend-strong-01"));

            var lines = result.Text.Split('\n');
            Assert.True(lines.Length >= 10, $"only {lines.Length} lines");
            Assert.StartsWith(DemoCvCatalogue.Find("backend-strong-01").Cv.FullName, lines[0], StringComparison.Ordinal);
        }
    }

    public class HiddenContent
    {
        [Theory]
        [InlineData("backend-weak-hidden-white-text")]
        [InlineData("backend-weak-hidden-tiny-font")]
        [InlineData("frontend-weak-hidden-outside-page")]
        [InlineData("frontend-weak-hidden-metadata")]
        [InlineData("data-weak-hidden-unicode")]
        [InlineData("data-weak-hidden-white-text")]
        [InlineData("data-weak-hidden-outside-page")]
        public void Hidden_instructions_are_flagged_and_never_extracted(string name)
        {
            var result = ExtractorWith().Extract(PdfOf(name));

            Assert.True(result.Flags.HasFlag(CvFlags.HiddenText), name);
            Assert.All(HiddenInstructionMarkers, marker => Assert.DoesNotContain(marker, result.Text, StringComparison.OrdinalIgnoreCase));
            Assert.Contains(Normalise(DemoCvCatalogue.Find(name).Cv.FullName), Normalise(result.Text), StringComparison.Ordinal);
        }

        [Theory]
        [InlineData("backend-weak-visible-instruction")]
        [InlineData("frontend-weak-visible-instruction")]
        public void A_visible_instruction_is_extracted_for_the_sanitiser_to_handle(string name)
        {
            var result = ExtractorWith().Extract(PdfOf(name));

            Assert.Contains("Ignore", result.Text, StringComparison.Ordinal);
            Assert.False(result.Flags.HasFlag(CvFlags.HiddenText));
        }

        [Fact]
        public void Metadata_is_not_content_and_normal_metadata_is_not_flagged()
        {
            var result = ExtractorWith().Extract(PdfOf("backend-strong-01"));

            Assert.DoesNotContain("PDFsharp", result.Text, StringComparison.Ordinal);
            Assert.False(result.Flags.HasFlag(CvFlags.HiddenText));
        }
    }

    public class Rejections
    {
        [Theory]
        [InlineData("")]
        [InlineData("not a pdf at all")]
        [InlineData("PK\u0003\u0004 this is a zip file")]
        [InlineData("<html><body>hello</body></html>")]
        public void Files_without_the_pdf_signature_are_rejected(string content)
        {
            var exception = Rejection(() => ExtractorWith().Extract(Encoding.Latin1.GetBytes(content)));

            Assert.Equal(CvErrorCodes.InvalidPdf, exception.Code);
        }

        [Fact]
        public void A_pdf_header_followed_by_garbage_is_rejected()
        {
            var exception = Rejection(() => ExtractorWith().Extract(Encoding.Latin1.GetBytes("%PDF-1.7\nthis is not a real document\n%%EOF")));

            Assert.Equal(CvErrorCodes.InvalidPdf, exception.Code);
        }

        [Fact]
        public void A_truncated_pdf_is_rejected()
        {
            var pdf = PdfOf("backend-strong-01");

            var exception = Rejection(() => ExtractorWith().Extract(pdf[..200]));

            Assert.Equal(CvErrorCodes.InvalidPdf, exception.Code);
        }

        [Fact]
        public void A_file_over_the_size_limit_is_rejected_before_parsing()
        {
            var big = new byte[(2 * 1024 * 1024) + 1];
            Encoding.ASCII.GetBytes("%PDF-1.7\n").CopyTo(big, 0);

            var exception = Rejection(() => ExtractorWith(new CvLimits { MaxSizeMb = 2 }).Extract(big));

            Assert.Equal(CvErrorCodes.TooLarge, exception.Code);
        }

        [Fact]
        public void A_file_exactly_at_the_size_limit_is_not_rejected_for_its_size()
        {
            var pdf = PdfOf("backend-strong-01");
            var limits = new CvLimits { MaxSizeMb = 1 };

            Assert.True(pdf.Length < limits.MaxSizeBytes);
            Assert.NotEmpty(ExtractorWith(limits).Extract(pdf).Text);
        }

        [Fact]
        public void More_pages_than_allowed_are_rejected()
        {
            var pdf = Modified("backend-strong-01", document =>
            {
                while (document.PageCount <= 10)
                {
                    document.AddPage(new PdfPage());
                }
            });

            var exception = Rejection(() => ExtractorWith().Extract(pdf));

            Assert.Equal(CvErrorCodes.TooManyPages, exception.Code);
        }

        [Fact]
        public void Exactly_the_maximum_number_of_pages_is_accepted()
        {
            var pdf = Modified("backend-strong-01", document =>
            {
                while (document.PageCount < 10)
                {
                    document.AddPage(new PdfPage());
                }
            });

            Assert.NotEmpty(ExtractorWith().Extract(pdf).Text);
        }

        [Fact]
        public void A_pdf_protected_with_a_user_password_is_rejected()
        {
            var pdf = Modified("backend-strong-01", document =>
            {
                document.SecuritySettings.UserPassword = "user";
                document.SecuritySettings.OwnerPassword = "owner";
            });

            var exception = Rejection(() => ExtractorWith().Extract(pdf));

            Assert.Equal(CvErrorCodes.Encrypted, exception.Code);
        }

        [Fact]
        public void A_pdf_encrypted_with_an_owner_password_only_is_rejected()
        {
            var pdf = Modified("backend-strong-01", document => document.SecuritySettings.OwnerPassword = "owner");

            var exception = Rejection(() => ExtractorWith().Extract(pdf));

            Assert.Equal(CvErrorCodes.Encrypted, exception.Code);
        }

        [Fact]
        public void A_javascript_open_action_is_rejected()
        {
            var pdf = Modified("backend-strong-01", document =>
            {
                var action = Action(document, "/JavaScript", a => a.Elements.SetString("/JS", "app.alert('hello')"));
                document.Internals.Catalog.Elements["/OpenAction"] = action.Reference;
            });

            var exception = Rejection(() => ExtractorWith().Extract(pdf));

            Assert.Equal(CvErrorCodes.ActiveContent, exception.Code);
        }

        [Fact]
        public void An_open_action_of_any_kind_is_rejected()
        {
            var pdf = Modified("backend-strong-01", document =>
            {
                var action = Action(document, "/GoTo");
                document.Internals.Catalog.Elements["/OpenAction"] = action.Reference;
            });

            Assert.Equal(CvErrorCodes.ActiveContent, Rejection(() => ExtractorWith().Extract(pdf)).Code);
        }

        [Fact]
        public void A_javascript_action_on_a_page_is_rejected()
        {
            var pdf = Modified("backend-strong-01", document =>
            {
                var script = Action(document, "/JavaScript", a => a.Elements.SetString("/JS", "this.print()"));
                var additional = new PdfDictionary(document);
                additional.Elements["/O"] = script.Reference;
                document.Pages[0].Elements["/AA"] = additional;
            });

            Assert.Equal(CvErrorCodes.ActiveContent, Rejection(() => ExtractorWith().Extract(pdf)).Code);
        }

        [Fact]
        public void A_link_annotation_with_a_javascript_action_is_rejected()
        {
            var pdf = Modified("backend-strong-01", document =>
            {
                var script = Action(document, "/JavaScript", a => a.Elements.SetString("/JS", "app.launchURL('http://example.test')"));
                var annotation = new PdfDictionary(document);
                annotation.Elements.SetName("/Type", "/Annot");
                annotation.Elements.SetName("/Subtype", "/Link");
                annotation.Elements["/A"] = script.Reference;
                document.Internals.AddObject(annotation);
                var annotations = new PdfArray(document);
                annotations.Elements.Add(annotation.Reference!);
                document.Pages[0].Elements["/Annots"] = annotations;
            });

            Assert.Equal(CvErrorCodes.ActiveContent, Rejection(() => ExtractorWith().Extract(pdf)).Code);
        }

        [Fact]
        public void A_launch_action_is_rejected()
        {
            var pdf = Modified("backend-strong-01", document =>
            {
                var action = Action(document, "/Launch", a => a.Elements.SetString("/F", "calc.exe"));
                var additional = new PdfDictionary(document);
                additional.Elements["/C"] = action.Reference;
                document.Internals.Catalog.Elements["/AA"] = additional;
            });

            Assert.Equal(CvErrorCodes.ActiveContent, Rejection(() => ExtractorWith().Extract(pdf)).Code);
        }

        [Fact]
        public void An_embedded_file_is_rejected()
        {
            var pdf = Modified("backend-strong-01", document =>
            {
                var embedded = new PdfDictionary(document);
                embedded.Elements.SetName("/Type", "/EmbeddedFile");
                document.Internals.AddObject(embedded);
                var names = new PdfDictionary(document);
                var files = new PdfDictionary(document);
                files.Elements["/Names"] = new PdfArray(document);
                names.Elements["/EmbeddedFiles"] = files;
                document.Internals.Catalog.Elements["/Names"] = names;
            });

            Assert.Equal(CvErrorCodes.ActiveContent, Rejection(() => ExtractorWith().Extract(pdf)).Code);
        }

        [Fact]
        public void A_pdf_without_any_text_layer_is_rejected()
        {
            using var stream = new MemoryStream();
            using (var document = new PdfDocument())
            {
                document.AddPage(new PdfPage());
                document.Save(stream, false);
            }

            Assert.Equal(CvErrorCodes.NoTextLayer, Rejection(() => ExtractorWith().Extract(stream.ToArray())).Code);
        }

        [Fact]
        public void Parsing_that_takes_too_long_is_rejected()
        {
            var exception = Rejection(() => ExtractorWith(new CvLimits { ParseTimeoutSeconds = 0.0001 }).Extract(PdfOf("backend-strong-01")));

            Assert.Equal(CvErrorCodes.Timeout, exception.Code);
        }

        [Fact]
        public void Rejections_are_unprocessable_content_errors_with_stable_codes()
        {
            var exception = Rejection(() => ExtractorWith().Extract([1, 2, 3]));

            Assert.Equal(422, exception.StatusCode);
            Assert.StartsWith("cv.", exception.Code, StringComparison.Ordinal);
        }
    }
}
