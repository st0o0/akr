namespace Akr.Models;

/// <summary>Category of a TestKit helper method. The values ascend in the alphabetical order of their headings, which is the order the groups are printed in.</summary>
public enum TestKitHelperCategory
{
    Unknown = 0,
    Assert = 1,
    Await = 2,
    Creation = 3,
    DeathWatch = 4,
    Expect = 5,
    Other = 6,
    TimingAndInterception = 7,
}
