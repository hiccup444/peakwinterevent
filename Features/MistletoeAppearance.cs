using System.IO;
using UnityEngine;
using Object = UnityEngine.Object;

namespace PeakWinterEvent
{
    internal static class MistletoeAppearance
    {
        private static Material ribbon, pearl;
        private static Texture2D icon;

        internal static void Build(Transform mount, Item item)
        {
            var source = Resources.Load<GameObject>("0_Items/Winterberry Orange");
            var leaf = source.transform.Find("Yuzu Berry/Leaves.001").GetComponent<MeshFilter>();
            var leafMaterial = leaf.GetComponent<MeshRenderer>().sharedMaterial;
            var snow = Resources.Load<GameObject>("0_Items/Snowball").transform.Find("View").GetComponentInChildren<MeshFilter>(true);
            var snowMaterial = snow.GetComponent<MeshRenderer>().sharedMaterial;
            pearl = Tint(snowMaterial, "Ivory mistletoe berry", new Color(.98f, .96f, .78f));
            ribbon = Tint(snowMaterial, "Mistletoe ribbon", new Color(.85f, .065f, .075f));
            var bow = WinterAssets.Load<Mesh>("items.small-bow");
            var stalk = Resources.GetBuiltinResource<Mesh>("Cylinder.fbx");
            var figure = new GameObject("Mistletoe sprig").transform;
            figure.SetParent(mount, false);
            var knot = new Vector3(0f, -.025f, .035f);
            for (int i = -1; i <= 1; i++)
            {
                float x = i * .15f;
                var end = new Vector3(x, i == 0 ? -.38f : -.265f, .08f + (i == 0 ? .04f : 0f));
                var axis = end - knot;
                Piece(figure, "Stem", stalk, leafMaterial, (knot + end) * .5f,
                    Quaternion.FromToRotation(Vector3.up, axis), new Vector3(.016f, axis.magnitude, .016f));
                var rotation = Quaternion.Euler(10f, i * -15f, i * 34f);
                var lower = Vector3.Lerp(knot, end, .84f);
                Piece(figure, "Berry leaves", leaf.sharedMesh, leafMaterial, lower,
                    rotation, new Vector3(.22f, .33f, .085f));
                var upper = Vector3.Lerp(knot, end, .45f);
                Piece(figure, "Upper leaves", leaf.sharedMesh, leafMaterial, upper,
                    Quaternion.Euler(12f, i * 18f, -32f + i * 28f), new Vector3(.14f, .22f, .065f));
                for (int j = 0; j < 3; j++)
                {
                    var p = lower + new Vector3(j == 1 ? .027f : -.011f, j == 2 ? -.026f : .01f, .052f + j * .005f);
                    Piece(figure, "Pearl berry", snow.sharedMesh, pearl, p, Quaternion.identity, Vector3.one * .054f);
                }
            }
            Piece(figure, "Holiday bow", bow, ribbon, knot + Vector3.forward * .055f,
                Quaternion.Euler(0f, 0f, -12f), new Vector3(.23f, .17f, .09f));

            var compass = item.transform.Find("Compass");
            if (compass) compass.gameObject.SetActive(false);
            var held = Object.Instantiate(figure, item.transform, false);
            held.localPosition = new Vector3(0f, .17f, 0f);
            held.localRotation = Quaternion.Euler(16f, 0f, -17f);
            held.SetAsFirstSibling();
            var collider = held.gameObject.AddComponent<BoxCollider>();
            collider.center = new Vector3(0f, -.19f, .075f);
            collider.size = new Vector3(.39f, .51f, .14f);
            var renderers = held.GetComponentsInChildren<Renderer>(true);
            item.mainRenderer = renderers[0];
            item.addtlRenderers = renderers;
            using var stream = typeof(MistletoeAppearance).Assembly.GetManifestResourceStream("PeakWinterEvent.MistletoeIcon");
            if (stream != null)
            {
                using var bytes = new MemoryStream();
                stream.CopyTo(bytes);
                icon = new Texture2D(2, 2, TextureFormat.RGBA32, false) { name = "Mistletoe icon", hideFlags = HideFlags.DontSave };
                ImageConversion.LoadImage(icon, bytes.ToArray(), true);
                icon.wrapMode = TextureWrapMode.Clamp;
                item.UIData.icon = icon;
            }
        }

        private static Material Tint(Material source, string name, Color color)
        {
            var material = new Material(source) { name = name, hideFlags = HideFlags.DontSave };
            material.SetColor("_Tint", color);
            return material;
        }

        private static void Piece(Transform parent, string name, Mesh mesh, Material material, Vector3 center,
            Quaternion rotation, Vector3 size)
        {
            var node = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
            node.transform.SetParent(parent, false);
            var bounds = mesh.bounds;
            var scale = new Vector3(size.x / bounds.size.x, size.y / bounds.size.y, size.z / bounds.size.z);
            node.transform.localScale = scale;
            node.transform.localRotation = rotation;
            node.transform.localPosition = center - rotation * Vector3.Scale(bounds.center, scale);
            node.GetComponent<MeshFilter>().sharedMesh = mesh;
            node.GetComponent<MeshRenderer>().sharedMaterial = material;
        }

        internal static void Reset()
        {
            if (pearl) Object.Destroy(pearl);
            if (ribbon) Object.Destroy(ribbon);
            if (icon) Object.Destroy(icon);
            pearl = ribbon = null;
            icon = null;
        }
    }
}
