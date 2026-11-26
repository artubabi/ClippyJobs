namespace ClippyJobs.Core.Domain.Candidates;

public static class CvErrorCodes
{
    public const string NameTaken = "cv.name_taken";
    public const string InvalidPdf = "cv.invalid_pdf";
    public const string TooLarge = "cv.too_large";
    public const string TooManyPages = "cv.too_many_pages";
    public const string Encrypted = "cv.encrypted";
    public const string ActiveContent = "cv.active_content";
    public const string Timeout = "cv.timeout";
    public const string NoTextLayer = "cv.no_text_layer";
    public const string NotSanitised = "cv.not_sanitised";
    public const string AlreadySanitised = "cv.already_sanitised";
}
