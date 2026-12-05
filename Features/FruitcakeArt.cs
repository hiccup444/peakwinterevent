using System.IO;
using UnityEngine;
using Object = UnityEngine.Object;

namespace PeakWinterEvent
{
    internal static class FruitcakeArt
    {
        private static AssetBundle bundle;
        private static Mesh loaf;
        private static Material crust;
        private static Texture2D icon;

        internal static void Configure(Item item)
        {
            var model = item.transform.Find("TrailMix");
            var renderer = model.GetComponent<MeshRenderer>();
            if (!bundle) bundle = AssetBundle.LoadFromMemory(Resource("PeakWinterEvent.FruitcakeArt"));
            if (!bundle) throw new InvalidDataException("Unable to load the fruitcake artwork.");
            if (!loaf) loaf = bundle.LoadAsset<Mesh>("loaf");
            if (!loaf) throw new InvalidDataException("Missing fruitcake mesh.");
            if (!crust)
            {
                var icing = bundle.LoadAsset<Texture2D>("icing");
                if (!icing) throw new InvalidDataException("Missing fruitcake texture.");
                crust = new Material(renderer.sharedMaterial.shader) { name = "Fruitcake crust", hideFlags = HideFlags.DontSave };
                crust.SetTexture("_BaseTexture", icing);
                crust.SetFloat("_UseUV2", 0f);
                crust.SetFloat("_VertexColorAmount", 0f);
                crust.SetFloat("_HueStr1", 0f);
                crust.SetFloat("_BaseSmooth", .18f);
                crust.SetFloat("_INTERACTABLE", 1f);
                crust.EnableKeyword("_INTERACTABLE_ON");
            }
            if (!icon)
            {
                icon = new Texture2D(2, 2, TextureFormat.RGBA32, false) { name = "Eternal Fruitcake", hideFlags = HideFlags.DontSave };
                if (!ImageConversion.LoadImage(icon, Resource("PeakWinterEvent.FruitcakeIcon"), true))
                    throw new InvalidDataException("Invalid fruitcake icon.");
                icon.wrapMode = TextureWrapMode.Clamp;
            }
            model.localPosition = new Vector3(0f, .14f, .12f);
            model.localRotation = Quaternion.identity;
            model.localScale = Vector3.one;
            model.GetComponent<MeshFilter>().sharedMesh = loaf;
            model.GetComponent<MeshCollider>().sharedMesh = loaf;
            renderer.sharedMaterials = new[] { crust };
            item.UIData.icon = icon;
            item.UIData.hasAltIcon = item.UIData.hasColorBlindIcon = false;
        }

        private static byte[] Resource(string name)
        {
            using var source = typeof(FruitcakeArt).Assembly.GetManifestResourceStream(name);
            if (source == null) throw new InvalidDataException("Missing embedded resource " + name);
            using var bytes = new MemoryStream();
            source.CopyTo(bytes);
            return bytes.ToArray();
        }

        internal static void Reset()
        {
            if (crust) Object.Destroy(crust);
            if (icon) Object.Destroy(icon);
            if (bundle) bundle.Unload(true);
            bundle = null;
            crust = null;
            icon = null;
            loaf = null;
        }
    }
}
