namespace Akr.Models;

public static class TestKitHelperCategoryMapping
{
    public static string ToText(this TestKitHelperCategory category) => category switch
    {
        TestKitHelperCategory.Assert => "Assert",
        TestKitHelperCategory.Await => "Await (polling and waiting)",
        TestKitHelperCategory.Creation => "Creation",
        TestKitHelperCategory.DeathWatch => "Death watch",
        TestKitHelperCategory.Expect => "Expect (message assertions)",
        TestKitHelperCategory.Other => "Other",
        TestKitHelperCategory.TimingAndInterception => "Timing and interception",
        _ => throw new ArgumentOutOfRangeException(nameof(category), category, null),
    };
}
