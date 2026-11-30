// #8615 cost-model probe (local branch only, never pushed).
using System;
namespace Gum.Wireframe;
public static class CostProbe
{
    public static bool SkipRefs = Environment.GetEnvironmentVariable("CM_SKIP_REFS") == "1";
    public static bool SkipCwt = Environment.GetEnvironmentVariable("CM_SKIP_CWT") == "1";
    public static bool Count = Environment.GetEnvironmentVariable("CM_COUNT") == "1";
    public static long SetPropertyCalls, SetPropertyPlain, SetPropertyNoChange, SetPropertyUnreadable, SetPropertyDotted;
    public static long RefAudienceCalls, UpdateLayoutCalls, ApplyStateCalls, GetElementSaveCalls, AddStatesCalls;
    public static System.Collections.Generic.Dictionary<string, long> NoChangeByName = new();
    public static System.Collections.Generic.Dictionary<string, long> ChangeByName = new();
    public static System.Collections.Generic.Dictionary<string, long> Unreadable = new();
    public static void Reset() { SetPropertyCalls = SetPropertyPlain = SetPropertyNoChange = SetPropertyUnreadable = SetPropertyDotted = RefAudienceCalls = UpdateLayoutCalls = ApplyStateCalls = GetElementSaveCalls = AddStatesCalls = 0; NoChangeByName.Clear(); ChangeByName.Clear(); Unreadable.Clear(); }
}
