using System;
using System.Collections.Generic;
using ExitGames.Client.Photon;
using Photon.Pun;
using Photon.Realtime;
using UnityEngine;
using UnityEngine.SceneManagement;
using Zorro.Core;
using Object = UnityEngine.Object;

namespace PeakWinterEvent
{
    internal static partial class MistletoeItem
    {
        internal const string Prompt = "HICCUP_WINTER_HANG_MISTLETOE";
        private const string Property = "hiccup.winter.mistletoe.v1/";
        private const byte HealEvent = 181;
        internal static GameObject MountTemplate { get; private set; }
        private static readonly Dictionary<Guid, MistletoeSprig> mounts = new Dictionary<Guid, MistletoeSprig>();
        private static readonly HashSet<Guid> paidItems = new HashSet<Guid>();
        private static readonly Dictionary<string, float[]> outstanding = new Dictionary<string, float[]>();
        private static readonly ReceiptChanges receipts = new ReceiptChanges(Property);
        private static Room placementRoom;
        private static Room activeRoom;
        private static string activeScope;
        private static string runPrefix;
        private static Guid? activeRun;
        private static int activeScene = -1;
        private static float nextScan;
        private static bool listening;

        internal static void Configure(Item sprig, Transform templateRoot)
        {
            WinterLuggageItems.AddText(Prompt, "Hang mistletoe");
            sprig.UIData.hasMainInteract = true;
            sprig.UIData.mainInteractPrompt = Prompt;
            sprig.UIData.hasSecondInteract = sprig.UIData.hasScrollingInteract = false;
            sprig.canUseOnFriend = sprig.mustUseOnFriend = false;
            sprig.usingTimePrimary = .55f;
            sprig.showUseProgress = true;
            MountTemplate = new GameObject("HiccupWinterHungMistletoe");
            MountTemplate.transform.SetParent(templateRoot, false);
            MistletoeAppearance.Build(MountTemplate.transform, sprig);
            sprig.gameObject.AddComponent<MistletoePlacement>();
        }

        internal static void Listen()
        {
            if (listening) return;
            PhotonNetwork.NetworkingClient.EventReceived += Receive;
            receipts.Watch(true);
            listening = true;
        }

        internal static bool PlacementReady(Scene scene)
        {
            if (!scene.isLoaded) return false;
            var run = RunManager.Instance;
            return (run && run.gameObject.scene == scene && run.RunId != Guid.Empty) || scene.name == "Airport";
        }

        private static string RunScope()
        {
            var run = RunManager.Instance;
            return Property + (run ? run.RunId.ToString("N") : "") + "/";
        }

        private static string Scope(Scene scene) => RunScope() + scene.name + "/";

        internal static bool Record(Vector3 point, Vector3 normal, string placementId)
        {
            var room = PhotonNetwork.CurrentRoom;
            if (room == null || !WinterLuggageItems.MistletoeEnabled || !Guid.TryParseExact(placementId, "N", out _) ||
                !ValidPose(point, normal)) return false;
            var scene = SceneManager.GetActiveScene();
            if (!PlacementReady(scene)) return false;
            string key = Scope(scene) + placementId;
            if (!ReferenceEquals(placementRoom, room)) { outstanding.Clear(); placementRoom = room; }
            if (!room.CustomProperties.ContainsKey(key))
            {
                // Retries reuse the first wall position, even after re-equipping.
                if (!outstanding.TryGetValue(key, out var pose))
                    pose = new[] { point.x, point.y, point.z, normal.x, normal.y, normal.z };
                if (!room.SetCustomProperties(new Hashtable { [key] = pose })) return false;
                outstanding[key] = pose;
            }
            nextScan = 0f;
            return true;
        }

        private static bool ValidPose(Vector3 point, Vector3 normal) =>
            point.sqrMagnitude < 1e10f && Mathf.Abs(normal.sqrMagnitude - 1f) < .02f && Mathf.Abs(normal.y) < .52f;

        internal static bool Paid(Item item) => item && item.data != null && paidItems.Contains(item.data.guid);

        // Wait for the room to confirm the placement before spending the sprig.
        internal static bool CollectHeld(Item item)
        {
            if (!Paid(item) || !item.gameObject.activeInHierarchy || !item.photonView.IsMine) return false;
            var scout = item.holderCharacter;
            if (!scout || !scout.IsLocal || item.itemState != ItemState.Held || scout.data.currentItem != item) return false;
            var selection = scout.refs.items.currentSelectedSlot;
            var slot = selection.IsSome ? scout.player?.GetItemSlot(selection.Value) : null;
            if (slot?.data?.guid != item.data.guid || !WinterLuggageItems.IsMistletoe(slot.prefab)) return false;
            item.photonView.RPC(nameof(Item.Consume), RpcTarget.All, scout.photonView.ViewID);
            return true;
        }

        private static void CollectPocket(ItemSlot slot, Player owner)
        {
            if (slot == null || !WinterLuggageItems.IsMistletoe(slot.prefab) || slot.data == null ||
                !paidItems.Contains(slot.data.guid)) return;
            owner.EmptySlot(Optionable<byte>.Some(slot.itemSlotID));
        }

        internal static void Tick()
        {
            if (Time.unscaledTime < nextScan) return;
            nextScan = Time.unscaledTime + .25f;
            var room = PhotonNetwork.CurrentRoom;
            if (!WinterLuggageItems.MistletoeEnabled || room == null || !MountTemplate)
            {
                if (activeRoom != null) ClearScene();
                return;
            }
            var scene = SceneManager.GetActiveScene();
            if (!PlacementReady(scene))
            {
                if (activeRoom != null) ClearScene();
                return;
            }
            var manager = RunManager.Instance;
            Guid? runId = manager ? manager.RunId : (Guid?)null;
            if (!ReferenceEquals(activeRoom, room) || activeRun != runId || activeScene != scene.handle)
            {
                ClearScene();
                activeRoom = room;
                activeRun = runId;
                runPrefix = RunScope();
                activeScope = runPrefix + scene.name + "/";
                activeScene = scene.handle;
                receipts.Dirty = true;
            }
            if (receipts.Dirty)
            {
                receipts.Dirty = false;
                ReadPlacements(room, scene);
            }
            var player = Player.localPlayer;
            var scout = Character.localCharacter;
            if (paidItems.Count == 0 || !scout || !player || player.character != scout) return;
            var held = scout.data.currentItem;
            if (WinterLuggageItems.IsMistletoe(held)) CollectHeld(held);
            foreach (var slot in player.itemSlots) CollectPocket(slot, player);
            CollectPocket(player.tempFullSlot, player);
        }

        private static void ReadPlacements(Room room, Scene scene)
        {
            foreach (var prop in room.CustomProperties)
            {
                if (!(prop.Key is string key) || !key.StartsWith(runPrefix, StringComparison.Ordinal) ||
                    !(prop.Value is float[] pose) || pose.Length != 6) continue;
                int suffix = key.LastIndexOf('/') + 1;
                if (key.Length != suffix + 32 || !Guid.TryParseExact(key.Substring(suffix), "N", out var id)) continue;
                var point = new Vector3(pose[0], pose[1], pose[2]);
                var normal = new Vector3(pose[3], pose[4], pose[5]);
                if (!ValidPose(point, normal)) continue;
                paidItems.Add(id);
                outstanding.Remove(key);
                if (!key.StartsWith(activeScope, StringComparison.Ordinal) || (mounts.TryGetValue(id, out var existing) && existing)) continue;
                var mount = Object.Instantiate(MountTemplate, point + normal * .08f,
                    MistletoePlacement.FaceWall(normal));
                SceneManager.MoveGameObjectToScene(mount, scene);
                var branch = mount.AddComponent<MistletoeSprig>();
                branch.Id = id;
                mounts[id] = branch;
                mount.SetActive(true);
            }
        }

        internal static void MountLost(MistletoeSprig branch)
        {
            if (mounts.TryGetValue(branch.Id, out var current) && ReferenceEquals(current, branch))
                receipts.Dirty = true;
        }

        internal static void Notify(MistletoeSprig branch, int tick, Character first, Character second)
        {
            int firstId = first.photonView.ViewID, secondId = second ? second.photonView.ViewID : 0;
            branch.Receive(tick, firstId, secondId);
            if (PhotonNetwork.OfflineMode || PhotonNetwork.CurrentRoom.PlayerCount < 2) return;
            if (queued.Count != 0 && pulseTick != tick) FlushPulses();
            pulseTick = tick;
            queued.Add((branch, firstId, secondId));
        }

        private static void Receive(EventData value)
        {
            if (value.Code != HealEvent || !WinterLuggageItems.MistletoeEnabled ||
                PhotonNetwork.MasterClient?.ActorNumber != value.Sender ||
                !(value.CustomData is object[] data) || data.Length != 4 || !(data[0] is int tick)) return;
            ReadPulses(tick, data);
        }

        internal static void ClearScene()
        {
            foreach (var branch in mounts.Values)
                if (branch) { branch.gameObject.SetActive(false); Object.Destroy(branch.gameObject); }
            mounts.Clear();
            queued.Clear();
            paidItems.Clear();
            if (!ReferenceEquals(placementRoom, PhotonNetwork.CurrentRoom))
            {
                outstanding.Clear();
                placementRoom = null;
            }
            activeRoom = null;
            activeScope = null;
            activeScene = -1;
            nextScan = 0f;
        }

        internal static void Reset(bool keepTemplate = false)
        {
            ClearScene();
            if (listening) PhotonNetwork.NetworkingClient.EventReceived -= Receive;
            receipts.Watch(false);
            listening = false;
            outstanding.Clear();
            placementRoom = null;
            if (keepTemplate) return;
            LocalizedText.mainTable.Remove(Prompt);
            MountTemplate = null;
            MistletoeAppearance.Reset();
        }
    }
}
