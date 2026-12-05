using System;
using System.IO;
using UnityEngine;
using Object = UnityEngine.Object;

namespace PeakWinterEvent
{
    internal static class MoonGateVista
    {
        private static readonly int FakePeak = Shader.PropertyToID("_FakePeak");
        private static MeshRenderer gateRenderer;
        private static Material original, winter;
        private static Texture2D vista;
        private static int slot;

        internal static void Apply(Transform gate)
        {
            if (!gate || !gate.TryGetComponent<MeshRenderer>(out var renderer)) return;
            if (gateRenderer == renderer && winter) return;
            Reset();
            var materials = renderer.sharedMaterials;
            int index = Array.FindIndex(materials, m => m && m.HasProperty(FakePeak) && m.GetTexture(FakePeak));
            if (index < 0) return;
            var native = materials[index];
            var texture = native.GetTexture(FakePeak);

            try
            {
                bool packed = SystemInfo.SupportsTextureFormat(TextureFormat.DXT1);
                using var stream = typeof(MoonGateVista).Assembly.GetManifestResourceStream(
                    packed ? "PeakWinterEvent.MoonGateMipmaps" : "PeakWinterEvent.MoonGateSnow");
                if (stream == null) throw new InvalidDataException("Missing snowy Moon Gate vista.");
                if (packed)
                {
                    vista = new Texture2D(1536, 1536, TextureFormat.DXT1, true, false);
                    var pixels = vista.GetRawTextureData<byte>();
                    if (pixels.Length != stream.Length) throw new InvalidDataException("Incomplete Moon Gate mip chain.");
                    var chunk = new byte[32768];
                    for (int offset = 0; offset < pixels.Length;)
                    {
                        int size = stream.Read(chunk, 0, Math.Min(chunk.Length, pixels.Length - offset));
                        if (size == 0) throw new EndOfStreamException();
                        Unity.Collections.NativeArray<byte>.Copy(chunk, 0, pixels, offset, size);
                        offset += size;
                    }
                    vista.Apply(false, true);
                }
                else
                {
                    vista = new Texture2D(2, 2, TextureFormat.RGB24, true, false);
                    using var reader = new BinaryReader(stream);
                    if (!ImageConversion.LoadImage(vista, reader.ReadBytes((int)stream.Length), true))
                        throw new InvalidDataException("Unreadable snowy Moon Gate vista.");
                }
                vista.name = "Moon Gate winter summit";
                vista.hideFlags = HideFlags.DontSave;
                vista.wrapModeU = texture.wrapModeU;
                vista.wrapModeV = texture.wrapModeV;
                vista.filterMode = texture.filterMode;
                vista.anisoLevel = texture.anisoLevel;
                // The arch and trim share this renderer. Only the portal slot gets the snowy view.
                winter = new Material(native) { name = "Winter Moon Gate", hideFlags = HideFlags.DontSave };
                winter.SetTexture(FakePeak, vista);
                original = native;
                gateRenderer = renderer;
                slot = index;
                materials[index] = winter;
                renderer.sharedMaterials = materials;
            }
            catch { Reset(); throw; }
        }

        internal static void Reset()
        {
            if (gateRenderer && winter)
            {
                var materials = gateRenderer.sharedMaterials;
                if (slot < materials.Length && materials[slot] == winter)
                {
                    materials[slot] = original;
                    gateRenderer.sharedMaterials = materials;
                }
            }
            if (winter) Object.Destroy(winter);
            if (vista) Object.Destroy(vista);
            gateRenderer = null;
            original = null;
            winter = null;
            vista = null;
        }
    }
}
