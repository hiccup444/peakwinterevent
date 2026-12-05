using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using static PeakWinterEvent.WinterLuggageItems;

namespace PeakWinterEvent
{
    internal static class UglyChristmasSweater
    {
        private const int Pockets = 2;
        private static readonly Dictionary<CharacterBackpackHandler, UglySweaterOutfit> outfits = new Dictionary<CharacterBackpackHandler, UglySweaterOutfit>();

        internal static void Configure(Item item)
        {
            var pack = (Backpack)item;
            pack.slotCount = Pockets;
            pack.backpackType = BackpackSlot.BackpackType.Fannypack;
            item.carryWeight = 2;
            UglySweaterArt.Configure(pack);
        }

        private static bool Wearing(Character character)
        {
            if (!character || !character.IsPlayerControlled || !character.refs.view ||
                !PlayerHandler.TryGetPlayer(character.refs.view.OwnerActorNr, out var player) || !IsSweater(player.backpackSlot?.prefab)) return false;
            var selected = character.refs.items.currentSelectedSlot;
            return !selected.IsSome || selected.Value != 3;
        }

        [HarmonyPatch(typeof(CharacterAfflictions), nameof(CharacterAfflictions.AddStatus))]
        private static class BundleUp
        {
            private static void Prefix(CharacterAfflictions __instance, CharacterAfflictions.STATUSTYPE statusType, ref float amount)
            {
                if (statusType == CharacterAfflictions.STATUSTYPE.Cold && amount > 0f && SweaterEnabled && Wearing(__instance.character)) amount *= .25f;
            }
        }

        [HarmonyPatch(typeof(BackpackSlot), nameof(BackpackSlot.GetPrefabName))]
        private static class EquippedItem
        {
            private static bool Prefix(BackpackSlot __instance, ref string __result)
            {
                if (!IsSweater(__instance.prefab)) return true;
                __result = __instance.prefab.name;
                return false;
            }
        }

        // PEAK serializes four slots for every pack, even for the two-pocket belt.
        private static bool PocketOpen(ItemInstanceData data, byte slot)
        {
            return slot < Pockets && (data == null || !data.TryGetDataEntry<BackpackData>(DataEntryKey.BackpackData, out var pack) || pack.itemSlots[slot].IsEmpty());
        }

        [HarmonyPatch]
        private static class LoosePockets
        {
            private static IEnumerable<System.Reflection.MethodBase> TargetMethods()
            {
                yield return AccessTools.Method(typeof(Backpack), nameof(Backpack.Stash));
                yield return AccessTools.Method(typeof(Backpack), nameof(Backpack.RPCAddItemToBackpack));
            }
            private static bool Prefix(Backpack __instance, byte backpackSlotID) => !IsSweater(__instance) || PocketOpen(__instance.data, backpackSlotID);
        }

        [HarmonyPatch]
        private static class WornPockets
        {
            private static IEnumerable<System.Reflection.MethodBase> TargetMethods()
            {
                yield return AccessTools.Method(typeof(CharacterBackpackHandler), nameof(CharacterBackpackHandler.StashInBackpack));
                yield return AccessTools.Method(typeof(CharacterBackpackHandler), nameof(CharacterBackpackHandler.RPCAddItemToCharacterBackpack));
            }
            private static bool Prefix(CharacterBackpackHandler __instance, byte backpackSlotID)
            {
                var slot = __instance.character.player.backpackSlot;
                return !IsSweater(slot.prefab) || PocketOpen(slot.data, backpackSlotID);
            }
        }

        [HarmonyPatch(typeof(BackpackWheel), nameof(BackpackWheel.InitWheel))]
        private static class PocketWheel
        {
            private static void Prefix(BackpackReference bp, ref int slotCount)
            {
                var item = bp.type == BackpackReference.BackpackType.Item ? bp.view.GetComponent<Backpack>() : bp.view.GetComponent<Character>().player.backpackSlot.prefab;
                if (IsSweater(item)) slotCount = Pockets;
            }
        }

        [HarmonyPatch(typeof(BackpackWheelSlice), nameof(BackpackWheelSlice.InitPickupBackpack))]
        private static class RadialIcon
        {
            private static void Postfix(BackpackWheelSlice __instance, BackpackReference backpack)
            {
                if (backpack.TryGetBackpackItem(out var item) && IsSweater(item)) __instance.image.texture = item.UIData.GetIcon();
            }
        }

        [HarmonyPatch(typeof(BackpackWheel), nameof(BackpackWheel.Hover))]
        private static class WearLabel
        {
            private static void Postfix(BackpackWheel __instance, BackpackWheelSlice.SliceData sliceData)
            {
                if (sliceData.isBackpackWear && sliceData.backpackReference.TryGetBackpackItem(out var item) && IsSweater(item))
                    __instance.chosenItemText.text = LocalizedText.GetText("WEAR").Replace("#", item.GetName());
            }
        }

        [HarmonyPatch(typeof(BackpackOnBackVisuals), nameof(BackpackOnBackVisuals.GetName))]
        private static class WornName
        {
            private static void Postfix(BackpackOnBackVisuals __instance, ref string __result)
            {
                var item = __instance.character.player.backpackSlot.prefab;
                if (IsSweater(item)) __result = LocalizedText.GetText("SOMEONESPACK").Replace("@", item.GetName()).Replace("#", __instance.character.characterName);
            }
        }

        [HarmonyPatch(typeof(CharacterBackpackHandler), nameof(CharacterBackpackHandler.LateUpdate))]
        private static class Dress
        {
            private static void Postfix(CharacterBackpackHandler __instance)
            {
                var character = __instance.character;
                if (!Wearing(character))
                {
                    if (outfits.TryGetValue(__instance, out var old)) { outfits.Remove(__instance); if (old) old.Remove(); }
                    return;
                }
                if (!outfits.TryGetValue(__instance, out var outfit))
                {
                    var body = character.refs.mainRenderer;
                    if (!body || !body.sharedMesh) return;
                    outfit = __instance.gameObject.AddComponent<UglySweaterOutfit>();
                    outfits.Add(__instance, outfit);
                    outfit.Fit(body, __instance.fannypackVisuals);
                }
                outfit.Show(character);
            }
        }

        internal static void Forget(CharacterBackpackHandler owner, UglySweaterOutfit outfit)
        {
            if (!ReferenceEquals(owner, null) && outfits.TryGetValue(owner, out var current) && ReferenceEquals(current, outfit)) outfits.Remove(owner);
        }

        internal static void Reset()
        {
            foreach (var outfit in new List<UglySweaterOutfit>(outfits.Values)) if (outfit) outfit.Remove();
            outfits.Clear();
            UglySweaterArt.Reset();
        }
    }
}



