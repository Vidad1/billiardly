using System.Collections.Generic;
using UnityEngine;

namespace PocketHex.Gameplay
{
    /// <summary>
    /// Editor preview of the pockets: the table prefab holds a baked copy of what <see cref="PocketTrim"/> and
    /// <see cref="PocketFx"/> build in a Normal match (wood, irons, pits, the cloth with its cut-outs, the re-cut cushions),
    /// so the table looks right in the Scene and Game views without pressing Play.
    /// In Play it undoes itself first thing (Awake): the model's own meshes come back, the baked objects go away,
    /// and the pockets are built at run time exactly as before. Baked by the editor tool PocketPreviewBaker.
    /// </summary>
    public sealed class PocketPreview : MonoBehaviour
    {
        [System.Serializable]
        public struct Swap
        {
            public MeshFilter filter;
            public Mesh original;
        }

        [System.Serializable]
        public struct Toggle
        {
            public Renderer renderer;
            public bool enabledInPlay;
        }

        public List<Swap> swaps = new List<Swap>();
        public List<Toggle> toggles = new List<Toggle>();
        public List<GameObject> baked = new List<GameObject>();

        private void Awake()
        {
            if (!Application.isPlaying) return;
            Restore();
            Destroy(this);
        }

        /// <summary>The model as it was before the bake (the run-time code starts from it).</summary>
        public void Restore()
        {
            foreach (var s in swaps)
                if (s.filter != null && s.original != null) s.filter.sharedMesh = s.original;
            foreach (var t in toggles)
                if (t.renderer != null) t.renderer.enabled = t.enabledInPlay;
            foreach (var go in baked)
            {
                if (go == null) continue;
                go.SetActive(false); // gone at once, before anything looks for the trim's objects by name
                if (Application.isPlaying) Destroy(go);
                else DestroyImmediate(go);
            }

            baked.Clear();
            swaps.Clear();
            toggles.Clear();
        }
    }
}
