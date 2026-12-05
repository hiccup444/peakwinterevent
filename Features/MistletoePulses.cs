using System;
using System.Collections.Generic;
using ExitGames.Client.Photon;
using Photon.Pun;
using Photon.Realtime;

namespace PeakWinterEvent
{
    internal static partial class MistletoeItem
    {
        private const int PerPacket = 32;
        private static readonly List<(MistletoeSprig sprig, int first, int second)> queued =
            new List<(MistletoeSprig, int, int)>();
        private static readonly RaiseEventOptions others = new RaiseEventOptions { Receivers = ReceiverGroup.Others };
        private static int pulseTick;

        internal static void FlushPulses()
        {
            if (queued.Count == 0) return;
            try
            {
                var room = PhotonNetwork.CurrentRoom;
                if (room == null || !ReferenceEquals(room, activeRoom) || !PhotonNetwork.IsMasterClient) return;
                SendBatches();
            }
            finally { queued.Clear(); }
        }

        private static void SendBatches()
        {
            for (int start = 0; start < queued.Count; start += PerPacket)
            {
                int count = Math.Min(PerPacket, queued.Count - start);
                var ids = new byte[count * 16];
                var scouts = new int[count * 2];
                for (int i = 0; i < count; i++)
                {
                    var pulse = queued[start + i];
                    pulse.sprig.Id.TryWriteBytes(new Span<byte>(ids, i * 16, 16));
                    scouts[i * 2] = pulse.first;
                    scouts[i * 2 + 1] = pulse.second;
                }
                PhotonNetwork.RaiseEvent(HealEvent, new object[] { pulseTick, activeScope, ids, scouts }, others, SendOptions.SendReliable);
            }
        }

        private static void ReadPulses(int tick, object[] data)
        {
            if (!(data[1] is string scope) || scope != activeScope ||
                !(data[2] is byte[] ids) || !(data[3] is int[] scouts) || ids.Length == 0 ||
                ids.Length > PerPacket * 16 || ids.Length % 16 != 0 || scouts.Length != ids.Length / 8) return;
            for (int i = 0; i < scouts.Length / 2; i++)
            {
                var id = new Guid(new ReadOnlySpan<byte>(ids, i * 16, 16));
                if (mounts.TryGetValue(id, out var sprig) && sprig) sprig.Receive(tick, scouts[i * 2], scouts[i * 2 + 1]);
            }
        }
    }
}
