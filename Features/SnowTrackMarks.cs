using System.IO;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace PeakWinterEvent
{
    internal static class SnowTrackMarks
    {
        internal const int Capacity = 512;
        private const int FadeTail = 64;
        private const float Lifetime = 85f;
        private const MeshUpdateFlags Upload = MeshUpdateFlags.DontRecalculateBounds |
            MeshUpdateFlags.DontValidateIndices | MeshUpdateFlags.DontResetBoneBounds;

        [StructLayout(LayoutKind.Sequential)]
        private struct Corner
        {
            public Vector3 position;
            public Vector2 uv;
            public Corner(Vector3 p, float u, float v) { position = p; uv = new Vector2(u, v); }
        }

        private static readonly Corner[] corners = new Corner[Capacity * 4];
        private static readonly Color32[] colors = new Color32[Capacity * 4];
        private static readonly double[] born = new double[Capacity];
        private static GameObject root;
        private static MeshRenderer renderer;
        private static Mesh mesh;
        private static Material ink;
        private static Texture2D atlas;
        private static int first, count, pending, sinceTailFade;
        private static double clock, lastTime, nextFade, nextBounds;
        private static Bounds bounds;
        private static bool unavailable;

        internal static void Add(Vector3 position, Vector3 normal, Vector3 forward, bool hand, bool left)
        {
            if (unavailable) return;
            if (!root)
            {
                if (mesh) Clear();
                if (!Prepare()) return;
            }
            var along = Vector3.ProjectOnPlane(forward, normal);
            if (along.sqrMagnitude < .0001f) return;
            along.Normalize();
            var across = Vector3.Cross(normal, along);
            across *= hand ? .145f : .194f;
            along *= hand ? .148f : .207f;
            position += normal * .007f;

            int slot = (first + count) % Capacity;
            if (count == 0)
            {
                clock = 0;
                lastTime = Time.timeAsDouble;
                nextFade = Lifetime * .55f;
                nextBounds = 8;
                bounds = new Bounds(position, Vector3.one * .6f);
            }
            if (count == Capacity) first = (first + 1) % Capacity;
            else count++;
            if (count > Capacity - FadeTail) sinceTailFade++;
            pending = Mathf.Min(Capacity, pending + 1);
            born[slot] = clock;
            float u0 = hand ? .5f : 0f;
            float u1 = u0 + .5f;
            if (!left) { float swap = u0; u0 = u1; u1 = swap; }
            int v = slot * 4;
            corners[v]     = new Corner(position - across - along, u0, 0);
            corners[v + 1] = new Corner(position - across + along, u0, 1);
            corners[v + 2] = new Corner(position + across + along, u1, 1);
            corners[v + 3] = new Corner(position + across - along, u1, 0);
            SetOpacity(v, 255);
            bounds.Encapsulate(position - Vector3.one * .3f);
            bounds.Encapsulate(position + Vector3.one * .3f);
        }

        internal static void Tick(bool snowing)
        {
            if (count == 0) return;
            if (!renderer) { Clear(); return; }
            double now = Time.timeAsDouble;
            clock += (now - lastTime) * (snowing ? 1.85 : 1);
            lastTime = now;
            bool changed = pending != 0;
            while (count > 0 && clock - born[first] >= Lifetime)
            {
                first = (first + 1) % Capacity;
                count--;
                changed = true;
            }
            if (count == 0)
            {
                renderer.enabled = false;
                first = pending = 0;
                return;
            }

            bool recolor = false;
            bool ageFade = clock >= nextFade;
            if (ageFade || sinceTailFade >= 6)
            {
                if (ageFade) nextFade = clock + .55;
                sinceTailFade = 0;
                // A busy trail can fill the ring long before the weather erases it.
                int tail = Mathf.Max(0, count - (Capacity - FadeTail));
                for (int i = 0; i < count; i++)
                {
                    if (!ageFade && i >= tail) break;
                    int slot = (first + i) % Capacity;
                    float age = (float)(clock - born[slot]) / Lifetime;
                    if (age <= .55f && i >= tail) break;
                    float opacity = 1f - Mathf.SmoothStep(0, 1, (age - .55f) / .45f);
                    if (i < tail) opacity = Mathf.Min(opacity, Mathf.SmoothStep(0, 1, (FadeTail - tail + i) / (float)FadeTail));
                    byte alpha = (byte)Mathf.RoundToInt(255f * opacity);
                    if (colors[slot * 4].a <= alpha) continue;
                    SetOpacity(slot * 4, alpha);
                    recolor = true;
                }
            }
            if (recolor) mesh.SetVertexBufferData(colors, 0, 0, colors.Length, 1, Upload);
            if (pending != 0)
            {
                int start = (first + count - pending + Capacity) % Capacity;
                int span = Mathf.Min(pending, Capacity - start);
                UploadRange(start, span, !recolor);
                if (span < pending) UploadRange(0, pending - span, !recolor);
                pending = 0;
            }
            if (clock >= nextBounds)
            {
                nextBounds = clock + 8;
                bounds = new Bounds(corners[first * 4].position, Vector3.zero);
                for (int i = 0; i < count; i++)
                {
                    int v = (first + i) % Capacity * 4;
                    for (int j = 0; j < 4; j++) bounds.Encapsulate(corners[v + j].position);
                }
                bounds.Expand(.02f);
                changed = true;
            }
            if (!changed) return;
            mesh.bounds = bounds;
            mesh.SetSubMesh(0, new SubMeshDescriptor(first * 6, count * 6, MeshTopology.Triangles)
            {
                bounds = bounds, firstVertex = 0, vertexCount = Capacity * 4
            }, Upload);
            renderer.enabled = true;
        }

        private static void SetOpacity(int v, byte alpha)
        {
            var tint = new Color32(255, 255, 255, alpha);
            colors[v] = colors[v + 1] = colors[v + 2] = colors[v + 3] = tint;
        }

        private static void UploadRange(int slot, int length, bool withColor)
        {
            int v = slot * 4, n = length * 4;
            mesh.SetVertexBufferData(corners, v, v, n, 0, Upload);
            if (withColor) mesh.SetVertexBufferData(colors, v, v, n, 1, Upload);
        }

        private static bool Prepare()
        {
            var shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            bool useParticleBlend = shader && shader.isSupported;
            if (!useParticleBlend) shader = Shader.Find("Sprites/Default");
            using var png = typeof(SnowTrackMarks).Assembly.GetManifestResourceStream("PeakWinterEvent.SnowTrackPrints");
            if (!shader || png == null)
            {
                unavailable = true;
                WinterPlugin.Log.LogWarning("Could not load the snow track artwork.");
                return false;
            }
            using var buffer = new MemoryStream();
            png.CopyTo(buffer);
            atlas = new Texture2D(2, 2, TextureFormat.RGBA32, true)
            {
                name = "Boot and palm impressions", wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Trilinear, anisoLevel = 2
            };
            if (!atlas.LoadImage(buffer.ToArray(), true))
            {
                Object.Destroy(atlas);
                atlas = null;
                unavailable = true;
                WinterPlugin.Log.LogWarning("Could not read the snow track texture.");
                return false;
            }

            ink = new Material(shader) { name = "Pressed snow", mainTexture = atlas };
            if (useParticleBlend)
            {
                // Multiply the already-lit snow by the remaining light in the imprint.
                ink.SetInt("_Surface", 1);
                ink.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                ink.SetInt("_SrcBlend", (int)BlendMode.Zero);
                ink.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
                ink.SetInt("_SrcBlendAlpha", (int)BlendMode.Zero);
                ink.SetInt("_DstBlendAlpha", (int)BlendMode.One);
                ink.SetInt("_ZWrite", 0);
                ink.SetOverrideTag("RenderType", "Transparent");
                ink.renderQueue = (int)RenderQueue.Transparent;
            }
            else ink.color = Color.black;
            mesh = new Mesh { name = "Scout tracks" };
            mesh.MarkDynamic();
            mesh.SetVertexBufferParams(Capacity * 4,
                new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3),
                new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.Float32, 2),
                new VertexAttributeDescriptor(VertexAttribute.Color, VertexAttributeFormat.UNorm8, 4, 1));
            // Double the index ring so a wrapped trail still draws in one call.
            var indices = new ushort[Capacity * 12];
            for (int i = 0; i < Capacity * 2; i++)
            {
                ushort v = (ushort)(i % Capacity * 4);
                int n = i * 6;
                indices[n] = indices[n + 3] = v;
                indices[n + 1] = (ushort)(v + 1);
                indices[n + 2] = indices[n + 4] = (ushort)(v + 2);
                indices[n + 5] = (ushort)(v + 3);
            }
            mesh.SetIndexBufferParams(indices.Length, IndexFormat.UInt16);
            mesh.SetIndexBufferData(indices, 0, 0, indices.Length, Upload);
            mesh.subMeshCount = 1;
            root = new GameObject("Scout tracks", typeof(MeshFilter), typeof(MeshRenderer));
            renderer = root.GetComponent<MeshRenderer>();
            renderer.enabled = false;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            renderer.sharedMaterial = ink;
            root.GetComponent<MeshFilter>().sharedMesh = mesh;
            return true;
        }

        internal static void Clear()
        {
            if (renderer) renderer.enabled = false;
            if (root) Object.Destroy(root);
            if (mesh) Object.Destroy(mesh);
            if (ink) Object.Destroy(ink);
            if (atlas) Object.Destroy(atlas);
            root = null;
            renderer = null;
            mesh = null;
            ink = null;
            atlas = null;
            first = count = pending = sinceTailFade = 0;
            unavailable = false;
        }
    }
}
