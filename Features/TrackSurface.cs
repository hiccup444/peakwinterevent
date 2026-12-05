using System;
using System.Collections.Generic;
using UnityEngine;

namespace PeakWinterEvent
{
    internal static class TrackSurface
    {
        private struct Contact
        {
            internal Collider Collider;
            internal MeshRenderer Renderer;
            internal bool SplitDisplay;
            internal Mesh CollisionMesh;
            internal WinterBiomes.Change Paint;
            internal int NativeRevision;
            internal float Slope;
            internal float[] Slopes;
            internal int[] TriangleEnds;
        }

        private static readonly Contact[] cache = new Contact[512];
        private static readonly Type meshSplitter = Type.GetType("Ashley.MeshSplitter.MeshSplitter, Ashley.MeshSplitter");
        private static readonly List<Material> nativeSlots = new List<Material>();
        private static readonly Dictionary<MeshRenderer, (Mesh Mesh, HashSet<int> Faces)> roofs =
            new Dictionary<MeshRenderer, (Mesh, HashSet<int>)>();
        private static int nativeRevision;

        internal static void ThemeChanged() => nativeRevision++;

        internal static bool TryContact(ref RaycastHit hit, bool winterOnly = false)
        {
            if (hit.normal.y < .5f) return false;
            var collider = hit.collider;
            if (!collider) return false;
            int id = collider.GetInstanceID();
            ref var cached = ref cache[(id ^ (int)((uint)id >> 9)) & (cache.Length - 1)];
            bool fresh = cached.Collider != collider;
            if (fresh)
            {
                cached = new Contact { Collider = collider, Slope = 2f };
                if (!collider.isTrigger && !collider.attachedRigidbody && !IsChest(collider))
                {
                    if (collider is MeshCollider mc && !mc.convex) cached.CollisionMesh = mc.sharedMesh;
                    cached.Renderer = FindRenderer(collider, cached.CollisionMesh);
                    // PEAK draws these cliffs in chunks but keeps the original wall collider and material.
                    if (cached.Renderer && meshSplitter != null) cached.SplitDisplay = cached.Renderer.GetComponent(meshSplitter);
                }
            }
            if (!cached.Renderer || (!cached.SplitDisplay && !cached.Renderer.enabled)) return false;
            int face = hit.triangleIndex;
            if (roofs.TryGetValue(cached.Renderer, out var roof) && cached.CollisionMesh == roof.Mesh && roof.Faces.Contains(face))
            {
                hit.point += Vector3.up * CitadelDressing.RoofSnowHeight;
                return true;
            }

            var paint = WinterBiomes.Coating(cached.Renderer);
            if (fresh || paint != cached.Paint || (paint == null && cached.NativeRevision != nativeRevision))
                Classify(ref cached, paint);
            if (winterOnly && paint == null) return false;
            if (paint != null && paint.SplitMesh && !LavaSnowMesh.IsDryFace(paint.SplitMesh, face)) return false;
            if (cached.Slopes == null) return hit.normal.y >= cached.Slope;
            if (face < 0) return false;
            for (int i = 0; i < cached.TriangleEnds.Length; i++)
                if (face < cached.TriangleEnds[i]) return hit.normal.y >= cached.Slopes[i];
            return false;
        }

        private static bool IsChest(Collider collider)
        {
            if (collider.GetComponentInParent<Luggage>()) return true;
            // The coffin collision is a sibling of the interactive scout statue.
            var prop = collider.GetComponentInParent<SpineCheck>();
            return prop && prop.name.StartsWith("RespawnChest", StringComparison.Ordinal);
        }

        internal static MeshRenderer FindRenderer(Collider collider, Mesh mesh)
        {
            if (collider.TryGetComponent<MeshRenderer>(out var own)) return own;
            var tr = collider.transform;
            var parent = tr.parent;
            if (parent && parent.TryGetComponent<MeshRenderer>(out var parentRenderer))
            {
                if (mesh && parent.TryGetComponent<MeshFilter>(out var filter) &&
                    (filter.sharedMesh == mesh || WinterBiomes.Coating(parentRenderer)?.OriginalMesh == mesh) &&
                    parent.localToWorldMatrix == tr.localToWorldMatrix) return parentRenderer;
                string name = tr.name;
                if ((name.IndexOf("collider", StringComparison.OrdinalIgnoreCase) >= 0 ||
                     name.IndexOf("collision", StringComparison.OrdinalIgnoreCase) >= 0) &&
                    parentRenderer.bounds.SqrDistance(collider.bounds.center) < .01f) return parentRenderer;
            }
            if (!mesh) return null;
            // Some terrain prefabs keep collision and art on separate children.
            return SameMesh(tr, tr, mesh) ?? (parent ? SameMesh(parent, tr, mesh) : null);
        }

        private static MeshRenderer SameMesh(Transform group, Transform collision, Mesh mesh)
        {
            if (group.childCount > 24) return null;
            for (int i = 0; i < group.childCount; i++)
            {
                var child = group.GetChild(i);
                if (!child.TryGetComponent<MeshFilter>(out var mf) || !child.TryGetComponent<MeshRenderer>(out var r)) continue;
                if (mf.sharedMesh != mesh && WinterBiomes.Coating(r)?.OriginalMesh != mesh) continue;
                if (child.localToWorldMatrix == collision.localToWorldMatrix) return r;
            }
            return null;
        }

        private static void Classify(ref Contact contact, WinterBiomes.Change paint)
        {
            contact.Paint = paint;
            contact.NativeRevision = nativeRevision;
            contact.Slope = 2f;
            contact.Slopes = null;
            contact.TriangleEnds = null;
            bool native = paint == null;
            int offset = 0;
            IReadOnlyList<Material> slots;
            if (native)
            {
                var tr = contact.Renderer.transform;
                while (tr && tr.name != "Alpine") tr = tr.parent;
                if (!tr) return;
                contact.Renderer.GetSharedMaterials(nativeSlots);
                slots = nativeSlots;
            }
            else
            {
                slots = paint.After;
                if (paint.SplitMesh)
                {
                    // Physics keeps the unsplit mesh. Dry slots are in the second half.
                    if (contact.CollisionMesh != paint.OriginalMesh) return;
                    offset = paint.Before.Length;
                }
            }
            if (slots.Count <= offset) return;
            float first = SnowSurfaces.TrackSlope(slots[offset], native);
            for (int i = offset + 1; i < slots.Count; i++)
            {
                if (SnowSurfaces.TrackSlope(slots[i], native) == first) continue;
                var mesh = contact.CollisionMesh;
                if (!mesh || mesh.subMeshCount != slots.Count - offset) return;
                if (offset == 0 && (!contact.Renderer.TryGetComponent<MeshFilter>(out var mf) || mf.sharedMesh != mesh)) return;
                int end = 0;
                var slopes = new float[mesh.subMeshCount];
                var ends = new int[slopes.Length];
                for (int j = 0; j < slopes.Length; j++)
                {
                    if (mesh.GetTopology(j) != MeshTopology.Triangles) return;
                    slopes[j] = SnowSurfaces.TrackSlope(slots[offset + j], native);
                    end += (int)(mesh.GetIndexCount(j) / 3);
                    ends[j] = end;
                }
                contact.Slopes = slopes;
                contact.TriangleEnds = ends;
                return;
            }
            contact.Slope = first;
        }

        internal static void SetRoof(MeshRenderer renderer, Mesh mesh, HashSet<int> faces)
        {
            roofs[renderer] = (mesh, faces);
        }

        internal static void ForgetContacts()
        {
            Array.Clear(cache, 0, cache.Length);
            nativeSlots.Clear();
        }

        internal static void Clear()
        {
            ForgetContacts();
            roofs.Clear();
        }
    }
}
