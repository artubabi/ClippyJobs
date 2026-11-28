using System.Diagnostics;
using ClippyJobs.Core.Domain.Candidates;
using ClippyJobs.Common.Abstractions.Exceptions;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Tokens;

namespace ClippyJobs.Core.Infrastructure.Cv;

internal static class PdfActiveContentScanner
{
    private static readonly HashSet<string> ActiveKeys =
    [
        "JS",
        "JavaScript",
        "OpenAction",
        "AA",
        "Launch",
        "EmbeddedFile",
        "EmbeddedFiles",
        "RichMedia",
        "XFA",
        "SubmitForm",
        "ImportData",
    ];

    private static readonly HashSet<string> ActiveNames =
    [
        "JavaScript",
        "Launch",
        "SubmitForm",
        "ImportData",
        "GoToE",
        "EmbeddedFile",
        "RichMedia",
        "Movie",
        "Sound",
    ];

    public static void EnsureNoActiveContent(PdfDocument document, Stopwatch clock, TimeSpan timeout)
    {
        foreach (var reference in document.Structure.CrossReferenceTable.ObjectOffsets.Keys)
        {
            if (clock.Elapsed > timeout)
            {
                throw new FriendlyException(CvErrorCodes.Timeout);
            }

            Scan(document.Structure.GetObject(reference).Data);
        }

        Scan(document.Structure.Catalog.CatalogDictionary);
    }

    private static void Scan(IToken token)
    {
        switch (token)
        {
            case DictionaryToken dictionary:
                foreach (var (key, value) in dictionary.Data)
                {
                    if (ActiveKeys.Contains(key))
                    {
                        throw new FriendlyException(CvErrorCodes.ActiveContent);
                    }

                    Scan(value);
                }

                break;
            case ArrayToken array:
                foreach (var item in array.Data)
                {
                    Scan(item);
                }

                break;
            case NameToken name when ActiveNames.Contains(name.Data):
                throw new FriendlyException(CvErrorCodes.ActiveContent);
            case StreamToken stream:
                Scan(stream.StreamDictionary);
                break;
            case ObjectToken wrapped:
                Scan(wrapped.Data);
                break;
        }
    }
}
