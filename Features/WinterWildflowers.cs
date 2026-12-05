using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace PeakWinterEvent
{
    internal sealed class WinterWildflowers
    {
        private static readonly Dictionary<Texture2D, WinterWildflowers> atlases = new Dictionary<Texture2D, WinterWildflowers>();
        private static readonly Queue<WinterWildflowers> coloring = new Queue<WinterWildflowers>();
        private static readonly Color32[] palette = Palette();
        private readonly List<Material> waiting = new List<Material>();
        private readonly Texture2D source;
        private Texture2D winter;
        private RenderTexture staging;
        private int nextPixel;

        private WinterWildflowers(Texture2D source) => this.source = source;

        internal static void ColorAtlas(Material flowers, Texture2D texture)
        {
            if (!SystemInfo.supportsAsyncGPUReadback) return;
            if (atlases.TryGetValue(texture, out var atlas))
            {
                if (atlas.winter && atlas.waiting.Count == 0) flowers.SetTexture("_Shape", atlas.winter);
                else atlas.waiting.Add(flowers);
                return;
            }
            atlas = new WinterWildflowers(texture);
            atlas.waiting.Add(flowers);
            atlases.Add(texture, atlas);
            // The native BC3 atlas needs an uncompressed target for readback.
            float scale = Mathf.Min(1f, 512f / Mathf.Max(texture.width, texture.height));
            int width = Mathf.Max(1, Mathf.RoundToInt(texture.width * scale));
            int height = Mathf.Max(1, Mathf.RoundToInt(texture.height * scale));
            bool srgb = texture.isDataSRGB;
            atlas.staging = RenderTexture.GetTemporary(width, height, 0, RenderTextureFormat.ARGB32,
                srgb ? RenderTextureReadWrite.sRGB : RenderTextureReadWrite.Linear);
            var previous = RenderTexture.active;
            bool oldWrite = GL.sRGBWrite;
            try
            {
                GL.sRGBWrite = srgb && QualitySettings.activeColorSpace == ColorSpace.Linear;
                Graphics.Blit(texture, atlas.staging);
                AsyncGPUReadback.Request(atlas.staging, 0, TextureFormat.RGBA32, atlas.ApplyColors);
            }
            catch
            {
                RenderTexture.ReleaseTemporary(atlas.staging);
                atlases.Remove(texture);
                throw;
            }
            finally { RenderTexture.active = previous; GL.sRGBWrite = oldWrite; }
        }

        private static Color32[] Palette()
        {
            var colors = new Color32[1024];
            for (int i = 0; i < 256; i++)
            {
                float t = i / 255f;
                colors[i] = Color.Lerp(new Color(.12f,.28f,.24f), new Color(.45f,.65f,.58f), t);
                colors[256+i] = Color.Lerp(new Color(.42f,.16f,.24f), new Color(.83f,.46f,.55f), t);
                colors[512+i] = Color.Lerp(new Color(.23f,.33f,.53f), new Color(.55f,.70f,.91f), t);
                colors[768+i] = Color.Lerp(new Color(.35f,.45f,.52f), new Color(.90f,.92f,.88f), t);
            }
            return colors;
        }

        private void ApplyColors(AsyncGPUReadbackRequest read)
        {
            RenderTexture.ReleaseTemporary(staging);
            staging = null;
            if (waiting.Count == 0 || !source || read.hasError) return;
            winter = new Texture2D(read.width, read.height, TextureFormat.RGBA32, true, !source.isDataSRGB)
            {
                name = "Winter wildflowers", hideFlags = HideFlags.DontSave, wrapMode = source.wrapMode,
                filterMode = source.filterMode, anisoLevel = source.anisoLevel
            };
            winter.SetPixelData(read.GetData<Color32>(), 0);
            coloring.Enqueue(this);
        }

        internal static void TintNextBatch()
        {
            if (coloring.Count > 0 && coloring.Peek().Tint()) coloring.Dequeue();
        }

        private bool Tint()
        {
            var pixels = winter.GetPixelData<Color32>(0);
            int end = Mathf.Min(nextPixel + 8192, pixels.Length);
            for (; nextPixel < end; nextPixel++)
            {
                var p = pixels[nextPixel];
                if (p.a != 0)
                {
                    int group = p.g * 100 > p.r * 112 && p.g * 100 > p.b * 112 ? 0 :
                        p.r * 100 > p.g * 135 && p.r * 100 > p.b * 110 ? 256 :
                        p.b * 100 > p.r * 112 && p.b * 100 > p.g * 106 ? 512 : 768;
                    var color = palette[group + Mathf.Max(p.r, Mathf.Max(p.g, p.b))];
                    color.a = p.a;
                    pixels[nextPixel] = color;
                }
            }
            if (nextPixel < pixels.Length) return false;
            winter.Apply(true, true);
            foreach (var material in waiting)
                if (material && material.GetTexture("_Shape") == source) material.SetTexture("_Shape", winter);
            waiting.Clear();
            return true;
        }

        internal static void Reset()
        {
            coloring.Clear();
            foreach (var atlas in atlases.Values)
            {
                atlas.waiting.Clear();
                if (atlas.winter) Object.Destroy(atlas.winter);
            }
            atlases.Clear();
        }
    }
}
