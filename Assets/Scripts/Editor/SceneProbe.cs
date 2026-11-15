using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace PocketHex.EditorTools
{
    /// <summary>Отладка (DevBridge): что открыто в редакторе — сцены и камеры с положением.</summary>
    public static class SceneProbe
    {
        public static string Cameras()
        {
            var sb = new System.Text.StringBuilder();
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                var s = SceneManager.GetSceneAt(i);
                sb.Append($"сцена {s.path} изменена={s.isDirty}; ");
            }

            foreach (var cam in Object.FindObjectsByType<Camera>(FindObjectsInactive.Include))
            {
                var t = cam.transform;
                sb.Append($"[{cam.gameObject.scene.name}/{Path(t)} pos={t.position.ToString("F3")} rot={t.eulerAngles.ToString("F2")} fov={cam.fieldOfView:0.#} active={cam.gameObject.activeInHierarchy}] ");
            }

            var sel = Selection.activeTransform;
            if (sel != null) sb.Append($"выделено: {Path(sel)} pos={sel.position.ToString("F3")} rot={sel.eulerAngles.ToString("F2")}");
            var view = SceneView.lastActiveSceneView;
            if (view != null) sb.Append($" | вид сцены: pivot={view.pivot.ToString("F2")} rot={view.rotation.eulerAngles.ToString("F2")} cam={view.camera.transform.position.ToString("F2")}");
            return sb.ToString();
        }

        private static string Path(Transform t) => t.parent == null ? t.name : Path(t.parent) + "/" + t.name;
    }
}
