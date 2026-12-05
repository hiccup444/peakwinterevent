using System.Collections.Generic;
using Photon.Pun;
using UnityEngine;

namespace PeakWinterEvent
{
    internal static class WinterPrefabs
    {
        private static readonly DefaultPool Templates = new DefaultPool();
        private static readonly HashSet<DefaultPool> nativePools = new HashSet<DefaultPool>();
        private static IPunPrefabPool installed;

        internal static void Add(string path, GameObject prefab)
        {
            Templates.ResourceCache.Add(path, prefab);
            foreach (var pool in nativePools) pool.ResourceCache[path] = prefab;
            Register();
        }

        internal static void Register()
        {
            var current = PhotonNetwork.PrefabPool;
            if (current == null || ReferenceEquals(current, installed) || Templates.ResourceCache.Count == 0) return;
            if (current is DefaultPool pool)
            {
                nativePools.Add(pool);
                foreach (var pair in Templates.ResourceCache) pool.ResourceCache[pair.Key] = pair.Value;
            }
            else if (!(current is WinterPool))
            {
                PhotonNetwork.PrefabPool = new WinterPool(current);
            }
            installed = PhotonNetwork.PrefabPool;
        }

        internal static void Remove(string path)
        {
            if (!Templates.ResourceCache.TryGetValue(path, out var prefab)) return;
            foreach (var pool in nativePools) RemoveFrom(pool, path, prefab);
            Templates.ResourceCache.Remove(path);
            if (Templates.ResourceCache.Count != 0) return;
            if (installed is WinterPool bridge && ReferenceEquals(bridge, PhotonNetwork.PrefabPool))
                PhotonNetwork.PrefabPool = bridge.Inner;
            nativePools.Clear();
            installed = null;
        }

        private static void RemoveFrom(DefaultPool pool, string path, GameObject prefab)
        {
            if (pool.ResourceCache.TryGetValue(path, out var current) && current == prefab) pool.ResourceCache.Remove(path);
        }

        // Leave non-winter objects with their own prefab pool.
        private sealed class WinterPool : IPunPrefabPool
        {
            internal readonly IPunPrefabPool Inner;
            private readonly HashSet<GameObject> live = new HashSet<GameObject>();

            internal WinterPool(IPunPrefabPool inner) { Inner = inner; }

            public GameObject Instantiate(string path, Vector3 position, Quaternion rotation)
            {
                if (!Templates.ResourceCache.ContainsKey(path)) return Inner.Instantiate(path, position, rotation);
                var obj = Templates.Instantiate(path, position, rotation);
                if (obj) live.Add(obj);
                return obj;
            }

            public void Destroy(GameObject obj)
            {
                if (live.Remove(obj)) Templates.Destroy(obj);
                else Inner.Destroy(obj);
            }
        }
    }
}
