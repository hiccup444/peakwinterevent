using System.Collections.Generic;
using UnityEngine;

namespace PeakWinterEvent
{
    internal sealed class LavaFloodplain
    {
        private readonly List<(Vector3 Min, Vector3 Max)> areas = new List<(Vector3, Vector3)>();
        private readonly Transform volcano;

        internal LavaFloodplain(Transform volcano)
        {
            this.volcano = volcano;
            foreach (var rise in volcano.GetComponentsInChildren<LavaRising>(true))
            {
                if (rise.risingFieldType != LavaRising.RisingFieldType.Lava || !rise.lava || !rise.topTransform) continue;
                foreach (var surface in rise.lava.GetComponentsInChildren<Lava>(true))
                {
                    float offset = surface.transform.position.y - rise.lava.transform.position.y;
                    Add(surface, rise.topTransform.position.y + offset);
                }
            }

            foreach (var tide in volcano.GetComponentsInChildren<LavaTides>(true))
            {
                if (!tide.TryGetComponent<Lava>(out var surface) || !tide.TryGetComponent<Animator>(out var animator) ||
                    !animator.runtimeAnimatorController) continue;
                foreach (var clip in animator.runtimeAnimatorController.animationClips)
                {
                    if (!clip || clip.name != "LavaRiseAndFall") continue;
                    Add(surface, HighTide(tide.transform, clip));
                    break;
                }
            }
        }

        internal bool Active => volcano && volcano.gameObject.activeInHierarchy && !Peak.VoidBiome.VoidBiomeActive;
        internal IReadOnlyList<(Vector3 Min, Vector3 Max)> Areas => areas;

        private void Add(Lava surface, float highWater)
        {
            // Lava.OutsideBounds uses the first child renderer's world-space X/Z limits.
            var renderer = surface.GetComponentInChildren<MeshRenderer>(true);
            if (!renderer) return;
            var bounds = renderer.bounds;
            var max = bounds.max;
            max.y = highWater;
            areas.Add((bounds.min, max));
        }

        private static float HighTide(Transform river, AnimationClip clip)
        {
            // Sample the clip on a copy so the live tide keeps its place.
            var probe = new GameObject("Winter tide sample", typeof(Animator)) { hideFlags = HideFlags.HideAndDontSave };
            probe.SetActive(false);
            var parent = river.parent;
            float high = river.position.y;
            try
            {
                probe.transform.localPosition = river.localPosition;
                int steps = Mathf.Max(1, Mathf.CeilToInt(clip.length * 4f));
                for (int i = 0; i <= steps; i++)
                {
                    clip.SampleAnimation(probe, clip.length * i / steps);
                    var position = probe.transform.localPosition;
                    high = Mathf.Max(high, parent ? parent.TransformPoint(position).y : position.y);
                }
            }
            finally { Object.Destroy(probe); }
            return Mathf.Ceil(high * 10f) * .1f;
        }

        internal bool Contains(Vector3 point) => Overlaps(point, point);
        internal bool Intersects(Bounds bounds) => Overlaps(bounds.min, bounds.max);

        internal bool Covers(Bounds bounds)
        {
            var min = bounds.min;
            var max = bounds.max;
            foreach (var area in areas)
                if (max.y <= area.Max.y && min.x >= area.Min.x && max.x <= area.Max.x &&
                    min.z >= area.Min.z && max.z <= area.Max.z) return true;
            return false;
        }

        private bool Overlaps(Vector3 min, Vector3 max)
        {
            foreach (var area in areas)
                if (min.y <= area.Max.y && min.x <= area.Max.x && max.x >= area.Min.x &&
                    min.z <= area.Max.z && max.z >= area.Min.z) return true;
            return false;
        }
    }
}
