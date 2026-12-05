using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace PeakWinterEvent
{
    internal static class SnowGlobeGlass
    {
        private static Mesh globe, dome, rim, frost, baseMesh, pine;
        private static Material glass, brass, wood, snow, green, ice, flakes;
        private static readonly Color brassTint = new Color(.94f, .66f, .26f);
        private static readonly Color woodTint = new Color(.45f, .16f, .11f);
        private static Texture2D icon;

        private static void EnsureArt()
        {
            if (globe) return;
            globe = Lathe("Globe", 18, new[] { new Vector2(.65f,-.73f), new Vector2(.93f,-.37f),
                new Vector2(1f,.05f), new Vector2(.9f,.44f), new Vector2(.61f,.8f), new Vector2(.02f,1f) });
            dome = Lathe("Shelter", 36, new[] { new Vector2(1,0), new Vector2(.966f,.259f), new Vector2(.866f,.5f),
                new Vector2(.707f,.707f),new Vector2(.5f,.866f),new Vector2(.259f,.966f),new Vector2(.001f,1) });
            frost = FrostedGlass();
            rim = Lathe("Frosted rim", 36, new[] { new Vector2(.988f,.002f), new Vector2(1f,.008f),
                new Vector2(.992f,.016f), new Vector2(.98f,.008f) });
            baseMesh = Lathe("Globe foot", 16, new[] { new Vector2(0,-1), new Vector2(1,-1),new Vector2(.97f,-.64f),
                new Vector2(.81f,.52f),new Vector2(.92f,.72f),new Vector2(.9f,1),new Vector2(.001f,1) });
            pine = Lathe("Globe fir", 7, new[] { new Vector2(.02f,0), new Vector2(1,0),new Vector2(.42f,.46f),
                new Vector2(.77f,.41f),new Vector2(.26f,.74f),new Vector2(.50f,.68f),new Vector2(.012f,1) });
            glass = Paint("Blown winter glass", new Color(.71f, .92f, 1, .22f));
            ice = new Material(Shader.Find("Sprites/Default")) { name = "Snow shelter", color = new Color(.59f, .85f, 1f, .12f) };
            flakes = new Material(ice) { name = "Frost flecks", color = new Color(.9f, .97f, 1f, .52f) };
            brass = Paint("Globe brass", brassTint);
            wood = Paint("Globe plinth", woodTint);
            snow = Paint("Globe snow", new Color(.94f, .98f, 1));
            green = Paint("Globe fir", new Color(.06f, .38f, .29f));
            icon = DrawIcon();
        }

        internal static void Configure(Item item)
        {
            EnsureArt();
            var stock = item.transform.Find("Compass");
            if (stock) stock.gameObject.SetActive(false);
            // These are wrist pivots. The left palm cups the foot and the right braces the glass.
            var left = item.transform.Find("Hand_L");
            var right = item.transform.Find("Hand_R");
            left.localPosition = new Vector3(-.050f, -.087f, -.038f);
            right.localPosition = new Vector3(.164f, -.020f, -.092f);
            left.localRotation = new Quaternion(-.2320f, .1586f, .5631f, -.7771f).normalized;
            right.localRotation = new Quaternion(0, .683f, .707f, .183f).normalized;
            var model = new GameObject("Snow globe").transform;
            model.SetParent(item.transform, false);
            model.localPosition = Vector3.up * .11f;
            var stand = Part(model, "Carved stand", baseMesh, wood, new Vector3(0, -.103f, 0), new Vector3(.113f, .037f, .113f));
            Part(model, "Brass foot", baseMesh, brass, new Vector3(0, -.123f, 0), new Vector3(.114f, .007f, .114f));
            Part(model, "Snowbank", baseMesh, snow, new Vector3(0, -.065f, 0), new Vector3(.095f, .009f, .095f));
            Part(model, "Fir", pine, green, new Vector3(-.025f, -.058f, 0), new Vector3(.05f, .15f, .05f));
            Part(model, "Fir tip", pine, snow, new Vector3(-.025f, .045f, 0), new Vector3(.019f, .05f, .019f));
            Part(model, "Young fir", pine, green, new Vector3(.042f, -.058f, .012f), new Vector3(.031f, .10f, .031f));
            Part(model, "Glass", globe, glass, new Vector3(0, .031f, 0), Vector3.one * .133f);
            var collider = model.gameObject.AddComponent<SphereCollider>();
            collider.radius = .135f;
            item.mainRenderer = stand;
            item.addtlRenderers = model.GetComponentsInChildren<Renderer>(true);
            item.UIData.icon = icon;
        }

        private static Material Paint(string name, Color c)
        {
            var shader = Shader.Find(c.a < 1f ? "W/Peak_Glass" : "W/Peak_Standard");
            var material = new Material(shader) { name = name };
            material.SetColor("_Tint", c);
            return material;
        }

        private static MeshRenderer Part(Transform parent, string name, Mesh mesh, Material finish, Vector3 at, Vector3 scale)
        {
            var go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer)) { layer = parent.gameObject.layer };
            go.transform.SetParent(parent, false);
            go.transform.localPosition = at;
            go.transform.localScale = scale;
            go.GetComponent<MeshFilter>().sharedMesh = mesh;
            var skin = go.GetComponent<MeshRenderer>();
            skin.sharedMaterial = finish;
            skin.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return skin;
        }

        internal static GameObject Dome(Vector3 center)
        {
            EnsureArt();
            var root = new GameObject("Snow globe shelter");
            root.transform.position = center;
            Part(root.transform, "Frosted glass", dome, ice, Vector3.zero, Vector3.one * SnowGlobe.Radius);
            Part(root.transform, "Frost flecks", frost, flakes, Vector3.zero, Vector3.one * SnowGlobe.Radius);
            Part(root.transform, "Snow rim", rim, ice, Vector3.zero, Vector3.one * SnowGlobe.Radius);
            return root;
        }

        private static Mesh FrostedGlass()
        {
            const int count = 55;
            var random = new System.Random(31337);
            var vertices = new Vector3[count * 4];
            var triangles = new int[count * 6];
            for (int i = 0; i < count; i++)
            {
                float y = .03f + (float)random.NextDouble() * .95f;
                float theta = (float)random.NextDouble() * Mathf.PI * 2f;
                float ring = Mathf.Sqrt(1f - y * y);
                var point = new Vector3(Mathf.Cos(theta) * ring, y, Mathf.Sin(theta) * ring);
                float size = .004f + (float)random.NextDouble() * .006f;
                var side = new Vector3(-Mathf.Sin(theta), 0f, Mathf.Cos(theta));
                var up = Vector3.Cross(side, point);
                int v = i * 4, t = i * 6;
                vertices[v] = point - side * size;
                vertices[v + 1] = point + up * size * 1.5f;
                vertices[v + 2] = point + side * size;
                vertices[v + 3] = point - up * size * 1.5f;
                triangles[t] = triangles[t + 3] = v;
                triangles[t + 1] = v + 1;
                triangles[t + 2] = triangles[t + 4] = v + 2;
                triangles[t + 5] = v + 3;
            }
            var mesh = new Mesh { name = "Winter glass flecks", vertices = vertices, triangles = triangles };
            mesh.UploadMeshData(true);
            return mesh;
        }

        private static Mesh Lathe(string name, int sides, Vector2[] rings)
        {
            var verts = new Vector3[sides * rings.Length];
            var faces = new List<int>(sides * (rings.Length - 1) * 6);
            for (int y = 0; y < rings.Length; y++) for (int x = 0; x < sides; x++)
            {
                int a = y * sides + x;
                float angle = x * 2f * Mathf.PI / sides;
                verts[a] = new Vector3(Mathf.Cos(angle) * rings[y].x, rings[y].y, Mathf.Sin(angle) * rings[y].x);
                if (y == 0) continue;
                int b = y * sides + (x + 1) % sides;
                faces.Add(a - sides); faces.Add(a); faces.Add(b - sides);
                faces.Add(b - sides); faces.Add(a); faces.Add(b);
            }
            var mesh = new Mesh { name = name, vertices = verts, triangles = faces.ToArray() };
            mesh.RecalculateNormals();
            mesh.UploadMeshData(true);
            return mesh;
        }

        private static Texture2D DrawIcon()
        {
            const int size = 96;
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++) for (int x = 0; x < size; x++)
            {
                float px = (x - 47.5f) / size, py = (y - 55f) / size, r = Mathf.Sqrt(px * px + py * py);
                Color c = Color.clear;
                if (r < .36f && py > -.27f)
                {
                    c = r > .333f ? new Color(.71f, .87f, .91f) : new Color(.28f, .57f, .65f, .82f);
                    if (py < -.175f) c = Color.white;
                    float fir = py + .18f;
                    if (fir > 0 && fir < .39f && Mathf.Abs(px + .04f) < (.39f - fir) * .40f) c = new Color(.06f, .35f, .24f);
                    if ((x * 83 + y * 149) % 229 == 0) c = Color.white;
                    if (px < -.15f && py > .065f && r > .268f && r < .296f) c = Color.white;
                }
                if (py < -.24f && py > -.44f && Mathf.Abs(px) < .29f + (py + .24f) * -.22f)
                    c = py > -.268f || py < -.404f ? brassTint : woodTint;
                pixels[y * size + x] = c;
            }
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { name = "Snow globe icon", wrapMode = TextureWrapMode.Clamp };
            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            return tex;
        }
        internal static void Unload()
        {
            foreach (var o in new Object[] { globe, dome, rim, frost, baseMesh, pine, glass, brass, wood, snow, green, ice, flakes, icon }) if (o) Object.Destroy(o);
            globe = null;
        }
    }
}
