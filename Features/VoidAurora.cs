using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace PeakWinterEvent
{
    internal sealed class VoidAurora : MonoBehaviour
    {
        private Mesh ribbons;
        private Material light;
        private Texture2D curtain;
        private const int Width = 512, Height = 96;
        private Color32[] pixels;
        private Shader curtainShader;
        private SpecialDayZone night;
        private bool nightApplied;
        private Color originalTop, originalMid, originalBottom, originalSun;
        private static readonly Color SkyTop = new Color(.009f,.016f,.042f);
        private static readonly Color SkyMid = new Color(.018f,.042f,.062f);
        private static readonly Color SkyBottom = new Color(.014f,.024f,.042f);
        private static readonly Color Moonlight = new Color(.23f,.32f,.46f);

        internal static IEnumerable<bool> Create(Transform scenery, Transform shore, Transform summit)
        {
            if (!shore || !summit) yield break;
            var shader = Shader.Find("Sprites/Default");
            if (!shader || !shader.isSupported) yield break;
            var obj = new GameObject("Northern lights", typeof(MeshFilter), typeof(MeshRenderer));
            obj.SetActive(false);
            obj.transform.SetParent(scenery, false);
            var center = Vector3.Lerp(shore.position, summit.position, .53f);
            center.y = summit.position.y;
            var north = Vector3.ProjectOnPlane(summit.position - shore.position, Vector3.up);
            obj.transform.SetPositionAndRotation(center, Quaternion.LookRotation(north.normalized));
            var sky = obj.AddComponent<VoidAurora>();
            sky.night = scenery.parent.Find("Void special day")?.GetComponent<SpecialDayZone>();
            sky.curtainShader = shader;
            sky.pixels = new Color32[Width * Height];
            for (int x = 0; x < Width; x += 16)
            {
                PaintColumns(sky.pixels, x, x + 16);
                yield return true;
            }
            obj.SetActive(true);
        }

        private void Awake()
        {
            curtain = new Texture2D(Width, Height, TextureFormat.RGBA32, true) {
                name = "Aurora rays", hideFlags = HideFlags.DontSave, wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear };
            curtain.SetPixels32(pixels);
            curtain.Apply(true, true);
            pixels = null;
            light = new Material(curtainShader) { name = "Polar curtain", mainTexture = curtain,
                hideFlags = HideFlags.DontSave, renderQueue = (int)RenderQueue.Transparent - 40 };
            ribbons = MakeRibbons();
            GetComponent<MeshFilter>().sharedMesh = ribbons;
            var renderer = GetComponent<MeshRenderer>();
            renderer.sharedMaterial = light;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
        }

        private void OnEnable() => ApplyNight();

        private void ApplyNight()
        {
            var zone = night;
            if (!zone || nightApplied) return;
            nightApplied = true;
            originalTop = zone.specialTopColor;
            originalMid = zone.specialMidColor;
            originalBottom = zone.specialBottomColor;
            originalSun = zone.specialSunColor;
            zone.specialTopColor = SkyTop;
            zone.specialMidColor = SkyMid;
            zone.specialBottomColor = SkyBottom;
            zone.specialSunColor = Moonlight;
        }

        private void RestoreNight()
        {
            if (!night || !nightApplied) return;
            if (night.specialTopColor == SkyTop) night.specialTopColor = originalTop;
            if (night.specialMidColor == SkyMid) night.specialMidColor = originalMid;
            if (night.specialBottomColor == SkyBottom) night.specialBottomColor = originalBottom;
            if (night.specialSunColor == Moonlight) night.specialSunColor = originalSun;
            nightApplied = false;
        }

        private void OnDisable() => RestoreNight();

        private static Mesh MakeRibbons()
        {
            const int spans = 64, row = spans + 1;
            var vertices = new Vector3[row * 4];
            var uv = new Vector2[vertices.Length];
            var tint = new Color32[vertices.Length];
            var indices = new int[spans * 12];
            for (int band = 0; band < 2; band++)
            {
                for (int i = 0; i <= spans; i++)
                {
                    float t = (float)i / spans;
                    float phase = t * 2f * Mathf.PI;
                    float sweep = (band == 0 ? -108f + 183f * t : 83f + 129f * t);
                    float angle = (sweep + 18f * Mathf.Sin(phase * 2.2f + .7f)) * Mathf.Deg2Rad;
                    float radius = 434f + 83f * Mathf.Sin(1.8f * phase + band) + 28f * Mathf.Sin(phase * 2.7f);
                    var radial = new Vector3(Mathf.Sin(angle), 0f, Mathf.Cos(angle));
                    float bottom = 40f + 32f * Mathf.Sin(phase * .83f + .6f) + 16f * Mathf.Sin(phase * 2.4f);
                    var basePoint = radial * radius + Vector3.up * (bottom + band * 17f);
                    var tip = basePoint + radial * (24f + 15f * Mathf.Sin(phase * 1.3f)) +
                        Vector3.up * (132f + 47f * Mathf.Cos(phase * 1.8f));
                    int k = band * row * 2 + i * 2;
                    vertices[k] = basePoint;
                    vertices[k + 1] = tip;
                    uv[k] = new Vector2(t, 0f);
                    uv[k + 1] = new Vector2(t, 1f);
                    byte opacity = (byte)(255f * Mathf.SmoothStep(0f, 1f, Mathf.Min(t, 1f-t)*7f));
                    var color = band == 0 ? new Color32(221,255,250,opacity) : new Color32(163,208,255,opacity);
                    tint[k] = tint[k+1] = color;
                    if (i == spans) continue;
                    int at = (band * spans + i) * 6;
                    indices[at] = k; indices[at+1] = k+1; indices[at+2] = k+2;
                    indices[at+3] = k+2; indices[at+4] = k+1; indices[at+5] = k+3;
                }
            }
            var mesh = new Mesh { name = "Auroral arcs", hideFlags = HideFlags.DontSave,
                vertices = vertices, uv = uv, colors32 = tint, triangles = indices };
            mesh.RecalculateBounds();
            mesh.UploadMeshData(true);
            return mesh;
        }

        private static void PaintColumns(Color32[] pixels, int start, int end)
        {
            Color mint = new Color32(89,220,167,255);
            Color violet = new Color32(108,110,205,255);
            for (int x = start; x < end; x++)
            {
                float u = (x+.5f)/Width;
                float broad = Mathf.PerlinNoise(9.3f * u, 2.3f);
                float fold = Mathf.PerlinNoise(39f * u, 7.5f);
                float fringe = Mathf.PerlinNoise(165f * u, 4.1f);
                float edge = .10f + .13f*broad + .032f*fold;
                float reach = .22f + .50f*fold + .18f*fringe;
                for (int y = 0; y < Height; y++)
                {
                    float v = (y+.5f)/Height - edge;
                    float fade = Mathf.SmoothStep(0f,1f,(v+.048f)/.12f) *
                        Mathf.Pow(Mathf.Clamp01(1f-Mathf.Max(v,0f)/reach),1.8f);
                    Color color = Color.Lerp(mint,violet,Mathf.Clamp01(v*2.25f + .43f*(1f-broad)));
                    color.a = fade*(.10f+.63f*broad)*(.31f+.69f*fringe);
                    pixels[y*Width+x] = color;
                }
            }
        }

        private void OnDestroy()
        {
            RestoreNight();
            if (light) Destroy(light);
            if (curtain) Destroy(curtain);
            if (ribbons) Destroy(ribbons);
        }
    }
}
