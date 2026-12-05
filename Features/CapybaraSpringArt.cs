using System.IO;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace PeakWinterEvent
{
    internal static class CapybaraSpringArt
    {
        private static GameObject template;
        private static int lastAttempt = -1;
        private static AssetBundleCreateRequest opening;
        private static AssetBundle index;
        private static AssetBundleRequest loading;

        internal static bool Ready => template;

        internal static void Preload()
        {
            if (template || opening != null || index) return;
            using var stream = typeof(CapybaraSpringArt).Assembly.GetManifestResourceStream("PeakWinterEvent.OnsenReference");
            if (stream == null) return;
            using var buffer = new MemoryStream();
            stream.CopyTo(buffer);
            opening = AssetBundle.LoadFromMemoryAsync(buffer.ToArray());
        }

        internal static bool Capture(Scene scene)
        {
            if (template) return true;
            if (!scene.IsValid() || !scene.isLoaded || lastAttempt == scene.handle) return false;
            if (!index && opening == null) Preload();
            if (opening != null)
            {
                if (!opening.isDone) return false;
                index = opening.assetBundle;
                opening = null;
            }
            if (index)
            {
                if (loading == null) loading = index.LoadAssetAsync<GameObject>("assets/native-onsen.prefab");
                if (!loading.isDone) return false;
            }
            lastAttempt = scene.handle;
            var source = loading?.asset as GameObject;
            loading = null;
            try
            {
                if (!IsAlpinePool(source))
                {
                    foreach (var animal in Object.FindObjectsByType<Capybara>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                    {
                        if (animal.gameObject.scene != scene || !animal.transform.parent) continue;
                        source = animal.transform.parent.gameObject;
                        if (IsAlpinePool(source)) break;
                    }
                }
                if (!IsAlpinePool(source))
                {
                    WinterPlugin.Log.LogWarning("Couldn't find the Alpine hot spring in this PEAK build.");
                    return false;
                }
                BuildTemplate(source.transform);
                return true;
            }
            finally
            {
                if (index) index.Unload(false);
                index = null;
            }
        }

        private static bool IsAlpinePool(GameObject root) =>
            root && root.transform.Find("Onsen/heat zone") && root.GetComponentsInChildren<Capybara>(true).Length == 3;

        private static void BuildTemplate(Transform alpine)
        {
            var root = new GameObject("Winter capybara pool template");
            root.SetActive(false);
            Object.DontDestroyOnLoad(root);
            var scraps = new GameObject("Spare Alpine spawners");
            scraps.SetActive(false);
            try
            {
                var bath = new GameObject("Alpine hot spring").transform;
                bath.SetParent(root.transform, false);
                // Center the water on the ground hit and bury the rim.
                bath.localPosition = new Vector3(-.38f, -1f, .70f);
                bath.localScale = alpine.localScale;
                var basin = alpine.Find("Onsen");
                Object.Instantiate(basin.gameObject, bath, false).name = basin.name;
                foreach (Transform child in alpine)
                {
                    if (!child.TryGetComponent<Capybara>(out _)) continue;
                    var capy = Object.Instantiate(child.gameObject, bath, false);
                    capy.name = child.name;
                    for (int i = capy.transform.childCount - 1; i >= 0; i--)
                    {
                        var piece = capy.transform.GetChild(i);
                        if (piece.name == "Cube") continue;
                        // The bundle has berries here. The scene has berry spawners.
                        if (piece.TryGetComponent<Item>(out _) || piece.TryGetComponent<SingleItemSpawner>(out _))
                        {
                            var socket = new GameObject("Winterberry perch").transform;
                            socket.SetParent(capy.transform, false);
                            socket.SetLocalPositionAndRotation(piece.localPosition, piece.localRotation);
                        }
                        piece.SetParent(scraps.transform, false);
                    }
                }
                template = root;
            }
            catch
            {
                Object.Destroy(root);
                throw;
            }
            finally { Object.Destroy(scraps); }
        }

        internal static GameObject Place(Transform parent, Vector3 ground, float yaw, float size = 1f)
        {
            if (!template || !parent) return null;
            var spring = Object.Instantiate(template, ground, Quaternion.Euler(0, yaw, 0));
            spring.name = "Winter capybara pool";
            spring.transform.SetParent(parent, true);
            if (size < 1f)
            {
                size = Mathf.Clamp(size, .65f, 1f);
                var bath = spring.transform.GetChild(0);
                float waterline = bath.InverseTransformPoint(bath.Find("Onsen/Water").position).y;
                bath.localPosition *= size;
                bath.localScale *= size;
                foreach (var animal in bath.GetComponentsInChildren<Capybara>(true))
                {
                    var t = animal.transform;
                    var p = t.localPosition;
                    p.y = waterline + (p.y - waterline) / size;
                    t.localPosition = p;
                    t.localScale /= size;
                }
                var heat = bath.GetComponentInChildren<StatusEmitter>(true);
                heat.radius *= size;
                heat.innerFade *= size;
                heat.outerFade *= size;
            }
            spring.SetActive(true);
            return spring;
        }

        internal static void Clear()
        {
            if (opening != null)
                opening.completed += operation => ((AssetBundleCreateRequest)operation).assetBundle?.Unload(false);
            if (index) index.Unload(false);
            opening = null;
            index = null;
            loading = null;
            if (template) Object.Destroy(template);
            template = null;
            lastAttempt = -1;
        }
    }
}
