using HarmonyLib;
using Il2CppRootMotion.FinalIK;

namespace FBTMod.IK;

[HarmonyPatch(typeof(VRIK), "UpdateSolver")]
internal static class VrikSolverPatch
{
    public static event Action<IntPtr>? Solving;
    public static event Action<IntPtr>? Solved;

    [HarmonyPrefix]
    internal static void Prefix(VRIK __instance)
    {
        try
        {
            Solving?.Invoke(__instance.Pointer);
        }
#pragma warning disable CA1031 // An exception escaping into the game's native update would crash it.
        catch (Exception e)
#pragma warning restore CA1031
        {
            Logger.Error("FBT: error before VRIK solve: " + e.Message);
        }
    }

    [HarmonyPostfix]
    internal static void Postfix(VRIK __instance)
    {
        try
        {
            Solved?.Invoke(__instance.Pointer);
        }
#pragma warning disable CA1031 // An exception escaping into the game's native update would crash it.
        catch (Exception e)
#pragma warning restore CA1031
        {
            Logger.Error("FBT: error after VRIK solve: " + e.Message);
        }
    }
}
