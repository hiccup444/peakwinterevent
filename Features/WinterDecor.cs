using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace PeakWinterEvent
{
    internal static class WinterDecor
    {
        private static readonly List<GameObject> airport = new List<GameObject>();
        private static readonly HashSet<Luggage> openedCases = new HashSet<Luggage>();
        private static readonly List<Luggage> cases = new List<Luggage>();
        private static readonly List<Item> items = new List<Item>();
        private static int caseIndex, itemIndex;
        private static Scene scene;
        private static WinterFeatures flags;
        internal static WinterFeatures ActiveFeatures => flags;
        private static float nextScan;
        private static Transform airportMap;

        internal static void Apply(Scene activeScene, WinterFeatures settings)
        {
            scene = activeScene;
            flags = settings;
            if (scene.name == "Airport" && (flags & (WinterFeatures.ChristmasAirport | WinterFeatures.GiftLuggage)) != 0)
                foreach (var root in scene.GetRootGameObjects())
                    if (root.name == "Map")
                    {
                        if ((flags & WinterFeatures.ChristmasAirport) != 0)
                        {
                            HolidayAirport.Begin();
                            airportMap = root.transform;
                        }
                        var terminal = root.transform.Find("BL_Airport");
                        if (terminal && (flags & WinterFeatures.GiftLuggage) != 0)
                            foreach (Transform prop in terminal) Refresh(prop);
                        break;
                    }
            if (scene.name == "Airport" && (flags & WinterFeatures.GiftLuggage) != 0)
                HolidayItemSkins.PreloadAncientCase();
            nextScan = 0f;
        }

        internal static void Tick()
        {
            if (airportMap && HolidayAirport.Ready())
            {
                HolidayAirport.Build(airportMap, airport);
                airportMap = null;
            }
            if (caseIndex == cases.Count && itemIndex == items.Count)
            {
                if (flags == WinterFeatures.None || Time.unscaledTime < nextScan) return;
                nextScan = Time.unscaledTime + .7f;
                cases.Clear();
                items.Clear();
                caseIndex = itemIndex = 0;
                if ((flags & WinterFeatures.GiftLuggage) != 0)
                {
                    cases.AddRange(Luggage.ALL_LUGGAGE);
                    cases.AddRange(openedCases);
                }
                if ((flags & (WinterFeatures.BingBongHat | WinterFeatures.IdolHat | WinterFeatures.WinterReskins)) != 0)
                    items.AddRange(Item.ALL_ITEMS);
            }
            double until = Time.realtimeSinceStartupAsDouble + .001;
            while (caseIndex < cases.Count)
            {
                Refresh(cases[caseIndex++]);
                if (Time.realtimeSinceStartupAsDouble >= until) return;
            }
            while (itemIndex < items.Count)
            {
                Refresh(items[itemIndex++]);
                if (Time.realtimeSinceStartupAsDouble >= until) return;
            }
        }

        internal static void Refresh(Component component)
        {
            if (!component || flags == WinterFeatures.None || !component.gameObject.activeInHierarchy ||
                HolidayItemSkins.IsApplied(component)) return;

            if (component is Luggage luggage)
            {
                if ((flags & WinterFeatures.GiftLuggage) != 0 && luggage.gameObject.scene == scene)
                    HolidayItemSkins.ApplyLuggage(luggage);
            }
            else if (component is Transform scenery && scene.name == "Airport" && scenery.gameObject.scene == scene &&
                (flags & WinterFeatures.GiftLuggage) != 0 && scenery.parent && scenery.parent.name == "BL_Airport")
            {
                switch (scenery.name)
                {
                    case "LuggageSmall":
                    case "LuggageSmall (2)":
                    case "LuggageBig":
                    case "LuggageBig (1)":
                    case "LuggageBig (2)":
                    case "LuggageEpic":
                        if (scenery.TryGetComponent<Luggage>(out var interactive)) Refresh(interactive);
                        else HolidayItemSkins.ApplyLuggage(scenery, scenery.name.Split(' ')[0]);
                        break;
                }
            }
            else if (component is Item item)
            {
                string name = item.UIData?.itemName;
                if ((flags & WinterFeatures.IdolHat) != 0 && name == "Ancient Idol")
                    HolidayItemSkins.ApplyHat(item, true);
                else if ((flags & WinterFeatures.BingBongHat) != 0 && name == "Bing Bong")
                    HolidayItemSkins.ApplyHat(item, false);
                else if ((flags & WinterFeatures.WinterReskins) != 0 && name == "Marshmallow")
                    HolidaySkewers.Refresh(item);
            }
        }

        [HarmonyPatch(typeof(Item), nameof(Item.OnEnable))]
        private static class ItemEnabled
        {
            private static void Postfix(Item __instance) => Refresh(__instance);
        }

        [HarmonyPatch(typeof(Luggage), nameof(Luggage.Awake))]
        private static class CaseSpawned
        {
            private static void Postfix(Luggage __instance) => Refresh(__instance);
        }

        // PEAK removes an opened case from ALL_LUGGAGE while its model is still in the level.
        [HarmonyPatch(typeof(Luggage), nameof(Luggage.OpenLuggageRPC))]
        private static class CaseOpened
        {
            private static void Postfix(Luggage __instance) => openedCases.Add(__instance);
        }

        [HarmonyPatch(typeof(Luggage), nameof(Luggage.OnDestroy))]
        private static class CaseRemoved
        {
            private static void Prefix(Luggage __instance) => openedCases.Remove(__instance);
        }

        internal static void Reset()
        {
            airportMap = null;
            flags = WinterFeatures.None;
            cases.Clear();
            items.Clear();
            caseIndex = itemIndex = 0;
            HolidaySkewers.Reset();
            HolidayItemSkins.Reset();
            foreach (var go in airport)
                if (go)
                {
                    go.SetActive(false);
                    Object.Destroy(go);
                }
            airport.Clear();
        }
    }
}
