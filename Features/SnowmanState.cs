using System;
using System.IO;
using HarmonyLib;
using Peak;
using UnityEngine;

namespace PeakWinterEvent
{
    internal sealed class SnowmanState
    {
        internal const int Routes = 9;
        internal const int MaxLength = 512;
        internal readonly Guid Run;
        internal readonly string Scene;
        internal int Revision = 1;
        internal int Generated, Placed, Broken, Pending;
        internal readonly Vector3[] Positions = new Vector3[Routes];
        internal readonly ushort[] Rewards = new ushort[Routes];

        internal SnowmanState(Guid run, string scene) { Run = run; Scene = scene; }

        internal void Place(int route, bool found, Vector3 point)
        {
            Generated |= 1 << route;
            if (found)
            {
                Placed |= 1 << route;
                Positions[route] = point;
            }
            Revision++;
        }

        internal bool Break(int route, ushort? reward)
        {
            int bit = 1 << route;
            if ((Placed & bit) == 0 || (Broken & bit) != 0) return false;
            Broken |= bit;
            if (reward.HasValue)
            {
                Pending |= bit;
                Rewards[route] = reward.Value;
            }
            Revision++;
            return true;
        }

        internal string Encode()
        {
            using var data = new MemoryStream();
            using var w = new BinaryWriter(data);
            w.Write((byte)1);
            w.Write(Run.ToByteArray());
            w.Write(Scene);
            w.Write(Revision);
            w.Write((ushort)Generated);
            w.Write((ushort)Placed);
            w.Write((ushort)Broken);
            w.Write((ushort)Pending);
            for (int i = 0; i < Routes; i++)
            {
                if ((Placed & (1 << i)) == 0) continue;
                w.Write(Positions[i].x);
                w.Write(Positions[i].y);
                w.Write(Positions[i].z);
                if ((Pending & (1 << i)) != 0) w.Write(Rewards[i]);
            }
            return Convert.ToBase64String(data.ToArray());
        }

        internal static SnowmanState Read(string payload, Guid run, string scene)
        {
            if (string.IsNullOrEmpty(payload) || payload.Length > MaxLength) return null;
            try
            {
                using var data = new MemoryStream(Convert.FromBase64String(payload));
                using var r = new BinaryReader(data);
                if (r.ReadByte() != 1 || new Guid(r.ReadBytes(16)) != run || r.ReadString() != scene) return null;
                var s = new SnowmanState(run, scene) { Revision = r.ReadInt32(), Generated = r.ReadUInt16(),
                    Placed = r.ReadUInt16(), Broken = r.ReadUInt16(), Pending = r.ReadUInt16() };
                if (s.Revision <= 0 || s.Generated >= 1 << Routes || (s.Placed & ~s.Generated) != 0 ||
                    (s.Broken & ~s.Placed) != 0 || (s.Pending & ~s.Broken) != 0) return null;
                for (int i = 0; i < Routes; i++)
                {
                    if ((s.Placed & (1 << i)) == 0) continue;
                    s.Positions[i] = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
                    if (!(s.Positions[i].sqrMagnitude < 1e10f)) return null;
                    if ((s.Pending & (1 << i)) != 0) s.Rewards[i] = r.ReadUInt16();
                }
                return data.Position == data.Length ? s : null;
            }
            catch (Exception error) when (error is IOException || error is ArgumentException || error is FormatException) { return null; }
        }
    }

    [HarmonyPatch(typeof(Quicksave), nameof(Quicksave.SaveNow))]
    internal static class SnowmanCheckpoint
    {
        private static string FileName => Path.Combine(Application.persistentDataPath, "winter-snowmen-v1.dat");
        private static void Postfix()
        {
            var s = WinterSnowmen.State;
            if (WinterSnowmen.Chain.Scoped || WinterSnowmen.Chain.Waiting || s == null || !RunManager.Instance || RunManager.Instance.RunId != s.Run) return;
            try { WinterPileCheckpoint.WritePayload(FileName, Quicksave.SaveFile.FullName, s.Encode()); }
            catch (Exception ex) { WinterPlugin.Log.LogWarning("Could not save winter snowmen: " + ex.Message); }
        }

        internal static SnowmanState Load(Guid run, string scene)
        {
            try
            {
                return Quicksave.Exists ? SnowmanState.Read(WinterPileCheckpoint.ReadPayload(FileName,
                    Quicksave.SaveFile.FullName, SnowmanState.MaxLength), run, scene) : null;
            }
            catch (Exception ex) { WinterPlugin.Log.LogWarning("Could not read winter snowmen: " + ex.Message); return null; }
        }
    }
}
