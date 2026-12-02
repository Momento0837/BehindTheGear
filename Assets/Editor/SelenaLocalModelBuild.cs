#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using BehindTheGear.HideOut;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using Debug = UnityEngine.Debug;

// Selena's local model (SelenaLocalServer) in the Editor and in Windows builds.
//   Tools > HideOut > Selena local model > Choose folder...   folder with llama-server.exe (+ DLLs) and model.gguf.
//                                                            Saved per PC (EditorPrefs), never under Assets/ or in git.
//   Tools > HideOut > Selena local model > Smoke test        starts the server outside Play mode, asks for a few lines,
//                                                            reports times and stops it (Logs/SelenaLocalModel/smoke.txt).
//   Build: when a folder is chosen, its files are copied to <Game>_Data/StreamingAssets/Selena after a Windows build.
//          No folder chosen: builds are exactly as before (Selena uses the line pool).
public sealed class SelenaLocalModelBuild : IPostprocessBuildWithReport
{
    private const string Menu = "Tools/HideOut/Selena local model/";
    public int callbackOrder => 100;

    [MenuItem(Menu + "Choose folder...")]
    private static void Choose()
    {
        string folder = EditorUtility.OpenFolderPanel("Folder with llama-server.exe and model.gguf", SelenaLocalServer.Folder, "");
        if (string.IsNullOrEmpty(folder)) return;
        if (!SelenaLocalServer.FilesPresent(folder))
        {
            Debug.LogWarning($"[Selena] {folder} needs {SelenaLocalServer.ServerFile} and {SelenaLocalServer.ModelFile}. Nothing changed.");
            return;
        }
        SetFolder(folder);
    }

    public static void SetFolder(string folder)
    {
        EditorPrefs.SetString(SelenaLocalServer.EditorFolderPref, folder);
        Debug.Log("[Selena] Local model folder: " + folder);
    }

    [MenuItem(Menu + "Use the Python server instead (clear folder)")]
    private static void Clear()
    {
        EditorPrefs.DeleteKey(SelenaLocalServer.EditorFolderPref);
        Debug.Log("[Selena] Local model folder cleared: lines come from the Python server (or the pool) as before.");
    }

    public void OnPostprocessBuild(BuildReport report)
    {
        if (report.summary.platform != BuildTarget.StandaloneWindows64 && report.summary.platform != BuildTarget.StandaloneWindows) return;
        string folder = SelenaLocalServer.Folder;
        if (!SelenaLocalServer.FilesPresent(folder)) { Debug.Log("[Selena] No local model folder chosen: build without the model."); return; }
        string output = report.summary.outputPath;
        string data = Path.Combine(Path.GetDirectoryName(output), Path.GetFileNameWithoutExtension(output) + "_Data", "StreamingAssets", SelenaLocalServer.FolderName);
        Directory.CreateDirectory(data);
        long bytes = 0;
        foreach (string file in Directory.GetFiles(folder))
        {
            File.Copy(file, Path.Combine(data, Path.GetFileName(file)), true);
            bytes += new FileInfo(file).Length;
        }
        Debug.Log($"[Selena] Local model copied into the build: {data} ({bytes / 1048576} MB).");
    }

    // ---------- Smoke test (no Play mode) ----------

    private static readonly SelenaRawState[] SmokeStates =
    {
        new() { eventId = "returned", health = "hurt", stamina = "fresh", clinicStatus = "ready", potionDelivery = "cooldown_wait", lastMap = "포레스트" },
        new() { eventId = "clinic_cooldown", health = "badly_hurt", stamina = "tired", clinicStatus = "cooldown_wait", potionDelivery = "ready" },
        new() { eventId = "after_heal", health = "slightly_hurt", stamina = "fresh", clinicStatus = "cooldown_wait", potionDelivery = "cooldown_wait" },
        new() { eventId = "leaving", health = "critical", stamina = "exhausted", clinicStatus = "cooldown_wait", potionDelivery = "cooldown_wait" },
        new() { eventId = "new_equipment", health = "healthy", stamina = "fresh", clinicStatus = "ready", potionDelivery = "ready", gearKind = "weapon", gearName = "강철 검" },
        new() { eventId = "potion_refilled", health = "healthy", stamina = "tired", clinicStatus = "ready", potionDelivery = "ready" },
    };

    private static Task smoke;

    [MenuItem(Menu + "Smoke test")]
    public static void SmokeTest()
    {
        if (smoke != null && !smoke.IsCompleted) { Debug.Log("[Selena] Smoke test already running."); return; }
        if (!SelenaLocalServer.Available) { Write($"FAILED: local model not available (folder '{SelenaLocalServer.Folder}', state {SelenaLocalServer.State} {SelenaLocalServer.FailReason})"); return; }
        SelenaLocalServer.EnsureStarted();
        smoke = Run();
    }

    private static async Task Run()
    {
        var sb = new StringBuilder();
        bool ok = true;
        try
        {
            var clock = Stopwatch.StartNew();
            while (SelenaLocalServer.State == SelenaLocalServer.Status.Starting) await Task.Delay(100);
            if (SelenaLocalServer.State != SelenaLocalServer.Status.Ready) throw new Exception("server " + SelenaLocalServer.State + " " + SelenaLocalServer.FailReason);
            sb.AppendLine($"server ready after {clock.Elapsed.TotalSeconds:0.0}s");
            var recent = new List<string>();
            foreach (bool fast in new[] { true, false })
                foreach (var state in SmokeStates)
                {
                    var reply = await SelenaLocalServer.GenerateAsync(state, recent, fast, 1);
                    if (reply == null || reply.attempts == 0) { ok = false; sb.AppendLine($"{state.eventId}: no answer"); continue; }
                    sb.AppendLine($"{(fast ? "fast" : "full")} {reply.slot,-20} {reply.ms,6} ms  {reply.attempts} candidates  {reply.text ?? "(none passed -> pool)"}");
                    if (reply.text != null) { recent.Add(reply.text); if (recent.Count > 2) recent.RemoveAt(0); }
                }
        }
        catch (Exception e) { ok = false; sb.AppendLine("exception: " + e.Message); }
        finally { SelenaLocalServer.Stop(); }
        Write((ok ? "PASSED\n" : "FAILED\n") + sb);
    }

    private static void Write(string report)
    {
        Directory.CreateDirectory("Logs/SelenaLocalModel");
        File.WriteAllText("Logs/SelenaLocalModel/smoke.txt", report, new UTF8Encoding(false));
        Debug.Log("[Selena] Smoke test\n" + report);
    }
}
#endif
