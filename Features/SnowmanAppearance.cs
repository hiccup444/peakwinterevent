using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace PeakWinterEvent
{
    internal static class SnowmanAppearance
    {
        private const string FigureName = "Snowman figure";
        private static readonly Quaternion SnowRotation = Quaternion.Euler(90f, 0f, 0f);
        private static Mesh mound, carrot, twig, hat;
        private static Material snow, coal, orange, wood, fabric;

        internal static void Build(Transform root, int seed)
        {
            Prepare();
            var figure = new GameObject(FigureName).transform;
            figure.SetParent(root, false);
            var random = new System.Random(seed);
            var baseBall = Ball(figure, "Base", new Vector3(0, .25f, 0), new Vector3(.50f, .43f, .47f), random.Next(360), snow);
            var body = Ball(figure, "Body", new Vector3(0, .88f, 0), new Vector3(.345f, .32f, .33f), random.Next(360), snow);
            var head = Ball(figure, "Head", new Vector3(0, 1.30f, 0), new Vector3(.255f, .24f, .24f), 0, snow);
            AddPebble(figure, head, -.092f, 1.34f, .035f, -10);
            AddPebble(figure, head, .091f, 1.35f, .032f, 16);
            for (int i = -2; i <= 2; i++) AddPebble(figure, head, i * .041f, 1.221f + .009f * i * i, .016f, i * 19);
            AddPebble(figure, body, -.009f, 1.00f, .028f, 13);
            AddPebble(figure, body, .013f, .84f, .031f, -25);
            AddPebble(figure, baseBall, -.015f, .56f, .032f, 20);

            var nose = Surface(head, 0, 1.291f);
            var tip = nose + new Vector3(.036f, .023f, .197f);
            Piece(figure, "Carrot", carrot, orange, nose - Vector3.forward * .012f,
                Quaternion.LookRotation(tip - nose), new Vector3(.054f, .054f, .211f));
            Contact(root, nose, tip - (tip - nose) * .15f, .031f);

            Arm(figure, root, new Vector3(-.24f, .86f, 0), new Vector3(-.78f, 1.13f, .06f), 40f);
            Arm(figure, root, new Vector3(.24f, .86f, 0), new Vector3(.74f, 1.22f, .01f), -30f);
            // The plush's hat is wider side to side than front to back.
            var hatAngle = Quaternion.AngleAxis(-4f, Vector3.right) * Quaternion.Euler(-90f, -90f, 0f);
            Piece(figure, "Santa hat", hat, fabric, new Vector3(.001f, 1.563f, .016f),
                hatAngle, new Vector3(.34f, .246f, .212f));
            Contact(root, new Vector3(0f, 1.43f, 0f), new Vector3(-.012f, 1.58f, -.015f), .11f);
        }

        private static void Arm(Transform figure, Transform root, Vector3 from, Vector3 to, float roll)
        {
            var direction = to - from;
            var rotation = Quaternion.LookRotation(direction, Vector3.up) * Quaternion.AngleAxis(roll, Vector3.forward);
            var bounds = twig.bounds;
            float lengthScale = direction.magnitude / bounds.size.z;
            var scale = new Vector3(.052f, .052f, lengthScale);
            // The handle end of the roasting stick points along local -Z.
            var origin = new Vector3(bounds.center.x, bounds.center.y, bounds.min.z);
            var position = from - rotation * Vector3.Scale(origin, scale);
            Piece(figure, "Twig", twig, wood, position, rotation, scale);
            Vector3 Point(float x, float y, float z) => position + rotation * Vector3.Scale(new Vector3(x, y, z), scale);
            Contact(root, Point(.53f, -.31f, -8.55f), Point(1.18f, -.44f, 11.99f), .028f);
            Contact(root, Point(.01f, -.57f, -1.33f), Point(.68f, -2.75f, 1.07f), .018f);
        }

        private static void Contact(Transform root, Vector3 a, Vector3 b, float radius)
        {
            var part = new GameObject("Snowman contact");
            part.layer = root.gameObject.layer;
            part.transform.SetParent(root, false);
            part.transform.SetLocalPositionAndRotation((a + b) * .5f, Quaternion.FromToRotation(Vector3.up, b - a));
            var contact = part.AddComponent<CapsuleCollider>();
            contact.isTrigger = true;
            contact.radius = radius;
            contact.height = (b - a).magnitude + 2f * radius;
        }

        private static Transform Ball(Transform parent, string name, Vector3 position, Vector3 radius, float yaw, Material mat)
        {
            var ext = mound.bounds.extents;
            return Piece(parent, name, mound, mat, position, Quaternion.Euler(0, yaw, 0) * SnowRotation,
                new Vector3(radius.x / ext.x, radius.z / ext.y, radius.y / ext.z));
        }

        private static Vector3[] ballVertices;
        private static int[] ballTriangles;

        // Seat the face and buttons on the actual irregular snow surface at each height.
        private static Vector3 Surface(Transform ball, float x, float y)
        {
            var toFigure = Matrix4x4.TRS(ball.localPosition, ball.localRotation, ball.localScale);
            float front = float.MinValue;
            for (int i = 0; i < ballTriangles.Length; i += 3)
            {
                var a = toFigure.MultiplyPoint3x4(ballVertices[ballTriangles[i]]);
                var b = toFigure.MultiplyPoint3x4(ballVertices[ballTriangles[i + 1]]) - a;
                var c = toFigure.MultiplyPoint3x4(ballVertices[ballTriangles[i + 2]]) - a;
                float area = b.x * c.y - b.y * c.x;
                if (Mathf.Abs(area) < .000001f) continue;
                float u = ((x - a.x) * c.y - (y - a.y) * c.x) / area;
                float v = (b.x * (y - a.y) - b.y * (x - a.x)) / area;
                if (u >= 0 && v >= 0 && u + v <= 1) front = Mathf.Max(front, a.z + u * b.z + v * c.z);
            }
            return new Vector3(x, y, front == float.MinValue ? ball.localPosition.z : front);
        }

        private static void AddPebble(Transform figure, Transform ball, float x, float y, float radius, float yaw)
        {
            var point = Surface(ball, x, y);
            Ball(figure, "Pebble", point + Vector3.forward * radius * .12f,
                new Vector3(radius, radius * .94f, radius * .67f), yaw, coal);
        }

        private static Transform Piece(Transform parent, string name, Mesh mesh, Material mat, Vector3 pos,
            Quaternion rotation, Vector3 scale)
        {
            var part = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
            part.transform.SetParent(parent, false);
            part.transform.SetLocalPositionAndRotation(pos, rotation);
            part.transform.localScale = scale;
            part.GetComponent<MeshFilter>().sharedMesh = mesh;
            part.GetComponent<MeshRenderer>().sharedMaterial = mat;
            return part.transform;
        }

        private static void Prepare()
        {
            if (twig) return;
            mound = WinterAssets.Load<Mesh>("piles.mound");
            ballVertices = mound.vertices;
            ballTriangles = mound.triangles;
            var snowSource = Resources.Load<GameObject>("0_Items/Snowball").transform.Find("View").GetComponentInChildren<MeshRenderer>(true);
            snow = NativeMaterial("snow.pile-material", snowSource.sharedMaterial);
            coal = Tinted("Snowman pebbles", new Color(.046f, .034f, .04f));
            orange = Tinted("Snowman carrot", new Color(.96f, .33f, .055f));
            // The pile's cyan underside shows on a round snowball. Tone it down here.
            var baseColor = snow.GetColor("_BaseColor");
            foreach (var layer in new[] { "_Color1", "_Color3" })
            {
                var paint = snow.GetColor(layer);
                var muted = Color.Lerp(paint, baseColor, layer == "_Color3" ? .72f : .42f);
                muted.a = paint.a;
                snow.SetColor(layer, muted);
            }
            snow.SetColor("_Tint", Color.Lerp(snow.GetColor("_Tint"), Color.white, .22f));
            hat = WinterAssets.Load<Mesh>("items.hat");
            var plush = Resources.Load<GameObject>("0_Items/BingBong_Prop Variant").transform.Find("Holder/Bing Bong Plush/Cube");
            fabric = NativeMaterial("items.mat-plush", plush.GetComponent<Renderer>().sharedMaterial);
            carrot = MakeCarrot();
            var roastingStick = Resources.Load<GameObject>("0_Items/Marshmallow").transform.Find("Marshmallow (1)");
            wood = roastingStick.GetComponent<MeshRenderer>().sharedMaterial;
            twig = MakeTwig(roastingStick.GetComponent<MeshFilter>().sharedMesh);
        }

        private static Material NativeMaterial(string key, Material installed)
        {
            var source = WinterAssets.Load<Material>(key);
            var material = new Material(source) { hideFlags = HideFlags.DontSave };
            if (installed.shader.name == source.shader.name)
            {
                material.shader = installed.shader;
                material.shaderKeywords = source.shaderKeywords;
            }
            return material;
        }

        private static Material Tinted(string name, Color color)
        {
            var material = new Material(snow) { name = name, hideFlags = HideFlags.DontSave };
            material.SetColor("_Tint", color);
            return material;
        }

        private static Mesh MakeCarrot()
        {
            var mesh = Object.Instantiate(mound);
            mesh.name = "Snowman carrot";
            var bounds = mound.bounds;
            var vertices = mesh.vertices;
            for (int i = 0; i < vertices.Length; i++)
            {
                var v = vertices[i] - bounds.center;
                float t = Mathf.InverseLerp(-bounds.extents.z, bounds.extents.z, v.z);
                float taper = Mathf.Lerp(1.28f, .14f, t);
                vertices[i] = new Vector3(v.x * taper / bounds.extents.x, v.y * taper / bounds.extents.y, t);
            }
            mesh.vertices = vertices;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            mesh.UploadMeshData(true);
            return mesh;
        }

        private static Mesh MakeTwig(Mesh source)
        {
            var mesh = source.isReadable ? Object.Instantiate(source) : WinterAssets.CopyRenderBuffers(source);
            mesh.name = "Snowman roasting twig";
            var uv = mesh.uv;
            bool IsWood(int i) => uv[i].y >= .46f || (uv[i].x < .16f && uv[i].y < .16f);
            var original = mesh.triangles;
            var woodFaces = new List<int>(original.Length);
            var verts = mesh.vertices;
            var bounds = new Bounds(verts[System.Array.FindIndex(uv, v => v.y > .5f)], Vector3.zero);
            for (int i = 0; i < original.Length; i += 3)
            {
                if (!IsWood(original[i]) || !IsWood(original[i + 1]) || !IsWood(original[i + 2])) continue;
                for (int j = i; j < i + 3; j++) { woodFaces.Add(original[j]); bounds.Encapsulate(verts[original[j]]); }
            }
            mesh.SetTriangles(woodFaces, 0, false);
            mesh.bounds = bounds;
            mesh.UploadMeshData(true);
            return mesh;
        }

        internal static void Crumble(Transform root, int seed)
        {
            var figure = root.Find(FigureName);
            if (!figure) return;
            figure.SetParent(root.parent, true);
            var random = new System.Random(seed);
            for (int i = 0; i < 10; i++)
            {
                float size = Mathf.Lerp(.045f, .10f, (float)random.NextDouble());
                Ball(figure, "Loose snow", new Vector3((float)random.NextDouble() * .42f - .21f,
                    .30f + (float)random.NextDouble() * .76f, (float)random.NextDouble() * .42f - .21f),
                    new Vector3(size, size * .82f, size), random.Next(360), snow);
            }
            figure.gameObject.AddComponent<SnowmanCrumble>().Begin(random);
        }

        internal static void Reset()
        {
            SnowmanCrumble.Clear();
            foreach (var resource in new Object[] { carrot, twig, snow, coal, orange, fabric })
                if (resource) Object.Destroy(resource);
            carrot = twig = mound = hat = null;
            snow = wood = coal = orange = fabric = null;
            ballVertices = null;
            ballTriangles = null;
        }
    }

    internal sealed class SnowmanCrumble : MonoBehaviour
    {
        private struct Piece
        {
            internal Transform Part;
            internal Vector3 Position, Scale, Drift;
            internal Quaternion Rotation;
            internal float Spin;
        }

        private static readonly HashSet<SnowmanCrumble> active = new HashSet<SnowmanCrumble>();
        private Piece[] pieces;
        private Vector3 axis;
        private float age;

        internal void Begin(System.Random random)
        {
            active.Add(this);
            pieces = new Piece[transform.childCount];
            var direction = Quaternion.Euler(0, random.Next(360), 0) * Vector3.forward;
            axis = Vector3.Cross(Vector3.up, direction);
            for (int i = 0; i < pieces.Length; i++)
            {
                var part = transform.GetChild(i);
                var scatter = Quaternion.Euler(0f, random.Next(360), 0f) * Vector3.forward;
                pieces[i] = new Piece { Part = part, Position = part.localPosition, Scale = part.localScale,
                    Rotation = part.localRotation, Spin = random.Next(-65, 66),
                    Drift = direction * (.12f + .46f * part.localPosition.y) + scatter * Mathf.Lerp(.08f, .69f, (float)random.NextDouble()) };
            }
        }

        private void Update()
        {
            age += Time.deltaTime;
            if (age >= .92f) { Destroy(gameObject); return; }
            float slide = 1f - Mathf.Pow(1f - Mathf.Clamp01(age / .68f), 2f);
            float disappear = 1f - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.57f, .92f, age));
            foreach (var piece in pieces)
            {
                float height = Mathf.Max(.035f, piece.Position.y + age * .22f - age * age * 5.2f);
                var pos = piece.Position + piece.Drift * slide;
                pos.y = height;
                piece.Part.SetLocalPositionAndRotation(pos,
                    Quaternion.AngleAxis(age * (75f + piece.Spin), axis) * piece.Rotation);
                piece.Part.localScale = piece.Scale * disappear;
            }
        }

        private void OnDestroy() => active.Remove(this);

        internal static void Clear()
        {
            foreach (var effect in active)
                if (effect) { effect.gameObject.SetActive(false); Destroy(effect.gameObject); }
            active.Clear();
        }
    }
}
