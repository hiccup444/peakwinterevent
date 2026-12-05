using Photon.Pun;

namespace PeakWinterEvent
{
    internal static class WinterItemUse
    {
        internal static void ConsumeNow(Item item)
        {
            // Run the consume actions now, before a slot switch can destroy the held item.
            var consume = item.ConsumeDelayed(ignoreActions: item.consuming);
            if (consume.MoveNext()) item.StartCoroutine(consume);
        }

        internal static bool CollectPacked(Item item)
        {
            if (!PhotonNetwork.IsMasterClient || item.itemState != ItemState.InBackpack ||
                item.data == null || !item.backpackReference.IsSome) return false;
            var (index, pack) = item.backpackReference.Value;
            if (!pack.view) return false;
            var data = pack.type == BackpackReference.BackpackType.Equipped
                ? pack.view.GetComponent<Character>()?.player?.backpackSlot?.data
                : pack.view.GetComponent<Backpack>()?.data;
            if (data == null || !data.TryGetDataEntry<BackpackData>(DataEntryKey.BackpackData, out var contents) ||
                contents?.itemSlots == null || index >= contents.itemSlots.Length) return false;
            var slot = contents.itemSlots[index];
            // EmptyOut leaves the old item data in the slot.
            if (slot == null || !slot.prefab || slot.prefab.itemID != item.itemID ||
                slot.data?.guid != item.data.guid || !pack.GetVisuals()) return false;
            item.ClearDataFromBackpack();
            return true;
        }

        internal static bool CollectDrop(Item item)
        {
            if (!item.photonView.IsMine) return false;
            ConsumeNow(item);
            // Consume hides dropped items but leaves their Photon views alive.
            if (item) PhotonNetwork.Destroy(item.gameObject);
            return true;
        }
    }
}
