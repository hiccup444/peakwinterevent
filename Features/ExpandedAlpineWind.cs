using System;
using ExitGames.Client.Photon;
using HarmonyLib;
using Photon.Pun;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace PeakWinterEvent
{
    internal static class ExpandedAlpineWind
    {
        internal const string RoomKey = "hiccup.winter.alpinewind.v1";
        private const string SpawnKey = "hiccup.winter.windspawn";
        private const int GraceMs = 30000;
        private static GameObject prefab;
        private static Scene scene;
        private static Guid runId;
        private static string phaseScope;
        private static int route = -1, ascentStage = -1;
        private static WindChillZone zone, previous;
        private static StormVisual visual, previousAudio;
        private static StormAudio listener;
        private static FogConfig fog;
        private static float retryAt, nextPublish;
        private static bool havePhase, blowing, stormsAllowed;
        private static int started;
        private static float duration;
        private static Character spawned;
        private static Guid spawnRun;
        private static string spawnScope;
        private static int spawnTime;
        private static bool sendSpawn;
        private static float retrySpawn;

        internal static void Apply(Scene current, bool enabled)
        {
            if (!enabled || !(current.name == "WilIsland" || current.name.StartsWith("Level_", StringComparison.Ordinal))) { Reset(); return; }
            if (scene == current) return;
            Reset();
            scene = current;
        }

        internal static bool Eligible(int region) =>
            region == (int)PileRoute.Shore || region == (int)PileRoute.Second || region == (int)PileRoute.Third ||
            region == (int)PileRoute.Gloom || region == (int)PileRoute.Void;

        internal static void Tick()
        {
            if (!scene.isLoaded || WinterAssets.Wind == null) return;
            if (FinalAscentCompat.OwnsWind)
            {
                if (route >= 0) Leave();
                return;
            }
            var segment = PileRoutes.ActiveSegment(scene, out var stage);
            int next = segment == null ? -1 : PileRoutes.Resolve(stage, segment.biome, true);
            var run = RunManager.Instance;
            if (run && run.RunId != Guid.Empty && PhotonNetwork.InRoom) TrackSpawn(run.RunId);
            if (!Eligible(next) || !run || run.RunId == Guid.Empty || PhotonNetwork.CurrentRoom == null)
            {
                if (route >= 0) Leave();
                return;
            }
            int ordinal = FinalAscentCompat.Stage?.Ordinal ?? -1;
            if (next != route || runId != run.RunId || ordinal != ascentStage)
            {
                Leave();
                route = next;
                ascentStage = ordinal;
                runId = run.RunId;
                stormsAllowed = !RunSettings.IsCustomRun || RunSettings.GetValue(RunSettings.SETTINGTYPE.Hazard_Storm) != 0;
                phaseScope = runId.ToString("N") + "/" + scene.name + "/" + route;
                if (ordinal >= 0) phaseScope += "/" + ordinal;
            }
            if (!stormsAllowed || zone || Time.unscaledTime < retryAt) return;
            retryAt = Time.unscaledTime + 10f;
            if (!prefab)
            {
                prefab = WinterAssets.Wind.LoadAsset<GameObject>("assets/alpine-wind.prefab");
                if (!prefab) { WinterPlugin.Log.LogWarning("Could not load the Alpine wind prefab."); return; }
            }
            previous = WindChillZone.instance;
            var root = Object.Instantiate(prefab, segment.segmentParent.transform, false);
            root.name = "Winter Alpine Wind";
            var colliders = segment.segmentParent.GetComponentsInChildren<Collider>();
            var bounds = new Bounds(segment.reconnectSpawnPos ? segment.reconnectSpawnPos.position : segment.segmentParent.transform.position, Vector3.one);
            foreach (var c in colliders)
                if (c.enabled && !c.isTrigger && c is MeshCollider) bounds.Encapsulate(c.bounds);
            if (segment.segmentCampfire) bounds.Encapsulate(segment.segmentCampfire.transform.position);
            bounds.Expand(new Vector3(24, 48, 24));
            root.transform.position = bounds.center;
            zone = root.GetComponent<WindChillZone>();
            zone.windZoneBounds = bounds;
            var heights = root.GetComponent<WindHeightEffect>();
            float floor = segment.reconnectSpawnPos ? segment.reconnectSpawnPos.position.y : bounds.min.y;
            float top = segment.segmentCampfire ? segment.segmentCampfire.transform.position.y : bounds.max.y;
            heights.fromHeight = Mathf.Lerp(floor, Mathf.Max(floor + 40f, top), .35f);
            heights.toHeight = heights.fromHeight + 40f;
            visual = root.GetComponentInChildren<StormVisual>(true);
            fog = root.GetComponentInChildren<FogConfig>(true);
            root.SetActive(true);
            // Late joiners may still be waiting for the host's gust.
            zone.RPCA_ToggleWind(false, Vector3.zero, 1f);
        }

        private static void TrackSpawn(Guid id)
        {
            var scout = Character.localCharacter;
            if (!scout || LoadingScreenHandler.loading) return;
            if (spawnRun != id)
            {
                spawnRun = id;
                spawnScope = id.ToString("N");
                spawned = null;
            }
            if (spawned != scout)
            {
                if (scout.warping || scout.data.dead) return;
                spawned = scout;
                spawnTime = PhotonNetwork.ServerTimestamp;
                sendSpawn = !PhotonNetwork.OfflineMode;
                retrySpawn = 0f;
            }
            if (!sendSpawn || Time.unscaledTime < retrySpawn) return;
            // Spectators can join after the scout spawned, even during the same gust.
            sendSpawn = !PhotonNetwork.LocalPlayer.SetCustomProperties(new Hashtable {
                [SpawnKey] = new object[] { spawnScope, scout.photonView.ViewID, spawnTime }
            });
            retrySpawn = Time.unscaledTime + 1f;
        }

        private static bool JustSpawned(int stamp)
        {
            int age = unchecked(PhotonNetwork.ServerTimestamp - stamp);
            return age >= -1000 && age < GraceMs;
        }

        private static bool Sheltered(Character scout)
        {
            if (!scout) return true;
            if (scout == Character.localCharacter)
            {
                if (scout != spawned || LoadingScreenHandler.loading || scout.data.dead || JustSpawned(spawnTime)) return true;
            }
            else if (!scout.isBot && scout.photonView.Owner?.CustomProperties[SpawnKey] is object[] stamp &&
                stamp.Length == 3 && stamp[0] as string == spawnScope && stamp[1] is int view && view == scout.photonView.ViewID &&
                stamp[2] is int time && JustSpawned(time)) return true;

            var at = scout.Center;
            foreach (var fire in Campfire.ALL_CAMPFIRES)
            {
                if (!fire || fire.gameObject.scene != scene) continue;
                var offset = at - fire.transform.position;
                // PEAK keeps loose camp gear within 40m. Climbers on the cliff below still get the wind.
                if (Mathf.Abs(offset.y) <= 12f && offset.x * offset.x + offset.z * offset.z <= 40f * 40f) return true;
            }
            return false;
        }

        private static void Clock()
        {
            var room = PhotonNetwork.CurrentRoom;
            if (room == null || !PhotonNetwork.IsMessageQueueRunning) return;
            int now = PhotonNetwork.ServerTimestamp;
            if (room.CustomProperties[RoomKey] is object[] wire && wire.Length == 5 && wire[0] as string == phaseScope &&
                wire[1] is int stamp && (!havePhase || unchecked(stamp - started) > 0) && wire[2] is bool on &&
                wire[3] is Vector3 direction && direction.sqrMagnitude < 1.1f && wire[4] is float length && length >= 1f && length <= 120f)
                SetPhase(stamp, on, direction, length, now);
            float elapsed = havePhase ? Mathf.Max(0f, unchecked(now - started) * .001f) : 0f;
            if (PhotonNetwork.IsMasterClient && (!havePhase || elapsed >= duration) && Time.unscaledTime >= nextPublish)
            {
                nextPublish = Time.unscaledTime + 1f;
                bool next = havePhase && !blowing;
                float seconds = havePhase ? zone.GetNextWindTime(next) : GraceMs / 1000f;
                var dir = zone.RandomWindDirection();
                var data = new object[] { phaseScope, now, next, dir, seconds };
                if (WinterRoom.Store(room, new Hashtable { [RoomKey] = data }))
                {
                    SetPhase(now, next, dir, seconds, now);
                    elapsed = 0f;
                }
            }
            if (!havePhase) return;
            zone.untilSwitch = Mathf.Max(0f, duration - elapsed);
            if (blowing) zone.hasBeenActiveFor = elapsed;
        }

        private static void SetPhase(int stamp, bool on, Vector3 dir, float seconds, int now)
        {
            havePhase = true;
            started = stamp;
            blowing = on;
            duration = seconds;
            zone.RPCA_ToggleWind(on, dir, seconds);
            float age = Mathf.Max(0f, unchecked(now - stamp) * .001f);
            if (age >= 1f) zone.currentForceMult = on ? 1f : 0f;
        }

        private static void ReleaseAudio()
        {
            if (listener && listener.stormVisual == visual)
            {
                listener.stormVisual = previousAudio;
                if (!previousAudio && listener.loopStorm) listener.loopStorm.volume = 0f;
            }
            listener = null;
            previousAudio = null;
        }

        private static void Leave()
        {
            ReleaseAudio();
            if (zone)
            {
                if (FogConfig.currentFog == fog)
                {
                    FogConfig.currentFog = null;
                    Shader.SetGlobalFloat("_WeatherBlend", 0f);
                }
                if (DayNightManager.instance) DayNightManager.instance.snowstormWindFactor = 0f;
                if (WindChillZone.instance == zone) WindChillZone.instance = previous;
                zone.gameObject.SetActive(false);
                if (visual && visual.quadMat) Object.Destroy(visual.quadMat);
                Object.Destroy(zone.gameObject);
            }
            previous = zone = null;
            visual = null;
            fog = null;
            havePhase = false;
            phaseScope = null;
            runId = Guid.Empty;
            retryAt = nextPublish = 0;
            ascentStage = route = -1;
        }

        internal static void Reset()
        {
            Leave();
            scene = default;
            spawned = null;
            spawnRun = Guid.Empty;
            spawnScope = null;
            sendSpawn = false;
        }
        internal static void Unload()
        {
            Reset();
            prefab = null;
        }

        [HarmonyPatch(typeof(Character), nameof(Character.ReviveCharacter))]
        private static class Revived
        {
            private static void Postfix(Character __instance)
            {
                if (ReferenceEquals(__instance, spawned)) spawned = null;
            }
        }

        [HarmonyPatch(typeof(Character), nameof(Character.TryCheckpoint))]
        private static class FlagRespawn
        {
            private static void Postfix(Character __instance, bool __result)
            {
                if (__result && ReferenceEquals(__instance, spawned)) spawned = null;
            }
        }

        [HarmonyPatch(typeof(StormVisual), nameof(StormVisual.LateUpdate))]
        private static class SpectatorAudio
        {
            private static void Prefix(StormVisual __instance)
            {
                if (!ReferenceEquals(__instance, visual)) return;
                if (zone.observedCharacterInsideBounds && Sheltered(Character.observedCharacter))
                    zone.observedCharacterInsideBounds = false;
                var next = Character.observedCharacter?.refs?.animations?.stormAudio;
                if (next == listener) return;
                ReleaseAudio();
                listener = next;
                if (next && next.stormVisual != visual) previousAudio = next.stormVisual;
            }
        }

        private static bool OverlappingRootsGust(WindChillZone other, Character scout) =>
            zone && zone.windActive && RootsWind.instance && other == RootsWind.instance.windZone &&
            zone.windZoneBounds.Contains(scout.Center) && !Sheltered(scout);

        // Keep the Roots gust timer running without doubling the shove.
        [HarmonyPatch(typeof(WindChillZone), nameof(WindChillZone.AddWindForceToCharacter))]
        private static class ScoutWind
        {
            private static bool Prefix(WindChillZone __instance, Character character) =>
                ReferenceEquals(__instance, zone) ? __instance.windActive && !Sheltered(character) : !OverlappingRootsGust(__instance, character);
        }

        [HarmonyPatch(typeof(WindChillZone), nameof(WindChillZone.ApplyStatus))]
        private static class ScoutChill
        {
            private static bool Prefix(WindChillZone __instance, Character character)
            {
                if (!ReferenceEquals(__instance, zone)) return !OverlappingRootsGust(__instance, character);
                if (!Sheltered(character)) return true;
                __instance.localCharacterInsideBounds = false;
                __instance.windPlayerFactor = 0f;
                return false;
            }
        }

        [HarmonyPatch(typeof(WindChillZone), nameof(WindChillZone.HandleTime))]
        private static class SharedWeatherClock
        {
            private static bool Prefix(WindChillZone __instance)
            {
                if (!ReferenceEquals(__instance, zone)) return true;
                Clock();
                return false;
            }
        }
    }
}
