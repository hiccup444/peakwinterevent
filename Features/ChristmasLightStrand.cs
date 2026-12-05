using System.Collections.Generic;
using UnityEngine;

namespace PeakWinterEvent
{
    internal sealed class ChristmasLightStrand
    {
        private const int Sides = 8;
        private static readonly Vector2 Pine = new Vector2(.42f, .42f);
        private static readonly Vector2 Brass = new Vector2(.42f, .12f);
        // The airport atlas goes red, green, gold, then blue.
        private static readonly Vector2[] glass = {
            new Vector2(.25f,.25f), new Vector2(.25f,.75f), new Vector2(.75f,.25f), new Vector2(.75f,.75f)
        };
        private readonly List<Vector3> vertices = new List<Vector3>();
        private readonly List<Vector2> uv = new List<Vector2>();
        private readonly List<int> cord = new List<int>(), bulbs = new List<int>();

        internal static Mesh Coil()
        {
            var strand = new ChristmasLightStrand();
            const int steps = 96;
            var path = new Vector3[steps + 1];
            for (int i = 0; i <= steps; i++)
            {
                float t = (float)i / steps;
                float angle = t * Mathf.PI * 6f;
                var radial = new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0);
                path[i] = new Vector3(0, .181f, Mathf.Lerp(.343f, .505f, t)) + radial * .105f;
                if (i % 9 == 4)
                    strand.Lamp(path[i], (radial + Vector3.forward * .34f).normalized, .024f, i / 9);
            }
            strand.Wire(path, .009f);
            return strand.Finish("Wound Christmas light cord");
        }

        internal static Mesh Rail()
        {
            var strand = new ChristmasLightStrand();
            var path = new[] {
                new Vector3(.073f,.205f,.38f), new Vector3(.067f,.185f,.30f),
                new Vector3(.076f,.195f,.27f), new Vector3(.057f,.180f,.20f), new Vector3(.053f,.165f,.12f),
                new Vector3(.042f,.145f,.04f), new Vector3(.034f,.120f,0), new Vector3(0,.143f,0),
                new Vector3(-.034f,.120f,0), new Vector3(-.042f,.145f,.04f), new Vector3(-.053f,.165f,.12f),
                new Vector3(-.057f,.180f,.20f), new Vector3(-.076f,.195f,.27f), new Vector3(-.067f,.185f,.30f),
                new Vector3(-.073f,.205f,.38f)
            };
            strand.Wire(path, .006f);
            for (int i = 1; i < path.Length - 1; i += 2)
                if (i != 7) strand.Lamp(path[i], new Vector3(Mathf.Sign(path[i].x), -.72f, -.26f).normalized, .016f, i / 2);
            return strand.Finish("Christmas launcher lights");
        }

        internal static Mesh Span(JungleVine vine)
        {
            var strand = new ChristmasLightStrand();
            var path = new Vector3[vine.colliderRoot.childCount];
            var length = new float[path.Length];
            for (int i = 0; i < path.Length; i++)
            {
                var world = vine.colliderRoot.GetChild(i).position + Vector3.down * vine.colliderOffset;
                path[i] = vine.transform.InverseTransformPoint(world);
                if (i > 0) length[i] = length[i - 1] + Vector3.Distance(path[i - 1], path[i]);
            }
            strand.Wire(path, .042f);
            float total = length[length.Length - 1];
            int count = Mathf.Clamp(Mathf.RoundToInt(total / .78f), 1, 96);
            int edge = 1;
            for (int i = 0; i < count; i++)
            {
                float distance = total * (i + .5f) / count;
                while (edge < length.Length - 1 && length[edge] < distance) edge++;
                float t = Mathf.InverseLerp(length[edge - 1], length[edge], distance);
                var at = Vector3.Lerp(path[edge - 1], path[edge], t);
                var side = Vector3.Cross(path[edge] - path[edge - 1], vine.transform.InverseTransformDirection(Vector3.up)).normalized;
                var down = vine.transform.InverseTransformDirection(Vector3.down);
                var dir = (down + side * (i % 2 == 0 ? .44f : -.44f)).normalized;
                strand.Lamp(at, dir, Mathf.Min(.104f, total / 8f), i);
            }
            return strand.Finish("Christmas chain span");
        }

        private static Vector3 Side(Vector3 axis) =>
            Vector3.Cross(axis, Mathf.Abs(axis.y) < .85f ? Vector3.up : Vector3.right).normalized;

        private int Ring(Vector3 center, Vector3 along, Vector3 side, float radius, Vector2 color)
        {
            int start = vertices.Count;
            var across = Vector3.Cross(along, side).normalized;
            for (int i = 0; i < Sides; i++)
            {
                float angle = i * (2f * Mathf.PI / Sides);
                vertices.Add(center + radius * (side * Mathf.Cos(angle) + across * Mathf.Sin(angle)));
                uv.Add(color);
            }
            return start;
        }

        private static void Join(List<int> faces, int lower, int upper)
        {
            for (int i = 0; i < Sides; i++)
            {
                int n = (i + 1) % Sides;
                faces.Add(lower + i); faces.Add(lower + n); faces.Add(upper + i);
                faces.Add(lower + n); faces.Add(upper + n); faces.Add(upper + i);
            }
        }

        private void Wire(Vector3[] path, float radius)
        {
            var side = Side((path[1] - path[0]).normalized);
            int previous = -1;
            for (int i = 0; i < path.Length; i++)
            {
                var tangent = (path[Mathf.Min(i + 1, path.Length - 1)] - path[Mathf.Max(i - 1, 0)]).normalized;
                if (tangent.sqrMagnitude < .5f) continue;
                side = Vector3.ProjectOnPlane(side, tangent).normalized;
                if (side.sqrMagnitude < .5f) side = Side(tangent);
                int ring = Ring(path[i], tangent, side, radius, Pine);
                if (previous >= 0) Join(cord, previous, ring);
                previous = ring;
            }
        }

        private void Lamp(Vector3 basePoint, Vector3 direction, float radius, int index)
        {
            var side = Side(direction);
            int ring = Ring(basePoint, direction, side, radius * .43f, Pine);
            var socket = basePoint + direction * (radius * .68f);
            int end = Ring(socket, direction, side, radius * .55f, Brass);
            Join(cord, ring, end);
            var tint = glass[index % glass.Length];
            ring = Ring(socket, direction, side, radius * .50f, tint);
            end = Ring(socket + direction * (radius * .67f), direction, side, radius, tint);
            Join(bulbs, ring, end);
            ring = Ring(socket + direction * (radius * 1.5f), direction, side, radius * .77f, tint);
            Join(bulbs, end, ring);
            int tip = vertices.Count;
            vertices.Add(socket + direction * (radius * 2.34f)); uv.Add(tint);
            for (int i = 0; i < Sides; i++)
            {
                bulbs.Add(ring + i); bulbs.Add(ring + (i + 1) % Sides); bulbs.Add(tip);
            }
        }

        private Mesh Finish(string name)
        {
            var mesh = new Mesh { name = name, hideFlags = HideFlags.DontSave };
            mesh.SetVertices(vertices); mesh.SetUVs(0, uv);
            mesh.subMeshCount = 2;
            mesh.SetTriangles(cord, 0); mesh.SetTriangles(bulbs, 1);
            mesh.RecalculateNormals(); mesh.RecalculateBounds();
            mesh.UploadMeshData(true);
            return mesh;
        }
    }
}
