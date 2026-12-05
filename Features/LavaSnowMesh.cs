using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace PeakWinterEvent
{
    internal static class LavaSnowMesh
    {
        private sealed class Source
        {
            internal Mesh Template;
            internal Vector3[] Positions;
            internal int[][] Indices;
            internal int TriangleCount;
            internal readonly Dictionary<FaceMask, Mesh> Variants = new Dictionary<FaceMask, Mesh>();
        }

        private sealed class Variant
        {
            internal Source Source;
            internal FaceMask Mask;
            internal int References;
        }

        // Two rocks can hash alike with different wet faces. Check the whole mask before reusing a mesh.
        private readonly struct FaceMask : IEquatable<FaceMask>
        {
            private readonly uint[] words;
            private readonly int count;
            private readonly int hash;
            private readonly bool sharedStreams;

            internal FaceMask(uint[] words, int count, bool sharedStreams)
            {
                this.words = words;
                this.count = count;
                this.sharedStreams = sharedStreams;
                int value = sharedStreams ? 17 : 19;
                for (int i = 0; i < count; i++) value = unchecked(value * 31 + (int)words[i]);
                hash = value;
            }

            internal FaceMask Copy()
            {
                var frozen = new uint[count];
                Array.Copy(words, frozen, count);
                return new FaceMask(frozen, count, sharedStreams);
            }

            internal bool IsDry(int face) => (words[face >> 5] & (1u << (face & 31))) == 0;

            public bool Equals(FaceMask other)
            {
                if (count != other.count || hash != other.hash || sharedStreams != other.sharedStreams) return false;
                for (int i = 0; i < count; i++)
                    if (words[i] != other.words[i]) return false;
                return true;
            }

            public override bool Equals(object other) => other is FaceMask mask && Equals(mask);
            public override int GetHashCode() => hash;
        }

        private static readonly Dictionary<Mesh, Source> sources = new Dictionary<Mesh, Source>();
        private static readonly Dictionary<Mesh, HashSet<MeshRenderer>> waiting = new Dictionary<Mesh, HashSet<MeshRenderer>>();
        private static readonly Queue<Mesh> toRead = new Queue<Mesh>();
        private static WinterAssets.MeshReadback readback;
        private static double readStarted;
        private static bool useFallback;
        private static readonly Dictionary<Mesh, Variant> variants = new Dictionary<Mesh, Variant>();
        private static Vector3[] worldPositions = Array.Empty<Vector3>();
        private static byte[] outcodes = Array.Empty<byte>();
        private static readonly Vector3[] clipA = new Vector3[10];
        private static readonly Vector3[] clipB = new Vector3[10];
        private static uint[] wetFaces = Array.Empty<uint>();
        private static readonly List<int> wetIndices = new List<int>();
        private static readonly List<int> dryIndices = new List<int>();

        internal static bool WaitForSource(MeshRenderer renderer, int slots)
        {
            if (renderer.isPartOfStaticBatch || !renderer.TryGetComponent<MeshFilter>(out var filter)) return false;
            var mesh = filter.sharedMesh;
            if (!mesh || mesh.isReadable || mesh.subMeshCount != slots || sources.ContainsKey(mesh)) return false;
            if (!waiting.TryGetValue(mesh, out var renderers))
            {
                for (int i = 0; i < slots; i++)
                    if (mesh.GetTopology(i) != MeshTopology.Triangles) { sources[mesh] = null; return false; }
                waiting.Add(mesh, renderers = new HashSet<MeshRenderer>());
                toRead.Enqueue(mesh);
            }
            renderers.Add(renderer);
            return true;
        }

        internal static void Pump(Action<MeshRenderer> resume)
        {
            if (toRead.Count == 0) return;
            var mesh = toRead.Peek();
            if (mesh && !useFallback && SystemInfo.supportsAsyncGPUReadback)
            {
                if (readback == null)
                {
                    readStarted = Time.realtimeSinceStartupAsDouble;
                    readback = new WinterAssets.MeshReadback(mesh);
                }
                if (!readback.Done)
                {
                    if (Time.realtimeSinceStartupAsDouble - readStarted < 5d) return;
                    // Stop queuing readbacks if the GPU hangs.
                    useFallback = true;
                }
                var copy = readback.Finish(mesh);
                readback = null;
                var source = copy ? Decode(mesh, copy) : null;
                if (source != null) sources[mesh] = source;
            }
            if (mesh && !sources.ContainsKey(mesh)) sources[mesh] = ReadSource(mesh);
            readback?.Cancel();
            readback = null;
            toRead.Dequeue();
            var ready = waiting[mesh];
            waiting.Remove(mesh);
            foreach (var renderer in ready) if (renderer) resume(renderer);
        }

        internal static bool TrySplit(MeshRenderer renderer, LavaFloodplain lava, Material[] native, Material[] snow,
            out Mesh originalMesh, out Mesh splitMesh, out Material[] materials, out Mesh sharedVertices)
        {
            originalMesh = null;
            splitMesh = null;
            materials = null;
            sharedVertices = null;
            if (renderer.isPartOfStaticBatch || !renderer.TryGetComponent<MeshFilter>(out var filter)) return false;
            originalMesh = filter.sharedMesh;
            if (!originalMesh || originalMesh.subMeshCount != native.Length || native.Length != snow.Length) return false;
            if (!sources.TryGetValue(originalMesh, out var source))
            {
                source = ReadSource(originalMesh);
                sources.Add(originalMesh, source);
            }
            if (source == null) return false;

            int wordCount = (source.TriangleCount + 31) / 32;
            if (wetFaces.Length < wordCount) wetFaces = new uint[wordCount];
            else Array.Clear(wetFaces, 0, wordCount);
            if (outcodes.Length < source.Positions.Length)
            {
                outcodes = new byte[source.Positions.Length];
                worldPositions = new Vector3[source.Positions.Length];
            }
            var matrix = renderer.localToWorldMatrix;
            var bounds = renderer.bounds;
            for (int v = 0; v < source.Positions.Length; v++)
                worldPositions[v] = matrix.MultiplyPoint3x4(source.Positions[v]);
            foreach (var area in lava.Areas)
            {
                if (bounds.min.y > area.Max.y || bounds.max.x < area.Min.x || bounds.min.x > area.Max.x ||
                    bounds.max.z < area.Min.z || bounds.min.z > area.Max.z) continue;
                for (int v = 0; v < source.Positions.Length; v++)
                {
                    var point = worldPositions[v];
                    int code = point.y > area.Max.y ? 1 : 0;
                    if (point.x < area.Min.x) code |= 2;
                    if (point.x > area.Max.x) code |= 4;
                    if (point.z < area.Min.z) code |= 8;
                    if (point.z > area.Max.z) code |= 16;
                    outcodes[v] = (byte)code;
                }
                int face = 0;
                foreach (var indices in source.Indices)
                    for (int i = 0; i < indices.Length; i += 3, face++)
                    {
                        int a = indices[i], b = indices[i + 1], c = indices[i + 2];
                        int ca = outcodes[a], cb = outcodes[b], cc = outcodes[c];
                        if (ca == 0 || cb == 0 || cc == 0 || ((ca & cb & cc) == 0 &&
                            TouchesLava(worldPositions[a], worldPositions[b], worldPositions[c], area.Min, area.Max)))
                            wetFaces[face >> 5] |= 1u << (face & 31);
                    }
            }

            bool haveDry = false, haveWet = false;
            int ordinal = 0;
            for (int slot = 0; slot < native.Length; slot++)
            {
                int end = ordinal + source.Indices[slot].Length / 3;
                bool canCoat = native[slot] != snow[slot];
                for (; ordinal < end; ordinal++)
                {
                    uint bit = 1u << (ordinal & 31);
                    if (!canCoat) wetFaces[ordinal >> 5] |= bit;
                    else if ((wetFaces[ordinal >> 5] & bit) == 0) haveDry = true;
                    else haveWet = true;
                }
            }
            if (!haveDry) return false;
            if (!haveWet)
            {
                splitMesh = originalMesh;
                materials = snow;
                return true;
            }

            bool share = !renderer.additionalVertexStreams;
            if (share) sharedVertices = originalMesh;
            var mask = new FaceMask(wetFaces, wordCount, share);
            if (source.Variants.TryGetValue(mask, out splitMesh)) variants[splitMesh].References++;
            else
            {
                mask = mask.Copy();
                splitMesh = Split(source, share);
                source.Variants.Add(mask, splitMesh);
                variants.Add(splitMesh, new Variant { Mask = mask, Source = source, References = 1 });
            }
            materials = new Material[native.Length * 2];
            Array.Copy(native, materials, native.Length);
            Array.Copy(snow, 0, materials, native.Length, native.Length);
            return true;
        }

        private static bool TouchesLava(Vector3 a, Vector3 b, Vector3 c, Vector3 min, Vector3 max)
        {
            // Clip against the sides and top. A triangle near a corner can miss the lava entirely.
            var input = clipA;
            var output = clipB;
            input[0] = a; input[1] = b; input[2] = c;
            int count = 3;
            for (int plane = 0; plane < 5 && count > 0; plane++)
            {
                var previous = input[count - 1];
                float previousDistance = DistanceToPlane(previous, plane, min, max);
                int written = 0;
                for (int i = 0; i < count; i++)
                {
                    var current = input[i];
                    float distance = DistanceToPlane(current, plane, min, max);
                    if ((distance > 0f && previousDistance < 0f) || (distance < 0f && previousDistance > 0f))
                        output[written++] = Vector3.LerpUnclamped(previous, current, previousDistance / (previousDistance - distance));
                    if (distance >= 0f) output[written++] = current;
                    previous = current;
                    previousDistance = distance;
                }
                count = written;
                var swap = input;
                input = output;
                output = swap;
            }
            return count != 0;
        }

        private static float DistanceToPlane(Vector3 v, int plane, Vector3 min, Vector3 max)
        {
            switch (plane)
            {
                case 0: return max.y - v.y;
                case 1: return v.x - min.x;
                case 2: return max.x - v.x;
                case 3: return v.z - min.z;
                default: return max.z - v.z;
            }
        }

        private static Mesh Split(Source source, bool share)
        {
            // Keep positions for culling. Borrow the other vertex streams unless the renderer overrides them.
            var mesh = share ? new Mesh() : Object.Instantiate(source.Template);
            if (share) mesh.vertices = source.Positions;
            mesh.indexFormat = source.Positions.Length > ushort.MaxValue ? IndexFormat.UInt32 : source.Template.indexFormat;
            mesh.name = source.Template.name + " (winter waterline)";
            mesh.hideFlags = HideFlags.DontSave;
            mesh.subMeshCount = source.Indices.Length * 2;
            int face = 0;
            for (int slot = 0; slot < source.Indices.Length; slot++)
            {
                wetIndices.Clear();
                dryIndices.Clear();
                var indices = source.Indices[slot];
                for (int i = 0; i < indices.Length; i += 3, face++)
                {
                    var output = (wetFaces[face >> 5] & (1u << (face & 31))) != 0 ? wetIndices : dryIndices;
                    output.Add(indices[i]); output.Add(indices[i + 1]); output.Add(indices[i + 2]);
                }
                mesh.SetIndices(wetIndices, MeshTopology.Triangles, slot, false);
                mesh.SetIndices(dryIndices, MeshTopology.Triangles, slot + source.Indices.Length, false);
            }
            mesh.bounds = source.Template.bounds;
            mesh.UploadMeshData(true);
            return mesh;
        }

        private static Source ReadSource(Mesh original)
        {
            for (int i = 0; i < original.subMeshCount; i++)
                if (original.GetTopology(i) != MeshTopology.Triangles) return null;
            Mesh template = null;
            try
            {
                template = original.isReadable ? original : WinterAssets.CopyRenderBuffers(original);
                return Decode(original, template);
            }
            catch (Exception error)
            {
                if (template && template != original) Object.Destroy(template);
                WinterPlugin.Log.LogWarning($"Could not read the waterline geometry for {original.name}: {error.Message}");
                return null;
            }
        }

        private static Source Decode(Mesh original, Mesh template)
        {
            try
            {
                var source = new Source { Template = template, Positions = template.vertices, Indices = new int[template.subMeshCount][] };
                for (int i = 0; i < source.Indices.Length; i++)
                {
                    source.Indices[i] = template.GetIndices(i);
                    source.TriangleCount += source.Indices[i].Length / 3;
                }
                return source;
            }
            catch (Exception error)
            {
                if (template && template != original) Object.Destroy(template);
                WinterPlugin.Log.LogWarning($"Could not read the waterline geometry for {original.name}: {error.Message}");
                return null;
            }
        }

        internal static bool IsDryFace(Mesh mesh, int face) =>
            variants.TryGetValue(mesh, out var variant) && (uint)face < (uint)variant.Source.TriangleCount && variant.Mask.IsDry(face);

        internal static void Release(Mesh mesh)
        {
            if (!mesh || !variants.TryGetValue(mesh, out var variant) || --variant.References > 0) return;
            variant.Source.Variants.Remove(variant.Mask);
            variants.Remove(mesh);
            Object.Destroy(mesh);
        }

        internal static void Reset()
        {
            readback?.Cancel();
            readback = null;
            useFallback = false;
            toRead.Clear();
            waiting.Clear();
            foreach (var mesh in variants.Keys) Object.Destroy(mesh);
            variants.Clear();
            foreach (var pair in sources)
                if (pair.Value != null && pair.Value.Template != pair.Key) Object.Destroy(pair.Value.Template);
            sources.Clear();
        }
    }
}
