using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using ExitGames.Client.Photon;
using HarmonyLib;
using Peak;
using Photon.Pun;
using Photon.Realtime;
using UnityEngine;

namespace PeakWinterEvent
{
    internal sealed class PlacementStage
    {
        private readonly string primary, secondary;
        private FinalAscentCompat.StageInfo stage;
        private bool expedition, secret;
        internal string Key { get; private set; }
        internal string Extra { get; private set; }
        internal bool Waiting => expedition && stage == null && !secret;
        internal bool Scoped => expedition && !Waiting;
        internal Transform Terrain => stage?.Terrain ? stage.Terrain.transform : null;

        internal PlacementStage(string primary, string secondary = null)
        {
            Key = this.primary = primary;
            Extra = this.secondary = secondary;
        }

        internal bool Refresh()
        {
            var next = FinalAscentCompat.Stage;
            bool active = FinalAscentCompat.Active;
            bool nadir = active && MapHandler.ExistsAndInitialized && MapHandler.Instance.inNadir;
            if (stage == next && expedition == active && secret == nadir) return false;
            stage = next;
            expedition = active;
            secret = nadir;
            var suffix = !Scoped ? "" : StagePlacementSave.Marker + (secret ? "nadir" :
                stage.Ordinal.ToString(CultureInfo.InvariantCulture) + "." + stage.Kind);
            Key = primary + suffix;
            if (secondary != null) Extra = secondary + suffix;
            return true;
        }

        internal bool Current => stage == FinalAscentCompat.Stage && expedition == FinalAscentCompat.Active &&
            (!expedition || secret == (MapHandler.ExistsAndInitialized && MapHandler.Instance.inNadir));

        internal Guid Seed(Guid run)
        {
            if (stage == null) return run;
            var bytes = run.ToByteArray();
            int salt = unchecked((stage.Ordinal + 1) * 16777619);
            foreach (char c in stage.Kind) salt = unchecked((salt ^ c) * 16777619);
            for (int i = 0; i < 4; i++) bytes[i] ^= (byte)(salt >> (8 * i));
            return new Guid(bytes);
        }

        internal Vector3 StorePoint(Vector3 world) => Terrain ? Terrain.InverseTransformPoint(world) : world;
        internal Vector3 WorldPoint(Vector3 point) => Terrain ? Terrain.TransformPoint(point) : point;

        internal string Read(Room room, string key)
            => Scoped ? StagePlacementSave.Read(room, key) : room.CustomProperties[key] as string;

        internal bool Publish(Room room, Hashtable values)
        {
            if (!WinterRoom.Store(room, values)) return false;
            if (Scoped) StagePlacementSave.Record(room, values);
            return true;
        }
    }

    [HarmonyPatch(typeof(Quicksave), nameof(Quicksave.SaveNow))]
    internal static class StagePlacementSave
    {
        internal const string Marker = ".tfa.";
        private const int Limit = 4 * 1024 * 1024;
        private static readonly Dictionary<string, string> saved = new Dictionary<string, string>();
        private static readonly Dictionary<string, string> sent = new Dictionary<string, string>();
        private static Room owner;
        private static int authority;
        private static Guid run;
        private static bool loaded, restoreRoom;
        private static float retryAt;
        private static string FileName => Path.Combine(Application.persistentDataPath, "winter-chain-placements.dat");

        private static void Bind(Room room)
        {
            var id = RunManager.Instance.RunId;
            if (owner == room && run == id)
            {
                if (authority != room.MasterClientId) sent.Clear();
                authority = room.MasterClientId;
                return;
            }
            owner = room;
            authority = room.MasterClientId;
            run = id;
            loaded = false;
            restoreRoom = false;
            retryAt = 0;
            saved.Clear();
            sent.Clear();
        }

        private static bool OurKey(string key) => key != null && key.Length < 100 &&
            (key.StartsWith("hiccup.winter.onsen.", StringComparison.Ordinal) ||
             key.StartsWith("hiccup.winter.snowmen.", StringComparison.Ordinal) ||
             key.StartsWith("hiccup.winter.piles.", StringComparison.Ordinal)) &&
            key.Contains(Marker);

        internal static void Record(Room room, Hashtable values)
        {
            Bind(room);
            foreach (var entry in values)
                if (entry.Key is string key && entry.Value is string value) sent[key] = value;
        }

        internal static string Read(Room room, string key)
        {
            var live = room.CustomProperties[key] as string;
            Bind(room);
            if (!PhotonNetwork.IsMasterClient) return live;
            if (live != null && sent.TryGetValue(key, out var queued) && live == queued) sent.Remove(key);
            if (!loaded)
            {
                loaded = true;
                try
                {
                    var wire = Quicksave.Exists ? WinterPileCheckpoint.ReadPayload(FileName, Quicksave.SaveFile.FullName, Limit) : null;
                    if (wire != null)
                    {
                        using var stream = new MemoryStream(Convert.FromBase64String(wire));
                        using var reader = new BinaryReader(stream);
                        if (reader.ReadByte() == 1 && new Guid(reader.ReadBytes(16)) == run)
                        {
                            while (stream.Position < stream.Length)
                            {
                                var name = reader.ReadString();
                                var value = reader.ReadString();
                                if (!OurKey(name) || value.Length > WinterPileState.MaxEncodedLength) throw new IOException("Invalid stage record");
                                saved[name] = value;
                            }
                            restoreRoom = saved.Count > 0;
                        }
                    }
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is FormatException || ex is ArgumentException)
                {
                    saved.Clear();
                    WinterPlugin.Log.LogWarning("Could not restore expedition placements: " + ex.Message);
                }
            }
            if (restoreRoom && Time.unscaledTime >= retryAt) RestoreRoom(room);
            if (live != null) return live;
            if (sent.TryGetValue(key, out var recent)) return recent;
            return saved.TryGetValue(key, out var payload) ? payload : null;
        }

        private static void RestoreRoom(Room room)
        {
            // A replacement host needs earlier camps too, even if nobody has revisited them.
            var batch = new Hashtable();
            int bytes = 0;
            retryAt = Time.unscaledTime + 1f;
            foreach (var entry in saved)
            {
                if (room.CustomProperties.ContainsKey(entry.Key) || sent.ContainsKey(entry.Key)) continue;
                batch[entry.Key] = entry.Value;
                bytes += entry.Key.Length + entry.Value.Length;
                if (bytes < 24000) continue;
                if (!Send()) return;
                batch = new Hashtable();
                bytes = 0;
            }
            restoreRoom = batch.Count != 0 && !Send();

            bool Send()
            {
                if (!WinterRoom.Store(room, batch)) return false;
                foreach (var value in batch) sent[(string)value.Key] = (string)value.Value;
                return true;
            }
        }

        private static void Postfix()
        {
            var room = PhotonNetwork.CurrentRoom;
            if (room == null || !PhotonNetwork.IsMasterClient || !FinalAscentCompat.Active || !RunManager.Instance ||
                !Quicksave.Exists) return;
            Bind(room);
            try
            {
                foreach (var entry in room.CustomProperties)
                    if (entry.Key is string key && OurKey(key) && entry.Value is string value) saved[key] = value;
                foreach (var entry in sent) saved[entry.Key] = entry.Value;
                sent.Clear();
                using var stream = new MemoryStream();
                using var writer = new BinaryWriter(stream);
                writer.Write((byte)1);
                writer.Write(run.ToByteArray());
                foreach (var entry in saved) { writer.Write(entry.Key); writer.Write(entry.Value); }
                WinterPileCheckpoint.WritePayload(FileName, Quicksave.SaveFile.FullName, Convert.ToBase64String(stream.ToArray()));
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            { WinterPlugin.Log.LogWarning("Could not save expedition placements: " + ex.Message); }
        }
    }
}
