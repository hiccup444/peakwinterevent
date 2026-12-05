using System;
using System.Collections.Generic;
using PEAKLib.Core;
using PEAKLib.Items;
using PEAKLib.UI;
using UnityEngine;
using Object = UnityEngine.Object;

namespace PeakWinterEvent
{
    internal static class WinterLuggageItems
    {
        private static readonly SpawnPool[] LuggagePools = {
            SpawnPool.LuggageBeach, SpawnPool.LuggageJungle, SpawnPool.LuggageRoots, SpawnPool.LuggageTundra,
            SpawnPool.LuggageMesa, SpawnPool.LuggageCaldera, SpawnPool.LuggageGloom, SpawnPool.LuggageCitadel
        };

        private static readonly Entry Cookie = new Entry("TrailMix", "HiccupWinterGingerbreadScout",
            "HICCUP_WINTER_GINGERBREAD_SCOUT", "Gingerbread Scout", "Freshly baked in a familiar shape.", Rarity.Uncommon);
        private static readonly Entry Sprig = new Entry("Compass", "HiccupWinterMistletoe",
            "HICCUP_WINTER_MISTLETOE", "Mistletoe", "Hang it on a wall to heal up to two scouts beneath it.", Rarity.Rare);
        private static readonly Entry Cake = new Entry("TrailMix", "HiccupWinterEternalFruitcake",
            "HICCUP_WINTER_ETERNAL_FRUITCAKE", "Eternal Fruitcake", "A little food. A lot to carry. Mind where you throw it.", Rarity.Uncommon);
        private static readonly Entry Sweater = new Entry("Fannypack", "HiccupWinterUglySweater",
            "HICCUP_WINTER_SWEATER", "Ugly Christmas Sweater", "Two pockets, thick wool, and absolutely no restraint.", Rarity.Rare);
        private static readonly Entry Globe = new Entry("Compass", "HiccupWinterSnowGlobe",
            "HICCUP_WINTER_SNOW_GLOBE", "Snow Globe", "Shake for a moment of shelter. Enough magic for two storms.", Rarity.Rare);

        internal static bool MistletoeEnabled => Sprig.Enabled;
        internal static bool FruitcakeEnabled => Cake.Enabled;
        internal static bool SweaterEnabled => Sweater.Enabled;
        internal static bool KeepSweaterArt => Sweater.Published;
        internal static bool KeepGlobeArt => Globe.Published;
        internal static bool IsMistletoe(Item item) => Sprig.Prefab && item && item.itemID == Sprig.Prefab.itemID;
        internal static bool IsFruitcake(Item item) => Cake.Prefab && item && item.itemID == Cake.Prefab.itemID;
        internal static bool IsSweater(Item item) => Sweater.Prefab && item && item.itemID == Sweater.Prefab.itemID;

        internal static void Register()
        {
            var database = ItemDatabase.Instance;
            if (!database || database.itemLookup == null) return;
            Cookie.Register();
            Sprig.Register();
            if (Sprig.Prefab) MistletoeItem.Listen();
            if (WinterAssets.Fruitcake != null) Cake.Register();
            Sweater.Register();
            Globe.Register();
        }

        internal static void RegisterItem(Item item, out bool published)
        {
            item.UIData.mainInteractPrompt ??= string.Empty;
            item.UIData.secondaryInteractPrompt ??= string.Empty;
            var content = new ItemContent(item);
            try { WinterPlugin.ContentOwner.Register(content); }
            finally { published = content.IsRegistered(); }
        }

        internal static void Apply(bool enabled)
        {
            Cookie.SetEnabled(enabled);
            Sprig.SetEnabled(enabled);
            Cake.SetEnabled(enabled);
            Sweater.SetEnabled(enabled);
            Globe.SetEnabled(enabled);
        }

        internal static void AddText(string key, string text)
        {
            MenuAPI.CreateLocalization(key).AddLocalization(text, LocalizedText.Language.English);
        }

        internal static void SetLuggage(Item item, bool enabled)
        {
            var database = ItemDatabase.Instance;
            if (!database || database.itemLookup == null || !database.itemLookup.TryGetValue(item.itemID, out var registered) || registered != item) return;
            var loot = item.GetComponent<LootData>();
            var pools = SpawnPool.None;
            var weights = LootData.AllSpawnWeightData;
            foreach (var pool in LuggagePools)
            {
                if (enabled) pools |= pool;
                if (weights == null) continue;
                if (!weights.TryGetValue(pool, out var entries))
                {
                    if (!enabled) continue;
                    entries = weights[pool] = new Dictionary<ushort, int>();
                }
                if (enabled) entries[item.itemID] = LootData.RarityWeights[loot.Rarity];
                else entries.Remove(item.itemID);
            }
            loot.spawnLocations = pools;
        }

        internal static void Unload()
        {
            Cookie.Unload();
            Sprig.Unload();
            Cake.Unload();
            Sweater.Unload();
            Globe.Unload();
        }

        private sealed class Entry
        {
            private readonly string stockName, prefabName, key, title, description;
            private readonly Rarity rarity;
            private GameObject root;
            internal bool Published;
            private float retryAt;
            internal Item Prefab { get; private set; }
            internal bool Enabled { get; private set; }

            internal Entry(string stockName, string prefabName, string key, string title, string description, Rarity rarity)
            {
                this.stockName = stockName;
                this.prefabName = prefabName;
                this.key = key;
                this.title = title;
                this.description = description;
                this.rarity = rarity;
            }

            internal void Register()
            {
                if (Prefab || root || Time.unscaledTime < retryAt) return;
                if (!ItemDatabase.TryGetItem(stockName, out var stock)) return;
                root = new GameObject(prefabName + " templates");
                root.SetActive(false);
                Object.DontDestroyOnLoad(root);
                try
                {
                    var item = Object.Instantiate(stock, root.transform, false);
                    item.name = prefabName;
                    item.UIData.itemName = key;
                    if (this == Cookie) GingerbreadScout.Configure(item);
                    else if (this == Sprig) MistletoeItem.Configure(item, root.transform);
                    else if (this == Cake) EternalFruitcake.Configure(item);
                    else if (this == Sweater) UglyChristmasSweater.Configure(item);
                    else SnowGlobe.Configure(item, root.transform);
                    var loot = item.GetComponent<LootData>() ?? item.gameObject.AddComponent<LootData>();
                    loot.Rarity = rarity;
                    loot.spawnLocations = SpawnPool.None;
                    loot.banInSolo = false;
                    loot.excludeFromCustomRunSelection = true;
                    loot.excludeBasedOnCustomRunSetting = false;
                    loot.useOtherItemForSpawningValidity = null;
                    loot.rarityOverrides.Clear();
                    AddText("NAME_" + key, title);
                    AddText("DESC_" + key, description);
                    RegisterItem(item, out Published);
                    Prefab = item;
                    SetLuggage(item, Enabled);
                    retryAt = 0f;
                }
                catch (Exception error)
                {
                    // PEAKLib keeps published prefabs for the lifetime of the process.
                    if (!Published) RemovePrefab();
                    if (retryAt == 0f) WinterPlugin.Log.LogError($"Could not register {title}: {error}");
                    retryAt = Time.unscaledTime + 5f;
                }
            }

            internal void SetEnabled(bool value)
            {
                if (Enabled == value) return;
                Enabled = value;
                if (Prefab) SetLuggage(Prefab, value);
            }

            internal void Unload()
            {
                SetEnabled(false);
                if (Published)
                {
                    if (this == Sprig) MistletoeItem.Reset(keepTemplate: true);
                }
                else RemovePrefab();
                retryAt = 0f;
            }

            private void RemovePrefab()
            {
                if (ReferenceEquals(root, null)) return;
                if (Prefab) SetLuggage(Prefab, false);
                LocalizedText.mainTable.Remove("NAME_" + key);
                LocalizedText.mainTable.Remove("DESC_" + key);
                if (this == Cookie) GingerbreadScout.Reset();
                else if (this == Sprig) MistletoeItem.Reset();
                else if (this == Cake) FruitcakeArt.Reset();
                if (root) Object.Destroy(root);
                Prefab = null;
                root = null;
            }
        }
    }
}
