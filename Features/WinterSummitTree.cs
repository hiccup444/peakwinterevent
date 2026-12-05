using System;
using System.Collections.Generic;
using HarmonyLib;
using Peak;
using Photon.Pun;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace PeakWinterEvent
{
    internal static class WinterSummitTree
    {
        private static readonly Dictionary<ScoutStatue, Tree> trees = new Dictionary<ScoutStatue, Tree>();
        internal static IEnumerable<ScoutStatue> ActiveTrees => trees.Keys;
        internal static readonly AccessTools.FieldRef<ScoutStatue, int[]> Slots =
            AccessTools.FieldRefAccess<ScoutStatue, int[]>("hasAmulets");
        private static readonly Action<ScoutStatue> respawnGem = AccessTools.MethodDelegate<Action<ScoutStatue>>(
            AccessTools.Method(typeof(ScoutStatue), "SpawnGem_Master"));
        private static Scene scene;
        private static bool enabled;

        internal static void Apply(Scene activeScene, bool active)
        {
            if (active && enabled && scene == activeScene) return;
            Reset();
            if (!active) return;
            enabled = true;
            scene = activeScene;
            WinterTreeOffering.Listen(true);
            foreach (var statue in Object.FindObjectsByType<ScoutStatue>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                Refresh(statue);
        }

        internal static void Reset()
        {
            if (enabled) WinterTreeOffering.Listen(false);
            enabled = false;
            foreach (var tree in trees.Values) tree.Restore();
            trees.Clear();
            SummitFir.Release();
        }

        internal static bool IsTree(ScoutStatue statue) => enabled && statue && trees.ContainsKey(statue);

        internal static string ReceiptKey(ScoutStatue statue, int index)
        {
            var run = RunManager.Instance;
            return run && run.RunId != Guid.Empty && trees.TryGetValue(statue, out var tree)
                ? tree.ReceiptKey(run.RunId, index) : null;
        }

        private static void Refresh(ScoutStatue statue)
        {
            if (!enabled || !statue || statue.gameObject.scene != scene) return;
            if (!trees.TryGetValue(statue, out var tree))
            {
                var stone = statue.transform.Find("Mesh");
                if (!stone || !stone.TryGetComponent<MeshRenderer>(out var body) ||
                    statue.amuletObjects == null || statue.amuletObjects.Length != 4 ||
                    Array.Exists(statue.amuletObjects, slot => !slot)) return;
                tree = new Tree(statue);
                try { tree.Build(body); }
                catch { tree.Restore(); throw; }
                trees.Add(statue, tree);
            }
            tree.UpdateSlots(Slots(statue));
        }

        private sealed class Tree
        {
            internal bool WarpStarted;
            private readonly ScoutStatue statue;
            private readonly GameObject root;
            private readonly GameObject[] mounts = new GameObject[4];
            private readonly string[] receiptKeys = new string[4];
            private readonly PhotonView view;
            private Guid lastRun;
            private int lastView;
            private readonly List<(Renderer part, bool wasHidden)> original = new List<(Renderer, bool)>();
            private readonly List<(Transform target, Vector3 position)> sockets = new List<(Transform, Vector3)>();

            internal Tree(ScoutStatue statue)
            {
                this.statue = statue;
                view = statue.GetComponent<PhotonView>();
                root = new GameObject("Winter summit tree");
                root.transform.SetParent(statue.transform, false);
                root.transform.localPosition = new Vector3(0f, 0f, .18f);
            }

            internal string ReceiptKey(Guid run, int index)
            {
                if (!view || view.ViewID <= 0 || (uint)index >= receiptKeys.Length) return null;
                if (lastRun != run || lastView != view.ViewID)
                {
                    lastRun = run;
                    lastView = view.ViewID;
                    for (int i = 0; i < receiptKeys.Length; i++) receiptKeys[i] = TreeReceipts.Key(run, lastView, i);
                }
                return receiptKeys[index];
            }

            internal void Build(MeshRenderer body)
            {
                SummitFir.Build(root);
                SummitFir.AddGemCradle(root.transform, statue);
                for (int i = 0; i < mounts.Length; i++)
                {
                    var ornament = WinterOrnamentArt.Mount(root.transform, i);
                    ornament.name = "Mount " + i;
                    SummitFir.FitDecoration(ornament.transform, i);
                    mounts[i] = ornament;
                    var socket = statue.amuletObjects[i].transform;
                    sockets.Add((socket, socket.localPosition));
                    socket.position = ornament.transform.position;
                    foreach (var renderer in socket.GetComponentsInChildren<MeshRenderer>(true)) Hide(renderer);
                }
                Hide(body);
            }

            private void Hide(Renderer renderer)
            {
                original.Add((renderer, renderer.forceRenderingOff));
                renderer.forceRenderingOff = true;
            }

            internal void UpdateSlots(int[] values)
            {
                for (int i = 0; i < mounts.Length; i++)
                    mounts[i].SetActive(Array.IndexOf(values, i) >= 0);
            }

            internal void Restore()
            {
                foreach (var part in original) if (part.part) part.part.forceRenderingOff = part.wasHidden;
                foreach (var socket in sockets) if (socket.target) socket.target.localPosition = socket.position;
                if (root) { root.SetActive(false); Object.Destroy(root); }
            }
        }

        // Start, local deposits, and received Photon snapshots all pass through this method.
        [HarmonyPatch(typeof(ScoutStatue), "OnAmuletsChanged")]
        private static class Changed
        {
            private static void Postfix(ScoutStatue __instance) => Refresh(__instance);
        }

        [HarmonyPatch(typeof(ScoutStatue), "RPC_InsertAmulet")]
        private static class Insert
        {
            private static bool Prefix(ScoutStatue __instance, int amuletType) =>
                !IsTree(__instance) || amuletType < 0 || amuletType > 3 ||
                (WinterTreeOffering.AllowsInsert(__instance, amuletType) && Array.IndexOf(Slots(__instance), amuletType) < 0);

            private static void Postfix(ScoutStatue __instance, int amuletType, GameObject ___spawnedGem_master, bool __runOriginal)
            {
                if (!__runOriginal || !PhotonNetwork.IsMasterClient || !IsTree(__instance)) return;
                var tree = trees[__instance];
                if (tree.WarpStarted || Array.IndexOf(Slots(__instance), -1) >= 0) return;
                if (amuletType >= 0 && amuletType <= 3 && !___spawnedGem_master)
                {
                    // Someone may have taken the Strange Gem before the last ornament went in.
                    respawnGem(__instance);
                }
                else if (amuletType == -2 && ___spawnedGem_master &&
                    ___spawnedGem_master.TryGetComponent<Action_WarpToBiome>(out var travel) &&
                    travel.segmentToWarpTo == Segment.Void)
                {
                    // The gem handles the fade and takes the whole party to the Void.
                    tree.WarpStarted = true;
                    travel.RunAction();
                }
            }
        }

        [HarmonyPatch(typeof(ScoutStatue), nameof(ScoutStatue.GetName))]
        private static class Label
        {
            private static void Postfix(ScoutStatue __instance, ref string __result)
            {
                if (IsTree(__instance)) __result = "Summit Christmas tree";
            }
        }

        [HarmonyPatch(typeof(ScoutStatue), nameof(ScoutStatue.GetInteractionText))]
        private static class ActionLabel
        {
            private static void Postfix(ScoutStatue __instance, ref string __result)
            {
                if (!IsTree(__instance)) return;
                var item = Character.localCharacter ? Character.localCharacter.data.currentItem : null;
                if (item && item.TryGetComponent<AmuletBase>(out var amulet) && amulet.amuletIndex >= 0 && amulet.amuletIndex <= 3)
                    __result = amulet.amuletIndex == 3 ? "Place star" : "Hang ornament";
            }
        }
    }
}
