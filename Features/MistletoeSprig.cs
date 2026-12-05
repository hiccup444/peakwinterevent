using Photon.Pun;
using UnityEngine;
using Status = CharacterAfflictions.STATUSTYPE;

namespace PeakWinterEvent
{
    internal sealed class MistletoeSprig : MonoBehaviour
    {
        private static readonly Status[] LanternStatuses = { Status.Cold, Status.Injury, Status.Poison, Status.Drowsy, Status.Hot };
        private const float Radius = 1.5f;
        private const float Depth = 3f;
        private const float PulseAmount = .0125f;
        internal System.Guid Id;
        private int lastSent = -1, lastReceived = -1, lastMaster;
        private float hostReadyAt;
        private Light glow;
        private float glowUntil;

        // 512 ms ticks wrap cleanly with Photon's 32-bit clock.
        private const int TickMask = 0x7fffff;
        internal static int CurrentTick => (int)(unchecked((uint)PhotonNetwork.ServerTimestamp) >> 9);
        private void OnDestroy() => MistletoeItem.MountLost(this);

        private void Update()
        {
            Pulse();
            if (!glow || !glow.enabled) return;
            float remaining = Mathf.Clamp01((glowUntil - Time.time) / .45f);
            glow.intensity = .85f * remaining;
            glow.enabled = remaining > 0f;
        }

        private void ShowPulse()
        {
            if (!glow)
            {
                var lamp = new GameObject("Faerie glow");
                lamp.transform.SetParent(transform, false);
                lamp.transform.localPosition = new Vector3(0f, -.28f, .19f);
                glow = lamp.AddComponent<Light>();
                glow.type = LightType.Point;
                glow.color = new Color(.161f, 1f, .401f);
                glow.range = 1.8f;
                glow.shadows = LightShadows.None;
            }
            glowUntil = Time.time + .45f;
            glow.intensity = .85f;
            glow.enabled = true;
        }

        internal void Pulse()
        {
            if (!WinterLuggageItems.MistletoeEnabled || !PhotonNetwork.InRoom) return;
            var leader = PhotonNetwork.MasterClient;
            if (leader == null) return;
            int master = leader.ActorNumber;
            if (lastMaster != master)
            {
                if (lastMaster != 0) hostReadyAt = Time.realtimeSinceStartup + .55f;
                lastMaster = master;
            }
            int tick = CurrentTick;
            if (!PhotonNetwork.IsMasterClient || lastSent == tick || Time.realtimeSinceStartup < hostReadyAt) return;
            lastSent = tick;
            SelectRecipients(out var first, out var second);
            if (first) MistletoeItem.Notify(this, tick, first, second);
        }

        internal void SelectRecipients(out Character first, out Character second)
        {
            first = second = null;
            float firstDistance = float.PositiveInfinity, secondDistance = float.PositiveInfinity;
            var origin = transform.position;
            foreach (var scout in Character.AllCharacters)
            {
                if (!Eligible(scout, origin, secondDistance, out var d)) continue;
                int id = scout.photonView.ViewID;
                if (d < firstDistance || (d == firstDistance && id < first.photonView.ViewID))
                {
                    second = first;
                    secondDistance = firstDistance;
                    first = scout;
                    firstDistance = d;
                }
                else if (scout != first && (d < secondDistance || (d == secondDistance && id < second.photonView.ViewID)))
                {
                    second = scout;
                    secondDistance = d;
                }
            }
        }

        private static bool Eligible(Character scout, Vector3 origin, float maxDistanceSquared, out float distance)
        {
            distance = 0f;
            if (!scout || !scout.data || !scout.photonView || !scout.gameObject.activeInHierarchy ||
                !scout.IsPlayerControlled || scout.IsGhost || scout.data.dead || scout.data.isSkeleton ||
                scout.statusesLocked || scout.refs == null || !scout.refs.ragdoll || !scout.refs.afflictions ||
                !scout.refs.ragdoll.partDict.TryGetValue(BodypartType.Head, out var head) || !head) return false;
            var position = head.transform.position;
            var delta = origin - position;
            if (delta.y <= 0f || delta.y > Depth || delta.x * delta.x + delta.z * delta.z > Radius * Radius) return false;
            distance = delta.sqrMagnitude;
            if (distance > maxDistanceSquared) return false;
            var effects = scout.refs.afflictions;
            bool needsHealing = effects.GetCurrentStatus(Status.Spores) > 0f;
            if (!needsHealing)
                foreach (var status in LanternStatuses)
                    if (effects.GetCurrentStatus(status) > 0f) { needsHealing = true; break; }
            return needsHealing && !Physics.Linecast(origin, position, HelperFunctions.GetMask(HelperFunctions.LayerType.TerrainMap),
                QueryTriggerInteraction.Ignore);
        }

        internal void Receive(int tick, int firstId, int secondId)
        {
            int age = (CurrentTick - tick) & TickMask;
            int advance = (tick - lastReceived) & TickMask;
            if (!WinterLuggageItems.MistletoeEnabled || tick < 0 || tick > TickMask ||
                (age > 3 && age != TickMask) || (lastReceived >= 0 && (advance == 0 || advance > TickMask / 2))) return;
            // The scout may have moved since the host picked them.
            lastReceived = tick;
            ShowPulse();
            var local = Character.localCharacter;
            if (!local || !local.photonView || !local.photonView.IsMine ||
                (local.photonView.ViewID != firstId && local.photonView.ViewID != secondId) || !Eligible(local, transform.position, float.PositiveInfinity, out _)) return;
            foreach (var status in LanternStatuses)
                local.refs.afflictions.SubtractStatus(status, PulseAmount);
        }
    }
}
