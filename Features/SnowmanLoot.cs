using System;
using Photon.Pun;
using UnityEngine;

namespace PeakWinterEvent
{
    internal static class SnowmanLoot
    {
        private static Luggage standard;

        internal static int Seed(Guid run, int route)
        {
            // Roll the loot separately from the snowman's spawn.
            unchecked
            {
                int seed = 5381;
                foreach (byte value in run.ToByteArray()) seed = seed * 33 ^ value;
                return seed * 397 ^ route;
            }
        }

        internal static bool HasReward(Guid run, int route) => new System.Random(Seed(run, route)).Next(2) == 0;

        internal static SpawnPool PoolAt(Vector3 point)
        {
            if (!standard)
            {
                var prefab = Resources.Load<GameObject>("0_Items/LuggageSmall");
                if (prefab) standard = prefab.GetComponent<Luggage>();
            }
            if (!standard) return SpawnPool.None;
            var suitcase = standard;
            var stage = FinalAscentCompat.Stage;
            if (stage != null && stage.Terrain)
            {
                // On stretched stages, use the nearest small suitcase's loot table.
                float nearestSq = float.PositiveInfinity;
                foreach (var bag in Luggage.ALL_LUGGAGE)
                {
                    if (!bag || !bag.isActiveAndEnabled || !bag.name.StartsWith("LuggageSmall", StringComparison.Ordinal) ||
                        !bag.transform.IsChildOf(stage.Terrain.transform)) continue;
                    float distanceSq = (bag.transform.position - point).sqrMagnitude;
                    if (distanceSq >= nearestSq) continue;
                    nearestSq = distanceSq;
                    suitcase = bag;
                }
                if (suitcase == standard) point.z -= stage.Offset.z;
            }
            if (suitcase.spawnMode == Spawner.SpawnMode.HeightBasedSpawnPools)
            {
                // Match GetSpawnPool's reverse search on world Z.
                for (int i = suitcase.heightBasedSpawnPools.Count - 1; i >= 0; i--)
                {
                    var row = suitcase.heightBasedSpawnPools[i];
                    if (i == 0 || (point.z > row.minimumZ &&
                        (!row.hasBiomeRequirement || MapHandler.Instance.BiomeIsPresent(row.biomeRequirement))))
                        return row.spawnPool;
                }
            }
            return suitcase.spawnPool;
        }

        internal static ushort? Roll(Guid run, int route, Vector3 point)
        {
            if (!HasReward(run, route)) return null;
            var pool = PoolAt(point);
            if (!standard || pool == SpawnPool.None)
            {
                WinterPlugin.Log.LogWarning("No standard luggage table is available at the snowman.");
                return null;
            }
            var roll = LootData.GetRandomItems(pool, 1, standard.canRepeatSpawns, standard.fallbackSpawn);
            return roll != null && roll.Count > 0 && roll[0] && roll[0].TryGetComponent<Item>(out var item)
                ? item.itemID : (ushort?)null;
        }

        internal static bool Deliver(SnowmanState state, int route)
        {
            string run = state.Run.ToString("N");
            // After a host switch, check whether the last host already dropped the reward.
            foreach (var view in PhotonNetwork.PhotonViewCollection)
            {
                if (!view || !view.IsRoomView) continue;
                var tag = view.InstantiationData;
                if (tag != null && tag.Length == 3 && Equals(tag[0], WinterSnowmen.Chain.Key) &&
                    Equals(tag[1], run) && Equals(tag[2], route)) return true;
            }
            if (!ItemDatabase.TryGetItem(state.Rewards[route], out var prefab) || !prefab) return false;
            var ground = WinterSnowmen.Chain.WorldPoint(state.Positions[route]);
            var position = ground + Vector3.up * .35f;
            var drop = PhotonNetwork.InstantiateRoomObject("0_Items/" + prefab.name, position, Quaternion.identity,
                0, new object[] { WinterSnowmen.Chain.Key, run, route });
            if (!drop) return false;
            if (drop.TryGetComponent<Item>(out var spawned) && spawned.rig && spawned.colliders != null)
            {
                float bottom = float.PositiveInfinity;
                foreach (var collider in spawned.colliders)
                    if (collider && collider.enabled && !collider.isTrigger && collider.gameObject.activeInHierarchy)
                        bottom = Mathf.Min(bottom, collider.bounds.min.y);
                if (!float.IsPositiveInfinity(bottom))
                {
                    position.y += ground.y + .035f - bottom;
                    spawned.SetKinematicNetworked(spawned.CarryWeight < 0, position, drop.transform.rotation);
                }
            }
            if (drop.TryGetComponent<ItemPhysicsSyncer>(out var sync)) sync.ForceSyncForFrames();
            return true;
        }
    }
}
