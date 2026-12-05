using System;
using System.Collections;
using System.Collections.Generic;
using HarmonyLib;
using Photon.Pun;
using UnityEngine;
using Zorro.Core;

namespace PeakWinterEvent
{
    internal sealed class GingerbreadScout : ItemComponent
    {
        [SerializeField] private MeshRenderer biscuit;
        [SerializeField] private MeshFilter cutter;
        private Material icing;
        private static Item template;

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
            template = cookie;
        }

        internal static bool IsCookie(Item item) => template && item && item.itemID == template.itemID;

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
            if (GingerbreadLook.Read(item.data, out var look)) Dress(look);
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
            if (GingerbreadLook.Read(item.data, out var look)) Dress(look);
        }

        private void InitializeLook()
        {
            // PEAK sets saved item data before Start on equip.
            if (GingerbreadLook.Read(item.data, out var look)) { Dress(look); return; }
            if (!photonView.IsMine || !PhotonNetwork.InRoom) return;
            item.GetData<IntItemData>(DataEntryKey.CookedAmount);
            look = Pick(item.data.guid);
            look.Store(item.data);
            Dress(look);
            ForceSync();
        }

        public override void OnInstanceDataSet()
        {
            if (!item) item = GetComponent<Item>();
            if (GingerbreadLook.Read(item.data, out var look)) Dress(look);
        }

        private void Dress(GingerbreadLook look)
        {
            if (!icing) icing = biscuit.material;
            cutter.sharedMesh = GingerbreadStamp.ShapeFor(look);
            icing.SetTexture("_BaseTexture", GingerbreadStamp.AlbedoFor(look));
            item.UIData.icon = GingerbreadStamp.IconFor(look);
        }

        private void OnDestroy() { if (icing) UnityEngine.Object.Destroy(icing); }

        [HarmonyPatch(typeof(Player), nameof(Player.AddItem))]
        private static class InventoryEntry
        {
            private static void Prefix(ushort itemID, ref ItemInstanceData instanceData)
            {
                if (!template || itemID != template.itemID || !PhotonNetwork.IsMasterClient ||
                    GingerbreadLook.Read(instanceData, out _)) return;
                if (instanceData == null)
                {
                    instanceData = new ItemInstanceData(Guid.NewGuid());
                    ItemInstanceDataHandler.AddInstanceData(instanceData);
                }
                Pick(instanceData.guid).Store(instanceData);
            }
        }

        [HarmonyPatch(typeof(InventoryItemUI), nameof(InventoryItemUI.SetItem))]
        private static class SlotIcon
        {
            private static void Postfix(InventoryItemUI __instance, ItemSlot slot)
            {
                if (!__instance.isBackpack && IsCookie(slot?.prefab) && GingerbreadLook.Read(slot.data, out var look))
                    __instance.icon.texture = GingerbreadStamp.IconFor(look);
            }
        }

        [HarmonyPatch(typeof(BackpackWheelSlice), "SetItemIcon")]
        private static class BackpackIcon
        {
            private static void Postfix(BackpackWheelSlice __instance, Item iconHolder, ItemInstanceData itemInstanceData)
            {
                if (IsCookie(iconHolder) && GingerbreadLook.Read(itemInstanceData, out var look))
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
