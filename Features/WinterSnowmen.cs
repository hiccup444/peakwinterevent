using System;
using ExitGames.Client.Photon;
using Photon.Pun;
using Photon.Realtime;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace PeakWinterEvent
{
    internal static class WinterSnowmen
    {
        internal const string RoomKey = "hiccup.winter.snowmen.v1";
        private const byte HitEvent = 179;
        internal static readonly PlacementStage Chain = new PlacementStage(RoomKey);
        private static Scene scene;
        private static bool enabled, expanded, dirty, master;
        private static int route = -1;
        private static float nextTick, retryAt;
        private static string lastWire;
        private static int confirmedRevision, confirmedPending;
        private static SnowmanPlacement placement;
        private static WinterSnowmanContact snowGuy;
        internal static SnowmanState State { get; private set; }

        internal static void Apply(Scene current, WinterFeatures flags)
        {
            if ((flags & WinterFeatures.Snowmen) == 0 || !current.IsValid() ||
                !(current.name == "WilIsland" || current.name.StartsWith("Level_", StringComparison.Ordinal)))
            {
                Reset();
                return;
            }
            if (scene != current) Reset();
            if (!enabled) PhotonNetwork.NetworkingClient.EventReceived += Receive;
            enabled = true;
            scene = current;
            expanded = (flags & WinterFeatures.ExpandedBiomes) != 0;
            nextTick = 0f;
        }

        internal static void Reset()
        {
            if (enabled) PhotonNetwork.NetworkingClient.EventReceived -= Receive;
            enabled = false;
            ResetRun();
            SnowmanAppearance.Reset();
            scene = default;
        }

        private static void ResetRun()
        {
            ChangeRoute(-1);
            State = null;
            confirmedRevision = confirmedPending = 0;
            lastWire = null;
            dirty = master = false;
            nextTick = 0f;
        }

        private static void ChangeRoute(int value)
        {
            Despawn(false);
            placement = null;
            route = value;
            retryAt = 0f;
        }

        private static void Despawn(bool crumble)
        {
            if (!snowGuy) return;
            var root = snowGuy.gameObject;
            snowGuy = null;
            try
            {
                if (crumble && root.activeInHierarchy) SnowmanAppearance.Crumble(root.transform, SnowmanLoot.Seed(State.Run, route));
            }
            finally { root.SetActive(false); Object.Destroy(root); }
        }

        internal static void Tick()
        {
            if (!enabled || !scene.isLoaded || !PhotonNetwork.InRoom || !MapHandler.ExistsAndInitialized ||
                !RunManager.Instance || RunManager.Instance.gameObject.scene != scene) return;
            if (Chain.Refresh()) ResetRun();
            if (Chain.Waiting) return;
            Guid run = RunManager.Instance.RunId;
            if (run == Guid.Empty) return;
            if (State != null && State.Run != run) ResetRun();
            bool isMaster = PhotonNetwork.IsMasterClient;
            if (master != isMaster)
            {
                placement = null;
                if (!isMaster) ResetRun();
                master = isMaster;
                nextTick = 0f;
            }
            if (placement != null)
            {
                if (SnowmanPlacement.CurrentRoute(scene, expanded, out _) != route) placement = null;
                else if (placement.Advance(out var point))
                {
                    if (placement.Found) { State.Place(route, true, Chain.StorePoint(point)); dirty = true; }
                    else retryAt = Time.unscaledTime + 15f;
                    placement = null;
                    nextTick = 0f;
                }
            }
            if (Time.unscaledTime < nextTick) return;
            nextTick = Time.unscaledTime + .15f;
            var room = PhotonNetwork.CurrentRoom;
            var wire = Chain.Read(room, Chain.Key);
            if (wire != lastWire)
            {
                lastWire = wire;
                var incoming = SnowmanState.Read(wire, run, scene.name);
                if (incoming != null && incoming.Revision >= confirmedRevision)
                {
                    confirmedRevision = incoming.Revision;
                    confirmedPending = incoming.Pending;
                    if (State == null || incoming.Revision > State.Revision)
                    {
                        State = incoming;
                        dirty = false;
                        placement = null;
                    }
                }
            }
            if (State == null)
            {
                if (!master) return;
                State = (Chain.Scoped ? null : SnowmanCheckpoint.Load(run, scene.name)) ?? new SnowmanState(run, scene.name);
                dirty = true;
            }
            int current = SnowmanPlacement.CurrentRoute(scene, expanded, out var parent);
            if (route != current) ChangeRoute(current);
            if (route >= 0)
            {
                int bit = 1 << route;
                if (master && (State.Generated & bit) == 0 && placement == null && Time.unscaledTime >= retryAt)
                {
                    var seed = Chain.Seed(run);
                    if (SnowmanPlacement.ShouldSpawn(seed, route))
                        placement = new SnowmanPlacement(scene, MapHandler.Instance.transform, route, seed);
                    else { State.Place(route, false, default); dirty = true; }
                }
                if ((State.Broken & bit) != 0) Despawn(true);
                else if ((State.Placed & bit) != 0 && !snowGuy) Spawn(parent);

                // Wait for the room to record the drop so a new host can finish it.
                if (master && (State.Pending & confirmedPending & bit) != 0 && Time.unscaledTime >= retryAt)
                {
                    retryAt = Time.unscaledTime + 1f;
                    if (SnowmanLoot.Deliver(State, route))
                    {
                        State.Pending &= ~bit;
                        State.Revision++;
                        dirty = true;
                    }
                }
            }
            Publish();
        }

        private static void Publish()
        {
            if (dirty && PhotonNetwork.IsMasterClient && PhotonNetwork.CurrentRoom != null &&
                Chain.Publish(PhotonNetwork.CurrentRoom, new Hashtable { [Chain.Key] = State.Encode() }))
                dirty = false;
        }

        private static void Spawn(Transform parent)
        {
            var root = new GameObject("Winter Snowman") { layer = LayerMask.NameToLayer("Ignore Raycast") };
            root.SetActive(false);
            try
            {
                int seed = SnowmanLoot.Seed(Chain.Seed(State.Run), route);
                root.transform.SetPositionAndRotation(Chain.WorldPoint(State.Positions[route]), Quaternion.Euler(0f, (uint)seed % 360, 0f));
                root.transform.SetParent(parent, true);
                var body = root.AddComponent<Rigidbody>();
                body.isKinematic = true;
                body.useGravity = false;
                AddSphere(.25f, .50f);
                AddSphere(.88f, .345f);
                AddSphere(1.30f, .255f);
                SnowmanAppearance.Build(root.transform, seed);
                snowGuy = root.AddComponent<WinterSnowmanContact>();
                root.SetActive(true);
            }
            catch { Object.Destroy(root); throw; }

            void AddSphere(float y, float radius)
            {
                var sphere = root.AddComponent<SphereCollider>();
                sphere.isTrigger = true;
                sphere.center = Vector3.up * y;
                sphere.radius = radius;
            }
        }

        internal static void Hit(WinterSnowmanContact target, PhotonView source)
        {
            if (target != snowGuy || State == null || !PhotonNetwork.InRoom || !Chain.Current) return;
            if (PhotonNetwork.IsMasterClient) Break();
            else if (source && source.IsMine)
                PhotonNetwork.RaiseEvent(HitEvent, new object[] { Chain.Key, State.Run.ToString("N"), route, source.ViewID },
                    new RaiseEventOptions { Receivers = ReceiverGroup.MasterClient }, SendOptions.SendReliable);
        }

        private static void Receive(EventData e)
        {
            if (e.Code != HitEvent || !PhotonNetwork.IsMasterClient || !snowGuy || State == null ||
                !(e.CustomData is object[] args) || args.Length != 4 || !Chain.Current || !Equals(args[0], Chain.Key) ||
                !Equals(args[1], State.Run.ToString("N")) || !Equals(args[2], route) || !(args[3] is int id)) return;
            var source = PhotonView.Find(id);
            if (!source || source.ControllerActorNr != e.Sender) return;
            var center = snowGuy.transform.position + Vector3.up * .8f;
            if (source.TryGetComponent<Character>(out var character))
            {
                if (!character.data.dead && (character.Center - center).sqrMagnitude <= 12.25f) Break();
            }
            else if (source.TryGetComponent<Item>(out var item) && item.itemState == ItemState.Ground && item.rig)
            {
                // The thrower's hit can arrive before the item's position catches up.
                var offset = center - item.rig.worldCenterOfMass;
                var velocity = item.rig.linearVelocity;
                float time = Mathf.Clamp(Vector3.Dot(offset, velocity) / Mathf.Max(.01f, velocity.sqrMagnitude), -.4f, .4f);
                if ((offset - velocity * time).sqrMagnitude < 9f && offset.sqrMagnitude < 225f) Break();
            }
        }

        private static void Break()
        {
            if (route < 0 || !snowGuy || SnowmanPlacement.CurrentRoute(scene, expanded, out _) != route ||
                (State.Broken & (1 << route)) != 0) return;
            var reward = SnowmanLoot.Roll(Chain.Seed(State.Run), route, Chain.WorldPoint(State.Positions[route]));
            if (!State.Break(route, reward)) return;
            dirty = true;
            retryAt = nextTick = 0f;
            Publish();
            Despawn(true);
        }
    }
}
