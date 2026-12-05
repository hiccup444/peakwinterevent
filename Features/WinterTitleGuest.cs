using System.IO;
using UnityEngine;
using UnityEngine.UI;

namespace PeakWinterEvent
{
    internal sealed class WinterTitleGuest : RawImage
    {
        // Coordinates in the UI-free 5120 x 1440 title camera render, measured from the top left.
        private const int Left = 2490, Top = 917;
        private Texture2D scout;

        internal static WinterTitleGuest AddTo(WinterPanorama backdrop)
        {
            var node = new GameObject("Scoutmaster in the pool", typeof(RectTransform));
            node.layer = backdrop.gameObject.layer;
            node.SetActive(false);
            node.transform.SetParent(backdrop.transform, false);
            var guest = node.AddComponent<WinterTitleGuest>();
            guest.raycastTarget = false;
            guest.maskable = false;
            return guest;
        }

        internal void Show(bool wanted, Rect view)
        {
            if (wanted && !scout)
            {
                using var stream = typeof(WinterTitleGuest).Assembly.GetManifestResourceStream("PeakWinterEvent.WinterTitleScoutmaster");
                if (stream == null) throw new InvalidDataException("Missing Scoutmaster pool artwork.");
                using var reader = new BinaryReader(stream);
                scout = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                if (!ImageConversion.LoadImage(scout, reader.ReadBytes((int)stream.Length), true))
                    throw new InvalidDataException("Unreadable Scoutmaster pool artwork.");
                scout.name = "Scoutmaster at the winter springs";
                scout.wrapMode = TextureWrapMode.Clamp;
                texture = scout;
                Fit(view);
            }
            if (gameObject.activeSelf != wanted) gameObject.SetActive(wanted);
        }

        internal void Fit(Rect view)
        {
            if (!scout || view.width <= 0 || view.height <= 0) return;
            var bottomLeft = new Vector2(Left / 5120f, 1 - (Top + scout.height) / 1440f);
            var topRight = new Vector2((Left + scout.width) / 5120f, 1 - Top / 1440f);
            // UVs can lie outside the cropped view on narrow screens.
            rectTransform.anchorMin = new Vector2((bottomLeft.x - view.x) / view.width, (bottomLeft.y - view.y) / view.height);
            rectTransform.anchorMax = new Vector2((topRight.x - view.x) / view.width, (topRight.y - view.y) / view.height);
            rectTransform.offsetMin = rectTransform.offsetMax = Vector2.zero;
        }

        protected override void OnDestroy()
        {
            if (scout) Destroy(scout);
            base.OnDestroy();
        }
    }
}
