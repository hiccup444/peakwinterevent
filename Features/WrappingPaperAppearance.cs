using System.Collections.Generic;
using System.IO;
using UnityEngine;
using Object = UnityEngine.Object;

namespace PeakWinterEvent
{
    internal static class WrappingPaperAppearance
    {
        private static Material paper, ropePaper;
        private static Texture2D ropeTile, icon;
        private static Mesh roll, torsoWrap, faceWrap, sleeve, forearm, hips, thigh;

        private static Material Paper
        {
            get
            {
                if (paper) return paper;
                var archived = WinterAssets.Load<Material>("items.mat-wrapping");
                var plush = Resources.Load<GameObject>("0_Items/BingBong_Prop Variant").transform.Find("Holder/Bing Bong Plush/Cube");
                var shader = plush.GetComponent<Renderer>().sharedMaterial.shader;
                paper = new Material(archived) { name = "Winter wrapping paper", hideFlags = HideFlags.DontSave };
                if (shader.name == archived.shader.name)
                {
                    paper.shader = shader;
                    paper.shaderKeywords = archived.shaderKeywords;
                }
                return paper;
            }
        }

        internal static void Roll(Item item)
        {
            var spool = item.GetComponent<RopeSpool>();
            var geometry = spool.ropeSpoolTf.GetComponent<MeshFilter>();
            if (!roll) roll = WrappingPaperMesh.MakeRoll(1f / geometry.transform.localScale.x);
            geometry.sharedMesh = roll;
            geometry.GetComponent<MeshRenderer>().sharedMaterial = Paper;
            if (!icon)
            {
                using var stream = typeof(WrappingPaperAppearance).Assembly.GetManifestResourceStream("PeakWinterEvent.WrappingPaperIcon");
                if (stream != null)
                {
                    using var data = new MemoryStream();
                    stream.CopyTo(data);
                    icon = new Texture2D(2, 2, TextureFormat.RGBA32, false) { name = "Wrapping paper icon", hideFlags = HideFlags.DontSave };
                    ImageConversion.LoadImage(icon, data.ToArray(), true);
                    icon.wrapMode = TextureWrapMode.Clamp;
                }
            }
            if (icon) item.UIData.icon = icon;
        }

        internal static void Rope(Rope rope)
        {
            var visual = rope.GetComponentInChildren<RopeBoneVisualizer>(true);
            if (!ropePaper)
            {
                // Keep the native rope's skinning, break jitter and per-segment cutoff shader.
                ropePaper = new Material(visual.ropeMaterial) { name = "Winter wrapping rope", hideFlags = HideFlags.DontSave };
                ColorRope(ropePaper);
            }
            visual.ropeMaterial = ropePaper;
            var skin = rope.GetComponentInChildren<SkinnedMeshRenderer>(true);
            if (skin) skin.sharedMaterial = ropePaper;
        }

        internal static Texture2D RopeTile => ropeTile ? ropeTile :
            ropeTile = CropPaper(WinterAssets.Load<Texture2D>("items.tex-holidayluggage-tex"));

        internal static void ColorRope(Material material)
        {
            material.SetTexture("_BaseTexture", RopeTile);
            material.SetTextureScale("_BaseTexture", Vector2.one);
            material.SetColor("_BaseColor", Color.white);
            material.SetColor("_Tint", Color.white);
            foreach (var layer in new[] { "_Color1", "_Color2", "_Color3" })
            {
                if (!material.HasProperty(layer)) continue;
                var color = material.GetColor(layer);
                color.a = 0;
                material.SetColor(layer, color);
            }
        }

        private static Texture2D CropPaper(Texture2D source)
        {
            // The red and gold case is at the bottom left of the luggage atlas.
            const int size = 256;
            var rt = RenderTexture.GetTemporary(size, size, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            var previous = RenderTexture.active;
            try
            {
                Graphics.Blit(source, rt, new Vector2(.48f, .47f), new Vector2(.009f, .009f));
                RenderTexture.active = rt;
                var tile = new Texture2D(size, size, TextureFormat.RGBA32, true) {
                    name = "Holiday luggage paper tile", wrapMode = TextureWrapMode.Repeat,
                    filterMode = FilterMode.Trilinear, hideFlags = HideFlags.DontSave
                };
                tile.ReadPixels(new Rect(0, 0, size, size), 0, 0);
                // The rope shader has a deeper shadow ramp than the luggage material.
                var pixels = tile.GetPixels32();
                for (int i = 0; i < pixels.Length; i++)
                {
                    var c = pixels[i];
                    c.r = (byte)Mathf.Min(255, c.r * 1.12f + 8);
                    c.g = (byte)Mathf.Min(255, c.g * 1.10f + 8);
                    c.b = (byte)Mathf.Min(255, c.b * 1.08f + 6);
                    pixels[i] = c;
                }
                tile.SetPixels32(pixels);
                tile.Apply(true, true);
                return tile;
            }
            finally { RenderTexture.active = previous; RenderTexture.ReleaseTemporary(rt); }
        }

        internal static void Scout(Character character, bool wrapped)
        {
            if (!character) return;
            character.TryGetComponent<WrappingPaperOutfit>(out var outfit);
            if (!wrapped) { if (outfit) outfit.Release(); return; }
            if (outfit && outfit.Active) return;
            var torso = character.transform.Find("Scout/Armature/Hip/Mid/AimJoint/Torso");
            var head = torso ? torso.Find("Head") : null;
            var headSkin = head ? head.Find("HeadMesh")?.GetComponent<MeshFilter>() : null;
            if (!headSkin) return;
            if (!torsoWrap) torsoWrap = WrappingPaperMesh.MakeTorso();
            if (!faceWrap) faceWrap = WrappingPaperMesh.MakeFace();
            if (!sleeve) sleeve = WrappingPaperMesh.MakeSleeve();
            if (!forearm) forearm = WrappingPaperMesh.MakeForearm();
            if (!hips) hips = WrappingPaperMesh.MakeHipWrap();
            if (!thigh) thigh = WrappingPaperMesh.MakeThigh();
            if (!outfit) outfit = character.gameObject.AddComponent<WrappingPaperOutfit>();
            outfit.Dress(character, torso, headSkin, torsoWrap, faceWrap, sleeve, forearm, hips, thigh, Paper);
        }

        internal static void Reset()
        {
            foreach (var outfit in Object.FindObjectsByType<WrappingPaperOutfit>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                outfit.Release();
            foreach (var mesh in new[] { torsoWrap, faceWrap, sleeve, forearm, hips, thigh })
                if (mesh) Object.Destroy(mesh);
            torsoWrap = faceWrap = sleeve = forearm = hips = thigh = null;
            if (WrappingPaperItem.KeepArt) return;
            foreach (var owned in new Object[] { roll, paper, ropePaper, ropeTile, icon })
                if (owned) Object.Destroy(owned);
            roll = null;
            paper = ropePaper = null;
            ropeTile = icon = null;
        }
    }

    internal sealed class WrappingPaperOutfit : MonoBehaviour
    {
        private Character wearer;
        private readonly List<(Renderer Skin, bool Hidden)> hidden = new List<(Renderer, bool)>();
        private readonly List<MeshRenderer> parts = new List<MeshRenderer>();
        internal bool Active => parts.Count > 0;

        internal void Dress(Character character, Transform torso, MeshFilter head, Mesh chest, Mesh scarf, Mesh sleeve,
            Mesh forearm, Mesh hipWrap, Mesh thigh, Material material)
        {
            wearer = character;
            var source = character.refs.mainRenderer;
            foreach (var name in new[] { "Scout/Sash", "Scout/MainMesh/Shorts", "Scout/MainMesh/Skirt" })
            {
                var skin = character.transform.Find(name)?.GetComponent<Renderer>();
                if (skin) { hidden.Add((skin,skin.forceRenderingOff)); skin.forceRenderingOff = true; }
            }
            Add("Wrapping paper jacket", torso, chest, Vector3.zero, Vector3.one);
            Add("Gift ribbon", torso, WinterAssets.Load<Mesh>("items.small-bow"), new Vector3(0, .07f, .75f), Vector3.one * .68f);
            var hip = character.transform.Find("Scout/Armature/Hip");
            if (hip) Add("Wrapped waist", hip, hipWrap, Vector3.zero, Vector3.one);
            foreach (var side in new[] { "L", "R" })
            {
                var arm = torso.Find("S_Shoulder_" + side + "/Arm_" + side);
                if (arm) Add("Wrapped sleeve", arm, sleeve, Vector3.zero, Vector3.one);
                var elbow = arm ? arm.Find("Elbow_" + side) : null;
                if (elbow) Add("Paper wrist binding", elbow, forearm, Vector3.zero, Vector3.one);
                var leg = hip ? hip.Find("Hip_" + side + "/Leg_" + side) : null;
                if (leg) Add("Paper leg binding", leg, thigh, Vector3.zero, Vector3.one);
            }
            leftArm = torso.Find("S_Shoulder_L/Arm_L"); rightArm = torso.Find("S_Shoulder_R/Arm_R");
            chestBone = torso;
            if (leftArm && rightArm)
            {
                outer = WrappingPaperMesh.MakeBinding(out points);
                bindingRenderer = Add("Continuous shoulder binding", torso, outer, Vector3.zero, Vector3.one);
            }
            // The head mesh pivots off-center.
            var bounds = head.sharedMesh.bounds;
            var center = head.transform.parent.InverseTransformPoint(head.transform.TransformPoint(bounds.center));
            var radius = head.transform.localScale.x * bounds.extents.x;
            Add("Wrapping paper scarf", head.transform.parent, scarf, center, Vector3.one * radius);
            LateUpdate();

            MeshRenderer Add(string label, Transform parent, Mesh mesh, Vector3 position, Vector3 scale)
            {
                var part = new GameObject(label, typeof(MeshFilter), typeof(MeshRenderer));
                part.transform.SetParent(parent, false);
                part.transform.localPosition = position;
                part.transform.localScale = scale;
                part.layer = source ? source.gameObject.layer : parent.gameObject.layer;
                part.GetComponent<MeshFilter>().sharedMesh = mesh;
                var renderer = part.GetComponent<MeshRenderer>();
                renderer.sharedMaterial = material;
                parts.Add(renderer);
                return renderer;
            }
        }

        private void LateUpdate()
        {
            if (!wearer || !Active) return;
            var state = wearer.data;
            bool visible = (!wearer.IsLocal || state.fullyPassedOut || state.dead) && !(state.carrier && state.carrier.IsLocal);
            if (shown != visible)
            {
                foreach (var part in parts) if (part) part.enabled = visible;
                shown = visible;
            }
            if (visible && bindingRenderer && leftArm && rightArm && (!bindingFitted || bindingRenderer.isVisible))
            {
                var left = chestBone.InverseTransformPoint(leftArm.TransformPoint(Vector3.up * .68f));
                var right = chestBone.InverseTransformPoint(rightArm.TransformPoint(Vector3.up * .68f));
                if (bindingFitted && (left - lastLeft).sqrMagnitude < 1e-6f && (right - lastRight).sqrMagnitude < 1e-6f) return;
                WrappingPaperMesh.FitBinding(outer, points, left, right);
                lastLeft = left;
                lastRight = right;
                bindingFitted = true;
            }
        }

        private Transform chestBone, leftArm, rightArm;
        private Mesh outer;
        private MeshRenderer bindingRenderer;
        private Vector3[] points;
        private bool? shown;
        private bool bindingFitted;
        private Vector3 lastLeft, lastRight;

        internal void Release()
        {
            foreach (var part in parts)
                if (part) { part.gameObject.SetActive(false); Destroy(part.gameObject); }
            parts.Clear();
            foreach (var previous in hidden) if (previous.Skin) previous.Skin.forceRenderingOff = previous.Hidden;
            hidden.Clear();
            if (outer) Destroy(outer);
            outer = null;
            points = null;
            shown = null;
            bindingFitted = false;
            wearer = null;
        }

        private void OnDestroy() => Release();
    }
}
