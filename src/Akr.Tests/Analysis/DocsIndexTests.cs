using Akr.Scanning;

namespace Akr.Tests.Analysis;

public sealed class DocsIndexTests : IDisposable
{
    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), $"akr-docs-test-{Guid.NewGuid()}");
    private readonly DocsIndex _index = new();

    public DocsIndexTests() => Directory.CreateDirectory(_tempDir);

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
        {
            Directory.Delete(_tempDir, true);
        }
    }

    private void WriteDoc(string name, string content) =>
        File.WriteAllText(Path.Combine(_tempDir, name), content);

    private void BuildIndex(params string[] fileNames)
    {
        var entries = new List<DocsEntry>();
        foreach (var name in fileNames)
        {
            var fullPath = Path.Combine(_tempDir, name);
            entries.Add(new DocsEntry(
                FilePath: fullPath,
                RelativePath: name,
                FileName: Path.GetFileNameWithoutExtension(fullPath),
                Directory: "",
                Content: File.ReadAllText(fullPath)));
        }

        _index.AddEntries(entries);
    }

    private void BuildIndexWithDirectory(params (string Name, string Directory)[] files)
    {
        var entries = new List<DocsEntry>();
        foreach (var (name, directory) in files)
        {
            var fullPath = Path.Combine(_tempDir, name);
            entries.Add(new DocsEntry(
                FilePath: fullPath,
                RelativePath: $"{directory}/{name}",
                FileName: Path.GetFileNameWithoutExtension(fullPath),
                Directory: directory,
                Content: File.ReadAllText(fullPath)));
        }

        _index.AddEntries(entries);
    }

    [Fact]
    public void Build_indexes_markdown_files()
    {
        WriteDoc("Cluster Sharding.md", "# Cluster Sharding\n\nIntro text.\n\n## Entities\n\nDetails.\n");
        WriteDoc("Remoting.md", "# Remoting\n\nSome remoting text.\n");

        BuildIndex("Cluster Sharding.md", "Remoting.md");
        var results = _index.Search("Sharding");

        var result = Assert.Single(results);
        Assert.Equal("Cluster Sharding.md", result.FileName);
        Assert.True(result.Score > 0);
    }

    [Fact]
    public void Search_returns_matches_ranked_by_relevance()
    {
        WriteDoc("Persistence.md", "# Overview\n\nNothing special.\n");
        WriteDoc("Other.md", "# Other\n\nThis mentions persistence in the body only.\n");

        BuildIndex("Persistence.md", "Other.md");
        var results = _index.Search("persistence");

        Assert.Equal(2, results.Count);
        Assert.Equal("Persistence.md", results[0].FileName);
        Assert.True(results[0].Score > results[1].Score);
    }

    [Fact]
    public void Search_returns_empty_for_no_match()
    {
        WriteDoc("Remoting.md", "# Remoting\n\nSome text.\n");

        BuildIndex("Remoting.md");

        Assert.Empty(_index.Search("zzzznotfound"));
    }

    [Fact]
    public void FindExamples_extracts_code_blocks()
    {
        WriteDoc("Streams.md", "# Streams\n\n```csharp\nvar x = 1;\n```\n");

        BuildIndex("Streams.md");
        var examples = _index.FindExamples("Streams");

        var example = Assert.Single(examples);
        Assert.Equal("csharp", example.Language);
        Assert.Contains("var x = 1;", example.Code);
        Assert.Equal("Streams", example.Context);
    }

    [Fact]
    public void FindExamples_filters_by_language()
    {
        WriteDoc("Config.md", "# Config\n\n```csharp\nvar x = 1;\n```\n\n```hocon\nakka.loglevel = DEBUG\n```\n");

        BuildIndex("Config.md");
        var examples = _index.FindExamples("Config", "hocon");

        var example = Assert.Single(examples);
        Assert.Equal("hocon", example.Language);
        Assert.Contains("akka.loglevel", example.Code);
    }

    [Fact]
    public void ExtractFrontmatter_parses_uid_and_title()
    {
        var content = "---\nuid: cluster-sharding\ntitle: Cluster Sharding Guide\n---\n\n# Cluster Sharding\n";

        var (uid, title) = DocsIndex.ExtractFrontmatter(content);

        Assert.Equal("cluster-sharding", uid);
        Assert.Equal("Cluster Sharding Guide", title);
    }

    [Fact]
    public void ExtractFrontmatter_returns_null_when_no_frontmatter()
    {
        var content = "# Just a heading\n\nBody text.\n";

        var (uid, title) = DocsIndex.ExtractFrontmatter(content);

        Assert.Null(uid);
        Assert.Null(title);
    }

    [Fact]
    public void StripFrontmatter_removes_yaml_block()
    {
        var content = "---\nuid: test\ntitle: Test\n---\n\n# Heading\n\nBody.\n";

        var stripped = DocsIndex.StripFrontmatter(content);

        Assert.StartsWith("# Heading", stripped);
        Assert.DoesNotContain("uid:", stripped);
    }

    [Fact]
    public void Search_boosts_frontmatter_uid_match()
    {
        WriteDoc("sharding.md",
            "---\nuid: cluster-sharding\ntitle: Cluster Sharding\n---\n\n# Cluster Sharding\n\nSharding content.\n");
        WriteDoc("metrics.md",
            "---\nuid: cluster-metrics\ntitle: Cluster Metrics\n---\n\n# Cluster Metrics\n\nThis mentions cluster and sharding in passing.\n");

        BuildIndex("sharding.md", "metrics.md");
        var results = _index.Search("cluster-sharding");

        Assert.True(results.Count >= 1);
        Assert.Equal("sharding.md", results[0].FileName);
    }

    [Fact]
    public void Search_boosts_frontmatter_title_match()
    {
        WriteDoc("ask.md",
            "---\nuid: ask-pattern\ntitle: Ask Pattern\n---\n\n# Ask Pattern\n\nUse Ask to query actors.\n");
        WriteDoc("receive.md",
            "---\nuid: receive-actor\ntitle: Receive Actor\n---\n\n# Receive Actor\n\nActors receive messages. You can ask the actor.\n");

        BuildIndex("ask.md", "receive.md");
        var results = _index.Search("ask pattern");

        Assert.True(results.Count >= 1);
        Assert.Equal("ask.md", results[0].FileName);
    }

    [Fact]
    public void ExtractHeadings_includes_all_levels()
    {
        var content = "# H1\n\n## H2\n\n### H3\n\n#### H4\n\nBody.\n";

        var headings = DocsIndex.ExtractHeadings(content);

        Assert.Equal(4, headings.Count);
        Assert.Equal("H1", headings[0]);
        Assert.Equal("H2", headings[1]);
        Assert.Equal("H3", headings[2]);
        Assert.Equal("H4", headings[3]);
    }

    [Fact]
    public void Search_returns_section_level_excerpts()
    {
        var content = "# Overview\n\nGeneric intro about the module.\n\n"
                      + "## Configuration\n\nSet akka.cluster.sharding.state-store-mode to ddata.\n\n"
                      + "## Entities\n\nEntity actors are managed by shards.\n";
        WriteDoc("sharding.md", content);

        BuildIndex("sharding.md");
        var results = _index.Search("state-store-mode");

        var result = Assert.Single(results);
        Assert.Contains("state-store-mode", result.Excerpt);
        Assert.Equal("Configuration", result.Heading);
    }

    [Fact]
    public void SplitIntoSections_creates_sections_per_heading()
    {
        var content = "# Title\n\nIntro.\n\n## Section A\n\nContent A.\n\n### Sub Section\n\nSub content.\n";

        var sections = DocsIndex.SplitIntoSections(content);

        Assert.Equal(3, sections.Count);
        Assert.Equal("Title", sections[0].Heading);
        Assert.Equal("Section A", sections[1].Heading);
        Assert.Equal("Sub Section", sections[2].Heading);
    }

    [Fact]
    public void FindExamples_caps_at_ten_results()
    {
        var sb = new System.Text.StringBuilder();
        sb.AppendLine("# Manyblocks");
        for (var i = 0; i < 20; i++)
        {
            sb.AppendLine($"\n```csharp\nvar x{i} = {i};\n```\n");
        }

        WriteDoc("many.md", sb.ToString());
        BuildIndex("many.md");

        var examples = _index.FindExamples("Manyblocks");

        Assert.Equal(10, examples.Count);
    }

    [Fact]
    public void FindExamples_excludes_low_scoring_pages()
    {
        WriteDoc("primary.md", "# Ask Pattern\n\n```csharp\nvar result = await actor.Ask<string>(msg);\n```\n");
        WriteDoc("tangential.md", "# Unrelated\n\nNothing about asking.\n\n```csharp\nvar y = 2;\n```\n");

        BuildIndex("primary.md", "tangential.md");
        var examples = _index.FindExamples("ask pattern");

        Assert.All(examples, e => Assert.Equal("primary.md", e.FileName));
    }

    [Fact]
    public void Phrase_matching_boosts_exact_multi_word_queries()
    {
        WriteDoc("ask-pattern.md", "# Ask Pattern\n\nThe ask pattern sends a message and awaits a reply.\n");
        WriteDoc("receive-pattern.md", "# Receive Pattern\n\nYou can ask the receive actor to do work. Use a pattern.\n");

        BuildIndex("ask-pattern.md", "receive-pattern.md");
        var results = _index.Search("ask pattern");

        Assert.True(results.Count >= 1);
        Assert.Equal("ask-pattern.md", results[0].FileName);
        if (results.Count > 1)
        {
            Assert.True(results[0].Score > results[1].Score);
        }
    }

    [Fact]
    public void Search_filters_by_category()
    {
        WriteDoc("cluster-sharding.md", "# Cluster Sharding\n\nSharding content.\n");
        WriteDoc("event-sourcing.md", "# Event Sourcing\n\nPersistence content. Also mentions cluster.\n");

        BuildIndexWithDirectory(
            ("cluster-sharding.md", "clustering"),
            ("event-sourcing.md", "persistence"));

        var clusterResults = _index.Search("cluster", category: "clustering");
        Assert.Single(clusterResults);
        Assert.Equal("clustering/cluster-sharding.md", clusterResults[0].FileName);

        var persistenceResults = _index.Search("cluster", category: "persistence");
        Assert.Single(persistenceResults);
        Assert.Equal("persistence/event-sourcing.md", persistenceResults[0].FileName);
    }

    [Fact]
    public void StripDocFxMarkup_converts_alerts()
    {
        var content = "> [!NOTE]\n> Some note text.\n> [!IMPORTANT]\n> Important stuff.\n";

        var stripped = DocsIndex.StripDocFxMarkup(content);

        Assert.Contains("> **Note:**", stripped);
        Assert.Contains("> **Important:**", stripped);
        Assert.DoesNotContain("[!NOTE]", stripped);
        Assert.DoesNotContain("[!IMPORTANT]", stripped);
    }

    [Fact]
    public void StripDocFxMarkup_removes_code_includes()
    {
        var content = "Some text.\n[!code-csharp[Main](../path/to/file.cs?name=MyRegion)]\nMore text.\n";

        var stripped = DocsIndex.StripDocFxMarkup(content);

        Assert.DoesNotContain("[!code-csharp", stripped);
        Assert.Contains("Some text.", stripped);
        Assert.Contains("More text.", stripped);
    }

    [Fact]
    public void StripDocFxMarkup_converts_xref_links()
    {
        var content = "See [Cluster Sharding](xref:cluster-sharding) for details.\nAlso (xref:persistence).\n";

        var stripped = DocsIndex.StripDocFxMarkup(content);

        Assert.Contains("Cluster Sharding", stripped);
        Assert.Contains("persistence", stripped);
        Assert.DoesNotContain("xref:", stripped);
    }

    [Fact]
    public void StripDocFxMarkup_removes_iframes()
    {
        var content = "# Title\n<iframe width=\"560\" src=\"https://youtube.com/embed/xyz\"></iframe>\nBody.\n";

        var stripped = DocsIndex.StripDocFxMarkup(content);

        Assert.DoesNotContain("<iframe", stripped);
        Assert.Contains("# Title", stripped);
        Assert.Contains("Body.", stripped);
    }

    [Fact]
    public void ResolveCodeIncludes_reads_file_from_repo()
    {
        var repoRoot = Path.Combine(_tempDir, "repo");
        var docsDir = Path.Combine(repoRoot, "docs", "articles");
        var srcDir = Path.Combine(repoRoot, "src", "Example");
        Directory.CreateDirectory(docsDir);
        Directory.CreateDirectory(srcDir);

        File.WriteAllText(
            Path.Combine(srcDir, "Sample.cs"),
            "public class Sample\n{\n    public void Run() { }\n}\n");

        var docContent = "[!code-csharp[Sample](../../src/Example/Sample.cs)]\n";
        var docPath = Path.Combine(docsDir, "test.md");
        File.WriteAllText(docPath, docContent);

        var blocks = new List<DocsIndex.CodeBlock>();
        DocsIndex.ResolveCodeIncludes(docContent, docPath, repoRoot, blocks);

        var block = Assert.Single(blocks);
        Assert.Equal("csharp", block.Language);
        Assert.Contains("public class Sample", block.Code);
    }

    [Fact]
    public void ResolveCodeIncludes_extracts_named_region()
    {
        var repoRoot = Path.Combine(_tempDir, "repo");
        var docsDir = Path.Combine(repoRoot, "docs", "articles");
        var srcDir = Path.Combine(repoRoot, "src", "Example");
        Directory.CreateDirectory(docsDir);
        Directory.CreateDirectory(srcDir);

        File.WriteAllText(
            Path.Combine(srcDir, "Sample.cs"),
            "namespace Example;\n// <MyRegion>\npublic void Target() { }\n// </MyRegion>\npublic void Other() { }\n");

        var docContent = "[!code-csharp[Sample](../../src/Example/Sample.cs?name=MyRegion)]\n";
        var docPath = Path.Combine(docsDir, "test.md");
        File.WriteAllText(docPath, docContent);

        var blocks = new List<DocsIndex.CodeBlock>();
        DocsIndex.ResolveCodeIncludes(docContent, docPath, repoRoot, blocks);

        var block = Assert.Single(blocks);
        Assert.Contains("public void Target", block.Code);
        Assert.DoesNotContain("public void Other", block.Code);
    }

    [Fact]
    public void ExtractNamedRegion_extracts_docfx_comment_tags()
    {
        var source = "using System;\n// <MyTag>\nvar inside = 1;\n// </MyTag>\nvar outside = 2;\n";

        var result = DocsIndex.ExtractNamedRegion(source, "MyTag");

        Assert.NotNull(result);
        Assert.Contains("var inside = 1;", result);
        Assert.DoesNotContain("var outside = 2;", result);
    }

    [Fact]
    public void ExtractNamedRegion_extracts_region_directive()
    {
        var source = "using System;\n#region MyRegion\nvar x = 1;\n#endregion\nvar y = 2;\n";

        var result = DocsIndex.ExtractNamedRegion(source, "MyRegion");

        Assert.NotNull(result);
        Assert.Contains("var x = 1;", result);
        Assert.DoesNotContain("var y = 2;", result);
    }

    [Fact]
    public void ExtractNamedRegion_returns_null_when_region_not_found()
    {
        var source = "using System;\nvar x = 1;\n";

        var result = DocsIndex.ExtractNamedRegion(source, "NonExistent");

        Assert.Null(result);
    }

    [Fact]
    public void Search_excerpt_is_limited_to_500_chars()
    {
        var longBody = new string('A', 1000);
        WriteDoc("long.md", $"# Long Page\n\n{longBody}\n");

        BuildIndex("long.md");
        var results = _index.Search("Long");

        var result = Assert.Single(results);
        Assert.True(result.Excerpt.Length <= 520);
    }
}
