namespace Akr.Models;

public static class StageCategoryMapping
{
    public static string ToText(this StageCategory category) => category switch
    {
        StageCategory.Source => "Source",
        StageCategory.Flow => "Flow",
        StageCategory.Sink => "Sink",
        StageCategory.FanIn => "Fan-In",
        StageCategory.FanOut => "Fan-Out",
        StageCategory.Custom => "Custom",
        _ => throw new ArgumentOutOfRangeException(nameof(category), category, null),
    };
}
