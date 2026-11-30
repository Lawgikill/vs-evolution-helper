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
    }

    /// <summary>What the app knows about the game: the catalog (cached on disk) and the live run, fed by the mod.</summary>
    internal sealed class Session
    {
        private readonly Dispatcher _ui;
        private string _heldSignature = "";
        private bool _runSnapshotTaken;
        private List<string> _knownAvailable; // the last run's store at its start + held (cached on disk)

        public CatalogIndex Index { get; private set; }
        public LiveState State { get; private set; }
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
            UI.IconStore.Load();
            try { if (File.Exists(Paths.AvailableCache)) _knownAvailable = Json.Parse<List<string>>(File.ReadAllText(Paths.AvailableCache)); }
            catch (Exception ex) { Log.Warn("Could not read cached availability: " + ex.Message); }
        }

        /// <summary>
        /// What can still be had: in a run, held items plus the run's store; otherwise everything unlocked.
        /// Unknown (older mod, no save info) counts as everything.
        /// </summary>
        public Availability Availability()
        {
            if (Index == null) return EvolutionHelper.Shared.Availability.Everything;
            var state = State;
            return InRun
                ? EvolutionHelper.Shared.Availability.ForRun(Index, (state.Held ?? new List<HeldItem>()).Select(h => h.Id), state.Pool, _knownAvailable)
                : EvolutionHelper.Shared.Availability.FromUnlocks(Index, _knownAvailable);
        }

        /// <summary>
        /// At the start of a run the game's store lists everything that can show up (unlocked, not sealed, DLC content
        /// on): remember it, plus what's held, as "unlocked" for the Grimoire when no run is going.
        /// </summary>
        private void SnapshotRun(LiveState state)
        {
            if (!state.InRun) { _runSnapshotTaken = false; return; }
            if (_runSnapshotTaken || state.Pool == null || state.Pool.Count == 0) return;
            _runSnapshotTaken = true;
            var available = new HashSet<string>(state.Pool);
            if (state.Held != null) available.UnionWith(state.Held.Select(h => h.Id));
            _knownAvailable = available.ToList();
            try { Paths.Ensure(); File.WriteAllText(Paths.AvailableCache, Json.Write(_knownAvailable)); }
            catch (Exception ex) { Log.Warn("Could not cache availability: " + ex.Message); }
            Log.Info($"Run started: {_knownAvailable.Count} items can show up");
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
                case MessageTypes.State when msg.State != null:
                    State = msg.State;
                    SnapshotRun(State);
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
                if (!connected) { State = null; _heldSignature = ""; _runSnapshotTaken = false; }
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
