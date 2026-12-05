using System.Collections.Generic;
using System.IO;
using HarmonyLib;
using UnityEngine;

namespace PeakWinterEvent
{
    [HarmonyPatch]
    internal static class HolidayItemIcons
    {
        private static readonly Dictionary<string, Texture2D> icons = new Dictionary<string, Texture2D>();

        private static string Portrait(string name, WinterFeatures flags)
        {
            switch (name)
            {
                case "Bing Bong" when (flags & WinterFeatures.BingBongHat) != 0: return "BingBong";
                case "Ancient Idol" when (flags & WinterFeatures.IdolHat) != 0: return "AncientIdol";
                case "Marshmallow" when (flags & WinterFeatures.WinterReskins) != 0: return "Marshmallow";
                case "Chain Launcher" when (flags & WinterFeatures.WinterReskins) != 0: return "ChainLauncher";
                default: return null;
            }
        }

        [HarmonyPatch(typeof(Item.ItemUIData), nameof(Item.ItemUIData.GetIcon)), HarmonyPostfix]
        private static void DisplayIcon(Item.ItemUIData __instance, ref Texture2D __result)
        {
            if (__result != __instance.icon) return;
            var name = Portrait(__instance.itemName, WinterDecor.ActiveFeatures);
            if (name == null) return;
            if (!icons.TryGetValue(name, out var portrait))
            {
                using var resource = typeof(HolidayItemIcons).Assembly.GetManifestResourceStream("PeakWinterEvent.HolidayIcons." + name);
                if (resource == null) return;
                using var data = new MemoryStream();
                resource.CopyTo(data);
                portrait = new Texture2D(2, 2, TextureFormat.RGBA32, true)
                {
                    name = "Winter " + name + " icon", wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave
                };
                if (!ImageConversion.LoadImage(portrait, data.ToArray(), true))
                {
                    Object.Destroy(portrait);
                    return;
                }
                icons.Add(name, portrait);
            }
            __result = portrait;
        }

        [HarmonyPatch(typeof(InventoryItemUI), nameof(InventoryItemUI.SetItem)), HarmonyPostfix]
        private static void RefreshSlot(InventoryItemUI __instance, ItemSlot slot)
        {
            if (__instance.isBackpack || !__instance.icon || slot == null || !slot.prefab ||
                Portrait(slot.prefab.UIData.itemName, WinterFeatures.All) == null) return;
            var icon = slot.prefab.UIData.GetIcon();
            if (__instance.icon.texture != icon) __instance.icon.texture = icon;
        }

        internal static void Unload()
        {
            foreach (var icon in icons.Values) if (icon) Object.Destroy(icon);
            icons.Clear();
        }
    }
}
