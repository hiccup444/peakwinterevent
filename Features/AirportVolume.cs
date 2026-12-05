using System.Runtime.Serialization;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace PeakWinterEvent
{
    internal sealed class AirportVolume : MonoBehaviour
    {
        private static readonly int mapId = Shader.PropertyToID("_LightMap");
        private static readonly Globals december = new Globals("brightness", "ambienceStrength", "ambienceMin", "raySpacing", "gridRes", "gridOffset");
        private static readonly Globals current = new Globals("_Brightness", "_AmbienceStrength", "_AmbienceMin", "_RaySpacing", "_GridRes", "_GridOffset");
        private Texture3D bake;
        private Values decemberValues, currentValues, previousDecember, previousCurrent;
        private Texture previousMap;
        private Camera renderCamera;

        internal void Configure(AirportVolumeData data, Texture3D texture)
        {
            bake = texture;
            decemberValues = new Values
            {
                brightness = data.brightness, ambience = data.ambience, minimum = data.minimum,
                spacing = data.spacing, grid = data.grid, offset = data.center
            };
            currentValues = decemberValues;
            // December shaders use the volume center. Current shaders use the first texel.
            currentValues.offset = data.center - (data.grid - Vector3.one) * (.5f * data.spacing);
        }

        private void OnEnable()
        {
            RenderPipelineManager.beginCameraRendering += BeginCamera;
            RenderPipelineManager.endCameraRendering += EndCamera;
        }

        private void OnDisable()
        {
            RenderPipelineManager.beginCameraRendering -= BeginCamera;
            RenderPipelineManager.endCameraRendering -= EndCamera;
            if (renderCamera) Restore();
        }

        private void BeginCamera(ScriptableRenderContext context, Camera camera)
        {
            if (renderCamera || SceneManager.GetActiveScene() != gameObject.scene) return;
            renderCamera = camera;
            previousMap = Shader.GetGlobalTexture(mapId);
            previousDecember = december.Read();
            previousCurrent = current.Read();
            Shader.SetGlobalTexture(mapId, bake);
            december.Set(decemberValues);
            current.Set(currentValues);
        }

        private void EndCamera(ScriptableRenderContext context, Camera camera)
        {
            if (renderCamera == camera) Restore();
        }

        private void Restore()
        {
            renderCamera = null;
            Shader.SetGlobalTexture(mapId, previousMap);
            december.Set(previousDecember);
            current.Set(previousCurrent);
        }

        private struct Values
        {
            public float brightness, ambience, minimum, spacing;
            public Vector4 grid, offset;
        }

        private sealed class Globals
        {
            private readonly int brightness, ambience, minimum, spacing, grid, offset;

            public Globals(string brightness, string ambience, string minimum, string spacing, string grid, string offset)
            {
                this.brightness = Shader.PropertyToID(brightness);
                this.ambience = Shader.PropertyToID(ambience);
                this.minimum = Shader.PropertyToID(minimum);
                this.spacing = Shader.PropertyToID(spacing);
                this.grid = Shader.PropertyToID(grid);
                this.offset = Shader.PropertyToID(offset);
            }

            public Values Read() => new Values
            {
                brightness = Shader.GetGlobalFloat(brightness), ambience = Shader.GetGlobalFloat(ambience),
                minimum = Shader.GetGlobalFloat(minimum), spacing = Shader.GetGlobalFloat(spacing),
                grid = Shader.GetGlobalVector(grid), offset = Shader.GetGlobalVector(offset)
            };

            public void Set(Values values)
            {
                Shader.SetGlobalFloat(brightness, values.brightness);
                Shader.SetGlobalFloat(ambience, values.ambience);
                Shader.SetGlobalFloat(minimum, values.minimum);
                Shader.SetGlobalFloat(spacing, values.spacing);
                Shader.SetGlobalVector(grid, values.grid);
                Shader.SetGlobalVector(offset, values.offset);
            }
        }
    }

#pragma warning disable CS0649
    [DataContract]
    internal sealed class AirportVolumeData
    {
        [DataMember] public string key;
        [DataMember] public float brightness, ambience, minimum, spacing;
        [DataMember] public Vector3 grid, center;
    }

    [DataContract]
    internal sealed class AirportPointLight
    {
        [DataMember] public string name;
        [DataMember] public int mode;
        [DataMember] public Vector3 position, scale;
        [DataMember] public Quaternion rotation;
        [DataMember] public Color color;
        [DataMember] public float intensity, radius, falloff, coneFalloff, coneSize;

        internal void AddTo(Transform parent)
        {
            var point = new GameObject(name);
            point.transform.SetParent(parent, false);
            point.transform.SetLocalPositionAndRotation(position, rotation);
            point.transform.localScale = scale;
            var light = point.AddComponent<BakedVolumeLight>();
            light.mode = (BakedVolumeLight.LightModes)mode;
            light.color = color;
            light.intensity = intensity;
            light.radius = radius;
            light.falloff = falloff;
            light.coneFalloff = coneFalloff;
            light.coneSize = coneSize;
        }
    }
#pragma warning restore CS0649
}

