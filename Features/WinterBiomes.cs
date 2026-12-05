using System;
using System.Collections.Generic;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace PeakWinterEvent
{
    internal enum SnowRegion { Shore, Tropics, Roots, Mesa, Summit, SummitHold, Caldera, Gloom, VoidShore, Citadel, GloomPeak }

    internal static class WinterBiomes
    {
        internal sealed class Change
        {
            internal Material[] Before;
            internal Material[] After;
            internal MeshFilter Filter;
            internal Mesh OriginalMesh;
            internal Mesh SplitMesh;
            internal Mesh SharedVertices;
            internal string StepName;
        }

        private static readonly List<MeshRenderer> pending = new List<MeshRenderer>();
        private static readonly Dictionary<MeshRenderer, (SnowRegion Region, LavaFloodplain Flood)> regions =
            new Dictionary<MeshRenderer, (SnowRegion, LavaFloodplain)>();
        private static readonly List<(Transform Root, SnowRegion Region, LavaFloodplain Flood)> branches =
            new List<(Transform, SnowRegion, LavaFloodplain)>();
        private static readonly Stack<(Transform Node, int Child)> toVisit = new Stack<(Transform, int)>();
        private static readonly Dictionary<(Material Before, Material After), Change> singleCoats = new Dictionary<(Material, Material), Change>();
        private static readonly List<MeshRenderer> branchRenderers = new List<MeshRenderer>();
        private static readonly HashSet<Transform> snowyHolds = new HashSet<Transform>();
        private static readonly string[] voidTerrainPaths = { "Ground", "Base Rocks", "Basalt", "Default/Start Rocks",
            "Default/Basalt (1)", "Default/Base Rocks", "Default/Trees", "Default/Rock Tower", "Default/Basalt final" };
        private static readonly string[] summitHoldPaths = { "Rock_Hold1 (1)", "Rock_Hold1 (2)", "Rock_Hold1 (3)",
            "Rock_Hold1 (4)", "Rock_Hold1 (11)", "scout statue/Cube" };
        private static readonly string[] citadelRooms = { "Central Tower Entrance", "Central Tower Exit", "Central Tower",
            "Floors", "Middle Floor", "Central Tower maze" };
        private static readonly Dictionary<MeshRenderer, Change> changes = new Dictionary<MeshRenderer, Change>();
        internal static Change Coating(MeshRenderer renderer) =>
            changes.TryGetValue(renderer, out var change) ? change : null;

        [HarmonyPatch(typeof(Snowball), "ProcessLastCollision")]
        private static class SnowballGround
        {
            // PEAK's private ContactType enum uses these values.
            private const int Unknown = 0, RegularGround = 1, SnowyGround = 2;

            private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
            {
                var classify = AccessTools.Method(typeof(Snowball), "ClassifyCurrentContact");
                var contact = AccessTools.Field(typeof(Snowball), "_unprocessedContact");
                var painted = AccessTools.Method(typeof(SnowballGround), nameof(WithPaintedGround));
                foreach (var op in instructions)
                {
                    yield return op;
                    if (!op.Calls(classify)) continue;
                    yield return new CodeInstruction(OpCodes.Ldarg_0);
                    yield return new CodeInstruction(OpCodes.Ldfld, contact);
                    yield return new CodeInstruction(OpCodes.Call, painted);
                }
            }

            private static int WithPaintedGround(int result, Collision contact)
            {
                if ((result != Unknown && result != RegularGround) || changes.Count == 0) return result;
                if (contact.contactCount == 0 || contact.rigidbody) return result;
                var point = contact.GetContact(0);
                if (point.normal.y < .5f) return result;
                // Raycast the same collider to find the triangle under the snowball.
                var ray = new Ray(point.point + point.normal * .12f, -point.normal);
                return contact.collider.Raycast(ray, out var hit, .24f) && TrackSurface.TryContact(ref hit, winterOnly: true)
                    ? SnowyGround : result;
            }
        }

        [HarmonyPatch(typeof(FootStepPlayer), "PlayStep")]
        private static class FootstepMaterial
        {
            private static string SurfaceName(Renderer renderer)
            {
                if (renderer is MeshRenderer ground && changes.TryGetValue(ground, out var coat) &&
                    coat.After[0] != coat.Before[0] && renderer.sharedMaterial == coat.After[0])
                    return coat.StepName ??= coat.After[0].name + " (Instance)";
                return renderer.material.name;
            }

            // PEAK only needs the name. Renderer.material would clone the snow material.
            private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
            {
                var code = new List<CodeInstruction>(instructions);
                var material = AccessTools.PropertyGetter(typeof(Renderer), nameof(Renderer.material));
                var name = AccessTools.PropertyGetter(typeof(UnityEngine.Object), nameof(UnityEngine.Object.name));
                var labels = AccessTools.Field(typeof(CodeInstruction), "labels");
                var surface = AccessTools.Method(typeof(FootstepMaterial), nameof(SurfaceName));
                for (int i = 0; i + 1 < code.Count; i++)
                {
                    if (!code[i].Calls(material) || !code[i + 1].Calls(name) ||
                        ((System.Collections.ICollection)labels.GetValue(code[i + 1])).Count != 0) continue;
                    code[i].opcode = OpCodes.Call;
                    code[i].operand = surface;
                    code[i + 1].opcode = OpCodes.Nop;
                    code[i + 1].operand = null;
                }
                return code;
            }
        }

        private static readonly List<Material> slots = new List<Material>();
        private static readonly List<(DrawPool Pool, Material Original, Material Winter)> meadow = new List<(DrawPool, Material, Material)>();
        private static Scene scene;
        private static Transform map;
        private static LavaFloodplain lava;
        private const WinterFeatures SurfaceFlags = WinterFeatures.SnowTerrain | WinterFeatures.ExpandedBiomes | WinterFeatures.ChristmasVoid;
        private static WinterFeatures active;
        private static bool terrainPrepared;
        private static int cursor, branchIndex;
        private static bool indexing;
        private static Transform capModel;
        private static float nextSearch;
        private static SnowVolcanoCap cap;
        private static readonly Dictionary<GameObject, CitadelDressing> citadels = new Dictionary<GameObject, CitadelDressing>();
        private static readonly HashSet<(GameObject Terrain, string Kind)> ascentTerrain = new HashSet<(GameObject, string)>();
        private static readonly Dictionary<GameObject, LavaFloodplain> ascentLava = new Dictionary<GameObject, LavaFloodplain>();
        private static bool ascent;
        private static bool ascentVoidRegistered;
        private static FinalAscentCompat.StageInfo firstAscentStage, warmedAscentStage;

        internal static void Apply(Scene current, WinterFeatures flags)
        {
            if (current.name == "Airport" && (flags & WinterFeatures.SnowTerrain) != 0)
                SnowSurfaces.QueueTerrainAssets();
            if (!current.IsValid() || !current.isLoaded ||
                !(current.name == "WilIsland" || current.name.StartsWith("Level_", StringComparison.Ordinal)))
            {
                Reset();
                return;
            }

            if (scene != current) Reset();
            scene = current;
            CheckAscent();
            var previous = active;
            active = flags & (SurfaceFlags | WinterFeatures.FallingSnow);
            if (active == WinterFeatures.ExpandedBiomes) active = 0;
            if ((active & WinterFeatures.FallingSnow) == 0) Snowfall.Reset();
            if (terrainPrepared && ((previous ^ active) & SurfaceFlags) != 0) RestoreTerrain();
            if (active != 0) Prepare();
        }

        private static void Prepare()
        {
            if (!map)
            {
                var roots = scene.GetRootGameObjects();
                foreach (var root in roots)
                    if (root.name == "Map") { map = root.transform; break; }
                if (!map) foreach (var root in roots)
                {
                    foreach (var handler in root.GetComponentsInChildren<MapHandler>(true))
                        if (handler.transform.Find("Biome_1")) { map = handler.transform; break; }
                    if (map) break;
                }
                if (map)
                {
                    var volcano = map.Find("Biome_4/Caldera/Volcano") ?? map.Find("Biome_4/Volcano");
                    if (volcano && !ascent) lava = new LavaFloodplain(volcano);
                }
            }
            if (!map || terrainPrepared || (active & (WinterFeatures.SnowTerrain | WinterFeatures.ChristmasVoid)) == 0) return;

            bool snowyClimb = (active & WinterFeatures.SnowTerrain) != 0;
            // Final Ascent copies and transforms the original biomes before it publishes its stages.
            if (snowyClimb && !ascent) RegisterClimb();
            if (!ascent && DressVoid) RegisterVoid(map.Find("VOID/Beach/Beach_Segment"));
            if (snowyClimb)
            {
                SnowSurfaces.QueueTerrainAssets();
                if (!ascent)
                    capModel = map.Find("Biome_4/Caldera/VolcanoModel/VolcanoModel")
                        ?? map.Find("Biome_4/VolcanoModel/VolcanoModel");
            }
            indexing = true;
            terrainPrepared = true;
        }

        private static bool DressVoid => (active & WinterFeatures.ChristmasVoid) != 0 ||
            (active & (WinterFeatures.SnowTerrain | WinterFeatures.ExpandedBiomes)) ==
            (WinterFeatures.SnowTerrain | WinterFeatures.ExpandedBiomes);

        private static void RegisterVoid(Transform shore)
        {
            if (!shore) return;
            // The native petrified statues share materials with the surrounding cliffs.
            foreach (var path in voidTerrainPaths) Register(shore.Find(path), SnowRegion.VoidShore);
        }

        private static void CheckAscent()
        {
            bool running = FinalAscentCompat.Active;
            if (ascent == running) return;
            if (terrainPrepared) RestoreTerrain();
            ascent = running;
            map = null;
            lava = null;
            nextSearch = 0;
        }

        private static void RegisterAscent(FinalAscentCompat.StageInfo stage)
        {
            if (stage == null || !stage.Terrain || stage.Terrain.scene != scene ||
                !ascentTerrain.Add((stage.Terrain, stage.Kind))) return;
            var terrain = stage.Terrain.transform;
            if (stage.Kind == "Nadir")
            {
                if (DressVoid) RegisterVoid(terrain);
                return;
            }
            if ((active & WinterFeatures.SnowTerrain) == 0) return;
            bool expanded = (active & WinterFeatures.ExpandedBiomes) != 0;
            switch (stage.Kind)
            {
                case "Shore": Register(AscentBiomeRoot(stage), SnowRegion.Shore); break;
                case "Tropics": Register(AscentBiomeRoot(stage), SnowRegion.Tropics); break;
                case "Roots": Register(AscentBiomeRoot(stage), SnowRegion.Roots); break;
                case "Mesa": Register(AscentBiomeRoot(stage), SnowRegion.Mesa); break;
                case "Caldera" when expanded:
                    Register(terrain, SnowRegion.Caldera, AscentFlood(stage));
                    break;
                case "Kiln":
                    var flood = AscentFlood(stage);
                    var summit = KilnSummit(terrain);
                    if (expanded && summit != terrain) Register(terrain, SnowRegion.Caldera, flood);
                    Register(summit, SnowRegion.Summit, flood);
                    break;
                case "Gloom" when expanded:
                    Register(terrain, SnowRegion.Gloom);
                    if (stage.Root)
                    {
                        Register(stage.Root.transform.Find("Gloom Temple/Temple_Model"), SnowRegion.Gloom);
                        Register(stage.Root.transform.Find("Gloom Temple/Stairs"), SnowRegion.Gloom);
                    }
                    break;
                case "Citadel" when expanded:
                    RegisterCitadel(terrain);
                    break;
            }
        }

        private static Transform AscentBiomeRoot(FinalAscentCompat.StageInfo stage)
        {
            var terrain = stage.Terrain.transform;
            // Some foliage sits under the biome root, outside the climb segment.
            return stage.Root && stage.Root.TryGetComponent<Biome>(out var biome) &&
                biome.biomeType == stage.Segment.biome && terrain.IsChildOf(stage.Root.transform)
                ? stage.Root.transform : terrain;
        }

        internal static Transform KilnSummit(Transform terrain)
        {
            if (!terrain) return null;
            if (terrain.name == "Peak_Kiln Variant" || terrain.name == "Peak") return terrain;
            return terrain.Find("Peak_Kiln Variant") ?? terrain.Find("Peak");
        }

        private static LavaFloodplain AscentFlood(FinalAscentCompat.StageInfo stage)
        {
            if (stage == null || !stage.Terrain || (stage.Kind != "Caldera" && stage.Kind != "Kiln")) return null;
            var root = stage.Root && stage.Terrain.transform.IsChildOf(stage.Root.transform) ? stage.Root : stage.Terrain;
            if (!ascentLava.TryGetValue(root, out var flood))
                ascentLava[root] = flood = new LavaFloodplain(root.transform);
            return flood;
        }

        private static void RegisterAscentTerrain(FinalAscentCompat.StageInfo current)
        {
            var stages = FinalAscentCompat.Stages;
            var first = stages.Count != 0 ? stages[0] : null;
            if (first != firstAscentStage)
            {
                if (firstAscentStage != null)
                {
                    RestoreTerrain();
                    Prepare();
                }
                firstAscentStage = first;
            }
            if (first == null) return;
            RegisterAscent(current);
            if (!ascentVoidRegistered && DressVoid)
            {
                var nativeVoid = map.Find("VOID/Beach/Beach_Segment");
                if (nativeVoid)
                {
                    RegisterVoid(nativeVoid);
                    ascentVoidRegistered = true;
                }
            }
            // Repeated stages have separate meshes. Warm one stage ahead.
            if (indexing || pending.Count != 0 || current == null || current == warmedAscentStage) return;
            warmedAscentStage = current;
            for (int i = 0; i + 1 < stages.Count; i++)
                if (stages[i] == current)
                {
                    RegisterAscent(stages[i + 1]);
                    break;
                }
        }

        private static void RegisterClimb()
        {
            Register(map.Find("Biome_1/Beach"), SnowRegion.Shore);
            Register(map.Find("Biome_2/Tropics"), SnowRegion.Tropics);
            Register(map.Find("Biome_2/Roots"), SnowRegion.Roots);
            Register(map.Find("Biome_3/Mesa"), SnowRegion.Mesa);
            if ((active & WinterFeatures.ExpandedBiomes) != 0)
            {
                var volcano = map.Find("Biome_4/Caldera/Volcano") ?? map.Find("Biome_4/Volcano");
                if (volcano)
                {
                    Register(volcano.Find("Caldera_Segment"), SnowRegion.Caldera);
                    Register(volcano.Find("Volcano_Segment"), SnowRegion.Caldera);
                }
                var gloom = map.Find("Biome_4/Gloom");
                if (gloom)
                {
                    Register(gloom.Find("Swamp_Segment"), SnowRegion.Gloom);
                    RegisterCitadel(gloom.Find("Temple_Segment"));
                    Register(gloom.Find("Gloom Temple/Temple_Model"), SnowRegion.Gloom);
                    Register(gloom.Find("Gloom Temple/Stairs"), SnowRegion.Gloom);
                }
            }
            // The original summit takes precedence over the surrounding Kiln rock.
            Register(map.Find("Biome_4/Caldera/Volcano/Volcano_Segment/Peak_Kiln Variant"), SnowRegion.Summit);
            Register(map.Find("Biome_4/Volcano/Peak"), SnowRegion.Summit);
        }

        private static void RegisterCitadel(Transform temple)
        {
            if (!temple) return;
            foreach (string room in citadelRooms) Register(temple.Find(room), SnowRegion.Citadel);
            Register(temple.Find("Peak"), SnowRegion.GloomPeak);
            Register(temple.Find("Temple Entrance"), SnowRegion.Gloom);
            Register(temple.Find("Peak Gate"), SnowRegion.Gloom);
            citadels.Add(temple.gameObject, new CitadelDressing(temple));
        }

        private static void Register(Transform root, SnowRegion region, LavaFloodplain flood = null)
        {
            if (!root) return;
            if (!ascent && IsVolcanic(region)) flood = lava;
            if (region == SnowRegion.Summit || region == SnowRegion.GloomPeak)
            {
                var flowers = root.Find("Wildflowers");
                if (flowers && flowers.TryGetComponent<SimpleDrawMesh>(out var field) && field.drawPools != null)
                    foreach (var pool in field.drawPools)
                    {
                        if (pool == null || !pool.material) continue;
                        var coat = SnowSurfaces.Get(pool.material, region);
                        if (!coat || coat == pool.material) continue;
                        meadow.Add((pool, pool.material, coat));
                        pool.material = coat;
                    }
            }
            if (region == SnowRegion.Summit)
            {
                // These holds already had snow in the winter patch.
                foreach (var path in summitHoldPaths)
                {
                    var hold = root.Find(path);
                    if (hold) snowyHolds.Add(hold);
                }
            }
            if (region == SnowRegion.Summit || region == SnowRegion.GloomPeak || region == SnowRegion.Caldera)
            {
                if (root.TryGetComponent<MeshRenderer>(out var own)) Index(own, region, flood);
                foreach (Transform branch in root)
                {
                    if (branch.name == "CutsceneEndingSpot" || branch.name == "Wildflowers" ||
                        (region == SnowRegion.Caldera && (branch.name == "Peak_Kiln Variant" || branch.name == "Peak"))) continue;
                    IndexBranch(branch.name == "Cutscene_Final" ? branch.Find("CutsceneFinalEnding/Foliage") : branch, region, flood);
                }
            }
            else IndexBranch(root, region, flood);
        }

        private static void IndexBranch(Transform branch, SnowRegion region, LavaFloodplain flood)
        {
            if (!branch) return;
            branches.Add((branch, region, flood));
            indexing = true;
        }

        private static void Gather(double deadline)
        {
            int visited = 0;
            while (branchIndex < branches.Count)
            {
                var (branch, region, flood) = branches[branchIndex];
                if (toVisit.Count == 0 && branch) toVisit.Push((branch, -1));
                while (toVisit.Count != 0)
                {
                    var (node, child) = toVisit.Pop();
                    if (node)
                    {
                        if (child == -1)
                        {
                            node.GetComponents(branchRenderers);
                            foreach (var renderer in branchRenderers)
                                if (renderer) Index(renderer, region, flood);
                            child = 0;
                        }
                        // Roots can have thousands of siblings here.
                        if (child < node.childCount)
                        {
                            toVisit.Push((node, child + 1));
                            toVisit.Push((node.GetChild(child), -1));
                        }
                    }
                    if ((++visited & 31) == 0 && toVisit.Count != 0 && Time.realtimeSinceStartupAsDouble >= deadline) return;
                }
                branchIndex++;
                if (Time.realtimeSinceStartupAsDouble >= deadline) return;
            }
            branchRenderers.Clear();
            branches.Clear();
            branchIndex = 0;
            indexing = false;
        }

        private static void Index(MeshRenderer renderer, SnowRegion region, LavaFloodplain flood)
        {
            if (flood != null && flood.Covers(renderer.bounds)) return;
            if (region == SnowRegion.Citadel)
            {
                renderer.GetSharedMaterials(slots);
                bool masonry = false;
                foreach (var material in slots)
                    if (material && material.name.StartsWith("M_temple_stone", StringComparison.Ordinal)) { masonry = true; break; }
                if (!masonry) return;
            }
            if (region == SnowRegion.Summit && snowyHolds.Contains(renderer.transform)) region = SnowRegion.SummitHold;
            if (regions.TryAdd(renderer, (region, flood)))
            {
                pending.Add(renderer);
                SnowSurfaces.CaptureInstalledShaders(renderer);
            }
            else regions[renderer] = (region, flood);
        }

        internal static void Tick()
        {
            if (active == 0) return;
            CheckAscent();
            if (!map)
            {
                if (!scene.isLoaded || Time.unscaledTime < nextSearch) return;
                nextSearch = Time.unscaledTime + 0.5f;
                Prepare();
                if (!map) return;
            }
            var stage = ascent ? FinalAscentCompat.Stage : null;
            if (ascent && terrainPrepared) RegisterAscentTerrain(stage);
            double deadline = Time.realtimeSinceStartupAsDouble + .002;
            if (indexing) Gather(deadline);
            LavaSnowMesh.Pump(ResumeCoating);
            bool ready = !indexing && ((active & WinterFeatures.SnowTerrain) == 0 || SnowSurfaces.TerrainAssetsReady());
            if (ready && capModel)
            {
                cap = SnowVolcanoCap.Create(capModel);
                capModel = null;
            }
            int end = ready ? Math.Min(cursor + 650, pending.Count) : cursor;
            while (cursor < end)
            {
                var renderer = pending[cursor++];
                if (renderer && !changes.ContainsKey(renderer))
                {
                    var (region, flood) = regions[renderer];
                    Coat(renderer, region, flood);
                }
                if (Time.realtimeSinceStartupAsDouble >= deadline) break;
            }
            if (cursor > 0 && cursor == pending.Count) { pending.Clear(); cursor = 0; }
            if (cap) cap.Sync();
            if (!ascent)
            {
                foreach (var citadel in citadels.Values) citadel.Tick();
            }
            else if (stage?.Kind == "Citadel" && stage.Terrain && citadels.TryGetValue(stage.Terrain, out var citadel))
                citadel.Tick();
            if ((active & WinterFeatures.FallingSnow) != 0)
                Snowfall.Tick(scene, map, (active & WinterFeatures.ExpandedBiomes) != 0 ||
                    ((active & WinterFeatures.ChristmasVoid) != 0 && (Peak.VoidBiome.VoidBiomeActive || stage?.Kind == "Nadir")),
                    ascent ? AscentFlood(stage) : lava, ascent, stage);
        }

        private static void Coat(MeshRenderer renderer, SnowRegion region, LavaFloodplain floodplain)
        {
            renderer.GetSharedMaterials(slots);
            bool flood = floodplain != null && floodplain.Intersects(renderer.bounds);
            if (!flood && slots.Count == 1)
            {
                var source = slots[0];
                if (!source) return;
                var replacement = SnowSurfaces.Get(source, region);
                if (!replacement || replacement == source) return;
                var pair = (source, replacement);
                if (!singleCoats.TryGetValue(pair, out var coat))
                    singleCoats.Add(pair, coat = new Change { Before = new[] { source }, After = new[] { replacement } });
                renderer.sharedMaterial = replacement;
                changes[renderer] = coat;
                return;
            }
            Material[] before = null;
            for (int i = 0; i < slots.Count; i++)
            {
                var source = slots[i];
                if (!source) continue;
                var replacement = SnowSurfaces.Get(source, region);
                if (!replacement || source == replacement) continue;
                if (before == null)
                {
                    if (flood && LavaSnowMesh.WaitForSource(renderer, slots.Count)) return;
                    before = slots.ToArray();
                }
                slots[i] = replacement;
            }
            if (before == null) return;
            var after = slots.ToArray();
            var change = new Change { Before = before, After = after };
            if (flood)
            {
                if (!LavaSnowMesh.TrySplit(renderer, floodplain, before, after, out var original,
                    out var split, out var materials, out var sharedVertices)) return;
                change.After = materials;
                if (split != original)
                {
                    change.OriginalMesh = original;
                    change.SplitMesh = split;
                    change.Filter = renderer.GetComponent<MeshFilter>();
                    change.Filter.sharedMesh = split;
                    if (sharedVertices)
                    {
                        change.SharedVertices = sharedVertices;
                        renderer.additionalVertexStreams = sharedVertices;
                    }
                }
            }
            renderer.sharedMaterials = change.After;
            changes[renderer] = change;
        }

        private static void ResumeCoating(MeshRenderer renderer)
        {
            if (regions.ContainsKey(renderer)) pending.Add(renderer);
        }

        private static bool IsVolcanic(SnowRegion region) =>
            region == SnowRegion.Caldera || region == SnowRegion.Summit || region == SnowRegion.SummitHold;

        private static void Restore(MeshRenderer renderer, Change change)
        {
            bool restoreMesh = change.Filter && change.Filter.sharedMesh == change.SplitMesh;
            if (restoreMesh) change.Filter.sharedMesh = change.OriginalMesh;
            if (renderer)
            {
                if (change.SharedVertices && renderer.additionalVertexStreams == change.SharedVertices)
                    renderer.additionalVertexStreams = null;
                var materials = renderer.sharedMaterials;
                bool changed = false;
                if (restoreMesh && materials.Length == change.After.Length && materials.Length > change.Before.Length)
                {
                    Array.Resize(ref materials, change.Before.Length);
                    changed = true;
                }
                for (int i = 0; i < Math.Min(materials.Length, change.Before.Length); i++)
                {
                    if (materials[i] != change.After[i] || change.After[i] == change.Before[i]) continue;
                    materials[i] = change.Before[i];
                    changed = true;
                }
                if (changed) renderer.sharedMaterials = materials;
            }
            if (change.SplitMesh) LavaSnowMesh.Release(change.SplitMesh);
        }

        // Daily maps pick some materials after load. Recoat after PEAK chooses the variant.
        [HarmonyPatch(typeof(ChildMaterialSwapper), nameof(ChildMaterialSwapper.ApplyRandomTheme))]
        private static class NativeThemeChange
        {
            private static void Prefix(ChildMaterialSwapper __instance, out MeshRenderer[] __state)
            {
                __state = null;
                if (!terrainPrepared || __instance.gameObject.scene != scene) return;
                __state = __instance.GetComponentsInChildren<MeshRenderer>(true);
                foreach (var renderer in __state)
                {
                    if (!changes.TryGetValue(renderer, out var change)) continue;
                    Restore(renderer, change);
                    changes.Remove(renderer);
                }
            }

            private static void Postfix(MeshRenderer[] __state)
            {
                TrackSurface.ThemeChanged();
                if (__state == null) return;
                foreach (var renderer in __state)
                    if (regions.ContainsKey(renderer)) pending.Add(renderer);
            }
        }

        private static void RestoreTerrain()
        {
            foreach (var pair in changes) Restore(pair.Key, pair.Value);
            pending.Clear();
            branches.Clear();
            toVisit.Clear();
            branchRenderers.Clear();
            singleCoats.Clear();
            capModel = null;
            branchIndex = 0;
            indexing = false;
            changes.Clear();
            regions.Clear();
            snowyHolds.Clear();
            slots.Clear();
            foreach (var entry in meadow)
                if (entry.Pool.material == entry.Winter) entry.Pool.material = entry.Original;
            meadow.Clear();
            if (cap) cap.Release();
            cap = null;
            foreach (var citadel in citadels.Values) citadel.Release();
            citadels.Clear();
            ascentTerrain.Clear();
            ascentLava.Clear();
            ascentVoidRegistered = false;
            firstAscentStage = null;
            warmedAscentStage = null;
            LavaSnowMesh.Reset();
            SnowSurfaces.Reset();
            cursor = 0;
            terrainPrepared = false;
        }

        internal static void Reset()
        {
            RestoreTerrain();
            Snowfall.Reset();
            scene = default;
            map = null;
            lava = null;
            ascent = false;
            active = 0;
            nextSearch = 0;
        }
    }
}
