using UnityEngine;
using UnityEngine.Rendering;

namespace PeakWinterEvent
{
    internal sealed class SleighEndingShot
    {
        private readonly Transform sleigh, climbingHead;
        private readonly Camera boarding, passengers;
        private readonly PeakHandler ending;
        private readonly SleighBoardingHead boarder;
        private Camera moved;
        private Vector3 previousPosition;
        private Quaternion previousRotation;

        internal SleighEndingShot(PeakHandler peak, Transform rig)
        {
            sleigh = rig;
            var director = peak.endCutsceneAnimator.transform;
            boarding = director.Find("MainCamera")?.GetComponent<Camera>();
            passengers = director.Find("MainCamera (1)")?.GetComponent<Camera>();
            ending = peak;
            climbingHead = System.Array.Find(peak.firstCutsceneScout.GetComponentsInChildren<Transform>(true),
                bone => bone.name == "Head");
            if (boarding && climbingHead)
            {
                boarder = peak.firstCutsceneScout.gameObject.AddComponent<SleighBoardingHead>();
                boarder.Shot = boarding;
                boarder.Head = climbingHead;
            }
            RenderPipelineManager.beginCameraRendering += Frame;
            RenderPipelineManager.endCameraRendering += Restore;
        }

        private void Frame(ScriptableRenderContext context, Camera camera)
        {
            if ((camera != boarding && camera != passengers) || !sleigh || !sleigh.gameObject.activeInHierarchy) return;
            var shot = camera.transform;
            float distance = sleigh.InverseTransformPoint(shot.position).magnitude;
            float weight = 1f - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(4, 13, distance));
            if (weight <= 0) return;
            Vector3 eye, focus;
            if (camera == boarding && climbingHead)
            {
                focus = Vector3.Lerp(sleigh.InverseTransformPoint(climbingHead.position), new Vector3(-1.6f, .7f, 0), .22f);
                eye = new Vector3(-5.2f, focus.y + 1.06f, 3.25f);
            }
            else
            {
                float center = 0;
                int count = 0;
                foreach (var scout in ending.cutsceneScoutRefs)
                {
                    if (!scout || !scout.gameObject.activeInHierarchy) continue;
                    center += sleigh.InverseTransformPoint(scout.transform.position).x;
                    count++;
                }
                focus = new Vector3(count > 0 ? center / count : 0, 1.25f, -.94f);
                eye = new Vector3(3.05f, 2.3f, 2.75f);
            }
            previousPosition = shot.position;
            previousRotation = shot.rotation;
            moved = camera;
            var from = sleigh.TransformPoint(eye);
            var rotation = Quaternion.LookRotation(sleigh.TransformPoint(focus) - from, sleigh.up);
            shot.SetPositionAndRotation(Vector3.Lerp(previousPosition, from, weight),
                Quaternion.Slerp(previousRotation, rotation, weight));
        }

        private void Restore(ScriptableRenderContext context, Camera camera)
        {
            if (camera != moved || !moved) return;
            moved.transform.SetPositionAndRotation(previousPosition, previousRotation);
            moved = null;
        }

        internal void Release()
        {
            if (moved) Restore(default, moved);
            if (boarder) { boarder.enabled = false; Object.Destroy(boarder); }
            RenderPipelineManager.beginCameraRendering -= Frame;
            RenderPipelineManager.endCameraRendering -= Restore;
        }
    }

    internal sealed class SleighBoardingHead : MonoBehaviour
    {
        internal Camera Shot;
        internal Transform Head;
        private Vector3 animatedScale;
        private bool changed;

        private void Update() => RestorePose();
        private void OnDisable() => RestorePose();

        private void LateUpdate()
        {
            if (!Head || !Shot || !Shot.isActiveAndEnabled) return;
            // First person shrinks the scout's head. The sleigh shot sees it from outside.
            animatedScale = Head.localScale;
            if (animatedScale == Vector3.one) return;
            Head.localScale = Vector3.one;
            changed = true;
        }

        private void RestorePose()
        {
            if (changed && Head) Head.localScale = animatedScale;
            changed = false;
        }
    }
}
