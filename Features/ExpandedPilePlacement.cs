using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace PeakWinterEvent
{
    internal sealed class ExpandedPilePlacement
    {
        // A buried mound sticks out 0.948 m from its center.
        private const float MoundClearance = 1f;
        // Allow for the corners of a rotated collider.
        private const float HazardClearance = 1.6f;
        private static readonly Vector3[] supportOffsets = { Vector3.left, Vector3.right, Vector3.forward, Vector3.back,
            new Vector3(.7071f, 0f, .7071f), new Vector3(-.7071f, 0f, .7071f),
            new Vector3(.7071f, 0f, -.7071f), new Vector3(-.7071f, 0f, -.7071f) };
        private static readonly string[] voidLedges = { "Ground", "Base Rocks", "Basalt", "Default/Start Rocks",
            "Default/Basalt (1)", "Default/Base Rocks", "Default/Rock Tower", "Default/Basalt final" };

        private readonly PhysicsScene physics;
        private readonly PileRoute route;
        private readonly System.Random random;
        private readonly List<WinterPileState.Entry> piles;
        private readonly List<MeshCollider[]> branches = new List<MeshCollider[]>();
        private readonly HashSet<Collider> ground = new HashSet<Collider>();
        private readonly Dictionary<Collider, (int End, bool Walkable)[]> mixedGround =
            new Dictionary<Collider, (int, bool)[]>();
        private readonly List<Bounds> seeds = new List<Bounds>();
        private readonly List<Bounds> summitSeeds = new List<Bounds>();
        private readonly List<Bounds> water = new List<Bounds>();
        private readonly List<Bounds> waterZones = new List<Bounds>();
        private readonly List<Material> materials = new List<Material>();
        private readonly Dictionary<Material, bool> materialMatches = new Dictionary<Material, bool>();
        private readonly LavaFloodplain lava;
        private readonly Transform summit;
        private readonly MeshCollider approachStairs;
        private readonly int capacity;
        private readonly float radius;
        private readonly bool tropical, winterRock;
        private readonly bool lower;
        private readonly Transform stageTerrain;
        private readonly MeshRenderer[] lowerMeshes;
        private readonly RaycastHit[] stackedHits;
        private int branch, index, attempts, summitPiles;
        private float ceiling = float.MinValue;

        internal ExpandedPilePlacement(Scene scene, Transform map, PileRoute route, System.Random random,
            List<WinterPileState.Entry> piles, FinalAscentCompat.StageInfo stage = null, bool historical = true)
        {
            this.route = route;
            this.random = random;
            this.piles = piles;
            physics = scene.GetPhysicsScene();
            capacity = WinterPilePlacement.Capacity((int)route);
            radius = route == PileRoute.Void ? 1.35f : MoundClearance;
            lower = route <= PileRoute.Third;
            Transform activeTerrain = stage?.Terrain ? stage.Terrain.transform : null;
            stageTerrain = activeTerrain;
            if (activeTerrain)
            {
                if (!lower) stackedHits = new RaycastHit[32];
                tropical = historical && stage.Kind == "Tropics";
                winterRock = !historical && route == PileRoute.Second;
                var knownWaters = CapybaraSpringSite.WaterZones;
                for (int i = 0; i < knownWaters.Count; i++)
                {
                    var zone = knownWaters[i];
                    if (zone && zone.isActiveAndEnabled && zone.gameObject.scene == scene) waterZones.Add(zone.zoneBounds);
                }
            }
            switch (route)
            {
                case PileRoute.Shore: case PileRoute.Second: case PileRoute.Third:
                    if (activeTerrain) lowerMeshes = activeTerrain.GetComponentsInChildren<MeshRenderer>();
                    break;
                case PileRoute.Caldera:
                case PileRoute.Kiln:
                    var volcano = activeTerrain ? stage.Root.transform : map.Find("Biome_4/Caldera/Volcano") ?? map.Find("Biome_4/Volcano");
                    if (!volcano) break;
                    lava = new LavaFloodplain(volcano);
                    if (route == PileRoute.Caldera)
                    {
                        var caldera = activeTerrain ? activeTerrain : volcano.Find("Caldera_Segment");
                        if (caldera) { Add(caldera.Find("Rocks")); Add(caldera.Find("Entrance/LavaTemple")); }
                    }
                    else
                    {
                        var kiln = activeTerrain ? activeTerrain : volcano.Find("Volcano_Segment");
                        if (kiln) Add(kiln.Find("Middle"));
                        summit = (kiln ? kiln.Find("Peak_Kiln Variant") : null) ?? volcano.Find("Peak");
                        Add(summit);
                    }
                    break;
                case PileRoute.Gloom:
                case PileRoute.Temple:
                    var gloom = activeTerrain ? stage.Root.transform : map.Find("Biome_4/Gloom");
                    if (!gloom) break;
                    var swamp = activeTerrain && route == PileRoute.Gloom ? activeTerrain : gloom.Find("Swamp_Segment");
                    if (swamp) AddWater(swamp.Find("Misc/WaterHazard_Swamp"));
                    if (route == PileRoute.Gloom && swamp)
                    {
                        // Some rock clusters repeat as direct children on a daily map.
                        foreach (Transform child in swamp)
                        {
                            switch (child.name)
                            {
                                case "BG Rocks": case "Side Fence": case "Side Fence (1)": case "basalt fire decoys":
                                case "Side Rocks L": case "Side Rocks R": case "Misc": break;
                                case "Props": Add(child.Find("Temple Chunks")); break;
                                default: Add(child); break;
                            }
                        }
                    }
                    if (route == PileRoute.Temple)
                    {
                        var temple = activeTerrain ? activeTerrain : gloom.Find("Temple_Segment");
                        summit = temple ? temple.Find("Peak") : null;
                        Add(summit);
                        if (temple) { Add(temple.Find("Temple Entrance")); Add(temple.Find("Peak Gate")); }
                        Add(gloom.Find("Gloom Temple/Temple_Model"));
                        var stairs = gloom.Find("Gloom Temple/Stairs");
                        if (stairs) approachStairs = stairs.GetComponent<MeshCollider>();
                        Add(stairs);
                    }
                    break;
                case PileRoute.Void:
                    var shore = activeTerrain ? activeTerrain : map.Find("VOID/Beach/Beach_Segment");
                    if (!shore) break;
                    AddWater(shore.Find("Water (1)"));
                    foreach (var path in voidLedges) Add(shore.Find(path));
                    break;
            }
        }

        private void Add(Transform root)
        {
            if (root && root.gameObject.activeInHierarchy) branches.Add(root.GetComponentsInChildren<MeshCollider>());
        }

        private void AddWater(Transform root)
        {
            if (!root) return;
            foreach (var surface in root.GetComponentsInChildren<MeshRenderer>(true))
                water.Add(surface.bounds);
        }

        internal bool Advance()
        {
            float until = Time.realtimeSinceStartup + 0.0015f;
            for (int step = 0; step < 192; step++)
            {
                if (step > 0 && (step & 7) == 0 && Time.realtimeSinceStartup >= until) break;
                if (lowerMeshes != null && index < lowerMeshes.Length)
                {
                    var surface = lowerMeshes[index++];
                    if (surface && Matches(surface.sharedMaterial) && surface.bounds.size.sqrMagnitude > 1f)
                        seeds.Add(surface.bounds);
                    continue;
                }
                if (branch < branches.Count)
                {
                    var colliders = branches[branch];
                    if (index == colliders.Length)
                    {
                        branch++;
                        index = 0;
                    }
                    else Index(colliders[index++]);
                    continue;
                }
                if (piles.Count >= capacity || seeds.Count + summitSeeds.Count == 0 || ++attempts > 6000) return true;
                bool upper = summitSeeds.Count > 0 && (seeds.Count == 0 || random.Next(3) == 0);
                if (route == PileRoute.Temple && seeds.Count > 0 && summitSeeds.Count > 0 && attempts <= 3000)
                    upper = summitPiles * 2 < piles.Count;
                var pool = upper ? summitSeeds : seeds;
                var seed = !upper && approachStairs && ground.Contains(approachStairs) && random.Next(3) == 0
                    ? approachStairs.bounds : pool[random.Next(pool.Count)];
                Sample(seed, upper);
            }
            return false;
        }

        private void Index(MeshCollider collider)
        {
            if (!collider || !collider.enabled || collider.isTrigger ||
                ((1 << collider.gameObject.layer) & HelperFunctions.terrainMapMask) == 0) return;
            var renderer = collider.GetComponent<MeshRenderer>();
            if (!renderer || !renderer.enabled) return;
            var bounds = collider.bounds;
            if (lava != null && lava.Covers(bounds)) return;
            if (!IndexSurface(collider, renderer)) return;
            ground.Add(collider);
            if (bounds.size.x < radius || bounds.size.z < radius) return;
            var pool = summit && collider.transform.IsChildOf(summit) ? summitSeeds : seeds;
            pool.Add(bounds);
            ceiling = Mathf.Max(ceiling, bounds.max.y);
        }

        private bool IndexSurface(MeshCollider collider, MeshRenderer renderer)
        {
            var mesh = collider.sharedMesh;
            if (!mesh || mesh.subMeshCount == 0) return false;
            renderer.GetSharedMaterials(materials);
            if (materials.Count == 0) return false;
            // The stairs can draw several materials on one collider submesh.
            if (mesh.subMeshCount == 1) return Matches(materials[0]);
            int marked = 0;
            for (int i = 0; i < mesh.subMeshCount && i < materials.Count; i++)
                if (Matches(materials[i])) marked++;
            if (marked == mesh.subMeshCount) return true;
            if (marked == 0 || collider.convex || !renderer.TryGetComponent<MeshFilter>(out var filter) ||
                filter.sharedMesh != mesh) return false;
            // Only the stone sections of the temple collider can hold snow.
            var ranges = new (int End, bool Walkable)[mesh.subMeshCount];
            int end = 0;
            for (int i = 0; i < ranges.Length; i++)
            {
                if (mesh.GetTopology(i) != MeshTopology.Triangles) return false;
                end += (int)(mesh.GetIndexCount(i) / 3);
                ranges[i] = (end, i < materials.Count && Matches(materials[i]));
            }
            mixedGround.Add(collider, ranges);
            return true;
        }

        private bool Matches(Material material)
        {
            if (!material) return false;
            if (!materialMatches.TryGetValue(material, out bool matches))
                materialMatches.Add(material, matches = Matches(material.name));
            return matches;
        }

        private bool Matches(string name)
        {
            int suffix = name.IndexOf(" (", StringComparison.Ordinal);
            if (suffix >= 0) name = name.Substring(0, suffix);
            switch (route)
            {
                case PileRoute.Shore:
                    // Builder's Shore can be mostly basalt.
                    if (name == "M_Basalt-Snow" || name == "M_Basalt" || name == "M_Basalt_Red" ||
                        name == "M_Basalt_Blue" || name == "Plane" || name == "Plane-snow") return true;
                    return WinterPilePlacement.AllowsMaterial(name, (int)route, tropical, winterRock);
                case PileRoute.Second: case PileRoute.Third:
                    return WinterPilePlacement.AllowsMaterial(name, (int)route, tropical, winterRock);
                case PileRoute.Gloom: case PileRoute.Temple:
                    switch (name)
                    {
                        case "M_SwampRock": case "M_SwampRock_Swampy": case "M_SwampRock_Swampy_1":
                        case "M_SwampRock_Swampy_2": case "M_temple_stone_Dagger": case "M_temple_stone_Citadel":
                        case "M_Rock": case "M_Rock 1": case "M_Rock_peak": case "M_Rock_Volcano": return true;
                    }
                    return false;
                case PileRoute.Caldera: case PileRoute.Kiln:
                    switch (name)
                    {
                        case "M_Rock_Volcano": case "M_Rock_Volcano-Snow": case "M_Rock_peak": case "M_Rock":
                        case "M_Rock 1": case "M_Rock_peak Snow": case "M_Rock-snow": return true;
                    }
                    return false;
                case PileRoute.Void:
                    return name == "M_Petrified_Stone" || name == "M_Petrified_Stone 1" || name == "Petrified Salt Rock";
                default: return false;
            }
        }

        private void Sample(Bounds seed, bool upper)
        {
            var from = new Vector3(seed.min.x + seed.size.x * (float)random.NextDouble(), lower ? seed.max.y + 2f : ceiling + 200f,
                seed.min.z + seed.size.z * (float)random.NextDouble());
            if (!RayDown(from, from.y - seed.min.y + 2f, out var hit)) return;
            if (route == PileRoute.Temple && upper != (summit && hit.collider.transform.IsChildOf(summit))) return;
            if (route == PileRoute.Gloom && hit.normal.y < .92f) return;
            var point = hit.point;
            var footprint = new Bounds(point, Vector3.one * (HazardClearance * 2f));
            if (lava != null && lava.Intersects(footprint)) return;
            foreach (var zone in waterZones)
                if (zone.Intersects(footprint)) return;
            foreach (var plane in water)
                if (footprint.min.y <= plane.max.y && footprint.min.x <= plane.max.x && footprint.max.x >= plane.min.x &&
                    footprint.min.z <= plane.max.z && footprint.max.z >= plane.min.z) return;
            foreach (var other in piles)
                if ((point - other.position).sqrMagnitude < 225f) return;
            // A hit on a pillar tip doesn't leave room for a whole mound.
            float maxStep = hit.collider == approachStairs ? .95f : .65f;
            if (!lower) foreach (var offset in supportOffsets)
            {
                var above = point + offset * radius + Vector3.up * 1.5f;
                if (!RayDown(above, 3f, out var edge) || Mathf.Abs(edge.point.y - point.y) > maxStep) return;
                // Small lips on swamp basalt can bury the front of the pile.
                if (route == PileRoute.Gloom && Mathf.Abs(Vector3.Dot(edge.point - point, hit.normal)) > .18f) return;
            }
            piles.Add(new WinterPileState.Entry { segment = (int)route, position = point, normal = hit.normal });
            if (upper) summitPiles++;
        }

        private bool RayDown(Vector3 origin, float distance, out RaycastHit hit)
        {
            if (!physics.Raycast(origin, Vector3.down, out hit, distance, HelperFunctions.terrainMapMask,
                QueryTriggerInteraction.Ignore)) return false;
            if (stackedHits != null && !ground.Contains(hit.collider) && !hit.transform.IsChildOf(stageTerrain))
            {
                // Skip any Builder stages stacked above this one.
                int hitCount = physics.Raycast(origin, Vector3.down, stackedHits, distance, HelperFunctions.terrainMapMask, QueryTriggerInteraction.Ignore);
                if (hitCount == stackedHits.Length) return false;
                float nearest = float.PositiveInfinity;
                for (int i = 0; i < hitCount; i++)
                {
                    var other = stackedHits[i];
                    if (other.distance >= nearest || (!ground.Contains(other.collider) && !other.transform.IsChildOf(stageTerrain))) continue;
                    hit = other;
                    nearest = other.distance;
                }
            }
            if (hit.normal.y < (lower ? WinterPilePlacement.MinUp : .78f)) return false;
            if (lower)
            {
                if (!hit.transform.IsChildOf(stageTerrain)) return false;
                var renderer = hit.collider.GetComponentInChildren<MeshRenderer>() ??
                    TrackSurface.FindRenderer(hit.collider, (hit.collider as MeshCollider)?.sharedMesh);
                return renderer && Matches(renderer.sharedMaterial);
            }
            if (!ground.Contains(hit.collider)) return false;
            if (!mixedGround.TryGetValue(hit.collider, out var ranges)) return true;
            if (hit.triangleIndex < 0) return false;
            foreach (var range in ranges)
                if (hit.triangleIndex < range.End) return range.Walkable;
            return false;
        }
    }
}
