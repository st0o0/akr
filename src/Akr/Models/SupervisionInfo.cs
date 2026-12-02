namespace Akr.Models;

public sealed record SupervisionInfo(
    string Type,
    SupervisionKind Kind,
    string Strategy,
    IReadOnlyList<string> Directives,
    string File,
    int Line);
