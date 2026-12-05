using System;
using ExitGames.Client.Photon;
using Photon.Pun;
using Photon.Realtime;
using UnityEngine;
using Object = UnityEngine.Object;

namespace PeakWinterEvent
{
    internal static partial class CapybaraSprings
    {
        private const byte FruitPickup = 182;
        private static int harvested;
        private static CapybaraFruit[] fruit = Array.Empty<CapybaraFruit>();

        private static void PlaceFruit()
        {
            if (!ItemDatabase.TryGetItem("Winterberry Yellow", out var berry)) return;
            var art = berry.transform.Find("Yuzu Berry");
            if (!art) return;
            fruit = new CapybaraFruit[2];
            var animals = Pool.GetComponentsInChildren<Capybara>();
            Array.Sort(animals, (a, b) => string.CompareOrdinal(a.name, b.name));
            int slot = 0;
            foreach (var animal in animals)
            {
                var perch = animal.transform.Find("Winterberry perch");
                if (!perch || slot == fruit.Length) continue;
                var holder = new GameObject(berry.UIData.itemName);
                holder.transform.SetPositionAndRotation(perch.position + Vector3.up * .1f, perch.rotation);
                holder.transform.SetParent(Pool.transform, true);
                var model = Object.Instantiate(art.gameObject, holder.transform, false);
                var pickup = holder.AddComponent<CapybaraFruit>();
                pickup.Setup(slot, berry, model);
                fruit[slot++] = pickup;
            }
            UpdateFruit();
        }

        private static void UpdateFruit()
        {
            for (int i = 0; i < fruit.Length; i++)
                if (fruit[i]) fruit[i].gameObject.SetActive((harvested & (1 << (route * 2 + i))) == 0);
        }

        internal static void PickFruit(int slot, Character scout)
        {
            if (!scout || !scout.photonView.IsMine || !PhotonNetwork.InRoom || !chain.Current) return;
            if (PhotonNetwork.IsMasterClient) GiveFruit(slot, scout);
            else PhotonNetwork.RaiseEvent(FruitPickup, new object[] { chain.Key, run.ToString("N"), route, slot, scout.photonView.ViewID },
                new RaiseEventOptions { Receivers = ReceiverGroup.MasterClient }, SendOptions.SendReliable);
        }

        private static void ReceivePickup(EventData e)
        {
            if (e.Code != FruitPickup || !PhotonNetwork.IsMasterClient || !(e.CustomData is object[] p) ||
                p.Length != 5 || !chain.Current || !Equals(p[0], chain.Key) || !Equals(p[1], run.ToString("N")) ||
                !Equals(p[2], route) || !(p[3] is int slot) || !(p[4] is int id)) return;
            var view = PhotonView.Find(id);
            if (view && view.OwnerActorNr == e.Sender && view.TryGetComponent<Character>(out var scout))
                GiveFruit(slot, scout);
        }

        private static void GiveFruit(int slot, Character scout)
        {
            var room = PhotonNetwork.CurrentRoom;
            if (room == null || !PhotonNetwork.IsMessageQueueRunning || !scout.player || scout.data.dead ||
                !RunManager.Instance || RunManager.Instance.RunId != run) return;
            ReadRoom(room);
            if (route < 0 || (uint)slot >= fruit.Length || !fruit[slot] || !fruit[slot].isActiveAndEnabled) return;
            var segment = PileRoutes.ActiveSegment(scene, out var stage);
            if (segment == null || PileRoutes.Resolve(stage, segment.biome, true) != route) return;
            var berry = fruit[slot];
            int bit = 1 << (route * 2 + slot);
            if ((harvested & bit) != 0 || (scout.Center - berry.Center()).sqrMagnitude > 16f ||
                !berry.IsInteractible(scout) || !scout.player.AddItem(berry.ItemID, null, out var inventorySlot)) return;
            harvested |= bit;
            berry.gameObject.SetActive(false);
            dirty = true;
            Publish();
            scout.refs.view.RPC("OnPickupAccepted", scout.player.photonView.Owner, inventorySlot.itemSlotID);
        }
    }

    internal sealed class CapybaraFruit : MonoBehaviour, IInteractible
    {
        private int slot;
        private Item item;
        private Renderer[] parts;
        private MaterialPropertyBlock highlight;
        internal ushort ItemID => item.itemID;

        internal void Setup(int index, Item prefab, GameObject model)
        {
            slot = index;
            item = prefab;
            parts = model.GetComponentsInChildren<Renderer>();
        }

        public bool IsInteractible(Character scout) => isActiveAndEnabled && scout && scout.player && scout.player.HasEmptySlot(ItemID);
        public void Interact(Character scout)
        {
            if (isActiveAndEnabled) CapybaraSprings.PickFruit(slot, scout);
        }
        public string GetName() => item.GetName();
        public string GetInteractionText() => item.GetInteractionText();
        public Transform GetTransform() => transform;
        public Vector3 Center() => parts[0].bounds.center;
        public void HoverEnter() => Highlight(1f);
        public void HoverExit() => Highlight(0f);

        private void Highlight(float value)
        {
            highlight ??= new MaterialPropertyBlock();
            foreach (var part in parts)
            {
                part.GetPropertyBlock(highlight);
                highlight.SetFloat(Item.PROPERTY_INTERACTABLE, value);
                part.SetPropertyBlock(highlight);
            }
        }
    }
}
