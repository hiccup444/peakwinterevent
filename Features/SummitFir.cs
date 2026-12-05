using System.Collections.Generic;
using Peak;
using UnityEngine;

namespace PeakWinterEvent
{
    internal static class SummitFir
    {
        private static readonly float[] Skirt = { .56f, 1.28f, 1.99f, 2.67f, 3.29f };
        private static readonly float[] Height = { 1.58f, 1.50f, 1.42f, 1.22f, 1.14f };
        private static readonly float[] Radius = { 1.24f, 1.04f, .84f, .63f, .43f };
        private static readonly (int tip, float extension, float scale)[] Branches = {
            (14, .045f, .46f), (16, .18f, .45f), (10, .09f, .48f)
        };
        private const float TwigRadius = .013f;
        private static Mesh model, cradle;
        private static Material[] palette;

        internal static void Release()
        {
            if (model) Object.Destroy(model);
            if (cradle) Object.Destroy(cradle);
            model = cradle = null;
            if (palette == null) return;
            foreach (var material in palette) if (material) Object.Destroy(material);
            palette = null;
        }

        internal static void Build(GameObject tree)
        {
            if (!model) model = new Builder().Make();
            if (palette == null)
            {
                var shader = Shader.Find("Universal Render Pipeline/Lit");
                palette = new[] {
                    Paint(shader, "Fir bark", new Color32(101, 66, 42, 255)),
                    Paint(shader, "Fir shaded needles", new Color32(21, 68, 57, 255)),
                    Paint(shader, "Fir needles", new Color32(29, 101, 78, 255)),
                    Paint(shader, "Fir young needles", new Color32(53, 127, 91, 255)),
                    Paint(shader, "Fir snow", new Color32(225, 242, 242, 255)),
                    Paint(shader, "Twisted gold garland", new Color32(240, 173, 65, 255)),
                    Paint(shader, "Candle gold", new Color32(255, 217, 122, 255))
                };
                palette[6].EnableKeyword("_EMISSION");
                palette[6].SetColor("_EmissionColor", new Color(1.15f, .56f, .11f));
            }
            tree.AddComponent<MeshFilter>().sharedMesh = model;
            tree.AddComponent<MeshRenderer>().sharedMaterials = palette;
        }

        internal static void FitDecoration(Transform mount, int index)
        {
            if (index == Branches.Length)
            {
                const float size = .67f;
                int top = Skirt.Length - 1;
                // The top of the star's sleeve is 0.196 model units below its origin.
                mount.localScale = Vector3.one * size;
                mount.localPosition = Vector3.up * (Skirt[top] + Height[top] + .196f * size);
                return;
            }

            var branch = Branches[index];
            var perch = Perch(index, out _, out var outward);
            mount.localRotation = Quaternion.LookRotation(outward, Vector3.up);
            mount.localScale = Vector3.one * branch.scale;
            // The loop rests on the twig at 0.475 above the ornament pivot.
            mount.localPosition = perch - Vector3.up * (.475f * branch.scale - TwigRadius);
        }

        private static Vector3 Radial(float angle) => new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));

        private static Vector3 Hem(int tier, int segment, Vector3 outward, float variation)
        {
            bool tip = (segment & 1) == 0;
            float radius = Radius[tier] * ((tip ? 1f : .81f) + variation);
            if (tier > 0 && tier <= Branches.Length && segment == Branches[tier - 1].tip)
                radius += Branches[tier - 1].extension;
            return outward * radius + Vector3.up * (Skirt[tier] + Height[tier] * ((tip ? -.065f : .10f) + variation * .5f));
        }

        private static float TipVariation(int tier, int segment) => .035f * Mathf.Sin(segment * 3.7f + tier * 1.3f);

        private static Vector3 Perch(int index, out Vector3 needles, out Vector3 outward)
        {
            int tier = index + 1;
            int tip = Branches[index].tip;
            outward = Radial(tip * 2f * Mathf.PI / (24 - tier * 2) + tier * .31f);
            needles = Hem(tier, tip, outward, TipVariation(tier, tip));
            return needles + outward * .048f - Vector3.up * .008f;
        }

        internal static void AddGemCradle(Transform tree, ScoutStatue statue)
        {
            if (!statue.gemSpot || !statue.gemPrefab) return;
            var crystal = statue.gemPrefab.transform.Find("Cube (2)")?.GetComponent<MeshFilter>();
            if (!crystal || !crystal.sharedMesh) return;
            var gemToTree = tree.worldToLocalMatrix * Matrix4x4.TRS(statue.gemSpot.position, statue.gemSpot.rotation,
                statue.gemPrefab.transform.localScale) * statue.gemPrefab.transform.worldToLocalMatrix * crystal.transform.localToWorldMatrix;
            var bounds = crystal.sharedMesh.bounds;
            var holder = new GameObject("Strange Gem candle cup", typeof(MeshFilter), typeof(MeshRenderer));
            holder.transform.SetParent(tree, false);
            holder.layer = tree.gameObject.layer;
            holder.transform.localPosition = gemToTree.MultiplyPoint3x4(bounds.center);
            float radius = (gemToTree.MultiplyVector(Vector3.right * bounds.extents.x).magnitude +
                gemToTree.MultiplyVector(Vector3.up * bounds.extents.y).magnitude +
                gemToTree.MultiplyVector(Vector3.forward * bounds.extents.z).magnitude) / 3f;
            holder.transform.localScale = Vector3.one * radius;
            if (!cradle) cradle = new Builder().CandleCup();
            holder.GetComponent<MeshFilter>().sharedMesh = cradle;
            holder.GetComponent<MeshRenderer>().sharedMaterial = palette[5];
        }

        private static Material Paint(Shader shader, string name, Color color)
        {
            var material = new Material(shader) { name = name, hideFlags = HideFlags.DontSave };
            material.SetColor("_BaseColor", color);
            material.SetFloat("_Smoothness", .18f);
            return material;
        }

        private sealed class Builder
        {
            private readonly List<Vector3> vertices = new List<Vector3>();
            private readonly List<int>[] triangles = {
                new List<int>(), new List<int>(), new List<int>(), new List<int>(),
                new List<int>(), new List<int>(), new List<int>()
            };

            internal Mesh Make()
            {
                Cylinder(Vector3.down * 1.04f, Vector3.up * .98f, .24f, .17f, 9, 0);
                for (int tier = 0; tier < Skirt.Length; tier++) Boughs(tier);
                for (int tier = 0; tier < 4; tier++) Garland(tier);
                for (int i = 0; i < Branches.Length; i++) OrnamentTwig(i);
                return Finish("Snow-tipped summit fir", triangles.Length);
            }

            internal Mesh CandleCup()
            {
                Vector3 root = new Vector3(0f, -1.59f, 2.70f), elbow = new Vector3(0f, -1.67f, .80f);
                Vector3 foot = Vector3.down * 1.24f;
                Cylinder(root, elbow, .16f, .13f, 8, 0);
                Cylinder(elbow, foot, .13f, .16f, 8, 0);
                Cylinder(foot, Vector3.down * 1.13f, .31f, .40f, 12, 0);
                Cylinder(Vector3.down * 1.13f, Vector3.down * .86f, .4f, .76f, 12, 0);
                Cylinder(Vector3.down * .86f, Vector3.down * .77f, .76f, .85f, 12, 0);
                Cylinder(Vector3.down * .77f, Vector3.down * .72f, .85f, .84f, 12, 0);
                // The bowl is visible from above once the gem is gone.
                for (int i = 0; i < 12; i++)
                {
                    Vector3 a = Radial(i * Mathf.PI / 6f), b = Radial((i + 1) * Mathf.PI / 6f);
                    Vector3 top = Vector3.down * .72f;
                    Triangle(top + a * .84f, top + a * .73f, top + b * .84f, 0);
                    Triangle(top + b * .84f, top + a * .73f, top + b * .73f, 0);
                    Triangle(top + a * .73f, Vector3.down * 1.06f, top + b * .73f, 0);
                }
                for (int i = 0; i < 3; i++)
                {
                    var outwards = Radial((i * 120f + 32f) * Mathf.Deg2Rad);
                    Vector3 low = outwards * .69f + Vector3.down * .87f;
                    Vector3 curl = outwards * .90f + Vector3.down * .61f;
                    Cylinder(low, curl, .10f, .082f, 6, 0);
                    Cylinder(curl, outwards * .94f + Vector3.down * .40f, .082f, .025f, 6, 0);
                }
                return Finish("Branch-mounted brass candle cup", 1);
            }

            private Mesh Finish(string title, int submeshes)
            {
                var mesh = new Mesh { name = title, hideFlags = HideFlags.DontSave };
                mesh.SetVertices(vertices);
                mesh.subMeshCount = submeshes;
                for (int i = 0; i < submeshes; i++) mesh.SetTriangles(triangles[i], i);
                mesh.RecalculateNormals();
                mesh.RecalculateBounds();
                return mesh;
            }

            private void Triangle(Vector3 a, Vector3 b, Vector3 c, int paint)
            {
                var faces = triangles[paint];
                faces.Add(vertices.Count); vertices.Add(a);
                faces.Add(vertices.Count); vertices.Add(b);
                faces.Add(vertices.Count); vertices.Add(c);
            }

            private void OrnamentTwig(int index)
            {
                var perch = Perch(index, out var needles, out var outward);
                Cylinder(needles - outward * .115f + Vector3.up * .045f, perch, .034f, TwigRadius, 6, 0);
                Cylinder(perch, perch + outward * .035f + Vector3.up * .011f, TwigRadius, .005f, 6, 0);
            }

            private void Boughs(int tier)
            {
                int sides = 24 - tier * 2;
                float baseY = Skirt[tier], h = Height[tier], r = Radius[tier];
                var apex = Vector3.up * (baseY + h);
                var shoulders = new Vector3[sides];
                var hem = new Vector3[sides];
                for (int i = 0; i < sides; i++)
                {
                    bool tip = (i & 1) == 0;
                    float angle = i * (2f * Mathf.PI / sides) + tier * .31f;
                    float variation = TipVariation(tier, i);
                    shoulders[i] = Radial(angle) * (r * (tip ? .61f : .51f)) + Vector3.up * (baseY + h * .37f);
                    hem[i] = Hem(tier, i, Radial(angle), variation);
                }
                for (int i = 0; i < sides; i++)
                {
                    int j = (i + 1) % sides;
                    int paint = (i & 1) == 0 ? 2 : (i + tier) % 3 == 0 ? 3 : 1;
                    Triangle(shoulders[i], apex, shoulders[j], paint);
                    Triangle(hem[i], shoulders[i], shoulders[j], paint);
                    Triangle(hem[i], shoulders[j], hem[j], paint);
                    Triangle(hem[i], hem[j], Vector3.up * (baseY + .04f), 1);
                    if ((i / 2 + tier) % 4 == 0) continue;
                    int tip = (i & 1) == 0 ? i : j;
                    int notch = tip == i ? j : i;
                    Vector3 edge = Vector3.Lerp(hem[tip], hem[notch], .78f);
                    Vector3 crest = Vector3.Lerp(hem[tip], shoulders[tip], .58f);
                    Vector3 lift = Vector3.up * .014f;
                    if (tip == i) Triangle(hem[tip] + lift, crest + lift, edge + lift, 4);
                    else Triangle(edge + lift, crest + lift, hem[tip] + lift, 4);
                }
            }

            private void Garland(int tier)
            {
                const int steps = 48;
                Vector3 previous = Vector3.zero;
                for (int i = 0; i <= steps; i++)
                {
                    float angle = 2f * Mathf.PI * i / steps + tier * .35f;
                    float scallop = .5f + .5f * Mathf.Cos(angle * 4f + tier);
                    float height = .16f + scallop * .17f;
                    var radial = Radial(angle);
                    var point = radial * (Radius[tier] * (.98f - height) + .012f) +
                        Vector3.up * (Skirt[tier] + Height[tier] * height);
                    if (i > 0) Cylinder(previous, point, .015f, .015f, 4, 5);
                    if (i % 4 == 2)
                    {
                        var bulb = point + radial * .017f - Vector3.up * .053f;
                        Cylinder(bulb - Vector3.up * .06f, bulb, .006f, .043f, 5, 6);
                        Cylinder(bulb, point, .043f, .012f, 5, 6);
                    }
                    previous = point;
                }
            }

            private void Cylinder(Vector3 start, Vector3 end, float low, float high, int sides, int paint)
            {
                var axis = (end - start).normalized;
                var right = Vector3.Cross(axis, Mathf.Abs(axis.y) < .8f ? Vector3.up : Vector3.forward).normalized;
                var side = Vector3.Cross(right, axis);
                for (int i = 0; i < sides; i++)
                {
                    float a = i * 2f * Mathf.PI / sides, b = (i + 1) * 2f * Mathf.PI / sides;
                    var p = right * Mathf.Cos(a) + side * Mathf.Sin(a);
                    var q = right * Mathf.Cos(b) + side * Mathf.Sin(b);
                    Triangle(start + p * low, end + p * high, end + q * high, paint);
                    Triangle(start + p * low, end + q * high, start + q * low, paint);
                }
            }
        }
    }
}
