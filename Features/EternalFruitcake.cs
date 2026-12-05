using System;
using HarmonyLib;
using Photon.Pun;
using UnityEngine;

namespace PeakWinterEvent
{
    internal sealed class EternalFruitcake : ItemComponent
    {
        private const int Bites = 100;
        private const float Injury = .05f;
        private const float ShatterSpeed = 45f;
        private static readonly AccessTools.FieldRef<Item, int> Weight = AccessTools.FieldRefAccess<Item, int>("carryWeight");
        private static readonly AccessTools.FieldRef<Item, Character> Thrower = AccessTools.FieldRefAccess<Item, Character>("lastThrownCharacter");

        internal static void Configure(Item cake)
        {
            if (!ItemDatabase.TryGetItem("Item_Coconut", out var coconut) || !coconut.TryGetComponent<Bonkable>(out var coconutBonk))
                throw new InvalidOperationException("The coconut impact settings are unavailable.");

            Weight(cake) = 8;
            cake.mass = 12f;
            cake.totalUses = Bites;
            cake.UIData.hideFuel = false;
            var hunger = cake.GetComponent<Action_RestoreHunger>();
            hunger.restorationAmount = .025f;
            hunger.OnConsumed = false;
            hunger.OnCastFinished = true;
            DestroyImmediate(cake.GetComponent<Action_Consume>());
            var bite = cake.gameObject.AddComponent<Action_ReduceUses>();
            bite.OnCastFinished = true;
            bite.consumeOnFullyUsed = true;
            DestroyImmediate(cake.GetComponent<Action_GiveExtraStamina>());
            var bonk = cake.gameObject.AddComponent<Bonkable>();
            bonk.minBonkVelocity = coconutBonk.minBonkVelocity;
            bonk.decreaseMinVelocityIfRecentlyThrown = coconutBonk.decreaseMinVelocityIfRecentlyThrown;
            bonk.minBonkVelocityThrown = coconutBonk.minBonkVelocityThrown;
            bonk.bonkForce = coconutBonk.bonkForce;
            bonk.bonkRange = coconutBonk.bonkRange;
            bonk.ragdollTime = coconutBonk.ragdollTime;
            bonk.bonk = coconutBonk.bonk;
            var thud = cake.GetComponent<ItemImpactSFX>();
            var coconutThud = coconut.GetComponent<ItemImpactSFX>();
            thud.impact = coconutThud.impact;
            thud.velMult = coconutThud.velMult;
            cake.gameObject.AddComponent<EternalFruitcake>();
            FruitcakeArt.Configure(cake);
        }

        public override void OnInstanceDataSet()
        {
            if (!item) item = GetComponent<Item>();
            if (item.data == null || item.HasData(DataEntryKey.ItemUses)) return;
            var uses = item.GetData<OptionableIntItemData>(DataEntryKey.ItemUses);
            uses.HasData = true;
            uses.Value = Bites;
            item.SetUseRemainingPercentage(1f);
        }

        private void OnCollisionEnter(Collision collision)
        {
            if (photonView.IsMine && item.itemState == ItemState.Ground &&
                collision.relativeVelocity.sqrMagnitude >= ShatterSpeed * ShatterSpeed &&
                (HelperFunctions.GetMask(HelperFunctions.LayerType.TerrainMap) & (1 << collision.gameObject.layer)) != 0)
                PhotonNetwork.Destroy(gameObject);
        }

        [PunRPC]
        private void RPC_WinterFruitcakeBruise(int targetView, PhotonMessageInfo info)
        {
            var target = Character.localCharacter;
            if (!WinterLuggageItems.FruitcakeEnabled || info.Sender != photonView.Controller || !target || !target.photonView.IsMine ||
                target.photonView.ViewID != targetView || !target.IsPlayerControlled) return;
            target.refs.afflictions.AddStatus(CharacterAfflictions.STATUSTYPE.Injury, Injury);
        }

        [HarmonyPatch(typeof(Bonkable), "Bonk")]
        private static class CoconutImpact
        {
            private static bool Prefix(Bonkable __instance, Item ___item, Collision coll,
                out (Character target, float previousHit) __state)
            {
                __state = default;
                if (!WinterLuggageItems.IsFruitcake(___item)) return true;
                if (!WinterLuggageItems.FruitcakeEnabled) return false;
                var target = coll.gameObject.GetComponentInParent<Character>();
                if (!target || !target.IsPlayerControlled || target == Thrower(___item)) return false;
                __state = (target, __instance.lastBonkedTime);
                return true;
            }

            private static void Postfix(Bonkable __instance, Item ___item, (Character target, float previousHit) __state)
            {
                // Bonk only updates the timestamp on a successful hit.
                var target = __state.target;
                if (!target || __instance.lastBonkedTime == __state.previousHit || !___item.photonView.IsMine) return;
                var owner = target.photonView.Owner;
                if (owner != null)
                    ___item.photonView.RPC(nameof(RPC_WinterFruitcakeBruise), owner, target.photonView.ViewID);
            }
        }
    }
}
