namespace Akr.Models;

/// <summary>Shape category of a stream stage. The declaration order is the order stages are listed in.</summary>
public enum StageCategory
{
    Unknown = 0,
    Source = 1,
    Flow = 2,
    Sink = 3,
    FanIn = 4,
    FanOut = 5,
    Custom = 6,
}
