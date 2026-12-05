using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace PeakWinterEvent
{
    internal static class SantaScoutmaster
    {
        private static int sceneId = -1;
        private static readonly System.Reflection.FieldInfo roaming = AccessTools.Field(typeof(Scoutmaster), "AllScoutmasters");
        private static readonly Dictionary<SkinnedMeshRenderer, GameObject> outfits = new Dictionary<SkinnedMeshRenderer, GameObject>();

        internal static void Apply(Scene scene, bool on)
        {
            if (sceneId == (on ? scene.handle : -1)) return;
            Reset();
            if (!on) return;
            sceneId = scene.handle;
            var masters = roaming?.GetValue(null) as IReadOnlyList<Scoutmaster> ??
                Object.FindObjectsByType<Scoutmaster>(FindObjectsSortMode.None);
            foreach (var master in masters)
                DressRoaming(master);
            if (scene.name == "Airport")
            {
                foreach (var root in scene.GetRootGameObjects())
                    if (root.name == "scoutmaster Myres") Dress(root.transform.Find("Legs"));
            }
            else
            {
                var peak = PeakHandler.Instance;
                if (peak && peak.endCutsceneFinal && peak.endCutsceneFinal.activeInHierarchy) DressEnding(peak);
            }
        }

        private static void Dress(Transform body)
        {
            if (!body || !body.TryGetComponent<SkinnedMeshRenderer>(out var skin) || outfits.ContainsKey(skin)) return;
            try
            {
                var outfit = ScoutmasterOutfit.Wear(skin);
                if (outfit) outfits.Add(skin, outfit);
            }
            catch (Exception ex) { WinterPlugin.Log.LogError(ex); }
        }

        private static void DressRoaming(Scoutmaster master)
        {
            if (master.gameObject.scene.handle == sceneId) Dress(master.transform.Find("ScoutMaster/Body"));
        }

        private static void DressEnding(PeakHandler peak)
        {
            if (peak.gameObject.scene.handle == sceneId && peak.endCutsceneFinal)
                Dress(peak.endCutsceneFinal.transform.Find("CutsceneFinalEnding/Scout_WakeUp/ScoutMaster/Body"));
        }

        [HarmonyPatch(typeof(Scoutmaster), "OnEnable")]
        private static class Spawn
        {
            private static void Postfix(Scoutmaster __instance) => DressRoaming(__instance);
        }

        [HarmonyPatch(typeof(Scoutmaster), "OnDisable")]
        private static class Despawn
        {
            private static void Prefix(Scoutmaster __instance)
            {
                if (outfits.Count == 0) return;
                var body = __instance.transform.Find("ScoutMaster/Body");
                if (body && body.TryGetComponent<SkinnedMeshRenderer>(out var skin) && outfits.Remove(skin, out var outfit))
                    Remove(outfit);
            }
        }

        [HarmonyPatch(typeof(PeakHandler), nameof(PeakHandler.EndCutsceneFinal))]
        private static class WakeUp
        {
            private static void Postfix(PeakHandler __instance) => DressEnding(__instance);
        }

        private static void Remove(GameObject outfit)
        {
            if (!outfit) return;
            outfit.SetActive(false);
            if (outfit.TryGetComponent<ScoutmasterWardrobe>(out var wardrobe)) wardrobe.Remove();
            Object.Destroy(outfit);
        }

        internal static void Reset()
        {
            sceneId = -1;
            foreach (var outfit in outfits.Values) Remove(outfit);
            outfits.Clear();
        }
    }
}
