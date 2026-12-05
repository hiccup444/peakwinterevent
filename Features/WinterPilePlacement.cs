using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace PeakWinterEvent
{
    internal sealed class WinterPilePlacement
    {
        internal const int PerRegion = OmittedGameData.PilePlacement.CountPerRegion;
        internal const float MinUp = OmittedGameData.PilePlacement.MinUp;
        private const float Spacing = OmittedGameData.PilePlacement.Spacing;
        private static readonly Quaternion Incline = OmittedGameData.PilePlacement.Incline;
        private static readonly Vector3[] Centers = OmittedGameData.PilePlacement.Centers;
        private static readonly float[] Lengths = OmittedGameData.PilePlacement.Lengths;
        private readonly System.Random random;
        private readonly Vector3 center, right, lengthAxis, ray;
        private readonly Scene scene;
        private readonly int segment;
        private readonly Transform tropicalRock;
        private readonly bool includeWinterTropicsRock;
        private readonly ExpandedPilePlacement expanded;
        private int attempts, misses;

        internal readonly List<WinterPileState.Entry> Piles = new List<WinterPileState.Entry>(PerRegion);

        internal WinterPilePlacement(Scene scene, Transform map, int segment, Guid run)
            : this(scene, map, segment, run, true) { }

        internal WinterPilePlacement(Scene scene, Transform map, int segment, Guid run, bool useHistoricalSurfaces)
        {
            this.scene = scene;
            this.segment = segment;
            random = new System.Random(BitConverter.ToInt32(run.ToByteArray(), 0) ^ segment);
            var stage = FinalAscentCompat.Stage;
            if (segment >= Centers.Length || stage != null)
            {
                expanded = new ExpandedPilePlacement(scene, map, (PileRoute)segment, random, Piles, stage, useHistoricalSurfaces);
                return;
            }
            if (segment == 1 && useHistoricalSurfaces) tropicalRock = map.Find("Biome_2/Tropics");
            includeWinterTropicsRock = segment == 1 && !useHistoricalSurfaces;
            center = map.TransformPoint(Centers[segment]);
            right = map.TransformVector(Vector3.right * OmittedGameData.PilePlacement.Width);
            lengthAxis = map.TransformVector(Incline * Vector3.up * Lengths[segment]);
            ray = map.TransformDirection(Incline * Vector3.forward);
        }

        // The event scatters piles from a tilted rectangle above the route.
        internal bool Advance()
        {
            if (expanded != null) return expanded.Advance();
            float until = Time.realtimeSinceStartup + 0.0015f;
            for (int i = 0; i < 192; i++)
            {
                if (Piles.Count == PerRegion || attempts >= 25000 || misses >= 5000) return true;
                if ((i & 15) == 0 && i > 0 && Time.realtimeSinceStartup >= until) break;
                attempts++;
                misses++;
                Vector3 from = center + right * ((float)random.NextDouble() - 0.5f)
                    + lengthAxis * ((float)random.NextDouble() - 0.5f);
                if (!Physics.Raycast(from, ray, out var hit, OmittedGameData.PilePlacement.RayLength, HelperFunctions.terrainMapMask,
                        QueryTriggerInteraction.Ignore) || hit.normal.y < MinUp || hit.collider.gameObject.scene != scene)
                    continue;
                var surface = hit.collider.GetComponentInChildren<MeshRenderer>();
                if (!surface || !surface.sharedMaterial || !CanPlaceOn(surface)) continue;
                var pos = hit.point;
                if (!OmittedGameData.PilePlacement.PassesNoiseFilter(pos)) continue;
                bool clear = true;
                foreach (var other in Piles)
                    if ((pos - other.position).sqrMagnitude < Spacing * Spacing) { clear = false; break; }
                if (!clear) continue;
                Piles.Add(new WinterPileState.Entry { segment = segment, position = pos, normal = hit.normal });
                misses = 0;
            }
            return false;
        }

        internal static int Capacity(int route)
        {
            switch ((PileRoute)route)
            {
                case PileRoute.Shore: case PileRoute.Second: case PileRoute.Third: return PerRegion;
                case PileRoute.Caldera: return 12;
                case PileRoute.Kiln: return 6;
                case PileRoute.Gloom: return 28;
                case PileRoute.Temple: return 10;
                case PileRoute.Void: return 8;
                default: return 0;
            }
        }

        private bool CanPlaceOn(MeshRenderer surface)
        {
            return AllowsMaterial(surface.sharedMaterial.name, segment, tropicalRock && surface.transform.IsChildOf(tropicalRock),
                includeWinterTropicsRock);
        }

        internal static bool AllowsMaterial(string name, int segment, bool tropical, bool winterRock)
        {
            // Ignore Unity's material suffix when placing piles.
            int suffix = name.IndexOf(" (", StringComparison.Ordinal);
            if (suffix >= 0) name = name.Substring(0, suffix);
            string family = SnowSurfaces.TerrainFamily(name);
            if (family == "M_Rock-snow") return winterRock;
            return OmittedGameData.PilePlacement.AllowsMaterial(family, segment, tropical);
        }
    }
}
