using System;
using System.Collections.Generic;
using System.Reflection.Emit;
using HarmonyLib;
using Photon.Pun;
using Photon.Realtime;
using UnityEngine;
using Zorro.Core;
using Object = UnityEngine.Object;

namespace PeakWinterEvent
{
    internal static class WrappingPaperItem
    {
        // PEAK saves this ID in inventory slots.
        internal const ushort ItemId = 0xD7A9;
        internal const string RollName = "HiccupWinterWrappingPaper";
        internal const string RopeName = "HiccupWinterPaperRope";
        private const string RollPath = "0_Items/" + RollName;
        private const string NameKey = "HICCUP_WINTER_WRAPPING_PAPER";
        private const string PromptKey = "HICCUP_WINTER_WRAP";
        private static GameObject templates;
        private static GameObject ropePrefab;
        private static ItemDatabase database;
        private static bool collisionReported;
        private static float feedingDuration;
        internal static Item Roll { get; private set; }
        internal static bool Enabled { get; private set; }

        internal static bool IsRoll(Item item) => Roll && item && item.itemID == ItemId;

        private const string PaidRoll = "hiccup.winter.paper.used/";
        private static readonly ReceiptChanges receipts = new ReceiptChanges(PaidRoll);
        private static readonly List<(string key, string token, Guid roll)> claims = new List<(string, string, Guid)>();
        private static Room receiptRoom;
        internal static string ReceiptKey(Guid id) => PaidRoll + id.ToString("N");
        private static string paidKey, paidToken;
        private static float retryPaymentAt;

        internal static void SettleReceipts(Room room)
        {
            if (room == null) return;
            if (paidKey != null)
            {
                if (Equals(room.CustomProperties[paidKey], paidToken))
                {
                    if (Time.unscaledTime >= retryPaymentAt) ConfirmPayment(room);
                    return;
                }
                paidKey = paidToken = null;
            }
            var scout = Character.localCharacter;
            if (!scout || !scout.data) return;
            if (!ReferenceEquals(receiptRoom, room) || receipts.Dirty)
            {
                receiptRoom = room;
                receipts.Dirty = false;
                claims.Clear();
                foreach (var property in room.CustomProperties)
                    if (property.Key is string key && key.StartsWith(PaidRoll, StringComparison.Ordinal) &&
                        property.Value is string token && Guid.TryParseExact(token, "N", out _) &&
                        Guid.TryParseExact(key.Substring(PaidRoll.Length), "N", out var guid))
                        claims.Add((key, token, guid));
            }
            // A claimed roll can still be changing hands or moving into a pack.
            foreach (var claim in claims)
            {
                if (!Collect(scout, claim.roll)) continue;
                paidKey = claim.key;
                paidToken = claim.token;
                ConfirmPayment(room);
                return;
            }
        }

        private static void ConfirmPayment(Room room)
        {
            // The roll is gone. Only the receipt still needs a retry.
            retryPaymentAt = Time.unscaledTime + 1f;
            room.SetCustomProperties(new ExitGames.Client.Photon.Hashtable { [paidKey] = "!" + paidToken },
                new ExitGames.Client.Photon.Hashtable { [paidKey] = paidToken });
        }

        private static bool Collect(Character scout, Guid guid)
        {
            var held = scout.data.currentItem;
            if (IsRoll(held) && held.data?.guid == guid && held.photonView.IsMine && SpendWrap(held)) return true;
            var player = Player.localPlayer;
            if (player && player.character == scout && player.itemSlots != null)
            {
                foreach (var slot in player.itemSlots) if (CollectPocket(slot)) return true;
                if (CollectPocket(player.tempFullSlot)) return true;
            }
            for (int i = Item.ALL_ITEMS.Count - 1; i >= 0; i--)
            {
                var roll = Item.ALL_ITEMS[i];
                if (!IsRoll(roll) || !roll.gameObject.activeInHierarchy || roll.data?.guid != guid) continue;
                if (roll.itemState == ItemState.Ground && WinterItemUse.CollectDrop(roll)) return true;
                if (WinterItemUse.CollectPacked(roll)) return true;
            }
            return false;
            bool CollectPocket(ItemSlot slot)
            {
                if (slot == null || !IsRoll(slot.prefab) || slot.data?.guid != guid) return false;
                player.EmptySlot(Optionable<byte>.Some(slot.itemSlotID));
                return true;
            }
        }

        internal static bool CanWrap(Item item) => Enabled && IsRoll(item) && item.itemState == ItemState.Held
            && !item.consuming && item.gameObject.activeInHierarchy && item.holderCharacter
            && item.holderCharacter.data.currentItem == item && !item.GetComponent<RopeSpool>().IsOutOfRope;

        private static bool SpendWrap(Item item)
        {
            if (!IsRoll(item) || item.itemState != ItemState.Held || !item.holderCharacter
                || !item.holderCharacter.IsLocal || item.holderCharacter.data.currentItem != item || !item.photonView.IsMine) return false;
            // The held spool still owns its preview rope. Anchored ropes detach.
            item.GetComponent<RopeSpool>().ClearRope();
            item.photonView.RPC(nameof(Item.Consume), RpcTarget.All, item.holderCharacter.photonView.ViewID);
            return true;
        }

        internal static void Register()
        {
            if (!Roll)
            {
                var db = ItemDatabase.Instance;
                if (!db || db.itemLookup == null) return;
                if (db.itemLookup.ContainsKey(ItemId))
                {
                    if (!collisionReported) WinterPlugin.Log.LogError("The wrapping paper item ID is already in use: " + ItemId);
                    collisionReported = true;
                    return;
                }
                if (!ItemDatabase.TryGetItem("RopeSpool", out var stock) || !ItemDatabase.TryGetItem("TrailMix", out var food)) return;
                var spool = stock.GetComponent<RopeSpool>();
                if (!spool || !spool.ropePrefab) return;
                templates = new GameObject("Winter paper prefabs");
                templates.SetActive(false);
                Object.DontDestroyOnLoad(templates);
                try
                {
                    // Keep templates inactive so PEAK doesn't register them as live items.
                    ropePrefab = Object.Instantiate(spool.ropePrefab, templates.transform, false);
                    ropePrefab.name = RopeName;
                    WrappingPaperAppearance.Rope(ropePrefab.GetComponent<Rope>());
                    var paper = Object.Instantiate(stock, templates.transform, false);
                    paper.name = RollName;
                    paper.itemID = ItemId;
                    paper.UIData.itemName = NameKey;
                    paper.UIData.hasSecondInteract = true;
                    paper.UIData.secondaryInteractPrompt = PromptKey;
                    paper.UIData.hideSecondInteract = true;
                    paper.canUseOnFriend = paper.mustUseOnFriend = true;
                    paper.overrideFeedAngle = true;
                    paper.overrideFeedAngleMinMax = new Vector2(0f, 180f);
                    feedingDuration = food.totalSecondaryUsingTime;
                    paper.showUseProgress = true;
                    paper.GetComponent<RopeSpool>().ropePrefab = ropePrefab;
                    var loot = paper.GetComponent<LootData>() ?? paper.gameObject.AddComponent<LootData>();
                    loot.Rarity = Rarity.Rare;
                    loot.excludeFromCustomRunSelection = true;
                    loot.useOtherItemForSpawningValidity = stock.gameObject;
                    WrappingPaperAppearance.Roll(paper);
                    AddText();
                    database = db;
                    Roll = paper;
                    db.itemLookup.Add(ItemId, paper);
                    db.AddRuntimeEntry(paper);
                    WinterPrefabs.Add(RollPath, paper.gameObject);
                    WinterPrefabs.Add(RopeName, ropePrefab);
                    UpdateLoot();
                }
                catch
                {
                    Unload();
                    throw;
                }
            }
            WinterPrefabs.Register();
        }

        internal static void Apply(bool enable)
        {
            bool changed = Enabled != enable;
            Enabled = enable;
            receipts.Watch(enable);
            if (!enable) { claims.Clear(); receiptRoom = null; }
            if (changed && Roll) UpdateLoot();
        }

        private static void UpdateLoot()
        {
            WinterLuggageItems.SetLuggage(Roll, Enabled);
        }

        private static void AddText()
        {
            WinterLuggageItems.AddText("NAME_" + NameKey, "Wrapping Paper");
            WinterLuggageItems.AddText("DESC_" + NameKey, "Anchor it like a rope, or wrap another scout.");
            WinterLuggageItems.AddText(PromptKey, "Wrap");
        }

        [HarmonyPatch(typeof(Item), nameof(Item.totalSecondaryUsingTime), MethodType.Getter)]
        private static class PaperFeedTime
        {
            private static void Postfix(Item __instance, ref float __result)
            {
                if (IsRoll(__instance)) __result = feedingDuration;
            }
        }

        [HarmonyPatch(typeof(Item), nameof(Item.ContinueUseSecondary))]
        private static class PaperSecondaryCast
        {
            // Feeding checks the primary cast time. RopeTier handles the spool's anchor meter.
            private static float TimeGate(Item item) => IsRoll(item) ? feedingDuration : item.usingTimePrimary;

            private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
            {
                var primaryTime = AccessTools.Field(typeof(Item), nameof(Item.usingTimePrimary));
                var check = AccessTools.Method(typeof(PaperSecondaryCast), nameof(TimeGate));
                foreach (var instruction in instructions)
                {
                    if (instruction.LoadsField(primaryTime))
                    {
                        instruction.opcode = OpCodes.Call;
                        instruction.operand = check;
                    }
                    yield return instruction;
                }
            }
        }

        internal static void Unload()
        {
            Enabled = false;
            receipts.Watch(false);
            receiptRoom = null;
            claims.Clear();
            paidKey = paidToken = null;
            if (!ReferenceEquals(Roll, null))
            {
                if (Roll) UpdateLoot();
                if (database && database.itemLookup.TryGetValue(ItemId, out var item) && ReferenceEquals(item, Roll))
                {
                    database.itemLookup.Remove(ItemId);
                    database.Objects.Remove(Roll);
                }
                WinterPrefabs.Remove(RollPath);
                WinterPrefabs.Remove(RopeName);
                LocalizedText.mainTable.Remove("NAME_" + NameKey);
                LocalizedText.mainTable.Remove("DESC_" + NameKey);
                LocalizedText.mainTable.Remove(PromptKey);
            }
            if (templates) Object.Destroy(templates);
            collisionReported = false;
            templates = ropePrefab = null;
            Roll = null;
            database = null;
        }

    }
}
