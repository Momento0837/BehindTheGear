using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace BehindTheGear.HideOut
{
    // Runs Selena's language model inside the player's PC, with no Python and no separate setup:
    //     <folder>/llama-server.exe (+ its DLLs)   llama.cpp, MIT licence
    //     <folder>/model.gguf                      Qwen3-1.7B + Selena 7h LoRA, merged and quantized (Q5_K_M)
    // folder = StreamingAssets/Selena in a build (copied there by SelenaLocalModelBuild). In the Editor: the folder
    // chosen with Tools > HideOut > Selena local model > Choose folder..., otherwise <project>/SelenaModel (next to
    // Assets/, ignored by git; teammates unzip the model release there). The files are never put under Assets/.
    // Before anything in the folder is run, SelenaModelCheck compares it with the manifest kept in git.
    //
    // The server is started the first time Selena needs a line, listens on 127.0.0.1 at a free port only, and is
    // stopped when the game (or Play mode) ends. It is also tied to the game process with a Windows job object, so
    // it cannot outlive a crashed game. Anything missing or failing: Available stays false / State becomes Failed and
    // SelenaRealtime keeps using the reviewed line pool exactly as before.
    //
    // GenerateAsync does what the Python server's POST /line did (line_service.LineService.say): build the model
    // input for the state's slot, sample candidates, keep only candidates SelenaLineRules lets through.
    public static class SelenaLocalServer
    {
        public enum Status { Off, Starting, Ready, Failed }

        public const string FolderName = "Selena", ServerFile = "llama-server.exe", ModelFile = "model.gguf";
        public const string EditorFolderPref = "Selena.LocalModelFolder";
        public const string ProjectFolderName = "SelenaModel"; // <project>/SelenaModel, the Editor's default folder
        public const string PythonServerPref = "off";            // EditorFolderPref value: no local model, Python server
        private const int Candidates = 4;             // One batch, as the trained setup (serve_selena.py --candidates 4).
        // Someone is looking at the screen: fewer candidates finish sooner. Measured on the CPU, 99 states (7g):
        // 2 candidates 2.1 s median / 2.6 s p90 with a line 95-99% of the time; 4 candidates 3.0 s / 3.6 s, 99%.
        private const int WaitingCandidates = 2;
        private const int ContextPerSlot = 1024;      // Longest prompt is about 630 tokens, plus 64 generated.
        private const int MaxNewTokens = 64;
        private const float Temperature = 0.6f;       // serve_selena.py --line-temperature
        private const float StartTimeoutSeconds = 120f;
        private const int MinMemoryMb = 6000, MinProcessors = 4; // Below this the PC keeps the line pool only.

        public static Status State { get; private set; }
        public static string FailReason { get; private set; }
        private static Process process;
        private static IntPtr job;
        private static string baseUrl;
        private static HttpClient http;
        private static bool hooked;
        private static readonly System.Random random = new();
        private static readonly object gate = new();
        private static List<FileStream> heldFiles;   // The checked files, kept read-only until the server stops.
        private static int startId;                  // Bumped by Stop: a check still running for an old start gives up.

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetState()
        {
            Stop(); // Domain reload is off: a server from the previous Play session must not stay behind.
            State = Status.Off; FailReason = null; hooked = false;
        }

#if UNITY_EDITOR
        // Editor only. A script reload wipes the static fields above, so a running server would be left behind with
        // nobody able to stop it (seen: scripts recompiled during Play left two servers running). Stop it first.
        [UnityEditor.InitializeOnLoadMethod]
        private static void StopBeforeScriptReload()
        {
            UnityEditor.AssemblyReloadEvents.beforeAssemblyReload += Stop;
            UnityEditor.EditorApplication.playModeStateChanged += change =>
            {
                if (change == UnityEditor.PlayModeStateChange.ExitingPlayMode) Stop();
            };
        }
#endif

        // ---------- Files ----------

        public static string Folder
        {
            get
            {
#if UNITY_EDITOR
                string chosen = UnityEditor.EditorPrefs.GetString(EditorFolderPref, string.Empty);
                if (chosen == PythonServerPref) return string.Empty;
                return string.IsNullOrEmpty(chosen) ? ProjectFolder : chosen;
#else
                return Path.Combine(Application.streamingAssetsPath, FolderName);
#endif
            }
        }

#if UNITY_EDITOR
        public static string ProjectFolder => Path.GetFullPath(Path.Combine(Application.dataPath, "..", ProjectFolderName));
#endif

        public static bool FilesPresent(string folder)
            => !string.IsNullOrEmpty(folder) && File.Exists(Path.Combine(folder, ServerFile)) && File.Exists(Path.Combine(folder, ModelFile));

        // The model can run here: Windows, files present, rules loaded, PC not too small.
        public static bool Available
        {
            get
            {
                if (State == Status.Failed) return false;
                if (Application.platform != RuntimePlatform.WindowsPlayer && Application.platform != RuntimePlatform.WindowsEditor) return false;
                if (SystemInfo.systemMemorySize < MinMemoryMb || SystemInfo.processorCount < MinProcessors) return false;
                return FilesPresent(Folder) && SelenaLineRules.Shared != null;
            }
        }

        // ---------- Process ----------

        // Starts the server once. Returns at once; State tells how far it got. The file check (about a second for
        // the model) and the start run on a worker thread, so the game never waits for them.
        public static void EnsureStarted()
        {
            if (State != Status.Off || !Available) return;
            var manifest = SelenaModelCheck.Load();
            if (manifest == null) { Fail("has no file list (selena_model_manifest) to check the model against"); return; }
            string folder = Folder;
            int threads = Mathf.Clamp(SystemInfo.processorCount / 2, 2, 8);
            string log = Path.Combine(Application.persistentDataPath, "selena_server.log");
            if (!hooked) { Application.quitting += Stop; hooked = true; }
            http ??= new HttpClient(new HttpClientHandler { UseProxy = false }) { Timeout = TimeSpan.FromSeconds(60) };
            State = Status.Starting;
            int id;
            lock (gate) id = ++startId;
            _ = Task.Run(() => CheckAndStart(id, folder, manifest, threads, log));
        }

        private static async Task CheckAndStart(int id, string folder, SelenaModelCheck.Manifest manifest, int threads, string log)
        {
            var held = new List<FileStream>();
            try
            {
                var clock = Stopwatch.StartNew();
                string problem = SelenaModelCheck.Verify(folder, manifest, held);
                if (problem != null)
                {
                    lock (gate) if (id != startId) return;
                    Fail($"files do not match the expected Selena model ({problem}); nothing in {folder} was run");
                    return;
                }
                long checkedMs = clock.ElapsedMilliseconds;
                int port = FreePort();
                var args = new StringBuilder();
                args.Append("-m \"").Append(Path.Combine(folder, ModelFile)).Append('"');
                args.Append(" --host 127.0.0.1 --port ").Append(port);
                args.Append(" -c ").Append(ContextPerSlot * Candidates).Append(" -np ").Append(Candidates);
                args.Append(" -t ").Append(threads).Append(" -ngl 0 --no-webui --log-file \"").Append(log).Append('"');
                var info = new ProcessStartInfo(Path.Combine(folder, ServerFile), args.ToString())
                {
                    UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = folder,
                    RedirectStandardOutput = false, RedirectStandardError = false,
                };
                Process started;
                lock (gate)
                {
                    if (id != startId || State != Status.Starting) return; // Stopped while checking.
                    started = Process.Start(info);
                    if (started == null) throw new Exception("process did not start");
                    process = started;
                    heldFiles = held;
                    held = null;
                    baseUrl = "http://127.0.0.1:" + port;
                    TieToThisProcess(started);
                }
                KeepFullSpeed(started);
                Debug.Log($"[Selena] Model files checked ({manifest.files.Length} files, {checkedMs} ms). Local model server starting ({threads} threads, port {port}).");
                await WaitReady(started).ConfigureAwait(false);
            }
            catch (Exception e)
            {
                bool current;
                lock (gate) current = id == startId;
                if (current) Fail("could not start: " + e.Message);
            }
            finally { SelenaModelCheck.Release(held); } // Only when the server did not take them over.
        }

        private static async Task WaitReady(Process started)
        {
            var clock = Stopwatch.StartNew();
            while (clock.Elapsed.TotalSeconds < StartTimeoutSeconds)
            {
                if (started != process || State != Status.Starting) return;
                if (started.HasExited) { Fail($"server exited (code {started.ExitCode})"); return; }
                try
                {
                    using var response = await http.GetAsync(baseUrl + "/health").ConfigureAwait(false);
                    if (response.IsSuccessStatusCode)
                    {
                        State = Status.Ready;
                        Debug.Log($"[Selena] Local model server ready in {clock.Elapsed.TotalSeconds:0.0}s.");
                        return;
                    }
                }
                catch (Exception) { /* Not listening yet. */ }
                await Task.Delay(250).ConfigureAwait(false);
            }
            Fail("not ready in time");
        }

        private static void Fail(string reason)
        {
            FailReason = reason;
            State = Status.Failed;
            Debug.LogWarning("[Selena] Local model server " + reason + ". The reviewed line pool is used.");
            Kill();
        }

        public static void Stop()
        {
            lock (gate) startId++;
            Kill();
            if (State != Status.Failed) State = Status.Off;
        }

        private static void Kill()
        {
            Process p;
            List<FileStream> files;
            lock (gate) { p = process; process = null; files = heldFiles; heldFiles = null; }
            try { if (p != null && !p.HasExited) { p.Kill(); p.WaitForExit(3000); } }
            catch (Exception) { /* Already gone. */ }
            try { p?.Dispose(); } catch (Exception) { }
            SelenaModelCheck.Release(files);
            if (job != IntPtr.Zero) { CloseHandle(job); job = IntPtr.Zero; }
        }

        private static int FreePort()
        {
            var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            int port = ((IPEndPoint)listener.LocalEndpoint).Port;
            listener.Stop();
            return port;
        }

        // ---------- Generation ----------

        public sealed class Reply
        {
            public string text;     // null: no candidate passed (the caller uses the line pool)
            public string slot;
            public int attempts;
            public long ms;
        }

        // One line for a state, like line_service.LineService.say. rounds: batches to try at most.
        // fast: answer as soon as one finished candidate passes (someone is looking at the screen).
        // Runs on worker threads; SelenaLineRules is read-only after loading.
        public static async Task<Reply> GenerateAsync(SelenaRawState raw, IReadOnlyList<string> recentLines, bool fast, int rounds)
        {
            var clock = Stopwatch.StartNew();
            var rules = SelenaLineRules.Shared;
            var slot = rules?.Resolve(raw);
            if (slot == null || State != Status.Ready) return null;
            Process running;
            lock (gate) running = process;
            string ended = null;
            try { if (running != null && running.HasExited) ended = $"exited on its own (code {running.ExitCode})"; }
            catch (Exception) { /* Stopped and disposed in the meantime. */ }
            if (running == null) return null; // Being stopped.
            if (ended != null)
            {
                // The server ended by itself (crash, or a virus scanner removed it): say so once and use the pool.
                if (State == Status.Ready) Fail(ended);
                return null;
            }
            var st = rules.Model(raw, slot);
            var recent = SelenaLineRules.CleanRecent(recentLines);
            string prompt = rules.Prompt(st, recent);
            var reply = new Reply { slot = slot.id };
            var passed = new List<string>();
            for (int round = 0; round < Math.Max(1, rounds) && passed.Count == 0; round++)
            {
                List<string> texts = fast
                    ? await StreamBatch(prompt, text => rules.Problems(text, st, recent, slot.id).Count == 0).ConfigureAwait(false)
                    : await Batch(prompt).ConfigureAwait(false);
                foreach (string text in texts)
                {
                    reply.attempts++;
                    if (rules.Problems(text, st, recent, slot.id).Count > 0) continue;
                    string key = SelenaLineRules.Key(text);
                    if (passed.TrueForAll(p => SelenaLineRules.Key(p) != key)) passed.Add(text);
                }
            }
            if (passed.Count > 0) lock (random) reply.text = passed[random.Next(passed.Count)];
            reply.ms = clock.ElapsedMilliseconds;
            return reply;
        }

        // Same sampling as the trained setup (generator.generate_batch): temperature -> top_k 40 -> top_p 0.9,
        // no repetition penalty, at most 64 new tokens. Every llama.cpp extra sampler is switched off.
        // n_cmpl: the server works the prompt out once and writes all candidates from it. (Sending one request per
        // candidate made every server slot read the changed part of the prompt again: about a second more per batch.)
        private static string Body(string prompt, bool stream, int candidates)
        {
            var sb = new StringBuilder(prompt.Length + 400);
            sb.Append("{\"prompt\":").Append(Json(prompt));
            sb.Append(",\"n_predict\":").Append(MaxNewTokens);
            sb.Append(",\"temperature\":").Append(Temperature.ToString(System.Globalization.CultureInfo.InvariantCulture));
            sb.Append(",\"top_k\":40,\"top_p\":0.9,\"min_p\":0,\"typical_p\":1,\"repeat_penalty\":1,\"presence_penalty\":0,\"frequency_penalty\":0");
            sb.Append(",\"samplers\":[\"temperature\",\"top_k\",\"top_p\"],\"stop\":[\"<|im_end|>\",\"<|endoftext|>\"],\"cache_prompt\":true");
            sb.Append(",\"n_cmpl\":").Append(candidates);
            sb.Append(",\"stream\":").Append(stream ? "true" : "false").Append('}');
            return sb.ToString();
        }

        private static string Json(string s)
        {
            var sb = new StringBuilder(s.Length + 16).Append('"');
            foreach (char c in s)
            {
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (c < 0x20) sb.Append("\\u").Append(((int)c).ToString("x4")); else sb.Append(c);
                        break;
                }
            }
            return sb.Append('"').ToString();
        }

        [Serializable] private sealed class Completion { public int index; public string content; public bool stop; }
        [Serializable] private sealed class CompletionList { public Completion[] items; }

        // Four candidates from one request (the server runs them as one batch on its four slots).
        private static async Task<List<string>> Batch(string prompt)
        {
            var texts = new List<string>();
            try
            {
                using var content = new StringContent(Body(prompt, false, Candidates), Encoding.UTF8, "application/json");
                using var response = await http.PostAsync(baseUrl + "/completion", content).ConfigureAwait(false);
                if (!response.IsSuccessStatusCode) return texts;
                // With n_cmpl above one the answer is a JSON array; JsonUtility needs an object around it.
                string json = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                var list = JsonUtility.FromJson<CompletionList>("{\"items\":" + json + "}");
                if (list?.items == null) return texts;
                foreach (var item in list.items)
                    if (item?.content != null) texts.Add(item.content.Trim());
            }
            catch (Exception) { /* A failed batch has no candidates: the caller tries again or uses the pool. */ }
            return texts;
        }

        // Streams the candidates of one request and stops as soon as a finished one passes (generator.early_stop):
        // cancelling aborts the connection, which makes the server drop the candidates still being written.
        // (Only disposing an unfinished response is not enough on Mono: the connection stays taken, and after two of
        // them every later request waited - seen in the smoke test.)
        // A candidate already past the length limit is ignored. Returns the finished candidates only.
        private static async Task<List<string>> StreamBatch(string prompt, Func<string, bool> accept)
        {
            var finished = new List<string>();
            using var cancel = new CancellationTokenSource();
            // ResponseHeadersRead stops HttpClient's timeout once the headers arrive.
            // Bound the body too, or a stalled stream can occupy the generation queue forever.
            cancel.CancelAfter(TimeSpan.FromSeconds(45));
            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Post, baseUrl + "/completion")
                { Content = new StringContent(Body(prompt, true, WaitingCandidates), Encoding.UTF8, "application/json") };
                using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancel.Token).ConfigureAwait(false);
                if (!response.IsSuccessStatusCode) return finished;
                using var stream = await response.Content.ReadAsStreamAsync().ConfigureAwait(false);
                using var cancelRead = cancel.Token.Register(() =>
                {
                    try { stream.Dispose(); } catch (Exception) { }
                });
                using var reader = new StreamReader(stream, Encoding.UTF8);
                var texts = new StringBuilder[WaitingCandidates];
                var steps = new int[WaitingCandidates];
                var tooLong = new bool[WaitingCandidates];
                int writing = WaitingCandidates;
                while (writing > 0)
                {
                    string line = await reader.ReadLineAsync().ConfigureAwait(false);
                    if (line == null) break;
                    if (!line.StartsWith("data:", StringComparison.Ordinal)) continue;
                    var chunk = JsonUtility.FromJson<Completion>(line.Substring(5));
                    if (chunk == null || chunk.index < 0 || chunk.index >= WaitingCandidates) continue;
                    int i = chunk.index;
                    (texts[i] ??= new StringBuilder()).Append(chunk.content);
                    if (chunk.stop)
                    {
                        writing--;
                        if (tooLong[i]) continue;
                        string done = texts[i].ToString().Trim();
                        finished.Add(done);
                        if (accept(done)) { cancel.Cancel(); break; }
                        continue;
                    }
                    steps[i]++;
                    if (!tooLong[i] && steps[i] >= 16 && steps[i] % 4 == 0 && SelenaLineRules.TooLong(texts[i].ToString().Trim()))
                        tooLong[i] = true;
                }
            }
            catch (Exception) { /* The server went away: whatever finished so far is returned. */ }
            return finished;
        }
        // ---------- Windows ----------

        // Job object with "kill on close": when this process ends for any reason, Windows ends the server too.
        private static void TieToThisProcess(Process p)
        {
            try
            {
                job = CreateJobObject(IntPtr.Zero, null);
                if (job == IntPtr.Zero) return;
                var info = new JOBOBJECT_EXTENDED_LIMIT_INFORMATION();
                info.BasicLimitInformation.LimitFlags = 0x2000; // JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE
                int size = Marshal.SizeOf(typeof(JOBOBJECT_EXTENDED_LIMIT_INFORMATION));
                if (!SetInformationJobObject(job, 9, ref info, (uint)size) || !AssignProcessToJobObject(job, p.Handle))
                    Debug.LogWarning("[Selena] Could not tie the model server to the game process; it is still stopped on quit.");
            }
            catch (Exception e) { Debug.LogWarning("[Selena] Job object: " + e.Message); }
        }

        // Windows 11 slows background processes down to save power (EcoQoS). The server always runs behind the game
        // window, so that would make every line much slower (seen with the Python server, serve_selena.py 11/29).
        private static void KeepFullSpeed(Process p)
        {
            try
            {
                var state = new PROCESS_POWER_THROTTLING_STATE { Version = 1, ControlMask = 0x1 | 0x4, StateMask = 0 };
                SetProcessInformation(p.Handle, 4, ref state, (uint)Marshal.SizeOf(typeof(PROCESS_POWER_THROTTLING_STATE)));
            }
            catch (Exception) { /* Older Windows: nothing to switch off. */ }
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct JOBOBJECT_BASIC_LIMIT_INFORMATION
        {
            public long PerProcessUserTimeLimit, PerJobUserTimeLimit;
            public uint LimitFlags;
            public UIntPtr MinimumWorkingSetSize, MaximumWorkingSetSize;
            public uint ActiveProcessLimit;
            public UIntPtr Affinity;
            public uint PriorityClass, SchedulingClass;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct IO_COUNTERS { public ulong ReadOperationCount, WriteOperationCount, OtherOperationCount, ReadTransferCount, WriteTransferCount, OtherTransferCount; }

        [StructLayout(LayoutKind.Sequential)]
        private struct JOBOBJECT_EXTENDED_LIMIT_INFORMATION
        {
            public JOBOBJECT_BASIC_LIMIT_INFORMATION BasicLimitInformation;
            public IO_COUNTERS IoInfo;
            public UIntPtr ProcessMemoryLimit, JobMemoryLimit, PeakProcessMemoryUsed, PeakJobMemoryUsed;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct PROCESS_POWER_THROTTLING_STATE { public uint Version, ControlMask, StateMask; }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr CreateJobObject(IntPtr attributes, string name);
        [DllImport("kernel32.dll")] private static extern bool SetInformationJobObject(IntPtr job, int infoClass, ref JOBOBJECT_EXTENDED_LIMIT_INFORMATION info, uint size);
        [DllImport("kernel32.dll")] private static extern bool AssignProcessToJobObject(IntPtr job, IntPtr process);
        [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr handle);
        [DllImport("kernel32.dll")] private static extern bool SetProcessInformation(IntPtr process, int infoClass, ref PROCESS_POWER_THROTTLING_STATE info, uint size);
    }
}
