using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using EvolutionHelper.Shared;
using VSEvolutionHelper.Core;

namespace VSEvolutionHelper
{
    internal sealed class CommandLine
    {
        public string Cli;          // --cli status|check|install|uninstall|enable|disable
        public string Manifest;     // --manifest <url or path>: test a release before publishing
        public string GameDir;      // --game <dir>
        public bool Updated;        // --updated: started by a self-update
        public bool Demo;           // --demo: show a made-up run
        public bool DemoPick;       // --demo-pick: ... on the Arma Dio pick-any-passive screen
        public bool DemoFound;      // --demo-found: ... on the "Weapon Found!" screen (Arma Dio)
        public bool DemoFloor;      // --demo-floor: ... with no screen open, so "On this stage" shows near the top
        public string SnapshotDir;  // --snapshot <dir>: save each tab as PNG, then exit
        public bool PortableDotnet; // --portable-dotnet: with --cli install, install the private .NET runtime even if .NET 6 is on the system
        public int? CheckEverySeconds; // --check-every <seconds>: update-check interval (testing; default 2 hours)

        public static CommandLine Parse(string[] args)
        {
            var c = new CommandLine();
            for (int i = 0; i < args.Length; i++)
            {
                string Next() => i + 1 < args.Length ? args[++i] : null;
                switch (args[i].ToLowerInvariant())
                {
                    case "--cli": c.Cli = Next()?.ToLowerInvariant(); break;
                    case "--manifest": c.Manifest = Next(); break;
                    case "--game": c.GameDir = Next(); break;
                    case "--updated": c.Updated = true; break;
                    case "--demo": c.Demo = true; break;
                    case "--demo-pick": c.Demo = c.DemoPick = true; break;
                    case "--demo-found": c.Demo = c.DemoFound = true; break;
                    case "--demo-floor": c.Demo = c.DemoFloor = true; break;
                    case "--snapshot": c.SnapshotDir = Next(); break;
                    case "--portable-dotnet": c.PortableDotnet = true; break;
                    case "--check-every": if (int.TryParse(Next(), out var secs) && secs > 0) c.CheckEverySeconds = secs; break;
                }
            }
            return c;
        }
    }

    /// <summary>Headless commands, demo data and screenshots: for testing and troubleshooting. Output goes to the log.</summary>
    internal static class Dev
    {
        public static async Task<int> RunCliAsync(CommandLine args)
        {
            try
            {
                var settings = Settings.Load();
                var dir = GameLocator.Find(args.GameDir ?? settings.GamePathOverride);
                Log.Info($"CLI '{args.Cli}' (app {BuildInfo.Version}), game: {dir ?? "not found"}");
                var progress = new Progress<string>(p => Log.Info("  " + p));
                switch (args.Cli)
                {
                    case "status":
                        break;
                    case "check":
                        var m = await Updater.FetchManifestAsync();
                        Log.Info($"Latest: app {m.App?.Version}, mod {m.Mod?.Version}, MelonLoader {m.MelonLoader?.Version} ({m.MelonLoader?.FileVersion}), tested builds {string.Join(",", m.TestedSteamBuilds ?? new List<string>())}");
                        break;
                    case "install":
                        await Installer.InstallAsync(dir ?? throw new InvalidOperationException("Game not found"), await Updater.FetchManifestAsync(), progress, args.PortableDotnet);
                        break;
                    case "self-update":
                        var latest = await Updater.FetchManifestAsync();
                        if (Updater.AppUpdateAvailable(latest)) await Updater.SelfUpdateAsync(latest, progress);
                        else Log.Info("App is up to date.");
                        break;
                    case "uninstall": Installer.Uninstall(dir); break;
                    case "enable": Installer.SetEnabled(dir, true); break;
                    case "disable": Installer.SetEnabled(dir, false); break;
                    default:
                        Log.Warn("Unknown CLI command: " + args.Cli);
                        return 2;
                }
                await Task.Delay(100); // let queued progress reports reach the log
                var s = Installer.Status(dir);
                Log.Info($"Status: installed={s.Installed} enabled={s.Enabled} proxy={s.ActiveProxy ?? s.DisabledProxy ?? "-"} " +
                         $"MelonLoader={s.MelonLoaderVersion?.ToString() ?? "-"} mod={s.ModVersion?.ToString() ?? "-"} build={s.SteamBuild} running={s.GameRunning}");
                return 0;
            }
            catch (Exception ex)
            {
                Log.Error($"CLI '{args.Cli}' failed", ex);
                return 1;
            }
        }

        /// <summary>A plausible mid-run state built from the cached catalog, to preview the Live tab.</summary>
        public static void InjectDemo(Session session, bool pick = false, bool found = false, bool floor = false)
        {
            var idx = session.Index;
            if (idx == null) { Log.Warn("--demo needs a cached catalog (run the game with the mod once)."); return; }

            string Id(string name) => idx.Catalog.Items.FirstOrDefault(i => !i.Evolved && string.Equals(i.Name, name, StringComparison.OrdinalIgnoreCase))?.Id;
            HeldItem Held(string name, int level)
            {
                var id = Id(name);
                if (id == null) return null;
                int max = idx.Item(id)?.MaxLevel ?? 8;
                return new HeldItem { Id = id, Level = Math.Min(level, max), MaxLevel = max, IsMax = level >= max };
            }

            var held = new[]
            {
                Held("Whip", 5), Held("Magic Wand", 8), Held("King Bible", 3), Held("Garlic", 2),
                Held("Empty Tome", 1), Held("Hollow Heart", 2), Held("Clover", 1),
            }.Where(h => h != null).ToList();

            var state = new LiveState
            {
                InRun = true,
                Character = "Antonio Belpaese",
                Stage = "Mad Forest",
                FloorItems = found ? null : new List<FloorItem>
                {
                    new FloorItem { Id = "ARMADIO", Direction = "↗", Screens = 2.5f },
                    new FloorItem { Id = Id("Pummarola"), Direction = "←", Screens = 0.5f, OnScreen = true },
                    new FloorItem { Id = Id("Spinach"), Direction = "↓", Screens = 1 },
                    new FloorItem { Id = Id("Armor"), Direction = "↖", Screens = 4 }, // also offered at the demo level-up: "skip it"
                }.Where(f => f.Id != null).ToList(),
                Held = held,
                // Slots (4 weapons and 3 passives held): at the level-up one weapon slot is left, so a new weapon that
                // isn't wanted gets the slot warning; on the Arma Dio grid the weapons are full (a priority pick that
                // needs a weapon is out of reach) and one passive slot is left.
                MaxWeapons = pick ? 4 : 5,
                MaxPassives = pick ? 4 : 6,
                LevelUpOpen = !pick && !found && !floor,
                CanQuickPause = !pick && !found,
                Minimap = new MinimapState { On = true, Width = 300, Opacity = 0.9f, Zoom = 1, ZoomMin = 0.1f, ZoomMax = 5, Shown = true },
                Banished = new[] { "Axe", "Duplicator" }.Select(Id).Where(x => x != null).ToList(),
                Offered = pick || found ? new List<string>() : new[] { "Fire Wand", "Pummarola", "Cross", "Armor" }.Select(Id).Where(x => x != null).ToList(),
            };
            if (found) state.Found = "ARMADIO";
            if (pick)
            {
                // Like the game's Arma Dio grid: every passive you don't hold.
                state.PickOffered = idx.Catalog.Items.Where(i => i.Passive && !i.Evolved && !i.Hidden && held.All(h => h.Id != i.Id))
                    .Select(i => i.Id).Take(24).ToList();
            }
            session.InjectDemo(state);
        }

        public static async Task SnapshotAsync(MainWindow window, string dir)
        {
            Directory.CreateDirectory(dir);
            await Task.Delay(2500); // let the update check and first render settle
            var names = new[] { "live", "priorities", "grimoire", "unlocks", "banished", "minimap", "setup" };
            for (int i = 0; i < names.Length; i++)
            {
                window.SelectTab(i);
                await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                await Task.Delay(400);
                Save(window, Path.Combine(dir, names[i] + ".png"));
            }
            foreach (var popup in Application.Current.Windows.OfType<Views.UpdateDialog>().ToList())
                Save(popup, Path.Combine(dir, "update-popup.png"));
            Log.Info("Snapshots written to " + dir);
        }

        private static void Save(Window window, string path)
        {
            var content = (FrameworkElement)window.Content;
            int w = (int)Math.Ceiling(content.ActualWidth + content.Margin.Left + content.Margin.Right);
            int h = (int)Math.Ceiling(content.ActualHeight + content.Margin.Top + content.Margin.Bottom);
            var background = new DrawingVisual();
            using (var dc = background.RenderOpen())
                dc.DrawRectangle(window.Background, null, new Rect(0, 0, w, h));
            var bmp = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
            bmp.Render(background);
            bmp.Render(content);
            var png = new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(bmp));
            using (var f = File.Create(path)) png.Save(f);
        }
    }
}
