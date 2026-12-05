using UnityEngine;

namespace PeakWinterEvent
{
    internal sealed class WinterMeshLifetime : MonoBehaviour
    {
        internal Renderer source;
        private Renderer ownRenderer;

        private void LateUpdate()
        {
            if (!source) return;
            if (!ownRenderer) ownRenderer = GetComponent<Renderer>();
            ownRenderer.enabled = source.enabled && source.gameObject.activeInHierarchy;
            ownRenderer.forceRenderingOff = source.forceRenderingOff;
            gameObject.layer = source.gameObject.layer;
        }
    }
}
