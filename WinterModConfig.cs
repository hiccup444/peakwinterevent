using System;
using System.Collections.Generic;
using System.Reflection;
using BepInEx.Bootstrap;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace PeakWinterEvent
{
    internal sealed class WinterModConfig : IDisposable
    {
        internal const string PluginId = "com.github.PEAKModding.PEAKLib.ModConfig";
        private const string All = "All";
        private const string Original = "Original Winter Update";
        private const string Custom = "Custom";
        private readonly ConfigEntry<string> preset;
        private bool updating;

        internal static WinterModConfig TryAttach(ConfigFile config, ManualLogSource log)
        {
            if (!Chainloader.PluginInfos.TryGetValue(PluginId, out var manager) ||
                !manager.Instance || !manager.Instance.isActiveAndEnabled) return null;

            // ModConfig 1.8.2 needs newer PEAKLib DLLs than its manifest lists.
            foreach (var reference in manager.Instance.GetType().Assembly.GetReferencedAssemblies())
            {
                if (reference.Name != "com.github.PEAKModding.PEAKLib.UI" &&
                    reference.Name != "com.github.PEAKModding.PEAKLib.Core") continue;
                if (Chainloader.PluginInfos.TryGetValue(reference.Name, out var library) && library.Instance &&
                    library.Instance.GetType().Assembly.GetName().Version >= reference.Version) continue;
                log.LogWarning($"ModConfig was built with {reference.Name} {reference.Version}. " +
                    "Update PEAKLib Core and UI to use Mod Settings. The winter settings button is available.");
                return null;
            }
            return new WinterModConfig(config);
        }

        internal WinterModConfig(ConfigFile config)
        {
            preset = config.Bind("Presets", "Preset", All, new ConfigDescription(
                "Choose a starting point for your next lobby or solo run. Custom keeps your current Hosting switches.",
                new AcceptableValueList<string>(All, Original, Custom)));
            // The title menu can change these too.
            preset.Value = CurrentPreset();
            config.SettingChanged += OnSettingChanged;
        }

        private static string CurrentPreset() => WinterSettings.Preferences() switch
        {
            WinterFeatures.All => All,
            WinterFeatures.OriginalWinterUpdate => Original,
            _ => Custom
        };

        private void OnSettingChanged(object sender, SettingChangedEventArgs change)
        {
            if (updating) return;
            updating = true;
            try
            {
                if (change.ChangedSetting == preset)
                {
                    if (preset.Value == All) WinterSettings.ApplyPreset(WinterFeatures.All);
                    else if (preset.Value == Original) WinterSettings.ApplyPreset(WinterFeatures.OriginalWinterUpdate);
                }
                else if (change.ChangedSetting.Definition.Section == "Hosting")
                    preset.Value = CurrentPreset();
            }
            finally { updating = false; }
        }

        public void Dispose() => preset.ConfigFile.SettingChanged -= OnSettingChanged;

        [HarmonyPatch]
        private static class StormWarning
        {
            private static Type MenuType() => Chainloader.PluginInfos[PluginId].Instance.GetType().Assembly
                .GetType("PEAKLib.ModConfig.Components.ModSettingsMenu");

            private static MethodBase TargetMethod() => AccessTools.Method(MenuType(), "ShowSettings");

            private static bool Prepare() => WinterPlugin.UsingModConfig && MenuType() != null && TargetMethod() != null &&
                AccessTools.Field(MenuType(), "selectedMod") != null && AccessTools.Field(MenuType(), "m_spawnedCells") != null;

            private static void Postfix(string ___selectedMod, List<SettingsUICell> ___m_spawnedCells)
            {
                if (___selectedMod != Chainloader.PluginInfos[WinterPlugin.Id].Metadata.Name) return;
                foreach (var cell in ___m_spawnedCells)
                {
                    if (!cell || !cell.m_text || cell.m_text.text != WinterSettings.AlpineWindLabel) continue;
                    var bubble = WinterControls.Rect("Alpine storm warning", cell.transform);
                    bubble.anchorMin = bubble.anchorMax = new Vector2(.5f, 1f);
                    bubble.pivot = new Vector2(.5f, 0f);
                    bubble.anchoredPosition = new Vector2(0f, 4f);
                    bubble.sizeDelta = new Vector2(620f, 42f);
                    bubble.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
                    var backing = bubble.gameObject.AddComponent<Image>();
                    backing.color = new Color32(101, 35, 40, 255);
                    backing.raycastTarget = false;
                    var ui = new WinterControls(cell.m_text.font);
                    var warning = ui.Label(bubble, WinterSettings.AlpineWindWarning, 20, WinterControls.Paper);
                    WinterControls.Stretch(warning.rectTransform);
                    bubble.gameObject.SetActive(false);
                    cell.gameObject.AddComponent<WinterWarningHover>().Message = bubble.gameObject;
                    break;
                }
            }
        }
    }
}
