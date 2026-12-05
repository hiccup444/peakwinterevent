using UnityEngine;

namespace PeakWinterEvent
{
    internal sealed class WinterMeshLifetime : MonoBehaviour
    {
        private Renderer source, attachment;
        private GameObject body, part;
        private bool onBody;

        internal void Bind(Renderer source, Renderer attachment, bool onBody)
        {
            this.source = source;
            this.attachment = attachment;
            this.onBody = onBody;
            body = source.gameObject;
            part = attachment.gameObject;
        }

        private void LateUpdate()
        {
            if (!source) return;
            bool visible = source.enabled && (onBody || body.activeInHierarchy);
            if (attachment.enabled != visible) attachment.enabled = visible;
            bool hidden = source.forceRenderingOff;
            if (attachment.forceRenderingOff != hidden) attachment.forceRenderingOff = hidden;
            int layer = body.layer;
            if (part.layer != layer) part.layer = layer;
        }
    }
}
