using System.IO;
using System.Text;
using UnityEngine;
using Object = UnityEngine.Object;

namespace PeakWinterEvent
{
    internal static class SleighArt
    {
        internal static readonly Vector3 BoardingCleat = new Vector3(-1.95f, -.17f, -.32f);
        private static Mesh[] parts;
        private static Material paint;
        private static Texture2D swatches;
        private static AudioClip bells;
        private static Material climbingLine;

        internal static Material PaperLine
        {
            get
            {
                if (!climbingLine)
                    climbingLine = new Material(Shader.Find("Sprites/Default")) {
                        name = "Wrapping paper rescue line", mainTexture = WrappingPaperAppearance.RopeTile
                    };
                return climbingLine;
            }
        }

        internal static AudioClip Bells
        {
            get
            {
                if (bells) return bells;
                using var reader = Read("SleighBells");
                var samples = new float[reader.BaseStream.Length / 2];
                for (int i = 0; i < samples.Length; i++) samples[i] = reader.ReadInt16() / 32768f;
                bells = AudioClip.Create("Harness bells", samples.Length, 1, 22050, false);
                bells.SetData(samples, 0);
                return bells;
            }
        }

        private static BinaryReader Read(string resource) => new BinaryReader(
            typeof(SleighArt).Assembly.GetManifestResourceStream("PeakWinterEvent." + resource));

        internal static GameObject Mount(Transform chassis, int layer)
        {
            if (parts == null)
            {
                try { Load(); }
                catch { Unload(); throw; }
            }
            var root = new GameObject("Winter rescue sleigh");
            root.transform.SetParent(chassis, false);
            root.transform.localScale = Vector3.one / 1.53f;
            root.transform.localPosition = new Vector3(0f, -1.04f, -.69f);
            foreach (var mesh in parts)
            {
                var part = new GameObject(mesh.name, typeof(MeshFilter), typeof(MeshRenderer)) { layer = layer };
                part.transform.SetParent(root.transform, false);
                part.GetComponent<MeshFilter>().sharedMesh = mesh;
                part.GetComponent<MeshRenderer>().sharedMaterial = paint;
            }
            return root;
        }

        private static void Load()
        {
            using var file = Read("Sleigh");
            if (Encoding.ASCII.GetString(file.ReadBytes(4)) != "WSL1") throw new InvalidDataException("Unknown sleigh mesh.");
            int count = file.ReadByte();
            var palette = new Color32[count];
            for (int i = 0; i < count; i++) palette[i] = new Color32(file.ReadByte(), file.ReadByte(), file.ReadByte(), 255);
            swatches = new Texture2D(count, 1, TextureFormat.RGBA32, false) {
                name = "Sleigh paint", filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp
            };
            swatches.SetPixels32(palette);
            swatches.Apply(false, true);
            var source = Resources.Load<GameObject>("0_Items/TrailMix").GetComponentInChildren<MeshRenderer>(true);
            paint = new Material(source.sharedMaterial.shader) { name = "Sleigh lacquer" };
            paint.SetTexture("_BaseTexture", swatches);
            paint.SetFloat("_UseUV2", 0);
            paint.SetFloat("_VertexColorAmount", 0);
            paint.SetFloat("_HueStr1", 0);
            paint.SetFloat("_BaseSmooth", .18f);

            parts = new Mesh[file.ReadByte()];
            for (int p = 0; p < parts.Length; p++)
            {
                string name = Encoding.ASCII.GetString(file.ReadBytes(file.ReadByte()));
                var points = new Vector3[file.ReadUInt16()];
                var uv = new Vector2[points.Length];
                for (int i = 0; i < points.Length; i++)
                    points[i] = new Vector3(file.ReadInt16(), file.ReadInt16(), file.ReadInt16()) * .001f;
                var indices = new int[3 * file.ReadUInt16()];
                for (int i = 0; i < indices.Length; i += 3)
                {
                    int a = indices[i] = file.ReadUInt16();
                    int b = indices[i + 1] = file.ReadUInt16();
                    int c = indices[i + 2] = file.ReadUInt16();
                    uv[a] = uv[b] = uv[c] = new Vector2((file.ReadByte() + .5f) / count, .5f);
                }
                var mesh = new Mesh { name = name, vertices = points, uv = uv, triangles = indices };
                mesh.RecalculateNormals();
                mesh.UploadMeshData(true);
                parts[p] = mesh;
            }
        }

        internal static void Unload()
        {
            if (parts != null) foreach (var mesh in parts) if (mesh) Object.Destroy(mesh);
            if (paint) Object.Destroy(paint);
            if (swatches) Object.Destroy(swatches);
            if (bells) Object.Destroy(bells);
            if (climbingLine) Object.Destroy(climbingLine);
            parts = null;
            paint = null;
            swatches = null;
            bells = null;
            climbingLine = null;
        }
    }
}
