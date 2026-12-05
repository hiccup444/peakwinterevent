using ExitGames.Client.Photon;
using Photon.Pun;
using Photon.Realtime;
using System;

namespace PeakWinterEvent
{
    internal static class WinterRoom
    {
        internal static bool Store(Room room, Hashtable snapshot)
        {
            if (!PhotonNetwork.OfflineMode) return room.SetCustomProperties(snapshot);
            // Solo has no peers. The normal setter wakes every room listener on the main thread.
            foreach (var entry in snapshot) room.CustomProperties[entry.Key] = entry.Value;
            return true;
        }
    }

    internal sealed class ReceiptChanges : IInRoomCallbacks
    {
        private readonly string prefix;
        private bool watching;
        internal bool Dirty;

        internal ReceiptChanges(string prefix) => this.prefix = prefix;

        internal void Watch(bool enable)
        {
            if (watching == enable) return;
            watching = enable;
            Dirty = true;
            if (enable) PhotonNetwork.AddCallbackTarget(this);
            else PhotonNetwork.RemoveCallbackTarget(this);
        }

        public void OnRoomPropertiesUpdate(Hashtable changes)
        {
            if (Dirty) return;
            foreach (var entry in changes)
                if (entry.Key is string key && key.StartsWith(prefix, StringComparison.Ordinal))
                {
                    Dirty = true;
                    return;
                }
        }

        public void OnPlayerEnteredRoom(Photon.Realtime.Player player) { }
        public void OnPlayerLeftRoom(Photon.Realtime.Player player) { }
        public void OnPlayerPropertiesUpdate(Photon.Realtime.Player player, Hashtable changes) { }
        public void OnMasterClientSwitched(Photon.Realtime.Player player) { }
    }
}
