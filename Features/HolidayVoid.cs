using System;
using System.Collections;
using System.Collections.Generic;
using Peak;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace PeakWinterEvent
{
    internal static partial class HolidayVoid
    {
        private static Scene scene;
        private static GameObject garden;
        private static VoidHolidayArt art;
        private static VoidKnitwear knitwear;
        private static readonly RaycastHit[] hits = new RaycastHit[40];
        private static float nextCheck;
        private static IEnumerator dressing;

        internal static void Apply(Scene current, bool enabled)
        {
            if (scene != current || !enabled) Reset();
            if (enabled && current.IsValid() && current.isLoaded &&
                (current.name == "WilIsland" || current.name.StartsWith("Level_", StringComparison.Ordinal)))
                scene = current;
        }

        internal static void Tick()
        {
            if (!scene.IsValid() || !scene.isLoaded || (dressing == null && Time.unscaledTime < nextCheck)) return;
            nextCheck = Time.unscaledTime + .25f;
            var biome = VoidBiome.instance;
            var segment = biome && biome.isActive ? biome.segment?.segmentParent : null;
            if (!segment || !segment.activeInHierarchy || segment.scene != scene)
            {
                if (garden || art != null) Remove();
                return;
            }
            if (!garden || garden.transform.parent != segment.transform)
            {
                Remove();
                garden = new GameObject("Christmas in the Void");
                garden.SetActive(false);
                garden.transform.SetParent(segment.transform, false);
                dressing = Build(biome, segment.transform);
            }
            if (dressing == null) return;
            try
            {
                double deadline = Time.realtimeSinceStartupAsDouble + .002;
                do
                {
                    if (dressing.MoveNext()) continue;
                    dressing = null;
                    garden.SetActive(true);
                    break;
                } while (Time.realtimeSinceStartupAsDouble < deadline);
            }
            catch
            {
                Remove();
                throw;
            }
        }

        private static IEnumerator Build(VoidBiome biome, Transform segment)
        {
            art = new VoidHolidayArt();
            yield return null;
            var shrine = segment.Find("Soul Statue");
            var gate = segment.Find("Nadir Peak/Peak Gate Moon");
            MoonGateVista.Apply(gate);
            yield return null;
            var shore = segment.Find("Ground");
            var peak = segment.Find("Nadir Peak");
            var palms = segment.Find("Default/Trees/Palms");
            var water = segment.Find("Water (1)");
            float sea = water ? water.position.y : float.NegativeInfinity;
            var spawn = biome.spawnPoints != null ? biome.GetSpawnPoint(0) : null;
            foreach (var step in VoidAurora.Create(garden.transform, spawn, gate)) yield return null;
            if (spawn && shrine && shore)
            {
                var forward = Vector3.ProjectOnPlane(shrine.position - spawn.position, Vector3.up).normalized;
                var side = Vector3.Cross(Vector3.up, forward);
                var arrival = spawn.position;
                // The boat sits to the right of the four arrival seats. The first arch starts beyond it.
                Bower(segment, shore, arrival + 15f * forward, side, 7.4f, 7.7f, sea);
                Bower(segment, shore, arrival + 30f * forward, side, 9f, 8.5f, sea);
                Plant(segment, shore, shrine.position + 3f * forward - side * 13f, 10f, 20f, sea, out _);
                Plant(segment, shore, shrine.position + 3f * forward + side * 13f, 9.4f, 61f, sea, out _);
                Plant(segment, shore, arrival + 21f * forward - 15f * side, 5.4f, 26f, sea, out _);
                Plant(segment, shore, arrival + 36f * forward + 18f * side, 6.1f, 75f, sea, out _);
                yield return null;
                Trailhead(segment, shore, arrival, forward, side, sea);
                DressShrine(segment, shrine, forward, side, sea);
            }
            yield return null;
            foreach (var step in DressClimb(segment, sea)) yield return null;

            if (palms)
            {
                var trees = new List<Vector3>();
                var collars = new Dictionary<Mesh, Vector3>();
                foreach (Transform palm in palms)
                {
                    yield return null;
                    if (!palm.gameObject.activeInHierarchy) continue;
                    var trunk = palm.Find("palm tree/Collider");
                    if (trunk && trunk.TryGetComponent<MeshCollider>(out var shape) && Collar(shape, collars, out var tie))
                        art.Place(garden.transform, "Canopy star lanterns", art.Pendants, tie, 1f, palm.eulerAngles.y);
                    // Use the daily map's palms to space the firs.
                    if (trees.Count >= 18 || trees.Exists(p => (p - palm.position).sqrMagnitude < 13f * 13f)) continue;
                    var outside = Vector3.ProjectOnPlane(palm.position - palms.position, Vector3.up).normalized;
                    var target = palm.position + outside * 4.3f;
                    if (Plant(segment, null, target, 5.8f + trees.Count % 3 * .9f,
                        palm.eulerAngles.y, sea, out var at)) trees.Add(at);
                }
            }

            if (peak && gate)
            {
                Vector3 along = spawn ? Vector3.ProjectOnPlane(gate.position - spawn.position, Vector3.up).normalized : segment.forward;
                Vector3 side = Vector3.Cross(Vector3.up, along);
                for (int sign = -1; sign <= 1; sign += 2)
                {
                    // Leave the middle of the bridge clear.
                    var corner = gate.position + side * (5.8f * sign);
                    var first = Plant(segment, peak, corner - along * 5f, 4.5f, 30f * sign, sea, out var a);
                    var second = Plant(segment, peak, corner - along * .65f, 2.8f, 64f, sea, out var b);
                    if (first && second) Hang(a + Vector3.up * 3.8f, b + Vector3.up * 2.35f);
                    if (OnGround(segment, peak, gate.position + side * (4.4f * sign) - along * 1.9f, sea, out var footing))
                        art.Place(garden.transform, "Moon Gate bell", art.Bells, footing, .89f,
                            Quaternion.LookRotation(along).eulerAngles.y + (sign > 0 ? 0 : 180f));
                }
            }
        }

        private static bool Collar(MeshCollider trunk, Dictionary<Mesh, Vector3> collars, out Vector3 point)
        {
            var mesh = trunk.sharedMesh;
            if (mesh && collars.TryGetValue(mesh, out var local))
            {
                point = trunk.transform.TransformPoint(local);
                return true;
            }
            var bounds = trunk.bounds;
            float y = Mathf.Lerp(bounds.min.y, bounds.max.y, .83f);
            float width = bounds.size.x + .2f;
            float widest = 0f;
            point = default;
            // The palm's leaf pivot is off-center. Hang the garland around the trunk.
            for (int i = 1; i < 16; i++)
            {
                float z = Mathf.Lerp(bounds.min.z, bounds.max.z, i / 16f);
                var left = new Vector3(bounds.min.x - .1f, y, z);
                var right = left + width * Vector3.right;
                if (!trunk.Raycast(new Ray(left, Vector3.right), out var a, width) ||
                    !trunk.Raycast(new Ray(right, Vector3.left), out var b, width)) continue;
                float span = b.point.x - a.point.x;
                if (span <= widest) continue;
                widest = span;
                point = (a.point + b.point) * .5f;
            }
            if (widest <= 0f || !mesh) return false;
            collars.Add(mesh, trunk.transform.InverseTransformPoint(point));
            return true;
        }

        private static void Bower(Transform segment, Transform surface, Vector3 center, Vector3 side,
            float width, float height, float sea)
        {
            var left = Plant(segment, surface, center - side * width, height, 20f, sea, out var a);
            var right = Plant(segment, surface, center + side * width, height * .94f, 61f, sea, out var b);
            if (!left || !right) return;
            a += Vector3.up * (height * .84f);
            b += Vector3.up * (height * .94f * .84f);
            Hang(a, b);
        }

        private static void Hang(Vector3 a, Vector3 b) =>
            art.Place(garden.transform, "Starlight garland", art.Swag(b - a), a);

        private static bool Plant(Transform segment, Transform preferred, Vector3 near, float height,
            float yaw, float sea, out Vector3 at)
        {
            if (!OnGround(segment, preferred, near, sea, out at)) return false;
            art.Place(garden.transform, "Frosted fir", art.Fir, at - Vector3.up * .07f, height, yaw);
            return true;
        }

        private static bool OnGround(Transform segment, Transform preferred, Vector3 near, float sea, out Vector3 at)
        {
            at = default;
            int count = scene.GetPhysicsScene().Raycast(near + Vector3.up * 6f, Vector3.down, hits, 20f,
                HelperFunctions.terrainMapMask, QueryTriggerInteraction.Ignore);
            float nearest = float.PositiveInfinity;
            for (int i = 0; i < count; i++)
            {
                var hit = hits[i];
                if (hit.normal.y < .65f || hit.point.y < sea - .15f || hit.distance >= nearest) continue;
                if (!(preferred && hit.transform.IsChildOf(preferred)) && !IsRock(segment, hit.transform)) continue;
                at = hit.point;
                nearest = hit.distance;
            }
            return !float.IsPositiveInfinity(nearest);
        }

        private static bool IsRock(Transform segment, Transform surface)
        {
            if (!surface.IsChildOf(segment)) return false;
            for (var node = surface; node && node != segment; node = node.parent)
            {
                switch (node.name)
                {
                    case "Ground": case "Base Rocks": case "Start Rocks": case "Rock Tower":
                    case "Basalt": case "Basalt (1)": case "Basalt final": return true;
                }
            }
            return false;
        }

        private static void Remove()
        {
            (dressing as System.IDisposable)?.Dispose();
            dressing = null;
            MoonGateVista.Reset();
            nativeChains=null;
            foreach (var strand in chainLights.Values)
                if (strand) Object.Destroy(strand.gameObject);
            chainLights.Clear();
            knitwear?.Release();
            knitwear=null;
            if (garden)
            {
                garden.SetActive(false);
                Object.Destroy(garden);
            }
            garden = null;
            art?.Release();
            art = null;
        }

        internal static void Reset()
        {
            Remove();
            scene = default;
            nextCheck = 0f;
        }
    }
}
