using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace PeakWinterEvent
{
    internal static class SnowTracks
    {
        private sealed class Trail
        {
            internal Vector3 lastStep, lip, inward, lastPalms;
            internal float sampleAt, stepAt, topAt = -10f, mantleUntil, clearOfPalmsAt;
            internal bool grounded, cue, left, sawTop;
        }

        private static readonly Dictionary<Character, Trail> trails = new Dictionary<Character, Trail>(16);
        private const int Burst = 6;
        private const float Range = 110f;
        private static Scene scene;
        private static PhysicsScene physics;
        private static bool enabled;
        private static int cursor, segment;
        private static float credit;

        internal static void Apply(Scene current, bool on)
        {
            Reset();
            if (!on || !current.isLoaded ||
                !(current.name == "WilIsland" || current.name.StartsWith("Level_", StringComparison.Ordinal))) return;
            scene = current;
            physics = current.GetPhysicsScene();
            enabled = true;
        }

        internal static void Reset()
        {
            enabled = false;
            segment = -1;
            cursor = 0;
            credit = Burst;
            trails.Clear();
            TrackSurface.ForgetContacts();
            SnowTrackMarks.Clear();
        }

        internal static void Tick()
        {
            if (!enabled) return;
            if (!scene.isLoaded) { Reset(); return; }
            if (MapHandler.ExistsAndInitialized)
            {
                int current = (int)MapHandler.CurrentSegmentNumber;
                if (current != segment)
                {
                    if (segment != -1)
                    {
                        trails.Clear();
                        TrackSurface.ForgetContacts();
                        SnowTrackMarks.Clear();
                    }
                    segment = current;
                }
            }
            var observer = Character.observedCharacter;
            if (observer && observer.refs != null && observer.refs.hip)
            {
                var origin = observer.refs.hip.transform.position;
                var scouts = Character.AllCharacters;
                int count = scouts.Count;
                credit = Mathf.Min(Burst, credit + Time.deltaTime * 60f);
                float now = Time.time;
                for (int i = 0; i < count; i++)
                {
                    if (credit < 1f) break;
                    if (cursor >= count) cursor = 0;
                    var scout = scouts[cursor++];
                    if (!scout || !scout.IsPlayerControlled || scout.refs == null || !scout.refs.hip || !scout.data) continue;
                    trails.TryGetValue(scout, out var trail);
                    if (trail != null && now < trail.sampleAt) continue;
                    var hip = scout.refs.hip.transform.position;
                    if ((hip - origin).sqrMagnitude > Range * Range || !scout.isActiveAndEnabled)
                    {
                        if (trail != null) { trail.grounded = trail.cue = false; trail.mantleUntil = 0; trail.sampleAt = now + .4f; }
                        continue;
                    }
                    if (trail == null) trails.Add(scout, trail = new Trail());
                    Sample(scout, trail, hip, now);
                }
            }
            SnowTrackMarks.Tick(Snowfall.IsFalling || (DayNightManager.instance && DayNightManager.instance.snowstormWindFactor > .1f));
        }

        private static void Sample(Character scout, Trail trail, Vector3 hip, float now)
        {
            var data = scout.data;
            trail.sampleAt = now + .09f;
            if (!data.fullyConscious || data.isCarried || data.carrierCondor || data.fallSeconds > 0 ||
                data.currentClimbHandle || data.isClimbingAnything || !data.isGrounded || data.isJumping)
            {
                trail.grounded = trail.cue = false;
                if (!data.fullyConscious || data.isCarried || data.isClimbingAnything) trail.mantleUntil = 0;
                return;
            }
            if (trail.mantleUntil > 0)
            {
                if (now <= trail.mantleUntil && !(scout.refs.animator && data.isInWater))
                {
                    if (credit < 2) { trail.sampleAt = now; return; }
                    Hands(trail, data.groundPos, now);
                }
                trail.mantleUntil = 0;
            }
            var travel = hip - trail.lastStep;
            float rise = travel.y;
            travel.y = 0;
            float distanceSq = travel.sqrMagnitude;
            if (!trail.grounded || distanceSq > 12.25f || Mathf.Abs(rise) > 1.4f)
            {
                trail.grounded = true;
                trail.cue = false;
                trail.lastStep = hip;
                return;
            }
            float stride = trail.cue ? .43f : data.isSprinting ? 1.12f : .83f;
            if (now < trail.stepAt || distanceSq < stride * stride || credit < 1) return;
            var forward = data.lookDirection_Flat;
            forward.y = 0;
            if (forward.sqrMagnitude < .01f) forward = travel;
            forward.Normalize();
            var foot = hip + Vector3.Cross(Vector3.up, forward) * (trail.left ? -.14f : .14f);
            foot.y = data.groundPos.y;
            bool besidePalms = now < trail.clearOfPalmsAt && (foot - trail.lastPalms).sqrMagnitude < .56f * .56f;
            if (!besidePalms && !(scout.refs.animator && data.isInWater) && Stamp(foot, forward, false, trail.left))
                trail.left = !trail.left;
            trail.lastStep = hip;
            trail.stepAt = now + .21f;
            trail.cue = false;
        }

        private static void Hands(Trail trail, Vector3 ground, float now)
        {
            var offset = ground - trail.lip;
            float height = offset.y;
            offset.y = 0;
            if (offset.sqrMagnitude > 2.25f || height < -.35f || height > (trail.sawTop ? .7f : 1.05f)) return;
            float crossing = Vector3.Dot(offset, trail.inward);
            if (trail.sawTop ? crossing < -.28f : (height < -.14f || crossing < .025f)) return;
            var midpoint = trail.lip + trail.inward * (trail.sawTop ? .18f : .31f);
            midpoint.y = ground.y;
            var spacing = Vector3.Cross(Vector3.up, trail.inward) * .19f;
            bool left = Stamp(midpoint - spacing, trail.inward, true, true);
            bool right = Stamp(midpoint + spacing, trail.inward, true, false);
            if (left || right)
            {
                trail.lastPalms = midpoint;
                trail.clearOfPalmsAt = now + 1.5f;
            }
        }

        private static bool Stamp(Vector3 point, Vector3 forward, bool hand, bool left)
        {
            credit--;
            if (!physics.Raycast(point + Vector3.up * .43f, Vector3.down, out var hit, .87f,
                HelperFunctions.terrainMapMask, QueryTriggerInteraction.Ignore) || !SnowSurfaces.TryTrackContact(ref hit)) return false;
            SnowTrackMarks.Add(hit.point, hit.normal, forward, hand, left);
            return true;
        }

        [HarmonyPatch(typeof(FootStepPlayer), nameof(FootStepPlayer.PlayStep))]
        private static class Footfall
        {
            private static void Postfix(FootStepPlayer __instance)
            {
                var character = __instance.character;
                if (enabled && character && trails.TryGetValue(character, out var trail)) trail.cue = true;
            }
        }

        [HarmonyPatch(typeof(CharacterClimbing), nameof(CharacterClimbing.CheckFallDamage))]
        private static class Ledge
        {
            private static void Prefix(CharacterClimbing __instance, RaycastHit hit)
            {
                var character = __instance.character;
                if (!enabled || !character || !character.data.isClimbing || hit.normal.y < .62f ||
                    !trails.TryGetValue(character, out var trail)) return;
                trail.topAt = Time.time;
                trail.lip = hit.point;
            }
        }

        [HarmonyPatch(typeof(CharacterClimbing), nameof(CharacterClimbing.StopClimbingRpc))]
        private static class ReleasedWall
        {
            private static void Prefix(CharacterClimbing __instance, out bool __state) =>
                __state = enabled && __instance.character && __instance.character.data.isClimbing;

            private static void Postfix(CharacterClimbing __instance, bool __state)
            {
                var character = __instance.character;
                if (!__state || character.data.isClimbing || !trails.TryGetValue(character, out var trail)) return;
                float now = Time.time;
                trail.sawTop = now - trail.topAt < .25f;
                if (!trail.sawTop) trail.lip = character.data.climbPos;
                trail.topAt = -10f;
                var inward = -character.data.climbNormal;
                inward.y = 0;
                if (inward.sqrMagnitude < .04f) return;
                trail.inward = inward.normalized;
                trail.mantleUntil = now + 1.15f;
            }
        }

        [HarmonyPatch(typeof(Character), nameof(Character.OnDestroy))]
        private static class Left
        {
            private static void Prefix(Character __instance) => trails.Remove(__instance);
        }
    }
}
