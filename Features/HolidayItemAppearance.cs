using System;
using System.Collections.Generic;
using UnityEngine;

namespace PeakWinterEvent
{
    internal sealed class HolidayItemAppearance : MonoBehaviour
    {
        internal Component Target;
        internal readonly List<GameObject> Attachments = new List<GameObject>();

        private readonly List<MeshSwap> swaps = new List<MeshSwap>();
        private readonly List<(Renderer Part, bool ForceOff)> hidden = new List<(Renderer, bool)>();

        private sealed class MeshSwap
        {
            internal MeshFilter Filter;
            internal SkinnedMeshRenderer Skin;
            internal Renderer Renderer;
            internal Mesh Original;
            internal Mesh Winter;
            internal Material[] PreviousMaterials;
            internal Material[] WinterMaterials;
            internal Mesh Mesh
            {
                get => Skin ? Skin.sharedMesh : Filter.sharedMesh;
                set
                {
                    if (Skin) Skin.sharedMesh = value;
                    else Filter.sharedMesh = value;
                }
            }
        }

        internal void Replace(Renderer renderer, Mesh mesh, Material[] materials)
        {
            var swap = new MeshSwap
            {
                Filter = renderer.GetComponent<MeshFilter>(),
                Skin = renderer as SkinnedMeshRenderer,
                Renderer = renderer,
                PreviousMaterials = renderer.sharedMaterials,
                WinterMaterials = materials,
                Winter = mesh
            };
            if (!swap.Filter && !swap.Skin) throw new InvalidOperationException("Missing mesh on " + renderer.name);
            swap.Original = swap.Mesh;
            swaps.Add(swap);
            if (swap.Original != mesh) swap.Mesh = mesh;
            renderer.sharedMaterials = materials;
        }

        internal void Hide(Renderer renderer)
        {
            hidden.Add((renderer, renderer.forceRenderingOff));
            renderer.forceRenderingOff = true;
        }

        private void OnEnable()
        {
            if (Target) WinterDecor.Refresh(Target);
        }

        private void OnDestroy() => Release();

        internal void Release()
        {
            if (!ReferenceEquals(Target, null)) HolidayItemSkins.Forget(Target);
            foreach (var swap in swaps)
            {
                if (!swap.Renderer) continue;
                if (swap.Original != swap.Winter && (swap.Filter || swap.Skin) && swap.Mesh == swap.Winter) swap.Mesh = swap.Original;
                var live = swap.Renderer.sharedMaterials;
                if (live.Length == swap.WinterMaterials.Length)
                {
                    bool allWinter = true;
                    for (int i = 0; i < live.Length; i++)
                    {
                        if (live[i] != swap.WinterMaterials[i]) allWinter = false;
                        else if (i < swap.PreviousMaterials.Length) live[i] = swap.PreviousMaterials[i];
                    }
                    swap.Renderer.sharedMaterials = allWinter ? swap.PreviousMaterials : live;
                }
            }
            foreach (var entry in hidden)
                if (entry.Part) entry.Part.forceRenderingOff = entry.ForceOff;
            foreach (var go in Attachments)
                if (go)
                {
                    go.SetActive(false);
                    Destroy(go);
                }
            Attachments.Clear();
            swaps.Clear();
            hidden.Clear();
        }
    }
}
