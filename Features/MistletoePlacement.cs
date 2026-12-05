using System;
using HarmonyLib;
using Photon.Pun;
using UnityEngine;
using UnityEngine.SceneManagement;
using Zorro.Core;

namespace PeakWinterEvent
{
    internal sealed class MistletoePlacement : MonoBehaviour
    {
        internal const float Reach = 3.5f;
        private static readonly AccessTools.FieldRef<Item, Optionable<bool>> Usability =
            AccessTools.FieldRefAccess<Item, Optionable<bool>>("overrideUsability");
        private readonly RaycastHit[] hits = new RaycastHit[32];
        private Item item;
        private GameObject preview;
        private Renderer[] previewRenderers;
        private bool? previewValid;
        private float retryAt;

        private void OnEnable()
        {
            item = GetComponent<Item>();
            item.OnPrimaryFinishedCast += FinishCast;
        }

        private void OnDisable()
        {
            if (item) item.OnPrimaryFinishedCast -= FinishCast;
            if (preview) { preview.SetActive(false); Destroy(preview); }
            preview = null;
            previewValid = null;
        }

        private bool Held() => item && Time.unscaledTime >= retryAt && !MistletoeItem.Paid(item) &&
            WinterLuggageItems.MistletoeEnabled &&
            item.itemState == ItemState.Held && !item.consuming && item.holderCharacter &&
            item.holderCharacter.IsLocal && item.holderCharacter.data.currentItem == item && item.photonView.IsMine &&
            MistletoeItem.PlacementReady(SceneManager.GetActiveScene());

        private bool Aim(out RaycastHit hit)
        {
            hit = default;
            var camera = MainCamera.instance;
            if (!camera || !Held()) return false;
            var eyes = camera.transform;
            hit = HelperFunctions.LineCheckIgnoreItem(eyes.position, eyes.position + eyes.forward * Reach,
                HelperFunctions.LayerType.TerrainMap, hits, item);
            if (hit.collider && hit.collider.isTrigger)
                Physics.Raycast(eyes.position, eyes.forward, out hit, Reach, HelperFunctions.GetMask(HelperFunctions.LayerType.TerrainMap),
                    QueryTriggerInteraction.Ignore);
            var rig = item.holderCharacter.refs?.ragdoll;
            return hit.collider && !hit.collider.attachedRigidbody && Mathf.Abs(hit.normal.y) < .52f &&
                rig && rig.partDict.TryGetValue(BodypartType.Head, out var head) && head &&
                hit.point.y >= head.transform.position.y + .12f;
        }

        internal static Quaternion FaceWall(Vector3 normal) =>
            Quaternion.LookRotation(Vector3.ProjectOnPlane(normal, Vector3.up).normalized, Vector3.up);

        private void Update()
        {
            if (MistletoeItem.CollectHeld(item)) return;
            if (MistletoeItem.Paid(item))
            {
                if (item.itemState == ItemState.Ground && item.photonView.IsMine)
                    PhotonNetwork.Destroy(item.gameObject);
                else WinterItemUse.CollectPacked(item);
                return;
            }
            bool valid = Aim(out var hit);
            Usability(item) = Optionable<bool>.Some(valid);
            if (!hit.collider || !MistletoeItem.MountTemplate)
            {
                if (preview) preview.SetActive(false);
                return;
            }
            if (!preview)
            {
                preview = Instantiate(MistletoeItem.MountTemplate);
                preview.name = "Mistletoe placement preview";
                previewRenderers = preview.GetComponentsInChildren<Renderer>(true);
            }
            preview.transform.SetPositionAndRotation(hit.point + hit.normal * .08f,
                Mathf.Abs(hit.normal.y) < .99f ? FaceWall(hit.normal) : Quaternion.identity);
            if (valid != previewValid)
            {
                var tint = valid ? new Color(.24f, 1f, .46f) : new Color(1f, .16f, .12f);
                var block = new MaterialPropertyBlock();
                block.SetColor("_Tint", tint);
                block.SetColor("_BaseColor", tint);
                foreach (var renderer in previewRenderers) renderer.SetPropertyBlock(block);
                previewValid = valid;
            }
            preview.SetActive(true);
        }

        private void FinishCast() => TryPlace();

        internal bool TryPlace()
        {
            if (!Aim(out var hit)) return false;
            // PEAK gives an instance a GUID when first reading its data.
            item.GetData<OptionableIntItemData>(DataEntryKey.ItemUses);
            if (item.data.guid == Guid.Empty || !MistletoeItem.Record(hit.point, hit.normal, item.data.guid.ToString("N"))) return false;
            retryAt = Time.unscaledTime + 4f;
            // Solo gets the placement confirmation immediately.
            MistletoeItem.Tick();
            MistletoeItem.CollectHeld(item);
            return true;
        }
    }
}
