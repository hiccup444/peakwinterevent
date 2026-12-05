using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace PeakWinterEvent
{
    internal sealed class CapybaraSpringSite
    {
        // The native shelf reaches almost 10 m from the water's center.
        private const float Rim = 9.7f;
        private static readonly Vector3[] directions = MakeDirections();
        private static readonly List<WaterZone> waters = new List<WaterZone>();
        private static bool waterPrimed;
        private static readonly List<Luggage> luggage = new List<Luggage>();
        private static List<Capybara> animals;
        private static Campfire[] fires;
        private static RespawnChest[] statues;
        private static Scene landmarkScene;
        private readonly PhysicsScene physics;
        private readonly Transform terrain, camp, summit, temple, reconnect;
        private readonly List<Bounds> terraces = new List<Bounds>();
        private readonly List<Vector3> anchors = new List<Vector3>();
        private readonly List<Vector3> keepClear = new List<Vector3>();
        private readonly List<Bounds> wet = new List<Bounds>();
        private readonly Collider[] blockers = new Collider[1];
        private readonly System.Random random;
        private readonly LavaFloodplain lava;
        private readonly Scene scene;
        private readonly Transform map;
        private readonly int route;
        private WinterPilePlacement ledges;
        private IEnumerator<byte> survey;
        private int tries, nextLedge;
        private bool ledgesDone;
        private Vector3 chosen;

        internal bool Found { get; private set; }
        internal float Yaw { get; private set; }
        internal float Size { get; private set; } = 1f;

        static CapybaraSpringSite()
        {
            SceneManager.sceneUnloaded += scene =>
            {
                waters.RemoveAll(x => !x || x.gameObject.scene == scene);
                luggage.RemoveAll(x => !x || x.gameObject.scene == scene);
                if (landmarkScene == scene) { fires = null; statues = null; animals = null; landmarkScene = default; }
            };
        }

        internal static IReadOnlyList<WaterZone> WaterZones
        {
            get
            {
                if (!waterPrimed)
                {
                    // Catch zones already loaded before Awake was patched.
                    foreach (var water in UnityEngine.Object.FindObjectsByType<WaterZone>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                        TrackWater(water);
                    waterPrimed = true;
                }
                waters.RemoveAll(water => !water);
                return waters;
            }
        }

        private static void TrackWater(WaterZone water)
        {
            if (!waters.Contains(water)) waters.Add(water);
        }

        // Opened respawn chests disappear from PEAK's luggage list.
        [HarmonyPatch]
        private static class Landmarks
        {
            [HarmonyPatch(typeof(WaterZone), nameof(WaterZone.Awake)), HarmonyPostfix]
            private static void AddWater(WaterZone __instance) => TrackWater(__instance);

            [HarmonyPatch(typeof(Campfire), nameof(Campfire.Awake)), HarmonyPostfix]
            private static void AddFire(Campfire __instance)
            {
                if (fires != null && __instance.gameObject.scene == landmarkScene &&
                    Array.IndexOf(fires, __instance) < 0) fires = null;
            }

            [HarmonyPatch(typeof(Luggage), nameof(Luggage.Awake)), HarmonyPostfix]
            private static void AddLuggage(Luggage __instance)
            {
                luggage.Add(__instance);
                if (__instance is RespawnChest statue && statues != null && statue.gameObject.scene == landmarkScene &&
                    Array.IndexOf(statues, statue) < 0) statues = null;
            }

            [HarmonyPatch(typeof(Capybara), nameof(Capybara.OnEnable)), HarmonyPostfix]
            private static void AddAnimal(Capybara __instance)
            {
                if (animals != null && !animals.Contains(__instance)) animals.Add(__instance);
            }
        }

        internal static bool WarmLandmarks(Scene current)
        {
            if (landmarkScene != current)
            {
                landmarkScene = current;
                fires = null;
                statues = null;
                animals = null;
            }
            // Inactive landmarks still count toward the seeded order.
            if (fires == null)
            {
                fires = UnityEngine.Object.FindObjectsByType<Campfire>(FindObjectsInactive.Include, FindObjectsSortMode.None);
                return false;
            }
            if (statues == null)
            {
                statues = UnityEngine.Object.FindObjectsByType<RespawnChest>(FindObjectsInactive.Include, FindObjectsSortMode.None);
                return false;
            }
            if (animals == null)
            {
                animals = new List<Capybara>(UnityEngine.Object.FindObjectsByType<Capybara>(FindObjectsInactive.Include, FindObjectsSortMode.None));
                return false;
            }
            return true;
        }

        private bool ActiveHere(Component c) => c && c.gameObject.scene == scene && c.gameObject.activeInHierarchy;

        internal CapybaraSpringSite(Scene scene, MapHandler.MapSegment segment, int route, int seed)
        {
            this.scene = scene;
            this.route = route;
            physics = scene.GetPhysicsScene();
            terrain = segment.segmentParent.transform;
            camp = segment.segmentCampfire ? segment.segmentCampfire.transform : null;
            reconnect = segment.reconnectSpawnPos;
            random = new System.Random(seed);
            map = MapHandler.Instance.transform;
            var area = (PileRoute)route;
            var active = FinalAscentCompat.Stage;
            var stageRoot = active?.Root ? active.Root.transform : null;
            if (area == PileRoute.Gloom || area == PileRoute.Temple)
                temple = stageRoot ? stageRoot.Find("Gloom Temple") : map.Find("Biome_4/Gloom/Gloom Temple");
            if (area == PileRoute.Caldera || area == PileRoute.Kiln)
            {
                var volcano = stageRoot ? stageRoot : (map.Find("Biome_4/Caldera/Volcano") ?? map.Find("Biome_4/Volcano"));
                if (volcano)
                {
                    lava = new LavaFloodplain(volcano);
                    foreach (var pool in volcano.GetComponentsInChildren<Lava>())
                    {
                        var surface = pool.GetComponentInChildren<MeshRenderer>();
                        if (surface) wet.Add(surface.bounds);
                    }
                }
            }
            if (area == PileRoute.Kiln || area == PileRoute.Temple)
            {
                var peak = PeakHandler.Instance;
                summit = stageRoot ? terrain.Find("Peak") ?? terrain.Find("Peak_Kiln Variant") : ActiveHere(peak) ? peak.transform : null;
            }
            foreach (var water in waters)
                if (ActiveHere(water)) wet.Add(water.zoneBounds);
            if (area == PileRoute.Gloom) AddWater(terrain.Find("Misc/WaterHazard_Swamp"));
            if (area == PileRoute.Third)
                AddWater(terrain.Find("Platteau/Rocks/MirageOasis/MirageOasis/Onsen/Water"));
            if (area == PileRoute.Void)
            {
                var beach = stageRoot ? terrain : map.Find("VOID/Beach/Beach_Segment");
                if (beach)
                {
                    AddWater(beach.Find("Water (1)"));
                    var herd = beach.Find("Default/Props/Capybaras");
                    if (herd) foreach (Transform animal in herd) keepClear.Add(animal.position);
                }
            }
            survey = Survey(area);
        }

        private IEnumerator<byte> Survey(PileRoute area)
        {
            while (!WarmLandmarks(scene)) yield return 0;
            foreach (var fire in fires)
                if (ActiveHere(fire)) Protect(fire.transform);
            foreach (var statue in statues)
                if (ActiveHere(statue)) Protect(statue.transform);
            Protect(reconnect);
            if (summit) Protect(MapHandler.Instance.respawnThePeak);
            if (camp) anchors.Add(camp.position);
            bool shelves = area == PileRoute.Kiln || area == PileRoute.Temple || area == PileRoute.Gloom || area == PileRoute.Caldera;
            if (!shelves)
            {
                var nearby = new List<Luggage>();
                for (int i = 0; i < luggage.Count && nearby.Count <= 96; i++)
                {
                    var bag = luggage[i];
                    if (ActiveHere(bag) && bag.transform.IsChildOf(terrain)) nearby.Add(bag);
                    if ((i & 63) == 63) yield return 0;
                }
                if (anchors.Count + nearby.Count >= 8 && nearby.Count <= 96)
                {
                    nearby.Sort(CompareBags);
                    foreach (var capy in animals)
                        if (ActiveHere(capy) && capy.transform.IsChildOf(terrain)) keepClear.Add(capy.transform.position);
                    foreach (var bag in nearby) Protect(bag.transform);
                    yield break;
                }
            }
            var extraTerrain = summit ? summit : temple;
            var pending = new Stack<Transform>();
            var colliders = new List<Collider>();
            var spawners = new List<Spawner>();
            var spareAnchors = new List<Vector3>();
            int visited = 0;
            for (int pass = shelves && extraTerrain && extraTerrain != terrain ? 0 : 1; pass <= 1; pass++)
            {
                pending.Push(pass == 0 ? extraTerrain : terrain);
                while (pending.Count != 0)
                {
                    var node = pending.Pop();
                    if (!node || !node.gameObject.activeInHierarchy) continue;
                    if (shelves && node.TryGetComponent<Collider>(out _))
                    {
                        node.GetComponents(colliders);
                        foreach (var collider in colliders)
                        {
                            if (!collider.enabled || collider.isTrigger || collider.attachedRigidbody ||
                                (HelperFunctions.terrainMapMask & (1 << collider.gameObject.layer)) == 0) continue;
                            var b = collider.bounds;
                            if (b.size.x >= 9f && b.size.z >= 9f && b.size.x <= 130f && b.size.z <= 130f && b.size.y <= 72f)
                                terraces.Add(b);
                        }
                    }
                    if (pass == 1)
                    {
                        if (node.TryGetComponent<Capybara>(out _)) keepClear.Add(node.position);
                        if (node.TryGetComponent<Spawner>(out _))
                        {
                            node.GetComponents(spawners);
                            foreach (var spawner in spawners)
                            {
                                if (anchors.Count < 8) spareAnchors.Add(node.position);
                                if (!(spawner is Luggage)) continue;
                                keepClear.Add(node.position);
                                anchors.Add(node.position);
                            }
                        }
                    }
                    // Push children backwards to keep Unity's traversal order.
                    for (int i = node.childCount - 1; i >= 0; i--) pending.Push(node.GetChild(i));
                    if ((++visited & 63) == 0) yield return 0;
                }
            }
            if (anchors.Count < 8) anchors.AddRange(spareAnchors);
        }

        private void Protect(Transform point)
        {
            if (!point) return;
            anchors.Add(point.position);
            keepClear.Add(point.position);
        }

        private static int CompareBags(Luggage left, Luggage right)
        {
            if (ReferenceEquals(left, right)) return 0;
            var a = left.transform;
            var b = right.transform;
            if (a == b)
            {
                var components = a.GetComponents<Luggage>();
                return Array.IndexOf(components, left).CompareTo(Array.IndexOf(components, right));
            }
            // Match the scene hierarchy order used above.
            int depth = 0;
            for (var t = a; t; t = t.parent) depth++;
            for (var t = b; t; t = t.parent) depth--;
            for (int i = depth; i > 0; i--) a = a.parent;
            for (int i = depth; i < 0; i++) b = b.parent;
            if (a == b) return depth;
            while (a.parent != b.parent) { a = a.parent; b = b.parent; }
            return a.GetSiblingIndex().CompareTo(b.GetSiblingIndex());
        }

        private void AddWater(Transform root)
        {
            if (!root) return;
            foreach (var surface in root.GetComponentsInChildren<MeshRenderer>()) wet.Add(surface.bounds);
        }

        internal bool Advance(out Vector3 ground)
        {
            ground = chosen;
            if (Found) return true;
            if (survey != null)
            {
                double stop = Time.realtimeSinceStartupAsDouble + .0008;
                while (survey.MoveNext())
                    if (Time.realtimeSinceStartupAsDouble >= stop) return false;
                survey.Dispose();
                survey = null;
                return false;
            }
            float until = Time.realtimeSinceStartup + .0015f;
            for (int i = 0; i < 32; i++)
            {
                Vector3 origin;
                float depth = 32f;
                if (tries++ < 5200 && anchors.Count > 0)
                {
                    Size = tries < 560 ? 1f : (tries < 1200 ? .8f : .65f);
                    if (terraces.Count > 0 && (tries & 1) == 0)
                    {
                        var shelf = terraces[random.Next(terraces.Count)];
                        origin = shelf.center + new Vector3((float)(random.NextDouble() - .5) * shelf.size.x,
                            shelf.extents.y + 1f, (float)(random.NextDouble() - .5) * shelf.size.z);
                        depth = shelf.size.y + 3f;
                    }
                    else
                    {
                        var anchor = anchors[random.Next(anchors.Count)];
                        float angle = (float)random.NextDouble() * (Mathf.PI * 2f);
                        float distance = Rim * Size + 2f + (float)random.NextDouble() * 26f;
                        origin = anchor + new Vector3(Mathf.Cos(angle) * distance, 12f, Mathf.Sin(angle) * distance);
                    }
                }
                else
                {
                    if (ledges == null)
                    {
                        var salt = new byte[16];
                        random.NextBytes(salt);
                        ledges = new WinterPilePlacement(scene, map, route, new Guid(salt), false);
                    }
                    if (nextLedge >= ledges.Piles.Count)
                    {
                        if (!ledgesDone) ledgesDone = ledges.Advance();
                        if (nextLedge >= ledges.Piles.Count) return ledgesDone;
                    }
                    origin = ledges.Piles[nextLedge++].position + Vector3.up * 2f;
                }
                if (Floor(origin, depth, out var hit) && hit.normal.y > .88f && Fits(hit.point, out chosen))
                {
                    Found = true;
                    Yaw = random.Next(360);
                    ground = chosen;
                    return true;
                }
                if (Time.realtimeSinceStartup >= until) break;
            }
            return false;
        }

        private bool Fits(Vector3 center, out Vector3 at)
        {
            at = center;
            foreach (var objectAt in keepClear)
                if (TooClose(center, objectAt)) return false;
            foreach (var scout in Character.AllCharacters)
                if (scout && scout.gameObject.scene == scene && TooClose(center, scout.Center)) return false;
            // The rim can straddle a step. The basin needs support all the way around.
            float basinTop = center.y, lowestRim = center.y;
            for (int i = 0; i < directions.Length; i++)
            {
                if (!Support(center, directions[i], Rim * Size, out var edge)) return false;
                if (edge > center.y + 1.65f * Size || edge < center.y - 2.9f * Size) return false;
                lowestRim = Mathf.Min(lowestRim, edge);
                if ((i & 1) == 0)
                {
                    if (!Support(center, directions[i], 4.9f * Size, out var basin) ||
                        basin < center.y - 1.5f * Size || basin > center.y + 1.15f * Size) return false;
                    basinTop = Mathf.Max(basinTop, basin);
                }
            }
            if (basinTop - lowestRim > 3.3f * Size) return false;
            at.y = basinTop;
            var bounds = new Bounds(at + Vector3.up * .5f, new Vector3(Rim * 2f, 3.5f, Rim * 2f) * Size);
            if (lava != null && lava.Intersects(bounds)) return false;
            foreach (var water in wet)
                if (bounds.min.y <= water.max.y && bounds.min.x <= water.max.x && bounds.max.x >= water.min.x &&
                    bounds.min.z <= water.max.z && bounds.max.z >= water.min.z) return false;
            // Crossed boxes fit the round pool better than one big square.
            for (int i = 0; i < 2; i++)
                if (physics.OverlapBox(at + Vector3.up * (1.5f * Size + 1.5f), new Vector3(7.4f * Size, 1.5f, 7.4f * Size),
                    blockers, Quaternion.Euler(0f, i * 45f, 0f), HelperFunctions.AllPhysical,
                    QueryTriggerInteraction.Ignore) != 0) return false;
            return true;
        }

        private bool TooClose(Vector3 center, Vector3 at)
        {
            var d = at - center;
            float clear = Rim * Size + 1.6f;
            return Mathf.Abs(d.y) < 6f && d.x * d.x + d.z * d.z < clear * clear;
        }

        private bool Support(Vector3 center, Vector3 direction, float radius, out float y)
        {
            var from = center + direction * radius + Vector3.up * 3.5f;
            bool found = Floor(from, 6.4f, out var hit) && hit.normal.y >= .66f;
            y = hit.point.y;
            return found;
        }

        private bool Floor(Vector3 origin, float depth, out RaycastHit hit)
        {
            if (!physics.Raycast(origin, Vector3.down, out hit, depth, HelperFunctions.terrainMapMask,
                QueryTriggerInteraction.Ignore) || hit.collider.attachedRigidbody) return false;
            var t = hit.transform;
            return t.IsChildOf(terrain) || (camp && t.IsChildOf(camp)) || (summit && t.IsChildOf(summit)) ||
                (temple && t.IsChildOf(temple));
        }

        private static Vector3[] MakeDirections()
        {
            var result = new Vector3[16];
            for (int i = 0; i < result.Length; i++)
            {
                float angle = (Mathf.PI * 2f / result.Length) * i;
                result[i] = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
            }
            return result;
        }
    }
}
