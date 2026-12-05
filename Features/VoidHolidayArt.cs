using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace PeakWinterEvent
{
    internal sealed partial class VoidHolidayArt
    {
        private enum Ink { Bark, Pine, Holly, Spruce, Snow, Ice, Cranberry, Gold, Amber, Ruby, Mint, Ivory, Timber, Cedar, Steel, Glacier }
        private readonly List<Vector3> points = new List<Vector3>();
        private readonly List<Vector2> uv = new List<Vector2>();
        private readonly List<int> faces = new List<int>();
        private readonly List<Mesh> assets = new List<Mesh>();
        private readonly Texture2D paint, glow;
        private readonly Material material;
        internal readonly Mesh Fir, AlpineFir, Pole, StarLantern, Banner, Pendants, Chalet, Sled, Beacon, Bells;

        internal VoidHolidayArt() : this(false) { }

        internal VoidHolidayArt(bool forCitadel)
        {
            var tones = new Color32[] {
                new Color32(94,56,44,255), new Color32(19,78,67,255), new Color32(30,111,85,255),
                new Color32(51,132,100,255), new Color32(237,246,241,255), new Color32(154,198,204,255),
                new Color32(179,38,54,255), new Color32(218,152,58,255), new Color32(255,191,65,255),
                new Color32(251,67,73,255), new Color32(80,222,168,255), new Color32(255,231,168,255),
                new Color32(142,78,51,255), new Color32(182,110,67,255), new Color32(52,76,83,255),
                new Color32(111,182,208,255)
            };
            paint = Palette("Void holiday enamel", tones);
            var emission = new Color32[tones.Length];
            for (int i = 0; i < tones.Length; i++)
                emission[i] = (Color)tones[i] * (i >= (int)Ink.Amber && i <= (int)Ink.Ivory ? 1f : .14f);
            glow = Palette("Void holiday lamplight", emission);
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader && shader.isSupported)
            {
                material = new Material(shader);
                material.SetTexture("_BaseMap", paint);
                material.SetTexture("_EmissionMap", glow);
                material.SetColor("_EmissionColor", Color.white * 1.25f);
                material.SetFloat("_Smoothness", .24f);
                material.EnableKeyword("_EMISSION");
            }
            else
            {
                material = new Material(WinterAssets.Load<Material>("airport.m-holidayprops"));
                material.SetTexture("_BaseTexture", paint);
            }
            material.name = "Void holiday decorations";
            material.hideFlags = HideFlags.DontSave;
            material.enableInstancing = true;
            Fir = MakeFir(true);
            Banner = MakeBanner();
            if (forCitadel) return;
            AlpineFir = MakeFir(false);
            Pole = MakeRibbonPole();
            StarLantern = MakeStarLantern();
            Pendants = MakePendants();
            Chalet = MakeChalet();
            Sled = MakeSled();
            Beacon = MakeBeacon();
            Bells = MakeBells();
        }

        private static Texture2D Palette(string name, Color32[] tones)
        {
            var texture = new Texture2D(tones.Length, 1, TextureFormat.RGBA32, false)
            {
                name = name, hideFlags = HideFlags.DontSave,
                wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Point
            };
            texture.SetPixels32(tones);
            texture.Apply(false, true);
            return texture;
        }

        private void Face(Vector3 a, Vector3 b, Vector3 c, Ink color)
        {
            int start = points.Count;
            points.Add(a); points.Add(b); points.Add(c);
            var shade = new Vector2(((int)color + .5f) / paint.width, .5f);
            uv.Add(shade); uv.Add(shade); uv.Add(shade);
            faces.Add(start); faces.Add(start + 1); faces.Add(start + 2);
        }

        private static Vector3 Circle(float a) => new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));

        private void Cord(Vector3 a, Vector3 b, float radius, Ink color)
        {
            Vector3 axis = (b - a).normalized;
            Vector3 u = Vector3.Cross(axis, Mathf.Abs(axis.y) > .9f ? Vector3.forward : Vector3.up).normalized * radius;
            Vector3 v = Vector3.Cross(axis, u);
            for (int i = 0; i < 5; i++)
            {
                float angle = i * 2f * Mathf.PI / 5f, next = (i + 1) * 2f * Mathf.PI / 5f;
                var p = u * Mathf.Cos(angle) + v * Mathf.Sin(angle);
                var q = u * Mathf.Cos(next) + v * Mathf.Sin(next);
                Face(a + p, a + q, b + q, color);
                Face(a + p, b + q, b + p, color);
            }
        }

        private void Glass(Vector3 center, float radius, float halfHeight, Ink color)
        {
            for (int i = 0; i < 6; i++)
            {
                var a = center + Circle(i * Mathf.PI / 3f) * radius;
                var b = center + Circle((i + 1) * Mathf.PI / 3f) * radius;
                Face(a, center + Vector3.up * halfHeight, b, color);
                Face(a, b, center - Vector3.up * halfHeight, color);
            }
        }

        private void Star(Vector3 center, float radius, float yaw)
        {
            var right = Circle(yaw);
            var depth = Vector3.Cross(right, Vector3.up) * (radius * .27f);
            Vector3 Corner(int i)
            {
                float angle = i * Mathf.PI / 5f, r = (i % 2 == 0 ? radius : radius * .46f);
                return center + (Vector3.up * Mathf.Cos(angle) + right * Mathf.Sin(angle)) * r;
            }
            for (int i = 0; i < 10; i++)
            {
                var a = Corner(i);
                var b = Corner(i + 1);
                Face(a, center + depth, b, i % 2 == 0 ? Ink.Amber : Ink.Gold);
                Face(b, center - depth, a, i % 2 == 0 ? Ink.Gold : Ink.Amber);
            }
        }

        private Mesh MakeFir(bool dressed)
        {
            Cord(Vector3.zero, Vector3.up * .45f, .044f, Ink.Bark);
            for (int tier = 0; tier < 5; tier++)
            {
                int count = 9 - tier;
                float baseY = .115f + .154f * tier;
                float radius = .295f - tier * .045f;
                for (int i = 0; i < count; i++)
                {
                    float angle = (i + tier * .37f) * Mathf.PI * 2f / count;
                    Vector3 outward = Circle(angle);
                    float variation = Mathf.Sin((i + 1) * 1.73f + tier * 2.66f);
                    var tip = Vector3.up * (baseY + .014f * variation) + outward * radius * (1f + .075f * variation);
                    var left = Vector3.up * (baseY + .057f) + Circle(angle - Mathf.PI / count) * radius * .81f;
                    var right = Vector3.up * (baseY + .057f) + Circle(angle + Mathf.PI / count) * radius * .81f;
                    var crown = Vector3.up * (baseY + .237f);
                    var underside = Vector3.up * (baseY + .025f);
                    var ridge = Vector3.Lerp(tip, crown, .25f) + Vector3.up * .023f;
                    var snowLeft = Vector3.Lerp(left, crown, .36f);
                    var snowRight = Vector3.Lerp(right, crown, .45f);
                    var green = i % 3 == 0 ? Ink.Spruce : Ink.Holly;
                    Face(left, ridge, tip, green); Face(tip, ridge, right, Ink.Pine);
                    Face(left, snowLeft, ridge, green); Face(ridge, snowRight, right, Ink.Holly);
                    Face(snowLeft, crown, ridge, Ink.Snow); Face(ridge, crown, snowRight, Ink.Ice);
                    Face(left, tip, underside, Ink.Pine); Face(underside, tip, right, Ink.Pine);
                    if (dressed && (i + tier) % 2 == 0 && tier < 4)
                        Glass(tip - Vector3.up * .013f, .016f, .023f,
                            (i + tier) % 4 == 0 ? Ink.Ruby : Ink.Amber);
                }
            }
            if (dressed) Star(Vector3.up * 1.01f, .075f, .15f);
            return Finish(dressed ? "Snow-boughed fir and glass lights" : "Snow-laden alpine spruce");
        }

        private Mesh MakePendants()
        {
            for (int i = 0; i < 4; i++)
            {
                var direction = Circle(i * Mathf.PI / 2f + .38f);
                var attach = direction * 1.62f + Vector3.down * .62f;
                var next = Circle((i + 1) * Mathf.PI / 2f + .38f) * 1.62f + Vector3.down * .62f;
                var dip = (attach + next) * .5f + Vector3.down * .26f;
                Cord(direction * .20f, attach, .032f, Ink.Gold);
                Cord(attach, dip, .043f, Ink.Pine); Cord(dip, next, .043f, Ink.Pine);
                Glass(dip - Vector3.up * .07f, .10f, .14f, Ink.Ivory);
                var basePoint = attach + Vector3.down * (i % 2 == 0 ? 2.65f : 1.7f);
                Cord(attach, basePoint, .026f, Ink.Gold);
                if (i % 2 == 0) Star(basePoint + Vector3.down * .33f, .39f, .36f + i * .42f);
                else Glass(basePoint + Vector3.down * .38f, .27f, .41f, i == 1 ? Ink.Ruby : Ink.Mint);
            }
            return Finish("Star lanterns");
        }

        internal Mesh Swag(Vector3 end)
        {
            var previous = Vector3.zero;
            int steps = Mathf.Clamp(Mathf.RoundToInt(end.magnitude / .95f), 8, 36);
            float sag = Mathf.Min(2.2f, end.magnitude * .105f);
            for (int i = 1; i <= steps; i++)
            {
                float t = (float)i / steps;
                var next = t * end + Vector3.down * (4f * sag * t * (1f - t));
                Cord(previous, next, .045f, Ink.Pine);
                if (i < steps)
                {
                    float drop = i % 3 == 0 ? .36f : .13f;
                    var bottom = next + Vector3.down * drop;
                    Cord(next, bottom, .029f, Ink.Gold);
                    if (i % 6 == 0) Star(bottom + Vector3.down * .24f, .29f, .1f);
                    else Glass(bottom + Vector3.down * .14f, .12f, .17f,
                        i % 3 == 0 ? Ink.Mint : i % 3 == 1 ? Ink.Ruby : Ink.Ivory);
                }
                previous = next;
            }
            return Finish("Festoon of glass bulbs and stars");
        }

        private Mesh Finish(string name)
        {
            var mesh = new Mesh { name = name, hideFlags = HideFlags.DontSave };
            mesh.SetVertices(points); mesh.SetUVs(0, uv); mesh.SetTriangles(faces, 0);
            mesh.RecalculateNormals(); mesh.RecalculateBounds(); mesh.UploadMeshData(true);
            assets.Add(mesh);
            points.Clear(); uv.Clear(); faces.Clear();
            return mesh;
        }

        internal Transform Place(Transform holder, string name, Mesh mesh, Vector3 world, float scale = 1f, float yaw = 0f)
        {
            var obj = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
            obj.transform.SetParent(holder, false);
            obj.transform.SetPositionAndRotation(world, Quaternion.Euler(0f, yaw, 0f));
            obj.transform.localScale = Vector3.one * scale;
            obj.GetComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = obj.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = mesh == Fir || mesh == Chalet || mesh == Sled || mesh == Beacon ?
                ShadowCastingMode.On : ShadowCastingMode.Off;
            return obj.transform;
        }

        internal void Release()
        {
            foreach (var asset in assets) Object.Destroy(asset);
            Object.Destroy(material); Object.Destroy(paint); Object.Destroy(glow);
        }

        internal void ReleaseMesh(Mesh mesh)
        {
            if (assets.Remove(mesh)) Object.Destroy(mesh);
        }
    }
}
