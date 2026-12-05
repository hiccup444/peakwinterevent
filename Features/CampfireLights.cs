using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace PeakWinterEvent
{
    internal static class CampfireLights
    {
        private sealed class Camp
        {
            internal Campfire Fire;
            internal Transform Props;
            internal Collider First, Second;
            internal MeshRenderer Strand;
            internal ParticleSystem Halo;
            internal Mesh Mesh;
            internal float NextAttempt;
            internal bool Lit;

            internal void Remove()
            {
                if (Strand)
                {
                    Strand.gameObject.SetActive(false);
                    Object.Destroy(Strand.gameObject);
                }
                if (Mesh) Object.Destroy(Mesh);
                Strand = null;
                Halo = null;
                Mesh = null;
            }
        }

        private static readonly List<Camp> camps = new List<Camp>();
        private static readonly List<Campfire> activeFires =
            AccessTools.StaticFieldRefAccess<Campfire, List<Campfire>>("ALL_CAMPFIRES");
        private static readonly float[] lateralOffsets = { 0, .35f, -.35f, .8f, -.8f, 1.5f, -1.5f, 2.3f, -2.3f };
        private static readonly float[] tieHeights = { 4.5f, 3.7f, 5.3f };
        private static Scene scene;
        private static float nextTick;
        private static Mesh template;
        private static bool ownsTemplate;
        private static float[] anchorX;
        private static readonly List<Vector3> lamps = new List<Vector3>();
        private static Material[] materials;
        private static Material glowMaterial;
        private static Texture2D glowTexture;
        private static MaterialPropertyBlock dim, idleGlow;

        internal static void Apply(Scene current, bool enabled)
        {
            if (!enabled || scene != current) Reset();
            if (enabled && current.IsValid() &&
                (current.name == "WilIsland" || current.name.StartsWith("Level_", StringComparison.Ordinal)))
                scene = current;
        }

        internal static void Tick()
        {
            if (!scene.isLoaded || Time.unscaledTime < nextTick) return;
            nextTick = Time.unscaledTime + .7f;
            // PEAK replaces camps as the next biome loads.
            foreach (var fire in activeFires)
            {
                if (!fire || fire.gameObject.scene != scene || fire.advanceToSegment == Segment.Beach || IsTracked(fire)) continue;
                for (var part = fire.transform.parent; part; part = part.parent)
                {
                    if (!part.name.EndsWith("_Campfire", StringComparison.Ordinal)) continue;
                    var props = part.Find("Props");
                    if (props) camps.Add(new Camp { Fire = fire, Props = props });
                    break;
                }
            }
            for (int i = camps.Count - 1; i >= 0; i--)
            {
                var camp = camps[i];
                if (!camp.Fire || !camp.Fire.isActiveAndEnabled || !camp.Props)
                {
                    camp.Remove();
                    camps.RemoveAt(i);
                    continue;
                }
                if (camp.Strand && (!Active(camp.First) || !Active(camp.Second))) camp.Remove();
                if (!camp.Strand)
                {
                    if (Time.unscaledTime < camp.NextAttempt) continue;
                    camp.NextAttempt = Time.unscaledTime + 10f;
                    TryHang(camp);
                }
                if (camp.Strand && camp.Lit != camp.Fire.Lit) SetGlow(camp);
            }
        }

        private static bool IsTracked(Campfire fire)
        {
            foreach (var camp in camps) if (camp.Fire == fire) return true;
            return false;
        }

        private static bool Active(Collider trunk) => trunk && trunk.enabled && trunk.gameObject.activeInHierarchy;

        private static bool IsTreeTrunk(MeshCollider collider)
        {
            string name = collider.name;
            return !collider.isTrigger && collider.enabled && (name == "PalmMesh" ||
                name.StartsWith("Mesh_Tallow_", StringComparison.Ordinal) ||
                name.StartsWith("Mesh_Smillow_", StringComparison.Ordinal) ||
                name == "Ice_Pine1" || name == "Ice_Pine2" ||
                (collider.sharedMesh && collider.sharedMesh.name == "MushroomBase" &&
                 collider.transform.parent && collider.transform.parent.name.StartsWith("Mushroom tree ", StringComparison.Ordinal)));
        }

        private static bool TiePoint(Collider trunk, Vector3 toward, float height, out Vector3 point)
        {
            point = default;
            var bounds = trunk.bounds;
            if (bounds.min.y >= height || bounds.max.y < height + .15f) return false;
            float reach = bounds.extents.magnitude + .4f;
            var start = bounds.center + toward * reach;
            start.y = height;
            var side = Vector3.Cross(Vector3.up, toward);
            foreach (float offset in lateralOffsets)
            {
                var ray = new Ray(start + side * offset, -toward);
                if (!trunk.Raycast(ray, out var hit, reach * 2)) continue;
                point = hit.point - toward * .06f;
                return true;
            }
            return false;
        }

        private static void TryHang(Camp camp)
        {
            var fire = camp.Fire.transform.position;
            var trunks = new List<Collider>();
            foreach (Transform group in camp.Props)
            {
                if (!(group.name == "Tree" || group.name.StartsWith("Tree (", StringComparison.Ordinal))) continue;
                foreach (var collider in group.GetComponentsInChildren<MeshCollider>())
                    if (IsTreeTrunk(collider) && Vector3.Distance(fire, collider.transform.position) <= 22f)
                        trunks.Add(collider);
            }
            Vector3 left = default, right = default;
            Collider first = null, second = null;
            float best = float.MaxValue;
            for (int i = 0; i < trunks.Count; i++)
            {
                for (int j = i + 1; j < trunks.Count; j++)
                {
                    var a = trunks[i];
                    var b = trunks[j];
                    var chord = Vector3.ProjectOnPlane(b.bounds.center - a.bounds.center, Vector3.up);
                    if (chord.sqrMagnitude < 16f || chord.sqrMagnitude > 441f) continue;
                    var dir = chord.normalized;
                    foreach (float tieHeight in tieHeights)
                    {
                        float height = fire.y + tieHeight;
                        if (!TiePoint(a, dir, height, out var start) || !TiePoint(b, -dir, height, out var end)) continue;
                        var delta = end - start;
                        float length = delta.magnitude;
                        if (length < 3.8f || length > 19f) continue;
                        var along = Mathf.Clamp01(Vector3.Dot(fire - start, delta) / delta.sqrMagnitude);
                        var nearest = start + delta * along - fire;
                        nearest.y = 0f;
                        if (nearest.sqrMagnitude < 5f) continue;
                        float score = Mathf.Abs(nearest.magnitude - 4f) + Mathf.Abs(length - 8f) * .45f;
                        if (score >= best || !ClearSpan(start, end, a, b)) continue;
                        best = score;
                        first = a;
                        second = b;
                        left = start;
                        right = end;
                        break;
                    }
                }
            }
            if (!first) return;

            LoadLights();
            var mesh = FitStrand(Vector3.Distance(left, right));
            var go = new GameObject("Winter Campfire Lights");
            go.transform.SetPositionAndRotation((left + right) * .5f,
                Quaternion.LookRotation(Vector3.Cross((right - left).normalized, Vector3.up), Vector3.up));
            go.transform.SetParent(camp.Fire.transform, true);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            camp.Strand = go.AddComponent<MeshRenderer>();
            camp.Strand.sharedMaterials = materials;
            camp.Halo = AddHalos(go.transform, Vector3.Distance(left, right));
            camp.Mesh = mesh;
            camp.First = first;
            camp.Second = second;
            SetGlow(camp);
        }

        private static bool ClearSpan(Vector3 start, Vector3 end, Collider a, Collider b)
        {
            var previous = start;
            for (int i = 1; i <= 8; i++)
            {
                float t = i / 8f;
                var point = Vector3.Lerp(start, end, t) - Vector3.up * (4f * 1.25f * t * (1 - t));
                if (Physics.Linecast(previous, point, out var hit, HelperFunctions.terrainMapMask,
                    QueryTriggerInteraction.Ignore) && hit.collider != a && hit.collider != b) return false;
                previous = point;
            }
            return true;
        }

        private static void LoadLights()
        {
            if (template) return;
            var original = WinterAssets.Load<Mesh>("airport.acredlights");
            var pair = new[] { WinterAssets.Load<Material>("airport.m-holidayprops"),
                WinterAssets.Load<Material>("airport.m-holidaylights") };
            var mesh = original.isReadable ? original : WinterAssets.CopyRenderBuffers(original);
            try
            {
                var centers = BulbCenters(mesh);
                var tint = pair[1].GetColor("_Tint");
                var dimGlass = new MaterialPropertyBlock();
                dimGlass.SetColor("_Tint", new Color(tint.r * .006f, tint.g * .006f, tint.b * .006f, tint.a));
                var standby = new MaterialPropertyBlock();
                standby.SetColor("_Color", new Color(.85f, .75f, .64f, .48f));
                dim = dimGlass;
                idleGlow = standby;
                anchorX = centers;
                materials = pair;
                ownsTemplate = mesh != original;
                template = mesh;
            }
            catch { if (mesh != original) Object.Destroy(mesh); throw; }
        }

        private static void SetGlow(Camp camp)
        {
            camp.Lit = camp.Fire.Lit;
            camp.Strand.SetPropertyBlock(camp.Lit ? null : dim, 1);
            if (camp.Halo) camp.Halo.GetComponent<ParticleSystemRenderer>().SetPropertyBlock(camp.Lit ? null : idleGlow);
        }

        private static ParticleSystem AddHalos(Transform strand, float span)
        {
            if (lamps.Count == 0) return null;
            if (!glowMaterial)
            {
                var shader = Shader.Find("Sprites/Default");
                if (!shader) return null;
                const int size = 32;
                glowTexture = new Texture2D(size, size, TextureFormat.RGBA32, false)
                    { name = "Camp bulb halo", wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave };
                var pixels = new Color32[size * size];
                for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float dx = (2f * x + 1f) / size - 1f, dy = (2f * y + 1f) / size - 1f;
                    float alpha = Mathf.Max(0f, 1f - Mathf.Sqrt(dx * dx + dy * dy));
                    pixels[y * size + x] = new Color(1f, 1f, 1f, alpha * alpha);
                }
                glowTexture.SetPixels32(pixels);
                glowTexture.Apply(false, true);
                glowMaterial = new Material(shader) { name = "Camp bulb glow", mainTexture = glowTexture, hideFlags = HideFlags.DontSave };
            }
            var obj = new GameObject("Lit glass glow");
            obj.transform.SetParent(strand, false);
            var ps = obj.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            main.maxParticles = lamps.Count;
            var emission = ps.emission;
            emission.enabled = false;
            var renderer = obj.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = glowMaterial;
            renderer.minParticleSize = .013f;
            renderer.maxParticleSize = .12f;
            var particles = new ParticleSystem.Particle[lamps.Count];
            for (int i = 0; i < particles.Length; i++)
            {
                var p = lamps[i];
                p.x = (p.x - template.bounds.center.x) * span / template.bounds.size.x;
                p.y *= 1.78f; p.z *= 1.78f;
                particles[i].position = p;
                particles[i].startColor = new Color32(255, 211, 111, 255);
                particles[i].startSize = .53f;
                particles[i].remainingLifetime = particles[i].startLifetime = float.MaxValue;
            }
            ps.SetParticles(particles, particles.Length);
            ps.Pause();
            return ps;
        }

        private static Mesh FitStrand(float span)
        {
            var mesh = Object.Instantiate(template);
            var vertices = mesh.vertices;
            var bounds = template.bounds;
            float wireStretch = span / bounds.size.x;
            const float bulbScale = 1.78f;
            for (int i = 0; i < vertices.Length; i++)
            {
                var vertex = vertices[i];
                float x = anchorX[i];
                vertices[i] = new Vector3((x - bounds.center.x) * wireStretch + (vertex.x - x) * bulbScale,
                    vertex.y * bulbScale, vertex.z * bulbScale);
            }
            mesh.name = "Winter Campfire Strand";
            mesh.vertices = vertices;
            mesh.RecalculateBounds();
            mesh.UploadMeshData(true);
            return mesh;
        }

        private static float[] BulbCenters(Mesh mesh)
        {
            var vertices = mesh.vertices;
            var centers = new float[vertices.Length];
            var triangles = mesh.GetTriangles(1);
            var parents = new int[vertices.Length];
            var seams = new Dictionary<Vector3, int>();
            for (int i = 0; i < parents.Length; i++) { parents[i] = i; centers[i] = vertices[i].x; }
            foreach (int i in triangles)
            {
                if (seams.TryGetValue(vertices[i], out int shared)) parents[i] = shared;
                else seams.Add(vertices[i], i);
            }
            int Root(int i)
            {
                while (parents[i] != i) { parents[i] = parents[parents[i]]; i = parents[i]; }
                return i;
            }
            for (int i = 0; i < triangles.Length; i += 3)
            {
                int root = Root(triangles[i]);
                parents[Root(triangles[i + 1])] = root;
                parents[Root(triangles[i + 2])] = root;
            }
            var bounds = new Dictionary<int, Bounds>();
            foreach (int i in triangles)
            {
                int root = Root(i);
                if (!bounds.TryGetValue(root, out var box)) box = new Bounds(vertices[i], Vector3.zero);
                else box.Encapsulate(vertices[i]);
                bounds[root] = box;
            }
            lamps.Clear();
            foreach (var bulb in bounds.Values) lamps.Add(bulb.center);
            foreach (int i in triangles) centers[i] = bounds[Root(i)].center.x;
            return centers;
        }

        internal static void Reset()
        {
            foreach (var camp in camps) camp.Remove();
            camps.Clear();
            scene = default;
            nextTick = 0f;
        }

        internal static void Unload()
        {
            Reset();
            if (ownsTemplate && template) Object.Destroy(template);
            if (glowMaterial) Object.Destroy(glowMaterial);
            if (glowTexture) Object.Destroy(glowTexture);
            glowMaterial = null;
            glowTexture = null;
            lamps.Clear();
            template = null;
            ownsTemplate = false;
            anchorX = null;
            materials = null;
            dim = null;
            idleGlow = null;
        }
    }
}
