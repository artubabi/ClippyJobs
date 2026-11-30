using System.Globalization;
using System.Text;
using ClippyJobs.McpServer.Domain;
using ClippyJobs.McpServer.Domain.Documentation;

namespace ClippyJobs.McpServer.Infrastructure.Documentation;

/// <summary>
/// The documentation bundled into the image (README, <c>docs/demo.md</c>, <c>docs/arc42</c>), loaded once at start-up. Paths are only ever looked up
/// in this set, never resolved on the file system, so a path from a client cannot reach any other file (arc42 5.7).
/// </summary>
public sealed class DocumentationLibrary : IDocumentationIndex
{
    public const string ArchitecturePrefix = "docs/arc42/";

    private const int MaxTerms = 10;
    private const int SnippetLength = 240;
    private const int HeadingWeight = 5;
    private const int BodyCountCap = 10;
    private const int AllTermsBonus = 10;

    private readonly Dictionary<string, MarkdownDocument> _documents;

    public DocumentationLibrary(IEnumerable<MarkdownDocument> documents)
    {
        _documents = documents.ToDictionary(document => document.Path, StringComparer.OrdinalIgnoreCase);
    }

    public IReadOnlyList<string> Paths => [.. _documents.Keys.Order(StringComparer.Ordinal)];

    public static IReadOnlyList<string> Terms(string query) =>
        [.. new string([.. query.ToLower(CultureInfo.InvariantCulture).Select(c => char.IsLetterOrDigit(c) || c is '.' or '_' or '-' ? c : ' ')])
            .Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Select(term => term.Trim('.', '-', '_'))
            .Where(term => term.Length >= 2)
            .Distinct(StringComparer.Ordinal)
            .Take(MaxTerms)];

    public bool CanSearch(string query) => Terms(query).Count > 0;

    public DocumentRead Read(string path, string? section, ExcerptBudget budget)
    {
        var anchorIndex = path.IndexOf('#', StringComparison.Ordinal);
        if (anchorIndex >= 0)
        {
            section ??= path[(anchorIndex + 1)..];
            path = path[..anchorIndex];
        }

        var document = Find(path);
        if (document is null)
        {
            return new DocumentRead(DocumentReadOutcome.UnknownDocument, null, null, Paths);
        }

        MarkdownSection? found = null;
        if (!string.IsNullOrWhiteSpace(section))
        {
            found = document.FindSection(section);
            if (found is null)
            {
                return new DocumentRead(DocumentReadOutcome.UnknownSection, null, document.Path, [.. document.Sections.Select(candidate => candidate.Heading)]);
            }
        }

        return new DocumentRead(DocumentReadOutcome.Found, Excerpt(document, found, budget.Characters), document.Path, []);
    }

    public ErrorCodeExplanation Explain(string errorCode)
    {
        var entries = ErrorCodeEntries(errorCode);
        return new ErrorCodeExplanation(errorCode, entries, entries.Count == 0 ? ErrorCodeMentions(errorCode) : []);
    }

    public IReadOnlyList<SearchHit> Search(string query, int maxResults)
    {
        var terms = Terms(query);
        if (terms.Count == 0)
        {
            return [];
        }

        return [.. _documents.Values
            .OrderBy(document => document.Path, StringComparer.Ordinal)
            .SelectMany(document => document.Sections.Select(section => (document, section)))
            .Select((entry, order) => (entry.document, entry.section, order, score: Score(entry.document, entry.section, terms)))
            .Where(entry => entry.score > 0)
            .OrderByDescending(entry => entry.score)
            .ThenBy(entry => entry.order)
            .Take(Math.Clamp(maxResults, 1, IDocumentationIndex.MaxSearchResults))
            .Select(entry => new SearchHit(entry.document.Path, entry.section.Heading, entry.section.Anchor, Snippet(entry.document, entry.section, terms)))];
    }

    public MarkdownDocument? Find(string path)
    {
        var wanted = path.Trim().Replace('\\', '/');
        while (wanted.StartsWith("./", StringComparison.Ordinal))
        {
            wanted = wanted[2..];
        }

        if (_documents.TryGetValue(wanted, out var document))
        {
            return document;
        }

        var bySuffix = _documents.Values.Where(candidate => candidate.Path.EndsWith("/" + wanted, StringComparison.OrdinalIgnoreCase)).ToList();
        return bySuffix.Count == 1 ? bySuffix[0] : null;
    }

    public static DocumentExcerpt Excerpt(MarkdownDocument document, MarkdownSection? section, int maxCharacters)
    {
        var text = section is null ? document.Text() : document.Text(section.Start, section.End);
        var subsections = document.Sections
            .Where(candidate => section is null ? candidate.Level == 2 : candidate.Start > section.Start && candidate.Start < section.End && candidate.Level == section.Level + 1)
            .Select(candidate => candidate.Heading)
            .ToList();

        if (text.Length <= maxCharacters)
        {
            return new DocumentExcerpt(document.Path, section?.Heading, false, subsections, text);
        }

        var cut = text.LastIndexOf('\n', maxCharacters);
        return new DocumentExcerpt(document.Path, section?.Heading, true, subsections, text[..(cut > 0 ? cut : maxCharacters)]);
    }

    /// <summary>Looks the code up in the error tables of arc42 (tables with a column whose header names the code, such as 8.7 and the API sections).</summary>
    public IReadOnlyList<ErrorCodeEntry> ErrorCodeEntries(string code) =>
        [.. ArchitectureDocuments().SelectMany(document => document.Sections.SelectMany(section => TableEntries(document, section, code)))];

    /// <summary>Sections of arc42 that mention the code in running text, for codes that no table lists.</summary>
    public IReadOnlyList<ErrorCodeMention> ErrorCodeMentions(string code)
    {
        var marked = $"`{code}`";
        return [.. ArchitectureDocuments()
            .SelectMany(document => document.Sections.Select(section => (document, section)))
            .Where(entry => entry.document.Text(entry.section.Start, entry.section.OwnEnd).Contains(marked, StringComparison.Ordinal))
            .Take(IDocumentationIndex.MaxSearchResults)
            .Select(entry => new ErrorCodeMention(Snippet(entry.document, entry.section, [code]), entry.document.Path, entry.section.Heading, entry.section.Anchor))];
    }

    private IEnumerable<MarkdownDocument> ArchitectureDocuments() =>
        _documents.Values.Where(document => document.Path.StartsWith(ArchitecturePrefix, StringComparison.Ordinal)).OrderBy(document => document.Path, StringComparer.Ordinal);

    private static int Score(MarkdownDocument document, MarkdownSection section, IReadOnlyList<string> terms)
    {
        var heading = section.Heading.ToLower(CultureInfo.InvariantCulture);
        var body = document.Text(section.Start + 1, section.OwnEnd).ToLower(CultureInfo.InvariantCulture);
        var matched = 0;
        var score = 0;
        foreach (var term in terms)
        {
            var inHeading = Count(heading, term);
            var inBody = Math.Min(Count(body, term), BodyCountCap);
            if (inHeading + inBody > 0)
            {
                matched++;
            }

            score += (HeadingWeight * inHeading) + inBody;
        }

        return matched == 0 ? 0 : score + (matched == terms.Count && terms.Count > 1 ? AllTermsBonus : 0);
    }

    private static int Count(string text, string term)
    {
        var count = 0;
        for (var index = text.IndexOf(term, StringComparison.Ordinal); index >= 0; index = text.IndexOf(term, index + term.Length, StringComparison.Ordinal))
        {
            count++;
        }

        return count;
    }

    private static string Snippet(MarkdownDocument document, MarkdownSection section, IReadOnlyList<string> terms)
    {
        var body = Collapse(document.Text(section.Start + 1, section.OwnEnd));
        var position = terms
            .Select(term => body.IndexOf(term, StringComparison.OrdinalIgnoreCase))
            .Where(index => index >= 0)
            .DefaultIfEmpty(0)
            .Min();

        var start = Math.Max(0, position - (SnippetLength / 3));
        var length = Math.Min(SnippetLength, body.Length - start);
        return string.Concat(start > 0 ? "…" : string.Empty, body.AsSpan(start, length), start + length < body.Length ? "…" : string.Empty);
    }

    private static string Collapse(string text)
    {
        var builder = new StringBuilder(text.Length);
        foreach (var c in text)
        {
            if (char.IsWhiteSpace(c))
            {
                if (builder.Length > 0 && builder[^1] != ' ')
                {
                    builder.Append(' ');
                }
            }
            else
            {
                builder.Append(c);
            }
        }

        return builder.ToString().Trim();
    }

    private static IEnumerable<ErrorCodeEntry> TableEntries(MarkdownDocument document, MarkdownSection section, string code)
    {
        var lines = document.Lines.Skip(section.Start + 1).Take(section.OwnEnd - section.Start - 1).ToList();
        for (var index = 0; index + 1 < lines.Count; index++)
        {
            if (!IsTableRow(lines[index]) || !IsSeparator(lines[index + 1]) || (index > 0 && IsTableRow(lines[index - 1])))
            {
                continue;
            }

            var header = Cells(lines[index]);
            var codeColumn = header.FindIndex(cell => cell.Contains("code", StringComparison.OrdinalIgnoreCase));
            if (codeColumn < 0)
            {
                continue;
            }

            var statusColumn = header.FindIndex(cell => cell.Contains("status", StringComparison.OrdinalIgnoreCase) || cell.Contains("http", StringComparison.OrdinalIgnoreCase));
            foreach (var row in lines.Skip(index + 2).TakeWhile(IsTableRow).Select(Cells))
            {
                if (row.Count <= codeColumn || !CodesIn(row[codeColumn]).Contains(code, StringComparer.Ordinal))
                {
                    continue;
                }

                var description = string.Join(
                    "; ",
                    row.Select((cell, column) => (cell, column))
                        .Where(entry => entry.column != codeColumn && entry.column != statusColumn && entry.column < header.Count)
                        .Select(entry => $"{header[entry.column]}: {entry.cell}"));
                var status = statusColumn >= 0 && statusColumn < row.Count ? row[statusColumn].Replace("`", string.Empty, StringComparison.Ordinal) : null;
                yield return new ErrorCodeEntry(status, description, document.Path, section.Heading, section.Anchor);
            }
        }
    }

    private static bool IsTableRow(string line) => line.TrimStart().StartsWith('|');

    private static bool IsSeparator(string line) => IsTableRow(line) && line.All(c => c is '|' or '-' or ':' or ' ');

    private static List<string> Cells(string line)
    {
        var trimmed = line.Trim();
        return [.. trimmed.Trim('|').Split('|').Select(cell => cell.Trim())];
    }

    private static IEnumerable<string> CodesIn(string cell)
    {
        var parts = cell.Split('`');
        for (var index = 1; index < parts.Length; index += 2)
        {
            yield return parts[index];
        }
    }
}
