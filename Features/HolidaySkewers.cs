using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Rendering;

namespace PeakWinterEvent
{
    internal sealed class HolidaySkewers : MonoBehaviour
    {
        private static readonly int BaseTexture = Shader.PropertyToID("_BaseTexture");
        private static readonly HashSet<HolidaySkewers> active = new HashSet<HolidaySkewers>();
        private static readonly Dictionary<Texture, Texture2D> stripes = new Dictionary<Texture, Texture2D>();
        private Material material;
        private Texture original;
        private Texture2D striped;
        private Material ownedMaterial;

        internal static void Refresh(Item item)
        {
            if (!item) return;
            var itemName = item.name;
            if (itemName != "Marshmallow" && itemName != "Marshmallow(Clone)") return;
            item.TryGetComponent<HolidaySkewers>(out var skin);
            if (skin && skin.striped) return;
            var stick = item.transform.Find("Marshmallow (1)");
            if (!stick || !stick.TryGetComponent<MeshRenderer>(out var renderer)) return;
            var shared = renderer.sharedMaterial;
            if (!shared || !shared.HasProperty(BaseTexture)) return;
            var atlas = shared.GetTexture(BaseTexture);
            if (!atlas) return;
            if (!stripes.TryGetValue(atlas, out var replacement))
            {
                replacement = MakeStripes(atlas);
                stripes.Add(atlas, replacement);
            }
            if (!skin) skin = item.gameObject.AddComponent<HolidaySkewers>();
            // ItemCooking changes the tint on this per-item material. Hover uses its own property block.
            skin.material = renderer.material;
            if (skin.material != shared) skin.ownedMaterial = skin.material;
            skin.original = atlas;
            skin.striped = replacement;
            skin.material.SetTexture(BaseTexture, replacement);
            active.Add(skin);
        }

        private static Texture2D MakeStripes(Texture source)
        {
            const CopyTextureSupport copies = CopyTextureSupport.TextureToRT | CopyTextureSupport.RTToTexture;
            return PaintAtlas(source, (SystemInfo.copyTextureSupport & copies) == copies);
        }

        private static Texture2D PaintAtlas(Texture source, bool gpuCopy)
        {
            const int width = 128;
            const int height = 1024;
            const int capWidth = 20, capHeight = 164, shaftY = 471;
            bool srgb = source.isDataSRGB;
            var previous = RenderTexture.active;
            bool previousWrite = GL.sRGBWrite;
            Texture2D result = null;
            RenderTexture target = null;
            try
            {
                result = new Texture2D(width, height, TextureFormat.RGBA32, true, !srgb)
                {
                    name = "Winter candy cane stripes", hideFlags = HideFlags.DontSave,
                    wrapMode = source.wrapMode, filterMode = FilterMode.Trilinear, anisoLevel = 16
                };
                var descriptor = new RenderTextureDescriptor(width, height, result.graphicsFormat, 0)
                {
                    useMipMap = gpuCopy, autoGenerateMips = false, mipCount = gpuCopy ? result.mipmapCount : 1
                };
                target = RenderTexture.GetTemporary(descriptor);
                GL.sRGBWrite = srgb && QualitySettings.activeColorSpace == ColorSpace.Linear;
                Graphics.Blit(source, target);
                if (!gpuCopy)
                {
                    RenderTexture.active = target;
                    result.ReadPixels(new Rect(0, 0, width, height), 0, 0, false);
                }
                var pixels = result.GetRawTextureData<byte>();
                using (var data = typeof(HolidaySkewers).Assembly.GetManifestResourceStream("PeakWinterEvent.SkewerBands"))
                using (var bands = new GZipStream(data, CompressionMode.Decompress))
                {
                    var chunk = new byte[8192];
                    for (int y = 0; y < capHeight; y++)
                        CopyBand(bands, chunk, pixels, y * width * 4, capWidth * 4);
                    CopyBand(bands, chunk, pixels, shaftY * width * 4, (height - shaftY) * width * 4);
                }
                result.Apply(!gpuCopy, true);
                if (gpuCopy)
                {
                    // The two painted islands are rectangles. The rest stays on the GPU.
                    Graphics.CopyTexture(result, 0, 0, 0, shaftY, width, height - shaftY, target, 0, 0, 0, shaftY);
                    Graphics.CopyTexture(result, 0, 0, 0, 0, capWidth, capHeight, target, 0, 0, 0, 0);
                    target.GenerateMips();
                    Graphics.CopyTexture(target, result);
                }
                return result;
            }
            catch
            {
                if (result) Destroy(result);
                throw;
            }
            finally
            {
                GL.sRGBWrite = previousWrite;
                RenderTexture.active = previous;
                if (target) RenderTexture.ReleaseTemporary(target);
            }
        }

        private static void CopyBand(Stream stream, byte[] chunk, NativeArray<byte> pixels, int offset, int count)
        {
            while (count > 0)
            {
                int read = stream.Read(chunk, 0, System.Math.Min(chunk.Length, count));
                if (read == 0) throw new EndOfStreamException("Incomplete candy cane bands.");
                NativeArray<byte>.Copy(chunk, 0, pixels, offset, read);
                offset += read;
                count -= read;
            }
        }

        private void Restore()
        {
            if (material && striped && material.GetTexture(BaseTexture) == striped)
                material.SetTexture(BaseTexture, original);
            original = null;
            striped = null;
            material = null;
        }

        private void OnDestroy()
        {
            active.Remove(this);
            Restore();
            if (ownedMaterial) Destroy(ownedMaterial);
        }

        internal static void Reset()
        {
            foreach (var skin in active)
                if (skin) skin.Restore();
            active.Clear();
            foreach (var atlas in stripes.Values)
                if (atlas) Destroy(atlas);
            stripes.Clear();
        }
    }
}
