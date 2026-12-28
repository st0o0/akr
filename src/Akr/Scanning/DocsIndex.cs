using System.Text;
using System.Text.RegularExpressions;

namespace Akr.Scanning;

public sealed partial class DocsIndex
{
    private readonly List<IndexedDocsEntry> _entries = [];
    private bool _built;

    public bool IsBuilt => _built;

    public void AddEntries(IEnumerable<DocsEntry> entries)
    {
        foreach (var entry in entries)
        {
            var (uid, title) = ExtractFrontmatter(entry.Content);
            var cleanContent = StripDocFxMarkup(StripFrontmatter(entry.Content));
            var headings = ExtractHeadings(cleanContent);
            var sections = SplitIntoSections(cleanContent);
            var codeBlocks = ExtractCodeBlocks(cleanContent);

            if (entry.RepoRoot is not null)
            {
                ResolveCodeIncludes(entry.Content, entry.FilePath, entry.RepoRoot, codeBlocks);
            }

            _entries.Add(new IndexedDocsEntry(
                FilePath: entry.FilePath,
                RelativePath: entry.RelativePath,
                FileName: entry.FileName,
                Directory: entry.Directory,
                Uid: uid,
                Title: title,
                Headings: headings,
                Sections: sections,
                Content: cleanContent,
                CodeBlocks: codeBlocks));
        }

        _built = true;
    }

    public IReadOnlyList<DocsSearchResult> Search(string query, int maxResults = 5, string? category = null)
    {
        var queryTerms = query.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var queryPhrase = query.Trim();
        var scored = new List<(IndexedDocsEntry Entry, int Score, DocSection? BestSection)>();

        foreach (var entry in _entries)
        {
            if (category is not null
                && !entry.Directory.Contains(category, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var score = 0;

            if (entry.Uid is not null
                && entry.Uid.Contains(queryPhrase, StringComparison.OrdinalIgnoreCase))
            {
                score += 20;
            }

            if (entry.Title is not null
                && entry.Title.Contains(queryPhrase, StringComparison.OrdinalIgnoreCase))
            {
                score += 15;
            }

            foreach (var term in queryTerms)
            {
                if (entry.Uid is not null
                    && entry.Uid.Contains(term, StringComparison.OrdinalIgnoreCase))
                {
                    score += 10;
                }

                if (entry.Title is not null
                    && entry.Title.Contains(term, StringComparison.OrdinalIgnoreCase))
                {
                    score += 8;
                }

                if (entry.FileName.Contains(term, StringComparison.OrdinalIgnoreCase))
                {
                    score += 10;
                }

                if (entry.Directory.Contains(term, StringComparison.OrdinalIgnoreCase))
                {
                    score += 5;
                }

                foreach (var heading in entry.Headings)
                {
                    if (heading.Contains(term, StringComparison.OrdinalIgnoreCase))
                    {
                        score += 7;
                    }
                }

                if (entry.Content.Contains(term, StringComparison.OrdinalIgnoreCase))
                {
                    score += 2;
                }
            }

            if (queryTerms.Length > 1)
            {
                score += PhraseBonus(queryPhrase, entry);
            }

            if (score > 0)
            {
                var bestSection = FindBestSection(entry.Sections, queryTerms, queryPhrase);
                scored.Add((entry, score, bestSection));
            }
        }

        return scored
            .OrderByDescending(s => s.Score)
            .Take(maxResults)
            .Select(s => new DocsSearchResult(
                FileName: s.Entry.RelativePath,
                Heading: s.BestSection?.Heading
                         ?? s.Entry.Title
                         ?? (s.Entry.Headings.Count > 0 ? s.Entry.Headings[0] : s.Entry.FileName),
                Excerpt: s.BestSection is not null
                    ? TruncateContent(s.BestSection.Content, 500)
                    : TruncateContent(s.Entry.Content, 500),
                Score: s.Score))
            .ToList();
    }

    public IReadOnlyList<DocsCodeExample> FindExamples(string topic, string? language = null)
    {
        var results = Search(topic, maxResults: 10);
        var examples = new List<DocsCodeExample>();
        var minScore = results.Count > 0 ? Math.Max(results[0].Score / 3, 1) : 1;

        foreach (var result in results)
        {
            if (result.Score < minScore)
            {
                break;
            }

            var entry = _entries.First(e => e.RelativePath == result.FileName);
            foreach (var block in entry.CodeBlocks)
            {
                if (language is not null &&
                    !string.Equals(block.Language, language, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                examples.Add(new DocsCodeExample(
                    FileName: entry.RelativePath,
                    Language: block.Language ?? "csharp",
                    Code: block.Code,
                    Context: block.PrecedingHeading ?? entry.FileName));

                if (examples.Count >= 10)
                {
                    return examples;
                }
            }
        }

        return examples;
    }

    internal static (string? Uid, string? Title) ExtractFrontmatter(string content)
    {
        if (!content.StartsWith("---", StringComparison.Ordinal))
        {
            return (null, null);
        }

        var endIndex = content.IndexOf("\n---", 3, StringComparison.Ordinal);
        if (endIndex < 0)
        {
            return (null, null);
        }

        var frontmatter = content[3..endIndex];
        string? uid = null;
        string? title = null;

        foreach (var line in frontmatter.Split('\n'))
        {
            var trimmed = line.Trim();
            if (trimmed.StartsWith("uid:", StringComparison.OrdinalIgnoreCase))
            {
                uid = trimmed[4..].Trim();
            }
            else if (trimmed.StartsWith("title:", StringComparison.OrdinalIgnoreCase))
            {
                title = trimmed[6..].Trim();
            }
        }

        return (uid, title);
    }

    internal static string StripFrontmatter(string content)
    {
        if (!content.StartsWith("---", StringComparison.Ordinal))
        {
            return content;
        }

        var endIndex = content.IndexOf("\n---", 3, StringComparison.Ordinal);
        if (endIndex < 0)
        {
            return content;
        }

        return content[(endIndex + 4)..].TrimStart('\r', '\n');
    }

    internal static string StripDocFxMarkup(string content)
    {
        var sb = new StringBuilder(content.Length);

        foreach (var line in content.Split('\n'))
        {
            var trimmed = line.TrimStart();

            // Strip [!code-*[...](path)] includes — they can't be rendered here
            if (trimmed.StartsWith("[!code-", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            // Strip HTML iframes and comments
            if (trimmed.StartsWith("<iframe", StringComparison.OrdinalIgnoreCase)
                || trimmed.StartsWith("</iframe", StringComparison.OrdinalIgnoreCase)
                || trimmed.StartsWith("<!-- ", StringComparison.Ordinal))
            {
                continue;
            }

            // Strip markdownlint directives
            if (trimmed.StartsWith("<!-- markdownlint-", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            // Convert DocFX alerts to plain text markers
            var converted = ConvertDocFxAlert(trimmed);
            if (converted is not null)
            {
                sb.AppendLine(converted);
                continue;
            }

            // Convert xref links: (xref:uid) → uid, [text](xref:uid) → text
            var processed = XrefPattern().Replace(line, m =>
                m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value);

            sb.AppendLine(processed);
        }

        return sb.ToString().TrimEnd();
    }

    private static string? ConvertDocFxAlert(string trimmed)
    {
        if (trimmed.StartsWith("> [!NOTE]", StringComparison.OrdinalIgnoreCase))
        {
            return "> **Note:**";
        }

        if (trimmed.StartsWith("> [!IMPORTANT]", StringComparison.OrdinalIgnoreCase))
        {
            return "> **Important:**";
        }

        if (trimmed.StartsWith("> [!WARNING]", StringComparison.OrdinalIgnoreCase))
        {
            return "> **Warning:**";
        }

        if (trimmed.StartsWith("> [!TIP]", StringComparison.OrdinalIgnoreCase))
        {
            return "> **Tip:**";
        }

        if (trimmed.StartsWith("> [!CAUTION]", StringComparison.OrdinalIgnoreCase))
        {
            return "> **Caution:**";
        }

        return null;
    }

    private static int PhraseBonus(string phrase, IndexedDocsEntry entry)
    {
        var bonus = 0;

        foreach (var heading in entry.Headings)
        {
            if (heading.Contains(phrase, StringComparison.OrdinalIgnoreCase))
            {
                bonus += 15;
            }
        }

        if (entry.Content.Contains(phrase, StringComparison.OrdinalIgnoreCase))
        {
            bonus += 8;
        }

        return bonus;
    }

    private static DocSection? FindBestSection(
        List<DocSection> sections,
        string[] terms,
        string phrase)
    {
        if (sections.Count == 0)
        {
            return null;
        }

        DocSection? best = null;
        var bestScore = 0;

        foreach (var section in sections)
        {
            var score = 0;

            if (section.Heading.Contains(phrase, StringComparison.OrdinalIgnoreCase))
            {
                score += 10;
            }

            foreach (var term in terms)
            {
                if (section.Heading.Contains(term, StringComparison.OrdinalIgnoreCase))
                {
                    score += 5;
                }

                if (section.Content.Contains(term, StringComparison.OrdinalIgnoreCase))
                {
                    score += 2;
                }
            }

            if (score > bestScore)
            {
                bestScore = score;
                best = section;
            }
        }

        return best;
    }

    internal static List<string> ExtractHeadings(string content)
    {
        var headings = new List<string>();
        foreach (var line in content.Split('\n'))
        {
            var trimmed = line.TrimStart();
            if (trimmed.Length > 2 && trimmed[0] == '#')
            {
                var text = trimmed.TrimStart('#').TrimStart();
                if (text.Length > 0)
                {
                    headings.Add(text.Trim());
                }
            }
        }

        return headings;
    }

    internal static List<DocSection> SplitIntoSections(string content)
    {
        var sections = new List<DocSection>();
        var lines = content.Split('\n');
        var currentHeading = "";
        var currentContent = new StringBuilder();

        foreach (var line in lines)
        {
            var trimmed = line.TrimStart();
            if (trimmed.Length > 2 && trimmed[0] == '#' && trimmed.TrimStart('#').Length < trimmed.Length)
            {
                var headingText = trimmed.TrimStart('#').TrimStart().Trim();
                if (headingText.Length > 0)
                {
                    if (currentContent.Length > 0)
                    {
                        sections.Add(new DocSection(currentHeading, currentContent.ToString().Trim()));
                    }

                    currentHeading = headingText;
                    currentContent.Clear();
                    continue;
                }
            }

            currentContent.AppendLine(line);
        }

        if (currentContent.Length > 0)
        {
            sections.Add(new DocSection(currentHeading, currentContent.ToString().Trim()));
        }

        return sections;
    }

    internal static List<CodeBlock> ExtractCodeBlocks(string content)
    {
        var blocks = new List<CodeBlock>();
        var lines = content.Split('\n');
        string? currentLanguage = null;
        string? precedingHeading = null;
        var blockContent = new StringBuilder();
        var inBlock = false;

        foreach (var line in lines)
        {
            var trimmed = line.TrimStart();

            if (trimmed.Length > 2 && trimmed[0] == '#')
            {
                var text = trimmed.TrimStart('#').TrimStart();
                if (text.Length > 0)
                {
                    precedingHeading = text.Trim();
                }
            }

            if (!inBlock && trimmed.StartsWith("```", StringComparison.Ordinal))
            {
                inBlock = true;
                currentLanguage = trimmed.Length > 3 ? trimmed[3..].Trim() : null;
                blockContent.Clear();
            }
            else if (inBlock && trimmed.StartsWith("```", StringComparison.Ordinal))
            {
                inBlock = false;
                if (blockContent.Length > 0)
                {
                    blocks.Add(new CodeBlock(
                        Language: string.IsNullOrEmpty(currentLanguage) ? null : currentLanguage,
                        Code: blockContent.ToString().TrimEnd(),
                        PrecedingHeading: precedingHeading));
                }
            }
            else if (inBlock)
            {
                blockContent.AppendLine(line);
            }
        }

        return blocks;
    }

    internal static void ResolveCodeIncludes(
        string rawContent,
        string docFilePath,
        string repoRoot,
        List<CodeBlock> codeBlocks)
    {
        foreach (var line in rawContent.Split('\n'))
        {
            var trimmed = line.TrimStart();
            if (!trimmed.StartsWith("[!code-", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var match = CodeIncludePattern().Match(trimmed);
            if (!match.Success)
            {
                continue;
            }

            var language = match.Groups[1].Value;
            var label = match.Groups[2].Value;
            var relativePath = match.Groups[3].Value;
            var regionName = match.Groups[4].Success ? match.Groups[4].Value : null;

            var docDir = Path.GetDirectoryName(docFilePath);
            if (docDir is null)
            {
                continue;
            }

            var resolvedPath = Path.GetFullPath(Path.Combine(docDir, relativePath));

            if (!resolvedPath.StartsWith(repoRoot, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (!File.Exists(resolvedPath))
            {
                continue;
            }

            if (!TryReadFileText(resolvedPath, out var sourceContent))
            {
                continue;
            }

            var code = regionName is not null
                ? ExtractNamedRegion(sourceContent, regionName)
                : sourceContent;

            if (code is not null && code.Length > 0)
            {
                codeBlocks.Add(new CodeBlock(
                    Language: string.IsNullOrEmpty(language) ? null : language,
                    Code: code.TrimEnd(),
                    PrecedingHeading: label.Length > 0 ? label : null));
            }
        }
    }

    internal static string? ExtractNamedRegion(string sourceContent, string regionName)
    {
        var lines = sourceContent.Split('\n');
        var sb = new StringBuilder();
        var inRegion = false;
        var regionTag = $"#region {regionName}";
        var docFxOpen = $"<{regionName}>";
        var docFxClose = $"</{regionName}>";

        foreach (var line in lines)
        {
            var trimmed = line.TrimStart();

            if (!inRegion)
            {
                if (trimmed.StartsWith(regionTag, StringComparison.OrdinalIgnoreCase)
                    || trimmed.Contains(docFxOpen, StringComparison.Ordinal))
                {
                    inRegion = true;
                    continue;
                }
            }
            else
            {
                if (trimmed.StartsWith("#endregion", StringComparison.OrdinalIgnoreCase)
                    || trimmed.Contains(docFxClose, StringComparison.Ordinal))
                {
                    break;
                }

                sb.AppendLine(line);
            }
        }

        return sb.Length > 0 ? sb.ToString().TrimEnd() : null;
    }

    private static bool TryReadFileText(string path, out string content)
    {
        content = "";
        if (!File.Exists(path))
        {
            return false;
        }

        try
        {
            content = File.ReadAllText(path);
            return true;
        }
        catch (IOException)
        {
            return false;
        }
        catch (UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static string TruncateContent(string content, int maxChars)
    {
        if (content.Length <= maxChars)
        {
            return content;
        }

        var truncated = content[..maxChars];
        var lastNewline = truncated.LastIndexOf('\n');
        return lastNewline > maxChars / 2
            ? truncated[..lastNewline] + "\n[truncated]"
            : truncated + "\n[truncated]";
    }

    // [text](xref:uid) or (xref:uid)
    [GeneratedRegex(@"\[([^\]]+)\]\(xref:[^\)]+\)|\(xref:([^\)]+)\)", RegexOptions.Compiled)]
    private static partial Regex XrefPattern();

    // [!code-lang[label](path?name=region)]
    [GeneratedRegex(@"\[!code-(\w+)\[([^\]]*)\]\(([^?)]+)(?:\?name=([^)]+))?\)\]", RegexOptions.Compiled)]
    private static partial Regex CodeIncludePattern();

    private sealed record IndexedDocsEntry(
        string FilePath,
        string RelativePath,
        string FileName,
        string Directory,
        string? Uid,
        string? Title,
        List<string> Headings,
        List<DocSection> Sections,
        string Content,
        List<CodeBlock> CodeBlocks);

    internal sealed record CodeBlock(
        string? Language,
        string Code,
        string? PrecedingHeading);

    internal sealed record DocSection(
        string Heading,
        string Content);
}

public sealed record DocsEntry(
    string FilePath,
    string RelativePath,
    string FileName,
    string Directory,
    string Content,
    string? RepoRoot = null);

public sealed record DocsSearchResult(
    string FileName,
    string Heading,
    string Excerpt,
    int Score);

public sealed record DocsCodeExample(
    string FileName,
    string Language,
    string Code,
    string Context);
