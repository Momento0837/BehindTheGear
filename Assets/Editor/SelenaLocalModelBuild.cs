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
//   Default folder: <project>/SelenaModel (next to Assets/, ignored by git). Unzip the model release there; nothing
//   else to set up. Every file is checked against Resources/Dialogue/Selena/selena_model_manifest.json before use.
//   Tools > HideOut > Selena local model > Check model files      checks the current folder, says what is wrong.
//   Tools > HideOut > Selena local model > Choose folder...       another folder (saved per PC in EditorPrefs).
//   Tools > HideOut > Selena local model > Use the project folder (SelenaModel)   back to the default.
//   Tools > HideOut > Selena local model > Use the Python server instead          no local model on this PC.
//   Tools > HideOut > Selena local model > Smoke test             starts the server outside Play mode, asks for a few
//                                                                 lines, reports times, stops it (Logs/SelenaLocalModel/smoke.txt).
//   Tools > HideOut > Selena local model > Update file list from this folder   after a NEW model only: rewrites the
//                                                                 manifest from the current folder (review the git diff).
//   Build: when the folder passes the check, its listed files are copied to <Game>_Data/StreamingAssets/Selena after
//          a Windows build. Otherwise the build has no model (warning) and Selena uses the line pool.
public sealed class SelenaLocalModelBuild : IPostprocessBuildWithReport
{
    private const string Menu = "Tools/HideOut/Selena local model/";
    public int callbackOrder => 100;

    [MenuItem(Menu + "Choose folder...")]
    private static void Choose()
    {
        string folder = EditorUtility.OpenFolderPanel("Folder with llama-server.exe and model.gguf", SelenaLocalServer.Folder, "");
        if (string.IsNullOrEmpty(folder)) return;
        string problem = Check(folder);
        if (problem != null)
        {
            Debug.LogWarning($"[Selena] {folder} is not the expected Selena model ({problem}). Nothing changed.");
            return;
        }
        SetFolder(folder);
    }

    [MenuItem(Menu + "Use the project folder (SelenaModel)")]
    private static void UseProjectFolder()
    {
        EditorPrefs.DeleteKey(SelenaLocalServer.EditorFolderPref);
        Debug.Log("[Selena] Local model folder: " + SelenaLocalServer.ProjectFolder + (SelenaLocalServer.FilesPresent(SelenaLocalServer.ProjectFolder) ? "" : " (empty: unzip the model release there)"));
    }

    [MenuItem(Menu + "Check model files")]
    private static void CheckMenu()
    {
        string folder = SelenaLocalServer.Folder;
        if (string.IsNullOrEmpty(folder)) { Debug.Log("[Selena] No local model on this PC (Python server mode)."); return; }
        string problem = Check(folder);
        if (problem == null) Debug.Log($"[Selena] Model files OK: {folder}");
        else Debug.LogWarning($"[Selena] Model files NOT usable: {folder} ({problem}). Selena uses the line pool.");
    }

    // null = the folder is exactly the model in the manifest. Holds nothing afterwards.
    private static string Check(string folder)
    {
        var held = new List<FileStream>();
        try { return SelenaModelCheck.Verify(folder, SelenaModelCheck.Load(), held); }
        finally { SelenaModelCheck.Release(held); }
    }

    [MenuItem(Menu + "Update file list from this folder (new model only)")]
    private static void UpdateManifest()
    {
        string folder = SelenaLocalServer.Folder;
        if (!SelenaLocalServer.FilesPresent(folder)) { Debug.LogWarning("[Selena] The current folder has no llama-server.exe / model.gguf. Nothing changed."); return; }
        var entries = new List<SelenaModelCheck.Entry>();
        foreach (string file in Directory.GetFiles(folder))
        {
            using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read);
            entries.Add(new SelenaModelCheck.Entry { name = Path.GetFileName(file), size = stream.Length, sha256 = SelenaModelCheck.Sha256(stream) });
        }
        entries.Sort((a, b) => string.CompareOrdinal(a.name, b.name));
        var old = SelenaModelCheck.Load();
        var manifest = new SelenaModelCheck.Manifest { model = old?.model ?? "Selena model", files = entries.ToArray() };
        const string path = "Assets/Resources/Dialogue/Selena/selena_model_manifest.json";
        File.WriteAllText(path, JsonUtility.ToJson(manifest, true) + "\n", new UTF8Encoding(false));
        AssetDatabase.ImportAsset(path);
        Debug.LogWarning($"[Selena] File list rewritten from {folder} ({entries.Count} files). Edit its \"model\" line and review the git diff before committing.");
    }

    public static void SetFolder(string folder)
    {
        EditorPrefs.SetString(SelenaLocalServer.EditorFolderPref, folder);
        Debug.Log("[Selena] Local model folder: " + folder);
    }

    [MenuItem(Menu + "Use the Python server instead")]
    private static void Clear()
    {
        EditorPrefs.SetString(SelenaLocalServer.EditorFolderPref, SelenaLocalServer.PythonServerPref);
        Debug.Log("[Selena] No local model on this PC: lines come from the Python server (or the pool) as before.");
    }

    public void OnPostprocessBuild(BuildReport report)
    {
        if (report.summary.platform != BuildTarget.StandaloneWindows64 && report.summary.platform != BuildTarget.StandaloneWindows) return;
        string folder = SelenaLocalServer.Folder;
        var manifest = SelenaModelCheck.Load();
        var sourceFiles = new List<FileStream>();
        try
        {
            // Easy to miss on a teammate's PC (the model is not in git): such a build only uses the reviewed line pool.
            string problem = SelenaLocalServer.FilesPresent(folder) ? SelenaModelCheck.Verify(folder, manifest, sourceFiles) : "no model files in " + (string.IsNullOrEmpty(folder) ? "(Python server mode)" : folder);
            if (problem != null)
            {
                Debug.LogWarning($"[Selena] This build has NO Selena model ({problem}): Selena uses only the reviewed line pool. "
                    + $"To include it, unzip the model release into {SelenaLocalServer.ProjectFolderName}/ next to Assets/ (or Tools > HideOut > Selena local model > Choose folder...), then build again.");
                return;
            }
            string output = report.summary.outputPath;
            string data = Path.Combine(Path.GetDirectoryName(output), Path.GetFileNameWithoutExtension(output) + "_Data", "StreamingAssets", SelenaLocalServer.FolderName);
            // Rebuilding over a different model can leave old DLLs that make the runtime check fail.
            // Fail explicitly instead of deleting files that might belong to the user.
            var destinationFiles = new List<FileStream>();
            try
            {
                string oldProblem = SelenaModelCheck.Verify(data, manifest, destinationFiles);
                if (oldProblem != null && oldProblem.StartsWith("unexpected file ", StringComparison.Ordinal))
                    throw new BuildFailedException($"[Selena] {data} contains an obsolete or unrelated model file ({oldProblem}). Build into a fresh output folder. No existing model files were removed.");
            }
            finally { SelenaModelCheck.Release(destinationFiles); }
            Directory.CreateDirectory(data);
            long bytes = 0;
            foreach (var entry in manifest.files) // Keep the source files locked from validation through the copy.
            {
                string file = Path.Combine(folder, entry.name);
                File.Copy(file, Path.Combine(data, entry.name), true);
                bytes += new FileInfo(file).Length;
            }
            string copiedProblem = Check(data);
            if (copiedProblem != null) throw new BuildFailedException("[Selena] Copied model validation failed: " + copiedProblem);
            Debug.Log($"[Selena] Local model copied into the build: {data} ({bytes / 1048576} MB, checked).");
        }
        finally { SelenaModelCheck.Release(sourceFiles); }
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
