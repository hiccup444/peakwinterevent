using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using Photon.Pun;

namespace PeakWinterEvent
{
    internal static class WrappedScoutInteraction
    {
        private static Item casting;
        private static Character target;

        internal static void Clear() { casting = null; target = null; }

        private static Character Hovered()
        {
            var hovered = Interaction.instance ? Interaction.instance.currentHovered as CharacterInteractible : null;
            return hovered ? hovered.character : null;
        }

        [HarmonyPatch(typeof(CharacterInteractible), nameof(CharacterInteractible.HasItemCanUseOnFriend))]
        private static class InteractionPrompt
        {
            private static void Postfix(CharacterInteractible __instance, Item currentItem, ref bool __result)
            {
                if (__result && WrappingPaperItem.IsRoll(currentItem))
                    __result = WrappedScouts.CanTarget(Character.localCharacter, __instance.character);
            }
        }

        [HarmonyPatch(typeof(Item), nameof(Item.CanUseSecondary))]
        private static class CanCast
        {
            private static void Postfix(Item __instance, ref bool __result)
            {
                if (!__result || !WrappingPaperItem.IsRoll(__instance)) return;
                var hovered = Hovered();
                __result = WrappedScouts.CanTarget(__instance.trueHolderCharacter, hovered) &&
                    (!__instance.isUsingSecondary || (casting == __instance && target == hovered));
            }
        }

        [HarmonyPatch(typeof(Item), nameof(Item.StartUseSecondary))]
        private static class StartCast
        {
            private static void Prefix(Item __instance)
            {
                if (__instance.isUsingPrimary || __instance.isUsingSecondary || !WrappingPaperItem.IsRoll(__instance)) return;
                casting = __instance;
                target = Hovered();
            }
        }

        [HarmonyPatch(typeof(Item), nameof(Item.CancelUseSecondary))]
        private static class CancelCast
        {
            private static void Prefix(Item __instance) { if (casting == __instance) Clear(); }
        }

        [HarmonyPatch(typeof(Character), nameof(Character.FeedItem))]
        private static class FinishCast
        {
            private static bool Prefix(Character __instance, Item item)
            {
                if (!WrappingPaperItem.IsRoll(item)) return true;
                if (casting == item && target == __instance && item.isUsingSecondary && item.finishedCast)
                    WrappedScouts.BeginWrap(__instance, item);
                Clear();
                return false;
            }
        }

        [HarmonyPatch(typeof(CharacterMovement), nameof(CharacterMovement.TryToJump))]
        private static class Escape
        {
            private static bool Prefix(CharacterMovement __instance)
            {
                var character = __instance.character;
                if (!WrappedScouts.IsWrapped(character)) return true;
                WrappedScouts.Struggle(character);
                // The same press still counts for a real web or flytrap if both are present.
                return character.refs.afflictions.isStruggling;
            }
        }

        [HarmonyPatch(typeof(CharacterVoiceHandler), nameof(CharacterVoiceHandler.IsMuffled), MethodType.Getter)]
        private static class MuffleVoice
        {
            private static void Postfix(CharacterVoiceHandler __instance, ref bool __result)
            {
                __result |= WrappedScouts.IsWrapped(__instance.m_character);
            }
        }

        [HarmonyPatch(typeof(CharacterMovement), nameof(CharacterMovement.GetMovementForce))]
        private static class SlowWalking
        {
            private static void Postfix(CharacterMovement __instance, ref float __result)
            {
                if (WrappedScouts.IsWrapped(__instance.character)) __result *= .25f;
            }
        }

        internal static void ReleaseGrips(Character scout)
        {
            // A handle and a second grip can coexist until the next climbing update.
            var data = scout.data;
            if (data.currentClimbHandle) scout.refs.climbing.CancelHandle(grabWall: false);
            if (data.isClimbing) scout.refs.climbing.StopClimbing();
            if (data.isRopeClimbing) scout.refs.ropeHandling.Stop();
            if (data.isVineClimbing) scout.refs.vineClimbing.Stop();
            var held = data.currentItem;
            if (held && held.TryGetComponent<RescueHook>(out var hook))
            {
                if (held.isUsingPrimary) held.CancelUsePrimary();
                if (hook.isPulling && !hook.targetPlayer) hook.photonView.RPC(nameof(RescueHook.RPCA_LetGo), RpcTarget.All);
            }
        }

        [HarmonyPatch(typeof(CharacterClimbing), nameof(CharacterClimbing.CanClimb))]
        private static class WallGrip
        {
            private static bool Prefix(CharacterClimbing __instance) => !WrappedScouts.IsWrapped(__instance.character);
        }

        [HarmonyPatch(typeof(CharacterMovement), nameof(CharacterMovement.TryJetpack))]
        private static class JetpackThrust
        {
            private static bool Prefix(CharacterMovement __instance) => !WrappedScouts.IsWrapped(__instance.character);
        }

        [HarmonyPatch(typeof(Item), nameof(Item.CanUsePrimary))]
        private static class FireRescueHook
        {
            private static bool Prefix(Item __instance) =>
                !WrappedScouts.IsWrapped(__instance.trueHolderCharacter) || !__instance.TryGetComponent<RescueHook>(out _);
        }

        [HarmonyPatch(typeof(Parasol), nameof(Parasol.FixedUpdate))]
        private static class ParasolDrag
        {
            private static bool Prefix(Parasol __instance) => !WrappedScouts.IsWrapped(__instance.item.holderCharacter);
        }

        [HarmonyPatch(typeof(Glider), nameof(Glider.FixedUpdate))]
        private static class HangGlider
        {
            private static bool Prefix(Glider __instance)
            {
                if (!WrappedScouts.IsWrapped(__instance.item.holderCharacter)) return true;
                __instance._gliding = false;
                __instance.totalGlideDistance = 0f;
                __instance.previousPosition = __instance.transform.position;
                __instance.item.blocksSprint = false;
                __instance.sfxLoop.SetActive(false);
                return false;
            }
        }

        [HarmonyPatch]
        private static class ClimbingInteractions
        {
            private static IEnumerable<MethodBase> TargetMethods()
            {
                foreach (var type in new[] { typeof(RopeSegment), typeof(JungleVine), typeof(ClimbHandle) })
                {
                    yield return AccessTools.Method(type, nameof(IInteractible.IsInteractible));
                    yield return AccessTools.Method(type, nameof(IInteractible.Interact));
                }
            }

            // Block the grab before PEAK unequips the held item.
            private static bool Prefix(Character interactor) => !WrappedScouts.IsWrapped(interactor);
        }
    }
}
