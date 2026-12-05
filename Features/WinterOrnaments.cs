using HarmonyLib;
using Peak;
using UnityEngine;
using Object = UnityEngine.Object;

namespace PeakWinterEvent
{
    [HarmonyPatch]
    internal static class WinterOrnaments
    {
        private static bool enabled;
        private static readonly string[] meshNames = { "Medallion_Bird", "Medallion_Goat", "Medallion_Turtle", "Medallion_BingBong" };

        internal static void Apply(bool selected)
        {
            if (!selected) { Reset(); return; }
            if (enabled) return;
            enabled = true;
            foreach (var amulet in Object.FindObjectsByType<AmuletBase>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                Dress(amulet, amulet.amuletIndex);
            foreach (var item in Object.FindObjectsByType<FakeItem>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                Dress(item, Index(item.itemName));
        }

        private static int Index(string key)
        {
            switch (key)
            {
                case "AMULET_DOUBLEJUMP": case "NAME_AMULET_DOUBLEJUMP": return 0;
                case "AMULET_INFINITESTAM": case "NAME_AMULET_INFINITESTAM": return 1;
                case "AMULET_HEALING": case "NAME_AMULET_HEALING": return 2;
                case "AMULET_CLONE": case "NAME_AMULET_CLONE": return 3;
                default: return -1;
            }
        }

        private static void Dress(Component owner, int index)
        {
            if (!enabled || index < 0 || index >= meshNames.Length) return;
            var filter = owner.transform.Find(meshNames[index])?.GetComponent<MeshFilter>();
            if (!filter || !filter.sharedMesh || !filter.TryGetComponent<MeshRenderer>(out var renderer)) return;
            if (!filter.TryGetComponent<WinterOrnamentSkin>(out var skin))
                skin = filter.gameObject.AddComponent<WinterOrnamentSkin>();
            skin.Apply(filter, renderer, index);
        }

        internal static void Reset()
        {
            if (!enabled) return;
            enabled = false;
            foreach (var skin in Object.FindObjectsByType<WinterOrnamentSkin>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                skin.Release();
            WinterOrnamentArt.Release();
        }

        [HarmonyPatch(typeof(AmuletBase), nameof(AmuletBase.Start)), HarmonyPostfix]
        private static void Spawned(AmuletBase __instance) => Dress(__instance, __instance.amuletIndex);

        [HarmonyPatch(typeof(FakeItem), nameof(FakeItem.Awake)), HarmonyPostfix]
        private static void PedestalSpawned(FakeItem __instance)
        {
            if (enabled) Dress(__instance, Index(__instance.itemName));
        }

        [HarmonyPatch(typeof(LocalizedText), nameof(LocalizedText.GetText), typeof(string), typeof(bool)), HarmonyPostfix]
        private static void ItemTitle(string id, ref string __result)
        {
            if (!enabled || id == null || !id.StartsWith("NAME_AMULET_", System.StringComparison.Ordinal)) return;
            int index = Index(id);
            if (index >= 0) __result = WinterOrnamentArt.Titles[index];
        }

        [HarmonyPatch(typeof(Item.ItemUIData), nameof(Item.ItemUIData.GetIcon)), HarmonyPostfix]
        private static void ItemIcon(Item.ItemUIData __instance, ref Texture2D __result)
        {
            if (!enabled) return;
            int index = Index(__instance.itemName);
            if (index >= 0) __result = WinterOrnamentArt.Icon(index);
        }

        [HarmonyPatch(typeof(InventoryItemUI), nameof(InventoryItemUI.SetItem)), HarmonyPostfix]
        private static void RefreshCachedIcon(InventoryItemUI __instance, ItemSlot slot)
        {
            // Occupied hotbar slots cache their icons.
            if (__instance.isBackpack || slot == null || !slot.prefab || Index(slot.prefab.UIData.itemName) < 0) return;
            var texture = slot.prefab.UIData.GetIcon();
            if (__instance.icon.texture != texture) __instance.icon.texture = texture;
        }
    }

    internal sealed class WinterOrnamentSkin : MonoBehaviour
    {
        private MeshFilter filter;
        private MeshRenderer body;
        private Mesh oldMesh, ornamentMesh;
        private Material[] oldMaterials;
        private Material enamel;

        internal void Apply(MeshFilter target, MeshRenderer renderer, int index)
        {
            if (filter) return;
            var original = target.sharedMesh;
            var fitted = WinterOrnamentArt.Fit(index, original);
            var material = WinterOrnamentArt.Material;
            filter = target;
            body = renderer;
            oldMesh = original;
            oldMaterials = body.sharedMaterials;
            ornamentMesh = fitted;
            enamel = material;
            filter.sharedMesh = fitted;
            body.sharedMaterials = new[] { material };
        }

        internal void Release()
        {
            if (filter && filter.sharedMesh == ornamentMesh) filter.sharedMesh = oldMesh;
            if (body && body.sharedMaterial == enamel) body.sharedMaterials = oldMaterials;
            filter = null;
            body = null;
            oldMesh = ornamentMesh = null;
            oldMaterials = null;
            enamel = null;
        }
    }
}
