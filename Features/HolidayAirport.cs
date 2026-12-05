using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace PeakWinterEvent
{
    internal static class HolidayAirport
    {
        private static AirportLayout layout;

        private static readonly List<AssetBundleRequest> loads = new List<AssetBundleRequest>();

        private static Task<AirportLayout> reading;
        private static bool queued;

        internal static void Begin()
        {
            // Only parse the layout off-thread.
            if (layout == null && reading == null) reading = Task.Run(ReadLayout);
            loads.Clear();
            queued = false;
        }

        private static AirportLayout ReadLayout()
        {
            using var stream = typeof(HolidayAirport).Assembly.GetManifestResourceStream("PeakWinterEvent.AirportLayout");
            if (stream == null) throw new InvalidDataException("Missing December Airport layout");
            var result = (AirportLayout)new DataContractJsonSerializer(typeof(AirportLayout)).ReadObject(stream);
            if (result?.nodes?.Length != 139) throw new InvalidDataException("Incomplete December Airport layout");
            return result;
        }

        private static void QueueAssets()
        {
            WinterAssets.OpenBundle();
            Queue<Cubemap>(layout.probe.cube);
            Queue<Texture3D>(layout.volume.key);
            Queue<Material>("snow.flake-material");
            foreach (var node in layout.nodes)
            {
                Queue<Mesh>(node.mesh);
                Queue<Mesh>(node.collisionMesh);
                if (node.materials != null) foreach (var key in node.materials) Queue<Material>(key);
            }
        }

        private static void Queue<T>(string key) where T : Object
        {
            if (string.IsNullOrEmpty(key)) return;
            var request = WinterAssets.Preload<T>(key);
            if (request != null && !loads.Contains(request)) loads.Add(request);
        }

        internal static bool Ready()
        {
            if (layout == null)
            {
                if (!reading.IsCompleted) return false;
                layout = reading.GetAwaiter().GetResult();
                reading = null;
            }
            if (!queued)
            {
                QueueAssets();
                queued = true;
            }
            for (int i = loads.Count - 1; i >= 0; i--)
            {
                if (!loads[i].isDone) return false;
                loads.RemoveAt(i);
            }
            return true;
        }

        internal static void Build(Transform map, List<GameObject> attachments)
        {
            if (!map.Find("BL_Airport") || !map.Find("Photobooth")) return;
            foreach (var existing in attachments)
                if (existing && existing.activeSelf && existing.scene == map.gameObject.scene) return;

            SpecialDayZone nativeZone = null;
            foreach (var root in map.gameObject.scene.GetRootGameObjects())
                if (root.name == "SpecialDay Airport" && root.TryGetComponent(out nativeZone)) break;

            var holder = new GameObject("Winter Airport");
            holder.SetActive(false);
            holder.transform.SetParent(map, false);
            var lighting = holder.AddComponent<AirportLighting>();
            string stage = "hierarchy";
            try
            {
                var cube = Required<Cubemap>(layout.probe.cube);
                var reflections = new MaterialPropertyBlock();
                // The December shader predates URP's probe atlas.
                reflections.SetTexture("_GlossyEnvironmentCubeMap", cube);
                reflections.SetVector("_GlossyEnvironmentCubeMap_HDR", new Vector4(1, 1, 0, 0));
                var nodes = new Transform[layout.nodes.Length];
                for (int i = 0; i < nodes.Length; i++)
                {
                    var entry = layout.nodes[i];
                    stage = entry.name;
                    var parent = entry.parent < 0 ? holder.transform : nodes[entry.parent];
                    var go = i == layout.lightNode && nativeZone && nativeZone.specialLight
                        ? Object.Instantiate(nativeZone.specialLight.gameObject, parent, false)
                        : new GameObject(entry.name);
                    go.name = entry.name;
                    var t = nodes[i] = go.transform;
                    t.SetParent(parent, false);
                    t.SetLocalPositionAndRotation(entry.position, entry.rotation);
                    t.localScale = entry.scale;
                    go.layer = entry.layer;
                    go.SetActive(entry.active);
                    if (!string.IsNullOrEmpty(entry.mesh))
                    {
                        go.AddComponent<MeshFilter>().sharedMesh = Required<Mesh>(entry.mesh);
                        var renderer = go.AddComponent<MeshRenderer>();
                        renderer.sharedMaterials = Array.ConvertAll(entry.materials, Required<Material>);
                        for (int slot = 0; slot < entry.materials.Length; slot++)
                            if (entry.materials[slot] == "airport.m-holidaymetallic") renderer.SetPropertyBlock(reflections, slot);
                    }
                    switch (entry.collider)
                    {
                        case "box":
                            var box = go.AddComponent<BoxCollider>();
                            box.center = entry.center;
                            box.size = entry.size;
                            break;
                        case "sphere":
                            var sphere = go.AddComponent<SphereCollider>();
                            sphere.center = entry.center;
                            sphere.radius = entry.radius;
                            break;
                        case "mesh":
                            var collision = go.AddComponent<MeshCollider>();
                            collision.cookingOptions = (MeshColliderCookingOptions)entry.cooking;
                            collision.convex = entry.convex;
                            collision.sharedMesh = Required<Mesh>(entry.collisionMesh);
                            break;
                    }
                }
                stage = "directional light";
                var lightNode = nodes[layout.lightNode].gameObject;
                if (!lightNode.TryGetComponent<Light>(out var light)) light = lightNode.AddComponent<Light>();
                layout.light.Apply(light);
                stage = "lighting zone";
                var zone = nodes[layout.zoneNode].gameObject.AddComponent<SpecialDayZone>();
                layout.zone.Apply(zone, light);
                stage = "reflection probe";
                var probe = nodes[layout.probeNode].gameObject.AddComponent<ReflectionProbe>();
                layout.probe.Apply(probe, cube);
                stage = "baked lighting volume";
                foreach (var point in layout.pointLights) point.AddTo(holder.transform);
                holder.AddComponent<AirportVolume>().Configure(layout.volume, Required<Texture3D>(layout.volume.key));
                var wall = map.Find("Climbing Wall/Climbing wall")?.GetComponent<MeshRenderer>();
                lighting.Configure(nativeZone, zone, wall, Required<Material>("airport.m-holidaylights").shader);
                stage = "exterior snowfall";
                AirportSnow.AddTo(holder.transform);
                holder.SetActive(true);
                attachments.Add(holder);
            }
            catch (Exception error)
            {
                holder.SetActive(false);
                Object.Destroy(holder);
                throw new InvalidDataException("Could not restore Airport " + stage, error);
            }
        }

        private static T Required<T>(string key) where T : Object
        {
            var value = WinterAssets.Load<T>(key);
            if (!value) throw new InvalidDataException("Missing December Airport asset " + key);
            return value;
        }
    }

    internal sealed class AirportLighting : MonoBehaviour
    {
        private SpecialDayZone nativeZone;
        private SpecialDayZone holidayZone;
        private SpecialDayManager manager;
        private bool nativeWasActive;
        private MeshRenderer climbingWall;
        private Shader wallShader;
        private Material originalWall, holidayWall;
        private int wallSlot = -1;

        internal void Configure(SpecialDayZone native, SpecialDayZone holiday, MeshRenderer wall, Shader archivedShader)
        {
            nativeZone = native;
            holidayZone = holiday;
            climbingWall = wall;
            wallShader = archivedShader;
        }

        private void OnEnable()
        {
            nativeWasActive = nativeZone && nativeZone.gameObject.activeSelf;
            if (nativeWasActive) nativeZone.gameObject.SetActive(false);
            manager = SpecialDayManager.instance;
            // The host's setting can arrive after Start.
            if (manager && manager.zones != null && Array.IndexOf(manager.zones, holidayZone) < 0)
                manager.AddZone(holidayZone);
            if (climbingWall)
            {
                var materials = climbingWall.sharedMaterials;
                wallSlot = Array.FindIndex(materials, m => m && m.name == "Climbing Wall");
                if (wallSlot >= 0)
                {
                    originalWall = materials[wallSlot];
                    // The December shader draws the dark wall behind the holds.
                    holidayWall = new Material(originalWall) { name = originalWall.name, shader = wallShader };
                    holidayWall.shaderKeywords = originalWall.shaderKeywords;
                    materials[wallSlot] = holidayWall;
                    climbingWall.sharedMaterials = materials;
                }
            }
        }

        private void OnDisable()
        {
            if (climbingWall && holidayWall)
            {
                var materials = climbingWall.sharedMaterials;
                if (wallSlot >= 0 && wallSlot < materials.Length && materials[wallSlot] == holidayWall)
                {
                    materials[wallSlot] = originalWall;
                    climbingWall.sharedMaterials = materials;
                }
            }
            if (holidayWall) Destroy(holidayWall);
            if (manager && manager.zones != null)
                manager.zones = Array.FindAll(manager.zones, zone => zone && zone != holidayZone);
            if (nativeWasActive && nativeZone) nativeZone.gameObject.SetActive(true);
        }
    }

    // Populated from the Steam 1.50.b Airport scene.
#pragma warning disable CS0649
    [DataContract]
    internal sealed class AirportLayout
    {
        [DataMember] public AirportNode[] nodes;
        [DataMember] public int zoneNode, lightNode, probeNode;
        [DataMember] public AirportZone zone;
        [DataMember] public AirportLight light;
        [DataMember] public AirportProbe probe;
        [DataMember] public AirportVolumeData volume;
        [DataMember] public AirportPointLight[] pointLights;
    }

    [DataContract]
    internal sealed class AirportNode
    {
        [DataMember] public string name, mesh, collider, collisionMesh;
        [DataMember] public string[] materials;
        [DataMember] public int parent, layer, cooking;
        [DataMember] public Vector3 position, scale, center, size;
        [DataMember] public Quaternion rotation;
        [DataMember] public float radius;
        [DataMember] public bool active, convex;
    }

    [DataContract]
    internal sealed class AirportZone
    {
        [DataMember] public bool overrideSun, customSun, customColors, overrideFog;
        [DataMember] public float day, night, fog, blend;
        [DataMember] public Color sun, top, mid, bottom;
        [DataMember] public Vector3 boundsSize;

        internal void Apply(SpecialDayZone target, Light light)
        {
            target.globalZone = false;
            target.overrideSun = overrideSun;
            target.daylLightIntensity = day;
            target.nightLightIntensity = night;
            target.specialSunColor = sun;
            target.useCustomSun = customSun;
            target.specialLight = light;
            target.useCustomColorVals = customColors;
            target.specialTopColor = top;
            target.specialMidColor = mid;
            target.specialBottomColor = bottom;
            target.globalShaderVals = Array.Empty<ShaderVal>();
            target.overrideFog = overrideFog;
            target.fogDensity = fog;
            target.blendSize = blend;
            target.bounds = new Bounds(target.transform.position, boundsSize);
            target.outerBounds = new Bounds(target.transform.position, boundsSize + Vector3.one * blend);
        }
    }

    [DataContract]
    internal sealed class AirportLight
    {
        [DataMember] public Color color;
        [DataMember] public float intensity, range, bias, normalBias, strength, near, temperature, bounce;
        [DataMember] public int shadows;
        [DataMember] public bool useTemperature;

        internal void Apply(Light target)
        {
            target.type = LightType.Directional;
            target.color = color;
            target.intensity = intensity;
            target.range = range;
            target.shadows = (LightShadows)shadows;
            target.shadowBias = bias;
            target.shadowNormalBias = normalBias;
            target.shadowStrength = strength;
            target.shadowNearPlane = near;
            target.colorTemperature = temperature;
            target.useColorTemperature = useTemperature;
            target.bounceIntensity = bounce;
        }
    }

    [DataContract]
    internal sealed class AirportProbe
    {
        [DataMember] public string cube;
        [DataMember] public Vector3 size, center;
        [DataMember] public int importance, resolution, clear;
        [DataMember] public float near, far, intensity, blend;
        [DataMember] public bool box, hdr;
        [DataMember] public Color background;

        internal void Apply(ReflectionProbe target, Cubemap texture)
        {
            target.mode = ReflectionProbeMode.Custom;
            target.customBakedTexture = texture;
            target.center = center;
            target.size = size;
            target.nearClipPlane = near;
            target.farClipPlane = far;
            target.intensity = intensity;
            target.blendDistance = blend;
            target.importance = importance;
            target.resolution = resolution;
            target.boxProjection = box;
            target.hdr = hdr;
            target.clearFlags = (ReflectionProbeClearFlags)clear;
            target.backgroundColor = background;
        }
    }
#pragma warning restore CS0649
}



