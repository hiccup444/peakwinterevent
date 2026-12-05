using System.Collections.Generic;
using System.IO;
using UnityEngine;
using Object = UnityEngine.Object;

namespace PeakWinterEvent
{
    internal static class WinterOrnamentArt
    {
        internal static readonly string[] Titles = { "Cranberry Bauble", "Evergreen Bell", "Frostglass Finial", "Golden Tree Star" };
        private static readonly string[] iconNames = { "Bauble", "Bell", "Finial", "Star" };
        private enum Enamel { Cranberry, Wine, Brass, Gold, Ivory, Evergreen, Mint, Frost, Glacier, Silver, Amber }
        private static readonly Color32[] colors = {
            new Color32(197, 36, 65, 255), new Color32(119, 21, 49, 255), new Color32(183, 107, 45, 255),
            new Color32(255, 204, 84, 255), new Color32(255, 238, 194, 255), new Color32(26, 119, 87, 255),
            new Color32(109, 216, 171, 255), new Color32(112, 213, 239, 255), new Color32(45, 124, 181, 255),
            new Color32(221, 240, 244, 255), new Color32(225, 142, 40, 255)
        };
        private static readonly Mesh[] shapes = new Mesh[4];
        private static readonly Texture2D[] icons = new Texture2D[4];
        private static readonly Dictionary<(int, Mesh), Mesh> fitted = new Dictionary<(int, Mesh), Mesh>();
        private static Texture2D palette;
        private static Material material, mountedEnamel;

        internal static GameObject Mount(Transform parent, int amuletIndex)
        {
            var node = new GameObject(Titles[amuletIndex], typeof(MeshFilter), typeof(MeshRenderer));
            node.transform.SetParent(parent, false);
            node.layer = parent.gameObject.layer;
            node.GetComponent<MeshFilter>().sharedMesh = Shape(amuletIndex);
            node.GetComponent<MeshRenderer>().sharedMaterial = MountedEnamel;
            return node;
        }

        private static Material MountedEnamel
        {
            get
            {
                if (mountedEnamel) return mountedEnamel;
                var lit = Shader.Find("Universal Render Pipeline/Lit");
                if (!lit || !lit.isSupported) return Material;
                mountedEnamel = new Material(lit) { name = "Tree ornament enamel", hideFlags = HideFlags.DontSave };
                mountedEnamel.SetTexture("_BaseMap", Palette);
                mountedEnamel.SetTexture("_EmissionMap", Palette);
                mountedEnamel.SetFloat("_Smoothness", .31f);
                mountedEnamel.SetColor("_EmissionColor", Color.white * .26f);
                mountedEnamel.EnableKeyword("_EMISSION");
                return mountedEnamel;
            }
        }

        internal static Material Material
        {
            get
            {
                if (material) return material;
                var shader = Resources.Load<GameObject>("0_Items/TrailMix").transform.Find("TrailMix")
                    .GetComponent<MeshRenderer>().sharedMaterial.shader;
                material = new Material(shader) { name = "Ornament enamel", hideFlags = HideFlags.DontSave };
                material.SetTexture("_BaseTexture", Palette);
                material.SetFloat("_UseUV2", 0f);
                material.SetFloat("_VertexColorAmount", 0f);
                material.SetFloat("_HueStr1", 0f);
                material.SetFloat("_BaseSmooth", .48f);
                material.SetFloat("_INTERACTABLE", 1f);
                material.EnableKeyword("_INTERACTABLE_ON");
                return material;
            }
        }

        private static Texture2D Palette
        {
            get
            {
                if (palette) return palette;
                palette = new Texture2D(colors.Length, 1, TextureFormat.RGBA32, false)
                {
                    name = "Ornament enamel colors", filterMode = FilterMode.Point,
                    wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave
                };
                palette.SetPixels32(colors);
                palette.Apply(false, true);
                return palette;
            }
        }

        internal static Mesh Fit(int index, Mesh original)
        {
            var key = (index, original);
            if (fitted.TryGetValue(key, out var result)) return result;
            result = Object.Instantiate(Shape(index));
            var vertices = result.vertices;
            var bounds = original.bounds;
            float scale = Mathf.Max(bounds.size.x, bounds.size.y);
            for (int i = 0; i < vertices.Length; i++) vertices[i] = vertices[i] * scale + bounds.center;
            result.SetVertices(vertices);
            result.RecalculateBounds();
            result.hideFlags = HideFlags.DontSave;
            fitted.Add(key, result);
            return result;
        }

        private static Mesh Shape(int index)
        {
            if (!shapes[index])
            {
                var art = new Sculptor();
                switch (index)
                {
                    case 0: art.Bauble(); break;
                    case 1: art.Bell(); break;
                    case 2: art.Finial(); break;
                    case 3: art.Star(); break;
                }
                shapes[index] = art.Mesh(Titles[index]);
            }
            return shapes[index];
        }

        internal static Texture2D Icon(int index)
        {
            if (icons[index]) return icons[index];
            using var source = typeof(WinterOrnamentArt).Assembly.GetManifestResourceStream("PeakWinterEvent.Ornaments." + iconNames[index]);
            if (source == null) throw new InvalidDataException("Missing ornament icon " + iconNames[index]);
            using var bytes = new MemoryStream();
            source.CopyTo(bytes);
            var texture = new Texture2D(2, 2, TextureFormat.RGBA32, true)
            {
                name = Titles[index] + " icon", hideFlags = HideFlags.DontSave, wrapMode = TextureWrapMode.Clamp
            };
            if (!ImageConversion.LoadImage(texture, bytes.ToArray(), true))
            {
                Object.Destroy(texture);
                throw new InvalidDataException("Invalid ornament icon " + iconNames[index]);
            }
            icons[index] = texture;
            return icons[index];
        }

        internal static void Release()
        {
            foreach (var mesh in fitted.Values) if (mesh) Object.Destroy(mesh);
            fitted.Clear();
            for (int i = 0; i < shapes.Length; i++)
            {
                if (shapes[i]) Object.Destroy(shapes[i]);
                if (icons[i]) Object.Destroy(icons[i]);
                shapes[i] = null;
                icons[i] = null;
            }
            if (material) Object.Destroy(material);
            if (mountedEnamel) Object.Destroy(mountedEnamel);
            if (palette) Object.Destroy(palette);
            material = mountedEnamel = null;
            palette = null;
        }

        private sealed class Sculptor
        {
            private const int Sides = 16;
            private readonly List<Vector3> points = new List<Vector3>();
            private readonly List<Vector2> uv = new List<Vector2>();
            private readonly List<int> faces = new List<int>();

            private void Tri(Vector3 a, Vector3 b, Vector3 c, Enamel color)
            {
                if (Vector3.Cross(b - a, c - a).sqrMagnitude < 1e-12f) return;
                int start = points.Count;
                points.Add(a); points.Add(b); points.Add(c);
                var texel = new Vector2(((int)color + .5f) / colors.Length, .5f);
                uv.Add(texel); uv.Add(texel); uv.Add(texel);
                faces.Add(start); faces.Add(start + 1); faces.Add(start + 2);
            }

            private static Vector3[] Ring(float y, float radius, float zigzag = 0f, float twist = 0f)
            {
                var ring = new Vector3[Sides];
                for (int i = 0; i < ring.Length; i++)
                {
                    float angle = 2f * Mathf.PI * i / Sides + twist;
                    ring[i] = new Vector3(Mathf.Sin(angle) * radius, y + (i % 2) * zigzag, Mathf.Cos(angle) * radius);
                }
                return ring;
            }

            private void Band(Vector3[] low, Vector3[] high, Enamel surface, Enamel? stripe = null)
            {
                for (int i = 0; i < Sides; i++)
                {
                    int j = (i + 1) % Sides;
                    var color = stripe.HasValue && i % 4 == 0 ? stripe.Value : surface;
                    Tri(low[i], low[j], high[i], color);
                    Tri(low[j], high[j], high[i], color);
                }
            }

            internal void Bauble()
            {
                var toe = Ring(-.5f, 0f);
                var foot = Ring(-.464f, .159f);
                var belly = Ring(-.34f, .305f);
                var border = Ring(-.205f, .36f);
                var lower = Ring(-.182f, .37f, .058f);
                var upper = Ring(-.148f, .37f, .058f);
                var shoulder = Ring(.001f, .358f);
                var neck = Ring(.164f, .256f);
                var lip = Ring(.235f, .105f);
                Band(toe, foot, Enamel.Wine); Band(foot, belly, Enamel.Cranberry);
                Band(belly, border, Enamel.Cranberry); Band(border, lower, Enamel.Wine);
                Band(lower, upper, Enamel.Ivory); Band(upper, shoulder, Enamel.Cranberry);
                Band(shoulder, neck, Enamel.Cranberry); Band(neck, lip, Enamel.Cranberry);
                Hanger(lip, .235f);
            }

            internal void Bell()
            {
                var clapper = Ring(-.5f, 0f);
                var bead = Ring(-.455f, .081f);
                var inside = Ring(-.387f, .059f);
                Band(clapper, bead, Enamel.Brass); Band(bead, inside, Enamel.Gold);
                Band(inside, Ring(-.33f, .027f), Enamel.Brass);
                var lowerRim = Ring(-.405f, .395f);
                var innerRim = Ring(-.397f, .343f);
                var rim = Ring(-.374f, .401f);
                Band(innerRim, lowerRim, Enamel.Brass);
                Band(Ring(-.255f, 0f), innerRim, Enamel.Evergreen);
                Band(lowerRim, rim, Enamel.Gold);
                var lower = Ring(-.305f, .35f);
                var belt = Ring(-.174f, .275f);
                var stripe = Ring(-.149f, .266f);
                var dome = Ring(.049f, .24f);
                var crown = Ring(.173f, .177f);
                var lip = Ring(.233f, .092f);
                Band(rim, lower, Enamel.Gold); Band(lower, belt, Enamel.Evergreen);
                Band(belt, stripe, Enamel.Mint); Band(stripe, dome, Enamel.Evergreen);
                Band(dome, crown, Enamel.Evergreen); Band(crown, lip, Enamel.Evergreen);
                Hanger(lip, .233f);
            }

            internal void Finial()
            {
                var tip = Ring(-.5f, 0f);
                var bulb = Ring(-.361f, .11f, 0f, -.29f);
                var pear = Ring(-.269f, .15f, 0f, -.16f);
                var waist = Ring(-.166f, .091f);
                var lower = Ring(-.087f, .18f, 0f, .14f);
                var shoulder = Ring(.019f, .251f, 0f, .31f);
                var crown = Ring(.133f, .221f, 0f, .54f);
                var lip = Ring(.239f, .091f, 0f, .72f);
                Band(tip, bulb, Enamel.Glacier, Enamel.Silver); Band(bulb, pear, Enamel.Frost, Enamel.Silver);
                Band(pear, waist, Enamel.Frost, Enamel.Silver); Band(waist, lower, Enamel.Glacier, Enamel.Silver);
                Band(lower, shoulder, Enamel.Frost, Enamel.Silver); Band(shoulder, crown, Enamel.Frost, Enamel.Silver);
                Band(crown, lip, Enamel.Frost, Enamel.Silver);
                Hanger(lip, .239f);
            }

            private void Hanger(Vector3[] lip, float y)
            {
                var crown = Ring(y + .012f, .111f, .024f);
                var rim = Ring(.309f, .104f);
                Band(lip, crown, Enamel.Brass);
                Band(crown, rim, Enamel.Gold, Enamel.Brass);
                Band(rim, Ring(.313f, 0f), Enamel.Gold);
                const int steps = 12, tubeSides = 6;
                var rings = new Vector3[steps, tubeSides];
                for (int i = 0; i < steps; i++)
                {
                    float angle = 2f * Mathf.PI * i / steps;
                    var radial = new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0f);
                    var center = new Vector3(radial.x * .071f, .402f + radial.y * .087f, 0f);
                    for (int j = 0; j < tubeSides; j++)
                    {
                        float t = 2f * Mathf.PI * j / tubeSides;
                        rings[i, j] = center + .014f * (radial * Mathf.Cos(t) + Vector3.forward * Mathf.Sin(t));
                    }
                }
                for (int i = 0; i < steps; i++)
                    for (int j = 0; j < tubeSides; j++)
                    {
                        int n = (i + 1) % steps, k = (j + 1) % tubeSides;
                        Tri(rings[i, j], rings[n, j], rings[i, k], Enamel.Gold);
                        Tri(rings[n, j], rings[n, k], rings[i, k], Enamel.Gold);
                    }
            }

            internal void Star()
            {
                var outer = new Vector3[10];
                for (int i = 0; i < 10; i++)
                {
                    float angle = i * Mathf.PI / 5f;
                    float radius = i % 2 == 0 ? .529f : .242f;
                    outer[i] = new Vector3(Mathf.Sin(angle) * radius, Mathf.Cos(angle) * radius - .03f, 0f);
                }
                for (int i = 0; i < 10; i++)
                {
                    int j = (i + 1) % 10;
                    for (int side = -1; side <= 1; side += 2)
                    {
                        var va = side == 1 ? outer[j] : outer[i];
                        var vb = side == 1 ? outer[i] : outer[j];
                        var a = va * .885f + Vector3.forward * (.036f * side);
                        var b = vb * .885f + Vector3.forward * (.036f * side);
                        Tri(va, vb, a, Enamel.Brass);
                        Tri(vb, b, a, Enamel.Brass);
                        Tri(a, b, new Vector3(0f, -.025f, .149f * side), i % 2 == 0 ? Enamel.Gold : Enamel.Amber);
                    }
                }
                var lower = Ring(-.5f, .073f);
                var neck = Ring(-.311f, .064f);
                Band(Ring(-.5f, 0f), lower, Enamel.Brass);
                Band(lower, neck, Enamel.Gold);
                Band(neck, Ring(-.196f, .034f), Enamel.Brass);
            }

            internal Mesh Mesh(string title)
            {
                var mesh = new Mesh { name = title, hideFlags = HideFlags.DontSave };
                mesh.SetVertices(points); mesh.SetUVs(0, uv); mesh.SetTriangles(faces, 0);
                mesh.RecalculateNormals(); mesh.RecalculateBounds();
                return mesh;
            }
        }
    }
}
