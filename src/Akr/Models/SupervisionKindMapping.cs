namespace Akr.Models;

public static class SupervisionKindMapping
{
    public static string ToText(this SupervisionKind kind) => kind switch
    {
        SupervisionKind.Override => "override",
        SupervisionKind.Default => "default",
        SupervisionKind.Usage => "usage",
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
    };
}
