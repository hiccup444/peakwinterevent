using UnityEngine;

namespace PeakWinterEvent
{
    internal sealed class SleighBoardingRope : MonoBehaviour
    {
        private Camera boarding;
        private Transform left, right;
        private LineRenderer rope;

        internal static void Add(PeakHandler peak, Transform sleigh)
        {
            var camera = peak.endCutsceneAnimator.transform.Find("MainCamera")?.GetComponent<Camera>();
            var armature = peak.firstCutsceneScout.GetComponentsInChildren<Transform>(true);
            var l = System.Array.Find(armature, bone => bone.name == "Hand_L");
            var r = System.Array.Find(armature, bone => bone.name == "Hand_R");
            if (!camera || !l || !r) return;
            var hanger = new GameObject("Boarding rope", typeof(LineRenderer), typeof(SleighBoardingRope));
            hanger.transform.SetParent(sleigh, false);
            var grip = hanger.GetComponent<SleighBoardingRope>();
            grip.boarding = camera;
            grip.left = l;
            grip.right = r;
            var line = grip.rope = hanger.GetComponent<LineRenderer>();
            line.sharedMaterial = SleighArt.PaperLine;
            line.textureMode = LineTextureMode.Tile;
            line.widthMultiplier = .055f;
            line.positionCount = 4;
            line.enabled = false;
        }

        private void LateUpdate()
        {
            if (!rope) return;
            bool visible = boarding && boarding.isActiveAndEnabled && left && right && left.gameObject.activeInHierarchy;
            if (rope.enabled != visible) rope.enabled = visible;
            if (!visible) return;
            var top = transform.TransformPoint(SleighArt.BoardingCleat);
            var hand = left.position.y > right.position.y ? left.position : right.position;
            rope.SetPosition(0, top);
            rope.SetPosition(1, Vector3.Lerp(top, hand, .53f) - transform.up * .075f);
            rope.SetPosition(2, hand);
            rope.SetPosition(3, hand - transform.up * 6);
        }
    }
}
