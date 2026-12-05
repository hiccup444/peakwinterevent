using UnityEngine.SceneManagement;

namespace PeakWinterEvent
{
    // Alternate upper routes share checkpoint numbers but have different terrain and pile layouts.
    internal enum PileRoute { Shore, Second, Third, Caldera, Kiln, Gloom, Temple, Void }

    internal static class PileRoutes
    {
        internal static MapHandler.MapSegment ActiveSegment(Scene scene, out Segment stage)
        {
            stage = default;
            if (!scene.isLoaded || !MapHandler.ExistsAndInitialized || MapHandler.Instance.gameObject.scene != scene) return null;
            if (FinalAscentCompat.Active && !MapHandler.Instance.inNadir)
            {
                var active = FinalAscentCompat.Stage;
                if (active == null || !active.Terrain || !active.Terrain.activeInHierarchy) return null;
                switch (active.Kind)
                {
                    case "Shore": stage = Segment.Beach; break;
                    case "Tropics": case "Roots": stage = Segment.Tropics; break;
                    case "Mesa": case "Alpine": stage = Segment.Alpine; break;
                    case "Gloom": case "Caldera": stage = Segment.Caldera; break;
                    case "Citadel": case "Kiln": stage = Segment.TheKiln; break;
                    case "Nadir": stage = Segment.Void; break;
                    default: return null;
                }
                return active.Segment;
            }
            stage = MapHandler.CurrentSegmentNumber;
            var segment = stage == Segment.Void ? Peak.VoidBiome.instance?.segment : MapHandler.CurrentMapSegment;
            return segment != null && segment.segmentParent && segment.segmentParent.activeInHierarchy ? segment : null;
        }

        internal static int Resolve(Segment segment, Biome.BiomeType biome, bool expanded)
        {
            switch (segment)
            {
                case Segment.Beach when biome == Biome.BiomeType.Shore: return (int)PileRoute.Shore;
                case Segment.Tropics when biome == Biome.BiomeType.Tropics || biome == Biome.BiomeType.Roots: return (int)PileRoute.Second;
                case Segment.Alpine when biome == Biome.BiomeType.Mesa: return (int)PileRoute.Third;
                case Segment.Caldera when expanded && biome == Biome.BiomeType.Volcano: return (int)PileRoute.Caldera;
                case Segment.TheKiln when expanded && biome == Biome.BiomeType.Volcano: return (int)PileRoute.Kiln;
                case Segment.Caldera when expanded && biome == Biome.BiomeType.Swamp: return (int)PileRoute.Gloom;
                case Segment.TheKiln when expanded && (biome == Biome.BiomeType.Swamp || biome == Biome.BiomeType.Temple): return (int)PileRoute.Temple;
                case Segment.Void when expanded: return (int)PileRoute.Void;
                default: return -1;
            }
        }
    }
}
