using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace PeakWinterEvent
{
    internal static class SnowSky
    {
        private static readonly int top = Shader.PropertyToID("SkyTopColor");
        private static readonly int mid = Shader.PropertyToID("SkyMidColor");
        private static readonly int bottom = Shader.PropertyToID("SkyBottomColor");
        private static readonly int fogDistance = Shader.PropertyToID("MAXFOG");
        private static readonly int weather = Shader.PropertyToID("_WeatherBlend");
        private static readonly int cloudClip = Shader.PropertyToID("_CloudClip");
        private static Scene scene;
        private static Camera painted;
        private static Material clouds;
        private static Color nativeTop, nativeMid, nativeBottom;
        private static float nativeFog, nativeClip, blend;
        private static bool listening;

        internal static void SetExposure(Scene current, bool exposed)
        {
            scene = current;
            blend = Mathf.MoveTowards(blend, exposed ? 1f : 0f, Time.deltaTime * .7f);
            if (blend <= 0f) { if (listening) Reset(); return; }
            if (listening) return;
            RenderPipelineManager.beginCameraRendering += BeforeView;
            RenderPipelineManager.endCameraRendering += AfterView;
            listening = true;
        }

        private static void BeforeView(ScriptableRenderContext context, Camera camera)
        {
            if (painted || camera.cameraType != CameraType.Game || !camera.CompareTag("MainCamera") ||
                scene != SceneManager.GetActiveScene()) return;
            var day = DayNightManager.instance;
            if (!day) return;
            float storm = Mathf.Max(day.rainstormWindFactor, day.snowstormWindFactor);
            float amount = blend * (1f - Mathf.Clamp01(Mathf.Max(storm, Mathf.Max(day.specialDaySkyBlend, Shader.GetGlobalFloat(weather)))));
            if (amount <= 0f) return;

            painted = camera;
            nativeTop = Shader.GetGlobalColor(top);
            nativeMid = Shader.GetGlobalColor(mid);
            nativeBottom = Shader.GetGlobalColor(bottom);
            nativeFog = Shader.GetGlobalFloat(fogDistance);
            Shader.SetGlobalColor(top, Overcast(nativeTop, amount * .73f));
            Shader.SetGlobalColor(mid, Overcast(nativeMid, amount * .65f));
            Shader.SetGlobalColor(bottom, Overcast(nativeBottom, amount * .52f));
            Shader.SetGlobalFloat(fogDistance, nativeFog * (1f - .19f * amount));
            var sky = RenderSettings.skybox;
            if (sky && sky.HasProperty(cloudClip))
            {
                clouds = sky;
                nativeClip = clouds.GetFloat(cloudClip);
                clouds.SetFloat(cloudClip, Mathf.Lerp(nativeClip, Mathf.Min(nativeClip, .32f), amount));
            }
        }

        private static Color Overcast(Color color, float amount)
        {
            float light = color.grayscale;
            return Color.Lerp(color, new Color(light * .81f, light * .90f, light, color.a), amount);
        }

        private static void AfterView(ScriptableRenderContext context, Camera camera)
        {
            if (painted == camera) Restore();
        }

        private static void Restore()
        {
            Shader.SetGlobalColor(top, nativeTop);
            Shader.SetGlobalColor(mid, nativeMid);
            Shader.SetGlobalColor(bottom, nativeBottom);
            Shader.SetGlobalFloat(fogDistance, nativeFog);
            if (clouds) clouds.SetFloat(cloudClip, nativeClip);
            clouds = null;
            painted = null;
        }

        internal static void Reset()
        {
            if (listening)
            {
                RenderPipelineManager.beginCameraRendering -= BeforeView;
                RenderPipelineManager.endCameraRendering -= AfterView;
                listening = false;
            }
            if (painted) Restore();
            blend = 0;
            scene = default;
        }
    }
}
