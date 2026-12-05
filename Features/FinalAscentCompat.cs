using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using BepInEx.Bootstrap;
using HarmonyLib;
using UnityEngine;

namespace PeakWinterEvent
{
    internal static class FinalAscentCompat
    {
        internal const string PluginId = "com.CptPICHU.peak.truefinalascent";

        internal sealed class StageInfo
        {
            internal string Kind;
            internal int Ordinal;
            internal GameObject Root, Terrain, Campfire;
            internal Vector3 Offset;
            internal MapHandler.MapSegment Segment;
        }

        private static Func<bool> inRun, built, ownsWind;
        private static Func<object> current;
        private static Func<IEnumerable> itinerary;
        private static FieldInfo kind, ordinal, group, withinGroup, mod, terrain, root, fire, biome;
        private static AccessTools.FieldRef<int> generation;
        private static PropertyInfo offset;
        private static readonly Dictionary<object, StageInfo> stages = new Dictionary<object, StageInfo>();
        private static readonly List<StageInfo> ordered = new List<StageInfo>();
        private static readonly AccessTools.FieldRef<MapHandler.MapSegment, GameObject> parentOf =
            AccessTools.FieldRefAccess<MapHandler.MapSegment, GameObject>("_segmentParent");
        private static readonly AccessTools.FieldRef<MapHandler.MapSegment, GameObject> campOf =
            AccessTools.FieldRefAccess<MapHandler.MapSegment, GameObject>("_segmentCampfire");
        private static readonly AccessTools.FieldRef<MapHandler.MapSegment, Biome.BiomeType> biomeOf =
            AccessTools.FieldRefAccess<MapHandler.MapSegment, Biome.BiomeType>("_biome");
        private static int frame = -1, lastGeneration = -1;
        private static MapHandler map;
        private static bool running;
        private static StageInfo stage;

        internal static bool Active { get { Refresh(); return running; } }
        internal static bool OwnsWind => ownsWind?.Invoke() ?? false;
        internal static StageInfo Stage { get { Refresh(); return stage; } }
        internal static IReadOnlyList<StageInfo> Stages { get { Refresh(); return ordered; } }

        internal static void Attach()
        {
            if (!Chainloader.PluginInfos.TryGetValue(PluginId, out var plugin) || !plugin.Instance) return;
            try
            {
                var assembly = plugin.Instance.GetType().Assembly;
                Type T(string name) => assembly.GetType("TrueFinalAscent." + name, true);
                Func<bool> Getter(string type, string name) =>
                    (Func<bool>)AccessTools.PropertyGetter(T(type), name).CreateDelegate(typeof(Func<bool>));
                var segments = T("FinalAscentSegments");
                var info = T("FinalAscentStage");
                FieldInfo Field(Type type, string name) => AccessTools.Field(type, name) ?? throw new MissingFieldException(type.FullName, name);
                kind = Field(info, "Kind");
                ordinal = Field(info, "Ordinal");
                group = Field(info, "SegmentIndex");
                withinGroup = Field(info, "ChainIndex");
                mod = Field(info, "Mod");
                root = Field(info, "Root");
                terrain = Field(info, "Terrain");
                fire = Field(info, "Campfire");
                biome = Field(info, "Type");
                offset = AccessTools.Property(info, "Offset") ?? throw new MissingMemberException(info.FullName, "Offset");
                generation = AccessTools.StaticFieldRefAccess<int>(Field(segments, "BuildGeneration"));
                current = (Func<object>)AccessTools.PropertyGetter(segments, "CurrentStage").CreateDelegate(typeof(Func<object>));
                itinerary = (Func<IEnumerable>)AccessTools.Method(segments, "AllStages").CreateDelegate(typeof(Func<IEnumerable>));
                ownsWind = Getter("FinalAscentWindStormQuiet", "Hushed");
                built = Getter("FinalAscentBuilder", "Done");
                inRun = Getter("Api.TfaBiomes", "IsFinalAscentRun");
            }
            catch (Exception ex)
            {
                inRun = null;
                ownsWind = null;
                WinterPlugin.Log.LogWarning("TrueFinalAscent stage integration unavailable: " + ex.Message);
            }
        }

        private static void Refresh()
        {
            if (inRun == null || frame == Time.frameCount) return;
            frame = Time.frameCount;
            running = inRun();
            stage = null;
            if (!running || !built() || !MapHandler.ExistsAndInitialized)
            {
                if (ordered.Count != 0) ForgetStages();
                return;
            }
            var handler = MapHandler.Instance;
            int revision = generation();
            if (handler != map || revision != lastGeneration)
            {
                ForgetStages();
                map = handler;
                lastGeneration = revision;
                foreach (var raw in itinerary())
                {
                    if (raw == null || mod.GetValue(raw) != null || stages.ContainsKey(raw)) continue;
                    var ground = (GameObject)terrain.GetValue(raw);
                    var anchor = (GameObject)root.GetValue(raw);
                    if (!ground || !anchor || ground.scene != handler.gameObject.scene) continue;
                    int number = (int)ordinal.GetValue(raw);
                    if (number < 0) number = (int)group.GetValue(raw) * 16 + (int)withinGroup.GetValue(raw);
                    var camp = (GameObject)fire.GetValue(raw);
                    // Several TFA camps can share a segment. Leave the original alone.
                    var segment = new MapHandler.MapSegment();
                    biomeOf(segment) = (Biome.BiomeType)biome.GetValue(raw);
                    parentOf(segment) = ground;
                    campOf(segment) = camp;
                    var info = new StageInfo { Kind = kind.GetValue(raw).ToString(), Ordinal = number, Offset = (Vector3)offset.GetValue(raw),
                        Terrain = ground, Root = anchor, Campfire = camp, Segment = segment };
                    ordered.Add(info);
                    stages.Add(raw, info);
                }
            }
            if (handler.inNadir || MapHandler.CurrentSegmentNumber == Segment.Peak) return;
            var active = current();
            if (active != null) stages.TryGetValue(active, out stage);
        }

        private static void ForgetStages()
        {
            stages.Clear();
            ordered.Clear();
            map = null;
            lastGeneration = -1;
        }

        internal static void Clear()
        {
            ForgetStages();
            frame = -1;
            stage = null;
            running = false;
        }
    }
}
