using System.Globalization;
using System.Text;

namespace ClippyJobs.McpServer.Infrastructure.Documentation;

/// <summary>A heading and the lines up to the next heading of any level (<see cref="OwnEnd"/>) or of the same or a higher level (<see cref="End"/>).</summary>
public sealed record MarkdownSection(string Heading, int Level, string Anchor, int Start, int OwnEnd, int End);

/// <summary>One bundled Markdown file, split into sections by its headings (headings inside code blocks are ignored).</summary>
public sealed class MarkdownDocument
{
    private MarkdownDocument(string path, IReadOnlyList<string> lines, IReadOnlyList<MarkdownSection> sections)
    {
        Path = path;
        Lines = lines;
        Sections = sections;
    }

    public string Path { get; }

    public IReadOnlyList<string> Lines { get; }

    public IReadOnlyList<MarkdownSection> Sections { get; }

    public static MarkdownDocument Parse(string path, string text)
    {
        var lines = text.ReplaceLineEndings("\n").Split('\n');
        var headings = new List<(int Line, int Level, string Text)>();
        var inCode = false;
        for (var index = 0; index < lines.Length; index++)
        {
            var line = lines[index];
            if (line.TrimStart().StartsWith("```", StringComparison.Ordinal) || line.TrimStart().StartsWith("~~~", StringComparison.Ordinal))
            {
                inCode = !inCode;
                continue;
            }

            if (!inCode && HeadingOf(line) is { } heading)
            {
                headings.Add((index, heading.Level, heading.Text));
            }
        }

        var sections = headings
            .Select((heading, position) => new MarkdownSection(
                heading.Text,
                heading.Level,
                Anchor(heading.Text),
                heading.Line,
                position + 1 < headings.Count ? headings[position + 1].Line : lines.Length,
                headings.Skip(position + 1).Where(next => next.Level <= heading.Level).Select(next => next.Line).DefaultIfEmpty(lines.Length).First()))
            .ToList();

        return new MarkdownDocument(path, lines, sections);
    }

    public string Text(int start, int end) => string.Join('\n', Lines.Skip(start).Take(end - start)).Trim();

    public string Text() => Text(0, Lines.Count);

    public MarkdownSection? FindSection(string section)
    {
        var wanted = section.Trim().TrimStart('#').Trim();
        return Sections.FirstOrDefault(candidate => string.Equals(candidate.Heading, wanted, StringComparison.OrdinalIgnoreCase))
            ?? Sections.FirstOrDefault(candidate => string.Equals(candidate.Anchor, wanted, StringComparison.OrdinalIgnoreCase))
            ?? Sections.FirstOrDefault(candidate => candidate.Heading.StartsWith(wanted + " ", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>The anchor GitHub gives a heading, so links like <c>08-crosscutting-concepts.md#844-budget-loop-and-rate-limits</c> can be followed.</summary>
    public static string Anchor(string heading)
    {
        var anchor = new StringBuilder();
        foreach (var c in heading.ToLower(CultureInfo.InvariantCulture))
        {
            if (char.IsLetterOrDigit(c) || c is '-' or '_')
            {
                anchor.Append(c);
            }
            else if (c == ' ')
            {
                anchor.Append('-');
            }
        }

        return anchor.ToString();
    }

    private static (int Level, string Text)? HeadingOf(string line)
    {
        var level = line.TakeWhile(c => c == '#').Count();
        return level is >= 1 and <= 6 && line.Length > level && line[level] == ' ' && line[(level + 1)..].Trim().Length > 0
            ? (level, line[(level + 1)..].Trim())
            : null;
    }
}
