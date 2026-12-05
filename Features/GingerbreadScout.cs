using System;
using System.Collections;
using System.Collections.Generic;
using HarmonyLib;
using Photon.Pun;
using PEAKLib.Items;
using UnityEngine;
using Zorro.Core;

namespace PeakWinterEvent
{
    internal sealed class GingerbreadScout : ModItemComponent
    {
        [SerializeField] private MeshRenderer biscuit;
        [SerializeField] private MeshFilter cutter;
        private static GingerbreadScout template;

        internal static void Configure(Item cookie)
        {
            var model = cookie.transform.Find("TrailMix");
            var filter = model.GetComponent<MeshFilter>();
            var collider = model.GetComponent<MeshCollider>();
            var visual = cookie.gameObject.AddComponent<GingerbreadScout>();
            visual.biscuit = model.GetComponent<MeshRenderer>();
            visual.cutter = filter;
            model.localPosition = new Vector3(0f, .18f, .12f);
            model.localRotation = Quaternion.identity;
            model.localScale = Vector3.one;
            filter.sharedMesh = GingerbreadStamp.ShapeFor(GingerbreadLook.Default);
            collider.sharedMesh = GingerbreadStamp.Shape;
            visual.biscuit.sharedMaterials = new[] { GingerbreadStamp.BiscuitMaterial(visual.biscuit.sharedMaterial.shader) };
            cookie.UIData.icon = GingerbreadStamp.IconFor(GingerbreadLook.Default);
            cookie.UIData.hasAltIcon = cookie.UIData.hasColorBlindIcon = false;
            cookie.GetComponent<Action_RestoreHunger>().restorationAmount = .15f;
            UnityEngine.Object.DestroyImmediate(cookie.GetComponent<Action_GiveExtraStamina>());
            visual.item = cookie;
            template = visual;
        }

        internal static bool IsCookie(Item item) => template && item && item.itemID == template.item.itemID;

        private static GingerbreadLook Pick(Guid id)
        {
            var catalog = Singleton<Customization>.Instance;
            if (!catalog || !GameHandler.Initialized || !PhotonNetwork.InRoom) return GingerbreadLook.Default;
            var roster = new List<Photon.Realtime.Player>();
            foreach (var player in PhotonNetwork.PlayerList)
                if (player != null && !player.IsInactive) roster.Add(player);
            if (roster.Count == 0) return GingerbreadLook.Default;
            var scout = roster[new System.Random(id.GetHashCode()).Next(roster.Count)];
            var service = GameHandler.GetService<PersistentPlayerDataService>();
            return GingerbreadLook.From(service?.GetPlayerData(scout)?.customizationData, catalog);
        }

        private void Start()
        {
            if (!item) item = GetComponent<Item>();
            if (ReadLook(out var look)) Dress(look);
            if (!PhotonNetwork.InRoom) return;
            if (!Singleton<Customization>.Instance || !GameHandler.Initialized) StartCoroutine(WaitForWardrobe());
            else InitializeLook();
        }

        private IEnumerator WaitForWardrobe()
        {
            var delay = new WaitForSecondsRealtime(.2f);
            float timeout = Time.realtimeSinceStartup + 3f;
            while ((!Singleton<Customization>.Instance || !GameHandler.Initialized) && Time.realtimeSinceStartup < timeout)
                yield return delay;
            InitializeLook();
            while (!Singleton<Customization>.Instance && PhotonNetwork.InRoom) yield return delay;
            if (ReadLook(out var look)) Dress(look);
        }

        private void InitializeLook()
        {
            // PEAK sets saved item data before Start on equip.
            if (ReadLook(out var look)) { Dress(look); return; }
            if (!photonView.IsMine || !PhotonNetwork.InRoom) return;
            item.GetData<IntItemData>(DataEntryKey.CookedAmount);
            look = Pick(item.data.guid);
            SetRawModItemData(look.Pack());
            Dress(look);
            ForceSync();
        }

        public override void OnInstanceDataSet()
        {
            if (!item) item = GetComponent<Item>();
            if (ReadLook(out var look)) Dress(look);
        }

        private bool ReadLook(out GingerbreadLook look)
        {
            look = GingerbreadLook.Default;
            return item.data != null && TryGetRawModItemData(out var bytes) && GingerbreadLook.Unpack(bytes, out look);
        }

        private static bool SlotLook(ItemInstanceData data, out GingerbreadLook look, bool assign = false)
        {
            look = GingerbreadLook.Default;
            if (!template || data == null) return false;
            // Inventory slots have data but no live ItemComponent for PEAKLib to read.
            var cookie = template.item;
            var previous = cookie.data;
            cookie.data = data;
            try
            {
                if (template.ReadLook(out look)) return true;
                if (!assign) return false;
                look = Pick(data.guid);
                template.SetRawModItemData(look.Pack());
                return true;
            }
            finally { cookie.data = previous; }
        }

        private void Dress(GingerbreadLook look) => GingerbreadStamp.Dress(look, item, cutter, biscuit);

        [HarmonyPatch(typeof(Player), nameof(Player.AddItem))]
        private static class InventoryEntry
        {
            private static void Prefix(ushort itemID, ref ItemInstanceData instanceData)
            {
                if (!template || itemID != template.item.itemID || !PhotonNetwork.IsMasterClient) return;
                if (instanceData == null)
                {
                    instanceData = new ItemInstanceData(Guid.NewGuid());
                    ItemInstanceDataHandler.AddInstanceData(instanceData);
                }
                SlotLook(instanceData, out _, assign: true);
            }
        }

        [HarmonyPatch(typeof(InventoryItemUI), nameof(InventoryItemUI.SetItem))]
        private static class SlotIcon
        {
            private static void Postfix(InventoryItemUI __instance, ItemSlot slot)
            {
                if (!__instance.isBackpack && IsCookie(slot?.prefab) && SlotLook(slot.data, out var look))
                    __instance.icon.texture = GingerbreadStamp.IconFor(look);
            }
        }

        [HarmonyPatch(typeof(BackpackWheelSlice), nameof(BackpackWheelSlice.SetItemIcon))]
        private static class BackpackIcon
        {
            private static void Postfix(BackpackWheelSlice __instance, Item iconHolder, ItemInstanceData itemInstanceData)
            {
                if (IsCookie(iconHolder) && SlotLook(itemInstanceData, out var look))
                    __instance.image.texture = GingerbreadStamp.IconFor(look);
            }
        }

        internal static void Reset()
        {
            template = null;
            GingerbreadStamp.Reset();
        }

        internal static void ClearSession() => GingerbreadStamp.ClearSession();
    }
}
