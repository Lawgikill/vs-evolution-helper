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

        /// <summary>The newest message of one type; only the latest is ever sent.</summary>
        private sealed class Channel
        {
            public string Json;
            public int Version;
        }

        // Sent in this order after connecting: what the app needs first comes first.
        private static readonly Channel CatalogChannel = new(), UnlocksChannel = new(), ProgressChannel = new(), StateChannel = new();
        private static readonly Channel[] Channels = { CatalogChannel, UnlocksChannel, ProgressChannel, StateChannel };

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

        public static void PublishCatalog(Catalog catalog, string gameVersion) =>
            Publish(CatalogChannel, new Message { Type = MessageTypes.Catalog, GameVersion = gameVersion, Catalog = catalog });

        public static void PublishState(LiveState state) =>
            Publish(StateChannel, new Message { Type = MessageTypes.State, State = state });

        public static void PublishUnlocks(UnlockGuide guide) =>
            Publish(UnlocksChannel, new Message { Type = MessageTypes.Unlocks, Unlocks = guide });

        public static void PublishProgress(UnlockProgress progress) =>
            Publish(ProgressChannel, new Message { Type = MessageTypes.Progress, Progress = progress });

        private static void Publish(Channel channel, Message message)
        {
            var json = JsonSerializer.Serialize(message, JsonOptions);
            lock (Gate)
            {
                if (json == channel.Json) return;
                channel.Json = json;
                channel.Version++;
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

                    var sent = new int[Channels.Length];
                    for (int i = 0; i < sent.Length; i++) sent[i] = -1;
                    var lastWrite = DateTime.UtcNow;
                    var pending = new string[Channels.Length];
                    while (_running)
                    {
                        bool any = false;
                        lock (Gate)
                        {
                            for (int i = 0; i < Channels.Length; i++)
                            {
                                pending[i] = null;
                                var ch = Channels[i];
                                if (ch.Json != null && ch.Version != sent[i]) { pending[i] = ch.Json; sent[i] = ch.Version; any = true; }
                            }
                        }
                        foreach (var json in pending) if (json != null) writer.WriteLine(json);
                        if (any) lastWrite = DateTime.UtcNow;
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
