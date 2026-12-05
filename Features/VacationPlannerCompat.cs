using System;
using BepInEx.Bootstrap;
using ExitGames.Client.Photon;
using HarmonyLib;

namespace PeakWinterEvent
{
    internal static class VacationPlannerCompat
    {
        internal const string PluginId = "com.github.strangebasis.VacationPlanner";

        internal static void Apply(Harmony harmony)
        {
            if (!Chainloader.PluginInfos.TryGetValue(PluginId, out var planner) || !planner.Instance ||
                planner.Metadata.Version != new Version(2, 2, 0)) return;
            try
            {
                var sync = planner.Instance.GetType().Assembly.GetType("VacationPlanner.NetworkSync");
                var callback = sync?.GetMethod("OnRoomPropertiesUpdate", new[] { typeof(Hashtable) });
                if (callback != null && callback.DeclaringType == sync)
                    harmony.Patch(callback, prefix: new HarmonyMethod(typeof(VacationPlannerCompat), nameof(ShouldTally)));
            }
            catch (Exception ex) { WinterPlugin.Log.LogWarning($"VacationPlanner vote optimization unavailable: {ex.Message}"); }
        }

        // Even on the mountain, 2.2.0 searches for the airport sign after every room update.
        private static bool ShouldTally(Hashtable __0)
        {
            if (__0 == null || __0.Count == 0) return true;
            foreach (var entry in __0)
                if (!(entry.Key is string key) || !key.StartsWith("hiccup.winter.", StringComparison.Ordinal)) return true;
            return false;
        }
    }
}
