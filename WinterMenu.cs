using System.Collections.Generic;
using HarmonyLib;
using PEAKLib.UI;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using Zorro.ControllerSupport;
using static PeakWinterEvent.WinterControls;

namespace PeakWinterEvent
{
    [HarmonyPatch(typeof(MainMenuMainPage), nameof(MainMenuMainPage.Start))]
    internal static class WinterMenuHook
    {
        private static void Postfix(MainMenuMainPage __instance)
        {
            var quit = __instance.m_quitButton;
            if (!WinterPlugin.UsingModConfig && quit && !__instance.GetComponent<WinterMenu>())
                __instance.gameObject.AddComponent<WinterMenu>().Install(quit);
        }
    }

    public sealed class WinterMenu : MonoBehaviour, INavigationContainer
    {
        private WinterControls ui;
        private Button quit;
        private Button open;
        private Button presetFocus;
        private GameObject overlay;
        private GameObject returnFocus;
        private RectTransform panel;
        private Canvas titleCanvas;
        private Rect safeBounds, canvasBounds;
        private Vector2 pageSize;

        internal void Install(Button quitButton)
        {
            quit = quitButton;
            var sample = quitButton.GetComponentInChildren<TMP_Text>(true);
            ui = new WinterControls(sample ? sample.font : null);
            titleCanvas = quitButton.GetComponentInParent<Canvas>().rootCanvas;
            open = ui.MakeButton(transform, "Winter Event Settings", out var label);
            var menu = quitButton.transform;
            while (menu.parent && menu.parent != transform) menu = menu.parent;
            if (menu.parent == transform) open.transform.SetSiblingIndex(menu.GetSiblingIndex() + 1);
            label.enableAutoSizing = true;
            label.fontSizeMin = 12;
            label.fontSizeMax = 25;
            label.margin = new Vector4(8, 0, 8, 0);
            FitTitleButton();
            open.onClick.AddListener(Show);
            RefreshNavigation();
        }

        private void FitTitleButton()
        {
            if (!open || !titleCanvas) return;
            var viewport = titleCanvas.pixelRect;
            var safe = Screen.safeArea;
            var size = ((RectTransform)transform).rect.size;
            if (viewport.width <= 0 || viewport.height <= 0 || size.x <= 0 || size.y <= 0) return;
            if (safe.width <= 0 || safe.height <= 0) safe = viewport;
            if (safe == safeBounds && viewport == canvasBounds && size == pageSize) return;
            safeBounds = safe;
            canvasBounds = viewport;
            pageSize = size;
            var min = UnityEngine.Rect.PointToNormalized(viewport, safe.min);
            var max = UnityEngine.Rect.PointToNormalized(viewport, safe.max);
            var available = Vector2.Scale(max - min, size);
            var inset = Vector2.Min(new Vector2(20, 12), available * .04f);
            var rect = (RectTransform)open.transform;
            rect.anchorMin = rect.anchorMax = min;
            rect.pivot = Vector2.zero;
            rect.anchoredPosition = inset;
            float buttonHeight = Mathf.Max(39f, 24f * size.y / viewport.height);
            rect.sizeDelta = Vector2.Min(new Vector2(270, buttonHeight), available - inset * 2);
        }

        private void RefreshNavigation()
        {
            if (!quit || !open) return;
            var nav = quit.navigation;
            var belowQuit = nav.selectOnDown;
            if (nav.mode != Navigation.Mode.Explicit || !belowQuit || belowQuit == open) return;

            // PEAK rewires Quit after checking for a quicksave.
            nav.selectOnDown = open;
            quit.navigation = nav;
            open.navigation = new Navigation { mode = Navigation.Mode.Explicit, selectOnUp = quit, selectOnDown = belowQuit };
            var belowNav = belowQuit.navigation;
            if (belowNav.selectOnUp == quit)
            {
                belowNav.selectOnUp = open;
                belowQuit.navigation = belowNav;
            }
        }

        private void Show()
        {
            if (overlay != null || Peak.Network.NetworkingUtilities.EnteringRoom) return;
            returnFocus = EventSystem.current?.currentSelectedGameObject;
            open.gameObject.SetActive(false);
            overlay = Rect("Winter settings", transform).gameObject;
            Stretch((RectTransform)overlay.transform);
            var layer = overlay.AddComponent<Canvas>();
            layer.overrideSorting = true;
            layer.sortingLayerID = titleCanvas.sortingLayerID;
            layer.sortingOrder = titleCanvas.sortingOrder + 1;
            overlay.AddComponent<GraphicRaycaster>();
            overlay.AddComponent<Image>().color = new Color(0.02f, 0.06f, 0.07f, 0.90f);
            panel = Rect("Panel", overlay.transform);
            var choices = WinterSettings.Choices;
            panel.gameObject.AddComponent<Image>().color = Paper;
            var title = ui.Label(panel, "Winter Event Settings", 42, Pine);
            Row(title.rectTransform, 12, 64);
            var description = ui.Label(panel, "Applies when you host or play solo.", 24, Pine);
            Row(description.rectTransform, 75, 38);
            var presetTitle = ui.Label(panel, "Presets", 25, Pine);
            Row(presetTitle.rectTransform, 117, 39);
            var all = ui.MakeButton(panel, "All", out var allText);
            var original = ui.MakeButton(panel, "Original Winter Update", out var originalText);
            Column((RectTransform)all.transform, 161, 49, 0);
            Column((RectTransform)original.transform, 161, 49, 1);
            Column(ui.Label(panel, "Winter Update", 25, Pine).rectTransform, 226, 40, 0);
            Column(ui.Label(panel, "Expansion", 25, Pine).rectTransform, 226, 40, 1);

            var warning = ui.Label(panel, WinterSettings.AlpineWindWarning, 20, new Color32(117, 40, 43, 255));
            warning.name = "Alpine storm warning";
            warning.gameObject.SetActive(false);
            var labels = new TMP_Text[choices.Length];
            var left = new List<Button> { all };
            var right = new List<Button> { original };
            for (int i = 0; i < choices.Length; i++)
            {
                int index = i;
                bool restored = (choices[i].Flag & WinterFeatures.OriginalWinterUpdate) != 0;
                var column = restored ? left : right;
                var button = ui.MakeButton(panel, choices[i].Label, out var label);
                labels[i] = label;
                label.enableAutoSizing = true;
                label.fontSizeMin = 19;
                label.fontSizeMax = 25;
                Column((RectTransform)button.transform, 273 + (column.Count - 1) * 52, 46, restored ? 0 : 1);
                column.Add(button);
                if (choices[i].Flag == WinterFeatures.AlpineWind)
                    button.gameObject.AddComponent<WinterWarningHover>().Message = warning.gameObject;
                button.onClick.AddListener(() => { WinterSettings.Toggle(index); refreshLabels(); });
            }
            float doneTop = 281 + (Mathf.Max(left.Count, right.Count) - 1) * 52;
            Row(warning.rectTransform, doneTop, 32);
            doneTop += 34;
            panel.sizeDelta = new Vector2(838, doneTop + 73);
            var done = ui.MakeButton(panel, "Done", out _);
            Row((RectTransform)done.transform, doneTop, 48);
            done.onClick.AddListener(Close);
            all.onClick.AddListener(() => { WinterSettings.ApplyPreset(WinterFeatures.All); refreshLabels(); });
            original.onClick.AddListener(() => { WinterSettings.ApplyPreset(WinterFeatures.OriginalWinterUpdate); refreshLabels(); });
            void refreshLabels()
            {
                for (int i = 0; i < labels.Length; i++)
                    labels[i].text = choices[i].Label + (WinterSettings.Enabled(i) ? "   [ON]" : "   [OFF]");
                var flags = WinterSettings.Preferences();
                allText.text = flags == WinterFeatures.All ? "All   [Active]" : "All";
                originalText.text = flags == WinterFeatures.OriginalWinterUpdate ? "Original Winter Update   [Active]" : "Original Winter Update";
                presetTitle.text = flags == WinterFeatures.All || flags == WinterFeatures.OriginalWinterUpdate ? "Presets" : "Presets   [Custom]";
            }
            refreshLabels();
            LinkColumn(left, right, done, true);
            LinkColumn(right, left, done, false);
            done.navigation = new Navigation { mode = Navigation.Mode.Explicit, selectOnUp = left[left.Count - 1], selectOnDown = all };
            Fit();
            presetFocus = WinterSettings.Preferences() == WinterFeatures.OriginalWinterUpdate ? original : all;
            EventSystem.current?.SetSelectedGameObject(presetFocus.gameObject);
        }

        private static void LinkColumn(List<Button> column, List<Button> other, Button done, bool left)
        {
            for (int i = 0; i < column.Count; i++)
            {
                var across = other[Mathf.Min(i, other.Count - 1)];
                column[i].navigation = new Navigation { mode = Navigation.Mode.Explicit,
                    selectOnUp = i == 0 ? done : column[i - 1],
                    selectOnDown = i + 1 == column.Count ? done : column[i + 1],
                    selectOnLeft = left ? null : across, selectOnRight = left ? across : null };
            }
        }

        private void Fit()
        {
            var available = ((RectTransform)overlay.transform).rect.size;
            float scale = Mathf.Clamp(Mathf.Min((available.x - 16) / panel.sizeDelta.x,
                (available.y - 16) / panel.sizeDelta.y), 0.1f, 1f);
            panel.localScale = Vector3.one * scale;
        }

        private void Update()
        {
            FitTitleButton();
            RefreshNavigation();
            if (!overlay) return;
            Fit();
            if (Keyboard.current?.escapeKey.wasPressedThisFrame == true || Gamepad.current?.buttonEast.wasPressedThisFrame == true)
                Close();
            else INavigationContainer.PushActive(this);
        }

        int INavigationContainer.GetContainerPriority() => 1;
        GameObject INavigationContainer.GetDefaultSelection() => overlay ? presetFocus.gameObject : open.gameObject;
        bool INavigationContainer.IsValidSelection(GameObject selection) =>
            selection && selection.transform.IsChildOf(overlay ? overlay.transform : transform);

        private void Close()
        {
            if (overlay == null) return;
            overlay.SetActive(false);
            Destroy(overlay);
            overlay = null;
            if (open) open.gameObject.SetActive(true);
            if (isActiveAndEnabled && open) EventSystem.current?.SetSelectedGameObject(returnFocus ? returnFocus : open.gameObject);
        }

        private void OnDisable() => Close();

        private static void Row(RectTransform rect, float top, float height)
        {
            rect.anchorMin = new Vector2(0, 1);
            rect.anchorMax = Vector2.one;
            rect.offsetMin = new Vector2(28, -top - height);
            rect.offsetMax = new Vector2(-28, -top);
        }

        private static void Column(RectTransform rect, float top, float height, int column)
        {
            rect.anchorMin = new Vector2(column * .5f, 1);
            rect.anchorMax = new Vector2((column + 1) * .5f, 1);
            rect.offsetMin = new Vector2(column == 0 ? 28 : 7, -top - height);
            rect.offsetMax = new Vector2(column == 0 ? -7 : -28, -top);
        }
    }

    internal sealed class WinterWarningHover : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        internal GameObject Message;

        public void OnPointerEnter(PointerEventData data) => Message.SetActive(true);
        public void OnPointerExit(PointerEventData data) => Message.SetActive(false);
    }

    internal sealed class WinterControls
    {
        internal static readonly Color Pine = new Color32(30, 62, 63, 255);
        internal static readonly Color Paper = new Color32(246, 240, 216, 255);
        private readonly TMP_FontAsset font;

        internal WinterControls(TMP_FontAsset font) { this.font = font; }

        internal static RectTransform Rect(string name, Transform parent)
        {
            var rect = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
            rect.SetParent(parent, false);
            return rect;
        }

        internal static void Stretch(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
        }

        internal TextMeshProUGUI Label(Transform parent, string text, int size, Color color)
        {
            var label = MenuAPI.CreateText(text, "Label").TextMesh;
            label.transform.SetParent(parent, false);
            if (font) label.font = font;
            label.fontSize = size;
            label.color = color;
            label.alignment = TextAlignmentOptions.Center;
            label.raycastTarget = false;
            return label;
        }

        internal Button MakeButton(Transform parent, string text, out TextMeshProUGUI label)
        {
            var control = MenuAPI.CreateButton(text);
            control.transform.SetParent(parent, false);
            var button = control.Button;
            button.image.color = Color.white;
            var colors = button.colors;
            colors.normalColor = Pine;
            colors.highlightedColor = colors.selectedColor = new Color32(60, 103, 100, 255);
            colors.pressedColor = new Color32(107, 63, 52, 255);
            button.colors = colors;
            label = control.Text.TextMesh;
            if (font) label.font = font;
            label.fontStyle = FontStyles.Normal;
            label.enableAutoSizing = false;
            label.fontSize = 25;
            label.color = Paper;
            label.raycastTarget = false;
            return button;
        }
    }
}
