using System.IO.Abstractions.TestingHelpers;
using Akr.Models;
using Akr.Tools;

namespace Akr.Tests.Tools;

public sealed class StreamStagesToolTests
{
    private const string TestRoot = "C:/test";
    private readonly MockFileSystem _fs = new();
    private readonly StreamTools _tools;

    public StreamStagesToolTests()
    {
        _tools = new StreamTools(new FileService(_fs), null!);

        WriteFile("Akka.Streams/Implementation/Stages.cs", """
            namespace Akka.Streams.Implementation;
            internal sealed class Selecter<TIn, TOut> : GraphStage<FlowShape<TIn, TOut>>
            {
            }
            internal sealed class Buffer<T> : SimpleLinearGraphStage<T>
            {
            }
            internal sealed class Tick<T> : GraphStage<SourceShape<T>>
            {
            }
            internal sealed class ForEach<T> : GraphStageWithMaterializedValue<SinkShape<T>, Task>
            {
            }
            internal sealed class Merge<T> : GraphStage<UniformFanInShape<T, T>>
            {
            }
            internal sealed class Broadcast<T> : GraphStage<UniformFanOutShape<T, T>>
            {
            }
            internal sealed class Weird : GraphStage<BidiShape<int, int, int, int>>
            {
            }
            internal sealed class NotAStage : ActorBase
            {
            }
            """);

        WriteFile("Other/Unrelated.cs", """
            internal sealed class Hidden<T> : GraphStage<FlowShape<T, T>>
            {
            }
            """);
    }

    private IReadOnlyList<StageInfo> Find(string? filter = null) => _tools.FindStages([TestRoot], filter);

    [Fact]
    public void GraphStage_with_FlowShape_is_Flow()
    {
        Assert.Contains(Find(), s => s == new StageInfo("Selecter<TIn, TOut>", StageCategory.Flow));
    }

    [Fact]
    public void SimpleLinearGraphStage_is_Flow()
    {
        Assert.Contains(Find(), s => s == new StageInfo("Buffer<T>", StageCategory.Flow));
    }

    [Fact]
    public void Source_and_Sink_shapes_are_classified()
    {
        var all = Find();

        Assert.Contains(all, s => s == new StageInfo("Tick<T>", StageCategory.Source));
        Assert.Contains(all, s => s == new StageInfo("ForEach<T>", StageCategory.Sink));
    }

    [Fact]
    public void Fan_shapes_are_classified()
    {
        var all = Find();

        Assert.Contains(all, s => s == new StageInfo("Merge<T>", StageCategory.FanIn));
        Assert.Contains(all, s => s == new StageInfo("Broadcast<T>", StageCategory.FanOut));
    }

    [Fact]
    public void Unknown_shape_is_Custom()
    {
        Assert.Contains(Find(), s => s == new StageInfo("Weird", StageCategory.Custom));
    }

    [Fact]
    public void Filter_matches_name_or_category_case_insensitively()
    {
        var byName = Find("broadcast");
        Assert.Equal("Broadcast<T>", Assert.Single(byName).Name);

        var byCategory = Find("fan-in");
        Assert.Equal("Merge<T>", Assert.Single(byCategory).Name);
    }

    [Fact]
    public void Non_stage_classes_and_non_streams_paths_are_excluded()
    {
        var all = Find();

        Assert.DoesNotContain(all, s => s.Name.StartsWith("NotAStage", StringComparison.Ordinal));
        Assert.DoesNotContain(all, s => s.Name.StartsWith("Hidden", StringComparison.Ordinal));
    }

    [Fact]
    public void Format_groups_by_category()
    {
        var output = StreamTools.Format(Find("Tick"), "Tick");

        Assert.Contains("Source:", output);
        Assert.Contains("  Tick<T>", output);
        Assert.Contains("matching filter: X", StreamTools.Format([], "X"));
    }

    private void WriteFile(string relativePath, string content)
    {
        var fullPath = _fs.Path.Combine(TestRoot, relativePath);
        _fs.Directory.CreateDirectory(_fs.Path.GetDirectoryName(fullPath)!);
        _fs.File.WriteAllText(fullPath, content);
    }
}
