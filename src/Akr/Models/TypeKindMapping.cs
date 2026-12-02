namespace Akr.Models;

public static class TypeKindMapping
{
    public static TypeKind FromText(string text) => text switch
    {
        "class" => TypeKind.Class,
        "struct" => TypeKind.Struct,
        "interface" => TypeKind.Interface,
        "record" => TypeKind.Record,
        _ => throw new ArgumentOutOfRangeException(nameof(text), text, null),
    };

    public static string ToText(this TypeKind kind) => kind switch
    {
        TypeKind.Class => "class",
        TypeKind.Struct => "struct",
        TypeKind.Interface => "interface",
        TypeKind.Record => "record",
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
    };
}
