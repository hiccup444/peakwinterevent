using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using HarmonyLib;
using Peak;
using UnityEngine;

namespace PeakWinterEvent
{
    [Serializable]
    internal sealed class WinterPileState
    {
        internal const int MaxEncodedLength = 16384;
        private const byte Format = 3;
        public string run;
        public string scene;
        public int revision;
        public int segments;
        public List<Entry> piles = new List<Entry>();

        [Serializable]
        public sealed class Entry
        {
            public int segment;
            public Vector3 position;
            public Vector3 normal;
            public bool taken;
        }

        internal bool TryTake(int index, Func<bool> award)
        {
            if ((uint)index >= piles.Count || piles[index].taken) return false;
            var entry = piles[index];
            entry.taken = true;
            bool accepted = false;
            try { return accepted = award(); }
            finally { if (!accepted) entry.taken = false; }
        }

        internal string Encode()
        {
            using var stream = new MemoryStream();
            using var writer = new BinaryWriter(stream);
            writer.Write(Format);
            writer.Write(Guid.ParseExact(run, "N").ToByteArray());
            writer.Write(scene);
            writer.Write(revision);
            writer.Write((byte)segments);
            writer.Write((ushort)piles.Count);
            foreach (var entry in piles)
            {
                writer.Write((byte)entry.segment);
                writer.Write(entry.taken);
                writer.Write(entry.position.x);
                writer.Write(entry.position.y);
                writer.Write(entry.position.z);
                writer.Write(entry.normal.x);
                writer.Write(entry.normal.y);
                writer.Write(entry.normal.z);
            }
            return Convert.ToBase64String(stream.ToArray());
        }

        internal static WinterPileState Read(string encoded, string run, string scene)
        {
            if (string.IsNullOrEmpty(encoded) || encoded.Length > MaxEncodedLength) return null;
            try
            {
                using var stream = new MemoryStream(Convert.FromBase64String(encoded));
                using var reader = new BinaryReader(stream);
                if (reader.ReadByte() != Format || new Guid(reader.ReadBytes(16)).ToString("N") != run ||
                    reader.ReadString() != scene) return null;
                var state = new WinterPileState { run = run, scene = scene, revision = reader.ReadInt32(), segments = reader.ReadByte() };
                int count = reader.ReadUInt16();
                if (state.revision <= 0 || stream.Length - stream.Position != count * 26) return null;
                var counts = new int[(int)PileRoute.Void + 1];
                for (int i = 0; i < count; i++)
                {
                    var entry = new Entry { segment = reader.ReadByte(), taken = reader.ReadBoolean(),
                        position = new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle()),
                        normal = new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle()) };
                    if (entry.segment >= counts.Length || (state.segments & (1 << entry.segment)) == 0 ||
                        ++counts[entry.segment] > WinterPilePlacement.Capacity(entry.segment) ||
                        !(entry.position.sqrMagnitude < 1e10f) || !(entry.normal.sqrMagnitude < 1.01f) ||
                        !(entry.normal.y >= WinterPilePlacement.MinUp)) return null;
                    state.piles.Add(entry);
                }
                return stream.Position == stream.Length ? state : null;
            }
            catch (Exception e) when (e is IOException || e is FormatException || e is ArgumentException) { return null; }
        }

        // Late joiners need the full layout. Pickups only send the taken bits.
        internal string EncodeTaken()
        {
            using var stream = new MemoryStream();
            using var writer = new BinaryWriter(stream);
            writer.Write(Guid.ParseExact(run, "N").ToByteArray());
            writer.Write(scene);
            writer.Write(revision);
            writer.Write((byte)segments);
            writer.Write((ushort)piles.Count);
            var bits = new byte[(piles.Count + 7) / 8];
            for (int i = 0; i < piles.Count; i++)
                if (piles[i].taken) bits[i >> 3] |= (byte)(1 << (i & 7));
            writer.Write(bits);
            return Convert.ToBase64String(stream.ToArray());
        }

        internal void ApplyTaken(string encoded)
        {
            if (string.IsNullOrEmpty(encoded) || encoded.Length > 512) return;
            try
            {
                using var stream = new MemoryStream(Convert.FromBase64String(encoded));
                using var reader = new BinaryReader(stream);
                if (new Guid(reader.ReadBytes(16)).ToString("N") != run || reader.ReadString() != scene) return;
                int newer = reader.ReadInt32();
                if (newer <= revision || reader.ReadByte() != segments || reader.ReadUInt16() != piles.Count ||
                    stream.Length - stream.Position != (piles.Count + 7) / 8) return;
                var bits = reader.ReadBytes((piles.Count + 7) / 8);
                for (int i = 0; i < piles.Count; i++)
                    if ((bits[i >> 3] & (1 << (i & 7))) != 0) piles[i].taken = true;
                revision = newer;
            }
            catch (Exception e) when (e is IOException || e is FormatException || e is ArgumentException) { }
        }
    }

    [HarmonyPatch(typeof(Quicksave), nameof(Quicksave.SaveNow))]
    internal static class WinterPileCheckpoint
    {
        private static string PathName => Path.Combine(Application.persistentDataPath, "winter-piles-v1.dat");

        private static string Fingerprint(string path)
        {
            using var file = File.OpenRead(path);
            using var hash = SHA256.Create();
            return Convert.ToBase64String(hash.ComputeHash(file));
        }

        private static void Postfix()
        {
            var current = WinterPiles.State;
            if (WinterPiles.Chain.Scoped || WinterPiles.Chain.Waiting || current == null || RunManager.Instance == null ||
                current.run != RunManager.Instance.RunId.ToString("N")) return;
            try
            {
                Write(PathName, Quicksave.SaveFile.FullName, current);
            }
            catch (Exception error) { WinterPlugin.Log.LogWarning("Could not save winter piles: " + error.Message); }
        }

        internal static void Write(string path, string nativeSave, WinterPileState current)
            => WritePayload(path, nativeSave, current.Encode());

        internal static void WritePayload(string path, string nativeSave, string payload)
        {
            File.WriteAllText(path + ".tmp", Fingerprint(nativeSave) + "\n" + payload);
            if (File.Exists(path)) File.Replace(path + ".tmp", path, null);
            else File.Move(path + ".tmp", path);
        }

        internal static WinterPileState Read(string path, string nativeSave, string run, string scene)
            => WinterPileState.Read(ReadPayload(path, nativeSave, WinterPileState.MaxEncodedLength), run, scene);

        internal static string ReadPayload(string path, string nativeSave, int maxLength)
        {
            if (!File.Exists(path) || !File.Exists(nativeSave) ||
                new FileInfo(path).Length > maxLength + 64) return null;
            var lines = File.ReadAllLines(path);
            return lines.Length == 2 && lines[0] == Fingerprint(nativeSave) ? lines[1] : null;
        }

        internal static WinterPileState Load(string run, string scene)
        {
            try
            {
                return Quicksave.Exists ? Read(PathName, Quicksave.SaveFile.FullName, run, scene) : null;
            }
            catch (Exception error)
            {
                WinterPlugin.Log.LogWarning("Could not read winter piles: " + error.Message);
                return null;
            }
        }
    }
}
