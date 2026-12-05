using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace PeakWinterEvent
{
    internal static class ScoutmasterOutfit
    {
        private static Mesh pattern;
        private static string[] joints;
        private static Texture2D swatches;
        private static readonly Dictionary<Mesh, Mesh> bound = new Dictionary<Mesh, Mesh>();
        private static readonly Dictionary<Mesh, Mesh> winterBodies = new Dictionary<Mesh, Mesh>();
        internal static Material Fabric { get; private set; }

        internal static GameObject Wear(SkinnedMeshRenderer stock)
        {
            var jacket = Fit(stock);
            if (!jacket) return null;
            try
            {
                var bones = stock.bones;
                int index = Joint(bones, "Head");
                var head = index < 0 ? null : bones[index];
                if (head)
                {
                    var owner = jacket.gameObject.AddComponent<ScoutmasterWardrobe>();
                    owner.Fit(head, stock);
                }
                return jacket.gameObject;
            }
            catch
            {
                jacket.gameObject.SetActive(false);
                if (jacket.TryGetComponent<ScoutmasterWardrobe>(out var wardrobe)) wardrobe.Remove();
                Object.Destroy(jacket.gameObject);
                throw;
            }
        }

        internal static Mesh Bake(SkinnedMeshRenderer stock)
        {
            var jacket = Fit(stock);
            if (!jacket) return null;
            var posed = new Mesh { name = "Scoutmaster's sleigh coat" };
            try
            {
                jacket.BakeMesh(posed, false);
                posed.UploadMeshData(true);
                return posed;
            }
            catch { Object.Destroy(posed); throw; }
            finally { Object.Destroy(jacket.gameObject); }
        }

        private static SkinnedMeshRenderer Fit(SkinnedMeshRenderer stock)
        {
            if (!stock || !stock.sharedMesh) return null;
            if (!pattern)
            {
                try { ReadPattern(); }
                catch { Unload(); throw; }
            }
            var skeleton = stock.bones;
            var used = new Transform[joints.Length];
            var source = stock.sharedMesh;
            bool needsBind = !bound.TryGetValue(source, out var mesh);
            var bind = needsBind ? source.bindposes : null;
            var matrices = needsBind ? new Matrix4x4[joints.Length] : null;
            for (int i = 0; i < joints.Length; i++)
            {
                int slot = Joint(skeleton, joints[i]);
                if (slot < 0 || (needsBind && slot >= bind.Length)) return null;
                used[i] = skeleton[slot];
                if (needsBind) matrices[i] = bind[slot];
            }
            if (needsBind)
            {
                mesh = Object.Instantiate(pattern);
                mesh.name = "Scoutmaster's winter coat";
                mesh.bindposes = matrices;
                mesh.UploadMeshData(true);
                bound.Add(source, mesh);
            }
            var go = new GameObject("Scoutmaster Santa outfit") { layer = stock.gameObject.layer };
            go.transform.SetParent(stock.transform, false);
            var jacket = go.AddComponent<SkinnedMeshRenderer>();
            jacket.sharedMesh = mesh;
            jacket.sharedMaterial = Fabric;
            jacket.rootBone = stock.rootBone;
            jacket.bones = used;
            jacket.localBounds = stock.localBounds;
            jacket.updateWhenOffscreen = stock.updateWhenOffscreen;
            jacket.shadowCastingMode = stock.shadowCastingMode;
            jacket.receiveShadows = stock.receiveShadows;
            jacket.probeAnchor = stock.probeAnchor;
            return jacket;
        }

        private static int Joint(Transform[] bones, string name)
        {
            int slot = Array.FindIndex(bones, bone => bone && bone.name == name);
            if (slot < 0 && name == "Head")
                slot = Array.FindIndex(bones, bone => bone && bone.name == "Head.001");
            return slot;
        }

        internal static Mesh UnderCoat(Mesh source)
        {
            if (winterBodies.TryGetValue(source, out var mesh)) return mesh;
            if (source.name != "Legs" || source.vertexCount != 14102 || source.subMeshCount != 3) return null;
            var body = source.GetSubMesh(0);
            var eyes = source.GetSubMesh(1);
            var fringe = source.GetSubMesh(2);
            if (body.indexStart != 0 || body.indexCount != 56694 || eyes.indexStart != 56694 || eyes.indexCount != 1152 ||
                fringe.indexStart != 57846 || fringe.indexCount != 708) return null;
            // The summer shirt, sleeves and shorts occupy one run inside the body material.
            var afterShirt = body;
            body.indexCount = 31152;
            afterShirt.indexStart = 43056;
            afterShirt.indexCount -= afterShirt.indexStart;
            mesh = Object.Instantiate(source);
            mesh.name = "Scoutmaster under winter clothes";
            mesh.SetSubMeshes(new[] { body, afterShirt, eyes, fringe },
                0, 4, MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices | MeshUpdateFlags.DontNotifyMeshUsers);
            winterBodies.Add(source, mesh);
            return mesh;
        }

        internal static Material[] WinterSlots(Material[] slots) => new[] { slots[0], slots[0], slots[1], slots[2] };

        private static void ReadPattern()
        {
            using var file = new BinaryReader(typeof(ScoutmasterOutfit).Assembly.GetManifestResourceStream("PeakWinterEvent.ScoutmasterOutfit"));
            if (Encoding.ASCII.GetString(file.ReadBytes(4)) != "WSM1") throw new InvalidDataException("Unknown Scoutmaster outfit.");
            var colors = new Color32[file.ReadByte()];
            for (int i = 0; i < colors.Length; i++) colors[i] = new Color32(file.ReadByte(), file.ReadByte(), file.ReadByte(), 255);
            joints = new string[file.ReadByte()];
            for (int i = 0; i < joints.Length; i++) joints[i] = Encoding.ASCII.GetString(file.ReadBytes(file.ReadByte()));

            var verts = new Vector3[file.ReadUInt16()];
            var uv = new Vector2[verts.Length];
            var weights = new BoneWeight[verts.Length];
            for (int i = 0; i < verts.Length; i++)
            {
                verts[i] = new Vector3(file.ReadSingle(), file.ReadSingle(), file.ReadSingle());
                uv[i] = new Vector2((file.ReadByte() + .5f) / colors.Length, .5f);
                int a = file.ReadByte(), b = file.ReadByte();
                float w = file.ReadByte() / 255f;
                if (a == b) w = 1f;
                if (w < .5f) { (a, b) = (b, a); w = 1f - w; }
                weights[i] = new BoneWeight { boneIndex0 = a, boneIndex1 = b, weight0 = w, weight1 = 1f - w };
            }
            var tris = new int[3 * file.ReadUInt16()];
            for (int i = 0; i < tris.Length; i++) tris[i] = file.ReadUInt16();
            pattern = new Mesh { name = "Scoutmaster coat pattern", vertices = verts, uv = uv, triangles = tris, boneWeights = weights };
            pattern.RecalculateNormals();
            swatches = new Texture2D(colors.Length, 1, TextureFormat.RGBA32, false) {
                name = "Scoutmaster wool", filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp
            };
            swatches.SetPixels32(colors);
            swatches.Apply(false, true);
            var item = Resources.Load<GameObject>("0_Items/TrailMix").GetComponentInChildren<MeshRenderer>(true);
            Fabric = new Material(item.sharedMaterial.shader) { name = "Scoutmaster winter wool" };
            Fabric.SetTexture("_BaseTexture", swatches);
            Fabric.SetFloat("_UseUV2", 0);
            Fabric.SetFloat("_VertexColorAmount", 0);
            Fabric.SetFloat("_HueStr1", 0);
            Fabric.SetFloat("_BaseSmooth", .06f);
        }

        internal static void Unload()
        {
            foreach (var mesh in bound.Values) Object.Destroy(mesh);
            bound.Clear();
            foreach (var mesh in winterBodies.Values) Object.Destroy(mesh);
            winterBodies.Clear();
            if (pattern) Object.Destroy(pattern);
            if (Fabric) Object.Destroy(Fabric);
            if (swatches) Object.Destroy(swatches);
            pattern = null;
            Fabric = null;
            swatches = null;
            joints = null;
        }
    }

    internal sealed class ScoutmasterWardrobe : MonoBehaviour
    {
        private GameObject hat;
        private Renderer brim, moustache, satchel;
        private bool brimWasHidden, moustacheWasHidden, satchelWasHidden;
        private SkinnedMeshRenderer body;
        private Mesh original, underCoat;
        private Material[] summer, winter;

        internal void Fit(Transform head, SkinnedMeshRenderer stock)
        {
            body = stock;
            original = stock.sharedMesh;
            summer = stock.sharedMaterials;
            if (summer.Length == 3) underCoat = ScoutmasterOutfit.UnderCoat(original);
            if (underCoat) winter = ScoutmasterOutfit.WinterSlots(summer);
            foreach (var part in stock.transform.parent.GetComponentsInChildren<Renderer>(true))
            {
                if (part.name == "Hat" || (head.name == "Head.001" && part.name == "Legs.002")) brim = part;
                if (part.name == "Moustache") moustache = part;
                if (part.name == "Satchel" || (head.name == "Head.001" && part.name == "Legs.001")) satchel = part;
            }
            hat = new GameObject("Scoutmaster's Santa hat", typeof(MeshFilter), typeof(MeshRenderer)) { layer = body.gameObject.layer };
            hat.transform.SetParent(head, false);
            hat.transform.SetLocalPositionAndRotation(new Vector3(0, .82517f, -.64702f), new Quaternion(-.972374f, -.025536f, -.005778f, .231955f));
            hat.transform.localScale = Vector3.one * .89462f;
            hat.GetComponent<MeshFilter>().sharedMesh = WinterAssets.Load<Mesh>("items.hat");
            hat.GetComponent<MeshRenderer>().sharedMaterial = HolidayItemSkins.MaterialFor("items.mat-plush");
            hat.SetActive(isActiveAndEnabled);
            if (isActiveAndEnabled) HideAccessories();
        }

        private void HideAccessories()
        {
            if (brim) { brimWasHidden = brim.forceRenderingOff; brim.forceRenderingOff = true; }
            if (moustache) { moustacheWasHidden = moustache.forceRenderingOff; moustache.forceRenderingOff = true; }
            if (satchel) { satchelWasHidden = satchel.forceRenderingOff; satchel.forceRenderingOff = true; }
            if (underCoat && body && body.sharedMesh == original)
            {
                body.sharedMesh = underCoat;
                body.sharedMaterials = winter;
            }
        }

        private void OnEnable() { if (hat) { hat.SetActive(true); HideAccessories(); } }
        private void OnDisable()
        {
            if (!hat) return;
            hat.SetActive(false);
            if (brim) brim.forceRenderingOff = brimWasHidden;
            if (moustache) moustache.forceRenderingOff = moustacheWasHidden;
            if (satchel) satchel.forceRenderingOff = satchelWasHidden;
            if (underCoat && body && body.sharedMesh == underCoat)
            {
                body.sharedMesh = original;
                body.sharedMaterials = summer;
            }
        }
        internal void Remove()
        {
            if (!hat) return;
            hat.SetActive(false);
            Destroy(hat);
            hat = null;
        }

        private void OnDestroy() => Remove();
    }
}
