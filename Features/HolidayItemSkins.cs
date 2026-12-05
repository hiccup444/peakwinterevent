using System;
using System.Collections.Generic;
using UnityEngine;

namespace PeakWinterEvent
{
    internal static class HolidayItemSkins
    {
        private static readonly Dictionary<Component, HolidayItemAppearance> active = new Dictionary<Component, HolidayItemAppearance>();
        private static readonly Dictionary<string, Material> materials = new Dictionary<string, Material>(StringComparer.Ordinal);

        private static readonly Part[] plush = {
            new Part("Cube", "plush-body", "BingBong", 38089, 110016, "plush"),
            new Part("Lip Top", "plush-upper-lip", "Lip Top", 152, 576, "plush"),
            new Part("Lip Bottom", "plush-lower-lip", "Lip Bottom", 152, 576, "plush")
        };
        private static readonly Part[] idol = { new Part("Cube", "idol-body", "gold", "crystal-a", "crystal-b") };
        private static readonly string[] hardware = { "brackets", "Divider", "Handle", "Clasps" };

        private sealed class Part
        {
            internal readonly string Path;
            private readonly string meshKey;
            private readonly string[] materialKeys;
            private readonly string nativeName;
            private readonly int nativeVertices;
            private readonly uint nativeIndices;
            private Material[] resolved;

            internal Part(string path, string mesh, params string[] materials)
                : this(path, mesh, null, 0, 0, materials) { }

            internal Part(string path, string mesh, string stockMesh, int vertices, uint indices, params string[] materials)
            {
                Path = path;
                meshKey = "items." + mesh;
                nativeName = stockMesh;
                nativeVertices = vertices;
                nativeIndices = indices;
                materialKeys = Array.ConvertAll(materials, key => "items.mat-" + key);
            }

            internal Mesh Mesh => WinterAssets.Load<Mesh>(meshKey);

            internal void Preload()
            {
                if (nativeName == null) WinterAssets.Preload<Mesh>(meshKey);
                foreach (var key in materialKeys) WinterAssets.Preload<Material>(key);
            }

            internal Material[] Materials
            {
                get
                {
                    if (resolved == null || !materials.TryGetValue(materialKeys[0], out var first) || first != resolved[0])
                        resolved = Array.ConvertAll(materialKeys, MaterialFor);
                    return resolved;
                }
            }

            internal Mesh MeshFor(Renderer renderer)
            {
                if (nativeName == null) return Mesh;
                var mesh = renderer is SkinnedMeshRenderer skin ? skin.sharedMesh :
                    renderer.TryGetComponent<MeshFilter>(out var filter) ? filter.sharedMesh : null;
                if (mesh && mesh.vertexCount == nativeVertices && mesh.subMeshCount == 1 &&
                    mesh.GetIndexCount(0) == nativeIndices && mesh.name == nativeName)
                    return mesh;
                return Mesh;
            }
        }

        internal static Material MaterialFor(string key)
        {
            if (materials.TryGetValue(key, out var material)) return material;
            var original = WinterAssets.Load<Material>(key);
            bool character = original.shader.name == "W/Character";
            var source = Resources.Load<GameObject>(character ? "0_Items/BingBong_Prop Variant" : "0_Items/AncientIdol");
            var renderer = source.transform.Find(character ? "Holder/Bing Bong Plush/Cube" : "Bing Bong statue/Cube").GetComponent<Renderer>();
            var native = renderer.sharedMaterial.shader;
            if (native.name != original.shader.name) throw new InvalidOperationException("Missing installed item shader " + original.shader.name);
            material = new Material(original) { shader = native, name = original.name, shaderKeywords = original.shaderKeywords };
            materials.Add(key, material);
            return material;
        }

        private sealed class Gift
        {
            internal readonly Part[] Parts;
            internal readonly Part Bow;
            internal readonly Vector3 Position;
            internal readonly Quaternion Rotation;
            internal readonly float Scale;
            internal readonly bool HideHardware;

            internal Gift(Part[] parts, string bow, Vector3 position, Quaternion rotation, float scale = 1f, bool hideHardware = true)
            {
                Parts = parts;
                Bow = new Part("Lid", bow, "wrapping");
                Position = position;
                Rotation = rotation;
                Scale = scale;
                HideHardware = hideHardware;
            }
        }

        private static readonly Dictionary<string, Gift> gifts = new Dictionary<string, Gift>(StringComparer.Ordinal)
        {
            ["LuggageSmall"] = new Gift(new[] { new Part("", "small-base", "wrapping"), new Part("Lid", "small-lid", "wrapping") },
                "small-bow", OmittedGameData.SmallBow.Position, OmittedGameData.SmallBow.Rotation),
            ["LuggageBig"] = new Gift(new[] { new Part("", "big-base", "wrapping"), new Part("Lid", "big-lid", "wrapping") },
                "big-bow", OmittedGameData.BigBow.Position, OmittedGameData.BigBow.Rotation),
            ["LuggageEpic"] = new Gift(new[] { new Part("", "epic-base", "Epic Luggage", 968, 2724, "epic"), new Part("Lid", "epic-lid", "wrapping") },
                "epic-bow", OmittedGameData.EpicBow.Position, OmittedGameData.EpicBow.Rotation),
            ["LuggageAncient"] = new Gift(new[] {
                new Part("", "ancient-base", "ancient"),
                new Part("Lid", "ancient-lid", "ancient"),
                new Part("brackets.003", "ancient-brackets", "ancient"),
                new Part("Armature/Chain.001", "ancient-chain", "Chain.001", 14024, 33024, "metal"),
                new Part("Armature (1)/Chain.001", "ancient-chain", "Chain.001", 14024, 33024, "metal"),
                new Part("Heart", "ancient-heart", "ancient", "crystal"),
                new Part("Heart (1)", "ancient-heart-alt", "ancient", "crystal"),
                new Part("Handle.003", "ancient-handle", "ancient"),
                new Part("Lid/Clasps (1)", "ancient-clasp-left", "ancient"),
                new Part("Lid/Clasps.001 (1)", "ancient-clasp-right", "ancient")
            }, "ancient-bow", OmittedGameData.AncientBow.Position, OmittedGameData.AncientBow.Rotation, OmittedGameData.AncientBow.Scale, false)
        };

        private static readonly Part hat = new Part("Cube", "hat", "plush");
        internal static bool IsApplied(Component owner) => active.ContainsKey(owner);
        internal static void Forget(Component component) => active.Remove(component);

        internal static void PreloadAncientCase()
        {
            // The other gift cases already appear in the terminal.
            var gift = gifts["LuggageAncient"];
            foreach (var part in gift.Parts) part.Preload();
            gift.Bow.Preload();
        }

        internal static void ApplyHat(Item item, bool isIdol)
        {
            var head = item.transform.Find(isIdol ? "Bing Bong statue" : "Holder/Bing Bong Plush");
            var body = head ? head.Find("Cube")?.GetComponent<Renderer>() : null;
            if (!body) return;
            Apply(item, head, isIdol ? idol : plush, owner =>
                Attach(owner, "Winter Santa hat", head, body, hat, OmittedGameData.ItemSantaHat.Position,
                    OmittedGameData.ItemSantaHat.Rotation, OmittedGameData.ItemSantaHat.Scale));
        }

        internal static void ApplyLuggage(Component luggage, string kind = null)
        {
            kind ??= luggage.name;
            if (kind.EndsWith("(Clone)", StringComparison.Ordinal)) kind = kind.Substring(0, kind.Length - 7);
            if (!gifts.TryGetValue(kind, out var gift))
            {
                int copy = kind.LastIndexOf(" (", StringComparison.Ordinal);
                if (copy < 0 || kind[kind.Length - 1] != ')' || copy + 3 >= kind.Length) return;
                for (int i = copy + 2; i < kind.Length - 1; i++)
                    if (kind[i] < '0' || kind[i] > '9') return;
                if (!gifts.TryGetValue(kind.Substring(0, copy), out gift)) return;
            }
            var shell = luggage.transform.Find("luggage");
            var lid = shell ? shell.Find("Lid") : null;
            if (!lid || !lid.TryGetComponent<Renderer>(out var upper)) return;
            Apply(luggage, shell, gift.Parts, owner =>
            {
                if (gift.HideHardware)
                    foreach (var part in shell.GetComponentsInChildren<MeshRenderer>(true))
                    {
                        string name = part.name;
                        foreach (string prefix in hardware)
                        {
                            if (!name.StartsWith(prefix, StringComparison.Ordinal)) continue;
                            owner.Hide(part);
                            break;
                        }
                    }
                Attach(owner, "Winter gift ribbon", lid, upper, gift.Bow, gift.Position, gift.Rotation, gift.Scale);
            });
        }

        private static void Apply(Component target, Transform root, Part[] parts, Action<HolidayItemAppearance> finish)
        {
            var owner = target.GetComponent<HolidayItemAppearance>();
            if (!owner) owner = target.gameObject.AddComponent<HolidayItemAppearance>();
            owner.Target = target;
            try
            {
                foreach (var part in parts)
                {
                    var node = part.Path.Length == 0 ? root : root.Find(part.Path);
                    if (!node || !node.TryGetComponent<Renderer>(out var renderer))
                        throw new InvalidOperationException("Missing item renderer " + root.name + "/" + part.Path);
                    owner.Replace(renderer, part.MeshFor(renderer), part.Materials);
                }
                finish(owner);
                active.Add(target, owner);
            }
            catch
            {
                owner.Release();
                throw;
            }
        }

        private static void Attach(HolidayItemAppearance owner, string name, Transform parent, Renderer body, Part part,
            Vector3 position, Quaternion rotation, float scale)
        {
            var mesh = part.Mesh;
            var materials = part.Materials;
            var go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer), typeof(WinterMeshLifetime));
            owner.Attachments.Add(go);
            go.transform.SetParent(parent, false);
            go.transform.SetLocalPositionAndRotation(position, rotation);
            go.transform.localScale = Vector3.one * scale;
            go.layer = body.gameObject.layer;
            go.GetComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.GetComponent<MeshRenderer>();
            renderer.sharedMaterials = materials;
            renderer.enabled = body.enabled && body.gameObject.activeInHierarchy;
            renderer.forceRenderingOff = body.forceRenderingOff;
            renderer.shadowCastingMode = body.shadowCastingMode;
            go.GetComponent<WinterMeshLifetime>().Bind(body, renderer, parent == body.transform);
        }

        internal static void Reset()
        {
            foreach (var owner in new List<HolidayItemAppearance>(active.Values))
                if (owner) owner.Release();
            active.Clear();
        }

        internal static void Unload()
        {
            foreach (var material in materials.Values)
                if (material) UnityEngine.Object.Destroy(material);
            materials.Clear();
        }
    }
}
