using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;
using EvolutionHelper.Shared;

namespace VSEvolutionHelper.Core
{
    [Flags]
    internal enum SessionChange
    {
        None = 0,
        Connection = 1,
        Catalog = 2,
        State = 4,
        /// <summary>The set of held items or their levels changed (not just a ping or level-up screen change).</summary>
        Held = 8,
        /// <summary>The unlock list or the player's progress changed.</summary>
        Unlocks = 16,
    }

    /// <summary>What the app knows about the game: the catalog (cached on disk) and the live run, fed by the mod.</summary>
    internal sealed class Session
    {
        private readonly Dispatcher _ui;
        private string _heldSignature = "";

        public CatalogIndex Index { get; private set; }
        public LiveState State { get; private set; }
        /// <summary>The game's unlock list and what stages and characters hold (cached on disk).</summary>
        public UnlockGuide Unlocks { get; private set; }
        /// <summary>The player's progress from the save (cached on disk).</summary>
        public UnlockProgress Progress { get; private set; }
        public bool Connected { get; private set; }
        public string ModVersion { get; private set; }
        public string GameVersion { get; private set; }
        public bool InRun => Connected && State != null && State.InRun;

        /// <summary>Raised on the UI thread.</summary>
        public event Action<SessionChange> Changed;

        public Session(Dispatcher ui)
        {
            _ui = ui;
            LoadCachedCatalog();
            Unlocks = LoadCache<UnlockGuide>(Paths.UnlocksCache);
            Progress = LoadCache<UnlockProgress>(Paths.ProgressCache);
            UI.IconStore.Load();
        }

        /// <summary>
        /// What can still be had: in a run, held items plus the run's store; otherwise everything unlocked.
        /// Unknown (older mod, no save info) counts as everything.
        /// </summary>
        public Availability Availability()
        {
            if (Index == null) return EvolutionHelper.Shared.Availability.Everything;
            var state = State;
            if (!InRun) return EvolutionHelper.Shared.Availability.FromUnlocks(Index, Index.Catalog.Unlocked);
            // Choices on the level-up screen can be taken even if the game holds them out of its store meanwhile.
            var heldIds = (state.Held ?? new List<HeldItem>()).Select(h => h.Id).ToList();
            var onStage = (state.FloorItems ?? new List<FloorItem>()).Where(f => f?.Id != null).Select(f => f.Id).ToList();
            // Items only found lying on some stages (Metaglio Left) come from this stage or a pick screen; so do the choices on
            // screen (the game may hold them out of its store meanwhile).
            var extra = onStage.Concat(state.Offered ?? new List<string>()).Concat(state.PickOffered ?? new List<string>()).ToList();
            var available = EvolutionHelper.Shared.Availability.ForRun(Index, heldIds, state.Pool, Index.Catalog.Unlocked)
                .WithoutFloorOnly(Index, heldIds)
                .With(Index, extra);
            // Nothing new of a kind whose slots are all taken can come (except what's lying on the stage).
            var limits = new SlotLimits { Weapons = state.MaxWeapons, Passives = state.MaxPassives };
            var heldMap = EvolutionLogic.HeldMap(state.Held);
            return available.Without(Index, SlotLogic.Shut(Index, heldMap, onStage, limits)).WithRoom(Index, heldMap, onStage, limits);
        }

        private void LoadCachedCatalog()
        {
            try
            {
                if (!File.Exists(Paths.CatalogCache)) return;
                var catalog = Json.Parse<Catalog>(File.ReadAllText(Paths.CatalogCache));
                if (catalog?.Recipes?.Count > 0)
                {
                    Index = new CatalogIndex(catalog);
                    GameVersion = catalog.GameVersion;
                }
            }
            catch (Exception ex) { Log.Warn("Could not read cached catalog: " + ex.Message); }
        }

        private static T LoadCache<T>(string path) where T : class
        {
            try { return File.Exists(path) ? Json.Parse<T>(File.ReadAllText(path)) : null; }
            catch (Exception ex) { Log.Warn($"Could not read {Path.GetFileName(path)}: " + ex.Message); return null; }
        }

        private static void SaveCache(string path, object value)
        {
            try { Paths.Ensure(); File.WriteAllText(path, Json.Write(value)); }
            catch (Exception ex) { Log.Warn($"Could not write {Path.GetFileName(path)}: " + ex.Message); }
        }

        /// <summary>Called on the pipe thread for every line the mod sends.</summary>
        public void OnLine(string line)
        {
            Message msg;
            try { msg = Json.Parse<Message>(line); }
            catch (Exception ex) { Log.Warn("Bad message from mod: " + ex.Message); return; }
            if (msg == null) return;

            if (msg.Type == MessageTypes.Catalog && msg.Catalog != null)
            {
                // Cache for the Grimoire when the game isn't running.
                try { Paths.Ensure(); File.WriteAllText(Paths.CatalogCache, Json.Write(msg.Catalog)); }
                catch (Exception ex) { Log.Warn("Could not cache catalog: " + ex.Message); }
            }
            // Cached for the Unlocks tab when the game isn't running.
            if (msg.Type == MessageTypes.Unlocks && msg.Unlocks != null) SaveCache(Paths.UnlocksCache, msg.Unlocks);
            if (msg.Type == MessageTypes.Progress && msg.Progress != null) SaveCache(Paths.ProgressCache, msg.Progress);
            _ui.BeginInvoke(new Action(() => Apply(msg)));
        }

        private void Apply(Message msg)
        {
            var change = SessionChange.None;
            switch (msg.Type)
            {
                case MessageTypes.Hello:
                    ModVersion = msg.ModVersion;
                    Log.Info($"Mod {msg.ModVersion} connected");
                    break;
                case MessageTypes.Catalog when msg.Catalog != null:
                    if (msg.Catalog.IconsVersion != null && msg.Catalog.IconsVersion != UI.IconStore.Version) UI.IconStore.Load();
                    Index = new CatalogIndex(msg.Catalog);
                    GameVersion = msg.GameVersion ?? msg.Catalog.GameVersion;
                    change |= SessionChange.Catalog | SessionChange.Held;
                    Log.Info($"Catalog received: {msg.Catalog.Items.Count} items, {msg.Catalog.Recipes.Count} recipes (game {GameVersion})");
                    break;
                case MessageTypes.Unlocks when msg.Unlocks != null:
                    Unlocks = msg.Unlocks;
                    change |= SessionChange.Unlocks;
                    Log.Info($"Unlock list received: {msg.Unlocks.Unlocks?.Count ?? 0} unlocks, {msg.Unlocks.Stages?.Count ?? 0} stages");
                    break;
                case MessageTypes.Progress when msg.Progress != null:
                    Progress = msg.Progress;
                    change |= SessionChange.Unlocks;
                    break;
                case MessageTypes.State when msg.State != null:
                    State = msg.State;
                    change |= SessionChange.State;
                    var signature = State.InRun
                        ? string.Join(",", (State.Held ?? new System.Collections.Generic.List<HeldItem>()).Select(h => $"{h.Id}:{h.Level}:{h.IsMax}"))
                          + "|" + (State.Pool?.Count ?? -1) // a banish changes what's still obtainable
                        : "";
                    if (signature != _heldSignature) { _heldSignature = signature; change |= SessionChange.Held; }
                    break;
            }
            if (change != SessionChange.None) Changed?.Invoke(change);
        }

        public void OnConnection(bool connected)
        {
            _ui.BeginInvoke(new Action(() =>
            {
                if (Connected == connected) return;
                Connected = connected;
                if (!connected) { State = null; _heldSignature = ""; }
                Changed?.Invoke(SessionChange.Connection | SessionChange.State | SessionChange.Held);
            }));
        }

        /// <summary>Feeds a made-up run (used by --demo and screenshots).</summary>
        public void InjectDemo(LiveState state)
        {
            Connected = true;
            State = state;
            _heldSignature = Guid.NewGuid().ToString();
            Changed?.Invoke(SessionChange.Connection | SessionChange.State | SessionChange.Held);
        }
    }

    /// <summary>Local named-pipe server the mod connects to. One connection at a time.</summary>
    internal sealed class PipeServer : IDisposable
    {
        private readonly CancellationTokenSource _cts = new CancellationTokenSource();
        private readonly Session _session;

        public PipeServer(Session session) { _session = session; }

        public void Start() => Task.Run(() => LoopAsync(_cts.Token));

        private async Task LoopAsync(CancellationToken ct)
        {
            while (!ct.IsCancellationRequested)
            {
                NamedPipeServerStream server = null;
                bool connected = false;
                try
                {
                    server = new NamedPipeServerStream(PipeInfo.Name, PipeDirection.In, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
                    await server.WaitForConnectionAsync(ct).ConfigureAwait(false);
                    connected = true;
                    _session.OnConnection(true);
                    using (var reader = new StreamReader(server, new UTF8Encoding(false), false, 1 << 16, true))
                    {
                        string line;
                        while (!ct.IsCancellationRequested && (line = await reader.ReadLineAsync().ConfigureAwait(false)) != null)
                            if (line.Length > 0) _session.OnLine(line);
                    }
                }
                catch (OperationCanceledException) { break; }
                catch (IOException ex) { Log.Info("Pipe: " + ex.Message); }
                catch (Exception ex)
                {
                    Log.Error("Pipe server error", ex);
                    try { await Task.Delay(2000, ct).ConfigureAwait(false); } catch (OperationCanceledException) { break; }
                }
                finally
                {
                    try { server?.Dispose(); } catch { }
                    if (connected) _session.OnConnection(false);
                }
            }
        }

        public void Dispose() => _cts.Cancel();
    }
}
