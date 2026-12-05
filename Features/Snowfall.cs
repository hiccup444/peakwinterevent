using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace PeakWinterEvent
{
    internal static class Snowfall
    {
        private static ParticleSystem flakes;
        private static ParticleSystemRenderer flakeRenderer;
        private static ParticleSystem.Particle[] particles;
        private static float nextShelterCheck;
        private static bool exposed;
        internal static bool IsFalling => flakes && flakes.isPlaying;

        internal static void Tick(Scene scene, Transform map, bool expandedBiomes, LavaFloodplain lava,
            bool ascent, FinalAscentCompat.StageInfo stage)
        {
            Vector3 point;
            if (Character.observedCharacter) point = Character.observedCharacter.Center;
            else if (Camera.main) point = Camera.main.transform.position;
            else
            {
                Stop(scene);
                nextShelterCheck = 0;
                return;
            }
            // The Void shore overlaps the lower climb in map coordinates.
            bool original = !ascent && !Peak.VoidBiome.VoidBiomeActive && InOriginalSnowfield(map, point);
            bool covered = original || expandedBiomes;
            if (ascent && !Peak.VoidBiome.VoidBiomeActive)
                covered = InAscentSnowfield(stage, point, expandedBiomes);
            if (lava != null && !lava.Active) lava = null;
            if ((lava != null && lava.Contains(point)) || !covered)
            {
                Stop(scene);
                return;
            }
            bool openSky = HasOpenSky(scene, point);
            if (!original && !openSky)
            {
                Stop(scene);
                return;
            }

            if (!flakes) Create(scene);
            if (!flakes) return;
            SnowSky.SetExposure(scene, openSky);
            // At 25 m the flakes reach eye level halfway through their lifetime.
            flakes.transform.position = point + Vector3.up * (original ? OmittedGameData.Snowfall.FollowHeight : 25f);
            if (!flakes.isPlaying)
            {
                var main = flakes.main;
                main.prewarm = !original;
                flakes.Play();
            }
            if (lava != null && lava.Intersects(flakeRenderer.bounds)) CullFlakesInLava(lava);
        }

        private static void Stop(Scene scene)
        {
            SnowSky.SetExposure(scene, false);
            if (flakes && flakes.isPlaying) flakes.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        }

        private static void CullFlakesInLava(LavaFloodplain lava)
        {
            if (particles == null) particles = new ParticleSystem.Particle[flakes.main.maxParticles];
            int count = flakes.GetParticles(particles);
            int keep = 0;
            for (int i = 0; i < count; i++)
            {
                if (lava.Contains(particles[i].position)) continue;
                if (keep != i) particles[keep] = particles[i];
                keep++;
            }
            if (keep != count) flakes.SetParticles(particles, keep);
        }

        private static bool InOriginalSnowfield(Transform map, Vector3 point)
        {
            var local = map.InverseTransformPoint(point);
            bool lower = OmittedGameData.Snowfall.LowerMapBounds.Contains(local);
            bool summit = OmittedGameData.Snowfall.SummitBounds.Contains(local);
            if (lower && MapHandler.ExistsAndInitialized)
            {
                lower = (int)MapHandler.CurrentSegmentNumber < 3;
                if (lower && MapHandler.CurrentMapSegment != null)
                {
                    var biome = MapHandler.CurrentMapSegment.biome;
                    lower = biome == Biome.BiomeType.Shore || biome == Biome.BiomeType.Tropics || biome == Biome.BiomeType.Roots ||
                        biome == Biome.BiomeType.Alpine || biome == Biome.BiomeType.Mesa;
                }
            }
            if (summit)
            {
                var volcano = map.Find("Biome_4/Caldera") ?? map.Find("Biome_4/Volcano");
                summit = volcano && volcano.gameObject.activeInHierarchy;
            }
            return lower || summit;
        }

        private static bool InAscentSnowfield(FinalAscentCompat.StageInfo stage, Vector3 point, bool expandedBiomes)
        {
            switch (stage?.Kind)
            {
                case "Shore": case "Tropics": case "Roots": case "Alpine": case "Mesa":
                    return true;
                case "Kiln":
                    if (expandedBiomes) return true;
                    var summit = stage.Terrain ? WinterBiomes.KilnSummit(stage.Terrain.transform) : null;
                    if (!summit) return false;
                    var offset = point - summit.position;
                    return OmittedGameData.Snowfall.SummitLocalBounds.Contains(offset);
                case "Caldera": case "Gloom": case "Citadel": case "Nadir":
                    return expandedBiomes;
                default:
                    return FinalAscentCompat.Stages.Count != 0 && MapHandler.CurrentSegmentNumber == Segment.Peak;
            }
        }

        private static bool HasOpenSky(Scene scene, Vector3 observer)
        {
            if (Time.unscaledTime < nextShelterCheck) return exposed;
            nextShelterCheck = Time.unscaledTime + 0.25f;
            exposed = !scene.GetPhysicsScene().Raycast(observer, Vector3.up, Mathf.Infinity,
                HelperFunctions.terrainMapMask, QueryTriggerInteraction.Ignore);
            return exposed;
        }

        private static void Create(Scene scene)
        {
            var material = WinterAssets.Load<Material>("snow.flake-material");
            if (!material) return;
            var obj = new GameObject("Winter Event Snowfall");
            SceneManager.MoveGameObjectToScene(obj, scene);
            flakes = obj.AddComponent<ParticleSystem>();
            flakes.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = flakes.main;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.playOnAwake = false;
            OmittedGameData.Snowfall.ApplyEmitterSettings(flakes);

            // The flake shader uses StableRandomX to vary the billboards.
            flakeRenderer = obj.GetComponent<ParticleSystemRenderer>();
            flakeRenderer.SetActiveVertexStreams(new List<ParticleSystemVertexStream> {
                ParticleSystemVertexStream.Position, ParticleSystemVertexStream.Normal, ParticleSystemVertexStream.Color,
                ParticleSystemVertexStream.UV, ParticleSystemVertexStream.StableRandomX
            });
            flakeRenderer.sharedMaterial = material;
        }

        internal static void Reset()
        {
            SnowSky.Reset();
            if (flakes) { flakes.gameObject.SetActive(false); Object.Destroy(flakes.gameObject); }
            flakes = null;
            flakeRenderer = null;
            nextShelterCheck = 0;
        }
    }
}
