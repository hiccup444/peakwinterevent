using System;
using System.IO;
using ExitGames.Client.Photon;
using HarmonyLib;
using Peak;
using Photon.Pun;
using Photon.Realtime;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace PeakWinterEvent
{
    internal static partial class CapybaraSprings
    {
        internal const string RoomKey = "hiccup.winter.onsen.v1";
        private static readonly PlacementStage chain = new PlacementStage(RoomKey);
        private const int RouteCount = 8;
        private static Scene scene;
        private static Guid run;
        private static int route = -1, placed;
        private static readonly Vector4[] pools = new Vector4[RouteCount];
        private static readonly float[] sizes = new float[RouteCount];
        private static CapybaraSpringSite search;
        private static float nextPoll, retryAt;
        private static int attempts;
        private static string lastWire;
        private static bool dirty, wasHost, nativeOasis, won, watchingPickups;
        internal static GameObject Pool { get; private set; }

        internal static int Seed(Guid id, int region)
        {
            unchecked
            {
                uint h = (uint)SnowmanLoot.Seed(id, region) ^ 0x93e75a41u;
                h = (h ^ (h >> 16)) * 0x85ebca6bu;
                h = (h ^ (h >> 13)) * 0xc2b2ae35u;
                return (int)(h ^ (h >> 16));
            }
        }

        internal static bool RolledSpring(Guid id, int region) =>
            region >= 0 && region < RouteCount && (Seed(id, region) & 3) != 0;

        internal static void Apply(Scene current, bool enabled)
        {
            if (enabled && current.name == "Airport") CapybaraSpringArt.Preload();
            if (!enabled || !(current.name == "WilIsland" || current.name.StartsWith("Level_", StringComparison.Ordinal)))
            {
                Reset();
                return;
            }
            if (scene == current) return;
            Reset();
            scene = current;
            PhotonNetwork.NetworkingClient.EventReceived += ReceivePickup;
            watchingPickups = true;
            CapybaraSpringArt.Preload();
        }

        internal static void Reset()
        {
            if (watchingPickups) PhotonNetwork.NetworkingClient.EventReceived -= ReceivePickup;
            watchingPickups = false;
            ChangeRoute(-1);
            scene = default;
            run = Guid.Empty;
            placed = 0;
            lastWire = null;
            harvested = 0;
            dirty = wasHost = false;
            nextPoll = 0;
        }

        private static void ChangeRoute(int next)
        {
            if (Pool) { Pool.SetActive(false); Object.Destroy(Pool); }
            Pool = null;
            fruit = Array.Empty<CapybaraFruit>();
            search = null;
            attempts = 0;
            nativeOasis = false;
            won = next >= 0 && RolledSpring(chain.Seed(run), next);
            retryAt = 0;
            route = next;
        }

        internal static void Tick()
        {
            if (!scene.isLoaded) return;
            if (chain.Refresh())
            {
                ChangeRoute(-1);
                run = Guid.Empty;
                placed = harvested = 0;
                lastWire = null;
                dirty = wasHost = false;
                nextPoll = 0;
            }
            if (chain.Waiting) return;
            bool host = PhotonNetwork.IsMasterClient;
            if (!CapybaraSpringArt.Ready) CapybaraSpringArt.Capture(scene);
            if (host && !CapybaraSpringSite.WarmLandmarks(scene)) return;
            if (search != null)
            {
                var active = PileRoutes.ActiveSegment(scene, out var stage);
                if (!host || !PhotonNetwork.InRoom || active == null || !RunManager.Instance || RunManager.Instance.RunId != run ||
                    PileRoutes.Resolve(stage, active.biome, true) != route) search = null;
                else if (search.Advance(out var point))
                {
                    if (search.Found)
                    {
                        point = chain.StorePoint(point);
                        float yaw = chain.Terrain ? search.Yaw - chain.Terrain.eulerAngles.y : search.Yaw;
                        pools[route] = new Vector4(point.x, point.y, point.z, yaw);
                        sizes[route] = search.Size;
                        placed |= 1 << route;
                        dirty = true;
                    }
                    else retryAt = Time.unscaledTime + Mathf.Min(120f, 12f * attempts);
                    search = null;
                    nextPoll = 0;
                }
            }
            if (Time.unscaledTime < nextPoll) return;
            nextPoll = Time.unscaledTime + .4f;
            var room = PhotonNetwork.CurrentRoom;
            var manager = RunManager.Instance;
            if (room == null || !manager || manager.gameObject.scene != scene || manager.RunId == Guid.Empty) return;
            if (manager.RunId != run)
            {
                ChangeRoute(-1);
                run = manager.RunId;
                placed = 0;
                lastWire = null;
                harvested = 0;
                dirty = wasHost = false;
            }
            if (!chain.Scoped && host && !wasHost && placed == 0 && Quicksave.Exists)
            {
                try
                {
                    var saved = WinterPileCheckpoint.ReadPayload(SavePath, Quicksave.SaveFile.FullName, 512);
                    if (Read(saved)) dirty = true;
                }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
                { WinterPlugin.Log.LogWarning("Could not read hot springs: " + e.Message); }
            }
            if (!host) dirty = false;
            wasHost = host;
            ReadRoom(room);
            if (host && dirty) Publish();

            var segment = PileRoutes.ActiveSegment(scene, out var current);
            int next = segment == null ? -1 : PileRoutes.Resolve(current, segment.biome, true);
            if (next != route)
            {
                ChangeRoute(next);
            }
            if (route < 0 || !PhotonNetwork.IsMessageQueueRunning) return;
            if ((placed & (1 << route)) != 0)
            {
                if (!Pool && Time.unscaledTime >= retryAt)
                {
                    var pose = pools[route];
                    if (CapybaraSpringArt.Ready)
                    {
                        float yaw = chain.Terrain ? pose.w + chain.Terrain.eulerAngles.y : pose.w;
                        Pool = CapybaraSpringArt.Place(segment.segmentParent.transform, chain.WorldPoint(pose), yaw, sizes[route]);
                        if (Pool) PlaceFruit();
                    }
                    if (!Pool) retryAt = Time.unscaledTime + 5f;
                }
            }
            else if (host && won && !nativeOasis && search == null && Time.unscaledTime >= retryAt)
            {
                if (route == (int)PileRoute.Third && HasNativeOasis(segment.segmentParent))
                {
                    nativeOasis = true;
                    return;
                }
                search = new CapybaraSpringSite(scene, segment, route, unchecked(Seed(chain.Seed(run), route) + attempts++ * 7919));
            }
        }

        private static bool HasNativeOasis(GameObject mesa)
        {
            foreach (var capy in mesa.GetComponentsInChildren<Capybara>())
                for (var node = capy.transform.parent; node && node != mesa.transform; node = node.parent)
                    if (node.name == "Onsen") return true;
            return false;
        }

        private static void Publish()
        {
            var values = new Hashtable { [chain.Key] = Encode() };
            if (chain.Publish(PhotonNetwork.CurrentRoom, values)) dirty = false;
        }

        private static void ReadRoom(Room room)
        {
            var wire = chain.Read(room, chain.Key);
            if (wire == lastWire) return;
            lastWire = wire;
            Read(wire);
        }

        private static string Encode()
        {
            using var stream = new MemoryStream();
            using var w = new BinaryWriter(stream);
            w.Write(run.ToByteArray());
            w.Write(scene.name);
            w.Write((byte)placed);
            for (int i = 0; i < RouteCount; i++)
            {
                if ((placed & (1 << i)) == 0) continue;
                var p = pools[i];
                w.Write(p.x); w.Write(p.y); w.Write(p.z); w.Write(p.w);
                w.Write(sizes[i]);
            }
            w.Write((ushort)harvested);
            return Convert.ToBase64String(stream.ToArray());
        }

        private static bool Read(string wire)
        {
            if (string.IsNullOrEmpty(wire) || wire.Length > 512) return false;
            try
            {
                using var stream = new MemoryStream(Convert.FromBase64String(wire));
                using var r = new BinaryReader(stream);
                if (new Guid(r.ReadBytes(16)) != run || r.ReadString() != scene.name) return false;
                int mask = r.ReadByte();
                var incoming = new Vector4[RouteCount];
                var scales = new float[RouteCount];
                for (int i = 0; i < RouteCount; i++)
                {
                    if ((mask & (1 << i)) == 0) continue;
                    var pose = new Vector4(r.ReadSingle(), r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
                    if (!(pose.sqrMagnitude < 1e10f) || !RolledSpring(chain.Seed(run), i)) return false;
                    incoming[i] = pose;
                    scales[i] = r.ReadSingle();
                    if (!(scales[i] >= .65f && scales[i] <= 1f)) return false;
                }
                int taken = r.ReadUInt16();
                if (stream.Position != stream.Length) return false;
                for (int i = 0; i < RouteCount; i++)
                    if ((mask & (1 << i)) == 0 && ((taken >> (i * 2)) & 3) != 0) return false;
                for (int i = 0; i < RouteCount; i++)
                {
                    if ((mask & (1 << i)) == 0) continue;
                    if (i == route)
                    {
                        search = null;
                        if (Pool && (pools[i] != incoming[i] || sizes[i] != scales[i])) ChangeRoute(-1);
                    }
                    pools[i] = incoming[i];
                    sizes[i] = scales[i];
                }
                placed |= mask;
                if ((harvested | taken) != harvested)
                {
                    harvested |= taken;
                    UpdateFruit();
                }
                return true;
            }
            catch (Exception e) when (e is IOException || e is FormatException || e is ArgumentException) { return false; }
        }

        private static string SavePath => Path.Combine(Application.persistentDataPath, "winter-onsen-v1.dat");

        [HarmonyPatch(typeof(Quicksave), nameof(Quicksave.SaveNow))]
        private static class Checkpoint
        {
            private static void Postfix()
            {
                if (chain.Scoped || chain.Waiting || placed == 0 || !RunManager.Instance || RunManager.Instance.RunId != run || !PhotonNetwork.IsMasterClient) return;
                try { WinterPileCheckpoint.WritePayload(SavePath, Quicksave.SaveFile.FullName, Encode()); }
                catch (Exception e) { WinterPlugin.Log.LogWarning("Could not save hot springs: " + e.Message); }
            }
        }
    }
}
