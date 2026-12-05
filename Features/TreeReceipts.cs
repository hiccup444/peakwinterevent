using System;
using System.Collections.Generic;
using ExitGames.Client.Photon;
using Photon.Realtime;

namespace PeakWinterEvent
{
    internal static class TreeReceipts
    {
        internal static string Key(Guid run, int view, int index) =>
            "hiccup.winter.tree.v1/" + run.ToString("N") + "/" + view + "/" + index;

        internal static string Claim(int actor, Guid item) => actor + "/" + item.ToString("N");

        internal static void TryClaim(Room room, string key, int actor, Guid item, bool needed)
        {
            if (needed && actor > 0 && item != Guid.Empty && Equals(room.CustomProperties[key], string.Empty))
                SetIfUnchanged(room, key, string.Empty, Claim(actor, item));
        }

        private static void SetIfUnchanged(Room room, string key, string expected, string next) =>
            room.SetCustomProperties(new Hashtable { [key] = next }, new Hashtable { [key] = expected });

        internal static void Advance(Room room, string key, bool ownsTree, bool filled, Func<bool> insert,
            Func<Guid, bool> spend, HashSet<string> consumed)
        {
            if (!(room.CustomProperties[key] is string receipt) || receipt.Length == 0) return;
            bool settled = receipt[0] == '!';
            bool confirmed = settled || receipt[0] == '+';
            if (settled && (!ownsTree || filled)) return;
            int separator = receipt.IndexOf('/');
            int start = confirmed ? 1 : 0;
            if (separator <= start || !int.TryParse(receipt.Substring(start, separator - start), out int actor) || actor <= 0 ||
                !Guid.TryParseExact(receipt.Substring(separator + 1), "N", out var item) || item == Guid.Empty) return;

            // A new host can finish hanging an ornament from this receipt.
            if (ownsTree && (filled || insert()) && !confirmed) SetIfUnchanged(room, key, receipt, "+" + receipt);
            // Spend the ornament once its confirmation comes back from the room.
            if (confirmed && !settled && (consumed.Contains(key) || spend(item)))
            {
                consumed.Add(key);
                SetIfUnchanged(room, key, receipt, "!" + receipt.Substring(1));
            }
        }
    }
}
