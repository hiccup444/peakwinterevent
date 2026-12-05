using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace PeakWinterEvent
{
    internal static class WinterExtraction
    {
        private static int sceneId = -1;
        private static bool enabled;
        private static PeakHandler fitted;
        private static readonly List<GameObject> rigs = new List<GameObject>();
        private static readonly Dictionary<Renderer, bool> hidden = new Dictionary<Renderer, bool>();
        private static readonly List<(AudioSource source, AudioClip clip)> sounds = new List<(AudioSource, AudioClip)>();
        private static LineRenderer filmRope;
        private static Material oldLine;
        private static LineTextureMode lineMode;
        private static RopeBoneVisualizer liveRope;
        private static Material oldFinish;
        private static Material ropeFinish;
        private static Transform hangingPoint;
        private static Transform cleat, originalRopeTip;
        private static Vector3 oldPoint;
        private static SleighEndingShot ending;
        private static Rope rescueRope;
        private static int ropeScene;
        private static readonly AccessTools.FieldRef<Rope, RopeAnchor> RopeMount =
            AccessTools.FieldRefAccess<Rope, RopeAnchor>("attachedToAnchor");

        internal static void Apply(Scene scene, bool on)
        {
            if (sceneId != scene.handle || enabled != on) Reset();
            enabled = on;
            sceneId = scene.handle;
            if (ropeScene != sceneId) rescueRope = null;
            if (on && rescueRope) Wrap(rescueRope);
            if (!on || fitted || !(scene.name.StartsWith("Level_", StringComparison.Ordinal) || scene.name == "WilIsland")) return;
            var peak = PeakHandler.Instance;
            if (peak && peak.gameObject.scene == scene && (peak.summonedHelicopter || peak.isPlayingCinematic)) Fit(peak);
        }

        [HarmonyPatch]
        private static class Flight
        {
            private static IEnumerable<MethodBase> TargetMethods()
            {
                yield return AccessTools.Method(typeof(PeakHandler), nameof(PeakHandler.SummonHelicopter));
                yield return AccessTools.Method(typeof(PeakHandler), nameof(PeakHandler.EndCutscene));
                yield return AccessTools.Method(typeof(PeakHandler), nameof(PeakHandler.EndCutsceneFinal));
            }

            private static void Prefix(PeakHandler __instance) => Fit(__instance);
        }

        private static void Fit(PeakHandler peak)
        {
            if (!enabled || peak.gameObject.scene.handle != sceneId || fitted == peak) return;
            if (fitted) Restore();
            try
            {
                var arrival = peak.peakSequence.GetComponent<PeakSequence>();
                var rescue = arrival.ropeSpawnPoint.parent.Find("Helicopter");
                var cabin = peak.firstCutsceneScout.transform.parent;
                var last = peak.endCutsceneFinal.transform.Find("CutsceneFinalEnding/Helicopter");
                var master = cabin.Find("Others/ScoutMaster/ScoutMaster Sit");
                if (master && SleighDriver.Prepare(master))
                {
                    foreach (var native in master.GetComponentsInChildren<Renderer>(true)) Hide(native);
                }
                var arrivalRig = Dress(rescue, false);
                if (arrivalRig)
                {
                    cleat = new GameObject("Boarding cleat").transform;
                    cleat.SetParent(arrivalRig.transform, false);
                    cleat.localPosition = SleighArt.BoardingCleat;
                }
                if (arrivalRig && !arrival.ropeInstance)
                {
                    var anchor = arrival.ropeAnchorWithRopePref.GetComponent<RopeAnchor>();
                    if (anchor && anchor.anchorPoint)
                    {
                        hangingPoint = arrival.ropeSpawnPoint;
                        oldPoint = hangingPoint.localPosition;
                        var peg = anchor.anchorPoint.position - anchor.transform.position;
                        hangingPoint.position = cleat.position - peg;
                    }
                }
                var passengerRig = Dress(cabin, true);
                if (passengerRig)
                {
                    ending = new SleighEndingShot(peak, passengerRig.transform);
                    SleighBoardingRope.Add(peak, passengerRig.transform);
                }
                if (last)
                {
                    Dress(last.Find("Helicopter"), false);
                    var rope = last.Find("Rope");
                    if (rope && rope.TryGetComponent(out LineRenderer line)) WrapCutsceneRope(line);
                }
                SwapHeliSounds(peak.peakSequence);
                SwapHeliSounds(peak.endCutscene);
                SwapHeliSounds(peak.endCutsceneFinal);
                fitted = peak;
                if (arrival.ropeInstance) Wrap(arrival.ropeInstance);
            }
            catch (Exception ex)
            {
                Restore();
                WinterPlugin.Log.LogError(ex);
            }
        }

        private static GameObject Dress(Transform hull, bool cabin)
        {
            if (!hull) return null;
            int layer = hull.gameObject.layer;
            foreach (Transform child in hull)
            {
                if (cabin && child.name != "Meshes" && !child.name.StartsWith("Door (", StringComparison.Ordinal) &&
                    !child.name.StartsWith("Guidebook", StringComparison.Ordinal) && child.name != "Item") continue;
                foreach (var part in child.GetComponentsInChildren<Renderer>(true))
                {
                    Hide(part);
                    layer = part.gameObject.layer;
                }
            }
            var rig = SleighArt.Mount(hull, layer);
            rigs.Add(rig);
            SleighDriver.Seat(rig.transform, layer);
            return rig;
        }

        private static void Hide(Renderer part)
        {
            if (hidden.ContainsKey(part)) return;
            hidden.Add(part, part.forceRenderingOff);
            part.forceRenderingOff = true;
        }

        private static void SwapHeliSounds(GameObject stage)
        {
            foreach (var source in stage.GetComponentsInChildren<AudioSource>(true))
            {
                var clip = source.clip;
                if (!clip || !clip.name.StartsWith("Au_Heli", StringComparison.OrdinalIgnoreCase)) continue;
                sounds.Add((source, clip));
                SetClip(source, SleighArt.Bells);
            }
        }

        private static void SetClip(AudioSource source, AudioClip clip)
        {
            bool playing = source.isPlaying;
            source.clip = clip;
            if (playing) source.Play();
        }

        private static void WrapCutsceneRope(LineRenderer line)
        {
            filmRope = line;
            oldLine = line.sharedMaterial;
            lineMode = line.textureMode;
            line.sharedMaterial = SleighArt.PaperLine;
            line.textureMode = LineTextureMode.Tile;
        }

        [HarmonyPatch(typeof(PeakSequence), nameof(PeakSequence.SetRopeToClients))]
        private static class RopeDropped
        {
            private static void Postfix(PeakSequence __instance)
            {
                if (!enabled || __instance.gameObject.scene.handle != sceneId || !__instance.ropeInstance) return;
                Wrap(__instance.ropeInstance);
            }
        }

        [HarmonyPatch(typeof(Rope), nameof(Rope.AttachToAnchor_Rpc))]
        private static class Attached
        {
            private static void Postfix(Rope __instance)
            {
                // Late joiners replay the anchor RPC but miss the summit's rope announcement.
                if (!__instance.isHelicopterRope) return;
                rescueRope = __instance;
                ropeScene = SceneManager.GetActiveScene().handle;
                if (enabled && sceneId == ropeScene) Wrap(__instance);
            }
        }

        private static void Wrap(Rope rope)
        {
            try { DressRope(rope); }
            catch (Exception ex) { RestoreRope(); WinterPlugin.Log.LogError(ex); }
        }

        private static void DressRope(Rope rope)
        {
            var visual = rope.GetComponent<RopeBoneVisualizer>();
            if (!visual || !visual.ropeMaterial) return;
            if (visual == liveRope)
            {
                AttachRopeTip();
                return;
            }
            RestoreRope();
            liveRope = visual;
            ropeFinish = visual.ropeMaterial;
            oldFinish = new Material(ropeFinish);
            WrappingPaperAppearance.ColorRope(ropeFinish);
            AttachRopeTip();
            var anchor = RopeMount(rope);
            if (anchor)
                foreach (var spike in anchor.GetComponentsInChildren<MeshRenderer>(true)) Hide(spike);
        }

        private static void AttachRopeTip()
        {
            if (!cleat || liveRope.StartTransform == cleat) return;
            originalRopeTip = liveRope.StartTransform;
            liveRope.StartTransform = cleat;
        }

        private static void RestoreRope()
        {
            if (liveRope && cleat && liveRope.StartTransform == cleat) liveRope.StartTransform = originalRopeTip;
            originalRopeTip = null;
            if (oldFinish)
            {
                if (ropeFinish) ropeFinish.CopyPropertiesFromMaterial(oldFinish);
                Object.Destroy(oldFinish);
            }
            oldFinish = ropeFinish = null;
            liveRope = null;
        }

        private static void Restore()
        {
            ending?.Release();
            ending = null;
            if (hangingPoint) hangingPoint.localPosition = oldPoint;
            hangingPoint = null;
            foreach (var rig in rigs) if (rig) { rig.SetActive(false); Object.Destroy(rig); }
            rigs.Clear();
            foreach (var entry in hidden) if (entry.Key) entry.Key.forceRenderingOff = entry.Value;
            hidden.Clear();
            foreach (var entry in sounds) if (entry.source) SetClip(entry.source, entry.clip);
            sounds.Clear();
            if (filmRope) { filmRope.sharedMaterial = oldLine; filmRope.textureMode = lineMode; }
            filmRope = null;
            oldLine = null;
            RestoreRope();
            cleat = null;
            SleighDriver.Release();
            fitted = null;
        }

        internal static void Reset()
        {
            Restore();
            enabled = false;
            sceneId = -1;
        }
    }
}
