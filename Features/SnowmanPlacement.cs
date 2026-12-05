using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace PeakWinterEvent
{
    internal sealed class SnowmanPlacement
    {
        // Native Alpine already has its own piles, but it can roll a holiday snowman.
        internal const int Alpine = 8;
        private readonly WinterPilePlacement candidates;
        private readonly PhysicsScene physics;
        private readonly Scene scene;
        private readonly Transform segmentRoot;
        private readonly IReadOnlyList<WaterZone> waterZones;
        private readonly Collider[] obstruction = new Collider[1];
        private static readonly Vector3[] footprint = { Vector3.left, Vector3.right, Vector3.forward, Vector3.back };
        private int cursor;
        private bool sampled;
        private Vector3 selected;
        internal bool Found { get; private set; }

        internal static int CurrentRoute(Scene scene, bool expanded, out Transform parent)
        {
            var segment = PileRoutes.ActiveSegment(scene, out var stage);
            parent = segment?.segmentParent?.transform;
            if (segment == null) return -1;
            if (stage == Segment.Alpine && segment.biome == Biome.BiomeType.Alpine) return Alpine;
            return PileRoutes.Resolve(stage, segment.biome, expanded);
        }

        private static byte[] Seed(Guid run, int route)
        {
            var bytes = new byte[18];
            run.ToByteArray().CopyTo(bytes, 0);
            bytes[16] = (byte)route;
            bytes[17] = (byte)'S';
            using var hash = SHA256.Create();
            return hash.ComputeHash(bytes);
        }

        internal static bool ShouldSpawn(Guid run, int route) =>
            route >= 0 && route <= Alpine && BitConverter.ToUInt32(Seed(run, route), 0) < (1UL << 32) / 3;

        internal SnowmanPlacement(Scene scene, Transform map, int route, Guid run)
        {
            this.scene = scene;
            physics = scene.GetPhysicsScene();
            var seed = new byte[16];
            Array.Copy(Seed(run, route), 4, seed, 0, seed.Length);
            int terrain = route == Alpine ? (int)PileRoute.Third : route;
            candidates = new WinterPilePlacement(scene, map, terrain, new Guid(seed), useHistoricalSurfaces: false);
            // Upper routes already select their own terrain, including exterior temple masonry.
            if (terrain <= (int)PileRoute.Third)
            {
                var segment = PileRoutes.ActiveSegment(scene, out _);
                segmentRoot = segment?.segmentParent?.transform;
            }
            // The Shore's ocean can live outside the active terrain segment.
            waterZones = CapybaraSpringSite.WaterZones;
        }

        internal bool Advance(out Vector3 position)
        {
            position = selected;
            if (Found) return true;
            if (!sampled) sampled = candidates.Advance();
            int end = Math.Min(cursor + 8, candidates.Piles.Count);
            while (cursor < end)
            {
                var entry = candidates.Piles[cursor++];
                if (entry.normal.y < .93f || !HasRoom(entry.position)) continue;
                selected = position = entry.position;
                Found = true;
                return true;
            }
            return sampled && cursor == candidates.Piles.Count;
        }

        private bool HasRoom(Vector3 point)
        {
            var baseArea = new Bounds(point, new Vector3(1.2f, .3f, 1.2f));
            for (int i = 0; i < waterZones.Count; i++)
            {
                var water = waterZones[i];
                if (water && water.isActiveAndEnabled && water.gameObject.scene == scene && water.zoneBounds.Intersects(baseArea))
                    return false;
            }
            if (physics.OverlapCapsule(point + Vector3.up * .85f, point + Vector3.up * 1.8f, .55f,
                obstruction, HelperFunctions.AllPhysical, QueryTriggerInteraction.Ignore) != 0) return false;
            foreach (var side in footprint)
            {
                if (!physics.Raycast(point + side * .60f + Vector3.up * .55f, Vector3.down, out var hit, 1.1f,
                    HelperFunctions.terrainMapMask, QueryTriggerInteraction.Ignore) || hit.normal.y < .82f ||
                    Mathf.Abs(hit.point.y - point.y) > .28f || (segmentRoot && !hit.transform.IsChildOf(segmentRoot))) return false;
            }
            return true;
        }
    }
}
