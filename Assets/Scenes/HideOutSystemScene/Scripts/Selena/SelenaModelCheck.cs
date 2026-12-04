using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using UnityEngine;

namespace BehindTheGear.HideOut
{
    // Nothing from a Selena model folder is run unless the folder holds exactly the files listed in
    // Resources/Dialogue/Selena/selena_model_manifest.json (kept in git), byte for byte (SHA-256).
    // The folder itself comes from outside git (GitHub Releases zip, or a build's StreamingAssets/Selena), so a
    // damaged download, a file a virus scanner half-removed or a swapped program is caught here and Selena simply
    // keeps the reviewed line pool.
    //   - every listed file must be there with the listed size and hash;
    //   - no other program, library or model file may be in the folder or below it (a stray DLL next to
    //     llama-server.exe would be loaded by it);
    //   - the listed files are kept open, read-only for everyone else, from the check until the server stops, so
    //     they cannot be swapped between the check and their use.
    public static class SelenaModelCheck
    {
        [Serializable] public sealed class Entry { public string name; public long size; public string sha256; }
        [Serializable] public sealed class Manifest { public string model; public Entry[] files; }

        public const string ManifestResource = "Dialogue/Selena/selena_model_manifest";
        private static readonly string[] Runnable = { ".exe", ".dll", ".gguf", ".com", ".bat", ".cmd", ".ps1", ".vbs", ".js", ".scr", ".cpl", ".ocx", ".sys", ".msi" };

        // Main thread (Resources.Load). null: no usable manifest, so nothing may run.
        public static Manifest Load()
        {
            var asset = Resources.Load<TextAsset>(ManifestResource);
            if (asset == null) return null;
            try
            {
                var manifest = JsonUtility.FromJson<Manifest>(asset.text);
                return manifest?.files != null && manifest.files.Length > 0 ? manifest : null;
            }
            catch (Exception) { return null; }
        }

        // Any thread. null = the folder is exactly the expected model. On success the listed files stay open in
        // `held` (the caller closes them with Release when the server has stopped); on failure nothing is held.
        public static string Verify(string folder, Manifest manifest, List<FileStream> held)
        {
            if (manifest == null) return "no manifest";
            if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder)) return "folder missing";
            folder = Path.GetFullPath(folder).TrimEnd('\\', '/');
            var expected = new Dictionary<string, Entry>(StringComparer.OrdinalIgnoreCase);
            foreach (var entry in manifest.files)
            {
                if (entry == null || string.IsNullOrEmpty(entry.name) || entry.name != Path.GetFileName(entry.name) || string.IsNullOrEmpty(entry.sha256))
                    return "bad manifest entry";
                expected[entry.name] = entry;
            }
            string stray = Stray(folder, expected);
            if (stray != null) return stray;
            try
            {
                foreach (var entry in expected.Values)
                {
                    string path = Path.Combine(folder, entry.name);
                    if (!File.Exists(path)) { Release(held); return "missing " + entry.name; }
                    // FileShare.Read: others may read (the server does), nobody may write, rename or delete it.
                    var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16);
                    held.Add(stream);
                    if (stream.Length != entry.size) { Release(held); return "size differs: " + entry.name; }
                    if (!string.Equals(Sha256(stream), entry.sha256, StringComparison.OrdinalIgnoreCase)) { Release(held); return "content differs: " + entry.name; }
                }
            }
            catch (Exception e) { Release(held); return "could not read the files: " + e.Message; }
            // Once more, now that the listed files are locked: nothing new may have been put next to them.
            stray = Stray(folder, expected);
            if (stray != null) { Release(held); return stray; }
            return null;
        }

        public static void Release(List<FileStream> held)
        {
            if (held == null) return;
            foreach (var stream in held) { try { stream.Dispose(); } catch (Exception) { } }
            held.Clear();
        }

        // A program, library or model file that is not in the manifest, or that sits in a subfolder.
        private static string Stray(string folder, Dictionary<string, Entry> expected)
        {
            foreach (string file in Directory.GetFiles(folder, "*", SearchOption.AllDirectories))
            {
                if (Array.IndexOf(Runnable, Path.GetExtension(file).ToLowerInvariant()) < 0) continue;
                bool topLevel = string.Equals(Path.GetDirectoryName(Path.GetFullPath(file)), folder, StringComparison.OrdinalIgnoreCase);
                if (!topLevel || !expected.ContainsKey(Path.GetFileName(file)))
                    return "unexpected file " + file.Substring(folder.Length).TrimStart('\\', '/');
            }
            return null;
        }

        // ---------- SHA-256 ----------

        // Windows CNG (about 1 GB/s); Mono's managed SHA-256 takes about 9 s for the 1.2 GB model.
        public static string Sha256(Stream stream)
        {
            stream.Position = 0;
            byte[] digest = null;
            try { digest = CngSha256(stream); }
            catch (Exception) { digest = null; }
            if (digest == null)
            {
                stream.Position = 0;
                using var sha = System.Security.Cryptography.SHA256.Create();
                digest = sha.ComputeHash(stream);
            }
            return BitConverter.ToString(digest).Replace("-", string.Empty).ToLowerInvariant();
        }

        private static byte[] CngSha256(Stream stream)
        {
            if (Environment.OSVersion.Platform != PlatformID.Win32NT) return null; // (Application.* is main thread only)
            IntPtr algorithm = IntPtr.Zero, hash = IntPtr.Zero;
            try
            {
                if (BCryptOpenAlgorithmProvider(out algorithm, "SHA256", null, 0) != 0) return null;
                if (BCryptCreateHash(algorithm, out hash, IntPtr.Zero, 0, IntPtr.Zero, 0, 0) != 0) return null;
                var buffer = new byte[4 << 20];
                int read;
                while ((read = stream.Read(buffer, 0, buffer.Length)) > 0)
                    if (BCryptHashData(hash, buffer, read, 0) != 0) return null;
                var digest = new byte[32];
                return BCryptFinishHash(hash, digest, digest.Length, 0) == 0 ? digest : null;
            }
            finally
            {
                if (hash != IntPtr.Zero) BCryptDestroyHash(hash);
                if (algorithm != IntPtr.Zero) BCryptCloseAlgorithmProvider(algorithm, 0);
            }
        }

        [DllImport("bcrypt.dll", CharSet = CharSet.Unicode)] private static extern int BCryptOpenAlgorithmProvider(out IntPtr algorithm, string id, string implementation, int flags);
        [DllImport("bcrypt.dll")] private static extern int BCryptCreateHash(IntPtr algorithm, out IntPtr hash, IntPtr hashObject, int hashObjectLength, IntPtr secret, int secretLength, int flags);
        [DllImport("bcrypt.dll")] private static extern int BCryptHashData(IntPtr hash, byte[] input, int length, int flags);
        [DllImport("bcrypt.dll")] private static extern int BCryptFinishHash(IntPtr hash, byte[] output, int length, int flags);
        [DllImport("bcrypt.dll")] private static extern int BCryptDestroyHash(IntPtr hash);
        [DllImport("bcrypt.dll")] private static extern int BCryptCloseAlgorithmProvider(IntPtr algorithm, int flags);
    }
}
