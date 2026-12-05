using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace PeakWinterEvent
{
    internal static class AirportSnow
    {
        internal static void AddTo(Transform holiday)
        {
            var material = WinterAssets.Load<Material>("snow.flake-material");
            var root = new GameObject("Exterior snowfall").transform;
            root.SetParent(holiday, false);

            // Snow can drift into the jetway. The gate glass sits at x=15.7, the main glass at x=6.9.
            AddBank(root, material, "Gate windows", new Vector3(22f, 21f, 62f), 8f, 44f, 9f, 108);
            AddBank(root, material, "Check-in windows", new Vector3(13.1f, 21f, 87f), 8f, 15.4f, 6f, 72);
            AddBank(root, material, "North windows", new Vector3(13.1f, 21f, 116.3f), 8f, 11.6f, 5f, 60);
        }

        private static void AddBank(Transform parent, Material material, string name, Vector3 center,
            float depth, float length, float rate, int limit)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = center;
            var flakes = go.AddComponent<ParticleSystem>();
            var main = flakes.main;
            main.loop = true;
            main.duration = 12f;
            main.prewarm = true;
            main.playOnAwake = true;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            main.cullingMode = ParticleSystemCullingMode.Pause;
            main.startLifetime = new ParticleSystem.MinMaxCurve(10f, 11.5f);
            main.startSpeed = 0f;
            main.startSize = new ParticleSystem.MinMaxCurve(.17f, .34f);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(.83f, .91f, .96f, .81f), Color.white);
            main.maxParticles = limit;
            var emission = flakes.emission;
            emission.rateOverTime = rate;
            var shape = flakes.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(depth, 4f, length);
            var motion = flakes.velocityOverLifetime;
            motion.enabled = true;
            motion.space = ParticleSystemSimulationSpace.Local;
            motion.x = new ParticleSystem.MinMaxCurve(.035f, .13f);
            motion.y = new ParticleSystem.MinMaxCurve(-2.35f, -1.95f);
            motion.z = new ParticleSystem.MinMaxCurve(-.075f, .075f);
            var fade = flakes.colorOverLifetime;
            fade.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, .12f),
                        new GradientAlphaKey(1f, .87f), new GradientAlphaKey(0f, 1f) });
            fade.color = gradient;
            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.SetActiveVertexStreams(new List<ParticleSystemVertexStream> {
                ParticleSystemVertexStream.Position, ParticleSystemVertexStream.Normal, ParticleSystemVertexStream.Color,
                ParticleSystemVertexStream.UV, ParticleSystemVertexStream.StableRandomX
            });
        }
    }
}
