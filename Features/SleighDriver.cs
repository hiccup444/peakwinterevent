using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace PeakWinterEvent
{
    internal static class SleighDriver
    {
        private static Mesh driver;
        private static Mesh coat;
        private static readonly List<Eye> eyes = new List<Eye>(2);
        private static Material[] uniform;
        private static Vector3 bodyOffset, crown;
        private static Quaternion bodyRotation;
        private const float Scale = .098f;
        private static readonly Vector3 seat = new Vector3(0, .65f, .90f);

        private struct Eye
        {
            internal Mesh mesh;
            internal Material material;
            internal Vector3 position, scale;
            internal Quaternion rotation;
        }

        internal static bool Prepare(Transform original)
        {
            var wardrobe = new GameObject("Scoutmaster wardrobe");
            wardrobe.SetActive(false);
            try
            {
                var actor = Object.Instantiate(original.gameObject, wardrobe.transform, false);
                var root = actor.transform;
                root.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
                root.localScale = Vector3.one;
                var skin = actor.GetComponentInChildren<SkinnedMeshRenderer>(true);
                var bones = skin.bones;
                Transform Bone(string name) => System.Array.Find(bones, bone => bone && bone.name == name);
                var head = Bone("Head");
                var hairline = head.InverseTransformPoint(root.TransformPoint(new Vector3(0, 30.15f, 2.3f)));
                var clips = actor.GetComponent<Animator>().runtimeAnimatorController.animationClips;
                // The landing shot opens with both hands out and his knees bent.
                var seated = System.Array.Find(clips, clip => clip.name == "A_Scoutmaster_PlaneLand");
                if (!seated) return false;
                seated.SampleAnimation(actor, 0);
                var hip = root.InverseTransformPoint(Bone("Hip").position);
                foreach (var side in new[] { "L", "R" })
                {
                    float sign = side == "L" ? -1 : 1;
                    var ankle = seat + new Vector3(sign * .47f, -.52f, .07f);
                    TuckLeg(Bone("Leg_" + side), Bone("Knee_" + side), Bone("Foot_" + side),
                        root.TransformPoint(hip + (ankle - seat) / Scale), root.TransformDirection(new Vector3(sign, 0, .61f)));
                }
                Vector3 FromSeat(Vector3 world) => seat + (root.InverseTransformPoint(world) - hip) * Scale;
                bodyOffset = FromSeat(skin.transform.position);
                bodyRotation = Quaternion.Inverse(root.rotation) * skin.transform.rotation;
                crown = FromSeat(head.TransformPoint(hairline));
                eyes.Clear();
                foreach (var quad in head.GetComponentsInChildren<MeshFilter>(true))
                {
                    if (!quad.TryGetComponent<MeshRenderer>(out var face) || !face.sharedMaterial ||
                        face.sharedMaterial.name != "M_scout_eyes_Scoutmaster") continue;
                    eyes.Add(new Eye {
                        mesh = quad.sharedMesh, material = face.sharedMaterial, position = FromSeat(quad.transform.position),
                        rotation = Quaternion.Inverse(root.rotation) * quad.transform.rotation, scale = quad.transform.lossyScale * Scale
                    });
                }
                uniform = skin.sharedMaterials;
                coat = ScoutmasterOutfit.Bake(skin);
                var underCoat = coat && uniform.Length == 3 ? ScoutmasterOutfit.UnderCoat(skin.sharedMesh) : null;
                if (underCoat)
                {
                    skin.sharedMesh = underCoat;
                    uniform = ScoutmasterOutfit.WinterSlots(uniform);
                }
                driver = new Mesh { name = "Seated Scoutmaster" };
                skin.BakeMesh(driver, false);
                driver.UploadMeshData(true);
                return true;
            }
            finally { Object.Destroy(wardrobe); }
        }

        private static void TuckLeg(Transform thigh, Transform knee, Transform foot, Vector3 ankle, Vector3 bend)
        {
            var footRotation = foot.rotation;
            var reach = ankle - thigh.position;
            var axis = reach.normalized;
            float upper = Vector3.Distance(thigh.position, knee.position);
            float lower = Vector3.Distance(knee.position, foot.position);
            float along = (upper * upper - lower * lower + reach.sqrMagnitude) / (2 * reach.magnitude);
            float outwards = Mathf.Sqrt(Mathf.Max(0, upper * upper - along * along));
            var folded = axis * along + Vector3.ProjectOnPlane(bend, axis).normalized * outwards;
            thigh.rotation = Quaternion.FromToRotation(knee.position - thigh.position, folded) * thigh.rotation;
            knee.rotation = Quaternion.FromToRotation(foot.position - knee.position, ankle - knee.position) * knee.rotation;
            foot.rotation = footRotation;
        }

        internal static void Seat(Transform sleigh, int layer)
        {
            if (!driver) return;
            var body = new GameObject("Scoutmaster", typeof(MeshFilter), typeof(MeshRenderer)) { layer = layer };
            body.transform.SetParent(sleigh, false);
            body.transform.SetLocalPositionAndRotation(bodyOffset, bodyRotation);
            body.transform.localScale = Vector3.one * Scale;
            body.GetComponent<MeshFilter>().sharedMesh = driver;
            body.GetComponent<MeshRenderer>().sharedMaterials = uniform;
            foreach (var blink in eyes)
            {
                var eye = new GameObject("Scoutmaster eye", typeof(MeshFilter), typeof(MeshRenderer)) { layer = layer };
                eye.transform.SetParent(sleigh, false);
                eye.transform.SetLocalPositionAndRotation(blink.position, blink.rotation);
                eye.transform.localScale = blink.scale;
                eye.GetComponent<MeshFilter>().sharedMesh = blink.mesh;
                eye.GetComponent<MeshRenderer>().sharedMaterial = blink.material;
            }

            if (coat)
            {
                var suit = new GameObject("Scoutmaster Santa outfit", typeof(MeshFilter), typeof(MeshRenderer)) { layer = layer };
                suit.transform.SetParent(body.transform, false);
                suit.GetComponent<MeshFilter>().sharedMesh = coat;
                suit.GetComponent<MeshRenderer>().sharedMaterial = ScoutmasterOutfit.Fabric;
            }

            var hat = new GameObject("Driver's Santa hat", typeof(MeshFilter), typeof(MeshRenderer)) { layer = layer };
            hat.transform.SetParent(sleigh, false);
            hat.transform.SetLocalPositionAndRotation(crown + Vector3.up * .15f, Quaternion.Euler(-91, 2, -5));
            hat.transform.localScale = Vector3.one * .29f;
            hat.GetComponent<MeshFilter>().sharedMesh = WinterAssets.Load<Mesh>("items.hat");
            hat.GetComponent<MeshRenderer>().sharedMaterial = HolidayItemSkins.MaterialFor("items.mat-plush");
        }

        internal static void Release()
        {
            if (driver) Object.Destroy(driver);
            if (coat) Object.Destroy(coat);
            driver = null;
            coat = null;
            uniform = null;
            eyes.Clear();
        }
    }
}
