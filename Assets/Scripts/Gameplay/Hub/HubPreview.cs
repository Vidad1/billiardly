using UnityEngine;

namespace PocketHex.Gameplay
{
    /// <summary>
    /// Editor preview of what the room builds in code at run time — the roulette console with its buttons and labels,
    /// the candle flame — so the Scene and Game views look as in the game without pressing Play.
    /// A baked copy (Assets/Prefabs/HubPreview.prefab, made by the editor tool HubPreviewBaker) sits in the Game scene;
    /// in Play it is gone first thing (Awake), before anything looks for objects by name, and the game builds the real ones.
    /// </summary>
    [DefaultExecutionOrder(-10000)]
    public sealed class HubPreview : MonoBehaviour
    {
        private void Awake()
        {
            if (!Application.isPlaying) return;
            gameObject.SetActive(false);
            Destroy(gameObject);
        }
    }
}
