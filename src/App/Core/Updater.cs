using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;

namespace VSEvolutionHelper.Core
{
    /// <summary>manifest.json, attached to every GitHub release by tools/release.ps1.</summary>
    internal sealed class ReleaseManifest
    {
        public string Version { get; set; }
        public ReleaseAsset App { get; set; }
        public ReleaseAsset Mod { get; set; }
        public MelonLoaderAsset MelonLoader { get; set; }
        /// <summary>Microsoft's portable .NET 6 runtime, for PCs that don't have it (MelonLoader runs on it).</summary>
        public ReleaseAsset DotnetRuntime { get; set; }
        /// <summary>Steam build ids of the game this release was tested against.</summary>
        public List<string> TestedSteamBuilds { get; set; } = new List<string>();
        public string Notes { get; set; }
    }

    internal class ReleaseAsset
    {
        public string Version { get; set; }
        public string Url { get; set; }
        public string Sha256 { get; set; }
        public long Size { get; set; }
    }

    internal sealed class MelonLoaderAsset : ReleaseAsset
    {
        /// <summary>FileVersion of MelonLoader\net6\MelonLoader.dll, used to tell whether it is already installed.</summary>
        public string FileVersion { get; set; }
    }

    internal static class Updater
    {
        private static readonly HttpClient Http = CreateClient();

        /// <summary>Set by --manifest to test a release before publishing it.</summary>
        public static string ManifestOverride { get; set; }

        public static string ReleasesPage => $"https://github.com/{BuildInfo.RepoOwner}/{BuildInfo.RepoName}/releases/latest";
        private static string ManifestUrl => ManifestOverride ??
            $"https://github.com/{BuildInfo.RepoOwner}/{BuildInfo.RepoName}/releases/latest/download/manifest.json";

        private static HttpClient CreateClient()
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            var client = new HttpClient(new HttpClientHandler { AllowAutoRedirect = true }) { Timeout = TimeSpan.FromMinutes(5) };
            client.DefaultRequestHeaders.UserAgent.ParseAdd($"VSEvolutionHelper/{BuildInfo.Version}");
            return client;
        }

        public static async Task<ReleaseManifest> FetchManifestAsync(CancellationToken ct = default)
        {
            string json;
            if (IsLocal(ManifestUrl, out var localPath)) json = File.ReadAllText(localPath);
            else
            {
                // Avoid stale CDN copies of "latest".
                var url = ManifestUrl + (ManifestUrl.Contains("?") ? "&" : "?") + "t=" + DateTime.UtcNow.Ticks;
                using (var resp = await Http.GetAsync(url, ct).ConfigureAwait(false))
                {
                    if (resp.StatusCode == HttpStatusCode.NotFound) throw new InvalidOperationException("No release has been published yet.");
                    resp.EnsureSuccessStatusCode();
                    json = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
                }
            }
            var manifest = Json.Parse<ReleaseManifest>(json);
            if (manifest?.Mod?.Url == null || manifest.MelonLoader?.Url == null) throw new InvalidDataException("The release manifest is incomplete.");
            return manifest;
        }

        /// <summary>Downloads (or reuses a cached copy of) an asset and verifies its SHA-256.</summary>
        public static async Task<string> DownloadAsync(ReleaseAsset asset, string fileName, IProgress<string> progress, CancellationToken ct = default)
        {
            Directory.CreateDirectory(Paths.Downloads);
            var expected = (asset.Sha256 ?? "").ToLowerInvariant();
            var target = Path.Combine(Paths.Downloads, (expected.Length >= 12 ? expected.Substring(0, 12) + "_" : "") + fileName);
            if (File.Exists(target) && Sha256(target) == expected) return target;

            var temp = target + ".part";
            if (IsLocal(asset.Url, out var localPath))
            {
                File.Copy(localPath, temp, true);
            }
            else
            {
                using (var resp = await Http.GetAsync(asset.Url, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false))
                {
                    resp.EnsureSuccessStatusCode();
                    long total = resp.Content.Headers.ContentLength ?? asset.Size;
                    using (var src = await resp.Content.ReadAsStreamAsync().ConfigureAwait(false))
                    using (var dst = File.Create(temp))
                    {
                        var buffer = new byte[81920];
                        long done = 0; int read; var lastReport = DateTime.MinValue;
                        while ((read = await src.ReadAsync(buffer, 0, buffer.Length, ct).ConfigureAwait(false)) > 0)
                        {
                            await dst.WriteAsync(buffer, 0, read, ct).ConfigureAwait(false);
                            done += read;
                            if (total > 0 && DateTime.UtcNow - lastReport > TimeSpan.FromMilliseconds(250))
                            {
                                lastReport = DateTime.UtcNow;
                                progress?.Report($"Downloading {fileName}… {done * 100 / total}%");
                            }
                        }
                    }
                }
            }

            var actual = Sha256(temp);
            if (expected.Length > 0 && actual != expected)
            {
                File.Delete(temp);
                throw new InvalidDataException($"{fileName} failed its integrity check (download corrupted?). Try again.");
            }
            if (File.Exists(target)) File.Delete(target);
            File.Move(temp, target);
            return target;
        }

        public static bool AppUpdateAvailable(ReleaseManifest m)
        {
            var remote = Versions.Parse(m?.App?.Version);
            return remote != null && m.App.Url != null && remote > Versions.Current;
        }

        /// <summary>
        /// Replaces the running exe with the new version and starts it. Windows lets a running exe be renamed,
        /// so: current → .old, download → current, start it, and the caller exits.
        /// </summary>
        public static async Task SelfUpdateAsync(ReleaseManifest m, IProgress<string> progress)
        {
            var downloaded = await DownloadAsync(m.App, "VSEvolutionHelper.exe", progress).ConfigureAwait(false);
            var exe = Process.GetCurrentProcess().MainModule.FileName;
            var old = exe + ".old";
            var fresh = exe + ".new";
            File.Copy(downloaded, fresh, true);
            if (File.Exists(old)) File.Delete(old);
            File.Move(exe, old);
            File.Move(fresh, exe);
            Log.Info($"App updated to {m.App.Version}; restarting.");
            Process.Start(new ProcessStartInfo(exe, "--updated") { UseShellExecute = false });
        }

        /// <summary>Removes the previous exe left behind by a self-update.</summary>
        public static void CleanupAfterUpdate()
        {
            Task.Run(async () =>
            {
                var old = Process.GetCurrentProcess().MainModule.FileName + ".old";
                for (int i = 0; i < 10 && File.Exists(old); i++)
                {
                    try { File.Delete(old); } catch { await Task.Delay(1000).ConfigureAwait(false); }
                }
            });
        }

        public static string Sha256(string path)
        {
            using (var sha = SHA256.Create())
            using (var s = File.OpenRead(path))
                return BitConverter.ToString(sha.ComputeHash(s)).Replace("-", "").ToLowerInvariant();
        }

        private static bool IsLocal(string url, out string path)
        {
            path = null;
            if (string.IsNullOrEmpty(url)) return false;
            if (Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.IsFile) { path = uri.LocalPath; return true; }
            if (!url.StartsWith("http", StringComparison.OrdinalIgnoreCase) && File.Exists(url)) { path = url; return true; }
            return false;
        }
    }
}
