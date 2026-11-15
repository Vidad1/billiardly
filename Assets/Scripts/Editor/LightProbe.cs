using UnityEngine;
using UnityEngine.Rendering;

namespace PocketHex.EditorTools
{
    /// <summary>Отладка: свет в открытой сцене (солнце, тени, туман, окружение, пост-обработка).</summary>
    public static class LightProbe
    {
        public static string Lights()
        {
            var sb = new System.Text.StringBuilder();
            foreach (var l in Object.FindObjectsByType<Light>())
                sb.Append($"[{l.gameObject.scene.name}/{l.name} {l.type} I={l.intensity:0.##} col={l.color} shadows={l.shadows} rot={l.transform.eulerAngles:F0} on={l.isActiveAndEnabled}] ");
            sb.Append($"fog={RenderSettings.fog} {RenderSettings.fogStartDistance}-{RenderSettings.fogEndDistance} col={RenderSettings.fogColor} ambient={RenderSettings.ambientMode} sky={RenderSettings.ambientSkyColor} int={RenderSettings.ambientIntensity} sun={(RenderSettings.sun != null ? RenderSettings.sun.name : "-")} ");
            foreach (var v in Object.FindObjectsByType<Volume>()) sb.Append($"[volume {v.name} profile={(v.sharedProfile != null ? v.sharedProfile.name : "-")} w={v.weight}] ");
            return sb.ToString();
        }

        /// <summary>Главной камере: «post=0|1,shadows=0|1» — проверить, что гасит тени.</summary>
        public static string CameraFlags(string args)
        {
            var cam = Camera.main;
            var data = cam.GetComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
            foreach (var kv in args.Split(','))
            {
                var p = kv.Split('=');
                bool on = p[1] == "1";
                if (p[0] == "post") data.renderPostProcessing = on;
                if (p[0] == "shadows") data.renderShadows = on;
            }

            var urp = UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline as UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset;
            return $"post={data.renderPostProcessing} shadows={data.renderShadows} hdr={cam.allowHDR} shadowDist={urp?.shadowDistance} cascades={urp?.shadowCascadeCount} renderer={data.scriptableRenderer?.GetType().Name}";
        }

        /// <summary>Снять кадр с камеры по имени: «имя|путь.png».</summary>
        public static string RenderCamera(string args)
        {
            var parts = args.Split('|');
            Camera cam = null;
            foreach (var c in Object.FindObjectsByType<Camera>(FindObjectsInactive.Include))
                if (c.name == parts[0]) cam = c;
            if (cam == null) return "нет камеры " + parts[0];
            var rt = new RenderTexture(1600, 900, 24);
            var prev = cam.targetTexture;
            bool enabled = cam.enabled;
            cam.enabled = true;
            cam.targetTexture = rt;
            var request = new RenderPipeline.StandardRequest { destination = rt };
            if (RenderPipeline.SupportsRenderRequest(cam, request)) RenderPipeline.SubmitRenderRequest(cam, request);
            else cam.Render();
            cam.targetTexture = prev;
            cam.enabled = enabled;
            var active = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(1600, 900, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, 1600, 900), 0, 0);
            tex.Apply();
            RenderTexture.active = active;
            System.IO.File.WriteAllBytes(parts[1], tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            rt.Release();
            return "снято " + parts[1] + $" postFX={cam.GetComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>()?.renderPostProcessing} depth={cam.depth} tag={cam.tag}";
        }
    }
}
