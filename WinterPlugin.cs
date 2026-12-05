using System;
using BepInEx;
using BepInEx.Logging;
using ExitGames.Client.Photon;
using HarmonyLib;
using Peak.Network;
using PEAKLib.Core;
using PEAKLib.Items;
using Photon.Pun;
using Photon.Realtime;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace PeakWinterEvent
{
    [BepInPlugin(Id, "PEAK Winter Event", Version)]
    [BepInDependency(CorePlugin.Id, "1.7.2")]
    [BepInDependency(ItemsPlugin.Id, "1.6.2")]
    [BepInDependency(PEAKLib.UI.UIPlugin.Id, "1.7.2")]
    [BepInDependency(WinterModConfig.PluginId, BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency(VacationPlannerCompat.PluginId, BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency(FinalAscentCompat.PluginId, BepInDependency.DependencyFlags.SoftDependency)]
    public sealed class WinterPlugin : BaseUnityPlugin
    {
        internal const string Id = "hiccup.peak.winterevent";
        internal const string Version = "1.0.0";
        internal static ManualLogSource Log;
        internal static ModDefinition ContentOwner { get; private set; }
        private static WinterPlugin instance;
        private WinterModConfig modConfig;
        internal static bool UsingModConfig => instance && instance.modConfig != null;
        private Harmony harmony;
        private Room room;
        private RoomFeatures session;
        private WinterFeatures offlineFlags;
        private bool offlineSnapshot;
        private int renderedScene = -1;
        private WinterFeatures renderedFlags;
        private bool loggedFallback;
        private float nextPoll;
        private bool applied;
        private static readonly Action[] ticks = {
            WinterBiomes.Tick, WinterDecor.Tick, CampfireLights.Tick, WinterPiles.Tick, WinterSnowmen.Tick, CapybaraSprings.Tick,
            WrappedScouts.Tick, MistletoeItem.Tick, SnowGlobe.Tick, ExpandedAlpineWind.Tick, SnowTracks.Tick, HolidayVoid.Tick, WinterTreeOffering.Tick
        };
        private readonly float[] retryAt = new float[ticks.Length];
        private WinterVersionNotice versionNotice;
        private float nextVersionCheck;

        private void Awake()
        {
            instance = this;
            Log = Logger;
            ContentOwner = ModDefinition.GetOrCreate(Info);
            WinterAssets.LoadBundles(this);
            WinterSettings.Bind(Config);
            modConfig = WinterModConfig.TryAttach(Config, Logger);
            harmony = new Harmony(Id);
            harmony.PatchAll(typeof(WinterPlugin).Assembly);
            VacationPlannerCompat.Apply(harmony);
            FinalAscentCompat.Attach();
            Logger.LogInfo(UsingModConfig ? "Winter event enabled. Host preferences are in Settings > Mod Settings." :
                "Winter event enabled. Host preferences are in Winter Event Settings on the title screen.");
        }

        private void Update()
        {
            var now = Time.realtimeSinceStartup;
            if (now >= nextPoll)
            {
                nextPoll = now + .25f;
                try { Poll(now); }
                catch (Exception ex)
                {
                    nextPoll = now + 5f;
                    Logger.LogError(ex);
                }
            }
            if (!applied) return;
            for (int i = 0; i < ticks.Length; i++)
            {
                if (now < retryAt[i]) continue;
                try { ticks[i](); }
                catch (Exception ex)
                {
                    retryAt[i] = now + 5f;
                    Logger.LogError(ex);
                }
            }
        }

        private void Poll(float now)
        {
            if (WinterAssets.CanApply)
            {
                WrappingPaperItem.Register();
                WinterLuggageItems.Register();
            }
            Room current = PhotonNetwork.CurrentRoom;
            if (!ReferenceEquals(current, room))
            {
                if (room != null) ClearSession();
                room = current;
                if (room != null)
                {
                    if (session == null) session = new RoomFeatures(now);
                    PhotonNetwork.LocalPlayer.SetCustomProperties(new Hashtable { [WinterSettings.PlayerVersionKey] = Version });
                }
            }
            var scene = SceneManager.GetActiveScene();
            if (!scene.IsValid() || !scene.isLoaded) return;
            string sceneName = scene.name;
            if (sceneName == "Title" || sceneName == "MainMenu" || sceneName == "Pretitle")
            {
                if (applied) ClearVisuals();
                if (room == null) { offlineSnapshot = false; session = null; loggedFallback = false; }
                ClearVersionNotice();
                return;
            }
            WinterFeatures flags;
            if (PhotonNetwork.OfflineMode)
            {
                if (!offlineSnapshot)
                {
                    offlineFlags = WinterSettings.Preferences();
                    offlineSnapshot = true;
                }
                flags = offlineFlags;
            }
            else
            {
                if (session == null) session = new RoomFeatures(now);
                var properties = room?.CustomProperties;
                if (!session.Resolve(properties, now, out bool fallback)) return;
                flags = session.Active;
                if (fallback && !loggedFallback)
                {
                    Log.LogWarning("Host winter settings unavailable. Using the All preset until settings arrive.");
                    loggedFallback = true;
                }
            }
            if (sceneName == "Airport" && room != null && !PhotonNetwork.OfflineMode)
            {
                if (now >= nextVersionCheck)
                {
                    nextVersionCheck = now + 2f;
                    CheckVersions();
                }
            }
            else ClearVersionNotice();
            if (!WinterAssets.CanApply || (renderedScene == scene.handle && applied && renderedFlags == flags)) return;
            try { ApplyVisuals(scene, flags); }
            catch { ClearVisuals(); throw; }
        }

        private void ApplyVisuals(Scene scene, WinterFeatures flags)
        {
            bool customItems = (flags & WinterFeatures.CustomWinterItems) != 0;
            WrappingPaperItem.Apply(customItems);
            WrappedScouts.Apply(customItems);
            WinterLuggageItems.Apply(customItems);
            SnowGlobe.Apply(customItems);
            ExpandedAlpineWind.Apply(scene, (flags & WinterFeatures.AlpineWind) != 0);
            bool reskins = (flags & WinterFeatures.WinterReskins) != 0;
            HolidayChainLauncher.Apply(reskins);
            SantaScoutmaster.Apply(scene, reskins);
            WinterExtraction.Apply(scene, reskins);
            WinterDecor.Reset();
            WinterBiomes.Apply(scene, flags);
            SnowTracks.Apply(scene, (flags & WinterFeatures.ScoutTracks) != 0);
            WinterDecor.Apply(scene, flags);
            CampfireLights.Apply(scene, (flags & WinterFeatures.CampfireLights) != 0);
            WinterPiles.Apply(scene, flags);
            WinterSnowmen.Apply(scene, flags);
            CapybaraSprings.Apply(scene, (flags & WinterFeatures.CapybaraSprings) != 0);
            bool christmasVoid = (flags & WinterFeatures.ChristmasVoid) != 0;
            if (christmasVoid)
            {
                WinterOrnaments.Apply(true);
                WinterSummitTree.Apply(scene, true);
            }
            else
            {
                WinterSummitTree.Reset();
                WinterOrnaments.Reset();
            }
            HolidayVoid.Apply(scene, christmasVoid);
            renderedScene = scene.handle;
            renderedFlags = flags;
            applied = true;
        }

        private void ClearVisuals()
        {
            applied = false;
            renderedScene = -1;
            Array.Clear(retryAt, 0, retryAt.Length);
            WrappedScouts.Reset();
            MistletoeItem.ClearScene();
            WrappingPaperItem.Apply(false);
            WinterLuggageItems.Apply(false);
            SnowGlobe.Apply(false);
            ExpandedAlpineWind.Reset();
            HolidayChainLauncher.Apply(false);
            WinterExtraction.Reset();
            SantaScoutmaster.Reset();
            WinterBiomes.Reset();
            SnowTracks.Reset();
            WinterDecor.Reset();
            CampfireLights.Reset();
            WinterPiles.Reset();
            WinterSnowmen.Reset();
            CapybaraSprings.Reset();
            WinterSummitTree.Reset();
            WinterOrnaments.Reset();
            HolidayVoid.Reset();
        }

        private void ClearSession()
        {
            FinalAscentCompat.Clear();
            if (applied) ClearVisuals();
            GingerbreadScout.ClearSession();
            offlineSnapshot = false;
            loggedFallback = false;
            room = null;
            session = null;
            ClearVersionNotice();
            nextVersionCheck = 0;
        }

        private void LateUpdate() => MistletoeItem.FlushPulses();

        private void CheckVersions()
        {
            foreach (var player in room.Players.Values)
            {
                if (!(player.CustomProperties[WinterSettings.PlayerVersionKey] is string version) || version == Version) continue;
                if (!versionNotice) versionNotice = gameObject.AddComponent<WinterVersionNotice>();
                versionNotice.Text = $"Winter Event: {player.NickName} has v{version}. Your version is {Version}.";
                return;
            }
            ClearVersionNotice();
        }

        private void ClearVersionNotice()
        {
            if (!versionNotice) return;
            versionNotice.enabled = false;
            Destroy(versionNotice);
            versionNotice = null;
        }

        private void OnDestroy()
        {
            modConfig?.Dispose();
            var backdrop = UnityEngine.Object.FindFirstObjectByType<WinterTitleBackdrop>(FindObjectsInactive.Include);
            if (backdrop)
            {
                backdrop.enabled = false;
                Destroy(backdrop);
            }
            ClearSession();
            WinterLuggageItems.Unload();
            WrappingPaperItem.Unload();
            WrappingPaperAppearance.Reset();
            SleighArt.Unload();
            ScoutmasterOutfit.Unload();
            CapybaraSpringArt.Clear();
            ExpandedAlpineWind.Unload();
            UglyChristmasSweater.Reset();
            SnowGlobe.Unload();
            HolidayItemSkins.Unload();
            HolidayItemIcons.Unload();
            CampfireLights.Unload();
            WinterAssets.Unload();
            harmony?.UnpatchSelf();
            instance = null;
        }

        [HarmonyPatch(typeof(NetworkingUtilities), nameof(NetworkingUtilities.HostRoomOptions))]
        private static class HostPatch
        {
            private static void Postfix(RoomOptions __result)
            {
                if (__result.CustomRoomProperties == null) __result.CustomRoomProperties = new Hashtable();
                __result.CustomRoomProperties[WinterSettings.RoomKey] = (int)WinterSettings.Preferences();
            }
        }

        [HarmonyPatch(typeof(NetworkConnector), nameof(NetworkConnector.OnLeftRoom))]
        private static class LeftPatch
        {
            private static void Prefix() => instance?.ClearSession();
        }
    }

    internal sealed class WinterVersionNotice : MonoBehaviour
    {
        internal string Text;

        private void OnGUI() => GUI.Box(new Rect(12, 12, Mathf.Min(460, Screen.width - 24), 36), Text);
    }
}
