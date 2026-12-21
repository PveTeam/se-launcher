using System.Reflection;
using HarmonyLib;

namespace CringeLauncher.Patches;

[HarmonyPatch(typeof(DelegateExtensions), nameof(DelegateExtensions.GetInvocationList))]
internal static class DelegateExtensionsPatch
{
    private static bool Prefix(MulticastDelegate? @delegate, List<Delegate> result)
    {
        if (@delegate is null)
            throw new TargetException("Non-static field requires a target.");
        
        foreach (var d in Delegate.EnumerateInvocationList(@delegate)) 
            result.Add(d);

        return false;
    }
}
