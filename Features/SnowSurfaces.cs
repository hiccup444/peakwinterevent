using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace PeakWinterEvent
{
    internal static class SnowSurfaces
    {
        private static readonly Dictionary<(Material, SnowRegion), Material> replacements = new Dictionary<(Material, SnowRegion), Material>();

        private static readonly Dictionary<string, Material> terrainMaterials = new Dictionary<string, Material>(StringComparer.Ordinal);
        private static readonly List<Material> owned = new List<Material>();

        private static readonly Dictionary<string, Shader> installedShaders = new Dictionary<string, Shader>(StringComparer.Ordinal);
        private static readonly HashSet<Shader> seenShaders = new HashSet<Shader>();
        private static readonly List<Material> shaderSlots = new List<Material>();
        private static readonly Dictionary<Material, float> trackSlopes = new Dictionary<Material, float>();

        internal static bool CanLeaveTrack(RaycastHit hit) => TrackSurface.TryContact(ref hit);
        internal static bool TryTrackContact(ref RaycastHit hit) => TrackSurface.TryContact(ref hit);

        internal static float TrackSlope(Material material, bool nativeAlpine)
        {
            if (!material) return 2f;
            if (trackSlopes.TryGetValue(material, out float slope)) return slope;
            if (!nativeAlpine) return 2f;
            string name = material.name;
            if (name.EndsWith(" (Instance)", StringComparison.Ordinal)) name = name.Substring(0, name.Length - 11);
            switch (name)
            {
                case "M_snow-UV": return .5f;
                case "M_Rock_ice": return TopSlope(material, .554f);
                case "M_Rock_peak Snow": return TopSlope(material);
                default: return 2f;
            }
        }

        private static float TopSlope(Material material, float fallback = .736f)
        {
            if (!material.HasProperty("_TopSurfaceTightness")) return fallback;
            var ramp = material.GetVector("_TopSurfaceTightness");
            return Mathf.Clamp((ramp.x + ramp.y) * .5f, .5f, 1f);
        }

        private static readonly string[] climbMaterials = { "shore-rock", "shore-basalt", "tropics-rock", "forest-rock",
            "mesa-sand", "summit-rock", "cap-material", "plane", "bark", "bush", "cactus", "canopy", "fern",
            "mushroom", "palm", "palm-opaque", "pine", "thorns" };
        private static readonly List<AssetBundleRequest> terrainLoads = new List<AssetBundleRequest>();

        internal static void QueueTerrainAssets()
        {
            WinterAssets.OpenBundle();
            terrainLoads.Clear();
            foreach (var key in climbMaterials)
            {
                var request = WinterAssets.Preload<Material>("snow." + key);
                if (request != null) terrainLoads.Add(request);
            }
            var cap = WinterAssets.Preload<Mesh>("snow.cap-mesh");
            if (cap != null) terrainLoads.Add(cap);
        }

        internal static bool TerrainAssetsReady()
        {
            while (terrainLoads.Count != 0)
            {
                int last = terrainLoads.Count - 1;
                if (!terrainLoads[last].isDone) return false;
                terrainLoads.RemoveAt(last);
            }
            return true;
        }

        internal static void CaptureInstalledShaders(MeshRenderer renderer)
        {
            // The bundle has identically named shaders. Use the versions on the daily map.
            if (installedShaders.Count == 3) return;
            renderer.GetSharedMaterials(shaderSlots);
            foreach (var material in shaderSlots)
            {
                if (!material) continue;
                var shader = material.shader;
                if (!shader || !seenShaders.Add(shader)) continue;
                var name = shader.name;
                switch (name)
                {
                    case "W/Peak_Rock": case "GD/FoliageGD": case "GD/FoliageGD-Opaque":
                        installedShaders[name] = shader;
                        break;
                }
            }
        }

        internal static Material TerrainMaterial(string key)
        {
            if (terrainMaterials.TryGetValue(key, out var result)) return result;
            var archived = WinterAssets.Load<Material>("snow." + key);
            // Keep the winter textures but use the installed game's lighting shader.
            if (installedShaders.TryGetValue(archived.shader.name, out var installedShader) && installedShader != archived.shader)
            {
                result = new Material(archived) { name = archived.name, shader = installedShader, hideFlags = HideFlags.DontSave };
                owned.Add(result);
            }
            else result = archived;
            terrainMaterials.Add(key, result);
            switch (key)
            {
                case "shore-basalt": trackSlopes[result] = TopSlope(result, .982f); break;
                case "shore-rock": case "tropics-rock":
                case "forest-rock": case "mesa-sand": case "summit-rock":
                    trackSlopes[result] = TopSlope(result);
                    break;
            }
            return result;
        }

        internal static Material Get(Material source, SnowRegion region)
        {
            var key = (source, region);
            if (replacements.TryGetValue(key, out var winter)) return winter;
            string name = source.name;
            if (name.EndsWith(" (Instance)", StringComparison.Ordinal)) name = name.Substring(0, name.Length - 11);
            if ((region == SnowRegion.Summit || region == SnowRegion.GloomPeak) && SummitGarden(source, name, out winter))
            {
                replacements.Add(key, winter);
                return winter;
            }
            if (region == SnowRegion.GloomPeak)
                winter = ExtendedSurface(source, name, SnowRegion.Gloom);
            else if (region == SnowRegion.Citadel)
                winter = name == "M_temple_stone_Citadel" || name == "M_temple_stone_Dagger" ? CitadelStone(source) : null;
            else if (region == SnowRegion.Caldera || region == SnowRegion.Gloom || region == SnowRegion.VoidShore)
                winter = ExtendedSurface(source, name, region);
            else
            {
                var asset = Match(name, region);
                winter = asset == null ? null : TerrainMaterial(asset);
            }
            replacements.Add(key, winter);
            return winter;
        }

        private static Material CitadelStone(Material source)
        {
            var masonry = Clone(source);
            masonry.SetColor("_Tint", new Color(.86f, .93f, .95f));
            masonry.SetColor("_BaseColor", new Color(.14f, .38f, .33f, .96f));
            masonry.SetColor("_Color1", new Color(.10f, .23f, .24f, 1f));
            masonry.SetColor("_Color21", new Color(.30f, .12f, .12f, .72f));
            masonry.SetColor("_TopColor", new Color(.44f, .48f, .45f));
            return masonry;
        }

        private static bool SummitGarden(Material source, string name, out Material plant)
        {
            plant = null;
            if (name == "M_Grass_GD 1")
            {
                plant = Clone(source);
                plant.SetColor("_Tint", new Color(.93f, .98f, 1f));
                plant.SetColor("_TopColor", new Color(.52f, .70f, .69f));
                plant.SetColor("_TopColor1", new Color(.91f, .97f, 1f, .83f));
                plant.SetColor("_TopColor2", new Color(.32f, .53f, .61f, .58f));
            }
            else if (name == "Wildflowers" || name == "M_Foliage Hibiscus 1")
            {
                plant = Clone(source);
                plant.SetColor("_BaseColor", new Color(.91f, .96f, 1f, .98f));
                plant.SetColor("_Color1", new Color(.76f, .87f, .96f, .72f));
                plant.SetColor("_Color2", new Color(.41f, .59f, .68f, .62f));
                plant.SetColor("_Tint", new Color(.96f, .99f, 1f));
                if (name == "Wildflowers" && source.GetTexture("_Shape") is Texture2D atlas)
                    WinterWildflowers.ColorAtlas(plant, atlas);
            }
            return plant;
        }

        private static Material ExtendedSurface(Material source, string name, SnowRegion region)
        {
            switch (region)
            {
                case SnowRegion.Caldera:
                    return name == "M_Rock_Volcano" ? TerrainMaterial("summit-rock") : null;
                case SnowRegion.Gloom:
                    switch (name)
                    {
                        case "M_Rock": case "M_Rock 1": case "M_Rock_peak": case "M_Rock_Volcano":
                            return SnowyRock(source, .78f);
                        case "M_temple_stone_Citadel": case "M_temple_stone_Dagger":
                            return SnowyRock(source, .65f, keepPaving: true);
                        case "M_SwampRock": case "M_SwampRock_Swampy": case "M_SwampRock_Swampy_1": case "M_SwampRock_Swampy_2":
                            return SnowyRock(source);
                        case "M_Willow_Swamp": return FrostedLeaves(source, .60f);
                    }
                    break;
                case SnowRegion.VoidShore:
                    switch (name)
                    {
                        case "M_Petrified_Stone": case "M_Petrified_Stone 1": case "Petrified Salt Rock":
                            return SnowyRock(source);
                        case "M_jungle_leaves Petrified": case "M_Foliage_Bush void": case "M_Foliage_Bush 4":
                            return FrostedLeaves(source);
                    }
                    break;
            }
            return null;
        }

        private static Material SnowyRock(Material source, float coverage = 1f, bool keepPaving = false)
        {
            var snow = TerrainMaterial("summit-rock");
            var shader = source.shader;
            if (shader.name != snow.shader.name || !source.HasProperty("_TopColorAmount")) return null;
            var coat = Clone(source);
            // Only copy the snow layer. The cliff sides keep their own rock texture.
            for (int i = 0; i < shader.GetPropertyCount(); i++)
            {
                var property = shader.GetPropertyName(i);
                bool top = property.StartsWith("_Top", StringComparison.Ordinal) &&
                    !property.StartsWith("_TopDown", StringComparison.Ordinal);
                if (!top && property != "_FlipTop1" && property != "_UVTopColor" &&
                    property != "_UseLocalTopColor" && property != "_LocalTopDirection") continue;
                if (keepPaving && (property == "_TopTex" || property == "_TopTex2" ||
                    property == "_TopUV1" || property == "_TopUV2")) continue;
                int id = shader.GetPropertyNameId(i);
                if (!snow.HasProperty(id)) continue;
                switch (shader.GetPropertyType(i))
                {
                    case ShaderPropertyType.Color: coat.SetColor(id, snow.GetColor(id)); break;
                    case ShaderPropertyType.Vector: coat.SetVector(id, snow.GetVector(id)); break;
                    case ShaderPropertyType.Float: case ShaderPropertyType.Range:
                        coat.SetFloat(id, snow.GetFloat(id)); break;
                    case ShaderPropertyType.Texture:
                        coat.SetTexture(id, snow.GetTexture(id));
                        coat.SetTextureScale(id, snow.GetTextureScale(id));
                        coat.SetTextureOffset(id, snow.GetTextureOffset(id));
                        break;
                }
            }
            coat.SetFloat("_TopColorAmount", coverage);
            trackSlopes[coat] = TopSlope(coat);
            return coat;
        }

        private static Material FrostedLeaves(Material source, float frost = 1f)
        {
            var snow = TerrainMaterial("canopy");
            if (source.shader.name != snow.shader.name) return null;
            var leaves = Clone(source);
            var color = Color.Lerp(source.GetColor("_BaseColor"), snow.GetColor("_BaseColor"), frost);
            color.a = source.GetColor("_BaseColor").a;
            leaves.SetColor("_BaseColor", color);
            leaves.SetColor("_Tint", Color.Lerp(source.GetColor("_Tint"), snow.GetColor("_Tint"), frost));
            return leaves;
        }

        private static Material Clone(Material source)
        {
            var result = new Material(source) { name = source.name + " (Winter)", hideFlags = HideFlags.DontSave };
            owned.Add(result);
            return result;
        }

        internal static string TerrainFamily(string name)
        {
            switch (name)
            {
                case "M_Forest_rock_Bald": case "M_Forest_rock_purple": case "M_Forest_rock-yellow":
                    return "M_Forest_rock";
                case "M_DesertSand_Variant 1": case "M_DesertSand_Variant 2": case "M_DesertSand_Variant 3":
                    return "M_DesertSand";
                default: return name;
            }
        }

        private static string Match(string name, SnowRegion region)
        {
            if (region == SnowRegion.SummitHold)
            {
                if (name == "M_Rock" || name == "M_Rock_peak" || name == "M_Rock 1") return "tropics-rock";
                region = SnowRegion.Summit;
            }
            switch (TerrainFamily(name))
            {
                case "Plane": return region == SnowRegion.Shore ? "plane" : null;
                case "M_SaltRock": return region == SnowRegion.Shore ? "shore-rock" : null;
                case "M_Basalt": case "M_Basalt_Blue": case "M_Basalt_Red":
                    return region == SnowRegion.Shore ? "shore-basalt" : null;
                case "M_Rock": return region == SnowRegion.Tropics ? "tropics-rock" : null;
                case "M_Thorns": case "M_Thorns_Ivy_1": case "M_Thorns_Ivy_2":
                    return region == SnowRegion.Tropics ? "thorns" : null;
                case "M_FoliagePack TreeLeaves 1": case "M_FoliagePack TreeLeaves 2": case "M_FoliagePack TreeLeaves 1_Opaque":
                case "M_FoliagePack TreeLeaves 1_Bomb": case "M_FoliagePack TreeLeaves 2_Bomb":
                case "M_FoliagePack TreeLeaves 1_Ivy": case "M_FoliagePack TreeLeaves 2_Ivy":
                    return region == SnowRegion.Tropics ? "canopy" : null;
                // The holiday Mesa prefab assigns the cactus and palm material slots in this order.
                case "M_Foliage_Palmtree 5": case "M_Foliage_Palmtree_Ivy": case "M_Foliage_Palmtree_desert":
                    if (region == SnowRegion.Mesa) return "cactus";
                    return region == SnowRegion.Shore || region == SnowRegion.Tropics ? "palm" : null;
                case "M_Foliage_Palmtree 5_Opaque": case "M_Foliage_PalmtreeLeaf_Ivy":
                    if (region == SnowRegion.Mesa) return "palm";
                    return region == SnowRegion.Shore || region == SnowRegion.Tropics ? "palm-opaque" : null;
                case "M_Foliage_Bush 3": case "M_Foliage_Bush_Ivy_2":
                    if (region == SnowRegion.Mesa) return "palm-opaque";
                    return region == SnowRegion.Roots ? null : "bush";
                case "M_Foliage_Bush 2": case "M_Foliage_Bush_Ivy_1":
                    return region == SnowRegion.Roots ? null : "bush";
                case "M_Forest_rock":
                    return region == SnowRegion.Roots ? "forest-rock" : null;
                case "M_Foliage Pine colony": case "M_Foliage Pine colony_purple":
                    return region == SnowRegion.Roots ? "pine" : null;
                case "RedWood": case "RedWood_purple": return region == SnowRegion.Roots ? "bark" : null;
                case "M_Mushroom_tree": case "M_Mushroom_tree_evil": return region == SnowRegion.Roots ? "mushroom" : null;
                case "Fern": case "Fern Dark": case "Fern purple": case "Fern Dark purple":
                    return region == SnowRegion.Roots ? "fern" : null;
                case "M_DesertSand":
                    return region == SnowRegion.Mesa ? "mesa-sand" : null;
                case "M_Rock_peak": case "M_Rock_Volcano": case "M_Rock 1":
                    return region == SnowRegion.Summit ? "summit-rock" : null;
                default: return null;
            }
        }

        internal static void Reset()
        {
            replacements.Clear();
            terrainMaterials.Clear();
            trackSlopes.Clear();
            TrackSurface.Clear();
            installedShaders.Clear();
            seenShaders.Clear();
            shaderSlots.Clear();
            foreach (var material in owned) if (material) UnityEngine.Object.Destroy(material);
            owned.Clear();
            WinterWildflowers.Reset();
        }
    }
}
