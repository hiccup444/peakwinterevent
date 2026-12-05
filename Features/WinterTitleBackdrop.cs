using System;
using System.IO;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace PeakWinterEvent
{
    [HarmonyPatch(typeof(MainMenuPageHandler), nameof(MainMenuPageHandler.Awake))]
    internal static class WinterTitleHook
    {
        private static void Postfix(MainMenuPageHandler __instance)
        {
            if (__instance.gameObject.scene.name != "Title") return;
            var canvas = (__instance.GetComponentInParent<Canvas>() ?? __instance.GetComponentInChildren<Canvas>(true))?.rootCanvas;
            if (canvas && !canvas.GetComponent<WinterTitleBackdrop>())
                canvas.gameObject.AddComponent<WinterTitleBackdrop>();
        }
    }

    internal sealed class WinterTitleBackdrop : MonoBehaviour
    {
        private static readonly int Airport = Array.FindIndex(WinterSettings.Choices,
            item => item.Flag == WinterFeatures.ChristmasAirport);
        private static readonly int Reskins = Array.FindIndex(WinterSettings.Choices,
            item => item.Flag == WinterFeatures.WinterReskins);
        private GameObject scenery;
        private WinterPanorama image;
        private bool guestFailed;
        private Texture2D panorama;
        private Camera beachCamera;
        private int beachMask, titleMask;
        private Image vignette;
        private Color beachTint;
        private static readonly Color WinterTint = OmittedGameData.WinterTitle.VignetteColor;
        private bool shown, failed;

        private void OnEnable() => Refresh();
        private void Update() => Refresh();

        private void Refresh()
        {
            bool wanted = WinterSettings.Enabled(Airport);
            if (failed) return;
            if (wanted && !scenery)
            {
                if (!WinterAssets.Ready) return;
                try { Build(); }
                catch (Exception error)
                {
                    failed = true;
                    if (scenery) scenery.SetActive(false);
                    WinterPlugin.Log.LogWarning("Couldn't display the winter title scenery: " + error.Message);
                    return;
                }
            }
            if (wanted && !guestFailed)
            {
                try { image.Guest.Show(WinterSettings.Enabled(Reskins), image.uvRect); }
                catch (Exception error)
                {
                    guestFailed = true;
                    WinterPlugin.Log.LogWarning("Couldn't display the Scoutmaster in the pool: " + error.Message);
                }
            }
            if (wanted == shown) return;
            scenery.SetActive(wanted);
            if (wanted) HideBeach();
            else RestoreBeach();
            shown = wanted;
        }

        private void Build()
        {
            bool packed = SystemInfo.maxTextureSize >= 5120 && SystemInfo.SupportsTextureFormat(TextureFormat.BC7);
            using var stream = typeof(WinterTitleBackdrop).Assembly.GetManifestResourceStream(
                packed ? "PeakWinterEvent.WinterTitleBC7" : "PeakWinterEvent.WinterTitleJPEG");
            if (stream == null) throw new InvalidDataException("Missing winter title panorama.");
            using var reader = new BinaryReader(stream);
            var bytes = reader.ReadBytes((int)stream.Length);
            if (packed)
            {
                panorama = new Texture2D(5120, 1440, TextureFormat.BC7, false);
                panorama.LoadRawTextureData(bytes);
                panorama.Apply(false, true);
            }
            else
            {
                panorama = new Texture2D(2, 2, TextureFormat.RGB24, false);
                if (!ImageConversion.LoadImage(panorama, bytes, true))
                    throw new InvalidDataException("Unreadable winter title panorama.");
            }
            panorama.name = "Winter title panorama";
            panorama.wrapMode = TextureWrapMode.Clamp;
            panorama.filterMode = FilterMode.Bilinear;

            scenery = new GameObject("Winter title scenery", typeof(RectTransform), typeof(Canvas));
            scenery.layer = gameObject.layer;
            var rect = (RectTransform)scenery.transform;
            rect.SetParent(transform, false);
            rect.SetAsFirstSibling();
            Stretch(rect);
            image = scenery.AddComponent<WinterPanorama>();
            image.texture = panorama;
            image.raycastTarget = false;
            image.maskable = false;

            image.Guest = WinterTitleGuest.AddTo(image);
            var snow = new GameObject("Title snowfall", typeof(RectTransform));
            snow.layer = scenery.layer;
            snow.transform.SetParent(rect, false);
            Stretch((RectTransform)snow.transform);
            var flakes = snow.AddComponent<WinterTitleSnow>();
            flakes.raycastTarget = false;
            flakes.maskable = false;
            flakes.texture = WinterAssets.Load<Texture2D>("snow.flake-texture");
        }

        private static void Stretch(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
        }

        private void HideBeach()
        {
            var frame = transform.Find("Vignette ") ?? transform.Find("Vignette");
            if (frame && frame.TryGetComponent(out vignette))
            {
                beachTint = vignette.color;
                vignette.color = WinterTint;
            }
            // The stock beach has transparent smoke and flares with late render queues.
            foreach (var root in gameObject.scene.GetRootGameObjects())
            {
                if (root.name != "MainCamera" || !root.TryGetComponent<Camera>(out var camera)) continue;
                beachCamera = camera;
                beachMask = camera.cullingMask;
                titleMask = beachMask & (1 << gameObject.layer);
                camera.cullingMask = titleMask;
                break;
            }
        }

        private void RestoreBeach()
        {
            if (beachCamera && beachCamera.cullingMask == titleMask) beachCamera.cullingMask = beachMask;
            beachCamera = null;
            if (vignette && vignette.color == WinterTint) vignette.color = beachTint;
            vignette = null;
        }

        private void OnDisable()
        {
            RestoreBeach();
            if (scenery) scenery.SetActive(false);
            shown = false;
        }

        private void OnDestroy()
        {
            if (scenery) Destroy(scenery);
            if (panorama) Destroy(panorama);
        }
    }

    internal sealed class WinterPanorama : RawImage
    {
        internal WinterTitleGuest Guest;

        protected override void OnEnable()
        {
            base.OnEnable();
            Fit();
        }

        protected override void OnRectTransformDimensionsChange()
        {
            base.OnRectTransformDimensionsChange();
            Fit();
        }

        private void Fit()
        {
            var size = rectTransform.rect.size;
            if (size.x <= 0 || size.y <= 0) return;
            // The old camera kept vertical FOV fixed. Extra-wide displays use the full panorama.
            float fraction = size.x / size.y * (1440f / 5120f);
            float width = Mathf.Min(1, fraction);
            float height = Mathf.Min(1, 1 / fraction);
            uvRect = new Rect((1 - width) / 2, (1 - height) / 2, width, height);
            if (Guest) Guest.Fit(uvRect);
        }
    }
}
