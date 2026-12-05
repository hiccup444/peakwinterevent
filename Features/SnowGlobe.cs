using System;
using System.Collections.Generic;
using ExitGames.Client.Photon;
using HarmonyLib;
using Photon.Pun;
using Photon.Realtime;
using UnityEngine;
using UnityEngine.SceneManagement;
using Zorro.Core;
using Object = UnityEngine.Object;

namespace PeakWinterEvent
{
    internal static class SnowGlobe
    {
        private const string Prefix = "hiccup.winter.snowglobe/";
        internal const float Radius = 3.4f;
        private const int Lifetime = 45000;
        private static readonly Dictionary<string, (GameObject model, Vector3 center, int start)> domes = new Dictionary<string, (GameObject, Vector3, int)>();
        private static readonly HashSet<string> seen = new HashSet<string>();
        private static readonly List<string> expired = new List<string>();
        private static readonly Dictionary<Guid, int> charged = new Dictionary<Guid, int>();
        private static bool hasSpentGlobe, inventoryDirty, wasHost;
        private static Item lastHeld;
        private static float nextInventoryCheck;
        private static readonly Dictionary<string, float> pending = new Dictionary<string, float>();
        private static Guid runId;
        private static int sceneHandle;
        private static bool enabled;
        private static readonly ReceiptChanges receipts = new ReceiptChanges(Prefix);
        private static Room room;
        private static string runPrefix, scope;
        private static float next, lastWarm;
        internal static void Configure(Item item, Transform templates)
        {
            WinterLuggageItems.AddText("HICCUP_WINTER_SHAKE_GLOBE", "Shake snow globe");
            item.totalUses = 2;
            item.UIData.hasMainInteract = true;
            item.UIData.mainInteractPrompt = "HICCUP_WINTER_SHAKE_GLOBE";
            item.UIData.hasSecondInteract = item.UIData.hasScrollingInteract = false;
            item.canUseOnFriend = item.mustUseOnFriend = false;
            item.UIData.hideFuel = false;
            item.usingTimePrimary = .7f;
            item.showUseProgress = true;
            SnowGlobeGlass.Configure(item);
            item.gameObject.AddComponent<SnowGlobeShake>();
        }

        internal static void Apply(bool on)
        {
            receipts.Watch(on);
            enabled = on;
            if (!on) Clear();
        }

        internal static bool Shelters(Vector3 point)
        {
            foreach (var dome in domes.Values)
            {
                var diff = point - dome.center;
                if (diff.y >= -.25f && diff.sqrMagnitude <= Radius * Radius && dome.model) return true;
            }
            return false;
        }

        internal static bool Ready => enabled && room != null && ReferenceEquals(room, PhotonNetwork.CurrentRoom) && scope != null;
        internal static int Remaining(Guid id) => charged.TryGetValue(id, out int value) ? value : 2;

        internal static void Authorize(Item item, int remaining)
        {
            if (!Ready || !PhotonNetwork.IsMasterClient || !item.holderCharacter || item.data == null ||
                item.data.guid == Guid.Empty || remaining < 1 || remaining > 2 || Remaining(item.data.guid) < remaining) return;
            if (SceneManager.GetActiveScene().handle != sceneHandle ||
                runId != (RunManager.Instance ? RunManager.Instance.RunId : Guid.Empty)) return;
            var data = item.GetData<OptionableIntItemData>(DataEntryKey.ItemUses);
            if (!data.HasData || data.Value != remaining) return;
            var scout = item.holderCharacter;
            if (scout.data.dead || scout.data.currentItem != item || item.itemState != ItemState.Held) return;
            var position = scout.Center - Vector3.up * .85f;
            if (Physics.Raycast(scout.Center, Vector3.down, out var hit, 1.9f, HelperFunctions.terrainMapMask, QueryTriggerInteraction.Ignore))
                position = hit.point;
            string key = scope + item.data.guid.ToString("N") + "/" + (remaining - 1);
            if (room.CustomProperties.ContainsKey(key) ||
                (pending.TryGetValue(key, out float retry) && Time.unscaledTime < retry)) return;
            if (WinterRoom.Store(room, new Hashtable { [key] = new object[] { position, PhotonNetwork.ServerTimestamp } }))
            {
                pending[key] = Time.unscaledTime + 2f;
                receipts.Dirty = true;
            }
        }

        internal static void Tick()
        {
            if (!enabled || Time.unscaledTime < next) return;
            next = Time.unscaledTime + .2f;
            var active = PhotonNetwork.CurrentRoom;
            var scene = SceneManager.GetActiveScene();
            if (active == null || !MistletoeItem.PlacementReady(scene))
            {
                if (room != null) Clear();
                return;
            }
            var idOfRun = RunManager.Instance ? RunManager.Instance.RunId : Guid.Empty;
            if (!ReferenceEquals(room, active) || scene.handle != sceneHandle || runId != idOfRun)
            {
                Clear();
                room = active;
                runId = idOfRun;
                sceneHandle = scene.handle;
                runPrefix = Prefix + idOfRun.ToString("N") + "/";
                scope = runPrefix + scene.name + "/";
                lastWarm = Time.time;
                receipts.Dirty = true;
            }
            if (receipts.Dirty)
            {
                ReadReceipts();
                receipts.Dirty = false;
            }
            expired.Clear();
            foreach (var dome in domes)
                if (unchecked(PhotonNetwork.ServerTimestamp - dome.Value.start) >= Lifetime) expired.Add(dome.Key);
            foreach (var key in expired)
            {
                Object.Destroy(domes[key].model);
                domes.Remove(key);
            }
            var local = Character.localCharacter;
            bool host = PhotonNetwork.IsMasterClient;
            var held = local && local.data ? local.data.currentItem : null;
            if (charged.Count > 0 && (inventoryDirty || wasHost != host || !ReferenceEquals(lastHeld, held) ||
                Time.unscaledTime >= nextInventoryCheck))
            {
                inventoryDirty = false;
                wasHost = host;
                lastHeld = held;
                // Other inventory mods can bypass SetItem.
                nextInventoryCheck = Time.unscaledTime + 2f;
                var owner = Player.localPlayer;
                if (local && owner && owner.character == local)
                    ReconcileInventory(owner, held, host);
                if (host && hasSpentGlobe)
                    foreach (var peer in active.Players.Values)
                        if (!peer.IsLocal && !peer.IsInactive && PlayerHandler.TryGetPlayer(peer.ActorNumber, out var player))
                            ReconcileInventory(player, null, true);
            }
            float now = Time.time;
            if (local && local.IsLocal && !local.data.dead && Shelters(local.Center))
                local.refs.afflictions.SubtractStatus(CharacterAfflictions.STATUSTYPE.Cold, .0125f * Mathf.Clamp(now - lastWarm, 0f, .5f));
            lastWarm = now;
        }

        private static void ReadReceipts()
        {
            foreach (var entry in room.CustomProperties)
            {
                if (!(entry.Key is string key) || seen.Contains(key) || !key.StartsWith(runPrefix, StringComparison.Ordinal) ||
                    !(entry.Value is object[] payload) || payload.Length != 2 ||
                    !(payload[0] is Vector3 at) || !(payload[1] is int start)) continue;
                int slash = key.LastIndexOf('/');
                if (slash < runPrefix.Length + 32 || key.Length != slash + 2 ||
                    !Guid.TryParseExact(key.Substring(slash - 32, 32), "N", out var id)) continue;
                int left = key[slash + 1] - '0';
                if ((uint)left > 1 || !(at.sqrMagnitude < 1e10f)) continue;
                seen.Add(key);
                pending.Remove(key);
                charged[id] = Math.Min(Remaining(id), left);
                inventoryDirty = true;
                if (left == 0) hasSpentGlobe = true;
                if (!key.StartsWith(scope, StringComparison.Ordinal)) continue;
                int age = unchecked(PhotonNetwork.ServerTimestamp - start);
                if (age < Lifetime && age >= -1000) domes.Add(key, (SnowGlobeGlass.Dome(at), at, start));
            }
        }

        [HarmonyPatch(typeof(ItemSlot), nameof(ItemSlot.SetItem))]
        private static class PocketChanged
        {
            private static void Postfix(ItemSlot __instance)
            {
                if (enabled && charged.Count > 0 && __instance.data != null && charged.ContainsKey(__instance.data.guid))
                    inventoryDirty = true;
            }
        }

        private static void ReconcileInventory(Player owner, Item held, bool host)
        {
            if (owner.itemSlots == null) return;
            foreach (var slot in owner.itemSlots) ReconcilePocket(owner, slot, held, host);
            ReconcilePocket(owner, owner.tempFullSlot, held, host);
        }

        private static void ReconcilePocket(Player owner, ItemSlot slot, Item held, bool host)
        {
            if (slot?.data == null || slot.IsEmpty() || (held && held.data?.guid == slot.data.guid) ||
                !charged.TryGetValue(slot.data.guid, out int left)) return;
            if (left == 0)
            {
                // Guests only send the slot number, so the host clears it.
                if (host) owner.EmptySlot(Optionable<byte>.Some(slot.itemSlotID));
            }
            else if (slot.data.TryGetDataEntry<OptionableIntItemData>(DataEntryKey.ItemUses, out var uses) && uses.Value > left)
                uses.Value = left;
        }

        private static void Clear()
        {
            foreach (var dome in domes.Values) if (dome.model) Object.Destroy(dome.model);
            domes.Clear();
            charged.Clear();
            hasSpentGlobe = inventoryDirty = false;
            lastHeld = null;
            nextInventoryCheck = 0f;
            seen.Clear();
            pending.Clear();
            room = null;
            scope = null;
        }

        internal static void Unload()
        {
            Apply(false);
            if (!WinterLuggageItems.KeepGlobeArt) SnowGlobeGlass.Unload();
        }

        [HarmonyPatch(typeof(WindChillZone), nameof(WindChillZone.ApplyStatus))]
        private static class ShelterCold
        {
            private static bool Prefix(WindChillZone __instance, Character character)
            {
                if (domes.Count == 0 || !Shelters(character.Center)) return true;
                __instance.windPlayerFactor = 0f;
                character.refs.climbing.climbingStamMinimumMultiplier = 1f;
                return false;
            }
        }

        [HarmonyPatch(typeof(WindChillZone), nameof(WindChillZone.AddWindForceToCharacter))]
        private static class ShelterGust
        {
            private static bool Prefix(Character character) => domes.Count == 0 || !Shelters(character.Center);
        }
    }

    internal sealed class SnowGlobeShake : ItemComponent
    {
        private float retryAt;
        private float restHeight;
        private int remoteStart;
        private bool shaking;

        public override void OnEnable()
        {
            base.OnEnable();
            item = GetComponent<Item>();
            item.OnPrimaryStarted += StartMotion;
            item.OnPrimaryCancelled += CancelMotion;
            item.OnPrimaryFinishedCast += Shake;
        }

        public override void OnDisable()
        {
            if (item)
            {
                item.OnPrimaryStarted -= StartMotion;
                item.OnPrimaryCancelled -= CancelMotion;
                item.OnPrimaryFinishedCast -= Shake;
                Rest();
            }
            base.OnDisable();
        }

        public override void OnInstanceDataSet()
        {
            if (!item) item = GetComponent<Item>();
            if (item.data == null) return;
            var uses = item.GetData<OptionableIntItemData>(DataEntryKey.ItemUses);
            if (uses.HasData && uses.Value >= 0) return;
            uses.HasData = true;
            uses.Value = SnowGlobe.Remaining(item.data.guid);
            item.SetUseRemainingPercentage(uses.Value * .5f);
        }

        private void Shake()
        {
            if (!item.photonView.IsMine) return;
            Rest();
            if (!SnowGlobe.Ready || !holderCharacter || !holderCharacter.IsLocal ||
                Time.unscaledTime < retryAt) return;
            var uses = item.GetData<OptionableIntItemData>(DataEntryKey.ItemUses);
            if (!uses.HasData || uses.Value <= 0) return;
            retryAt = Time.unscaledTime + 1f;
            if (PhotonNetwork.IsMasterClient) SnowGlobe.Authorize(item, uses.Value);
            else photonView.RPC(nameof(RPC_WinterShake), RpcTarget.MasterClient, uses.Value);
        }

        [PunRPC]
        private void RPC_WinterShake(int remaining, PhotonMessageInfo info)
        {
            if (info.Sender == photonView.Controller && holderCharacter && info.Sender == holderCharacter.photonView.Controller)
                SnowGlobe.Authorize(item, remaining);
        }

        private void StartMotion()
        {
            if (!SnowGlobe.Ready || !photonView.IsMine || !holderCharacter || !holderCharacter.IsLocal) return;
            BeginMotion();
            SendMotion(true);
        }

        private void CancelMotion()
        {
            if (!shaking || !photonView.IsMine) return;
            Rest();
            SendMotion(false);
        }

        private void SendMotion(bool start)
        {
            if (!PhotonNetwork.OfflineMode && PhotonNetwork.CurrentRoom?.PlayerCount > 1)
                photonView.RPC(nameof(RPC_GlobeMotion), RpcTarget.Others, start);
        }

        [PunRPC]
        private void RPC_GlobeMotion(bool start, PhotonMessageInfo info)
        {
            if (photonView.IsMine || info.Sender != photonView.Controller) return;
            if (start && item.itemState == ItemState.Held)
            {
                remoteStart = info.SentServerTimestamp;
                BeginMotion();
            }
            else Rest();
        }

        private void BeginMotion()
        {
            if (!shaking) restHeight = item.defaultPos.y;
            shaking = true;
        }

        private void Rest()
        {
            if (!shaking) return;
            item.defaultPos.y = restHeight;
            shaking = false;
        }

        private void MoveHands()
        {
            if (!shaking) return;
            bool owner = photonView.IsMine;
            float t = owner ? item.castProgress :
                Mathf.Max(0, unchecked(PhotonNetwork.ServerTimestamp - remoteStart)) * .001f / item.usingTimePrimary;
            if (t >= 1f || (owner && (!item.isUsingPrimary || item.finishedCast)) ||
                item.itemState != ItemState.Held || !holderCharacter || holderCharacter.data.currentItem != item)
            {
                Rest();
                return;
            }
            float ease = Mathf.SmoothStep(0f, 1f, Mathf.Min(t, 1f - t) / .12f);
            // PEAK uses defaultPos for both the held rigidbody and the scout's arm IK.
            item.defaultPos.y = restHeight + ease * (.045f + .24f * Mathf.Sin(t * 4f * Mathf.PI));
        }

        private void Update()
        {
            MoveHands();
            if (!SnowGlobe.Ready || !photonView.IsMine || item.data == null || item.consuming) return;
            int left = SnowGlobe.Remaining(item.data.guid);
            if (left >= 2) return;
            var uses = item.GetData<OptionableIntItemData>(DataEntryKey.ItemUses);
            if (uses.Value > left)
            {
                uses.HasData = true;
                uses.Value = left;
                item.SetUseRemainingPercentage(left * .5f);
                ForceSync();
            }
            if (left != 0) return;
            if (item.itemState == ItemState.Held && holderCharacter && holderCharacter.IsLocal && holderCharacter.data.currentItem == item)
            {
                var selection = holderCharacter.refs.items.currentSelectedSlot;
                var slot = selection.IsSome ? holderCharacter.player?.GetItemSlot(selection.Value) : null;
                if (slot != null && !slot.IsEmpty() && slot.data?.guid == item.data.guid)
                {
                    if (PhotonNetwork.IsMasterClient)
                        item.photonView.RPC(nameof(Item.Consume), RpcTarget.All, holderCharacter.photonView.ViewID);
                }
                else if (slot != null)
                {
                    // The host may have cleared the slot already.
                    var hands = holderCharacter.refs.items;
                    hands.DestroyHeldItemRpc();
                    hands.EquipSlot(selection);
                }
            }
            else if (item.itemState == ItemState.Ground) WinterItemUse.CollectDrop(item);
            else if (item.itemState == ItemState.InBackpack) WinterItemUse.CollectPacked(item);
        }
    }
}
