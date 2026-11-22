using System;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.Compilation;
using UnityEditor.SceneManagement;
using UnityEditor.TestTools.TestRunner.Api;
using UnityEngine;
using UnityEngine.Rendering;

namespace PocketHex.DevBridge
{
    /// <summary>
    /// Development tool: lets you control the open Editor from the terminal.
    /// A command is written as one line into Temp/DevBridge/cmd: "&lt;id&gt; &lt;command&gt; [argument]".
    /// The result appears in Temp/DevBridge/result-&lt;id&gt;.txt.
    /// Commands: ping, refresh, tests, play, stop, open &lt;scene&gt;, menu &lt;path&gt;, screenshot &lt;file&gt;.
    /// Works only in the Editor and is not included in the game build.
    /// </summary>
    [InitializeOnLoad]
    internal static class DevBridge
    {
        private const string Dir = "Temp/DevBridge";
        private static readonly string CmdPath = Path.Combine(Dir, "cmd");
        private static double _nextPoll;

        static DevBridge()
        {
            Directory.CreateDirectory(Dir);
            File.WriteAllText(Path.Combine(Dir, "status.txt"), $"ready {DateTime.Now:O}\n");
            EditorApplication.update += Poll;
            CompilationPipeline.compilationStarted += _ =>
                File.WriteAllText(Path.Combine(Dir, "compile.txt"), $"compiling {DateTime.Now:O}\n");
            CompilationPipeline.assemblyCompilationFinished += OnAssemblyCompiled;
        }

        private static void OnAssemblyCompiled(string assembly, CompilerMessage[] messages)
        {
            var sb = new StringBuilder();
            foreach (var m in messages)
            {
                if (m.type == CompilerMessageType.Error)
                    sb.AppendLine($"ERROR {m.file}:{m.line} {m.message}");
            }

            if (sb.Length > 0)
                File.AppendAllText(Path.Combine(Dir, "compile.txt"), $"[{Path.GetFileName(assembly)}]\n{sb}");
        }

        private static void Poll()
        {
            if (EditorApplication.timeSinceStartup < _nextPoll) return;
            _nextPoll = EditorApplication.timeSinceStartup + 0.5;
            if (!File.Exists(CmdPath)) return;

            string line;
            try
            {
                line = File.ReadAllText(CmdPath).Trim();
                File.Delete(CmdPath);
            }
            catch (IOException)
            {
                return;
            }

            var parts = line.Split(new[] { ' ' }, 3);
            if (parts.Length < 2) return;
            string id = parts[0], cmd = parts[1], arg = parts.Length > 2 ? parts[2] : string.Empty;
            try
            {
                Execute(id, cmd, arg);
            }
            catch (Exception e)
            {
                WriteResult(id, $"error {e}");
            }
        }

        private static void Execute(string id, string cmd, string arg)
        {
            switch (cmd)
            {
                case "ping":
                    WriteResult(id, $"pong playing={EditorApplication.isPlaying} compiling={EditorApplication.isCompiling}");
                    break;
                case "refresh":
                    File.WriteAllText(Path.Combine(Dir, "compile.txt"), $"idle {DateTime.Now:O}\n");
                    AssetDatabase.Refresh(ImportAssetOptions.ForceUpdate);
                    WriteResult(id, "refreshed");
                    break;
                case "tests":
                    // The Test Runner asks about an unsaved scene with a modal dialog — that blocks the Editor.
                    var active = EditorSceneManager.GetActiveScene();
                    if (active.isDirty || string.IsNullOrEmpty(active.path) || !File.Exists(active.path))
                    {
                        WriteResult(id, $"error active scene '{active.path}' unsaved or missing — open a saved scene first");
                        break;
                    }

                    RunTests(id);
                    break;
                case "play":
                    EditorApplication.isPlaying = true;
                    WriteResult(id, "entering play mode");
                    break;
                case "stop":
                    EditorApplication.isPlaying = false;
                    WriteResult(id, "stopped");
                    break;
                case "open":
                    if (EditorSceneManager.GetActiveScene().isDirty)
                    {
                        WriteResult(id, "error active scene has unsaved changes");
                        break;
                    }

                    EditorSceneManager.OpenScene(arg, OpenSceneMode.Single);
                    WriteResult(id, $"opened {arg}");
                    break;
                case "save":
                    WriteResult(id, EditorSceneManager.SaveOpenScenes() ? "saved" : "error save failed");
                    break;
                case "menu":
                    WriteResult(id, EditorApplication.ExecuteMenuItem(arg) ? "ok" : "error menu item not found");
                    break;
                case "screenshot":
                    WriteResult(id, Screenshot(arg));
                    break;
                case "gameshot":
                    // A shot of the Game window including the UI (IMGUI) — the file appears at the end of the frame.
                    ScreenCapture.CaptureScreenshot(arg);
                    WriteResult(id, $"requested {arg}");
                    break;
                case "invoke":
                    WriteResult(id, InvokeStatic(arg));
                    break;
                default:
                    WriteResult(id, $"error unknown command {cmd}");
                    break;
            }
        }

        private static string Screenshot(string file)
        {
            var cam = Camera.main;
            if (cam == null) return "error no main camera";
            var rt = new RenderTexture(1600, 900, 24);
            var prev = cam.targetTexture;
            try
            {
                var request = new RenderPipeline.StandardRequest { destination = rt };
                if (RenderPipeline.SupportsRenderRequest(cam, request))
                    RenderPipeline.SubmitRenderRequest(cam, request);
                else
                {
                    cam.targetTexture = rt;
                    cam.Render();
                }

                var active = RenderTexture.active;
                RenderTexture.active = rt;
                var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
                tex.Apply();
                RenderTexture.active = active;
                File.WriteAllBytes(file, tex.EncodeToPNG());
                UnityEngine.Object.DestroyImmediate(tex);
                return $"saved {file}";
            }
            finally
            {
                cam.targetTexture = prev;
                rt.Release();
                UnityEngine.Object.DestroyImmediate(rt);
            }
        }

        /// <summary>Call a public static parameterless method: "Full.Type.Name.Method".</summary>
        private static string InvokeStatic(string fullName)
        {
            // Type.Method or Type.Method(string) — one string argument
            string arg = null;
            int open = fullName.IndexOf('(');
            if (open > 0 && fullName.EndsWith(")"))
            {
                arg = fullName.Substring(open + 1, fullName.Length - open - 2);
                fullName = fullName.Substring(0, open);
            }

            int dot = fullName.LastIndexOf('.');
            if (dot <= 0) return "error expected Type.Method";
            string typeName = fullName.Substring(0, dot), methodName = fullName.Substring(dot + 1);
            foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                var type = asm.GetType(typeName);
                var method = type?.GetMethod(methodName, System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
                if (method == null) continue;
                var result = method.Invoke(null, method.GetParameters().Length == 1 ? new object[] { arg } : null);
                return $"ok {result}";
            }

            return $"error method not found {fullName}";
        }

        private static void RunTests(string id)
        {
            var api = ScriptableObject.CreateInstance<TestRunnerApi>();
            api.RegisterCallbacks(new TestCallbacks(id));
            api.Execute(new ExecutionSettings(new Filter { testMode = TestMode.EditMode }));
            File.WriteAllText(Path.Combine(Dir, $"result-{id}.txt.pending"), "running\n");
        }

        internal static void WriteResult(string id, string text)
        {
            File.WriteAllText(Path.Combine(Dir, $"result-{id}.txt"), text + "\n");
        }

        private sealed class TestCallbacks : ICallbacks
        {
            private readonly string _id;
            public TestCallbacks(string id) => _id = id;

            public void RunStarted(ITestAdaptor testsToRun) { }
            public void TestStarted(ITestAdaptor test) { }
            public void TestFinished(ITestResultAdaptor result) { }

            public void RunFinished(ITestResultAdaptor result)
            {
                var sb = new StringBuilder();
                sb.AppendLine($"passed={result.PassCount} failed={result.FailCount} skipped={result.SkipCount} inconclusive={result.InconclusiveCount}");
                AppendFailures(result, sb);
                WriteResult(_id, sb.ToString());
                var pending = Path.Combine(Dir, $"result-{_id}.txt.pending");
                if (File.Exists(pending)) File.Delete(pending);
            }

            private static void AppendFailures(ITestResultAdaptor r, StringBuilder sb)
            {
                if (!r.HasChildren && r.TestStatus == TestStatus.Failed)
                    sb.AppendLine($"FAIL {r.FullName}: {r.Message}");
                if (!r.HasChildren) return;
                foreach (var c in r.Children) AppendFailures(c, sb);
            }
        }
    }
}
