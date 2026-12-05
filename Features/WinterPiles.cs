using System;
using System.Collections.Generic;
using ExitGames.Client.Photon;
using Photon.Pun;
using Photon.Realtime;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace PeakWinterEvent
{
    internal static class WinterPiles
    {
        private const string SnapshotKey = "hiccup.winter.piles.v1";
        private const string TakenKey = "hiccup.winter.piles.taken";
        private const byte PickupEvent = 178;
        internal static readonly PlacementStage Chain = new PlacementStage(SnapshotKey, TakenKey);
        private static readonly Dictionary<int, WinterPileInteraction> views = new Dictionary<int, WinterPileInteraction>();
        private static Scene scene;
        private static Item snowball;
        private static Material moundMaterial;
        private static float nextTick;
        private static float retryPlacementAt;
        private static WinterPilePlacement placement;
        private static string lastWire;
        private static string lastTaken;
        private static Guid runId;
        private static string runName;
        private static bool dirty;
        private static bool layoutDirty;
        private static bool subscribed, master;
        private static int lastRoute = -1;
        private static bool expanded;
        internal static WinterPileState State { get; private set; }

        internal static void Apply(Scene current, WinterFeatures flags)
        {
            if ((flags & WinterFeatures.HolidayPiles) == 0 || !current.IsValid())
            {
                Reset();
                return;
            }
            if (current.handle != scene.handle) Reset();
            scene = current;
            bool allowExpanded = (flags & WinterFeatures.ExpandedBiomes) != 0;
            if (expanded != allowExpanded)
            {
                expanded = allowExpanded;
                if (!expanded && lastRoute >= (int)PileRoute.Caldera) ChangeRoute(-1);
                nextTick = 0f;
            }
            if (!subscribed)
            {
                PhotonNetwork.NetworkingClient.EventReceived += Receive;
                subscribed = true;
            }
        }

        internal static void Reset()
        {
            if (subscribed) PhotonNetwork.NetworkingClient.EventReceived -= Receive;
            subscribed = false;
            master = false;
            ResetRun();
            snowball = null;
            if (moundMaterial) Object.Destroy(moundMaterial);
            moundMaterial = null;
            expanded = false;
            scene = default;
        }

        private static void ResetRun()
        {
            ChangeRoute(-1);
            State = null;
            lastWire = null;
            lastTaken = null;
            dirty = false;
            layoutDirty = false;
            nextTick = 0f;
        }

        private static void ClearViews()
        {
            foreach (var view in views.Values)
            {
                if (!view) continue;
                view.gameObject.SetActive(false);
                Object.Destroy(view.gameObject);
            }
            views.Clear();
        }

        private static void ChangeRoute(int route)
        {
            ClearViews();
            placement = null;
            lastRoute = route;
            retryPlacementAt = 0f;
        }

        private static int CurrentRoute(out Transform parent)
        {
            parent = null;
            var segment = PileRoutes.ActiveSegment(scene, out var stage);
            if (segment == null) return -1;
            parent = segment.segmentParent.transform;
            return PileRoutes.Resolve(stage, segment.biome, expanded);
        }

        internal static void Tick()
        {
            if (!subscribed) return;
            if (Chain.Refresh()) ResetRun();
            if (Chain.Waiting) return;
            bool isMaster = PhotonNetwork.IsMasterClient;
            if (master && !isMaster) ResetRun();
            master = isMaster;
            if (placement != null)
            {
                if (!isMaster || !PhotonNetwork.InRoom || CurrentRoute(out _) != lastRoute) placement = null;
                else if (placement.Advance())
                {
                    if ((Chain.Scoped || lastRoute >= (int)PileRoute.Caldera) && placement.Piles.Count == 0)
                    {
                        // The checkpoint can activate before its climbable meshes finish loading.
                        retryPlacementAt = Time.unscaledTime + 15f;
                    }
                    else
                    {
                        var ground = Chain.Terrain;
                        if (ground)
                            foreach (var pile in placement.Piles)
                            {
                                pile.position = ground.InverseTransformPoint(pile.position);
                                pile.normal = ground.InverseTransformDirection(pile.normal);
                            }
                        State.piles.AddRange(placement.Piles);
                        State.segments |= 1 << lastRoute;
                        layoutDirty = true;
                    }
                    placement = null;
                }
            }
            if (Time.unscaledTime < nextTick) return;
            nextTick = Time.unscaledTime + 0.3f;
            if (!scene.isLoaded || !MapHandler.ExistsAndInitialized || !RunManager.Instance ||
                RunManager.Instance.gameObject.scene != scene || !PhotonNetwork.InRoom) return;
            var guid = RunManager.Instance.RunId;
            if (guid == Guid.Empty) return;
            if (guid != runId) { runId = guid; runName = guid.ToString("N"); }
            var run = runName;
            if (State != null && State.run != run) ResetRun();

            var room = PhotonNetwork.CurrentRoom;
            var wire = Chain.Read(room, Chain.Key);
            var taken = Chain.Read(room, Chain.Extra);
            if (wire != lastWire || taken != lastTaken)
            {
                var incoming = wire == lastWire ? null : WinterPileState.Read(wire, run, scene.name);
                if (incoming != null && (State == null || incoming.revision > State.revision))
                {
                    ClearViews();
                    State = incoming;
                    placement = null;
                    layoutDirty = dirty = false;
                }
                State?.ApplyTaken(taken);
                lastWire = wire;
                lastTaken = taken;
            }
            if (State == null)
            {
                if (!PhotonNetwork.IsMasterClient) return;
                State = (Chain.Scoped ? null : WinterPileCheckpoint.Load(run, scene.name)) ?? new WinterPileState { run = run, scene = scene.name };
                layoutDirty = true;
            }
            if (!snowball && !ItemDatabase.TryGetItem("Snowball", out snowball)) return;
            int route = CurrentRoute(out var parent);
            if (lastRoute != route) ChangeRoute(route);
            if (route >= 0)
            {
                var mask = 1 << route;
                if (PhotonNetwork.IsMasterClient && (State.segments & mask) == 0 && placement == null &&
                    Time.unscaledTime >= retryPlacementAt)
                    placement = new WinterPilePlacement(scene, MapHandler.Instance.transform, route, Chain.Seed(guid));
                for (int i = 0; i < State.piles.Count; i++)
                {
                    var entry = State.piles[i];
                    if (entry.segment != route) continue;
                    if (views.TryGetValue(i, out var view) && view)
                        view.gameObject.SetActive(!entry.taken);
                    else if (!entry.taken)
                        views[i] = CreateView(i, entry, parent);
                }
            }
            Publish();
        }

        private static void Publish()
        {
            if ((!dirty && !layoutDirty) || !PhotonNetwork.IsMasterClient || PhotonNetwork.CurrentRoom == null) return;
            State.revision++;
            var payload = new Hashtable { [Chain.Extra] = State.EncodeTaken() };
            if (layoutDirty) payload[Chain.Key] = State.Encode();
            if (Chain.Publish(PhotonNetwork.CurrentRoom, payload)) layoutDirty = dirty = false;
        }

        private static WinterPileInteraction CreateView(int index, WinterPileState.Entry entry, Transform parent)
        {
            var mesh = WinterAssets.Load<Mesh>("piles.mound");
            if (!moundMaterial)
            {
                var original = WinterAssets.Load<Material>("snow.pile-material");
                moundMaterial = new Material(original) { name = original.name };
                var source = snowball.transform.Find("View")?.GetComponentInChildren<MeshRenderer>(true);
                if (source && source.sharedMaterial && source.sharedMaterial.shader.name == original.shader.name)
                {
                    moundMaterial.shader = source.sharedMaterial.shader;
                    moundMaterial.shaderKeywords = original.shaderKeywords;
                }
            }
            var pile = new GameObject("Winter Snow Pile");
            pile.transform.SetParent(parent, false);
            float yaw = Mathf.Repeat(index * 137.508f, 360f);
            var normal = Chain.Terrain ? Chain.Terrain.TransformDirection(entry.normal) : entry.normal;
            pile.transform.SetPositionAndRotation(Chain.WorldPoint(entry.position) - normal * OmittedGameData.PilePlacement.SinkDepth,
                Quaternion.FromToRotation(Vector3.up, normal) * Quaternion.AngleAxis(yaw, Vector3.up));
            var shape = new GameObject("Snow");
            shape.transform.SetParent(pile.transform, false);
            shape.transform.localRotation = OmittedGameData.PilePlacement.MoundRotation;
            shape.transform.localScale = OmittedGameData.PilePlacement.MoundScale;
            shape.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = shape.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = moundMaterial;
            var collider = shape.AddComponent<MeshCollider>();
            collider.sharedMesh = mesh;
            var view = pile.AddComponent<WinterPileInteraction>();
            view.Initialize(index, snowball, renderer);
            return view;
        }

        internal static void Request(int index, Character character)
        {
            if (!character || State == null || !PhotonNetwork.InRoom || !character.photonView.IsMine || !Chain.Current) return;
            if (PhotonNetwork.IsMasterClient)
                Collect(index, character, PhotonNetwork.LocalPlayer.ActorNumber);
            else
                PhotonNetwork.RaiseEvent(PickupEvent, new object[] { Chain.Key, State.run, index, character.photonView.ViewID },
                    new RaiseEventOptions { Receivers = ReceiverGroup.MasterClient }, SendOptions.SendReliable);
        }

        private static void Receive(EventData data)
        {
            if (data.Code != PickupEvent || !PhotonNetwork.IsMasterClient || State == null ||
                !(data.CustomData is object[] fields) || fields.Length != 4 || !Chain.Current || !Equals(fields[0], Chain.Key) ||
                !Equals(fields[1], State.run) || !(fields[2] is int index) || !(fields[3] is int id)) return;
            var view = PhotonView.Find(id);
            if (view && view.OwnerActorNr == data.Sender && view.TryGetComponent<Character>(out var character))
                Collect(index, character, data.Sender);
        }

        private static void Collect(int index, Character character, int actor)
        {
            if (!snowball || character.photonView.OwnerActorNr != actor || !views.TryGetValue(index, out var view) ||
                !view || !view.isActiveAndEnabled || index >= State.piles.Count || character.data.dead) return;
            var entry = State.piles[index];
            if (entry.taken || entry.segment != CurrentRoute(out _) || (Chain.WorldPoint(entry.position) - character.Center).sqrMagnitude > 16f ||
                !character.player.HasEmptySlot(snowball.itemID)) return;
            ItemSlot slot = null;
            if (!State.TryTake(index, () => character.player.AddItem(snowball.itemID, null, out slot))) return;
            view.gameObject.SetActive(false);
            dirty = true;
            Publish();
            character.refs.view.RPC("OnPickupAccepted", character.player.photonView.Owner, slot.itemSlotID);
        }
    }

    internal sealed class WinterPileInteraction : MonoBehaviour, IInteractible
    {
        private int index;
        private Item item;
        private Renderer mesh;
        private MaterialPropertyBlock properties;
        internal void Initialize(int id, Item prefab, Renderer renderer)
        {
            index = id;
            item = prefab;
            mesh = renderer;
            properties = new MaterialPropertyBlock();
        }

        public bool IsInteractible(Character interactor) => item && interactor && interactor.player.HasEmptySlot(item.itemID);
        public void Interact(Character interactor) => WinterPiles.Request(index, interactor);
        public string GetName() => item.GetName();
        public string GetInteractionText() => LocalizedText.GetText("PICKUP");
        public Vector3 Center() => transform.position;
        public Transform GetTransform() => transform;
        public void HoverEnter() => Highlight(1f);
        public void HoverExit() => Highlight(0f);
        private void Highlight(float value)
        {
            mesh.GetPropertyBlock(properties);
            properties.SetFloat(Item.PROPERTY_INTERACTABLE, value);
            mesh.SetPropertyBlock(properties);
        }
    }
}
