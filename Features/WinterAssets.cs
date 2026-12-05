using System;
using System.Collections.Generic;
using System.IO;
using PEAKLib.Core;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace PeakWinterEvent
{
    internal static class WinterAssets
    {
        internal const string FileName = "peak-winter-150b.peakbundle";
        private const string CakeFile = "winter-fruitcake.peakbundle";
        private const string WindFile = "winter-alpine-wind.peakbundle";
        private const string SpringFile = "winter-capybara-spring.peakbundle";
        private static readonly string[] files = { FileName, CakeFile, WindFile, SpringFile };
        private static readonly Dictionary<string, PeakBundle> bundles = new Dictionary<string, PeakBundle>(StringComparer.Ordinal);
        private static WinterPlugin owner;
        private static bool windowClosed;

        internal static bool Ready => bundles.ContainsKey(FileName);
        internal static bool CanApply => bundles.Count == files.Length || (windowClosed && Ready);
        internal static PeakBundle Fruitcake => bundles.GetValueOrDefault(CakeFile);
        internal static PeakBundle Wind => bundles.GetValueOrDefault(WindFile);
        internal static PeakBundle Spring => bundles.GetValueOrDefault(SpringFile);

        private static byte[] meshBytes = Array.Empty<byte>();
        private static readonly Dictionary<string, Object> assets = new Dictionary<string, Object>(StringComparer.Ordinal);
        private static readonly Dictionary<string, AssetBundleRequest> pending = new Dictionary<string, AssetBundleRequest>(StringComparer.Ordinal);

        internal static AssetBundleRequest Preload<T>(string key) where T : Object
        {
            if (assets.ContainsKey(key) || !bundles.TryGetValue(FileName, out var bundle)) return null;
            if (!pending.TryGetValue(key, out var request))
                pending.Add(key, request = bundle.LoadAssetAsync<T>(Address(key)));
            return request;
        }

        private static string Address(string key) => "assets/peakwinter/" + key + ".asset";

        internal static void LoadBundles(WinterPlugin plugin)
        {
            owner = plugin;
            BundleLoader.OnAllBundlesLoaded += CheckLoaded;
            foreach (var file in files)
                plugin.LoadBundleWithName(file, loaded =>
                {
                    if (ReferenceEquals(owner, plugin)) bundles[file] = loaded;
                });
        }

        private static void CheckLoaded()
        {
            BundleLoader.OnAllBundlesLoaded -= CheckLoaded;
            windowClosed = true;
            if (bundles.Count == files.Length) return;
            var missing = Array.FindAll(files, file => !bundles.ContainsKey(file));
            WinterPlugin.Log.LogError("PEAKLib could not load: " + string.Join(", ", missing));
        }

        internal static T Load<T>(string key) where T : Object
        {
            if (assets.TryGetValue(key, out var cached) && cached is T value && value) return value;
            if (!bundles.TryGetValue(FileName, out var bundle))
                throw new InvalidOperationException("Winter artwork is still unavailable.");
            T loaded = null;
            if (pending.TryGetValue(key, out var request))
            {
                loaded = request.asset as T;
                pending.Remove(key);
            }
            if (!loaded) loaded = bundle.LoadAsset<T>(Address(key));
            if (!loaded) throw new InvalidDataException("Missing winter asset " + key + " (" + typeof(T).Name + ")");
            assets[key] = loaded;
            return loaded;
        }

        internal static Mesh CopyRenderBuffers(Mesh original)
        {
            // Unity releases CPU mesh data after import. Preserve the packed GPU streams and submeshes.
            var mesh = new Mesh { name = original.name, hideFlags = HideFlags.DontSave };
            try
            {
                mesh.SetVertexBufferParams(original.vertexCount, original.GetVertexAttributes());
                for (int stream = 0; stream < original.vertexBufferCount; stream++)
                {
                    using var buffer = original.GetVertexBuffer(stream);
                    int length = original.vertexCount * original.GetVertexBufferStride(stream);
                    if (meshBytes.Length < length) meshBytes = new byte[length];
                    buffer.GetData(meshBytes, 0, 0, length);
                    mesh.SetVertexBufferData(meshBytes, 0, 0, length, stream);
                }
                using var indices = original.GetIndexBuffer();
                int stride = original.indexFormat == IndexFormat.UInt16 ? 2 : 4;
                int bytesNeeded = IndexCount(original) * stride;
                if (meshBytes.Length < bytesNeeded) meshBytes = new byte[bytesNeeded];
                indices.GetData(meshBytes, 0, 0, bytesNeeded);
                mesh.SetIndexBufferParams(bytesNeeded / stride, original.indexFormat);
                mesh.SetIndexBufferData(meshBytes, 0, 0, bytesNeeded);
                CopySubMeshes(original, mesh);
                return mesh;
            }
            catch { Object.Destroy(mesh); throw; }
        }

        private static int IndexCount(Mesh mesh)
        {
            int count = 0;
            for (int i = 0; i < mesh.subMeshCount; i++)
            {
                var sub = mesh.GetSubMesh(i);
                count = Math.Max(count, sub.indexStart + sub.indexCount);
            }
            return count;
        }

        private static void CopySubMeshes(Mesh original, Mesh copy)
        {
            copy.subMeshCount = original.subMeshCount;
            for (int i = 0; i < original.subMeshCount; i++)
                copy.SetSubMesh(i, original.GetSubMesh(i), MeshUpdateFlags.DontRecalculateBounds);
            copy.bounds = original.bounds;
        }

        internal sealed class MeshReadback
        {
            private Mesh copy;
            private int pendingBuffers;
            private bool failed;
            internal bool Done => pendingBuffers == 0;

            internal MeshReadback(Mesh original)
            {
                try
                {
                    copy = new Mesh { name = original.name, hideFlags = HideFlags.DontSave };
                    copy.SetVertexBufferParams(original.vertexCount, original.GetVertexAttributes());
                    for (int stream = 0; stream < original.vertexBufferCount; stream++)
                    {
                        int bytes = original.vertexCount * original.GetVertexBufferStride(stream);
                        if (bytes > 0) Request(original.GetVertexBuffer(stream), bytes, stream);
                    }
                    int count = IndexCount(original);
                    copy.SetIndexBufferParams(count, original.indexFormat);
                    if (count > 0) Request(original.GetIndexBuffer(), count * (original.indexFormat == IndexFormat.UInt16 ? 2 : 4), -1);
                }
                catch { failed = true; }
            }

            private void Request(GraphicsBuffer buffer, int bytes, int stream)
            {
                pendingBuffers++;
                try
                {
                    AsyncGPUReadback.Request(buffer, read =>
                    {
                        try
                        {
                            if (!copy || failed) return;
                            if (read.hasError) { failed = true; return; }
                            var data = read.GetData<byte>();
                            if (stream < 0) copy.SetIndexBufferData(data, 0, 0, bytes);
                            else copy.SetVertexBufferData(data, 0, 0, bytes, stream);
                        }
                        catch { failed = true; }
                        finally { buffer.Dispose(); pendingBuffers--; }
                    });
                }
                catch
                {
                    buffer.Dispose();
                    pendingBuffers--;
                    throw;
                }
            }

            internal Mesh Finish(Mesh original)
            {
                if (!failed && Done && original && copy)
                {
                    try
                    {
                        CopySubMeshes(original, copy);
                        var result = copy;
                        copy = null;
                        return result;
                    }
                    catch { failed = true; }
                }
                Cancel();
                return null;
            }

            internal void Cancel()
            {
                if (copy) Object.Destroy(copy);
                copy = null;
            }
        }

        internal static void Unload()
        {
            pending.Clear();
            meshBytes = Array.Empty<byte>();
            assets.Clear();
            BundleLoader.OnAllBundlesLoaded -= CheckLoaded;
            owner = null;
            windowClosed = false;
            bundles.Clear();
        }
    }
}
