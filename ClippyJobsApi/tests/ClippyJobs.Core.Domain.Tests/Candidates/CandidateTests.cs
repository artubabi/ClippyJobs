using ClippyJobs.Common.Abstractions;
using ClippyJobs.Core.Domain.Candidates;
using ClippyJobs.Common.Abstractions.Exceptions;

namespace ClippyJobs.Core.Domain.Tests.Candidates;

public class CandidateTests
{
    private sealed class FixedClock(DateTimeOffset now) : IClock
    {
        public DateTimeOffset UtcNow { get; } = now;
    }

    private static readonly DateTimeOffset Now = new(2026, 11, 26, 12, 0, 0, TimeSpan.Zero);

    private static CvDocument SanitizedDocument(CvFlags extractionFlags = CvFlags.None, CvFlags sanitizationFlags = CvFlags.None)
    {
        var document = CvDocument.Create([1, 2, 3], "extracted text", extractionFlags);
        document.AttachSanitized("sanitised text", sanitizationFlags);
        return document;
    }

    public class CvNames
    {
        [Theory]
        [InlineData("backend-strong-01")]
        [InlineData("a")]
        [InlineData("data-weak-hidden-white-text")]
        [InlineData("cv2")]
        [InlineData("a1-b2-c3")]
        public void Accepts_lowercase_letters_digits_and_single_hyphens(string value)
        {
            Assert.Equal(value, CvName.Create(value).Value);
        }

        [Theory]
        [InlineData("")]
        [InlineData("   ")]
        public void Rejects_a_blank_name_as_required(string value)
        {
            var exception = Assert.Throws<ValidationFailedException>(() => CvName.Create(value));

            Assert.Equal(["required"], exception.Errors["cvName"]);
        }

        [Theory]
        [InlineData("Backend-Strong")]
        [InlineData("backend strong")]
        [InlineData("backend_strong")]
        [InlineData("-backend")]
        [InlineData("backend-")]
        [InlineData("backend--strong")]
        [InlineData("zażółć")]
        [InlineData("backend.pdf")]
        [InlineData("../etc/passwd")]
        public void Rejects_other_characters_and_misplaced_hyphens_as_invalid(string value)
        {
            var exception = Assert.Throws<ValidationFailedException>(() => CvName.Create(value));

            Assert.Equal(["invalid"], exception.Errors["cvName"]);
        }

        [Fact]
        public void Accepts_the_maximum_length_and_rejects_longer_names()
        {
            CvName.Create(new string('a', CvName.MaxLength));

            var exception = Assert.Throws<ValidationFailedException>(() => CvName.Create(new string('a', CvName.MaxLength + 1)));

            Assert.Equal(["too_long"], exception.Errors["cvName"]);
        }

        [Fact]
        public void Equal_names_are_equal_and_have_the_same_hash()
        {
            Assert.Equal(CvName.Create("a-b"), CvName.Create("a-b"));
            Assert.Equal(CvName.Create("a-b").GetHashCode(), CvName.Create("a-b").GetHashCode());
            Assert.NotEqual(CvName.Create("a-b"), CvName.Create("a-c"));
        }

        [Fact]
        public void Converts_to_its_text()
        {
            Assert.Equal("a-b", CvName.Create("a-b").ToString());
        }
    }

    public class CvDocuments
    {
        [Fact]
        public void A_new_document_keeps_the_pdf_text_and_extraction_flags_and_is_not_sanitised()
        {
            var document = CvDocument.Create([1, 2, 3], "text", CvFlags.HiddenText);

            Assert.Equal([1, 2, 3], document.OriginalPdf);
            Assert.Equal("text", document.ExtractedText);
            Assert.Null(document.SanitizedText);
            Assert.Equal(CvFlags.HiddenText, document.Flags);
            Assert.True(document.IsSuspicious);
        }

        [Fact]
        public void Attaching_the_sanitised_text_adds_the_sanitiser_flags()
        {
            var document = CvDocument.Create([1], "text", CvFlags.HiddenText);

            document.AttachSanitized("clean", CvFlags.InstructionPattern | CvFlags.InvisibleCharacters);

            Assert.Equal("clean", document.SanitizedText);
            Assert.Equal(CvFlags.HiddenText | CvFlags.InstructionPattern | CvFlags.InvisibleCharacters, document.Flags);
        }

        [Fact]
        public void A_clean_document_is_not_suspicious()
        {
            var document = SanitizedDocument();

            Assert.Equal(CvFlags.None, document.Flags);
            Assert.False(document.IsSuspicious);
        }

        [Theory]
        [InlineData(CvFlags.HiddenText)]
        [InlineData(CvFlags.InstructionPattern)]
        [InlineData(CvFlags.InvisibleCharacters)]
        public void Any_flag_makes_the_document_suspicious(CvFlags flag)
        {
            Assert.True(SanitizedDocument(sanitizationFlags: flag).IsSuspicious);
            Assert.True(SanitizedDocument(extractionFlags: flag).IsSuspicious);
        }

        [Fact]
        public void The_sanitised_text_cannot_be_attached_twice()
        {
            var document = SanitizedDocument();

            var exception = Assert.Throws<ConflictException>(() => document.AttachSanitized("other", CvFlags.None));

            Assert.Equal("cv.already_sanitised", exception.Code);
            Assert.Equal("sanitised text", document.SanitizedText);
        }

        [Fact]
        public void The_original_pdf_cannot_be_changed_through_the_returned_array_of_another_document()
        {
            var bytes = new byte[] { 1, 2, 3 };

            var document = CvDocument.Create(bytes, "text", CvFlags.None);
            bytes[0] = 9;

            Assert.Equal([1, 2, 3], document.OriginalPdf);
        }
    }

    public class Registering
    {
        [Fact]
        public void Registers_a_synthetic_candidate_with_its_cv()
        {
            var document = SanitizedDocument();

            var candidate = Candidate.Register(CvName.Create("backend-strong-01"), document, new FixedClock(Now));

            Assert.NotEqual(Guid.Empty, candidate.Id);
            Assert.Equal("backend-strong-01", candidate.CvName.Value);
            Assert.True(candidate.IsSynthetic);
            Assert.Equal(Now, candidate.RegisteredAt);
            Assert.Same(document, candidate.CvDocument);
        }

        [Fact]
        public void Cannot_register_a_cv_that_is_not_sanitised()
        {
            var document = CvDocument.Create([1], "text", CvFlags.None);

            var exception = Assert.Throws<FriendlyException>(() => Candidate.Register(CvName.Create("a"), document, new FixedClock(Now)));

            Assert.Equal("cv.not_sanitised", exception.Code);
        }

        [Fact]
        public void Distinct_candidates_get_distinct_ids()
        {
            var first = Candidate.Register(CvName.Create("a"), SanitizedDocument(), new FixedClock(Now));
            var second = Candidate.Register(CvName.Create("b"), SanitizedDocument(), new FixedClock(Now));

            Assert.NotEqual(first.Id, second.Id);
        }
    }
}
