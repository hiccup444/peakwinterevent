using UnityEngine;

namespace PeakWinterEvent
{
    internal sealed class SnowVolcanoCap : MonoBehaviour
    {
        private MeshRenderer mountain;
        private MeshRenderer coating;
        private bool trackEnabled;

        internal static SnowVolcanoCap Create(Transform model)
        {
            if (!model.TryGetComponent<MeshRenderer>(out var source)) return null;
            var mesh = WinterAssets.Load<Mesh>("snow.cap-mesh");
            var material = SnowSurfaces.TerrainMaterial("cap-material");
            if (!mesh || !material) return null;

            var obj = new GameObject("Winter Event distant snow cap", typeof(MeshFilter), typeof(MeshRenderer));
            obj.layer = model.gameObject.layer;
            // The original cap is a sibling of the far mountain mesh under VolcanoModel.
            obj.transform.SetParent(model.parent, false);
            obj.transform.localRotation = OmittedGameData.VolcanoCap.LocalRotation;
            obj.transform.localScale = OmittedGameData.VolcanoCap.LocalScale;
            obj.GetComponent<MeshFilter>().sharedMesh = mesh;
            var cap = obj.AddComponent<SnowVolcanoCap>();
            cap.mountain = source;
            cap.trackEnabled = source.enabled;
            cap.coating = obj.GetComponent<MeshRenderer>();
            cap.coating.sharedMaterial = material;
            cap.Sync();
            return cap;
        }

        internal void Sync()
        {
            if (!mountain || !coating) return;
            // The native renderer is disabled when its mesh is split into baked renderers.
            bool visible = mountain.gameObject.activeInHierarchy && (!trackEnabled || mountain.enabled);
            if (coating.enabled != visible) coating.enabled = visible;
            if (coating.forceRenderingOff != mountain.forceRenderingOff) coating.forceRenderingOff = mountain.forceRenderingOff;
        }

        internal void Release()
        {
            gameObject.SetActive(false);
            Destroy(gameObject);
        }
    }
}
