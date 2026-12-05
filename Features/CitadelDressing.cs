using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace PeakWinterEvent
{
    internal sealed class CitadelDressing
    {
        internal const float RoofSnowHeight = .025f;
        private readonly Transform temple;
        private readonly List<GameObject> decorations = new List<GameObject>();
        private readonly HashSet<Transform> dressedRooms = new HashSet<Transform>();
        private readonly Dictionary<Transform, (int Children, int Tries, float Next)> waiting =
            new Dictionary<Transform, (int, int, float)>();
        private readonly RaycastHit[] hits = new RaycastHit[48];
        private VoidHolidayArt art;
        private Mesh frost;
        private Material paving;
        private Texture2D snowyTile;
        private bool dressedRoof;
        private float nextCheck;
        private IEnumerator<byte> dressing;

        internal CitadelDressing(Transform temple) { this.temple = temple; }

        internal void Tick()
        {
            if (!temple) return;
            if (dressing == null && Time.unscaledTime < nextCheck) return;
            if (!temple.gameObject.activeInHierarchy)
            {
                StopDressing();
                waiting.Clear();
                nextCheck = Time.unscaledTime + 1f;
                return;
            }
            if (dressing == null) dressing = Dress().GetEnumerator();
            double until = Time.realtimeSinceStartupAsDouble + .001;
            try
            {
                while (dressing.MoveNext())
                    if (Time.realtimeSinceStartupAsDouble >= until) return;
            }
            catch { StopDressing(); throw; }
            StopDressing();
            nextCheck = Time.unscaledTime + 1f;
        }

        private void StopDressing()
        {
            dressing?.Dispose();
            dressing = null;
        }

        private IEnumerable<byte> Dress()
        {
            if (art == null) { art = new VoidHolidayArt(forCitadel: true); yield return 0; }
            var exit = temple.Find("Central Tower Exit/Central Tower exit");
            if (!dressedRoof && Ready(exit) && exit.TryGetComponent<MeshRenderer>(out var roof))
            {
                if (!frost) foreach (var step in CapRoof(roof)) yield return step;
                if (roof && exit.gameObject.activeInHierarchy)
                {
                    dressedRoof = frost && DressRoof(roof);
                    if (dressedRoof) waiting.Remove(exit);
                    else Retry(exit);
                }
                yield return 0;
            }
            Banners(temple.Find("Central Tower Entrance"), 13f);
            yield return 0;
            var tower = temple.Find("Central Tower");
            if (tower) foreach (Transform room in tower)
            {
                Banners(room, 16f);
                yield return 0;
            }
        }
        private bool Ready(Transform part)
        {
            if (!part) return false;
            if (!part.gameObject.activeInHierarchy) { waiting.Remove(part); return false; }
            return !waiting.TryGetValue(part, out var attempt) || part.childCount != attempt.Children ||
                Time.unscaledTime >= attempt.Next;
        }

        private void Retry(Transform part)
        {
            int tries = waiting.TryGetValue(part, out var old) && old.Children == part.childCount ? Mathf.Min(old.Tries + 1, 6) : 1;
            waiting[part] = (part.childCount, tries, Time.unscaledTime + (1 << tries));
        }

        private void Banners(Transform room, float height)
        {
            if (!room || dressedRooms.Contains(room) || !Ready(room)) return;
            var origin = room.position + Vector3.up * height;
            int hung = 0;
            for (int i = 0; i < 12 && hung < 3; i++)
            {
                var outward = Quaternion.AngleAxis(i * 137.5f, Vector3.up) * Vector3.forward;
                int count = Physics.RaycastNonAlloc(origin, outward, hits, 43f, HelperFunctions.terrainMapMask, QueryTriggerInteraction.Ignore);
                float nearest = float.PositiveInfinity;
                RaycastHit wall = default;
                for (int j = 0; j < count; j++)
                {
                    var hit = hits[j];
                    if (hit.distance < 7f || hit.distance >= nearest || Mathf.Abs(hit.normal.y) > .18f ||
                        !hit.transform.IsChildOf(room) || !Stone(hit.collider)) continue;
                    nearest = hit.distance;
                    wall = hit;
                }
                if (!wall.collider) continue;
                float yaw = Quaternion.LookRotation(-wall.normal, Vector3.up).eulerAngles.y;
                Place(wall.transform, "Midwinter tower banner", art.Banner, wall.point + wall.normal * .10f, .85f, yaw);
                if (hung == 0) FrameBanner(wall);
                hung++;
            }
            if (hung > 0) { dressedRooms.Add(room); waiting.Remove(room); }
            else Retry(room);
        }

        private void FrameBanner(RaycastHit wall)
        {
            var across = Vector3.Cross(wall.normal, Vector3.up).normalized;
            for (int side = -1; side <= 1; side += 2)
            {
                var bracket = wall.point + wall.normal * .50f + across * (side * 1.38f);
                var outside = wall.point + wall.normal * 2f + Vector3.up * .5f + across * (side * 5.1f);
                if (!wall.collider.Raycast(new Ray(outside, -wall.normal), out var anchor, 3.5f) ||
                    Vector3.Dot(anchor.normal, wall.normal) < .75f) continue;
                var end = anchor.point + wall.normal * .34f;
                Place(wall.transform, "Tower festoon", art.Swag(end - bracket), bracket, 1f, 0f);
            }
        }

        private static bool Stone(Collider collider)
        {
            if (collider.attachedRigidbody || !collider.TryGetComponent<MeshRenderer>(out var r)) return false;
            foreach (var m in r.sharedMaterials)
                if (m && m.name.StartsWith("M_temple_stone", System.StringComparison.Ordinal)) return true;
            return false;
        }

        private IEnumerable<byte> CapRoof(MeshRenderer r)
        {
            if (!r.TryGetComponent<MeshFilter>(out var filter) || !filter.sharedMesh) yield break;
            var original = filter.sharedMesh;
            var source = original.isReadable ? original : WinterAssets.CopyRenderBuffers(original);
            try
            {
                int stone = System.Array.FindIndex(r.sharedMaterials, m => m && m.name.StartsWith("M_temple_stone", System.StringComparison.Ordinal));
                if (stone < 0 || stone >= source.subMeshCount) yield break;
                var local = source.vertices;
                var indices = source.GetTriangles(stone);
                var triangles = new List<int>();
                var faces = new HashSet<int>();
                int firstFace = 0;
                for (int slot = 0; slot < stone; slot++) firstFace += (int)(source.GetIndexCount(slot) / 3);
                var points = new List<Vector3>();
                var uv = new List<Vector2>();
                var tr = r.transform;
                // The roof mesh includes the rooms below.
                for (int i = 0; i < indices.Length; i += 3)
                {
                    if ((i / 3 & 63) == 0)
                    {
                        yield return 0;
                        if (!r || !r.gameObject.activeInHierarchy) yield break;
                    }
                    var a = tr.TransformPoint(local[indices[i]]);
                    var b = tr.TransformPoint(local[indices[i + 1]]);
                    var c = tr.TransformPoint(local[indices[i + 2]]);
                    if (Vector3.Cross(b - a, c - a).normalized.y < .60f) continue;
                    var middle = (a + b + c) / 3f;
                    if (middle.y < r.bounds.max.y - 2f || Physics.Raycast(middle + Vector3.up * .12f,
                        Vector3.up, 100f, HelperFunctions.terrainMapMask, QueryTriggerInteraction.Ignore)) continue;
                    Add(a); Add(b); Add(c);
                    faces.Add(firstFace + i / 3);
                }
                if (points.Count == 0) yield break;
                foreach (var step in PavingSnow(r.sharedMaterials[stone])) yield return step;
                if (!r || !r.gameObject.activeInHierarchy) yield break;
                var material = paving ? paving : SnowSurfaces.TerrainMaterial("summit-rock");
                var mesh = new Mesh { name = "Citadel roof snow", hideFlags = HideFlags.DontSave,
                    indexFormat = points.Count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
                GameObject cap = null;
                try
                {
                    mesh.SetVertices(points); mesh.SetUVs(0, uv); mesh.SetTriangles(triangles, 0);
                    mesh.RecalculateNormals(); mesh.RecalculateBounds(); mesh.UploadMeshData(true);
                    cap = new GameObject("Snow on the open battlements", typeof(MeshFilter), typeof(MeshRenderer));
                    cap.transform.SetParent(tr, false);
                    cap.GetComponent<MeshFilter>().sharedMesh = mesh;
                    var snow = cap.GetComponent<MeshRenderer>();
                    snow.sharedMaterial = material;
                    snow.shadowCastingMode = ShadowCastingMode.Off;
                    decorations.Add(cap);
                    frost = mesh;
                    TrackSurface.SetRoof(r, original, faces);
                }
                catch
                {
                    if (cap) Object.Destroy(cap);
                    Object.Destroy(mesh);
                    throw;
                }

                void Add(Vector3 p)
                {
                    triangles.Add(points.Count); points.Add(tr.InverseTransformPoint(p + Vector3.up * RoofSnowHeight));
                    uv.Add(new Vector2(p.x, p.z) * .22f);
                }
            }
            finally { if (source != original) Object.Destroy(source); }
        }

        private IEnumerable<byte> PavingSnow(Material masonry)
        {
            if (paving) yield break;
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            var tiles = masonry.GetTexture("_TopTex");
            if (!tiles || !shader || !shader.isSupported) yield break;
            // Let the star-shaped grout show through the snow.
            const int size = 512;
            var tile = new Texture2D(size, size, TextureFormat.RGBA32, true)
                { name = "Frosted star paving", hideFlags = HideFlags.DontSave, wrapMode = TextureWrapMode.Repeat };
            Material paint = null;
            try
            {
                var buffer = RenderTexture.GetTemporary(size, size, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
                var previous = RenderTexture.active;
                try
                {
                    Graphics.Blit(tiles, buffer);
                    RenderTexture.active = buffer;
                    tile.ReadPixels(new Rect(0, 0, size, size), 0, 0, false);
                }
                finally { RenderTexture.active = previous; RenderTexture.ReleaseTemporary(buffer); }
                yield return 0;
                var pixels = tile.GetPixels32();
                var dark = new Color32(134, 153, 164, 255);
                var ice = new Color32(224, 235, 238, 255);
                var across = new float[size];
                for (int x = 0; x < size; x++) across[x] = Mathf.Cos(x * (2f * Mathf.PI / size));
                for (int y = 0; y < size; y++)
                {
                    if ((y & 7) == 0) yield return 0;
                    float wind = Mathf.Sin(y * (2f * Mathf.PI / size));
                    for (int x = 0; x < size; x++)
                    {
                        int i = y * size + x;
                        float grain = pixels[i].r / 255f;
                        float drift = .47f + .28f * wind * across[x];
                        var color = Color32.Lerp(dark, ice, Mathf.Lerp(grain, 1f, drift));
                        color.a = (byte)(255f * Mathf.Clamp(.24f + .65f * grain + .37f * drift, .37f, .95f));
                        pixels[i] = color;
                    }
                }
                tile.SetPixels32(pixels);
                tile.Apply(true, true);
                paint = new Material(shader) { name = "Citadel rooftop frost", hideFlags = HideFlags.DontSave };
                paint.SetTexture("_BaseMap", tile);
                paint.SetFloat("_Smoothness", .20f);
                paint.SetFloat("_Surface", 1f);
                paint.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
                paint.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
                paint.SetInt("_ZWrite", 0);
                paint.SetOverrideTag("RenderType", "Transparent");
                paint.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                paint.renderQueue = (int)RenderQueue.Transparent;
                paving = paint;
                snowyTile = tile;
            }
            finally
            {
                if (tile != snowyTile) Object.Destroy(tile);
                if (paint && paint != paving) Object.Destroy(paint);
            }
        }
        private bool DressRoof(MeshRenderer r)
        {
            var center = r.bounds.center;
            var crowns = new List<Vector3>();
            float radius = Mathf.Min(r.bounds.extents.x, r.bounds.extents.z);
            for (int i = 0; i < 8; i++)
            {
                var side = Quaternion.AngleAxis(i * 45f + 22.5f, Vector3.up) * Vector3.forward;
                for (int sample = 0; sample < 4; sample++)
                {
                    var at = center + side * (radius * (.58f - sample * .065f));
                    at.y = r.bounds.max.y + 2f;
                    if (!Physics.Raycast(at, Vector3.down, out var h, 4.5f, HelperFunctions.terrainMapMask, QueryTriggerInteraction.Ignore) ||
                        h.normal.y < .88f || !h.transform.IsChildOf(r.transform)) continue;
                    Place(r.transform, "Battlement spruce", art.Fir, h.point, 6.9f, i * 64f);
                    crowns.Add(h.point + Vector3.up * 5.85f);
                    break;
                }
            }
            for (int i = 0; i < crowns.Count; i++)
            {
                var from = crowns[i];
                var delta = crowns[(i + 1) % crowns.Count] - from;
                if (delta.sqrMagnitude < 1f || delta.sqrMagnitude > 28f * 28f) continue;
                Place(r.transform, "Christmas lights along the battlements", art.Swag(delta), from, 1f, 0f);
            }
            return crowns.Count > 0;
        }

        private void Place(Transform parent, string name, Mesh mesh, Vector3 world, float scale, float yaw)
        {
            var obj = art.Place(parent, name, mesh, world, scale, yaw);
            // Native tower chunks carry the import scale of their meshes.
            var size = parent.lossyScale;
            obj.localScale = new Vector3(scale / Mathf.Abs(size.x), scale / Mathf.Abs(size.y), scale / Mathf.Abs(size.z));
            decorations.Add(obj.gameObject);
        }

        internal void Release()
        {
            StopDressing();
            foreach (var go in decorations) if (go) { go.SetActive(false); Object.Destroy(go); }
            if (frost) Object.Destroy(frost);
            if (paving) Object.Destroy(paving);
            if (snowyTile) Object.Destroy(snowyTile);
            art?.Release();
        }
    }
}
