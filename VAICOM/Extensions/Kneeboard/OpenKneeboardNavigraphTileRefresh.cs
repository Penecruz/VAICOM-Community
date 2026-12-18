using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using VAICOM.Static;

namespace VAICOM.Extensions.Kneeboard
{
    internal static class OpenKneeboardNavigraphTileRefresh
    {
        internal sealed class Context
        {
            public string Theatre;
            public long SessionId;
            public double? Latitude;
            public double? Longitude;
        }

        private sealed class Tile
        {
            public int Z { get; set; }
            public int X { get; set; }
            public int Y { get; set; }
            public bool Night { get; set; }
            public string Layer { get; set; }
        }

        private static readonly object Sync = new object();
        private static CancellationTokenSource hostCancellation;
        private static Context currentContext;
        private static long nextSessionId;

        internal static Context GetCurrentContext()
        {
            lock (Sync) return currentContext;
        }

        internal static void Start(Func<Context> getContext)
        {
            lock (Sync)
            {
                if (hostCancellation != null) return;
                hostCancellation = new CancellationTokenSource();
                CancellationTokenSource source = hostCancellation;
                Task.Run(() => MonitorAsync(getContext, source));
            }
        }

        internal static void Stop()
        {
            lock (Sync)
            {
                if (hostCancellation == null) return;
                hostCancellation.Cancel();
                hostCancellation = null;
                currentContext = null;
            }
        }

        internal static void RecordTile(string theatre, int z, int x, int y, bool night, string layer)
        {
            if (z < 0 || z > 18 || x < 0 || y < 0 || x >= (1 << z) || y >= (1 << z)) return;
            try
            {
                string folder = GetIndexFolder(theatre);
                Directory.CreateDirectory(folder);
                string key = layer + "_" + (night ? "night" : "day") + "_" + z + "_" + x + "_" + y;
                string path = Path.Combine(folder, Hash(key) + ".json");
                if (File.Exists(path)) return;

                string json = JsonConvert.SerializeObject(new Tile { Z = z, X = x, Y = y, Night = night, Layer = layer });
                try
                {
                    using (var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    using (var writer = new StreamWriter(stream, Encoding.UTF8)) writer.Write(json);
                }
                catch (IOException)
                {
                    if (!File.Exists(path)) throw;
                }
            }
            catch (Exception ex)
            {
                Log.Write("Navigraph tile index write failed: " + ex.Message, Colors.Warning);
            }
        }

        private static async Task MonitorAsync(Func<Context> getContext, CancellationTokenSource source)
        {
            CancellationToken hostToken = source.Token;
            CancellationTokenSource sessionCancellation = null;
            Task worker = null;
            string theatre = null;
            long sessionId = 0;
            try
            {
                while (!hostToken.IsCancellationRequested)
                {
                    Context context = getContext();
                    string currentTheatre = context == null ? null : context.Theatre;
                    if (!string.Equals(theatre, currentTheatre, StringComparison.OrdinalIgnoreCase))
                    {
                        if (sessionCancellation != null) sessionCancellation.Cancel();
                        theatre = currentTheatre;
                        sessionId = Interlocked.Increment(ref nextSessionId);
                    }
                    if (context != null) context.SessionId = sessionId;
                    lock (Sync)
                    {
                        if (!ReferenceEquals(hostCancellation, source)) return;
                        currentContext = context;
                    }

                    if (worker != null && worker.IsCompleted)
                    {
                        await worker.ConfigureAwait(false);
                        worker = null;
                        sessionCancellation.Dispose();
                        sessionCancellation = null;
                    }

                    if (worker == null && !string.IsNullOrWhiteSpace(theatre))
                    {
                        sessionCancellation = CancellationTokenSource.CreateLinkedTokenSource(hostToken);
                        Context initial = context;
                        CancellationToken token = sessionCancellation.Token;
                        worker = Task.Run(() => RefreshAsync(initial, GetCurrentContext, token));
                    }
                    await Task.Delay(TimeSpan.FromSeconds(1), hostToken).ConfigureAwait(false);
                }
            }
            catch (OperationCanceledException) when (hostToken.IsCancellationRequested) { }
            catch (Exception ex)
            {
                Log.Write("Navigraph background tile monitor stopped: " + ex.Message, Colors.Warning);
            }
            finally
            {
                lock (Sync)
                {
                    if (ReferenceEquals(hostCancellation, source))
                    {
                        hostCancellation = null;
                        currentContext = null;
                    }
                }
                if (sessionCancellation != null) sessionCancellation.Cancel();
                if (worker != null)
                {
                    try { await worker.ConfigureAwait(false); }
                    catch (OperationCanceledException) { }
                    catch (Exception ex) { Log.Write("Navigraph background tile refresh stopped: " + ex.Message, Colors.Warning); }
                }
                if (sessionCancellation != null) sessionCancellation.Dispose();
                source.Dispose();
            }
        }

        private static async Task RefreshAsync(Context initial, Func<Context> getContext, CancellationToken token)
        {
            try
            {
                while (true)
                {
                    token.ThrowIfCancellationRequested();
                    Context current = getContext();
                    if (current == null || !string.Equals(current.Theatre, initial.Theatre, StringComparison.OrdinalIgnoreCase)) return;
                    List<Tile> tiles = ReadIndex(initial.Theatre);
                    foreach (Tile tile in tiles.OrderBy(t => Distance(t, current)))
                    {
                        token.ThrowIfCancellationRequested();
                        if (!OpenKneeboardNavigraphApiProxy.EnrouteTileNeedsRefresh(tile.Z, tile.X, tile.Y, tile.Night, tile.Layer)) continue;
                        if (!OpenKneeboardNavigraphApiProxy.RefreshEnrouteTile(tile.Z, tile.X, tile.Y, tile.Night, tile.Layer, token))
                        {
                            Log.Write("Navigraph background tile refresh failed; retrying in five minutes.", Colors.Warning);
                            break;
                        }
                        await Task.Delay(TimeSpan.FromSeconds(1), token).ConfigureAwait(false);
                    }
                    await Task.Delay(TimeSpan.FromMinutes(5), token).ConfigureAwait(false);
                }
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { }
            catch (Exception ex)
            {
                Log.Write("Navigraph background tile refresh failed; retrying in five minutes: " + ex.Message, Colors.Warning);
                try { await Task.Delay(TimeSpan.FromMinutes(5), token).ConfigureAwait(false); }
                catch (OperationCanceledException) when (token.IsCancellationRequested) { }
            }
        }

        private static List<Tile> ReadIndex(string theatre)
        {
            var tiles = new List<Tile>();
            string folder = GetIndexFolder(theatre);
            if (!Directory.Exists(folder)) return tiles;
            foreach (string path in Directory.EnumerateFiles(folder, "*.json"))
            {
                try
                {
                    Tile tile = JsonConvert.DeserializeObject<Tile>(File.ReadAllText(path));
                    if (tile != null && tile.Z >= 0 && tile.Z <= 18 && tile.X >= 0 && tile.Y >= 0
                        && tile.X < (1 << tile.Z) && tile.Y < (1 << tile.Z)
                        && (tile.Layer == "vfr" || tile.Layer == "ifr.lo" || tile.Layer == "ifr.hi")) tiles.Add(tile);
                    else Log.Write("Navigraph tile index entry is invalid: " + path, Colors.Warning);
                }
                catch (Exception ex)
                {
                    Log.Write("Navigraph tile index read failed: " + ex.Message, Colors.Warning);
                }
            }
            return tiles;
        }

        private static double Distance(Tile tile, Context context)
        {
            if (!context.Latitude.HasValue || !context.Longitude.HasValue) return 0;
            double latitude = Math.Max(-85.05112878, Math.Min(85.05112878, context.Latitude.Value));
            double radians = latitude * Math.PI / 180.0;
            double ownX = (context.Longitude.Value + 180.0) / 360.0;
            double ownY = (1.0 - Math.Log(Math.Tan(radians) + 1.0 / Math.Cos(radians)) / Math.PI) / 2.0;
            double scale = 1 << tile.Z;
            double dx = Math.Abs((tile.X + 0.5) / scale - ownX);
            dx = Math.Min(dx, Math.Abs(1.0 - dx));
            double dy = (tile.Y + 0.5) / scale - ownY;
            return dx * dx + dy * dy;
        }

        private static string GetIndexFolder(string theatre)
        {
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "VAICOM", "NavigraphCache", "TileIndex", Hash(theatre.Trim().ToLowerInvariant()));
        }

        private static string Hash(string value)
        {
            using (SHA256 sha = SHA256.Create())
            {
                byte[] hash = sha.ComputeHash(Encoding.UTF8.GetBytes(value));
                return BitConverter.ToString(hash, 0, 16).Replace("-", "").ToLowerInvariant();
            }
        }
    }
}
