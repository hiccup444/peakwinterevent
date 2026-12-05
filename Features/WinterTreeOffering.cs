using System;
using System.Collections.Generic;
using ExitGames.Client.Photon;
using HarmonyLib;
using Peak;
using Photon.Pun;
using Photon.Realtime;
using UnityEngine;
using Zorro.Core;

namespace PeakWinterEvent
{
    internal static class WinterTreeOffering
    {
        private const byte EventCode = 181;
        private const string Message = "hiccup.winter.tree.v1";
        private sealed class Offer
        {
            internal ScoutStatue Tree;
            internal Character Scout;
            internal Item Item;
            internal int Index, ItemView;
            internal Guid ItemGuid;
            internal string Key, Receipt;
            internal float Expires, NextRequest;
        }

        private static Offer pending;
        private static float nextTick, nextSeed;
        private static readonly Dictionary<string, float> initializing = new Dictionary<string, float>();
        private static readonly HashSet<string> consumed = new HashSet<string>();
        private static ScoutStatue applyingTree;
        private static int applyingIndex;
        private static bool enabled;

        internal static void Listen(bool enable)
        {
            enabled = enable;
            if (enable) PhotonNetwork.NetworkingClient.EventReceived += Received;
            else
            {
                PhotonNetwork.NetworkingClient.EventReceived -= Received;
                pending = null;
                initializing.Clear();
                consumed.Clear();
                nextTick = nextSeed = 0;
            }
        }

        private static bool Needed(ScoutStatue tree, int index) =>
            Array.IndexOf(tree.hasAmulets, index) < 0;

        private static string Key(ScoutStatue tree, int index) => WinterSummitTree.ReceiptKey(tree, index);

        private static bool ValidCast(ScoutStatue tree, Character scout, Item item, int index)
        {
            if (!tree.isActiveAndEnabled || !scout || !item || scout.data.currentItem != item ||
                item.trueHolderCharacter != scout || item.itemState != ItemState.Held || item.consuming ||
                !item.TryGetComponent<AmuletBase>(out var amulet) || amulet.amuletIndex != index) return false;
            var collider = tree.transform.Find("Mesh")?.GetComponent<Collider>();
            // The tree collider is non-convex. Check reach against its bounds.
            float reach = (Interaction.instance ? Interaction.instance.distance : 2f) + 1.5f;
            return collider && collider.bounds.SqrDistance(scout.Center) <= reach * reach;
        }

        private static bool Insert(ScoutStatue tree, int index)
        {
            if (!Needed(tree, index)) return false;
            // RpcTarget.MasterClient executes immediately when called by the current master.
            applyingTree = tree;
            applyingIndex = index;
            try { tree.GetComponent<PhotonView>().RPC(nameof(ScoutStatue.RPC_InsertAmulet), RpcTarget.MasterClient, index); }
            finally { applyingTree = null; }
            return !Needed(tree, index);
        }

        internal static bool AllowsInsert(ScoutStatue tree, int index) =>
            PhotonNetwork.OfflineMode || !PhotonNetwork.IsMasterClient || (tree == applyingTree && index == applyingIndex);

        private static bool Send(object[] data, int recipient)
        {
            if (PhotonNetwork.LocalPlayer.ActorNumber == recipient)
            {
                Dispatch(data, recipient);
                return true;
            }
            return PhotonNetwork.RaiseEvent(EventCode, data, new RaiseEventOptions { TargetActors = new[] { recipient } },
                SendOptions.SendReliable);
        }

        private static void Received(EventData e)
        {
            if (e.Code == EventCode && e.CustomData is object[] data) Dispatch(data, e.Sender);
        }

        private static void Dispatch(object[] data, int sender)
        {
            if (!PhotonNetwork.InRoom || data.Length != 7 || !Equals(data[0], Message) ||
                !(data[1] is int treeId) || !(data[2] is int index) || index < 0 || index > 3 ||
                !(data[3] is int scoutId) || !(data[4] is int itemId) ||
                !(data[5] is string guid) || !Guid.TryParseExact(guid, "N", out var itemGuid) ||
                !(data[6] is string runKey)) return;
            if (!PhotonNetwork.IsMasterClient) return;
            var scoutView = PhotonView.Find(scoutId);
            var actor = PhotonNetwork.CurrentRoom.GetPlayer(sender);
            var tree = PhotonView.Find(treeId)?.GetComponent<ScoutStatue>();
            if (!WinterSummitTree.IsTree(tree) || Key(tree, index) != runKey || !scoutView ||
                scoutView.OwnerActorNr != sender || actor == null || actor.IsInactive) return;
            var scout = scoutView.GetComponent<Character>();
            var item = PhotonView.Find(itemId)?.GetComponent<Item>();
            if (!ValidCast(tree, scout, item, index) || item.data?.guid != itemGuid) return;
            TreeReceipts.TryClaim(PhotonNetwork.CurrentRoom, runKey, sender, itemGuid, Needed(tree, index));
        }

        internal static void Tick()
        {
            if (!enabled || !PhotonNetwork.InRoom || PhotonNetwork.OfflineMode || Time.unscaledTime < nextTick) return;
            nextTick = Time.unscaledTime + .20f;
            var room = PhotonNetwork.CurrentRoom;
            bool master = PhotonNetwork.IsMasterClient;
            Hashtable seed = null;
            foreach (var tree in WinterSummitTree.ActiveTrees)
            {
                if (!tree) continue;
                for (int index = 0; index < 4; index++)
                {
                    var key = Key(tree, index);
                    if (key == null) continue;
                    if (!(room.CustomProperties[key] is string receipt))
                    {
                        if (master && tree.isActiveAndEnabled && Time.unscaledTime >= nextSeed &&
                            (!initializing.TryGetValue(key, out var sent) || Time.unscaledTime - sent > 4f))
                            (seed ??= new Hashtable())[key] = string.Empty;
                        continue;
                    }
                    if (receipt.Length == 0) continue;
                    if (receipt[0] == '!' && (!master || !Needed(tree, index))) continue;
                    TreeReceipts.Advance(room, key, master && tree.isActiveAndEnabled, !Needed(tree, index),
                        () => Insert(tree, index), guid => Consume(guid, index), consumed);
                }
            }
            if (seed != null && room.SetCustomProperties(seed))
            {
                foreach (string key in seed.Keys) initializing[key] = Time.unscaledTime;
                nextSeed = Time.unscaledTime + 1f;
            }
            var offer = pending;
            if (offer == null) return;
            if (!offer.Tree || !offer.Scout || !WinterSummitTree.IsTree(offer.Tree) ||
                Key(offer.Tree, offer.Index) != offer.Key) { pending = null; return; }
            var recorded = room.CustomProperties[offer.Key] as string;
            if (!string.IsNullOrEmpty(recorded))
            {
                if (recorded != offer.Receipt || Time.unscaledTime >= offer.Expires) pending = null;
            }
            else if (Time.unscaledTime > offer.Expires || !ValidCast(offer.Tree, offer.Scout, offer.Item, offer.Index))
                pending = null;
            else if (Time.unscaledTime >= offer.NextRequest && PhotonNetwork.MasterClient != null)
            {
                offer.NextRequest = Time.unscaledTime + .8f;
                Send(new object[] { Message, offer.Tree.GetComponent<PhotonView>().ViewID, offer.Index,
                    offer.Scout.photonView.ViewID, offer.ItemView, offer.ItemGuid.ToString("N"), offer.Key },
                    PhotonNetwork.MasterClient.ActorNumber);
            }
        }

        private static bool Consume(Guid guid, int index)
        {
            // The scout may have dropped the ornament while the offer was in flight.
            var scout = Character.localCharacter;
            if (!scout) return false;
            var equipped = scout.data.currentItem;
            if (Matches(equipped, guid, index) && equipped.gameObject.activeInHierarchy)
            {
                WinterItemUse.ConsumeNow(equipped);
                return true;
            }
            var player = scout.player;
            if (player)
            {
                foreach (var slot in player.itemSlots)
                    if (TakeFromSlot(player, slot, guid)) return true;
                if (TakeFromSlot(player, player.tempFullSlot, guid)) return true;
            }
            foreach (var item in Item.ALL_ITEMS)
            {
                if (!Matches(item, guid, index) || !item.gameObject.activeInHierarchy) continue;
                if (item.itemState == ItemState.Ground && WinterItemUse.CollectDrop(item)) return true;
                if (WinterItemUse.CollectPacked(item)) return true;
            }
            return false;
        }

        private static bool Matches(Item item, Guid guid, int index) =>
            item && item.data?.guid == guid && item.TryGetComponent<AmuletBase>(out var amulet) && amulet.amuletIndex == index;

        private static bool TakeFromSlot(Player player, ItemSlot slot, Guid guid)
        {
            if (slot == null || slot.IsEmpty() || slot.data?.guid != guid) return false;
            player.EmptySlot(Optionable<byte>.Some(slot.itemSlotID));
            return true;
        }

        [HarmonyPatch(typeof(ScoutStatue), nameof(ScoutStatue.IsConstantlyInteractable))]
        private static class CanOffer
        {
            private static void Postfix(ScoutStatue __instance, Character interactor, ref bool __result)
            {
                if (!__result || !WinterSummitTree.IsTree(__instance)) return;
                var item = interactor.data.currentItem;
                if (item && item.TryGetComponent<AmuletBase>(out var amulet) && amulet.amuletIndex >= 0 && amulet.amuletIndex <= 3)
                    __result = Needed(__instance, amulet.amuletIndex) && pending == null;
            }
        }

        [HarmonyPatch(typeof(ScoutStatue), nameof(ScoutStatue.Interact_CastFinished))]
        private static class Deposit
        {
            private static bool Prefix(ScoutStatue __instance, Character interactor)
            {
                if (!WinterSummitTree.IsTree(__instance)) return true;
                var item = interactor.data.currentItem;
                if (!item || !item.TryGetComponent<AmuletBase>(out var amulet) || amulet.amuletIndex < 0 || amulet.amuletIndex > 3)
                    return true;
                if (!PhotonNetwork.InRoom || !interactor.IsLocal || pending != null ||
                    !Needed(__instance, amulet.amuletIndex) || !ValidCast(__instance, interactor, item, amulet.amuletIndex)) return false;
                if (PhotonNetwork.OfflineMode)
                {
                    if (Insert(__instance, amulet.amuletIndex)) WinterItemUse.ConsumeNow(item);
                    return false;
                }
                var key = Key(__instance, amulet.amuletIndex);
                if (key == null || item.data == null || item.data.guid == Guid.Empty) return false;
                pending = new Offer { Tree = __instance, Scout = interactor, Item = item, Index = amulet.amuletIndex,
                    ItemView = item.photonView.ViewID, ItemGuid = item.data.guid, Key = key,
                    Receipt = TreeReceipts.Claim(PhotonNetwork.LocalPlayer.ActorNumber, item.data.guid), Expires = Time.unscaledTime + 10f };
                nextTick = 0f;
                Tick();
                return false;
            }
        }
    }
}
