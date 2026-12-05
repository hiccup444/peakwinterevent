using System.Collections.Generic;
using UnityEngine;

namespace PeakWinterEvent
{
    internal static class GingerbreadCutter
    {
        // Right half of the cookie, from crown to hand to inseam.
        private static readonly Vector2[] half = {
            new Vector2(.5f,.974f), new Vector2(.61f,.966f), new Vector2(.697f,.918f),
            new Vector2(.73f,.839f), new Vector2(.719f,.747f), new Vector2(.68f,.681f),
            new Vector2(.611f,.637f), new Vector2(.686f,.618f), new Vector2(.827f,.653f),
            new Vector2(.904f,.655f), new Vector2(.944f,.615f), new Vector2(.94f,.556f),
            new Vector2(.883f,.506f), new Vector2(.728f,.461f), new Vector2(.663f,.457f),
            new Vector2(.655f,.381f), new Vector2(.686f,.28f), new Vector2(.753f,.16f),
            new Vector2(.755f,.096f), new Vector2(.712f,.058f), new Vector2(.632f,.066f),
            new Vector2(.568f,.135f), new Vector2(.52f,.215f), new Vector2(.5f,.226f)
        };
        internal static readonly Vector2[] Outline = MakeOutline();

        private static Vector2[] MakeOutline()
        {
            var controls = new List<Vector2>(half);
            for (int i = half.Length - 2; i > 0; i--) controls.Add(new Vector2(1f - half[i].x, half[i].y));
            var result = new List<Vector2>();
            for (int i = 0; i < controls.Count; i++)
            {
                var a = controls[i];
                var b = controls[(i + 1) % controls.Count];
                result.Add(Vector2.Lerp(a, b, .25f));
                result.Add(Vector2.Lerp(a, b, .75f));
            }
            return result.ToArray();
        }

        internal static float Edge(Vector2 p)
        {
            var inside = false;
            float nearest = 1f;
            for (int i = 0, j = Outline.Length - 1; i < Outline.Length; j = i++)
            {
                var a = Outline[j]; var b = Outline[i]; var segment = b - a;
                float t = Mathf.Clamp01(Vector2.Dot(p - a, segment) / segment.sqrMagnitude);
                nearest = Mathf.Min(nearest, (p - a - segment * t).sqrMagnitude);
                if ((a.y > p.y) != (b.y > p.y) && p.x < a.x + segment.x * (p.y - a.y) / segment.y)
                    inside = !inside;
            }
            return Mathf.Sqrt(nearest) * (inside ? 1f : -1f);
        }

        private static float Cross(Vector2 a, Vector2 b) => a.x * b.y - a.y * b.x;

        private static List<int> Front()
        {
            var perimeter = new List<int>();
            var faces = new List<int>();
            for (int i = 0; i < Outline.Length; i++) perimeter.Add(i);
            while (perimeter.Count > 2)
            {
                int before = perimeter.Count;
                for (int n = 0; n < before; n++)
                {
                    int a = perimeter[(n + before - 1) % before], b = perimeter[n], c = perimeter[(n + 1) % before];
                    var ab = Outline[b] - Outline[a]; var bc = Outline[c] - Outline[b]; var ca = Outline[a] - Outline[c];
                    if (Cross(ab, bc) >= -1e-9f) continue;
                    bool occupied = false;
                    foreach (int v in perimeter)
                    {
                        if (v == a || v == b || v == c) continue;
                        var p = Outline[v];
                        if (Cross(ab, p - Outline[a]) <= 0 && Cross(bc, p - Outline[b]) <= 0 &&
                            Cross(ca, p - Outline[c]) <= 0) { occupied = true; break; }
                    }
                    if (occupied) continue;
                    faces.Add(a); faces.Add(b); faces.Add(c);
                    perimeter.RemoveAt(n);
                    break;
                }
                if (perimeter.Count == before) throw new System.InvalidOperationException("Invalid gingerbread cutter outline.");
            }
            return faces;
        }

        private const float FaceScale = .975f;

        private static Vector3 Vertex(Vector2 point, float scale, float depth) =>
            new Vector3((point.x - .5f) * .39f * scale, (point.y - .5f) * .42f * scale, depth);

        internal static Mesh Bake() => Bake(null);

        internal static Mesh Bake(GingerbreadHat hat)
        {
            var vertices = new List<Vector3>();
            var uv = new List<Vector2>();
            var faces = Front();
            int count = Outline.Length;
            foreach (var ring in new[] {new Vector2(FaceScale,-.018f), new Vector2(1f,-.011f),
                                         new Vector2(1f,.011f), new Vector2(FaceScale,.018f)})
                foreach (var p in Outline)
                {
                    vertices.Add(Vertex(p, ring.x, ring.y));
                    uv.Add(GingerbreadHat.AtlasUV(p));
                }
            int frontCount = faces.Count;
            for (int i = 0; i < frontCount; i += 3)
            {
                faces.Add(3 * count + faces[i + 2]);
                faces.Add(3 * count + faces[i + 1]);
                faces.Add(3 * count + faces[i]);
            }
            for (int r = 0; r < 3; r++)
                for (int i = 0; i < count; i++)
                {
                    int a = r * count + i, b = r * count + (i + 1) % count;
                    faces.Add(a); faces.Add(a + count); faces.Add(b);
                    faces.Add(b); faces.Add(a + count); faces.Add(b + count);
                }
            if (hat != null) new HatGeometry(vertices, uv, faces).Add(hat);
            var mesh = new Mesh { name = "Gingerbread scout cutter", hideFlags = HideFlags.DontSave };
            if (vertices.Count > ushort.MaxValue) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.SetVertices(vertices); mesh.SetUVs(0, uv); mesh.SetUVs(1, uv); mesh.SetTriangles(faces, 0);
            mesh.RecalculateNormals(); mesh.RecalculateBounds();
            return mesh;
        }

        private sealed class HatGeometry
        {
            private const int SamplesPerUnit = 128;
            private const float HalfDepth = .015f;
            // Keep faint edge pixels or thin brims and antler tips disappear.
            private const float Cutoff = 80.5f;
            private readonly List<Vector3> vertices;
            private readonly List<Vector2> uvs;
            private readonly List<int> faces;
            private readonly Vector2[] polygon = new Vector2[5];

            private readonly struct Sample
            {
                internal readonly Vector2 point;
                internal readonly byte alpha;
                internal bool Solid => alpha > Cutoff;

                internal Sample(GingerbreadHat hat, float x, float y)
                {
                    point = new Vector2(x / SamplesPerUnit, y / SamplesPerUnit);
                    alpha = hat.Pixel(point).a;
                }
            }

            internal HatGeometry(List<Vector3> vertices, List<Vector2> uvs, List<int> faces)
            {
                this.vertices = vertices;
                this.uvs = uvs;
                this.faces = faces;
            }

            internal void Add(GingerbreadHat hat)
            {
                var bounds = hat.Bounds;
                if (bounds.width <= 0f || bounds.height <= 0f) return;
                int left = Mathf.FloorToInt(bounds.xMin * SamplesPerUnit) - 1;
                int bottom = Mathf.FloorToInt(bounds.yMin * SamplesPerUnit) - 1;
                int columns = Mathf.CeilToInt(bounds.xMax * SamplesPerUnit) + 1 - left;
                int top = Mathf.CeilToInt(bounds.yMax * SamplesPerUnit) + 1;
                var below = new Sample[columns + 1];
                var above = new Sample[columns + 1];
                for (int x = 0; x <= columns; x++) below[x] = new Sample(hat, left + x, bottom);
                for (int y = bottom; y < top; y++)
                {
                    for (int x = 0; x <= columns; x++) above[x] = new Sample(hat, left + x, y + 1);
                    int run = -1;
                    for (int x = 0; x < columns; x++)
                    {
                        var a = below[x]; var b = above[x]; var c = above[x + 1]; var d = below[x + 1];
                        var center = new Sample(hat, left + x + .5f, y + .5f);
                        if (a.Solid && b.Solid && c.Solid && d.Solid && center.Solid)
                        {
                            if (run < 0) run = x;
                            continue;
                        }
                        if (run >= 0)
                        {
                            AddStrip(below[run], above[run], b, a);
                            run = -1;
                        }
                        if (!a.Solid && !b.Solid && !c.Solid && !d.Solid && !center.Solid)
                            continue;
                        if (a.Solid == c.Solid && b.Solid == d.Solid)
                        {
                            // The center distinguishes two islands from a single diagonal brim.
                            Clip(a, b, center); Clip(b, c, center); Clip(c, d, center); Clip(d, a, center);
                        }
                        else
                        {
                            int count = 0;
                            var entry = Vector2.zero; var exit = Vector2.zero;
                            ClipEdge(d, a, ref count, ref entry, ref exit);
                            ClipEdge(a, b, ref count, ref entry, ref exit);
                            ClipEdge(b, c, ref count, ref entry, ref exit);
                            ClipEdge(c, d, ref count, ref entry, ref exit);
                            AddFaces(count);
                            AddRim(exit, entry);
                        }
                    }
                    if (run >= 0) AddStrip(below[run], above[run], above[columns], below[columns]);
                    var previous = below; below = above; above = previous;
                }
            }

            private void AddStrip(Sample a, Sample b, Sample c, Sample d)
            {
                polygon[0] = a.point; polygon[1] = b.point; polygon[2] = c.point; polygon[3] = d.point;
                AddFaces(4);
            }

            private static Vector2 Crossing(Sample a, Sample b)
            {
                // Round both sides of a shared edge the same way.
                if (a.alpha > b.alpha) (a, b) = (b, a);
                return Vector2.LerpUnclamped(a.point, b.point, (Cutoff - a.alpha) / (b.alpha - a.alpha));
            }

            private void Clip(Sample a, Sample b, Sample c)
            {
                int count = 0;
                var entry = Vector2.zero; var exit = Vector2.zero;
                ClipEdge(c, a, ref count, ref entry, ref exit);
                ClipEdge(a, b, ref count, ref entry, ref exit);
                ClipEdge(b, c, ref count, ref entry, ref exit);
                if (count == 0) return;
                AddFaces(count);
                if (a.Solid != b.Solid || b.Solid != c.Solid) AddRim(exit, entry);
            }

            private void AddRim(Vector2 exit, Vector2 entry)
            {
                // The cut edge follows the same clockwise boundary as the front face.
                int start = vertices.Count;
                AddVertex(exit, -HalfDepth); AddVertex(exit, HalfDepth);
                AddVertex(entry, -HalfDepth); AddVertex(entry, HalfDepth);
                Triangle(start, start + 1, start + 2);
                Triangle(start + 2, start + 1, start + 3);
            }

            private void ClipEdge(Sample from, Sample to, ref int count, ref Vector2 entry, ref Vector2 exit)
            {
                if (from.Solid != to.Solid)
                {
                    var crossing = Crossing(from, to);
                    polygon[count++] = crossing;
                    if (to.Solid) entry = crossing;
                    else exit = crossing;
                }
                if (to.Solid) polygon[count++] = to.point;
            }

            private void AddFaces(int count)
            {
                int start = vertices.Count;
                for (int i = 0; i < count; i++) AddVertex(polygon[i], -HalfDepth);
                for (int i = 0; i < count; i++) AddVertex(polygon[i], HalfDepth);
                for (int i = 1; i < count - 1; i++)
                {
                    Triangle(start, start + i, start + i + 1);
                    Triangle(start + count, start + count + i + 1, start + count + i);
                }
            }

            private void AddVertex(Vector2 point, float depth)
            {
                vertices.Add(Vertex(point, FaceScale, depth));
                uvs.Add(GingerbreadHat.AtlasUV(point));
            }

            private void Triangle(int a, int b, int c)
            {
                faces.Add(a); faces.Add(b); faces.Add(c);
            }
        }
    }
}
