using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using Object = UnityEngine.Object;

namespace PeakWinterEvent
{
    internal static class UglySweaterArt
    {
        private static readonly string[] Joints = { "Hip", "Mid", "Torso", "Arm_L", "Elbow_L", "Arm_R", "Elbow_R" };
        private static readonly Dictionary<Mesh, Mesh> fitted = new Dictionary<Mesh, Mesh>();
        private static Mesh pattern, ground, held;
        private static Texture2D stitches, icon;
        internal static Material Wool { get; private set; }

        internal static void Configure(Backpack item)
        {
            if (!pattern) pattern = Sew();
            if (!stitches) stitches = ReadTexture("UglySweaterKnit", true);
            if (!icon) icon = ReadTexture("UglySweaterIcon", false);
            if (!Wool)
            {
                var stock = Resources.Load<GameObject>("0_Items/TrailMix").GetComponentInChildren<MeshRenderer>(true);
                Wool = new Material(stock.sharedMaterial.shader) { name = "Embroidered reindeer wool" };
                Wool.SetTexture("_BaseTexture", stitches);
                Wool.SetFloat("_UseUV2", 0f);
                Wool.SetFloat("_VertexColorAmount", 0f);
                Wool.SetFloat("_HueStr1", 0f);
                Wool.SetFloat("_BaseSmooth", .025f);
                Wool.SetFloat("_INTERACTABLE", 1f);
                Wool.EnableKeyword("_INTERACTABLE_ON");
            }
            item.UIData.icon = icon;
            item.UIData.hasAltIcon = item.UIData.hasColorBlindIcon = false;
            var inHand = item.heldMesh.GetComponent<MeshFilter>();
            var onGround = item.groundMesh.GetComponent<MeshFilter>();
            if (!held) held = Fold(item.transform, inHand.transform, false);
            if (!ground) ground = Fold(item.transform, onGround.transform, true);
            inHand.sharedMesh = held;
            onGround.sharedMesh = ground;
            var handRenderer = inHand.GetComponent<MeshRenderer>();
            var floorRenderer = onGround.GetComponent<MeshRenderer>();
            handRenderer.sharedMaterials = floorRenderer.sharedMaterials = new[] { Wool };
            item.mainRenderer = handRenderer;
            item.addtlRenderers = new Renderer[] { floorRenderer };
        }

        private static Texture2D ReadTexture(string name, bool mip)
        {
            using var stream = typeof(UglySweaterArt).Assembly.GetManifestResourceStream("PeakWinterEvent." + name)
                ?? throw new InvalidDataException("Missing " + name);
            using var bytes = new MemoryStream();
            stream.CopyTo(bytes);
            var texture = new Texture2D(2, 2, TextureFormat.RGBA32, mip) { name = name, wrapMode = TextureWrapMode.Clamp };
            if (ImageConversion.LoadImage(texture, bytes.ToArray(), true)) return texture;
            Object.Destroy(texture);
            throw new InvalidDataException("Unreadable " + name);
        }

        internal static SkinnedMeshRenderer Wear(SkinnedMeshRenderer stock)
        {
            var source = stock.sharedMesh;
            var rig = stock.bones;
            var bones = new Transform[Joints.Length];
            var bind = source.bindposes;
            var matrices = new Matrix4x4[bones.Length];
            for (int j = 0; j < bones.Length; j++)
            {
                int index = Array.FindIndex(rig, bone => bone && bone.name == Joints[j]);
                if (index < 0 || index >= bind.Length) return null;
                bones[j] = rig[index];
                matrices[j] = bind[index];
            }
            if (!fitted.TryGetValue(source, out var mesh))
            {
                mesh = Object.Instantiate(pattern);
                mesh.name = "Ugly sweater knit";
                mesh.bindposes = matrices;
                mesh.UploadMeshData(true);
                fitted.Add(source, mesh);
            }
            var shirt = new GameObject("Ugly Christmas Sweater") { layer = stock.gameObject.layer };
            shirt.transform.SetParent(stock.transform, false);
            var skin = shirt.AddComponent<SkinnedMeshRenderer>();
            skin.sharedMesh = mesh;
            skin.sharedMaterial = Wool;
            skin.bones = bones;
            skin.rootBone = stock.rootBone;
            skin.localBounds = stock.localBounds;
            skin.updateWhenOffscreen = stock.updateWhenOffscreen;
            skin.receiveShadows = stock.receiveShadows;
            skin.probeAnchor = stock.probeAnchor;
            return skin;
        }

        private static Mesh Fold(Transform item, Transform target, bool lyingDown)
        {
            var mesh = new Mesh { name = lyingDown ? "Sweater on ground" : "Sweater in hands" };
            var points = pattern.vertices;
            var toMesh = target.worldToLocalMatrix * item.localToWorldMatrix;
            for (int i = 0; i < points.Length; i++)
            {
                var p = points[i];
                float arm = Mathf.Max(0f, Mathf.Abs(p.x) - .85f);
                float across = p.x - Mathf.Sign(p.x) * arm * .55f;
                float up = p.z - 3.73f - arm * .72f;
                float depth = .205f - p.y;
                var pose = lyingDown ? new Vector3(across * .20f, .10f + depth * .05f, -.15f + up * .23f)
                                     : new Vector3(across * .19f, .245f + up * .19f, -.13f - depth * .105f);
                points[i] = toMesh.MultiplyPoint3x4(pose);
            }
            mesh.vertices = points;
            mesh.uv = pattern.uv;
            // The item and the scout rig use opposite winding.
            var triangles = pattern.triangles;
            for (int i = 0; i < triangles.Length; i += 3) (triangles[i], triangles[i+1]) = (triangles[i+1], triangles[i]);
            mesh.triangles = triangles;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        private static Mesh Sew()
        {
            var verts = new List<Vector3>();
            var uv = new List<Vector2>();
            var weights = new List<BoneWeight>();
            var indices = new List<int>();
            int last = -1;
            const int sides = 24;
            void Ring(Func<float,Vector3> shape, float textureV, Func<Vector3,BoneWeight> skin, bool reverse = false)
            {
                int start = verts.Count;
                for (int n = 0; n <= sides; n++)
                {
                    float u = n / (float)sides;
                    var pos = shape((u - .5f) * Mathf.PI * 2f);
                    verts.Add(pos);
                    uv.Add(new Vector2(u, textureV));
                    weights.Add(skin(pos));
                    if (last < 0 || n == 0) continue;
                    int a = last+n-1, b = last+n, c = start+n-1, d = start+n;
                    if (reverse) { indices.Add(a); indices.Add(c); indices.Add(b); indices.Add(b); indices.Add(c); indices.Add(d); }
                    else { indices.Add(a); indices.Add(b); indices.Add(c); indices.Add(b); indices.Add(d); indices.Add(c); }
                }
                last = start;
            }

            void Body(float z, float width, float depth, float v)
            {
                Ring(a => new Vector3(width * Round(Mathf.Sin(a)), .205f - depth * Round(Mathf.Cos(a)), z), v,
                    p => z < 3.0f ? Blend(0,1,Mathf.InverseLerp(2.42f,2.91f,z)) : Blend(1,2,Mathf.InverseLerp(2.95f,3.9f,z)));
            }
            Body(2.85f,.01f,.01f,.012f);
            Body(2.85f,.68f,.57f,.012f);
            Body(2.78f,.84f,.70f,0f);
            Body(2.95f,.96f,.83f,.095f);
            Body(3.33f,1.09f,.96f,.28f);
            Body(3.89f,1.14f,.99f,.57f);
            Body(4.33f,1.18f,1.02f,.78f);
            Body(4.56f,1.06f,.93f,.90f);
            Body(4.77f,.73f,.66f,.94f);
            Body(4.86f,.54f,.48f,1f);
            Body(4.81f,.44f,.39f,.985f);
            Body(4.64f,.02f,.02f,.985f);

            foreach (int side in new[] { -1, 1 })
            {
                last = -1;
                int upper = side < 0 ? 3 : 5, lower = upper+1;
                void Arm(float x, float r, float v)
                {
                    Ring(a => new Vector3(x*side, .215f - r*Mathf.Cos(a), 4.32f + r*Mathf.Sin(a)), v,
                        p => x < 1.24f ? Blend(2,upper,Mathf.InverseLerp(.65f,1.24f,x)) : Blend(upper,lower,Mathf.InverseLerp(2.12f,2.62f,x)), side > 0);
                }
                Arm(.72f,.49f,.875f);
                Arm(1.03f,.62f,.84f);
                Arm(1.42f,.64f,.71f);
                Arm(1.95f,.65f,.69f);
                Arm(2.10f,.49f,.37f);
                Arm(2.44f,.46f,.29f);
                Arm(2.77f,.44f,.18f);
                Arm(2.93f,.45f,.09f);
                Arm(3.05f,.405f,.015f);
                Arm(3.05f,.34f,0f);
                Arm(3.02f,.01f,0f);
            }
            var mesh = new Mesh { name = "Embroidered sweater pattern" };
            mesh.SetVertices(verts);
            mesh.SetUVs(0, uv);
            mesh.SetTriangles(indices, 0);
            mesh.boneWeights = weights.ToArray();
            mesh.RecalculateNormals();
            return mesh;
        }

        private static float Round(float n) => Mathf.Sign(n) * Mathf.Pow(Mathf.Abs(n), .86f);
        private static BoneWeight Blend(int a, int b, float weight) => new BoneWeight { boneIndex0 = a, weight0 = 1f-weight, boneIndex1 = b, weight1 = weight };

        internal static void Reset()
        {
            foreach (var mesh in fitted.Values) if (mesh) Object.Destroy(mesh);
            fitted.Clear();
            if (WinterLuggageItems.KeepSweaterArt) return;
            foreach (var obj in new Object[] { ground, held, pattern, stitches, icon, Wool }) if (obj) Object.Destroy(obj);
            ground = held = pattern = null;
            stitches = icon = null;
            Wool = null;
        }
    }

    internal sealed class UglySweaterOutfit : MonoBehaviour
    {
        private SkinnedMeshRenderer body, knit;
        private Mesh fittedBody;
        private CharacterBackpackHandler pack;
        private MeshRenderer[] belt;
        private bool[] originalVisibility;

        internal void Fit(SkinnedMeshRenderer scout, BackpackOnBackVisuals visual)
        {
            body = scout;
            pack = GetComponent<CharacterBackpackHandler>();
            // Pocket contents join the belt at runtime and should still show up.
            belt = BeltMeshes(visual);
            originalVisibility = new bool[belt.Length];
            for (int i = 0; i < belt.Length; i++) { originalVisibility[i] = belt[i].forceRenderingOff; belt[i].forceRenderingOff = true; }
        }

        private static MeshRenderer[] BeltMeshes(BackpackOnBackVisuals visual)
        {
            var found = new List<MeshRenderer>();
            foreach (var piece in visual.GetComponentsInChildren<MeshRenderer>(true))
                if (!piece.GetComponentInParent<Item>()) found.Add(piece);
            return found.ToArray();
        }

        internal void Show(Character scout)
        {
            if (!body) return;
            if (fittedBody != body.sharedMesh)
            {
                fittedBody = body.sharedMesh;
                if (knit) { knit.enabled = false; Destroy(knit.gameObject); }
                knit = fittedBody ? UglySweaterArt.Wear(body) : null;
            }
            if (!knit) return;
            bool hidden = (scout.IsLocal && !scout.data.fullyPassedOut && !scout.data.dead && !MainCameraMovement.IsSpectating) ||
                (!scout.IsLocal && scout.data.carrier && scout.data.carrier.IsLocal);
            knit.enabled = !hidden && body.enabled && !body.forceRenderingOff && !WrappedScouts.IsWrapped(scout);
            knit.shadowCastingMode = body.shadowCastingMode;
        }

        internal void Remove()
        {
            Restore();
            Destroy(this);
        }

        private void OnDestroy()
        {
            Restore();
            UglyChristmasSweater.Forget(pack, this);
        }

        private void Restore()
        {
            if (knit) { knit.enabled = false; Destroy(knit.gameObject); knit = null; }
            if (belt == null) return;
            for (int i = 0; i < belt.Length; i++) if (belt[i]) belt[i].forceRenderingOff = originalVisibility[i];
            belt = null;
        }
    }
}


