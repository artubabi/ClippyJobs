using ClippyJobs.McpServer.Domain.Documentation;

namespace ClippyJobs.McpServer.Infrastructure;

public static class DocumentationLoader
{
    public static DocumentationLibrary Load(string root)
    {
        if (!Directory.Exists(root))
        {
            throw new DirectoryNotFoundException($"The bundled documentation was not found at {root}.");
        }

        var documents = Directory.EnumerateFiles(root, "*.md", SearchOption.AllDirectories)
            .Select(file => MarkdownDocument.Parse(Path.GetRelativePath(root, file).Replace('\\', '/'), File.ReadAllText(file)))
            .ToList();

        return documents.Count > 0
            ? new DocumentationLibrary(documents)
            : throw new InvalidOperationException($"No Markdown files were found in the bundled documentation at {root}.");
    }
}
