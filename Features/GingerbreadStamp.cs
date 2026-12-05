using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Zorro.Core;
using Object = UnityEngine.Object;

namespace PeakWinterEvent
{
    internal static class GingerbreadStamp
    {
        private const int Size = GingerbreadHat.CookieSize, AtlasSize = GingerbreadHat.AtlasSize, SampleSize = 80;
        private static readonly Color Cream = new Color32(255, 238, 194, 255);
        private static readonly Color Chocolate = new Color32(76, 40, 30, 255);
        private static readonly Color Pupil = new Color32(21, 22, 70, 255);
        private sealed class Icing
        {
            internal Texture2D Icon, Albedo;
            internal GingerbreadHat Hat;
            internal Material Material;
            internal void Release()
            {
                if (Material) Object.Destroy(Material);
                Object.Destroy(Icon);
                Object.Destroy(Albedo);
            }
        }
        private static readonly Dictionary<GingerbreadLook, Icing> biscuits = new Dictionary<GingerbreadLook, Icing>();
        private static readonly Dictionary<(Texture, int), Color32[]> stamps = new Dictionary<(Texture, int), Color32[]>();
        private static readonly Dictionary<string, GingerbreadHat> hats = new Dictionary<string, GingerbreadHat>();
        private static readonly GingerbreadHat plainCap = new GingerbreadHat(null, null);
        private static float[] edge;
        private static Color[] dough;
        private static Color32[] undecorated, pixels, garment, fabric;
        private static readonly Color32[] albedoTable = MakeAlbedoTable();
        private static Mesh shape;
        private static Material biscuit;
        private static Icing preview;
        internal static Mesh Shape => shape ? shape : shape = GingerbreadCutter.Bake();
        internal static Mesh ShapeFor(GingerbreadLook look) => IcingFor(look).Hat.Shape;
        internal static Texture2D IconFor(GingerbreadLook look) => IcingFor(look).Icon;
        internal static void Dress(GingerbreadLook look, Item item, MeshFilter cutter, MeshRenderer renderer)
        {
            var icing = IcingFor(look);
            if (!icing.Material)
            {
                icing.Material = new Material(biscuit) { name = "Scout cookie icing", hideFlags = HideFlags.DontSave };
                icing.Material.SetTexture("_BaseTexture", icing.Albedo);
            }
            cutter.sharedMesh = icing.Hat.Shape;
            renderer.sharedMaterial = icing.Material;
            item.UIData.icon = icing.Icon;
        }

        private static Icing IcingFor(GingerbreadLook look)
        {
            var catalog = Singleton<Customization>.Instance;
            if (!catalog)
            {
                if (preview == null) preview = Decorate(GingerbreadLook.Default, null);
                return preview;
            }
            if (biscuits.TryGetValue(look, out var cached)) return cached;
            var icon = Decorate(look, catalog);
            biscuits.Add(look, icon);
            return icon;
        }

        internal static Material BiscuitMaterial(Shader foodShader)
        {
            if (biscuit) return biscuit;
            biscuit = new Material(foodShader) { name = "Gingerbread icing", hideFlags = HideFlags.DontSave };
            biscuit.SetTexture("_BaseTexture", IcingFor(GingerbreadLook.Default).Albedo);
            biscuit.SetFloat("_UseUV2", 0f);
            biscuit.SetFloat("_VertexColorAmount", 0f);
            biscuit.SetFloat("_HueStr1", 0f);
            biscuit.SetFloat("_BaseSmooth", .19f);
            biscuit.SetFloat("_INTERACTABLE", 1f);
            biscuit.EnableKeyword("_INTERACTABLE_ON");
            return biscuit;
        }

        private static CustomizationOption Option(CustomizationOption[] options, string name)
        {
            if (options == null) return null;
            foreach (var option in options)
                if (option && option.name == name) return option;
            return null;
        }

        private static Color32[] Source(CustomizationOption[] options, string name) => Sample(Option(options, name)?.texture);

        private static GingerbreadHat HatFor(Customization catalog, string style)
        {
            if (!catalog) return plainCap;
            if (hats.TryGetValue(style, out var hat)) return hat;
            var texture = Option(catalog.hats, style)?.texture;
            if (!texture) return plainCap;
            var pixels = Sample(texture, Size);
            if (pixels == null) return plainCap;
            hat = new GingerbreadHat(pixels, style);
            hats.Add(style, hat);
            return hat;
        }

        private static Color32[] Sample(Texture texture, int resolution = SampleSize)
        {
            if (!texture) return null;
            if (stamps.TryGetValue((texture, resolution), out var pixels)) return pixels;
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) return null;
            // PEAK's option atlases are GPU-only. Downsample once per vanilla option.
            var previous = RenderTexture.active;
            var buffer = RenderTexture.GetTemporary(resolution, resolution, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            var readable = new Texture2D(resolution, resolution, TextureFormat.RGBA32, false);
            try
            {
                Graphics.Blit(texture, buffer);
                RenderTexture.active = buffer;
                readable.ReadPixels(new Rect(0, 0, resolution, resolution), 0, 0, false);
                pixels = readable.GetPixels32();
                stamps[(texture, resolution)] = pixels;
                return pixels;
            }
            finally
            {
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(buffer);
                Object.Destroy(readable);
            }
        }

        private static Color32[] Atlas(Material material) =>
            material && material.HasProperty("_MainTex") ? Sample(material.GetTexture("_MainTex")) : null;
        private static Color Pigment(Color32[] atlas, float u, float v, Color fallback) =>
            atlas == null ? fallback : (Color)atlas[(int)(v * SampleSize) * SampleSize + (int)(u * SampleSize)];

        private static Icing Decorate(GingerbreadLook look, Customization catalog)
        {
            var eyes = Source(catalog ? catalog.eyes : null, look.Eye);
            var mouth = Source(catalog ? catalog.mouths : null, look.Mouth);
            var hair = Source(catalog ? catalog.accessories : null, look.Accessory);
            var hat = HatFor(catalog, look.Hat);
            var uniform = Option(catalog ? catalog.fits : null, look.Outfit);
            if (edge == null) PrepareDough();
            var clothPixels = Sample(uniform ? uniform.texture : null, Size);
            if (clothPixels != null && fabric == null) fabric = new Color32[Size * Size];
            GingerbreadClothing.BakeInto(garment, clothPixels, fabric, Size, Size, look.Outfit);
            // The cap and beret share their crown and band UVs with the scout uniform atlas.
            var hatCloth = uniform && (look.Hat == "Hat_1_Beret" || look.Hat == "Hat_0_Cap") ? Atlas(uniform.fitHatMaterial) : null;
            var crown = Pigment(hatCloth, .678f, .913f, Cream);
            var hatBand = Pigment(hatCloth, .25f, .691f, Chocolate);
            var shoes = uniform ? Atlas(uniform.fitMaterialShoes) : null;
            var shoe = Color.Lerp(Pigment(shoes, .19f, .60f, Chocolate), Cream, .055f);
            var sash = SashColor(Source(catalog ? catalog.sashes : null, look.Sash));
            System.Array.Copy(undecorated, pixels, pixels.Length);
            Color glaze = Color.Lerp(look.Ink, Cream, .025f) * .88f;
            for (int i = 0; i < edge.Length; i++)
            {
                float d = edge[i];
                if (d <= 0f) continue;
                Vector2 p = Point(i);
                Color c = dough[i];
                if (p.y > .64f && d > .017f) c = Color.Lerp(c, glaze, .985f);
                if (Mathf.Abs(d - .027f) < .007f) c = Color.Lerp(c, Cream, .89f);
                float side = Mathf.Abs(p.x - .5f);
                if (p.y > .47f && p.y < .665f && Mathf.Abs(side - .337f - .010f * Mathf.Sin(p.y * 94f)) < .009f) c = Cream;
                if (d > .024f && p.y < .202f)
                {
                    float cuff = p.y + .28f * (side - .17f);
                    if (cuff < .137f) c = shoe;
                    else if (cuff < .182f) c = Cream;
                    if (Mathf.Abs(cuff - .158f) < .0035f) c = Color.Lerp(Cream, shoe, .40f);
                }
                var cloth = garment[i];
                if (cloth.a > 0 && d > .015f)
                {
                    c = Color.Lerp(c, Frosting(cloth), cloth.a / 255f);
                    float band = .490f + .82f * (p.x - .5f);
                    if (side < .135f && Mathf.Abs(p.y - band) < .008f)
                        c = Color.Lerp(c, sash, .78f);
                    if (look.Medal && Ellipse(p.x,p.y,.563f,.507f,.018f,.021f)) c = new Color32(255,192,66,255);
                }
                if (eyes != null)
                {
                    var eyePoint = new Vector2(.5f + side, p.y);
                    Stamp(ref c, eyes, eyePoint, .576f,.775f,.128f,.116f, true);
                }
                else if (Ellipse(side, p.y, .075f,.775f,.029f,.038f)) c = Pupil;
                if (mouth != null) Stamp(ref c, mouth, p, .5f,.704f,.21f,.145f);
                else if (side < .058f && Mathf.Abs(p.y - (.69f + 5f * side * side)) < .007f) c = Chocolate;
                if (hair != null) Stamp(ref c, hair, p, .5f,.788f,.37f,.205f);
                c.a = Mathf.Clamp01(d * Size + .5f);
                pixels[(i / Size) * AtlasSize + i % Size + GingerbreadHat.LeftMargin] = c;
            }
            PaintHat(pixels, hat, hatCloth != null, crown, hatBand);
            var name = "Gingerbread " + look.ColorRgb.ToString("x6") + "-" + look.Details.ToString("x");
            var icon = Texture(pixels, name, false);
            // Darken the world texture so the food shader doesn't wash out the icing.
            for (int i = 0; i < pixels.Length; i++)
            {
                var c = pixels[i];
                int dimmest = System.Math.Min(c.r, System.Math.Min(c.g, c.b));
                int row = System.Math.Max(0, dimmest - 242) * 256;
                pixels[i] = new Color32(albedoTable[row + c.r].r, albedoTable[row + c.g].g, albedoTable[row + c.b].b, c.a);
            }
            return new Icing { Icon = icon, Albedo = Texture(pixels, name + " albedo", true), Hat = hat };
        }

        private static void PrepareDough()
        {
            edge = new float[Size * Size];
            dough = new Color[edge.Length];
            garment = new Color32[edge.Length];
            undecorated = new Color32[AtlasSize * AtlasSize];
            pixels = new Color32[undecorated.Length];
            for (int i = 0; i < edge.Length; i++)
            {
                float d = edge[i] = GingerbreadCutter.Edge(Point(i));
                var hash = unchecked((uint)(i * 73856093 + (i / Size) * 19349663));
                hash ^= hash >> 15;
                float crumb = (hash & 255) / 255f;
                var c = Color.Lerp(new Color32(149, 74, 31, 255), new Color32(210, 136, 67, 255),
                    Mathf.Clamp01(d * 42f) * (.58f + crumb * .38f));
                c.a = Mathf.Clamp01(d * Size + .5f);
                dough[i] = c;
                undecorated[(i / Size) * AtlasSize + i % Size + GingerbreadHat.LeftMargin] = c;
            }
        }

        private static Color32[] MakeAlbedoTable()
        {
            // Only the 13 brightest input levels pick up the extra sugar highlight.
            var colors = new Color32[14 * 256];
            for (int row = 0; row < 14; row++)
            {
                Color gray = new Color32((byte)(242 + row), 0, 0, 255);
                float sugar = Mathf.Clamp01((gray.r - .95f) * 20f) * .12f;
                for (int i = 0; i < 256; i++)
                {
                    Color channel = new Color32((byte)i, 0, 0, 255);
                    colors[row * 256 + i] = new Color(channel.r * .51f + sugar,
                        channel.r * .55f + sugar, channel.r * .65f + sugar, 1f);
                }
            }
            return colors;
        }

        private static void PaintHat(Color32[] pixels, GingerbreadHat hat, bool fitHat, Color crown, Color hatBand)
        {
            Rect bounds = hat.Bounds;
            for (int y = Mathf.FloorToInt(bounds.yMin * Size); y < Mathf.CeilToInt(bounds.yMax * Size); y++)
                for (int x = Mathf.FloorToInt(bounds.xMin * Size); x < Mathf.CeilToInt(bounds.xMax * Size); x++)
                {
                    var ink = hat.Pixel(new Vector2((x + .5f) / Size, (y + .5f) / Size));
                    if (ink.a == 0) continue;
                    int index = y * AtlasSize + x + GingerbreadHat.LeftMargin;
                    Color cookie = pixels[index];
                    Color frosting = Frosting(ink);
                    if (fitHat && !Dark(ink))
                    {
                        Color cloth = ink.b > ink.r ? hatBand : crown;
                        frosting = Color.Lerp(cloth * (.70f + .30f * ((Color)ink).grayscale), Cream, .06f);
                    }
                    float coverage = ink.a / 255f;
                    float alpha = coverage + cookie.a * (1f - coverage);
                    Color mixed = Color.Lerp(cookie, frosting, coverage / alpha);
                    mixed.a = alpha;
                    pixels[index] = mixed;
                }
        }

        private static Texture2D Texture(Color32[] pixels, string name, bool linear)
        {
            var texture = new Texture2D(AtlasSize, AtlasSize, TextureFormat.RGBA32, true, linear) {
                name = name,
                filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave
            };
            texture.SetPixels32(pixels);
            texture.Apply(true, true);
            return texture;
        }

        private static Vector2 Point(int i) => new Vector2(((i % Size) + .5f) / Size, ((i / Size) + .5f) / Size);
        private static Color SashColor(Color32[] source)
        {
            Color total = Color.black;
            int count = 0;
            if (source != null)
                foreach (var pixel in source)
                    if (pixel.a > 180 && (pixel.r > 45 || pixel.g > 45 || pixel.b > 45)) { total += (Color)pixel; count++; }
            return count > 0 ? Color.Lerp(total / count, Cream, .14f) : new Color32(76,91,126,255);
        }
        private static bool Ellipse(float x, float y, float cx, float cy, float rx, float ry)
        {
            x = (x - cx) / rx; y = (y - cy) / ry;
            return x * x + y * y < 1f;
        }

        private static bool Dark(Color32 ink) => ink.r < 72 && ink.g < 72 && ink.b < 72;
        private static Color Frosting(Color32 ink) => Dark(ink) ? Chocolate : Color.Lerp(ink, Cream, .14f);

        private static void Stamp(ref Color color, Color32[] source, Vector2 p, float cx, float cy,
            float width, float height, bool eye = false)
        {
            float u = (p.x - cx) / width + .5f, v = (p.y - cy) / height + .5f;
            if (u < 0 || v < 0 || u >= 1f || v >= 1f) return;
            var ink = source[(int)(v * SampleSize) * SampleSize + (int)(u * SampleSize)];
            if (ink.a < 12) return;
            if (eye)
            {
                // Face cards use red for sclera and green for pupils. Full blue marks shine, half blue marks lashes.
                float mask = Mathf.Max(ink.r, ink.b) / 255f;
                if (mask > .08f)
                {
                    Color iris = Color.Lerp(Cream, Pupil, ink.g / 255f);
                    if (ink.b > 208 && ink.r > 150) iris = Color.white;
                    else if (ink.b > 80) iris = Pupil;
                    color = Color.Lerp(color, iris, mask);
                }
                return;
            }
            color = Color.Lerp(color, Frosting(ink), ink.a / 255f);
        }

        internal static void ClearSession()
        {
            foreach (var key in new List<GingerbreadLook>(biscuits.Keys))
            {
                if (key.Equals(GingerbreadLook.Default)) continue;
                biscuits[key].Release();
                biscuits.Remove(key);
            }
            stamps.Clear();
        }

        internal static void Reset()
        {
            foreach (var icing in biscuits.Values) icing.Release();
            biscuits.Clear(); stamps.Clear();
            foreach (var hat in hats.Values) hat.Release();
            hats.Clear();
            plainCap.Release();
            if (shape) Object.Destroy(shape);
            if (biscuit) Object.Destroy(biscuit);
            preview?.Release();
            shape = null;
            biscuit = null;
            preview = null;
            edge = null;
            dough = null;
            undecorated = pixels = garment = fabric = null;
        }
    }
}
