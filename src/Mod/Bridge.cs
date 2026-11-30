using System;
using System.IO;
using System.IO.Pipes;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using EvolutionHelper.Shared;
using MelonLoader;

namespace EvolutionHelper
{
    /// <summary>
    /// Streams the catalog and live state to the companion app over a local named pipe.
    /// Runs on its own background thread and never touches game objects: the main thread hands it
    /// finished JSON strings. If the app isn't running, it quietly retries every few seconds.
    /// </summary>
    internal static class Bridge
    {
        private static readonly JsonSerializerOptions JsonOptions = new()
        {
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        };

        private static readonly object Gate = new();
        private static readonly AutoResetEvent Wake = new(false);
        private static Thread _thread;
        private static volatile bool _running;
        private static volatile bool _connected;

        private static string _helloJson;
        private static string _catalogJson;
        private static int _catalogVersion;
        private static string _stateJson;
        private static int _stateVersion;

        public static bool Connected => _connected;

        public static void Start(string modVersion)
        {
            if (_thread != null) return;
            _helloJson = JsonSerializer.Serialize(new Message { Type = MessageTypes.Hello, ModVersion = modVersion }, JsonOptions);
            _running = true;
            _thread = new Thread(Run) { IsBackground = true, Name = "EvolutionHelper.Bridge" };
            _thread.Start();
        }

        public static void Stop()
        {
            _running = false;
            Wake.Set();
        }

        public static void PublishCatalog(Catalog catalog, string gameVersion)
        {
            var json = JsonSerializer.Serialize(new Message
            {
                Type = MessageTypes.Catalog,
                GameVersion = gameVersion,
                Catalog = catalog,
            }, JsonOptions);
            lock (Gate)
            {
                if (json == _catalogJson) return;
                _catalogJson = json;
                _catalogVersion++;
            }
            Wake.Set();
        }

        public static void PublishState(LiveState state)
        {
            var json = JsonSerializer.Serialize(new Message { Type = MessageTypes.State, State = state }, JsonOptions);
            lock (Gate)
            {
                if (json == _stateJson) return;
                _stateJson = json;
                _stateVersion++;
            }
            Wake.Set();
        }

        private static void Run()
        {
            const string ping = "{\"Type\":\"" + MessageTypes.Ping + "\"}";
            bool loggedError = false;
            while (_running)
            {
                try
                {
                    // Connect() busy-waits while no server exists, so only try when the app's pipe is there.
                    if (!ServerExists()) { Thread.Sleep(3000); continue; }
                    using var pipe = new NamedPipeClientStream(".", PipeInfo.Name, PipeDirection.Out);
                    pipe.Connect(1000);
                    using var writer = new StreamWriter(pipe, new UTF8Encoding(false)) { AutoFlush = true, NewLine = "\n" };
                    _connected = true;
                    MelonLogger.Msg("Companion app connected.");
                    writer.WriteLine(_helloJson);

                    int sentCatalog = -1, sentState = -1;
                    var lastWrite = DateTime.UtcNow;
                    while (_running)
                    {
                        string catalog = null, state = null;
                        lock (Gate)
                        {
                            if (_catalogJson != null && _catalogVersion != sentCatalog) { catalog = _catalogJson; sentCatalog = _catalogVersion; }
                            if (_stateJson != null && _stateVersion != sentState) { state = _stateJson; sentState = _stateVersion; }
                        }
                        if (catalog != null) writer.WriteLine(catalog);
                        if (state != null) writer.WriteLine(state);
                        if (catalog != null || state != null) lastWrite = DateTime.UtcNow;
                        else if (DateTime.UtcNow - lastWrite > TimeSpan.FromSeconds(2))
                        {
                            writer.WriteLine(ping); // notices a closed app within a couple of seconds
                            lastWrite = DateTime.UtcNow;
                        }
                        Wake.WaitOne(500);
                    }
                }
                catch (TimeoutException) { }
                catch (IOException) { }
                catch (Exception ex)
                {
                    if (!loggedError) { loggedError = true; MelonLogger.Warning("Companion link error: " + ex.Message); }
                }

                if (_connected)
                {
                    _connected = false;
                    MelonLogger.Msg("Companion app disconnected.");
                }
                if (_running) Thread.Sleep(2500);
            }
        }

        private static bool ServerExists()
        {
            try
            {
                foreach (var path in Directory.EnumerateFiles(@"\\.\pipe\"))
                    if (path.EndsWith(PipeInfo.Name, StringComparison.OrdinalIgnoreCase)) return true;
                return false;
            }
            catch { return true; } // can't enumerate: fall back to simply trying
        }
    }
}
