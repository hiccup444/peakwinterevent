using HarmonyLib;
using UnityEngine;
using Object = UnityEngine.Object;

namespace PeakWinterEvent
{
    internal static class HolidayChainLauncher
    {
        private static bool active;
        private static Mesh coil, rail;
        private static Material[] materials;
        private static Material glass;

        internal static void Apply(bool enabled)
        {
            if (enabled == active) return;
            active = enabled;
            if (enabled)
            {
                foreach (var launcher in Object.FindObjectsByType<VineShooter>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                    Equip(launcher);
                foreach (var shot in Object.FindObjectsByType<SpawnedVine>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                    Deploy(shot.GetComponent<JungleVine>());
            }
            else
            {
                foreach (var skin in Object.FindObjectsByType<ChainLightAppearance>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                    skin.Release();
                if (coil) Object.Destroy(coil);
                if (rail) Object.Destroy(rail);
                coil = rail = null;
                if (glass) Object.Destroy(glass);
                glass = null;
                materials = null;
            }
        }

        private static Material[] LightMaterials
        {
            get
            {
                if (materials != null) return materials;
                var wire = WinterAssets.Load<Material>("airport.m-holidayprops");
                var lamp = WinterAssets.Load<Material>("airport.m-holidaylights");
                var lit = Shader.Find("Universal Render Pipeline/Lit");
                if (lit && lit.isSupported)
                {
                    glass = new Material(lit);
                    var colors = lamp.GetTexture("_BaseTexture");
                    glass.SetTexture("_BaseMap", colors);
                    glass.SetTexture("_EmissionMap", colors);
                    glass.SetColor("_BaseColor", new Color(.86f, .86f, .86f, 1f));
                    glass.SetColor("_EmissionColor", Color.white * .83f);
                    glass.SetFloat("_Smoothness", .37f);
                    glass.EnableKeyword("_EMISSION");
                }
                else
                {
                    glass = new Material(lamp);
                    var tint = lamp.GetColor("_Tint") * .33f;
                    tint.a = 1f;
                    glass.SetColor("_Tint", tint);
                }
                glass.name = "Christmas string light glass";
                glass.hideFlags = HideFlags.DontSave;
                materials = new[] { wire, glass };
                return materials;
            }
        }

        private static ChainLightAppearance Skin(Component owner) =>
            owner.TryGetComponent<ChainLightAppearance>(out var skin) ? skin : owner.gameObject.AddComponent<ChainLightAppearance>();

        private static void Equip(VineShooter launcher)
        {
            if (!active || !launcher || !launcher.vinePrefab || launcher.vinePrefab.name != "ChainShootable") return;
            var reel = launcher.disableOnFire ? launcher.disableOnFire.transform.Find("Rope") : null;
            var gun = launcher.transform.Find("RopeCannon (1)/GunBody");
            if (!reel || !gun || !reel.TryGetComponent<MeshRenderer>(out var wound) || !gun.TryGetComponent<MeshRenderer>(out var body)) return;
            var skin = Skin(launcher);
            if (skin.Dressed) return;
            if (!coil) coil = ChristmasLightStrand.Coil();
            if (!rail) rail = ChristmasLightStrand.Rail();
            skin.Equip(wound, body, coil, rail, LightMaterials);
        }

        private static void Deploy(JungleVine vine)
        {
            if (!active || !vine || (vine.name != "ChainShootable(Clone)" && vine.name != "ChainShootable") ||
                !vine.colliderRoot || vine.colliderRoot.childCount < 2 || !vine.TryGetComponent<SpawnedVine>(out var shot) ||
                !shot.vineRenderer) return;
            Skin(vine).Deploy(vine, shot.vineRenderer, LightMaterials);
        }

        [HarmonyPatch(typeof(VineShooter), nameof(VineShooter.Awake))]
        private static class Equipped
        {
            private static void Postfix(VineShooter __instance) => Equip(__instance);
        }

        [HarmonyPatch(typeof(JungleVine), nameof(JungleVine.ForceBuildVine))]
        private static class Deployed
        {
            private static void Postfix(JungleVine __instance) => Deploy(__instance);
        }
    }

    internal sealed class ChainLightAppearance : MonoBehaviour
    {
        private MeshRenderer original, housing;
        private MeshRenderer stringLights, railLights;
        private Mesh span;
        private bool previousForceOff;
        internal bool Dressed => stringLights;

        internal void Equip(MeshRenderer reel, MeshRenderer body, Mesh coil, Mesh rail, Material[] materials)
        {
            // Firing hides the reel's parent.
            stringLights = Add("Loaded Christmas light reel", reel.transform.parent, coil, materials, reel);
            railLights = Add("Launcher running lights", transform, rail, materials, body);
            housing = body;
            Hide(reel);
        }

        internal void Deploy(JungleVine vine, MeshRenderer source, Material[] materials)
        {
            // A replayed RPC can give this chain new endpoints.
            var next = ChristmasLightStrand.Span(vine);
            if (!stringLights)
            {
                stringLights = Add("Deployed Christmas lights", transform, next, materials, source);
                Hide(source);
            }
            else stringLights.GetComponent<MeshFilter>().sharedMesh = next;
            if (span) Destroy(span);
            span = next;
        }

        private MeshRenderer Add(string label, Transform parent, Mesh mesh, Material[] materials, MeshRenderer source)
        {
            var part = new GameObject(label, typeof(MeshFilter), typeof(MeshRenderer));
            part.transform.SetParent(parent, false);
            part.layer = source.gameObject.layer;
            part.GetComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = part.GetComponent<MeshRenderer>();
            renderer.sharedMaterials = materials;
            renderer.shadowCastingMode = source.shadowCastingMode;
            renderer.receiveShadows = source.receiveShadows;
            renderer.enabled = source.enabled;
            return renderer;
        }

        private void Hide(MeshRenderer source)
        {
            original = source;
            previousForceOff = source.forceRenderingOff;
            source.forceRenderingOff = true;
            stringLights.forceRenderingOff = previousForceOff;
        }

        private void LateUpdate()
        {
            if (original && stringLights) stringLights.enabled = original.enabled && original.gameObject.activeInHierarchy;
            if (housing && railLights) railLights.enabled = housing.enabled && !housing.forceRenderingOff && housing.gameObject.activeInHierarchy;
        }

        internal void Release()
        {
            if (original) original.forceRenderingOff = previousForceOff;
            foreach (var part in new[] { stringLights, railLights })
                if (part) { part.gameObject.SetActive(false); Destroy(part.gameObject); }
            if (span) Destroy(span);
            span = null;
            stringLights = railLights = original = housing = null;
        }

        private void OnDestroy() { if (span) Destroy(span); }
    }
}
