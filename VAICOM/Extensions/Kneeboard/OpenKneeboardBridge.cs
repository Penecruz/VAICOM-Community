using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Numerics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Media.Media3D;
using Microsoft.Win32;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using VAICOM.Client;
using VAICOM.Database;
using VAICOM.Static;

namespace VAICOM
{
    namespace Extensions
    {
        namespace Kneeboard
        {
            public static class OpenKneeboardBridge
            {
                private static readonly object Sync = new object();
                private static readonly object RawServerLogSync = new object();
                private static readonly object StoreLookupSync = new object();
                private static readonly object FastOwnshipSync = new object();
                private static readonly object FastAvBusSync = new object();
                private static readonly SemaphoreSlim RequestDispatchLimiter = new SemaphoreSlim(12, 12);
                private static OpenKneeboardSnapshot snapshot = new OpenKneeboardSnapshot();
                private static string lastAiCrewCommand = "";
                private static bool captureRawServerMessages;
                private static readonly string[] DtcFileExtensions = new[] { ".dtc", ".json" };
                private static readonly string[] EfbChartFileExtensions = new[] { ".svg", ".png", ".jpg", ".jpeg", ".gif", ".bmp", ".webp" };
                private const string RouteSelectionPrefix = "RTE::";
                private const string StoreLookupJsonPlaceholder = "__VAICOM_STORE_LOOKUP_JSON__";
                private const string SavedHistoryTracksFileName = "saved-history-tracks.json";
                private static string storeLookupResolvedPath = "";
                private static DateTime storeLookupLastWriteUtc = DateTime.MinValue;
                private static string storeLookupMapJson = "{}";
                private static string currentSelectedTab = "";
                private static string lastMapMarkerMissionIdentity = "";
                private static List<OpenKneeboardMapMarker> lastMapMarkerSnapshot = new List<OpenKneeboardMapMarker>();
                private static string lastRuntimeRadioMissionIdentity = "";
                private static List<Servers.Server.RadioDevice> lastRuntimeRadioSnapshot = new List<Servers.Server.RadioDevice>();
                private static int consecutiveMapMarkerEmptyFrames;
                private static readonly TimeSpan RuntimeDisconnectGracePeriod = TimeSpan.FromSeconds(4);
                private static long lastRuntimeConnectedUtcTicks;
                private static FastOwnshipState fastOwnship = new FastOwnshipState();
                private static FastAvBusState fastAvBus = new FastAvBusState();
                private static readonly IOpenKneeboardDemProvider ElevationProvider = new SrtmSkadiDemProvider();
                private static readonly object RuntimeSettingsSync = new object();
                private static Func<OpenKneeboardBridgeRuntimeSettings> runtimeSettingsProvider = BuildVoiceAttackRuntimeSettings;

                public sealed class OpenKneeboardBridgeRuntimeSettings
                {
                    public string VaAppsRootPath;
                    public string PluginRootFolderName;
                    public bool OpenKneeboardOutEnabled;
                    public int OpenKneeboardOutPort;
                    public bool OpenKneeboardOutAllowLan;
                    public bool DebugMode;
                    public string PluginReadableVersion;
                    public string PluginSemanticVersion;
                    public string ConfigSubFolder;
                    public string DocumentationSubFolder;
                    public string ExportSubFolder;
                    public string LogfilesSubFolder;
                }

                public static void SetRuntimeSettingsProvider(Func<OpenKneeboardBridgeRuntimeSettings> provider)
                {
                    lock (RuntimeSettingsSync)
                    {
                        runtimeSettingsProvider = provider ?? BuildVoiceAttackRuntimeSettings;
                    }
                }

                public static void UseVoiceAttackRuntimeSettings()
                {
                    SetRuntimeSettingsProvider(null);
                }

                private static OpenKneeboardBridgeRuntimeSettings GetRuntimeSettings()
                {
                    Func<OpenKneeboardBridgeRuntimeSettings> provider;
                    lock (RuntimeSettingsSync)
                    {
                        provider = runtimeSettingsProvider;
                    }

                    OpenKneeboardBridgeRuntimeSettings settings = null;
                    try
                    {
                        if (provider != null)
                        {
                            settings = provider();
                        }
                    }
                    catch
                    {
                    }

                    if (settings == null)
                    {
                        settings = new OpenKneeboardBridgeRuntimeSettings();
                    }

                    if (string.IsNullOrWhiteSpace(settings.PluginRootFolderName)) settings.PluginRootFolderName = Products.Products.Families.Vaicom.VaicomProPlugin.rootfoldername;
                    if (settings.OpenKneeboardOutPort <= 0 || settings.OpenKneeboardOutPort > 65535) settings.OpenKneeboardOutPort = DefaultOpenKneeboardOutPort;
                    if (string.IsNullOrWhiteSpace(settings.PluginReadableVersion)) settings.PluginReadableVersion = "3.1.0";
                    if (string.IsNullOrWhiteSpace(settings.PluginSemanticVersion)) settings.PluginSemanticVersion = "3.1.0";
                    if (string.IsNullOrWhiteSpace(settings.ConfigSubFolder)) settings.ConfigSubFolder = "config";
                    if (string.IsNullOrWhiteSpace(settings.DocumentationSubFolder)) settings.DocumentationSubFolder = "Documentation";
                    if (string.IsNullOrWhiteSpace(settings.ExportSubFolder)) settings.ExportSubFolder = "Export";
                    if (string.IsNullOrWhiteSpace(settings.LogfilesSubFolder)) settings.LogfilesSubFolder = "LogFiles";

                    return settings;
                }

                private static OpenKneeboardBridgeRuntimeSettings BuildVoiceAttackRuntimeSettings()
                {
                    OpenKneeboardBridgeRuntimeSettings settings = new OpenKneeboardBridgeRuntimeSettings();

                    try
                    {
                        settings.VaAppsRootPath = string.IsNullOrWhiteSpace(State.VA_APPS)
                            ? (State.Proxy == null ? "" : Convert.ToString(State.Proxy.SessionState["VA_APPS"]))
                            : State.VA_APPS;
                    }
                    catch
                    {
                        settings.VaAppsRootPath = "";
                    }

                    settings.PluginRootFolderName = Products.Products.Families.Vaicom.VaicomProPlugin.rootfoldername;
                    settings.OpenKneeboardOutEnabled = State.activeconfig != null && State.activeconfig.OpenKneeboard_Out;
                    settings.OpenKneeboardOutPort = State.activeconfig != null ? State.activeconfig.OpenKneeboard_Out_Port : DefaultOpenKneeboardOutPort;
                    settings.OpenKneeboardOutAllowLan = State.activeconfig != null && State.activeconfig.OpenKneeboard_Out_AllowLan;
                    settings.DebugMode = State.activeconfig != null && State.activeconfig.Debugmode;
                    settings.PluginReadableVersion = string.IsNullOrWhiteSpace(State.versionstring) ? State.pluginversionnumber : State.versionstring;
                    settings.PluginSemanticVersion = string.IsNullOrWhiteSpace(State.pluginversionnumber) ? "3.1.0" : State.pluginversionnumber;
                    settings.ConfigSubFolder = AppData.SubFolders.ContainsKey("config") ? AppData.SubFolders["config"] : "config";
                    settings.DocumentationSubFolder = AppData.SubFolders.ContainsKey("documentation") ? AppData.SubFolders["documentation"] : "Documentation";
                    settings.ExportSubFolder = AppData.SubFolders.ContainsKey("export") ? AppData.SubFolders["export"] : "Export";
                    settings.LogfilesSubFolder = AppData.SubFolders.ContainsKey("logfiles") ? AppData.SubFolders["logfiles"] : "LogFiles";
                    return settings;
                }

                private static readonly object RuntimeDataSync = new object();
                private static Func<OpenKneeboardBridgeRuntimeDataSnapshot> runtimeDataSnapshotProvider = BuildVoiceAttackRuntimeDataSnapshot;

                public sealed class OpenKneeboardBridgeRuntimeDataSnapshot
                {
                    public bool ModuleConnected;
                    public string CurrentModuleId;
                    public bool CurrentModuleIsMetric;

                    public bool HasCurrentState;
                    public string CurrentStateModuleId;
                    public string CurrentStateTheatre;
                    public string CurrentStateRoot;
                    public string CurrentStateDcsVersion;
                    public string CurrentStateClientVersion;
                    public string CurrentStateAircraft;
                    public string CurrentStatePlayerUsername;
                    public string CurrentStatePlayerCallsign;
                    public string CurrentStatePlayerModex;
                    public string CurrentStatePlayerCoalition;
                    public string CurrentStateMissionTitle;
                    public string CurrentStateMissionBriefing;
                    public string CurrentStateMissionDetails;
                    public bool CurrentStateMultiplayer;
                    public double CurrentStateTimer;
                    public string CurrentStateSortie;
                    public double CurrentStateTod;
                    public int CurrentStateMissionYear;
                    public int CurrentStateMissionMonth;
                    public int CurrentStateMissionDay;
                    public bool CurrentStateAirborne;
                    public bool HasCurrentStateBpos;
                    public double CurrentStatePosX;
                    public double CurrentStatePosY;
                    public double CurrentStatePosZ;
                    public object CurrentStatePayload;
                    public object CurrentStateDiagnostics;
                    public object CurrentStateMissionDrawings;
                    public List<Servers.Server.RadioDevice> CurrentStateRadios;
                    public Dictionary<string, string> CurrentStateAtcMetars;
                    public Dictionary<string, string> CurrentStateAtcIcaoTypes;
                    public Dictionary<string, List<Servers.Server.DcsUnit>> CurrentStateAvailableRecipients;
                    public int CurrentStateMarkerCount;
                    public bool CurrentStateHasMarkerDetails;
                    public List<Servers.Server.MapMarkerState> CurrentStateMarkerDetails;
                }

                public static void SetRuntimeDataSnapshotProvider(Func<OpenKneeboardBridgeRuntimeDataSnapshot> provider)
                {
                    lock (RuntimeDataSync)
                    {
                        runtimeDataSnapshotProvider = provider ?? BuildVoiceAttackRuntimeDataSnapshot;
                    }
                }

                public static void UseVoiceAttackRuntimeDataSnapshot()
                {
                    SetRuntimeDataSnapshotProvider(null);
                }

                private static OpenKneeboardBridgeRuntimeDataSnapshot GetRuntimeDataSnapshot()
                {
                    Func<OpenKneeboardBridgeRuntimeDataSnapshot> provider;
                    lock (RuntimeDataSync)
                    {
                        provider = runtimeDataSnapshotProvider;
                    }

                    OpenKneeboardBridgeRuntimeDataSnapshot snapshot = null;
                    try
                    {
                        if (provider != null)
                        {
                            snapshot = provider();
                        }
                    }
                    catch
                    {
                    }

                    if (snapshot == null)
                    {
                        snapshot = new OpenKneeboardBridgeRuntimeDataSnapshot();
                    }

                    snapshot.CurrentModuleId = snapshot.CurrentModuleId ?? "";
                    snapshot.CurrentStateModuleId = snapshot.CurrentStateModuleId ?? "";
                    snapshot.CurrentStateTheatre = snapshot.CurrentStateTheatre ?? "";
                    snapshot.CurrentStateRoot = snapshot.CurrentStateRoot ?? "";
                    snapshot.CurrentStateDcsVersion = snapshot.CurrentStateDcsVersion ?? "";
                    snapshot.CurrentStateClientVersion = snapshot.CurrentStateClientVersion ?? "";
                    snapshot.CurrentStateAircraft = snapshot.CurrentStateAircraft ?? "";
                    snapshot.CurrentStatePlayerUsername = snapshot.CurrentStatePlayerUsername ?? "";
                    snapshot.CurrentStatePlayerCallsign = snapshot.CurrentStatePlayerCallsign ?? "";
                    snapshot.CurrentStatePlayerModex = snapshot.CurrentStatePlayerModex ?? "";
                    snapshot.CurrentStatePlayerCoalition = snapshot.CurrentStatePlayerCoalition ?? "";
                    snapshot.CurrentStateMissionTitle = snapshot.CurrentStateMissionTitle ?? "";
                    snapshot.CurrentStateMissionBriefing = snapshot.CurrentStateMissionBriefing ?? "";
                    snapshot.CurrentStateMissionDetails = snapshot.CurrentStateMissionDetails ?? "";
                    snapshot.CurrentStateSortie = snapshot.CurrentStateSortie ?? "";
                    snapshot.CurrentStateRadios = snapshot.CurrentStateRadios ?? new List<Servers.Server.RadioDevice>();
                    snapshot.CurrentStateAtcMetars = snapshot.CurrentStateAtcMetars ?? new Dictionary<string, string>();
                    snapshot.CurrentStateAtcIcaoTypes = snapshot.CurrentStateAtcIcaoTypes ?? new Dictionary<string, string>();
                    snapshot.CurrentStateAvailableRecipients = snapshot.CurrentStateAvailableRecipients ?? new Dictionary<string, List<Servers.Server.DcsUnit>>(StringComparer.OrdinalIgnoreCase);
                    snapshot.CurrentStateMarkerDetails = snapshot.CurrentStateMarkerDetails ?? new List<Servers.Server.MapMarkerState>();
                    return snapshot;
                }

                private static OpenKneeboardBridgeRuntimeDataSnapshot BuildVoiceAttackRuntimeDataSnapshot()
                {
                    OpenKneeboardBridgeRuntimeDataSnapshot snapshot = new OpenKneeboardBridgeRuntimeDataSnapshot();

                    try { snapshot.ModuleConnected = State.moduleConnected; } catch { snapshot.ModuleConnected = false; }
                    try { snapshot.CurrentModuleId = State.currentmodule == null ? "" : (State.currentmodule.Id ?? ""); } catch { snapshot.CurrentModuleId = ""; }
                    try { snapshot.CurrentModuleIsMetric = State.currentmodule != null && State.currentmodule.IsMetric; } catch { snapshot.CurrentModuleIsMetric = false; }

                    try
                    {
                        if (State.currentstate != null)
                        {
                            snapshot.HasCurrentState = true;
                            snapshot.CurrentStateModuleId = State.currentstate.id ?? "";
                            snapshot.CurrentStateTheatre = State.currentstate.theatre ?? "";
                            snapshot.CurrentStateRoot = State.currentstate.root ?? "";
                            snapshot.CurrentStateDcsVersion = State.currentstate.dcsversion ?? "";
                            snapshot.CurrentStateClientVersion = State.currentstate.clientversion ?? "";
                            snapshot.CurrentStateAircraft = State.currentstate.id ?? "";
                            snapshot.CurrentStatePlayerUsername = State.currentstate.playerusername ?? "";
                            snapshot.CurrentStatePlayerCallsign = State.currentstate.playercallsign ?? "";
                            snapshot.CurrentStatePlayerModex = State.currentstate.playermodex ?? "";
                            snapshot.CurrentStatePlayerCoalition = State.currentstate.playercoalition ?? "";
                            snapshot.CurrentStateMissionTitle = State.currentstate.missiontitle ?? "";
                            snapshot.CurrentStateMissionBriefing = State.currentstate.missionbriefing ?? "";
                            snapshot.CurrentStateMissionDetails = State.currentstate.missiondetails ?? "";
                            snapshot.CurrentStateMultiplayer = State.currentstate.multiplayer;
                            snapshot.CurrentStateTimer = State.currentstate.timer;
                            snapshot.CurrentStateSortie = State.currentstate.sortie ?? "";
                            snapshot.CurrentStateTod = State.currentstate.tod;
                            snapshot.CurrentStateMissionYear = State.currentstate.missionyear;
                            snapshot.CurrentStateMissionMonth = State.currentstate.missionmonth;
                            snapshot.CurrentStateMissionDay = State.currentstate.missionday;
                            snapshot.CurrentStateAirborne = State.currentstate.airborne;
                            snapshot.CurrentStatePayload = State.currentstate.payload;
                            snapshot.CurrentStateDiagnostics = State.currentstate.diagnostics;
                            snapshot.CurrentStateMissionDrawings = State.currentstate.missiondrawings;
                            snapshot.CurrentStateRadios = State.currentstate.radios == null
                                ? new List<Servers.Server.RadioDevice>()
                                : new List<Servers.Server.RadioDevice>(State.currentstate.radios);
                            snapshot.CurrentStateAtcMetars = State.currentstate.atcmetars == null
                                ? new Dictionary<string, string>()
                                : new Dictionary<string, string>(State.currentstate.atcmetars);
                            snapshot.CurrentStateAtcIcaoTypes = State.currentstate.atcicaotypes == null
                                ? new Dictionary<string, string>()
                                : new Dictionary<string, string>(State.currentstate.atcicaotypes);
                            snapshot.CurrentStateAvailableRecipients = State.currentstate.availablerecipients == null
                                ? new Dictionary<string, List<Servers.Server.DcsUnit>>(StringComparer.OrdinalIgnoreCase)
                                : new Dictionary<string, List<Servers.Server.DcsUnit>>(State.currentstate.availablerecipients, StringComparer.OrdinalIgnoreCase);

                            if (State.currentstate.riostate != null)
                            {
                                snapshot.CurrentStateMarkerCount = State.currentstate.riostate.markers;
                                snapshot.CurrentStateHasMarkerDetails = State.currentstate.riostate.markerdetails != null;
                                snapshot.CurrentStateMarkerDetails = State.currentstate.riostate.markerdetails == null
                                    ? new List<Servers.Server.MapMarkerState>()
                                    : new List<Servers.Server.MapMarkerState>(State.currentstate.riostate.markerdetails);
                            }

                            if (State.currentstate.bpos != null)
                            {
                                snapshot.HasCurrentStateBpos = true;
                                snapshot.CurrentStatePosX = State.currentstate.bpos.x;
                                snapshot.CurrentStatePosY = State.currentstate.bpos.y;
                                snapshot.CurrentStatePosZ = State.currentstate.bpos.z;
                            }
                        }
                    }
                    catch
                    {
                    }

                    return snapshot;
                }

                private interface IOpenKneeboardDemProvider
                {
                    OpenKneeboardElevationResult GetElevation(OpenKneeboardElevationRequest request);
                }

                private sealed class OpenKneeboardElevationRequest
                {
                    public double Latitude;
                    public double Longitude;
                    public string Theatre;
                }

                private sealed class OpenKneeboardElevationResult
                {
                    public bool Success;
                    public double? ElevationMeters;
                    public string Source;
                    public string Cache;
                    public string TileId;
                    public string Error;
                }

                private sealed class SrtmSkadiDemProvider : IOpenKneeboardDemProvider
                {
                    private const string SourceName = "SRTM30-SKADI";
                    private const string SkadiBaseUrl = "https://elevation-tiles-prod.s3.amazonaws.com/skadi";
                    private const int MaxDecodedTileCacheCount = 10;
                    private const short SrtmVoidValue = unchecked((short)-32768);
                    private static readonly ConcurrentDictionary<string, SrtmTile> TileCache = new ConcurrentDictionary<string, SrtmTile>(StringComparer.OrdinalIgnoreCase);
                    private static readonly LinkedList<string> TileCacheLru = new LinkedList<string>();
                    private static readonly object TileCacheSync = new object();

                    private sealed class SrtmTile
                    {
                        public short[] Samples;
                        public int GridSize;
                    }

                    public OpenKneeboardElevationResult GetElevation(OpenKneeboardElevationRequest request)
                    {
                        OpenKneeboardElevationResult failResult = new OpenKneeboardElevationResult
                        {
                            Success = false,
                            Source = SourceName,
                            Cache = "",
                            TileId = "",
                            Error = "invalid_request"
                        };

                        if (request == null
                            || !IsFinite(request.Latitude)
                            || !IsFinite(request.Longitude)
                            || Math.Abs(request.Latitude) > 90.0
                            || Math.Abs(request.Longitude) > 180.0)
                        {
                            return failResult;
                        }

                        string tileId = BuildTileId(request.Latitude, request.Longitude);
                        if (string.IsNullOrWhiteSpace(tileId))
                        {
                            failResult.Error = "tile_id_unavailable";
                            return failResult;
                        }

                        string theatreFolder = GetOkbDemTheatreFolderPath(request.Theatre, true);
                        if (string.IsNullOrWhiteSpace(theatreFolder))
                        {
                            failResult.TileId = tileId;
                            failResult.Error = "dem_cache_path_unavailable";
                            return failResult;
                        }

                        string tilePath = Path.Combine(theatreFolder, tileId + ".hgt.gz");
                        string cacheHint = File.Exists(tilePath) ? "disk" : "download";

                        if (!File.Exists(tilePath) && !TryDownloadTile(tileId, tilePath))
                        {
                            failResult.TileId = tileId;
                            failResult.Cache = cacheHint;
                            failResult.Error = "tile_download_failed";
                            return failResult;
                        }

                        string cacheMode;
                        string loadError;
                        SrtmTile tile = LoadTile(tileId, tilePath, out cacheMode, out loadError);
                        if (tile == null)
                        {
                            failResult.TileId = tileId;
                            failResult.Cache = cacheHint;
                            failResult.Error = string.IsNullOrWhiteSpace(loadError) ? "tile_decode_failed" : loadError;
                            return failResult;
                        }

                        double? meters = SampleTile(tile, request.Latitude, request.Longitude);
                        if (!meters.HasValue)
                        {
                            failResult.TileId = tileId;
                            failResult.Cache = cacheMode;
                            failResult.Error = "tile_sample_unavailable";
                            return failResult;
                        }

                        return new OpenKneeboardElevationResult
                        {
                            Success = true,
                            ElevationMeters = meters,
                            Source = SourceName,
                            Cache = cacheMode,
                            TileId = tileId,
                            Error = ""
                        };
                    }

                    private static bool IsFinite(double value)
                    {
                        return !double.IsNaN(value) && !double.IsInfinity(value);
                    }

                    private static string BuildTileId(double latitude, double longitude)
                    {
                        if (!IsFinite(latitude) || !IsFinite(longitude)) return "";
                        double clampedLat = Math.Max(-89.999999, Math.Min(89.999999, latitude));
                        double clampedLon = Math.Max(-179.999999, Math.Min(179.999999, longitude));
                        int latFloor = (int)Math.Floor(clampedLat);
                        int lonFloor = (int)Math.Floor(clampedLon);
                        char latHem = latFloor >= 0 ? 'N' : 'S';
                        char lonHem = lonFloor >= 0 ? 'E' : 'W';
                        return string.Format(CultureInfo.InvariantCulture, "{0}{1:00}{2}{3:000}", latHem, Math.Abs(latFloor), lonHem, Math.Abs(lonFloor));
                    }

                    private static bool TryDownloadTile(string tileId, string tilePath)
                    {
                        try
                        {
                            if (string.IsNullOrWhiteSpace(tileId) || string.IsNullOrWhiteSpace(tilePath))
                            {
                                return false;
                            }

                            string tileFolder = tileId.Substring(0, 3).ToUpperInvariant();
                            string url = SkadiBaseUrl + "/" + tileFolder + "/" + tileId.ToUpperInvariant() + ".hgt.gz";

                            string targetDir = Path.GetDirectoryName(tilePath) ?? "";
                            if (!string.IsNullOrWhiteSpace(targetDir))
                            {
                                Directory.CreateDirectory(targetDir);
                            }

                            string tempPath = tilePath + ".tmp";
                            if (File.Exists(tempPath))
                            {
                                try { File.Delete(tempPath); } catch { }
                            }

                            HttpWebRequest request = WebRequest.Create(url) as HttpWebRequest;
                            if (request == null)
                            {
                                return false;
                            }

                            request.Method = "GET";
                            request.Proxy = null;
                            request.Timeout = 15000;
                            request.ReadWriteTimeout = 15000;
                            request.UserAgent = "VAICOM-OKB-DEM/1.0";

                            using (HttpWebResponse response = request.GetResponse() as HttpWebResponse)
                            {
                                if (response == null || response.StatusCode != HttpStatusCode.OK)
                                {
                                    return false;
                                }

                                using (Stream source = response.GetResponseStream())
                                {
                                    if (source == null)
                                    {
                                        return false;
                                    }

                                    using (FileStream fs = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.None))
                                    {
                                        source.CopyTo(fs);
                                    }
                                }
                            }

                            if (!File.Exists(tempPath))
                            {
                                return false;
                            }

                            if (File.Exists(tilePath))
                            {
                                File.Delete(tilePath);
                            }

                            File.Move(tempPath, tilePath);
                            return true;
                        }
                        catch
                        {
                            return false;
                        }
                    }

                    private static SrtmTile LoadTile(string tileId, string tilePath, out string cacheMode, out string error)
                    {
                        cacheMode = "disk";
                        error = "";
                        if (string.IsNullOrWhiteSpace(tileId) || string.IsNullOrWhiteSpace(tilePath))
                        {
                            error = "tile_path_invalid";
                            return null;
                        }

                        SrtmTile cached;
                        if (TileCache.TryGetValue(tileId, out cached) && cached != null)
                        {
                            TouchTile(tileId);
                            cacheMode = "memory";
                            return cached;
                        }

                        try
                        {
                            if (!File.Exists(tilePath))
                            {
                                error = "tile_file_missing";
                                return null;
                            }

                            byte[] compressed = File.ReadAllBytes(tilePath);
                            if (compressed == null || compressed.Length == 0)
                            {
                                error = "tile_file_empty";
                                return null;
                            }

                            byte[] raw;
                            using (MemoryStream input = new MemoryStream(compressed, false))
                            using (GZipStream gzip = new GZipStream(input, CompressionMode.Decompress))
                            using (MemoryStream output = new MemoryStream())
                            {
                                gzip.CopyTo(output);
                                raw = output.ToArray();
                            }

                            if (raw == null || raw.Length < 4 || (raw.Length % 2) != 0)
                            {
                                error = "tile_payload_invalid";
                                return null;
                            }

                            int sampleCount = raw.Length / 2;
                            int grid = (int)Math.Round(Math.Sqrt(sampleCount));
                            if (grid <= 1 || grid * grid != sampleCount)
                            {
                                error = "tile_grid_invalid";
                                return null;
                            }

                            short[] samples = new short[sampleCount];
                            int o = 0;
                            for (int i = 0; i < sampleCount; i++)
                            {
                                int hi = raw[o++];
                                int lo = raw[o++];
                                samples[i] = unchecked((short)((hi << 8) | lo));
                            }

                            SrtmTile decoded = new SrtmTile
                            {
                                Samples = samples,
                                GridSize = grid
                            };

                            TileCache[tileId] = decoded;
                            TouchTile(tileId);
                            cacheMode = "disk";
                            return decoded;
                        }
                        catch
                        {
                            error = "tile_decode_failed";
                            return null;
                        }
                    }

                    private static void TouchTile(string tileId)
                    {
                        if (string.IsNullOrWhiteSpace(tileId)) return;
                        lock (TileCacheSync)
                        {
                            LinkedListNode<string> node = TileCacheLru.Find(tileId);
                            if (node != null)
                            {
                                TileCacheLru.Remove(node);
                            }

                            TileCacheLru.AddFirst(tileId);
                            while (TileCacheLru.Count > MaxDecodedTileCacheCount)
                            {
                                string oldest = TileCacheLru.Last == null ? "" : TileCacheLru.Last.Value;
                                if (TileCacheLru.Last != null)
                                {
                                    TileCacheLru.RemoveLast();
                                }

                                if (!string.IsNullOrWhiteSpace(oldest))
                                {
                                    SrtmTile removed;
                                    TileCache.TryRemove(oldest, out removed);
                                }
                            }
                        }
                    }

                    public double?[] GetCachedGrid(string theatre, double west, double south, double east, double north, int size)
                    {
                        string folder = GetOkbDemTheatreFolderPath(theatre, false);
                        var tiles = new Dictionary<string, SrtmTile>(StringComparer.OrdinalIgnoreCase);
                        var values = new double?[size * size];
                        double northMercator = Math.Log(Math.Tan(Math.PI / 4.0 + north * Math.PI / 360.0));
                        double southMercator = Math.Log(Math.Tan(Math.PI / 4.0 + south * Math.PI / 360.0));
                        for (int row = 0; row < size; row++)
                        {
                            double mercator = northMercator + (southMercator - northMercator) * (row + 0.5) / size;
                            double lat = (2.0 * Math.Atan(Math.Exp(mercator)) - Math.PI / 2.0) * 180.0 / Math.PI;
                            for (int col = 0; col < size; col++)
                            {
                                double lon = west + (east - west) * (col + 0.5) / size;
                                string id = BuildTileId(lat, lon);
                                SrtmTile tile;
                                if (!tiles.TryGetValue(id, out tile))
                                {
                                    string mode, error;
                                    string path = string.IsNullOrEmpty(folder) ? "" : Path.Combine(folder, id + ".hgt.gz");
                                    tile = File.Exists(path) ? LoadTile(id, path, out mode, out error) : null;
                                    tiles.Add(id, tile);
                                }
                                values[row * size + col] = SampleTile(tile, lat, lon);
                            }
                        }
                        return values;
                    }

                    private static double? SampleTile(SrtmTile tile, double latitude, double longitude)
                    {
                        if (tile == null || tile.Samples == null || tile.Samples.Length == 0 || tile.GridSize <= 1)
                        {
                            return null;
                        }

                        int latFloor = (int)Math.Floor(Math.Max(-89.999999, Math.Min(89.999999, latitude)));
                        int lonFloor = (int)Math.Floor(Math.Max(-179.999999, Math.Min(179.999999, longitude)));
                        double latOffset = latitude - latFloor;
                        double lonOffset = longitude - lonFloor;
                        if (!IsFinite(latOffset) || !IsFinite(lonOffset))
                        {
                            return null;
                        }

                        int n = tile.GridSize - 1;
                        int row = (int)Math.Round((1.0 - latOffset) * n);
                        int col = (int)Math.Round(lonOffset * n);
                        row = Math.Max(0, Math.Min(n, row));
                        col = Math.Max(0, Math.Min(n, col));

                        int index = (row * tile.GridSize) + col;
                        if (index < 0 || index >= tile.Samples.Length)
                        {
                            return null;
                        }

                        short meters = tile.Samples[index];
                        if (meters == SrtmVoidValue)
                        {
                            return null;
                        }

                        return meters;
                    }
                }

                private static void MarkRuntimeConnectedHeartbeat()
                {
                    Interlocked.Exchange(ref lastRuntimeConnectedUtcTicks, DateTime.UtcNow.Ticks);
                }

                private static bool IsWithinRuntimeDisconnectGracePeriod()
                {
                    long ticks = Interlocked.Read(ref lastRuntimeConnectedUtcTicks);
                    if (ticks <= 0)
                    {
                        return false;
                    }

                    DateTime lastConnectedUtc = new DateTime(ticks, DateTimeKind.Utc);
                    return (DateTime.UtcNow - lastConnectedUtc) <= RuntimeDisconnectGracePeriod;
                }

                private sealed class FastOwnshipState
                {
                    public bool HasPosition;
                    public double X;
                    public double Y;
                    public double AltFeet;
                    public double HeadingDeg;
                    public bool HasHeading;
                    public double GroundSpeedKnots;
                    public bool HasGroundSpeed;
                    public int Wow;
                    public bool HasWow;
                    public bool PositionFresh;
                    public DateTime UpdatedUtc;
                }

                private static string GetVaAppsRootPath()
                {
                    try
                    {
                        string appsRoot = GetRuntimeSettings().VaAppsRootPath;
                        if (string.IsNullOrWhiteSpace(appsRoot))
                        {
                            string roaming = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
                            if (!string.IsNullOrWhiteSpace(roaming))
                            {
                                appsRoot = Path.Combine(roaming, "VoiceAttack", "Apps");
                            }
                        }

                        return string.IsNullOrWhiteSpace(appsRoot) ? "" : appsRoot;
                    }
                    catch
                    {
                        return "";
                    }
                }

                private static string GetPluginRootFolderName()
                {
                    string pluginRootFolder = GetRuntimeSettings().PluginRootFolderName;
                    return string.IsNullOrWhiteSpace(pluginRootFolder)
                        ? Products.Products.Families.Vaicom.VaicomProPlugin.rootfoldername
                        : pluginRootFolder;
                }

                private static string GetPluginRootPath()
                {
                    try
                    {
                        string appsRoot = GetVaAppsRootPath();
                        if (string.IsNullOrWhiteSpace(appsRoot))
                        {
                            return "";
                        }

                        return Path.Combine(appsRoot, GetPluginRootFolderName());
                    }
                    catch
                    {
                        return "";
                    }
                }

                private static string GetConfiguredSubFolder(string configuredSubFolder, string defaultSubFolder)
                {
                    return string.IsNullOrWhiteSpace(configuredSubFolder)
                        ? defaultSubFolder
                        : configuredSubFolder;
                }

                private static bool IsOpenKneeboardOutEnabled()
                {
                    return GetRuntimeSettings().OpenKneeboardOutEnabled;
                }

                private static bool IsDebugModeEnabled()
                {
                    return GetRuntimeSettings().DebugMode;
                }

                private static bool HasModuleIdentity(string moduleId)
                {
                    return !string.IsNullOrWhiteSpace(moduleId)
                        && !string.Equals(moduleId.Trim(), "----", StringComparison.OrdinalIgnoreCase);
                }

                private static bool IsModuleConnectedBroad(OpenKneeboardBridgeRuntimeDataSnapshot runtimeData)
                {
                    if (runtimeData == null || !runtimeData.ModuleConnected)
                    {
                        return false;
                    }

                    return HasModuleIdentity(runtimeData.CurrentModuleId)
                        || HasModuleIdentity(runtimeData.CurrentStateModuleId);
                }

                private static bool IsModuleConnectedStrict(OpenKneeboardBridgeRuntimeDataSnapshot runtimeData)
                {
                    if (runtimeData == null || !runtimeData.ModuleConnected)
                    {
                        return false;
                    }

                    return HasModuleIdentity(runtimeData.CurrentModuleId)
                        && HasModuleIdentity(runtimeData.CurrentStateModuleId);
                }

                internal static bool IsNavigraphLiveSession()
                {
                    OpenKneeboardBridgeRuntimeDataSnapshot data = GetRuntimeDataSnapshot();
                    return data.HasCurrentState && IsModuleConnectedBroad(data);
                }

                internal static bool IsNavigraphContentAllowed()
                {
                    try
                    {
                        return State.activeconfig != null && State.activeconfig.OpenKneeboard_EfbEnabled
                            && IsNavigraphLiveSession() && OpenKneeboardNavigraphEfbState.HasContentAuth();
                    }
                    catch (Exception ex)
                    {
                        Log.Write("Navigraph connection check failed: " + ex.Message, Colors.Warning);
                        return false;
                    }
                }

                internal static OpenKneeboardNavigraphTileRefresh.Context GetNavigraphTileRefreshContext()
                {
                    if (!isRunning || !IsNavigraphContentAllowed()) return null;

                    OpenKneeboardBridgeRuntimeDataSnapshot data = GetRuntimeDataSnapshot();
                    if (!IsModuleConnectedBroad(data) || !data.HasCurrentState || string.IsNullOrWhiteSpace(data.CurrentStateTheatre)) return null;
                    var result = new OpenKneeboardNavigraphTileRefresh.Context { Theatre = data.CurrentStateTheatre.Trim() };
                    FastOwnshipState fastPosition;
                    bool hasFastPosition = TryGetFastOwnship(out fastPosition);
                    VAICOM.Helpers.GeoCoordinate position;
                    if ((hasFastPosition || data.HasCurrentStateBpos) && VAICOM.Helpers.MapCoordinateConverter.TryConvertDcsXYToLatLon(
                        result.Theatre, hasFastPosition ? fastPosition.X : data.CurrentStatePosX,
                        hasFastPosition ? fastPosition.Y : data.CurrentStatePosZ, out position)
                        && !double.IsNaN(position.Latitude) && !double.IsNaN(position.Longitude)
                        && !double.IsInfinity(position.Latitude) && !double.IsInfinity(position.Longitude)
                        && Math.Abs(position.Latitude) <= 90 && Math.Abs(position.Longitude) <= 180)
                    {
                        result.Latitude = position.Latitude;
                        result.Longitude = position.Longitude;
                    }
                    return result;
                }

                private static string GetLsoHistoryPath()
                {
                    string root = GetPluginRootPath();
                    return string.IsNullOrWhiteSpace(root) ? "" : Path.Combine(root, "OKB", "lso-history.json");
                }

                private static LsoHistory.Context GetLsoContext()
                {
                    var data = GetRuntimeDataSnapshot();
                    var result = new LsoHistory.Context { Connected = data != null && data.HasCurrentState && IsModuleConnectedBroad(data), DayNight = "Unknown" };
                    if (!result.Connected) return result;
                    result.Aircraft = data.CurrentStateAircraft;
                    result.Modex = data.CurrentStatePlayerModex;
                    if (!string.IsNullOrWhiteSpace(data.CurrentStateMissionTitle) && !string.IsNullOrWhiteSpace(data.CurrentStateTheatre))
                        result.MissionIdentity = string.Join("|", data.CurrentStateTheatre, data.CurrentStateMissionTitle, data.CurrentStateMissionYear, data.CurrentStateMissionMonth, data.CurrentStateMissionDay, data.CurrentStateSortie ?? "");
                    try
                    {
                        double seconds = GetMissionTimeSeconds(data);
                        if (double.IsNaN(seconds) || double.IsInfinity(seconds) || seconds < 0) return result;
                        var startDate = new DateTime(data.CurrentStateMissionYear, data.CurrentStateMissionMonth, data.CurrentStateMissionDay);
                        var mission = startDate.AddSeconds(seconds);
                        result.MissionDateTime = mission.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
                        result.MissionDay = (mission.Date - startDate).Days + 1;
                        var offsets = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase) { { "Caucasus", 4 }, { "PersianGulf", 4 }, { "Nevada", -8 }, { "Normandy", 0 }, { "TheChannel", 2 }, { "Syria", 3 }, { "MarianaIslands", 10 }, { "Falklands", -3 }, { "SinaiMap", 2 }, { "Kola", 3 }, { "Afghanistan", 4.5 }, { "Iraq", 3 }, { "GermanyCW", 1 } };
                        double offset;
                        VAICOM.Helpers.GeoCoordinate pos;
                        if (!data.HasCurrentStateBpos || !offsets.TryGetValue(data.CurrentStateTheatre ?? "", out offset) || !VAICOM.Helpers.MapCoordinateConverter.TryConvertDcsXYToLatLon(data.CurrentStateTheatre, data.CurrentStatePosX, data.CurrentStatePosZ, out pos)) return result;
                        if (double.IsNaN(pos.Latitude) || double.IsNaN(pos.Longitude) || Math.Abs(pos.Latitude) > 90 || Math.Abs(pos.Longitude) > 180) return result;
                        var utc = mission.AddHours(-offset);
                        double minutes = utc.TimeOfDay.TotalMinutes;
                        double gamma = 2 * Math.PI / (DateTime.IsLeapYear(utc.Year) ? 366 : 365) * (utc.DayOfYear - 1 + (minutes / 60 - 12) / 24);
                        double equation = 229.18 * (0.000075 + 0.001868 * Math.Cos(gamma) - 0.032077 * Math.Sin(gamma) - 0.014615 * Math.Cos(2 * gamma) - 0.040849 * Math.Sin(2 * gamma));
                        double declination = 0.006918 - 0.399912 * Math.Cos(gamma) + 0.070257 * Math.Sin(gamma) - 0.006758 * Math.Cos(2 * gamma) + 0.000907 * Math.Sin(2 * gamma) - 0.002697 * Math.Cos(3 * gamma) + 0.00148 * Math.Sin(3 * gamma);
                        double solarMinutes = ((minutes + equation + 4 * pos.Longitude) % 1440 + 1440) % 1440;
                        double latitude = pos.Latitude * Math.PI / 180;
                        double zenith = Math.Sin(latitude) * Math.Sin(declination) + Math.Cos(latitude) * Math.Cos(declination) * Math.Cos((solarMinutes / 4 - 180) * Math.PI / 180);
                        result.DayNight = zenith < Math.Cos(90.833 * Math.PI / 180) ? "Night" : "Day";
                    }
                    catch (ArgumentOutOfRangeException) { /* Mission date or time may not yet be available. */ }
                    catch (Exception ex) { Log.Write("LSO context calculation failed: " + ex.Message, Colors.Warning); }
                    return result;
                }

                public static void ProcessLsoPacket(string json) { LsoHistory.Record(GetLsoHistoryPath(), json, GetLsoContext()); }
                public static void InterruptLsoSession() { LsoHistory.Interrupt(GetLsoHistoryPath()); }

                private static double GetMissionTimeSeconds(OpenKneeboardBridgeRuntimeDataSnapshot runtimeData)
                {
                    if (runtimeData == null)
                    {
                        return 0;
                    }

                    double missionStartSeconds;
                    bool hasMissionStart = double.TryParse(runtimeData.CurrentStateSortie ?? "", out missionStartSeconds);
                    if (hasMissionStart && runtimeData.CurrentStateTimer >= 0)
                    {
                        return missionStartSeconds + runtimeData.CurrentStateTimer;
                    }

                    return runtimeData.CurrentStateTod;
                }

                private static string GetCurrentTheatre()
                {
                    OpenKneeboardBridgeRuntimeDataSnapshot runtimeData = GetRuntimeDataSnapshot();
                    if (runtimeData == null || !runtimeData.HasCurrentState)
                    {
                        return "";
                    }

                    return runtimeData.CurrentStateTheatre ?? "";
                }

                private static string GetOkgTracksFolderPath()
                {
                    try
                    {
                        string pluginRoot = GetPluginRootPath();
                        if (string.IsNullOrWhiteSpace(pluginRoot))
                        {
                            return "";
                        }

                        return Path.Combine(pluginRoot, "OKB", "Tracks");
                    }
                    catch
                    {
                        return "";
                    }
                }

                private static string GetPluginConfigFolderPath()
                {
                    try
                    {
                        string pluginRoot = GetPluginRootPath();
                        if (string.IsNullOrWhiteSpace(pluginRoot))
                        {
                            return "";
                        }

                        string configFolder = GetConfiguredSubFolder(GetRuntimeSettings().ConfigSubFolder, "config");
                        return Path.Combine(pluginRoot, configFolder);
                    }
                    catch
                    {
                        return "";
                    }
                }

                private static string GetLogFilesFolderPath()
                {
                    try
                    {
                        string pluginRoot = GetPluginRootPath();
                        if (string.IsNullOrWhiteSpace(pluginRoot))
                        {
                            return "";
                        }

                        string logsFolder = GetConfiguredSubFolder(GetRuntimeSettings().LogfilesSubFolder, "LogFiles");
                        return Path.Combine(pluginRoot, logsFolder);
                    }
                    catch
                    {
                        return "";
                    }
                }

                private static string NormalizeDemTheatreKey(string theatre)
                {
                    string raw = string.IsNullOrWhiteSpace(theatre) ? "UNKNOWN" : theatre.Trim();
                    StringBuilder sb = new StringBuilder(raw.Length);
                    foreach (char c in raw)
                    {
                        if (char.IsLetterOrDigit(c) || c == '_' || c == '-' || c == '.')
                        {
                            sb.Append(c);
                        }
                        else if (char.IsWhiteSpace(c))
                        {
                            sb.Append('_');
                        }
                    }

                    string value = sb.ToString().Trim('_', '.', '-');
                    if (string.IsNullOrWhiteSpace(value))
                    {
                        return "UNKNOWN";
                    }

                    if (value.Length > 64)
                    {
                        value = value.Substring(0, 64);
                    }

                    return value.ToUpperInvariant();
                }

                private static string GetOkbDemRootFolderPath(bool ensureFolder)
                {
                    try
                    {
                        string appsRoot = GetVaAppsRootPath();
                        if (string.IsNullOrWhiteSpace(appsRoot))
                        {
                            return "";
                        }

                        string pluginRoot = Path.Combine(appsRoot, Products.Products.Families.Vaicom.VaicomProPlugin.rootfoldername);
                        string demRoot = Path.Combine(pluginRoot, "OKB", "DEM");
                        if (ensureFolder)
                        {
                            Directory.CreateDirectory(demRoot);
                        }

                        return demRoot;
                    }
                    catch
                    {
                        return "";
                    }
                }

                private static string GetOkbDemTheatreFolderPath(string theatre, bool ensureFolder)
                {
                    try
                    {
                        string demRoot = GetOkbDemRootFolderPath(ensureFolder);
                        if (string.IsNullOrWhiteSpace(demRoot))
                        {
                            return "";
                        }

                        string theatreKey = NormalizeDemTheatreKey(theatre);
                        string theatreFolder = Path.Combine(demRoot, theatreKey);
                        if (ensureFolder)
                        {
                            Directory.CreateDirectory(theatreFolder);
                        }

                        return theatreFolder;
                    }
                    catch
                    {
                        return "";
                    }
                }

                private static string GetSavedHistoryTracksFilePath(bool ensureFolder)
                {
                    try
                    {
                        string tracksFolder = GetOkgTracksFolderPath();
                        if (string.IsNullOrWhiteSpace(tracksFolder))
                        {
                            return "";
                        }

                        if (ensureFolder)
                        {
                            Directory.CreateDirectory(tracksFolder);
                        }

                        return Path.Combine(tracksFolder, SavedHistoryTracksFileName);
                    }
                    catch
                    {
                        return "";
                    }
                }

                private static string LoadSavedHistoryTracksJson()
                {
                    try
                    {
                        string filePath = GetSavedHistoryTracksFilePath(false);
                        if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
                        {
                            return "{}";
                        }

                        string raw = File.ReadAllText(filePath, Encoding.UTF8);
                        if (string.IsNullOrWhiteSpace(raw))
                        {
                            return "{}";
                        }

                        JToken token = JToken.Parse(raw);
                        return token.Type == JTokenType.Object ? token.ToString(Formatting.None) : "{}";
                    }
                    catch
                    {
                        return "{}";
                    }
                }

                private static bool SaveSavedHistoryTracksJson(string payload)
                {
                    try
                    {
                        string filePath = GetSavedHistoryTracksFilePath(true);
                        if (string.IsNullOrWhiteSpace(filePath))
                        {
                            return false;
                        }

                        JToken token = JToken.Parse(string.IsNullOrWhiteSpace(payload) ? "{}" : payload);
                        string normalized = token.Type == JTokenType.Object
                            ? token.ToString(Formatting.None)
                            : "{}";

                        File.WriteAllText(filePath, normalized, new UTF8Encoding(false));
                        return true;
                    }
                    catch
                    {
                        return false;
                    }
                }

                private static string GetLanAccessUrl()
                {
                    int port = GetOpenKneeboardOutPort();

                    try
                    {
                        string hostName = Dns.GetHostName();
                        if (!string.IsNullOrWhiteSpace(hostName))
                        {
                            IPAddress lanIpv4 = Dns.GetHostAddresses(hostName)
                                .FirstOrDefault(address => address.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(address));

                            if (lanIpv4 != null)
                            {
                                return "http://" + lanIpv4 + ":" + port + "/okb/";
                            }
                        }
                    }
                    catch
                    {
                    }

                    return "http://<lan-ip>:" + port + "/okb/";
                }

                private sealed class FastAvBusState
                {
                    public string State;
                    public bool HasFuel;
                    public bool HasWow;
                    public int Wow;
                    public double FuelFraction;
                    public bool HasFuelFraction;
                    public double FuelMassMaxKg;
                    public bool HasFuelMassMaxKg;
                    public double TotalFuelKg;
                    public bool HasTotalFuelKg;
                    public double TotalFuelLbs;
                    public bool HasTotalFuelLbs;
                    public double InternalFuelKg;
                    public bool HasInternalFuelKg;
                    public double InternalFuelLbs;
                    public bool HasInternalFuelLbs;
                    public double ExternalFuelKg;
                    public bool HasExternalFuelKg;
                    public double ExternalFuelLbs;
                    public bool HasExternalFuelLbs;
                    public string FuelMassMaxSource;
                    public DateTime UpdatedUtc;
                }

                public static void UpdateFastOwnship(double x, double y, double z, double? headingDeg, double? groundSpeedKnots, int wow, bool positionFresh = false)
                {
                    if (double.IsNaN(x) || double.IsInfinity(x)
                        || double.IsNaN(y) || double.IsInfinity(y)
                        || double.IsNaN(z) || double.IsInfinity(z))
                    {
                        return;
                    }

                    lock (FastOwnshipSync)
                    {
                        fastOwnship.HasPosition = true;
                        fastOwnship.X = x;
                        fastOwnship.Y = z;
                        fastOwnship.AltFeet = y * 3.28084;
                        fastOwnship.PositionFresh = positionFresh;
                        if (headingDeg.HasValue && !double.IsNaN(headingDeg.Value) && !double.IsInfinity(headingDeg.Value))
                        {
                            fastOwnship.HasHeading = true;
                            double heading = headingDeg.Value;
                            if (Math.Abs(heading) <= (Math.PI * 2.0 + 0.001))
                            {
                                heading = heading * 180.0 / Math.PI;
                            }
                            heading = heading % 360.0;
                            if (heading < 0)
                            {
                                heading += 360.0;
                            }
                            fastOwnship.HeadingDeg = heading;
                        }

                        if (groundSpeedKnots.HasValue && !double.IsNaN(groundSpeedKnots.Value) && !double.IsInfinity(groundSpeedKnots.Value) && groundSpeedKnots.Value >= 0)
                        {
                            fastOwnship.HasGroundSpeed = true;
                            fastOwnship.GroundSpeedKnots = groundSpeedKnots.Value;
                        }

                        if (wow == 0 || wow == 1)
                        {
                            fastOwnship.HasWow = true;
                            fastOwnship.Wow = wow;
                        }

                        fastOwnship.UpdatedUtc = DateTime.UtcNow;
                    }
                }

                public static void UpdateFastAvBus(string state, bool hasFuel, int wow, double? fuelFraction, double? fuelMassMaxKg, string fuelMassMaxSource, double? totalFuelKg, double? totalFuelLbs, double? internalFuelKg, double? internalFuelLbs, double? externalFuelKg, double? externalFuelLbs)
                {
                    lock (FastAvBusSync)
                    {
                        fastAvBus.State = (state ?? "").Trim();
                        fastAvBus.HasFuel = hasFuel;

                        fastAvBus.HasWow = wow == 0 || wow == 1;
                        fastAvBus.Wow = fastAvBus.HasWow ? wow : -1;

                        fastAvBus.HasFuelFraction = fuelFraction.HasValue && !double.IsNaN(fuelFraction.Value) && !double.IsInfinity(fuelFraction.Value);
                        fastAvBus.FuelFraction = fastAvBus.HasFuelFraction ? fuelFraction.Value : 0;

                        fastAvBus.HasFuelMassMaxKg = fuelMassMaxKg.HasValue && !double.IsNaN(fuelMassMaxKg.Value) && !double.IsInfinity(fuelMassMaxKg.Value) && fuelMassMaxKg.Value >= 0;
                        fastAvBus.FuelMassMaxKg = fastAvBus.HasFuelMassMaxKg ? fuelMassMaxKg.Value : 0;

                        fastAvBus.HasTotalFuelKg = totalFuelKg.HasValue && !double.IsNaN(totalFuelKg.Value) && !double.IsInfinity(totalFuelKg.Value) && totalFuelKg.Value >= 0;
                        fastAvBus.TotalFuelKg = fastAvBus.HasTotalFuelKg ? totalFuelKg.Value : 0;

                        fastAvBus.HasTotalFuelLbs = totalFuelLbs.HasValue && !double.IsNaN(totalFuelLbs.Value) && !double.IsInfinity(totalFuelLbs.Value) && totalFuelLbs.Value >= 0;
                        fastAvBus.TotalFuelLbs = fastAvBus.HasTotalFuelLbs ? totalFuelLbs.Value : 0;

                        fastAvBus.HasInternalFuelKg = internalFuelKg.HasValue && !double.IsNaN(internalFuelKg.Value) && !double.IsInfinity(internalFuelKg.Value) && internalFuelKg.Value >= 0;
                        fastAvBus.InternalFuelKg = fastAvBus.HasInternalFuelKg ? internalFuelKg.Value : 0;

                        fastAvBus.HasInternalFuelLbs = internalFuelLbs.HasValue && !double.IsNaN(internalFuelLbs.Value) && !double.IsInfinity(internalFuelLbs.Value) && internalFuelLbs.Value >= 0;
                        fastAvBus.InternalFuelLbs = fastAvBus.HasInternalFuelLbs ? internalFuelLbs.Value : 0;

                        fastAvBus.HasExternalFuelKg = externalFuelKg.HasValue && !double.IsNaN(externalFuelKg.Value) && !double.IsInfinity(externalFuelKg.Value) && externalFuelKg.Value >= 0;
                        fastAvBus.ExternalFuelKg = fastAvBus.HasExternalFuelKg ? externalFuelKg.Value : 0;

                        fastAvBus.HasExternalFuelLbs = externalFuelLbs.HasValue && !double.IsNaN(externalFuelLbs.Value) && !double.IsInfinity(externalFuelLbs.Value) && externalFuelLbs.Value >= 0;
                        fastAvBus.ExternalFuelLbs = fastAvBus.HasExternalFuelLbs ? externalFuelLbs.Value : 0;
                        fastAvBus.FuelMassMaxSource = (fuelMassMaxSource ?? "").Trim();

                        fastAvBus.UpdatedUtc = DateTime.UtcNow;
                    }
                }

                private static bool TryGetFastOwnship(out FastOwnshipState value)
                {
                    lock (FastOwnshipSync)
                    {
                        value = new FastOwnshipState
                        {
                            HasPosition = fastOwnship.HasPosition,
                            X = fastOwnship.X,
                            Y = fastOwnship.Y,
                            AltFeet = fastOwnship.AltFeet,
                            HasHeading = fastOwnship.HasHeading,
                            HeadingDeg = fastOwnship.HeadingDeg,
                            HasGroundSpeed = fastOwnship.HasGroundSpeed,
                            GroundSpeedKnots = fastOwnship.GroundSpeedKnots,
                            HasWow = fastOwnship.HasWow,
                            Wow = fastOwnship.Wow,
                            PositionFresh = fastOwnship.PositionFresh,
                            UpdatedUtc = fastOwnship.UpdatedUtc,
                        };
                    }

                    if (!value.HasPosition)
                    {
                        return false;
                    }

                    return (DateTime.UtcNow - value.UpdatedUtc) <= TimeSpan.FromSeconds(2);
                }

                private static bool TryGetFastAvBus(out FastAvBusState value)
                {
                    lock (FastAvBusSync)
                    {
                        value = new FastAvBusState
                        {
                            State = fastAvBus.State,
                            HasFuel = fastAvBus.HasFuel,
                            HasWow = fastAvBus.HasWow,
                            Wow = fastAvBus.Wow,
                            HasFuelFraction = fastAvBus.HasFuelFraction,
                            FuelFraction = fastAvBus.FuelFraction,
                            HasFuelMassMaxKg = fastAvBus.HasFuelMassMaxKg,
                            FuelMassMaxKg = fastAvBus.FuelMassMaxKg,
                            HasTotalFuelKg = fastAvBus.HasTotalFuelKg,
                            TotalFuelKg = fastAvBus.TotalFuelKg,
                            HasTotalFuelLbs = fastAvBus.HasTotalFuelLbs,
                            TotalFuelLbs = fastAvBus.TotalFuelLbs,
                            HasInternalFuelKg = fastAvBus.HasInternalFuelKg,
                            InternalFuelKg = fastAvBus.InternalFuelKg,
                            HasInternalFuelLbs = fastAvBus.HasInternalFuelLbs,
                            InternalFuelLbs = fastAvBus.InternalFuelLbs,
                            HasExternalFuelKg = fastAvBus.HasExternalFuelKg,
                            ExternalFuelKg = fastAvBus.ExternalFuelKg,
                            HasExternalFuelLbs = fastAvBus.HasExternalFuelLbs,
                            ExternalFuelLbs = fastAvBus.ExternalFuelLbs,
                            FuelMassMaxSource = fastAvBus.FuelMassMaxSource,
                            UpdatedUtc = fastAvBus.UpdatedUtc,
                        };
                    }

                    return value.UpdatedUtc != DateTime.MinValue;
                }

                private static string IndexHtml;

                private static HttpListener listener;
                private static Thread listenerThread;
                private static bool isRunning;
                private static long lastClientRequestUtcTicks;
                private static long lastLanClientRequestUtcTicks;
                private static long fastOwnshipLastLogUtcTicks;
                private static readonly Guid SavedGamesFolderId = new Guid("4C5C32FF-BB9D-43B0-B5B4-2D72E54EAAA4");
                private const int SwRestore = 9;

                [StructLayout(LayoutKind.Sequential)]
                private struct NativeRect
                {
                    public int Left;
                    public int Top;
                    public int Right;
                    public int Bottom;
                }

                [DllImport("shell32.dll")]
                private static extern int SHGetKnownFolderPath([MarshalAs(UnmanagedType.LPStruct)] Guid rfid, uint dwFlags, IntPtr hToken, out IntPtr ppszPath);

                [DllImport("user32.dll")]
                private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

                [DllImport("user32.dll")]
                private static extern bool SetForegroundWindow(IntPtr hWnd);

                [DllImport("user32.dll")]
                private static extern bool BringWindowToTop(IntPtr hWnd);

                [DllImport("user32.dll")]
                private static extern IntPtr SetActiveWindow(IntPtr hWnd);

                [DllImport("user32.dll")]
                private static extern bool GetWindowRect(IntPtr hWnd, out NativeRect lpRect);

                [DllImport("user32.dll")]
                private static extern bool SetCursorPos(int x, int y);

                [DllImport("user32.dll")]
                private static extern IntPtr GetForegroundWindow();

                private const int DefaultOpenKneeboardOutPort = 7779;
                private const string OpenKneeboardPluginsRegistryKey = @"SOFTWARE\Fred Emmott\OpenKneeboard\Plugins\v1";
                private const string OpenKneeboardPluginId = "VAICOM-Community";
                private const string OpenKneeboardPluginTabId = OpenKneeboardPluginId + ";okb-out";
                private const string OpenKneeboardKeywordsPluginId = "github.com/Penecruz/VAICOM-Community/keywords";
                private const string OpenKneeboardKeywordsPluginTabId = OpenKneeboardKeywordsPluginId + ";keywords";

                public static void Initialize()
                {
                    ResetRawServerMessagesLog();
                    ResetSnapshot();
                    RefreshDtcFilesSnapshot();
                    try
                    {
                        string refreshMsg;
                        OpenKneeboardNavigraphOAuthService.TryRefreshAccessToken(out refreshMsg, true);
                    }
                    catch
                    {
                    }
                    SetPluginRegistration(IsOpenKneeboardOutEnabled());
                    LoadIndexHtmlPage();
                    StartWebHost();
                }
                
                private static void LoadIndexHtmlPage()
                {
                    IndexHtml = Properties.Resources.OKB_Out_Index_HTML;
                }

                public static void SetEnabled(bool enabled)
                {
                    if (enabled)
                    {
                        StopWebHost();
                    }

                    SetPluginRegistration(enabled);
                    SetKeywordsPluginRegistration();

                    if (enabled)
                    {
                        StartWebHost();
                    }
                    else
                    {
                        StopWebHost();
                    }
                }

                public static bool IsHostRunning
                {
                    get { return isRunning; }
                }

                public static bool HasActiveConnection
                {
                    get
                    {
                        if (!isRunning)
                        {
                            return false;
                        }

                        long ticks = Interlocked.Read(ref lastClientRequestUtcTicks);
                        if (ticks <= 0)
                        {
                            return false;
                        }

                        DateTime lastRequestUtc = new DateTime(ticks, DateTimeKind.Utc);
                        return (DateTime.UtcNow - lastRequestUtc) <= TimeSpan.FromSeconds(3);
                    }
                }

                public static bool HasActiveLanConnection
                {
                    get
                    {
                        if (!isRunning || !IsOpenKneeboardOutLanAllowed()) return false;
                        long ticks = Interlocked.Read(ref lastLanClientRequestUtcTicks);
                        return ticks > 0 && (DateTime.UtcNow - new DateTime(ticks, DateTimeKind.Utc)) <= TimeSpan.FromSeconds(3);
                    }
                }

                public static bool TryFocusOpenKneeboard(out string statusMessage)
                {
                    Process target = FindProcessByWindowTitlePrefix("OpenKneeboard");
                    if (target == null)
                    {
                        statusMessage = "OKB Out focus failed: no OpenKneeboard window is open.";
                        return false;
                    }

                    return TryActivateWindow(target, true, out statusMessage);
                }

                public static bool TryFocusDcs(out string statusMessage)
                {
                    Process target = null;
                    for (int i = 0; i < 5; i++)
                    {
                        target = FindDcsProcess();
                        if (target != null)
                        {
                            break;
                        }

                        Thread.Sleep(120);
                    }

                    if (target == null)
                    {
                        statusMessage = "OKB Out focus failed: no DCS window is open or ready.";
                        return false;
                    }

                    bool focused = TryActivateWindow(target, true, out statusMessage);
                    if (!focused)
                    {
                        Process retry = FindDcsProcess();
                        if (retry != null)
                        {
                            focused = TryActivateWindow(retry, true, out statusMessage);
                        }
                    }

                    return focused;
                }

                private static bool TryActivateWindow(Process process, bool centerMouse, out string statusMessage)
                {
                    if (process == null)
                    {
                        statusMessage = "OKB Out focus failed: invalid target process.";
                        return false;
                    }

                    IntPtr windowHandle = IntPtr.Zero;
                    string title = "";
                    string processName = "";

                    try
                    {
                        windowHandle = process.MainWindowHandle;
                        title = process.MainWindowTitle ?? "";
                        processName = process.ProcessName ?? "";
                    }
                    catch
                    {
                    }

                    if (windowHandle == IntPtr.Zero)
                    {
                        statusMessage = "OKB Out focus failed: target window handle is not available.";
                        return false;
                    }

                    try
                    {
                        ShowWindow(windowHandle, SwRestore);
                        Thread.Sleep(80);
                    }
                    catch
                    {
                    }

                    bool focused = false;
                    try
                    {
                        focused = SetForegroundWindow(windowHandle);
                        focused = BringWindowToTop(windowHandle) || focused;
                        focused = SetActiveWindow(windowHandle) != IntPtr.Zero || focused;
                        focused = focused || GetForegroundWindow() == windowHandle;
                    }
                    catch
                    {
                    }

                    if (!focused)
                    {
                        statusMessage = "OKB Out focus failed: Windows blocked foreground activation for " + processName + ".";
                        return false;
                    }

                    if (centerMouse)
                    {
                        TryCenterCursorInWindow(windowHandle, processName);
                        Thread.Sleep(150);
                        TryCenterCursorInWindow(windowHandle, processName);
                    }

                    string label = string.IsNullOrWhiteSpace(title) ? processName : title;
                    statusMessage = "OKB Out focus set to " + label + ".";
                    return true;
                }

                private static void TryCenterCursorInWindow(IntPtr windowHandle, string processName)
                {
                    try
                    {
                        NativeRect rect;
                        if (!GetWindowRect(windowHandle, out rect))
                        {
                            Log.Write("OKB Out focus: GetWindowRect failed while centering mouse for " + (processName ?? "target") + ".", Colors.Warning);
                            return;
                        }

                        int centerX = rect.Left + ((rect.Right - rect.Left) / 2);
                        int centerY = rect.Top + ((rect.Bottom - rect.Top) / 2);
                        if (!SetCursorPos(centerX, centerY))
                        {
                            Log.Write("OKB Out focus: SetCursorPos failed while centering mouse for " + (processName ?? "target") + ".", Colors.Warning);
                        }
                    }
                    catch (Exception ex)
                    {
                        Log.Write("OKB Out focus: mouse centering exception for " + (processName ?? "target") + ": " + ex.Message, Colors.Warning);
                    }
                }

                private static Process FindProcessByWindowTitlePrefix(string titlePrefix)
                {
                    if (string.IsNullOrWhiteSpace(titlePrefix))
                    {
                        return null;
                    }

                    foreach (Process process in Process.GetProcesses())
                    {
                        try
                        {
                            if (process.MainWindowHandle == IntPtr.Zero)
                            {
                                continue;
                            }

                            string title = process.MainWindowTitle ?? "";
                            if (title.StartsWith(titlePrefix, StringComparison.OrdinalIgnoreCase))
                            {
                                return process;
                            }
                        }
                        catch
                        {
                        }
                    }

                    return null;
                }

                private static Process FindDcsProcess()
                {
                    Process fallbackByName = null;

                    foreach (Process process in Process.GetProcesses())
                    {
                        try
                        {
                            if (process.MainWindowHandle == IntPtr.Zero)
                            {
                                continue;
                            }

                            string title = process.MainWindowTitle ?? "";
                            if (title.Equals("Digital Combat Simulator", StringComparison.OrdinalIgnoreCase)
                                || title.StartsWith("Digital Combat Simulator", StringComparison.OrdinalIgnoreCase))
                            {
                                return process;
                            }

                            if (fallbackByName == null && string.Equals(process.ProcessName ?? "", "DCS", StringComparison.OrdinalIgnoreCase))
                            {
                                fallbackByName = process;
                            }
                        }
                        catch
                        {
                        }
                    }

                    return fallbackByName;
                }

                private static void SetKeywordsPluginRegistration()
                {
                    try
                    {
                        string manifestPath = GetKeywordsPluginManifestPath();
                        if (string.IsNullOrWhiteSpace(manifestPath))
                        {
                            return;
                        }

                        WriteKeywordsPluginManifest(manifestPath, "");

                        using (RegistryKey key = Registry.CurrentUser.CreateSubKey(OpenKneeboardPluginsRegistryKey))
                        {
                            if (key == null)
                            {
                                return;
                            }

                            key.SetValue(manifestPath, 1, RegistryValueKind.DWord);
                        }
                    }
                    catch (Exception ex)
                    {
                        Log.Write("OpenKneeboard keywords plugin registration failed: " + ex.Message, Colors.Warning);
                    }
                }

                private static int GetOpenKneeboardOutPort()
                {
                    int configuredPort = DefaultOpenKneeboardOutPort;

                    try
                    {
                        configuredPort = GetRuntimeSettings().OpenKneeboardOutPort;
                    }
                    catch
                    {
                    }

                    if (configuredPort <= 0 || configuredPort > 65535)
                    {
                        configuredPort = DefaultOpenKneeboardOutPort;
                    }

                    return configuredPort;
                }

                private static string GetPrefix()
                {
                    return "http://127.0.0.1:" + GetOpenKneeboardOutPort() + "/okb/";
                }

                private static string GetLanPrefix()
                {
                    return "http://+:" + GetOpenKneeboardOutPort() + "/okb/";
                }

                private static bool IsOpenKneeboardOutLanAllowed()
                {
                    try
                    {
                        return GetRuntimeSettings().OpenKneeboardOutAllowLan;
                    }
                    catch
                    {
                        return false;
                    }
                }

                public static void RegisterKeywordsHtmlPlugin(string keywordsHtmlPath)
                {
                    try
                    {
                        string manifestPath = GetKeywordsPluginManifestPath();
                        if (string.IsNullOrWhiteSpace(manifestPath))
                        {
                            return;
                        }

                        WriteKeywordsPluginManifest(manifestPath, keywordsHtmlPath);

                        using (RegistryKey key = Registry.CurrentUser.CreateSubKey(OpenKneeboardPluginsRegistryKey))
                        {
                            if (key == null)
                            {
                                return;
                            }

                            key.SetValue(manifestPath, 1, RegistryValueKind.DWord);
                        }
                    }
                    catch (Exception ex)
                    {
                        Log.Write("OpenKneeboard keywords plugin registration failed: " + ex.Message, Colors.Warning);
                    }
                }

                public static void UpdateStatus(string text, string level)
                {
                    if (string.IsNullOrWhiteSpace(text))
                    {
                        return;
                    }

                    lock (Sync)
                    {
                        snapshot.Status = new OpenKneeboardStatusSnapshot
                        {
                            Text = text,
                            Level = string.IsNullOrWhiteSpace(level) ? "" : level,
                            UpdatedUtc = DateTime.UtcNow,
                        };
                        snapshot.UpdatedUtc = DateTime.UtcNow;
                    }
                }

                public static void Shutdown()
                {
                    StopWebHost();
                }

                private static void SetPluginRegistration(bool enabled)
                {
                    string manifestPath = GetPluginManifestPath();
                    if (string.IsNullOrWhiteSpace(manifestPath))
                    {
                        return;
                    }

                    if (enabled)
                    {
                        WritePluginManifest(manifestPath);
                    }

                    try
                    {
                        using (RegistryKey key = Registry.CurrentUser.CreateSubKey(OpenKneeboardPluginsRegistryKey))
                        {
                            if (key == null)
                            {
                                return;
                            }

                            if (enabled)
                            {
                                DeactivateAllOpenKneeboardOutRegistrations(key);
                                CleanupStaleOpenKneeboardOutManifestFiles(manifestPath);

                                key.SetValue(manifestPath, 1, RegistryValueKind.DWord);
                            }
                            else
                            {
                                DeactivateAllOpenKneeboardOutRegistrations(key);
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        Log.Write("OpenKneeboard plugin registration failed: " + ex.Message, Colors.Warning);
                    }
                }

                private static void DeactivateAllOpenKneeboardOutRegistrations(RegistryKey key)
                {
                    try
                    {
                        foreach (string valueName in key.GetValueNames())
                        {
                            if (string.IsNullOrWhiteSpace(valueName))
                            {
                                continue;
                            }

                            string fileName = Path.GetFileName(valueName);
                            if (string.IsNullOrWhiteSpace(fileName))
                            {
                                continue;
                            }

                            if (!fileName.StartsWith("OpenKneeboard", StringComparison.OrdinalIgnoreCase))
                            {
                                continue;
                            }

                            if (fileName.IndexOf("OpenKneeboard.Keywords", StringComparison.OrdinalIgnoreCase) >= 0)
                            {
                                continue;
                            }

                            key.SetValue(valueName, 0, RegistryValueKind.DWord);
                        }
                    }
                    catch
                    {
                    }
                }

                private static void CleanupStaleOpenKneeboardOutManifestFiles(string activeManifestPath)
                {
                    try
                    {
                        string activeFullPath = Path.GetFullPath(activeManifestPath);
                        string manifestFolder = Path.GetDirectoryName(activeFullPath);
                        if (string.IsNullOrWhiteSpace(manifestFolder) || !Directory.Exists(manifestFolder))
                        {
                            return;
                        }

                        string[] staleManifests = Directory.GetFiles(manifestFolder, "OpenKneeboard*.v1.json");
                        foreach (string staleManifest in staleManifests)
                        {
                            string staleManifestFileName = Path.GetFileName(staleManifest);
                            if (string.IsNullOrWhiteSpace(staleManifestFileName))
                            {
                                continue;
                            }

                            if (staleManifestFileName.IndexOf("OpenKneeboard.Keywords", StringComparison.OrdinalIgnoreCase) >= 0)
                            {
                                continue;
                            }

                            string staleFullPath = Path.GetFullPath(staleManifest);
                            if (string.Equals(staleFullPath, activeFullPath, StringComparison.OrdinalIgnoreCase))
                            {
                                continue;
                            }

                            try
                            {
                                File.Delete(staleManifest);
                            }
                            catch
                            {
                            }
                        }
                    }
                    catch
                    {
                    }
                }

                private static string GetPluginManifestPath()
                {
                    try
                    {
                        string outputFolder = GetPluginConfigFolderPath();
                        if (string.IsNullOrWhiteSpace(outputFolder))
                        {
                            return "";
                        }

                        return Path.Combine(outputFolder, "OpenKneeboard." + GetOpenKneeboardOutPort() + ".v1.json");
                    }
                    catch
                    {
                        return "";
                    }
                }

                private static string GetKeywordsPluginManifestPath()
                {
                    try
                    {
                        string outputFolder = GetPluginConfigFolderPath();
                        if (string.IsNullOrWhiteSpace(outputFolder))
                        {
                            return "";
                        }

                        return Path.Combine(outputFolder, "OpenKneeboard.Keywords.v1.json");
                    }
                    catch
                    {
                        return "";
                    }
                }

                private static void WritePluginManifest(string manifestPath)
                {
                    try
                    {
                        string folder = Path.GetDirectoryName(manifestPath);
                        if (!string.IsNullOrWhiteSpace(folder))
                        {
                            Directory.CreateDirectory(folder);
                        }

                        OpenKneeboardBridgeRuntimeSettings runtimeSettings = GetRuntimeSettings();
                        string readableVersion = runtimeSettings.PluginReadableVersion;
                        string semanticVersion = runtimeSettings.PluginSemanticVersion;

                        var manifest = new
                        {
                            ID = OpenKneeboardPluginId,
                            Metadata = new
                            {
                                PluginName = "VAICOM OpenKneeboard Out",
                                PluginReadableVersion = readableVersion,
                                PluginSemanticVersion = semanticVersion,
                                OKBMinimumVersion = "1.9",
                                Author = "VAICOM Community",
                                Website = "https://github.com/Penecruz/VAICOM-Community",
                            },
                            TabTypes = new[]
                            {
                                new
                                {
                                    ID = OpenKneeboardPluginTabId,
                                    Name = "VAICOM OpenKneeboard Out",
                                    CustomActions = new[]
                                    {
                                        new
                                        {
                                            ID = OpenKneeboardPluginTabId + ";tab-prev",
                                            Name = "Tab Previous",
                                        },
                                        new
                                        {
                                            ID = OpenKneeboardPluginTabId + ";tab-next",
                                            Name = "Tab Next",
                                        },
                                        new
                                        {
                                            ID = OpenKneeboardPluginTabId + ";tab-select",
                                            Name = "Tab Select (via ExtraData)",
                                        },
                                        new
                                        {
                                            ID = OpenKneeboardPluginTabId + ";tab-log",
                                            Name = "Tab LOG",
                                        },
                                        new
                                        {
                                            ID = OpenKneeboardPluginTabId + ";tab-atc",
                                            Name = "Tab WX/ATC",
                                        },
                                        new
                                        {
                                            ID = OpenKneeboardPluginTabId + ";tab-awacs",
                                            Name = "Tab AWACS",
                                        },
                                        new
                                        {
                                            ID = OpenKneeboardPluginTabId + ";tab-jtac",
                                            Name = "Tab JTAC",
                                        },
                                        new
                                        {
                                            ID = OpenKneeboardPluginTabId + ";tab-tanker",
                                            Name = "Tab TANKER",
                                        },
                                        new
                                        {
                                            ID = OpenKneeboardPluginTabId + ";tab-aocs",
                                            Name = "Tab AOCS",
                                        },
                                        new
                                        {
                                            ID = OpenKneeboardPluginTabId + ";tab-flight",
                                            Name = "Tab FLIGHT",
                                        },
                                        new
                                        {
                                            ID = OpenKneeboardPluginTabId + ";tab-ai-crew",
                                            Name = "Tab AI CREW",
                                        },
                                        new
                                        {
                                            ID = OpenKneeboardPluginTabId + ";tab-gnd-crew",
                                            Name = "Tab GND CREW",
                                        },
                                        new
                                        {
                                            ID = OpenKneeboardPluginTabId + ";tab-notes",
                                            Name = "Tab NOTES",
                                        },
                                        new
                                        {
                                            ID = OpenKneeboardPluginTabId + ";tab-efb",
                                            Name = "Tab EFB",
                                        },
                                    },
                                    Implementation = "WebBrowser",
                                    ImplementationArgs = new
                                    {
                                        URI = GetPrefix(),
                                        InitialSize = new
                                        {
                                            Width = 1050,
                                            Height = 1480,
                                        },
                                    },
                                },
                            },
                        };

                        string json = JsonConvert.SerializeObject(manifest, Formatting.Indented);
                        File.WriteAllText(manifestPath, json, Encoding.UTF8);
                    }
                    catch (Exception ex)
                    {
                        Log.Write("OpenKneeboard plugin manifest update failed: " + ex.Message, Colors.Warning);
                    }
                }

                private static void WriteKeywordsPluginManifest(string manifestPath, string keywordsHtmlPath)
                {
                    try
                    {
                        string folder = Path.GetDirectoryName(manifestPath);
                        if (!string.IsNullOrWhiteSpace(folder))
                        {
                            Directory.CreateDirectory(folder);
                        }

                        OpenKneeboardBridgeRuntimeSettings runtimeSettings = GetRuntimeSettings();
                        string readableVersion = runtimeSettings.PluginReadableVersion;
                        string semanticVersion = runtimeSettings.PluginSemanticVersion;

                        string targetHtmlPath = keywordsHtmlPath;
                        if (string.IsNullOrWhiteSpace(targetHtmlPath))
                        {
                            string pluginRoot = GetPluginRootPath();
                            if (!string.IsNullOrWhiteSpace(pluginRoot))
                            {
                                string exportSubFolder = GetConfiguredSubFolder(runtimeSettings.ExportSubFolder, "Export");
                                targetHtmlPath = Path.Combine(pluginRoot, exportSubFolder, "keywords.html");
                            }
                        }

                        string uri = "";
                        if (!string.IsNullOrWhiteSpace(targetHtmlPath))
                        {
                            uri = new Uri(targetHtmlPath).AbsoluteUri;
                            uri = uri + (uri.IndexOf("?", StringComparison.Ordinal) >= 0 ? "&" : "?") + "okb=1";
                        }

                        var manifest = new
                        {
                            ID = OpenKneeboardKeywordsPluginId,
                            Metadata = new
                            {
                                PluginName = "VAICOM Keywords",
                                PluginReadableVersion = readableVersion,
                                PluginSemanticVersion = semanticVersion,
                                OKBMinimumVersion = "1.9",
                                Author = "VAICOM Community",
                                Website = "https://github.com/Penecruz/VAICOM-Community",
                            },
                            TabTypes = new[]
                            {
                                new
                                {
                                    ID = OpenKneeboardKeywordsPluginTabId,
                                    Name = "VAICOM Keywords",
                                    Implementation = "WebBrowser",
                                    ImplementationArgs = new
                                    {
                                        URI = uri,
                                        InitialSize = new
                                        {
                                            Width = 1050,
                                            Height = 1480,
                                        },
                                    },
                                },
                            },
                        };

                        string json = JsonConvert.SerializeObject(manifest, Formatting.Indented);
                        File.WriteAllText(manifestPath, json, Encoding.UTF8);
                    }
                    catch (Exception ex)
                    {
                        Log.Write("OpenKneeboard keywords plugin manifest update failed: " + ex.Message, Colors.Warning);
                    }
                }

                public static void ResetSnapshot()
                {
                    lock (Sync)
                    {
                        snapshot = new OpenKneeboardSnapshot();
                        lastMapMarkerMissionIdentity = "";
                        lastMapMarkerSnapshot = new List<OpenKneeboardMapMarker>();
                        lastRuntimeRadioMissionIdentity = "";
                        lastRuntimeRadioSnapshot = new List<Servers.Server.RadioDevice>();
                        consecutiveMapMarkerEmptyFrames = 0;
                        Interlocked.Exchange(ref lastRuntimeConnectedUtcTicks, 0);
                    }

                    RefreshDtcFilesSnapshot();
                }

                private static string BuildRuntimeRadioMissionIdentity(OpenKneeboardBridgeRuntimeDataSnapshot runtimeData)
                {
                    try
                    {
                        if (runtimeData == null || !runtimeData.HasCurrentState)
                        {
                            return "";
                        }

                        string title = (runtimeData.CurrentStateMissionTitle ?? string.Empty).Trim();
                        string root = (runtimeData.CurrentStateRoot ?? string.Empty).Trim();
                        string theatre = (runtimeData.CurrentStateTheatre ?? string.Empty).Trim();
                        string aircraft = (runtimeData.CurrentStateAircraft ?? string.Empty).Trim();
                        string callsign = (runtimeData.CurrentStatePlayerCallsign ?? string.Empty).Trim();
                        return string.Join("|", new[] { title, root, theatre, aircraft, callsign });
                    }
                    catch
                    {
                        return "";
                    }
                }

                public static void UpdateActiveCategory(string category, bool forceTabSwitch = false)
                {
                    if (string.IsNullOrWhiteSpace(category))
                    {
                        return;
                    }

                    string sourceCategory = category.Trim();
                    string sendCategory = ResolveOpenKneeboardCategory(sourceCategory);

                    lock (Sync)
                    {
                        snapshot.ActiveCategory = sendCategory.ToUpperInvariant();
                        snapshot.ActiveCategoryUpdateMode = forceTabSwitch ? "explicit" : "auto";
                        snapshot.UpdatedUtc = DateTime.UtcNow;
                    }

                    RefreshOpenKneeboardCategoryData(sourceCategory, sendCategory);
                }

                private static string ResolveOpenKneeboardCategory(string category)
                {
                    string cat = (category ?? string.Empty).Trim();
                    if (string.IsNullOrWhiteSpace(cat)) return "LOG";

                    if (cat.Equals("GND CREW", StringComparison.OrdinalIgnoreCase)
                        || cat.Equals("GROUND CREW", StringComparison.OrdinalIgnoreCase)
                        || cat.Equals("REF/CREW", StringComparison.OrdinalIgnoreCase)
                        || cat.Equals("REF CREW", StringComparison.OrdinalIgnoreCase)
                        || cat.Equals("GNDCREW", StringComparison.OrdinalIgnoreCase)
                        || cat.Equals("GROUNDCREW", StringComparison.OrdinalIgnoreCase))
                    {
                        return "GND CREW";
                    }

                    if (cat.Equals("Crew", StringComparison.OrdinalIgnoreCase))
                    {
                        return "GND CREW";
                    }

                    if (cat.Equals("FLIGHT", StringComparison.OrdinalIgnoreCase) || cat.Equals("Allies", StringComparison.OrdinalIgnoreCase))
                    {
                        return "Flight";
                    }

                    if (cat.IndexOf("ATC", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        return "ATC";
                    }

                    if (cat.IndexOf("AWACS", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        return "AWACS";
                    }

                    if (cat.IndexOf("TANK", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        return "Tanker";
                    }

                    if (cat.IndexOf("JTAC", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        return "JTAC";
                    }

                    return cat;
                }

                private static void RefreshOpenKneeboardCategoryData(string sourceCategory, string sendCategory)
                {
                    try
                    {
                        if (string.IsNullOrWhiteSpace(sendCategory)) return;

                        if (!sendCategory.Equals("NOTES", StringComparison.OrdinalIgnoreCase)
                            && !sendCategory.Equals("LOG", StringComparison.OrdinalIgnoreCase))
                        {
                            if (!sendCategory.Equals("REF", StringComparison.OrdinalIgnoreCase)
                                && !sendCategory.Equals("GND CREW", StringComparison.OrdinalIgnoreCase))
                            {
                                RefreshUnitsForCategory(sendCategory);
                            }
                            else
                            {
                                try
                                {
                                    KneeboardUnitsData crewUnits = new KneeboardUnitsData("Crew", false);
                                    UpdateUnits("GND CREW", crewUnits.unitslist);
                                }
                                catch
                                {
                                }
                            }

                            if (State.KneeboardCatAliasStrings != null)
                            {
                                for (int i = 0; i < State.KneeboardCatAliasStrings.Length; i++)
                                {
                                    Dictionary<string, SortedDictionary<string, List<string>>> chunk = State.KneeboardCatAliasStrings[i];
                                    SortedDictionary<string, List<string>> aliasStrings = new SortedDictionary<string, List<string>>();

                                    if (chunk != null)
                                    {
                                        if (IsGroundCrewCategory(sourceCategory) || IsGroundCrewCategory(sendCategory))
                                        {
                                            aliasStrings = MergeAliasChunkCategories(
                                                chunk,
                                                sourceCategory,
                                                sendCategory,
                                                "REF",
                                                "CREW",
                                                "REF/CREW",
                                                "GROUND CREW",
                                                "GND CREW");
                                        }
                                        else
                                        {
                                            SortedDictionary<string, List<string>> fromSource;
                                            SortedDictionary<string, List<string>> fromSend;
                                            if (TryGetAliasChunkCategory(chunk, sourceCategory, out fromSource))
                                            {
                                                aliasStrings = fromSource;
                                            }
                                            else if (TryGetAliasChunkCategory(chunk, sendCategory, out fromSend))
                                            {
                                                aliasStrings = fromSend;
                                            }
                                        }
                                    }

                                    UpdateAliasChunk(sendCategory, i, aliasStrings);
                                }
                            }
                        }
                    }
                    catch
                    {
                    }
                }

                private static bool TryGetAliasChunkCategory(Dictionary<string, SortedDictionary<string, List<string>>> chunk, string category, out SortedDictionary<string, List<string>> aliasStrings)
                {
                    aliasStrings = null;
                    if (chunk == null || string.IsNullOrWhiteSpace(category)) return false;

                    if (chunk.TryGetValue(category, out aliasStrings))
                    {
                        return aliasStrings != null;
                    }

                    foreach (KeyValuePair<string, SortedDictionary<string, List<string>>> entry in chunk)
                    {
                        if (entry.Key.Equals(category, StringComparison.OrdinalIgnoreCase))
                        {
                            aliasStrings = entry.Value;
                            return aliasStrings != null;
                        }
                    }

                    return false;
                }

                private static bool IsGroundCrewCategory(string category)
                {
                    string cat = (category ?? string.Empty).Trim();
                    if (string.IsNullOrWhiteSpace(cat)) return false;

                    if (cat.Equals("GND CREW", StringComparison.OrdinalIgnoreCase)
                        || cat.Equals("GROUND CREW", StringComparison.OrdinalIgnoreCase)
                        || cat.Equals("REF/CREW", StringComparison.OrdinalIgnoreCase)
                        || cat.Equals("REF CREW", StringComparison.OrdinalIgnoreCase)
                        || cat.Equals("CREW", StringComparison.OrdinalIgnoreCase)
                        || cat.Equals("REF", StringComparison.OrdinalIgnoreCase))
                    {
                        return true;
                    }

                    string compact = cat.Replace(" ", string.Empty).Replace("/", string.Empty).Replace("-", string.Empty);
                    return compact.Equals("GNDCREW", StringComparison.OrdinalIgnoreCase)
                        || compact.Equals("GROUNDCREW", StringComparison.OrdinalIgnoreCase)
                        || compact.Equals("REFCREW", StringComparison.OrdinalIgnoreCase);
                }

                private static SortedDictionary<string, List<string>> MergeAliasChunkCategories(
                    Dictionary<string, SortedDictionary<string, List<string>>> chunk,
                    params string[] categories)
                {
                    SortedDictionary<string, List<string>> merged = new SortedDictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
                    if (chunk == null || categories == null || categories.Length == 0)
                    {
                        return merged;
                    }

                    foreach (string category in categories)
                    {
                        SortedDictionary<string, List<string>> found;
                        if (!TryGetAliasChunkCategory(chunk, category, out found) || found == null)
                        {
                            continue;
                        }

                        foreach (KeyValuePair<string, List<string>> entry in found)
                        {
                            string phrase = (entry.Key ?? string.Empty).Trim();
                            if (string.IsNullOrWhiteSpace(phrase))
                            {
                                continue;
                            }

                            if (!merged.TryGetValue(phrase, out List<string> values))
                            {
                                values = new List<string>();
                                merged[phrase] = values;
                            }

                            List<string> sourceValues = entry.Value;
                            if (sourceValues == null)
                            {
                                continue;
                            }

                            foreach (string value in sourceValues)
                            {
                                string next = (value ?? string.Empty).Trim();
                                if (string.IsNullOrWhiteSpace(next))
                                {
                                    continue;
                                }

                                if (!values.Any(v => v.Equals(next, StringComparison.OrdinalIgnoreCase)))
                                {
                                    values.Add(next);
                                }
                            }
                        }
                    }

                    return merged;
                }

                public static void UpdateLog(string category, string content)
                {
                    if (string.IsNullOrWhiteSpace(category))
                    {
                        return;
                    }

                    lock (Sync)
                    {
                        string key = category.ToUpperInvariant();
                        string nextEntry = NormalizeLogEntry(content);

                        if (string.IsNullOrWhiteSpace(nextEntry))
                        {
                            return;
                        }

                        List<string> entries = new List<string>();
                        if (snapshot.Logs.TryGetValue(key, out string existing) && !string.IsNullOrWhiteSpace(existing))
                        {
                            entries.AddRange(existing
                                .Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries)
                                .Select(e => e.Trim())
                                .Where(e => !string.IsNullOrWhiteSpace(e)));
                        }

                        entries.Add(nextEntry);
                        if (entries.Count > 4)
                        {
                            if (!key.Equals("NOTES", StringComparison.OrdinalIgnoreCase))
                            {
                                entries = entries.Skip(entries.Count - 4).ToList();
                            }
                        }

                        snapshot.Logs[key] = string.Join("\n", entries);
                        snapshot.UpdatedUtc = DateTime.UtcNow;
                    }
                }

                public static void SetLastAiCrewCommand(string commandText)
                {
                    lock (Sync)
                    {
                        lastAiCrewCommand = NormalizeLogEntry(commandText);
                        snapshot.AiCrewPhase = InferF4EAiCrewPhase(lastAiCrewCommand, snapshot.AiCrewPhase);
                        snapshot.UpdatedUtc = DateTime.UtcNow;
                    }
                }

                private static string InferF4EAiCrewPhase(string commandText, string currentPhase)
                {
                    try
                    {
                        string moduleId = State.currentmodule == null ? "" : (State.currentmodule.Id ?? "");
                        if (!State.IsF4E)
                        {
                            return "Unknown";
                        }

                        string text = (commandText ?? "").ToLowerInvariant();
                        if (string.IsNullOrWhiteSpace(text))
                        {
                            return string.IsNullOrWhiteSpace(currentPhase) ? "Unknown" : currentPhase;
                        }

                        bool hasAny(params string[] terms)
                        {
                            return terms.Any(t => text.IndexOf(t, StringComparison.Ordinal) >= 0);
                        }

                        if (hasAny("divert", "fuel"))
                        {
                            return "Divert/Low Fuel";
                        }

                        if (hasAny("below 50", "below 100", "below 150", "below 200", "approach", "landing"))
                        {
                            return "Approach/Landing";
                        }

                        if (hasAny(
                            "lock target",
                            "focus target",
                            "unlock target",
                            "pave spike",
                            "tv weapons",
                            "countermeasures",
                            "chaff mode",
                            "flare mode",
                            "jammer",
                            "flares jettison",
                            "context select",
                            "context hold",
                            "context double"))
                        {
                            return "Fence/Target";
                        }

                        if (hasAny(
                            "tacan",
                            "waypoint",
                            "flight plan",
                            "resume",
                            "hold",
                            "tune radio",
                            "select mode",
                            "auto focus",
                            "radar",
                            "iff",
                            "boresight",
                            "scan"))
                        {
                            return "Enroute";
                        }

                        bool groundOperation = hasAny(
                            "ground ",
                            "chocks",
                            "power",
                            "air connect",
                            "air disconnect",
                            "air on",
                            "air off",
                            "ladder",
                            "steps",
                            "pitot check",
                            "spoilers check",
                            "flight controls check",
                            "trim check",
                            "start alignment",
                            "alignment");

                        if (groundOperation)
                        {
                            if (string.Equals(currentPhase, "Enroute", StringComparison.OrdinalIgnoreCase)
                                || string.Equals(currentPhase, "Fence/Target", StringComparison.OrdinalIgnoreCase)
                                || string.Equals(currentPhase, "Approach/Landing", StringComparison.OrdinalIgnoreCase)
                                || string.Equals(currentPhase, "Divert/Low Fuel", StringComparison.OrdinalIgnoreCase))
                            {
                                return "Taxi In/Shutdown";
                            }

                            return "Startup and Taxi";
                        }

                        return string.IsNullOrWhiteSpace(currentPhase) ? "Unknown" : currentPhase;
                    }
                    catch
                    {
                        return string.IsNullOrWhiteSpace(currentPhase) ? "Unknown" : currentPhase;
                    }
                }

                public static string BuildAiCrewResponseEntry(string role, string response)
                {
                    lock (Sync)
                    {
                        string responseText = NormalizeLogEntry(response);
                        if (string.IsNullOrWhiteSpace(responseText))
                        {
                            return "";
                        }

                        string commandText = NormalizeLogEntry(lastAiCrewCommand);
                        if (!string.IsNullOrWhiteSpace(commandText))
                        {
                            return commandText + " -> " + responseText;
                        }

                        string roleText = string.IsNullOrWhiteSpace(role) ? "AI CREW" : role;
                        return roleText + " | " + responseText;
                    }
                }

                private static string NormalizeLogEntry(string content)
                {
                    if (string.IsNullOrWhiteSpace(content))
                    {
                        return "";
                    }

                    return content
                        .Replace("\r", " ")
                        .Replace("\n", " ")
                        .Trim();
                }

                public static void UpdateUnits(string category, List<string> units)
                {
                    if (string.IsNullOrWhiteSpace(category))
                    {
                        return;
                    }

                    lock (Sync)
                    {
                        snapshot.Units[category.ToUpperInvariant()] = units == null ? new List<string>() : new List<string>(units);
                        snapshot.UpdatedUtc = DateTime.UtcNow;
                    }
                }

                public static void UpdateUnitsDetails(string category, List<string> details)
                {
                    if (string.IsNullOrWhiteSpace(category))
                    {
                        return;
                    }

                    lock (Sync)
                    {
                        snapshot.UnitDetails[category.ToUpperInvariant()] = details == null ? new List<string>() : new List<string>(details);
                        snapshot.UpdatedUtc = DateTime.UtcNow;
                    }
                }

                public static void UpdateAliasChunk(string category, int chunk, SortedDictionary<string, List<string>> aliasStrings)
                {
                    if (string.IsNullOrWhiteSpace(category))
                    {
                        return;
                    }

                    lock (Sync)
                    {
                        Dictionary<string, Dictionary<string, List<string>>> chunkMap = chunk == 0 ? snapshot.AliasesChunk0 : snapshot.AliasesChunk1;
                        chunkMap[category.ToUpperInvariant()] = CloneAliasDictionary(aliasStrings);
                        snapshot.UpdatedUtc = DateTime.UtcNow;
                    }
                }

                public static void UpdateNotesBuffer(string notes)
                {
                    lock (Sync)
                    {
                        snapshot.NotesBuffer = notes ?? "";
                        snapshot.UpdatedUtc = DateTime.UtcNow;
                    }
                }

                public static void UpdateServerData()
                {
                    lock (Sync)
                    {
                        snapshot.Server = BuildServerSnapshot();
                        snapshot.UpdatedUtc = DateTime.UtcNow;
                        
                        if (currentSelectedTab.Equals("AI CREW"))
                        {
                            snapshot.AiCrewKeywords = BuildAiCrewKeywords();
                            snapshot.AiCrewKeywordSections = BuildAiCrewKeywordSections();
                        }
                    }
                }

                public static void ForceRefreshOutDashboardData()
                {
                    UpdateServerData();
                    RefreshUnitsForCategory("ATC");
                    RefreshUnitsForCategory("AWACS");
                    RefreshUnitsForCategory("Tanker");
                }

                public static void ForceRefreshFriendlyAssetsData()
                {
                    UpdateServerData();
                }

                private static void RefreshUnitsForCategory(string category)
                {
                    if (string.IsNullOrWhiteSpace(category))
                    {
                        return;
                    }

                    try
                    {
                        KneeboardUnitsData units = new KneeboardUnitsData(category, false);
                        UpdateUnits(category, units.unitslist);
                    }
                    catch
                    {
                    }
                }

                private static readonly string[] F14AiCrewKeywordSectionOrder = new[]
                {
                    "Startup and Shutdown",
                    "Radio",
                    "Radar",
                    "Utility/Navigation",
                    "Weapons",
                    "LANTIRN",
                    "Defensive/Countermeasures",
                    "Datalink",
                    "TACAN",
                    "Walkman",
                    "Crew Contract",
                    "Miscellaneous",
                    "Supercarriers",
                    "AI Pilot",
                };

                private static readonly string[] F4EAiCrewKeywordSectionOrder = new[]
                {
                    "Navigation",
                    "TACAN",
                    "Radio",
                    "Radar",
                    "Weapons",
                    "Defensive/Countermeasures",
                    "Crew",
                    "Ground Crew",
                    "Alignment",
                    "Altitude",
                    "Fuel",
                    "Miscellaneous",
                };

                private static readonly string[] AH64CPGKeywordSectionOrder = new[]
                {
                    "Startup and Shutdown",
                    "Search Tasks",
                    "Sensor Management",
                    "Targets and Tracking",
                    "Weapons",
                    "Other",
                };

                private static readonly string[] AH64PilotKeywordSectionOrder = new[]
                {
                    "Startup and Shutdown",
                    "Hover Bob-Up",
                    "Flight",
                    "Combat",
                    "Defensive",
                    "Other",
                };

                private static readonly HashSet<string> F14SupercarrierCommandIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
                {
                    "wMsgJ_RAD_DL_HOST_WASH",
                    "wMsgJ_RAD_DL_HOST_ROOS",
                    "wMsgJ_RAD_DL_HOST_LINC",
                    "wMsgJ_RAD_DL_HOST_TRUM",
                    "wMsgJ_RAD_DL_HOST_TICO",
                    "wMsgJ_RAD_DL_HOST_FORE",
                    "wMsgJ_RAD_DL_HOST_BURK",
                    "wMsgJ_RAD_TCN_TAC_WASH",
                    "wMsgJ_RAD_TCN_TAC_ROOS",
                    "wMsgJ_RAD_TCN_TAC_LINC",
                    "wMsgJ_RAD_TCN_TAC_TRUM",
                    "wMsgJ_RAD_TCN_TAC_FORE",
                };

                private static Dictionary<string, List<string>> BuildAiCrewKeywordSections()
                {
                    try
                    {
                        string moduleId = State.currentmodule?.Id ?? string.Empty;
                        if (moduleId.StartsWith("F-14", StringComparison.OrdinalIgnoreCase)
                            || moduleId.StartsWith("F14", StringComparison.OrdinalIgnoreCase)
                            || moduleId.IndexOf("F-14", StringComparison.OrdinalIgnoreCase) >= 0
                            || moduleId.IndexOf("F14", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            return BuildF14AiCrewKeywordSections();
                        }

                        if (State.IsF4E)
                        {
                            return BuildF4EAiCrewKeywordSections();
                        }

                        if (State.IsAH64D)
                        {
                            return BuildAH64AiCrewKeywordSections();
                        }
                    }
                    catch
                    {
                    }

                    return new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
                }

                private static Dictionary<string, List<string>> BuildF14AiCrewKeywordSections()
                {
                    Dictionary<string, SortedSet<string>> buckets = new Dictionary<string, SortedSet<string>>(StringComparer.OrdinalIgnoreCase);
                    foreach (string section in F14AiCrewKeywordSectionOrder)
                    {
                        buckets[section] = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
                    }

                    foreach (KeyValuePair<string, string> alias in Extensions.RIO.Aliases.aicommands)
                    {
                        string phrase = (alias.Key ?? string.Empty).Trim();
                        string commandId = alias.Value ?? string.Empty;
                        if (string.IsNullOrWhiteSpace(phrase) || string.IsNullOrWhiteSpace(commandId))
                        {
                            continue;
                        }

                        string section = ClassifyF14AiCrewKeywordSection(commandId);
                        if (string.IsNullOrWhiteSpace(section))
                        {
                            continue;
                        }

                        if (buckets.TryGetValue(section, out SortedSet<string> set))
                        {
                            set.Add(phrase);
                        }
                    }

                    foreach (KeyValuePair<string, IEnumerable<string>> extra in GetF14ManualAiCrewKeywordSections())
                    {
                        if (string.IsNullOrWhiteSpace(extra.Key) || extra.Value == null)
                        {
                            continue;
                        }

                        if (!buckets.TryGetValue(extra.Key, out SortedSet<string> set))
                        {
                            continue;
                        }

                        foreach (string keyword in extra.Value)
                        {
                            if (!string.IsNullOrWhiteSpace(keyword))
                            {
                                set.Add(keyword.Trim());
                            }
                        }
                    }

                    Dictionary<string, List<string>> sections = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
                    foreach (string section in F14AiCrewKeywordSectionOrder)
                    {
                        if (!buckets.TryGetValue(section, out SortedSet<string> set) || set.Count == 0)
                        {
                            continue;
                        }

                        sections[section] = set.ToList();
                    }

                    return sections;
                }

                private static Dictionary<string, IEnumerable<string>> GetF14ManualAiCrewKeywordSections()
                {
                    return new Dictionary<string, IEnumerable<string>>(StringComparer.OrdinalIgnoreCase)
                    {
                        {
                            "Radio",
                            new[]
                            {
                                "Radio Frequency [0..3] [0..9] [0..9] [Point; Decimal] [0..9] [0; 2 5; 5 0; 7 5]"
                            }
                        },
                        {
                            "Datalink",
                            new[]
                            {
                                "Link Tune [0..9] [0..9] [Point; Decimal] [0..9]"
                            }
                        },
                        {
                            "TACAN",
                            new[]
                            {
                                "TACAN Tune [X-Ray; Yankee] [0..1] [0..9] [0..9]"
                            }
                        },
                        {
                            "Radar",
                            new[]
                            {
                                "Scan Range [0..30,5] [Angels; on] [the deck; 1..4,5]"
                            }
                        },
                        {
                            "LANTIRN",
                            new[]
                            {
                                "Track Marker [0..10]",
                                "Laser Code [5..7] [1..8] [1..8]"
                            }
                        },
                        {
                            "Weapons",
                            new[]
                            {
                                "Pre Planned [1..8] To Station [3..6]"
                            }
                        },
                        {
                            "Utility/Navigation",
                            new[]
                            {
                                "Map Marker [0..10] to [Waypoint 1; Waypoint 2; Waypoint 3; Steerpoint]",
                                "Map Marker [0..10] to Grid",
                                "[Fly; Orbit] Marker [0..10]",
                                "Direct [Waypoint; Steerpoint] [1..50]"
                            }
                        }
                    };
                }

                private static string ClassifyF14AiCrewKeywordSection(string commandId)
                {
                    if (string.IsNullOrWhiteSpace(commandId))
                    {
                        return null;
                    }

                    if (commandId.StartsWith("wMsgJ_RDR_", StringComparison.OrdinalIgnoreCase))
                    {
                        return "Radar";
                    }

                    if (commandId.StartsWith("wMsgJ_LAN_", StringComparison.OrdinalIgnoreCase)
                        || commandId.StartsWith("wMsgLANTIRN_", StringComparison.OrdinalIgnoreCase))
                    {
                        return "LANTIRN";
                    }

                    if (commandId.StartsWith("wMsgJ_WPN_", StringComparison.OrdinalIgnoreCase))
                    {
                        return "Weapons";
                    }

                    if (commandId.StartsWith("wMsgJ_RAD_182_", StringComparison.OrdinalIgnoreCase))
                    {
                        return "Radio";
                    }

                    if (F14SupercarrierCommandIds.Contains(commandId))
                    {
                        return "Supercarriers";
                    }

                    if (commandId.StartsWith("wMsgJ_RAD_DL_", StringComparison.OrdinalIgnoreCase))
                    {
                        return "Datalink";
                    }

                    if (commandId.StartsWith("wMsgJ_RAD_TCN_", StringComparison.OrdinalIgnoreCase))
                    {
                        return "TACAN";
                    }

                    if (commandId.StartsWith("wMsgJ_UTIL_NAV_", StringComparison.OrdinalIgnoreCase))
                    {
                        return "Utility/Navigation";
                    }

                    if (commandId.StartsWith("wMsgJ_WLKMN_", StringComparison.OrdinalIgnoreCase))
                    {
                        return "Walkman";
                    }

                    if (commandId.StartsWith("wMsgJ_UTIL_CONTR_", StringComparison.OrdinalIgnoreCase)
                        || commandId.Equals("wMsgJ_RESET", StringComparison.OrdinalIgnoreCase))
                    {
                        return "Crew Contract";
                    }

                    if (commandId.StartsWith("wMsgJ_DEF_", StringComparison.OrdinalIgnoreCase))
                    {
                        return "Defensive/Countermeasures";
                    }

                    if (commandId.StartsWith("wMsgJ_STRT_", StringComparison.OrdinalIgnoreCase))
                    {
                        return "Startup and Shutdown";
                    }

                    if (commandId.StartsWith("wMsgJ_SDWN_", StringComparison.OrdinalIgnoreCase))
                    {
                        return "Startup and Shutdown";
                    }

                    if (commandId.StartsWith("wMsgJ_CANOPY_", StringComparison.OrdinalIgnoreCase)
                        || commandId.StartsWith("wMsgJ_MENU_", StringComparison.OrdinalIgnoreCase)
                        || commandId.StartsWith("wMsgJ_UTIL_", StringComparison.OrdinalIgnoreCase))
                    {
                        return "Miscellaneous";
                    }

                    if (commandId.StartsWith("wMsgI_", StringComparison.OrdinalIgnoreCase))
                    {
                        return "AI Pilot";
                    }

                    return null;
                }

                private static Dictionary<string, List<string>> BuildF4EAiCrewKeywordSections()
                {
                    Dictionary<string, SortedSet<string>> buckets = new Dictionary<string, SortedSet<string>>(StringComparer.OrdinalIgnoreCase);
                    foreach (string section in F4EAiCrewKeywordSectionOrder)
                    {
                        buckets[section] = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
                    }

                    foreach (KeyValuePair<string, string> alias in Extensions.WSO.Aliases.aicommands)
                    {
                        string phrase = (alias.Key ?? string.Empty).Trim();
                        string commandId = alias.Value ?? string.Empty;
                        if (string.IsNullOrWhiteSpace(phrase) || string.IsNullOrWhiteSpace(commandId))
                        {
                            continue;
                        }

                        string section = ClassifyF4EAiCrewKeywordSection(commandId);
                        if (string.IsNullOrWhiteSpace(section))
                        {
                            continue;
                        }

                        if (buckets.TryGetValue(section, out SortedSet<string> set))
                        {
                            set.Add(phrase);
                        }
                    }

                    foreach (KeyValuePair<string, IEnumerable<string>> extra in GetF4EManualAiCrewKeywordSections())
                    {
                        if (string.IsNullOrWhiteSpace(extra.Key) || extra.Value == null)
                        {
                            continue;
                        }

                        if (!buckets.TryGetValue(extra.Key, out SortedSet<string> set))
                        {
                            continue;
                        }

                        foreach (string keyword in extra.Value)
                        {
                            if (!string.IsNullOrWhiteSpace(keyword))
                            {
                                set.Add(keyword.Trim());
                            }
                        }
                    }

                    Dictionary<string, List<string>> sections = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
                    foreach (string section in F4EAiCrewKeywordSectionOrder)
                    {
                        if (!buckets.TryGetValue(section, out SortedSet<string> set) || set.Count == 0)
                        {
                            continue;
                        }

                        sections[section] = set.ToList();
                    }

                    return sections;
                }

                private static Dictionary<string, IEnumerable<string>> GetF4EManualAiCrewKeywordSections()
                {
                    return new Dictionary<string, IEnumerable<string>>(StringComparer.OrdinalIgnoreCase)
                    {
                        {
                            "Navigation",
                            new[]
                            {
                                "Deactivate/Hold/Hold at [Flight plan 1; Primary flight plan; Flight plan 2; Secondary flight plan] waypoint [1..9]",
                                "Go to [Flight Plan; Flight plan 1; Primary flight plan; Flight plan 2; Secondary flight plan] [at] waypoint [1..9]",
                                "Resume [Flight Plan; Flight plan 1; Primary flight plan; Flight plan 2; Secondary flight plan] [at] waypoint [1..9]",
                                "Resume At Waypoint [1..9]",
                                "Hold at current Waypoint",
                                "Designate [Flight plan 1; Primary flight plan; Flight plan 2; Secondary flight plan] waypoint [1..9] as [Turn point; Nav fix; Navigation fix; Target; CAP; I P; Inbound point; Fence in; Fence out; Alternate; Homebase]",
                                "Divert to [Flight plan 1; Primary flight plan; Flight plan 2; Secondary flight plan] waypoint [1..9]",
                                "Divert to <Airfield;Asset>",
                            }
                        },
                        {
                            "Weapons",
                            new[]
                            {
                                "Pave spike laser code [1] [1..7] [1..8] [1..8]",
                                "Pave Spike Lock Target",
                                "Pave Spike Unlock Target",
                            }
                        },
                        {
                            "Radio",
                            new[]
                            {
                                "Tune Radio [to] <Airfield;Asset>",
                                "Tune/Set Radio [Frequency] [2..3] [0..9] [0..9] decimal [0..9] [0;25;50;75]",
                                "Push/Select [Comm;Radio] [Button;Channel] [1..18]",
                                "Push/Select [Aux] [Button;Channel] [1..20]"
                            }
                        },
                        {
                            "Radar",
                            new[]
                            {
                                "Radar Focus Target [1..20]",
                                "Radar Lock Target [1..20]",
                                "Lock That Target",
                                "Select Next Target"
                            }
                        },
                        {
                            "TACAN",
                            new[]
                            {
                                "Tune TACAN <asset name>",
                                "Tune TACAN station [Alpha-Zulu] [Alpha-Zulu] [Alpha-Zulu]",
                                "Set/Select TACAN [channel] [zero;0;1] [0..9] [0..9] [X-ray;Yankee]"
                            }
                        },
                        {
                            "Fuel",
                            new[]
                            {
                                "Rejoin With Tanker [1..8]",
                            }
                        },
                        {
                            "Miscellaneous",
                            new[]
                            {
                                "On Station For [15; 30; 45; 60] Minutes"
                            }
                        },
                    };
                }

                private static string ClassifyF4EAiCrewKeywordSection(string commandId)
                {
                    if (string.IsNullOrWhiteSpace(commandId))
                    {
                        return null;
                    }

                    if (commandId.StartsWith("wMsgWSO_Navigation_TACAN_", StringComparison.OrdinalIgnoreCase))
                    {
                        return "TACAN";
                    }

                    if (commandId.StartsWith("wMsgWSO_Navigation", StringComparison.OrdinalIgnoreCase))
                    {
                        return "Navigation";
                    }

                    if (commandId.StartsWith("wMsgWSO_Radar_", StringComparison.OrdinalIgnoreCase)
                        || commandId.StartsWith("wMsgWSO_ToggleRadar", StringComparison.OrdinalIgnoreCase))
                    {
                        return "Radar";
                    }

                    if (commandId.StartsWith("wMsgWSO_Radio_", StringComparison.OrdinalIgnoreCase))
                    {
                        return "Radio";
                    }

                    if (commandId.StartsWith("wMsgWSO_A2G_", StringComparison.OrdinalIgnoreCase)
                        || commandId.StartsWith("wMsgWSO_Lantirn_", StringComparison.OrdinalIgnoreCase))
                    {
                        return "Weapons";
                    }

                    if (commandId.StartsWith("wMsgWSO_Systems_Chaff", StringComparison.OrdinalIgnoreCase)
                        || commandId.StartsWith("wMsgWSO_Systems_Flare", StringComparison.OrdinalIgnoreCase)
                        || commandId.StartsWith("wMsgWSO_Systems_Jammer", StringComparison.OrdinalIgnoreCase)
                        || commandId.StartsWith("wMsgWSO_CounterMeasures", StringComparison.OrdinalIgnoreCase)
                        || commandId.StartsWith("wMsgWSO_SetChaffMode", StringComparison.OrdinalIgnoreCase))
                    {
                        return "Defensive/Countermeasures";
                    }

                    if (commandId.StartsWith("wMsgWSO_Crew_", StringComparison.OrdinalIgnoreCase)
                        || commandId.StartsWith("wMsgWSO_ReportSpeed", StringComparison.OrdinalIgnoreCase))
                    {
                        return "Crew";
                    }

                    if (commandId.StartsWith("wMsgWSO_Ground_", StringComparison.OrdinalIgnoreCase))
                    {
                        return "Ground Crew";
                    }

                    if (commandId.StartsWith("wMsgWSO_Systems_AVTR_", StringComparison.OrdinalIgnoreCase))
                    {
                        return "Recorder";
                    }

                    if (commandId.StartsWith("wMsgWSO_INSAlignment_", StringComparison.OrdinalIgnoreCase))
                    {
                        return "Alignment";
                    }

                    if (commandId.StartsWith("wMsgWSO_Altitude_", StringComparison.OrdinalIgnoreCase))
                    {
                        return "Altitude";
                    }

                    if (commandId.StartsWith("wMsgWSO_Fuel_", StringComparison.OrdinalIgnoreCase))
                    {
                        return "Fuel";
                    }

                    if (commandId.StartsWith("wMsgWSO_Context_", StringComparison.OrdinalIgnoreCase))
                    {
                        return "Miscellaneous";
                    }

                    return null;
                }

                private static Dictionary<string, List<string>> BuildAH64AiCrewKeywordSections()
                {
                    Dictionary<string, SortedSet<string>> buckets = new Dictionary<string, SortedSet<string>>(StringComparer.OrdinalIgnoreCase);
                    
                    bool isPilot = Helpers.Common.IsAH64PilotSeatActive();
                    var keywordSectionOrder = isPilot ? AH64CPGKeywordSectionOrder : AH64PilotKeywordSectionOrder;

                    foreach (string section in keywordSectionOrder)
                    {
                        buckets[section] = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
                    }

                    foreach (KeyValuePair<string, string> alias in Extensions.CPG.Aliases.aicommands)
                    {
                        string phrase = (alias.Key ?? string.Empty).Trim();
                        string aliasValue = alias.Value ?? string.Empty;

                        if (string.IsNullOrWhiteSpace(phrase) || string.IsNullOrWhiteSpace(aliasValue))
                        {
                            continue;
                        }

                        try
                        {
                            // Try direct lookup in the commands table using the alias value as key.
                            if (Database.Commands.Table != null && Database.Commands.Table.TryGetValue(aliasValue, out Database.Command command))
                            {
                                // If direct lookup failed, try to find a command where the dcsid matches the alias value
                                if (command == null)
                                {
                                    command = Database.Commands.Table.Values
                                            .FirstOrDefault(cmd => !string.IsNullOrWhiteSpace(cmd.dcsid)
                                                && command.dcsid.Equals(aliasValue, StringComparison.OrdinalIgnoreCase));
                                }
                                if (command != null)
                                {
                                    // Return common George commands, plus seat-specific commands.
                                    if (command.category == CommandCategories.AH64D_George
                                        || (isPilot && command.isGeorgeCPG())
                                        || (!isPilot && command.isGeorgePilot()))
                                    {
                                        string section = ClassifyAH64AiCrewKeywordSection(command.category);
                                        if (string.IsNullOrWhiteSpace(section))
                                        {
                                            continue;
                                        }

                                        if (buckets.TryGetValue(section, out SortedSet<string> set))
                                        {
                                            set.Add(phrase);
                                        }
                                    }
                                }

                                continue;
                            }
                        }
                        catch
                        {
                            // ignore and continue
                        }
                    }

                    Dictionary<string, List<string>> sections = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
                    foreach (string section in keywordSectionOrder)
                    {
                        if (!buckets.TryGetValue(section, out SortedSet<string> set) || set.Count == 0)
                        {
                            continue;
                        }

                        sections[section] = set.ToList();
                    }

                    return sections;
                }

                private static string ClassifyAH64AiCrewKeywordSection(CommandCategories category)
                {
                    switch (category)
                    {
                        case CommandCategories.AH64D_George:
                        case CommandCategories.AH64D_George_CPG:
                        case CommandCategories.AH64D_George_PLT:
                            return "Other";
                        case CommandCategories.AH64D_George_CPG_startup:
                            return "Startup and Shutdown";
                        case CommandCategories.AH64D_George_CPG_search:
                            return "Search Tasks";
                        case CommandCategories.AH64D_George_CPG_sensors:
                            return "Sensor Management";
                        case CommandCategories.AH64D_George_CPG_targets:
                            return "Targets and Tracking";
                        case CommandCategories.AH64D_George_CPG_weapons:
                            return "Weapons";
                        case CommandCategories.AH64D_George_PLT_ground:
                            return "Startup and Shutdown";
                        case CommandCategories.AH64D_George_PLT_hover:
                            return "Hover Bob-Up";
                        case CommandCategories.AH64D_George_PLT_flight:
                            return "Flight";
                        case CommandCategories.AH64D_George_PLT_combat:
                            return "Combat";
                        case CommandCategories.AH64D_George_PLT_defensive:
                        case CommandCategories.AH64D_George_roe:
                            if (Helpers.Common.IsAH64PilotSeatActive())
                            {
                                return "Weapons";
                            }
                            return "Defensive";
                        default:
                            return null;
                    }
                }

                private static List<string> BuildAiCrewKeywords()
                {
                    try
                    {
                        string moduleId = State.currentmodule?.Id ?? string.Empty;
                        HashSet<string> keywords = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

                        if (moduleId.StartsWith("F-14", StringComparison.OrdinalIgnoreCase)
                            || moduleId.StartsWith("F14", StringComparison.OrdinalIgnoreCase)
                            || moduleId.IndexOf("F-14", StringComparison.OrdinalIgnoreCase) >= 0
                            || moduleId.IndexOf("F14", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            Dictionary<string, List<string>> sections = BuildF14AiCrewKeywordSections();
                            foreach (string sectionName in F14AiCrewKeywordSectionOrder)
                            {
                                if (!sections.TryGetValue(sectionName, out List<string> sectionKeywords))
                                {
                                    continue;
                                }

                                foreach (string key in sectionKeywords)
                                {
                                    keywords.Add(key);
                                }
                            }
                        }
                        else if (State.IsF4E)
                        {
                            Dictionary<string, List<string>> sections = BuildF4EAiCrewKeywordSections();
                            foreach (string sectionName in F4EAiCrewKeywordSectionOrder)
                            {
                                if (!sections.TryGetValue(sectionName, out List<string> sectionKeywords))
                                {
                                    continue;
                                }

                                foreach (string key in sectionKeywords)
                                {
                                    keywords.Add(key);
                                }
                            }
                        }
                        else if (State.IsAH64D)
                        {
                            // AH-64D: return common George commands plus seat-specific commands.
                            bool isPilot = Helpers.Common.IsAH64PilotSeatActive();

                            foreach (KeyValuePair<string, string> alias in Database.Aliases.aicommands)
                            {
                                string phrase = (alias.Key ?? string.Empty).Trim();
                                string aliasValue = alias.Value ?? string.Empty;

                                if (string.IsNullOrWhiteSpace(phrase) || string.IsNullOrWhiteSpace(aliasValue))
                                {
                                    continue;
                                }

                                try
                                {
                                    // Try direct lookup in the commands table using the alias value as key.
                                    if (Database.Commands.Table != null && Database.Commands.Table.TryGetValue(aliasValue, out Database.Command cmd))
                                    {
                                        // Return common George commands, plus seat-specific commands.
                                        if (cmd != null && (cmd.category == CommandCategories.AH64D_George
                                            || (isPilot && cmd.isGeorgeCPG())
                                            || (!isPilot && cmd.isGeorgePilot())))
                                        {
                                            keywords.Add(phrase);
                                        }

                                        continue;
                                    }

                                    // If direct lookup failed, try to find a command where the dcsid matches the alias value.
                                    if (Database.Commands.Table != null)
                                    {
                                        var found = Database.Commands.Table.Values
                                            .FirstOrDefault(command => !string.IsNullOrWhiteSpace(command.dcsid)
                                                && command.dcsid.Equals(aliasValue, StringComparison.OrdinalIgnoreCase));
                                        if (found != null && (found.category == CommandCategories.AH64D_George
                                            || (isPilot && found.isGeorgeCPG())
                                            || (!isPilot && found.isGeorgePilot())))
                                        {
                                            keywords.Add(phrase);
                                        }
                                    }
                                }
                                catch
                                {
                                    // ignore and continue
                                }
                            }
                        }

                        return keywords
                            .Where(k => !string.IsNullOrWhiteSpace(k))
                            .OrderBy(k => k, StringComparer.OrdinalIgnoreCase)
                            .ToList();
                    }
                    catch
                    {
                        return new List<string>();
                    }
                }

                private static void StartWebHost()
                {
                    if (isRunning || !IsOpenKneeboardOutEnabled())
                    {
                        return;
                    }

                    try
                    {
                        string prefix = GetPrefix();
                        string lanPrefix = GetLanPrefix();
                        bool allowLan = IsOpenKneeboardOutLanAllowed();
                        bool lanBound = false;

                        listener = new HttpListener();
                        listener.Prefixes.Add(prefix);

                        if (allowLan)
                        {
                            listener.Prefixes.Add(lanPrefix);
                        }

                        try
                        {
                            listener.Start();
                            lanBound = allowLan;
                        }
                        catch (HttpListenerException ex)
                        {
                            if (!allowLan)
                            {
                                throw;
                            }

                            listener.Close();
                            listener = new HttpListener();
                            listener.Prefixes.Add(prefix);
                            listener.Start();

                            Log.Write("VAICOM Kneeboard LAN host binding failed; using localhost only: " + ex.Message, Colors.Warning);
                        }

                        Interlocked.Exchange(ref lastClientRequestUtcTicks, 0);
                        Interlocked.Exchange(ref lastLanClientRequestUtcTicks, 0);
                        isRunning = true;
                        listenerThread = new Thread(ListenLoop) { IsBackground = true, Name = "OpenKneeboardWebHost" };
                        listenerThread.Start();
                        OpenKneeboardNavigraphTileRefresh.Start(GetNavigraphTileRefreshContext);

                        try
                        {
                            State.configurationwindow?.Dispatcher.BeginInvoke((Action)delegate
                            {
                                State.configurationwindow.ChangeOKHostbug();
                            });
                        }
                        catch
                        {
                        }

                        Log.Write("VAICOM Kneeboard dashboard host started at " + prefix, Colors.Message);
                        if (lanBound)
                        {
                            Log.Write("VAICOM Kneeboard LAN access enabled at " + GetLanAccessUrl(), Colors.Message);
                        }
                    }
                    catch (Exception ex)
                    {
                        isRunning = false;
                        Log.Write("VAICOM Kneeboard dashboard host failed to start: " + ex.Message, Colors.Warning);
                    }
                }

                private static void StopWebHost()
                {
                    if (!isRunning)
                    {
                        return;
                    }

                    try
                    {
                        isRunning = false;
                        OpenKneeboardNavigraphTileRefresh.Stop();
                        listener?.Stop();
                        listener?.Close();
                        listener = null;

                        try
                        {
                            State.configurationwindow?.Dispatcher.BeginInvoke((Action)delegate
                            {
                                State.configurationwindow.ChangeOKHostbug();
                            });
                        }
                        catch
                        {
                        }
                    }
                    catch
                    {
                    }
                }

                private static void ListenLoop()
                {
                    while (isRunning && listener != null)
                    {
                        try
                        {
                            HttpListenerContext context = listener.GetContext();
                            Task.Run(async () =>
                            {
                                await RequestDispatchLimiter.WaitAsync().ConfigureAwait(false);
                                try
                                {
                                    HandleContext(context);
                                }
                                catch (Exception ex)
                                {
                                    try
                                    {
                                        string msg = ex == null ? "" : (ex.Message ?? "");
                                        if (msg.IndexOf("The specified network name is no longer available", StringComparison.OrdinalIgnoreCase) < 0)
                                        {
                                            Log.Write("OpenKneeboard dashboard request worker error: " + msg, Colors.Warning);
                                        }
                                    }
                                    catch
                                    {
                                    }

                                    try
                                    {
                                        context.Response.StatusCode = 500;
                                        context.Response.Close();
                                    }
                                    catch
                                    {
                                    }
                                }
                                finally
                                {
                                    RequestDispatchLimiter.Release();
                                }
                            });
                        }
                        catch (HttpListenerException)
                        {
                            break;
                        }
                        catch (ObjectDisposedException)
                        {
                            break;
                        }
                        catch (Exception ex)
                        {
                            Log.Write("OpenKneeboard dashboard request error: " + ex.Message, Colors.Warning);
                        }
                    }
                }

                private static void HandleContext(HttpListenerContext context)
                {
                    long requestTicks = DateTime.UtcNow.Ticks;
                    Interlocked.Exchange(ref lastClientRequestUtcTicks, requestTicks);
                    string path = context.Request.Url.AbsolutePath.ToLowerInvariant();
                    if (!context.Request.IsLocal && (path == "/okb/state" || path == "/okb/clock"))
                    {
                        Interlocked.Exchange(ref lastLanClientRequestUtcTicks, requestTicks);
                    }

                    if (path == "/okb")
                    {
                        context.Response.StatusCode = 302;
                        context.Response.RedirectLocation = "/okb/";
                        context.Response.Close();
                        return;
                    }

                    if (path == "/okb/" || path == "/okb/index.html")
                    {
                        WriteText(context.Response, GetIndexHtmlWithStoreLookup(), "text/html; charset=utf-8");
                        return;
                    }

                    if (path == "/okb/css/okb.css")
                    {
                        string css = GetOkbUiTextResource("OKB_Out_CSS");
                        if (!string.IsNullOrWhiteSpace(css))
                        {
                            WriteText(context.Response, css, "text/css; charset=utf-8");
                        }
                        else
                        {
                            context.Response.StatusCode = 404;
                            context.Response.Close();
                        }
                        return;
                    }

                    if (path.StartsWith("/okb/js/", StringComparison.Ordinal))
                    {
                        string resourceName = "";
                        switch (path)
                        {
                            case "/okb/js/okb-01-core.js":
                                resourceName = "OKB_Out_JS_01_Core";
                                break;
                            case "/okb/js/okb-02-data-map.js":
                                resourceName = "OKB_Out_JS_02_Data_Map";
                                break;
                            case "/okb/js/okb-03-flightplan.js":
                                resourceName = "OKB_Out_JS_03_FlightPlan";
                                break;
                            case "/okb/js/okb-04-samap.js":
                                resourceName = "OKB_Out_JS_04_SaMap";
                                break;
                            case "/okb/js/okb-05-bootstrap.js":
                                resourceName = "OKB_Out_JS_05_Bootstrap";
                                break;
                            case "/okb/js/okb-lso-coaching-rules.js":
                                resourceName = "OKB_LsoCoachingRules_JS";
                                break;
                        }

                        if (!string.IsNullOrWhiteSpace(resourceName))
                        {
                            string js = GetOkbUiTextResource(resourceName);
                            if (!string.IsNullOrWhiteSpace(js))
                            {
                                if (string.Equals(path, "/okb/js/okb-04-samap.js", StringComparison.Ordinal))
                                {
                                    try
                                    {
                                        bool hasParseAh64PointPartitions = js.IndexOf("function parseAh64PointPartitions(", StringComparison.Ordinal) >= 0;
                                        bool hasParseAh64LineGroups = js.IndexOf("function parseAh64LineGroups(", StringComparison.Ordinal) >= 0;
                                        bool hasParseAh64AreaPolygons = js.IndexOf("function parseAh64AreaPolygons(", StringComparison.Ordinal) >= 0;
                                        if (!hasParseAh64PointPartitions || !hasParseAh64LineGroups || !hasParseAh64AreaPolygons)
                                        {
                                            Log.Write(
                                                "OKB JS DEBUG: okb-04-samap.js helper definition missing at serve-time. "
                                                + "parseAh64PointPartitions=" + (hasParseAh64PointPartitions ? "yes" : "no")
                                                + ", parseAh64LineGroups=" + (hasParseAh64LineGroups ? "yes" : "no")
                                                + ", parseAh64AreaPolygons=" + (hasParseAh64AreaPolygons ? "yes" : "no")
                                                + ".",
                                                Colors.Warning);
                                        }
                                    }
                                    catch
                                    {
                                    }
                                }
                                js = js.Replace(StoreLookupJsonPlaceholder, GetStoreLookupMapJson());
                                WriteText(context.Response, js, "application/javascript; charset=utf-8");
                            }
                            else
                            {
                                context.Response.StatusCode = 404;
                                context.Response.Close();
                            }
                            return;
                        }
                    }

                    if (path == "/okb/assets/okb-samthreatranges.json" || path == "/okb/okb-samthreatranges.json")
                    {
                        string json = GetOkbUiTextResource("OKB_SamThreatRanges_JSON");
                        if (!string.IsNullOrWhiteSpace(json))
                        {
                            WriteText(context.Response, json, "application/json; charset=utf-8");
                        }
                        else
                        {
                            context.Response.StatusCode = 404;
                            context.Response.Close();
                        }
                        return;
                    }

                    if (path == "/okb/assets/okb-lsocoachingrules.json")
                    {
                        string json = GetOkbUiTextResource("OKB_LsoCoachingRules_JSON");
                        if (!string.IsNullOrWhiteSpace(json))
                        {
                            WriteText(context.Response, json, "application/json; charset=utf-8");
                        }
                        else
                        {
                            context.Response.StatusCode = 404;
                            context.Response.Close();
                        }
                        return;
                    }

                    if (path == "/okb/state" || path == "/okb/index.json")
                    {
                        // Update the selected category data and associated units if the tab has been changed to display a different category.
                        // Ignore empty selectedTab probes so background index.json polling does not clear the active tab.
                        string selectedTab = NormalizeSelectedTabToken((context.Request.QueryString["selectedTab"] ?? string.Empty).Trim());
                        if (!string.IsNullOrEmpty(selectedTab)
                            && !currentSelectedTab.Equals(selectedTab, StringComparison.OrdinalIgnoreCase))
                        {
                            currentSelectedTab = selectedTab;
                            // If we have just switched to the flight plan tab then do an
                            // immediate server update request so we have the latest data available.
                            if (IsFlightPlanTabSelected())
                            {
                                DcsClient.SendUpdateRequest();
                            }
                            else
                            {
                                UpdateActiveCategory(currentSelectedTab, true);
                            }

                        }

                        WriteJson(context.Response, BuildSnapshotJson());
                        return;
                    }

                    if (path == "/okb/clock")
                    {
                        WriteJson(context.Response, BuildClockJson());
                        return;
                    }

                    if (path == "/okb/sa/ownship")
                    {
                        WriteJson(context.Response, BuildOwnshipJson());
                        return;
                    }

                    if (path == "/okb/fltpln/avbus")
                    {
                        WriteJson(context.Response, BuildAvBusJson());
                        return;
                    }

                    if (path == "/okb/dev/servermessages")
                    {
                        bool enable = string.Equals(context.Request.QueryString["enabled"], "1", StringComparison.OrdinalIgnoreCase)
                            || string.Equals(context.Request.QueryString["enabled"], "true", StringComparison.OrdinalIgnoreCase);

                        SetRawServerCaptureEnabled(enable);
                        WriteJson(context.Response, "{\"ok\":true}");
                        return;
                    }

                    if (path == "/okb/dev/refresh")
                    {
                        try
                        {
                            DcsClient.SendUpdateRequest();
                        }
                        catch
                        {
                        }

                        ForceRefreshOutDashboardData();
                        WriteJson(context.Response, "{\"ok\":true}");
                        return;
                    }

                    if (path == "/okb/dtc/list")
                    {
                        RefreshDtcFilesSnapshot();
                        WriteJson(context.Response, BuildSnapshotJson());
                        return;
                    }

                    if (path == "/okb/dtc/select")
                    {
                        string file = context.Request.QueryString["file"] ?? "";
                        bool ok = SelectDtcFileSnapshot(file);
                        if (!ok)
                        {
                            context.Response.StatusCode = 400;
                        }

                        WriteJson(context.Response, BuildSnapshotJson());
                        return;
                    }

                    if (path == "/okb/logo.png")
                    {
                        byte[] logo = GetLogoBytes();
                        if (logo != null && logo.Length > 0)
                        {
                            WriteBinary(context.Response, logo, "image/png");
                        }
                        else
                        {
                            context.Response.StatusCode = 404;
                            context.Response.Close();
                        }
                        return;
                    }

                    if (path == "/okb/notes/background")
                    {
                        context.Response.Headers["Cache-Control"] = "no-store";
                        try
                        {
                            string root = GetEfbChartsRootPath();
                            foreach (string name in new[] { "notes.png", "notes.jpg" })
                            {
                                string file = Path.Combine(root, name);
                                try
                                {
                                    using (FileStream stream = File.OpenRead(file))
                                    {
                                        var info = new FileInfo(file);
                                        string etag = "\"" + name + "-" + info.LastWriteTimeUtc.Ticks.ToString("x")
                                            + "-" + stream.Length.ToString("x") + "\"";
                                        context.Response.Headers["ETag"] = etag;
                                        if (string.Equals(context.Request.Headers["If-None-Match"], etag, StringComparison.Ordinal))
                                        {
                                            context.Response.StatusCode = 304;
                                            context.Response.Close();
                                            return;
                                        }

                                        using (var buffer = new MemoryStream())
                                        {
                                            stream.CopyTo(buffer);
                                            WriteBinary(context.Response, buffer.ToArray(), GetEfbChartContentType(Path.GetExtension(file)));
                                            return;
                                        }
                                    }
                                }
                                catch (FileNotFoundException) { }
                                catch (DirectoryNotFoundException) { }
                            }
                            context.Response.StatusCode = 404;
                            context.Response.Close();
                        }
                        catch
                        {
                            context.Response.StatusCode = 500;
                            context.Response.Close();
                        }
                        return;
                    }

                    // Prevent browser caches from bypassing the live Navigraph gate.
                    if (path == "/okb/efb/charts" || path == "/okb/efb/airports"
                        || path == "/okb/efb/chart" || path == "/okb/efb/navtile")
                    {
                        context.Response.Headers["Cache-Control"] = "no-store, no-cache, must-revalidate";
                        context.Response.Headers["Pragma"] = "no-cache";
                    }

                    if (path == "/okb/efb/charts")
                    {
                        string airport = context.Request.QueryString["airport"] ?? "";
                        bool useNavigraph = IsNavigraphContentAllowed();

                        if (useNavigraph)
                        {
                            // Try fetching navigraph chart catalog via API helper; fall back to local charts on error
                            try
                            {
                                var navJson = OpenKneeboardNavigraphApiProxy.BuildChartsJsonFallback(airport);
                                if (!string.IsNullOrWhiteSpace(navJson))
                                {
                                    bool hasNavigraphCharts = false;
                                    try
                                    {
                                        var obj = JObject.Parse(navJson);
                                        var charts = obj["charts"] as JArray;
                                        hasNavigraphCharts = charts != null && charts.Count > 0;
                                    }
                                    catch
                                    {
                                        hasNavigraphCharts = false;
                                    }

                                    if (hasNavigraphCharts && IsNavigraphContentAllowed())
                                    {
                                        WriteJson(context.Response, navJson);
                                        return;
                                    }
                                }
                            }
                            catch
                            {
                                // fall through to local
                            }
                        }

                        WriteJson(context.Response, BuildEfbChartsJson(airport));
                        return;
                    }

                    if (path == "/okb/efb/airports")
                    {
                        WriteJson(context.Response, BuildEfbAirportsJson());
                        return;
                    }

                    if (path == "/okb/efb/elevation")
                    {
                        WriteJson(context.Response, BuildEfbElevationJson(context.Request));
                        return;
                    }

                    if (path == "/okb/efb/terrain-grid")
                    {
                        WriteJson(context.Response, BuildEfbTerrainGridJson(context.Request));
                        return;
                    }

                    if (path == "/okb/lso/action")
                    {
                        if (!string.Equals(context.Request.HttpMethod, "POST", StringComparison.OrdinalIgnoreCase))
                        {
                            context.Response.StatusCode = 405;
                            WriteJson(context.Response, "{\"ok\":false}");
                            return;
                        }
                        string action = context.Request.QueryString["action"] ?? "";
                        string id = context.Request.QueryString["id"];
                        bool ok = LsoHistory.Action(GetLsoHistoryPath(), action, GetLsoContext(), id);
                        if (!ok) context.Response.StatusCode = 400;
                        WriteJson(context.Response, JsonConvert.SerializeObject(new { ok, history = LsoHistory.Snapshot(GetLsoHistoryPath(), State.activeconfig != null && State.activeconfig.OpenKneeboard_LsoEnabled, GetLsoContext()) }));
                        return;
                    }

                    if (path == "/okb/efb/historytracks")
                    {
                        string method = (context.Request.HttpMethod ?? "GET").Trim().ToUpperInvariant();
                        if (method == "GET")
                        {
                            WriteJson(context.Response, LoadSavedHistoryTracksJson());
                            return;
                        }

                        if (method == "POST" || method == "PUT")
                        {
                            string body = ReadRequestBody(context.Request);
                            bool ok = SaveSavedHistoryTracksJson(body);
                            if (!ok)
                            {
                                context.Response.StatusCode = 400;
                                WriteJson(context.Response, "{\"ok\":false}");
                                return;
                            }

                            WriteJson(context.Response, "{\"ok\":true}");
                            return;
                        }

                        context.Response.StatusCode = 405;
                        WriteJson(context.Response, "{\"error\":\"method_not_allowed\"}");
                        return;
                    }

                    if (path == "/okb/efb/sendkeys")
                    {
                        string method = (context.Request.HttpMethod ?? "GET").Trim().ToUpperInvariant();
                        if (method != "POST")
                        {
                            context.Response.StatusCode = 405;
                            WriteJson(context.Response, "{\"ok\":false,\"error\":\"method_not_allowed\"}");
                            return;
                        }

                        string body = ReadRequestBody(context.Request);
                        string text = ExtractSendKeysText(body);
                        bool ok = TrySendTextToActiveWindow(text);
                        if (!ok)
                        {
                            context.Response.StatusCode = 400;
                            WriteJson(context.Response, "{\"ok\":false,\"error\":\"send_failed\"}");
                            return;
                        }

                        WriteJson(context.Response, "{\"ok\":true}");
                        return;
                    }

                    if (path == "/okb/efb/chart")
                    {
                        string chartId = context.Request.QueryString["id"] ?? "";
                        if (chartId.StartsWith("nav:", StringComparison.OrdinalIgnoreCase) && IsNavigraphContentAllowed())
                        {
                            try
                            {
                                var parts = chartId.Substring(4).Split(':'); // nav:chartId:tilez:tilex:tiley or nav:chartId
                                if (parts.Length >= 1)
                                {
                                    string navChartId = parts[0];
                                    byte[] tileBytes = null;
                                    string contentType = "image/png";
                                    if (parts.Length == 4)
                                    {
                                        int z = int.Parse(parts[1]);
                                        int x = int.Parse(parts[2]);
                                        int y = int.Parse(parts[3]);
                                        tileBytes = OpenKneeboardNavigraphApiProxy.GetChartTileBytes(navChartId, z, x, y);
                                    }
                                    else
                                    {
                                        bool useNight = false;
                                        string mode = context.Request.QueryString["mode"] ?? "";
                                        if (string.Equals(mode, "night", StringComparison.OrdinalIgnoreCase))
                                        {
                                            useNight = true;
                                        }
                                        tileBytes = OpenKneeboardNavigraphApiProxy.GetChartImageBytes(navChartId, useNight);
                                    }

                                    if (tileBytes != null && tileBytes.Length > 0 && IsNavigraphContentAllowed())
                                    {
                                        WriteBinary(context.Response, tileBytes, contentType);
                                        return;
                                    }
                                }
                            }
                            catch
                            {
                                // fallback to local chart
                            }
                        }

                        string contentTypeLocal;
                        byte[] chartBytesLocal = ReadEfbChartBytes(chartId, out contentTypeLocal);
                        if (chartBytesLocal == null || chartBytesLocal.Length == 0)
                        {
                            context.Response.StatusCode = 404;
                            context.Response.Close();
                            return;
                        }
                        WriteBinary(context.Response, chartBytesLocal, contentTypeLocal);
                        return;
                    }

                    if (path == "/okb/efb/navtile")
                    {
                        int z = 0;
                        int x = 0;
                        int y = 0;
                        bool okZ = int.TryParse(context.Request.QueryString["z"] ?? "", out z);
                        bool okX = int.TryParse(context.Request.QueryString["x"] ?? "", out x);
                        bool okY = int.TryParse(context.Request.QueryString["y"] ?? "", out y);
                        string mode = (context.Request.QueryString["mode"] ?? "").Trim();
                        string layer = (context.Request.QueryString["layer"] ?? "").Trim();
                        bool useNight = string.Equals(mode, "night", StringComparison.OrdinalIgnoreCase);

                        if (!okZ || !okX || !okY || z < 0 || x < 0 || y < 0)
                        {
                            context.Response.StatusCode = 400;
                            WriteJson(context.Response, "{\"error\":\"invalid_tile_coordinates\"}");
                            return;
                        }

                        byte[] bytes = null;
                        try
                        {
                            bytes = OpenKneeboardNavigraphApiProxy.GetEnrouteVfrTileBytes(z, x, y, useNight, layer);
                        }
                        catch
                        {
                            bytes = null;
                        }

                        if (bytes == null || bytes.Length == 0 || !IsNavigraphContentAllowed())
                        {
                            context.Response.StatusCode = 404;
                            context.Response.Close();
                            return;
                        }

                        WriteBinary(context.Response, bytes, "image/png");
                        return;
                    }

                    if (path == "/okb/helpdoc")
                    {
                        string tab = context.Request.QueryString["tab"] ?? "";
                        string payload = BuildHelpDocTabHtml(tab);
                        if (string.Equals(payload, "<p>Help document not found.</p>", StringComparison.Ordinal))
                        {
                            string resolved = ResolveHelpDocPath();
                            if (!string.IsNullOrWhiteSpace(resolved))
                            {
                                payload = "<p>Help document not found at startup location.</p><p>Resolved candidate: " + WebUtility.HtmlEncode(resolved) + "</p>";
                            }
                        }
                        WriteText(context.Response, payload, "text/html; charset=utf-8");
                        return;
                    }

                    if (path == "/okb/helpimg")
                    {
                        string file = context.Request.QueryString["name"] ?? "";
                        string contentType;
                        byte[] imageBytes = ReadHelpDocImageBytes(file, out contentType);
                        if (imageBytes == null || imageBytes.Length == 0)
                        {
                            context.Response.StatusCode = 404;
                            context.Response.Close();
                            return;
                        }

                        WriteBinary(context.Response, imageBytes, contentType);
                        return;
                    }

                    context.Response.StatusCode = 404;
                    context.Response.Close();
                }

                public static bool IsFlightPlanTabSelected()
                {
                    if (string.IsNullOrEmpty(currentSelectedTab))
                    {
                        return false;
                    }

                    // Treat both FLT PLN (DTC) and EFB as flight-plan runtime data tabs.
                    // EFB SA map also depends on live marker/diagnostics updates.
                    return currentSelectedTab.Equals("DTC", StringComparison.OrdinalIgnoreCase)
                        || currentSelectedTab.Equals("EFB", StringComparison.OrdinalIgnoreCase);
                }

                private static string NormalizeSelectedTabToken(string selectedTab)
                {
                    string tab = (selectedTab ?? string.Empty).Trim();
                    if (tab.Equals("WX/ATC", StringComparison.OrdinalIgnoreCase)) return "ATC";
                    if (tab.Equals("FLT PLN", StringComparison.OrdinalIgnoreCase)) return "DTC";
                    return tab;
                }

                public static bool IsFlightPlanTabActive
                {
                    get
                    {
                        return HasActiveConnection && IsFlightPlanTabSelected();
                    }
                }

                private static string GetIndexHtmlWithStoreLookup()
                {
                    try
                    {
                        return IndexHtml.Replace(StoreLookupJsonPlaceholder, GetStoreLookupMapJson());
                    }
                    catch
                    {
                        return IndexHtml.Replace(StoreLookupJsonPlaceholder, "{}");
                    }
                }

                private static string GetOkbUiTextResource(string resourceKey)
                {
                    try
                    {
                        if (string.IsNullOrWhiteSpace(resourceKey))
                        {
                            return "";
                        }

                        string value = Properties.Resources.ResourceManager.GetString(resourceKey);
                        return value ?? "";
                    }
                    catch
                    {
                        return "";
                    }
                }

                private static string GetStoreLookupMapJson()
                {
                    lock (StoreLookupSync)
                    {
                        try
                        {
                            string path = ResolveStoreLookupPath();
                            string raw = "";

                            if (!string.IsNullOrWhiteSpace(path) && File.Exists(path))
                            {
                                DateTime lastWrite = File.GetLastWriteTimeUtc(path);
                                bool refresh = !string.Equals(path, storeLookupResolvedPath, StringComparison.OrdinalIgnoreCase)
                                    || lastWrite != storeLookupLastWriteUtc;

                                if (!refresh)
                                {
                                    return storeLookupMapJson;
                                }

                                raw = File.ReadAllText(path);
                                storeLookupResolvedPath = path;
                                storeLookupLastWriteUtc = lastWrite;
                            }
                            else
                            {
                                if (!TryReadEmbeddedStoreLookupJson(out raw))
                                {
                                    return storeLookupMapJson;
                                }

                                storeLookupResolvedPath = "<embedded>";
                                storeLookupLastWriteUtc = DateTime.MinValue;
                            }

                            JObject parsed = JObject.Parse(raw);

                            JToken mapToken = null;
                            JProperty mapProperty = parsed.Properties()
                                .FirstOrDefault(p => string.Equals(p.Name, "map", StringComparison.OrdinalIgnoreCase));

                            if (mapProperty != null && mapProperty.Value != null && mapProperty.Value.Type == JTokenType.Object)
                            {
                                mapToken = mapProperty.Value;
                            }
                            else
                            {
                                mapToken = parsed;
                            }

                            storeLookupMapJson = mapToken.ToString(Formatting.None);

                        }
                        catch
                        {
                            if (string.IsNullOrWhiteSpace(storeLookupMapJson))
                            {
                                storeLookupMapJson = "{}";
                            }
                        }

                        return string.IsNullOrWhiteSpace(storeLookupMapJson) ? "{}" : storeLookupMapJson;
                    }
                }

                private static string ResolveStoreLookupPath()
                {
                    try
                    {
                        string baseDir = AppDomain.CurrentDomain.BaseDirectory;
                        if (string.IsNullOrWhiteSpace(baseDir))
                        {
                            return "";
                        }

                        string[] candidates = new[]
                        {
                            Path.Combine(baseDir, "Helpers", "StoreClsidLookup.json"),
                            Path.Combine(baseDir, "StoreClsidLookup.json")
                        };

                        foreach (string candidate in candidates)
                        {
                            if (!string.IsNullOrWhiteSpace(candidate) && File.Exists(candidate))
                            {
                                return candidate;
                            }
                        }
                    }
                    catch
                    {
                    }

                    return "";
                }

                private static bool TryReadEmbeddedStoreLookupJson(out string rawJson)
                {
                    rawJson = "";

                    try
                    {
                        Assembly asm = typeof(OpenKneeboardBridge).Assembly;
                        string resourceName = asm
                            .GetManifestResourceNames()
                            .FirstOrDefault(n => n.EndsWith("Helpers.StoreClsidLookup.json", StringComparison.OrdinalIgnoreCase));

                        if (string.IsNullOrWhiteSpace(resourceName))
                        {
                            return false;
                        }

                        using (Stream stream = asm.GetManifestResourceStream(resourceName))
                        {
                            if (stream == null)
                            {
                                return false;
                            }

                            using (StreamReader reader = new StreamReader(stream))
                            {
                                rawJson = reader.ReadToEnd();
                            }
                        }

                        return !string.IsNullOrWhiteSpace(rawJson);
                    }
                    catch
                    {
                        return false;
                    }
                }

                private static string BuildHelpDocTabHtml(string tab)
                {
                    try
                    {
                        EnsureHelpDocInVaAppsDocumentation();
                        string path = ResolveHelpDocPath();
                        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
                        {
                            return "<p>Help document not found.</p>";
                        }

                        string html = File.ReadAllText(path);
                        if (string.IsNullOrWhiteSpace(html))
                        {
                            return "<p>Help document is empty.</p>";
                        }

                        string globalSection = ExtractSectionById(html, "global");
                        string tabSection = ExtractSectionById(html, NormalizeHelpDocSectionId(tab));

                        if (string.IsNullOrWhiteSpace(globalSection) && string.IsNullOrWhiteSpace(tabSection))
                        {
                            return "<p>No help content found for this tab.</p>";
                        }

                        string scopedStyle = "<style>"
                            + ".okbHelpDocScope{font-family:'Segoe UI',Tahoma,Arial,sans-serif;color:#14263a !important;line-height:1.45;background:transparent;}"
                            + ".okbHelpDocScope *{writing-mode:horizontal-tb !important;text-orientation:mixed !important;transform:none !important;}"
                            + ".okbHelpDocScope,.okbHelpDocScope p,.okbHelpDocScope li,.okbHelpDocScope span,.okbHelpDocScope div{color:#14263a !important;}"
                            + ".okbHelpDocScope h2{margin:0 0 10px 0;font-size:22px;border-bottom:1px solid #c7d3df;padding-bottom:4px;color:#0f2438 !important;}"
                            + ".okbHelpDocScope h3{margin:12px 0 8px 0;font-size:18px;color:#16324b !important;}"
                            + ".okbHelpDocScope h4,.okbHelpDocScope h5,.okbHelpDocScope h6{margin:10px 0 6px 0;color:#1b3953 !important;}"
                            + ".okbHelpDocScope p{margin:8px 0;}"
                            + ".okbHelpDocScope ul,.okbHelpDocScope ol{margin:6px 0 10px 24px;padding:0;text-align:left !important;list-style-position:outside;}"
                            + ".okbHelpDocScope li{margin:4px 0;}"
                            + ".okbHelpDocScope strong,.okbHelpDocScope b{color:#0f2a43 !important;font-weight:700;}"
                            + ".okbHelpDocScope em,.okbHelpDocScope i{color:#1a3a56 !important;}"
                            + ".okbHelpDocScope code{background:#eaf1f8;border:1px solid #d5e2ef;border-radius:4px;padding:1px 5px;}"
                            + ".okbHelpDocScope pre{background:#eef4fb;border:1px solid #d5e2ef;border-radius:8px;padding:8px;overflow:auto;color:#11283f !important;}"
                            + ".okbHelpDocScope .tab{background:#ffffff;border:1px solid #c7d3df;border-radius:10px;padding:12px;margin-bottom:12px;display:block;}"
                            + ".okbHelpDocScope .controls{display:block !important;border-left:4px solid #9fb8d4;padding-left:10px;margin-top:10px;text-align:left !important;background:rgba(245,249,255,0.62);border-radius:0 6px 6px 0;}"
                            + ".okbHelpDocScope .controls > h3{display:block !important;margin:0 0 6px 0 !important;text-align:left !important;clear:both;}"
                            + ".okbHelpDocScope .controls > ul,.okbHelpDocScope .controls > ol{display:block !important;margin:0 0 12px 28px !important;padding:0 !important;text-align:left !important;clear:both;}"
                            + ".okbHelpDocScope a{color:#1a4b84;text-decoration:underline;font-weight:600;}"
                            + ".okbHelpDocScope table{width:100%;border-collapse:collapse;margin:10px 0;color:#112a42 !important;}"
                            + ".okbHelpDocScope th,.okbHelpDocScope td{border:1px solid #c7d3df;padding:6px 8px;text-align:left;vertical-align:top;}"
                            + ".okbHelpDocScope th{background:#edf3fa;color:#0f2a43 !important;}"
                            + ".okbHelpDocScope hr{border:none;border-top:1px solid #c7d3df;margin:14px 0;}"
                            + ".okbHelpDocScope .helpImage{display:block;max-width:92%;height:auto;margin:12px auto;border:1px solid #c7d3df;border-radius:8px;background:#fff;}"
                            + ".okbHelpDocScope .helpImageCaption{margin:4px auto 12px auto;text-align:center;font-size:14px;color:#3c5166;}"
                            + "body.night-mode .okbHelpDocScope{color:#dfe8f2;}"
                            + "body.night-mode .okbHelpDocScope,body.night-mode .okbHelpDocScope p,body.night-mode .okbHelpDocScope li,body.night-mode .okbHelpDocScope span,body.night-mode .okbHelpDocScope div{color:#dfe8f2 !important;}"
                            + "body.night-mode .okbHelpDocScope .tab{background:rgba(45,57,72,0.62);border-color:#5f7184;}"
                            + "body.night-mode .okbHelpDocScope h2{border-bottom-color:#5f7184;color:#eef5ff !important;}"
                            + "body.night-mode .okbHelpDocScope h3{color:#d7e8ff !important;}"
                            + "body.night-mode .okbHelpDocScope h4,body.night-mode .okbHelpDocScope h5,body.night-mode .okbHelpDocScope h6{color:#cfe1f7 !important;}"
                            + "body.night-mode .okbHelpDocScope strong,body.night-mode .okbHelpDocScope b{color:#f0f7ff !important;}"
                            + "body.night-mode .okbHelpDocScope em,body.night-mode .okbHelpDocScope i{color:#d2e7ff !important;}"
                            + "body.night-mode .okbHelpDocScope code{background:rgba(52,67,84,0.9);border-color:#5f7184;color:#e7eef8;}"
                            + "body.night-mode .okbHelpDocScope pre{background:rgba(41,54,69,0.9);border-color:#5f7184;color:#e7eef8 !important;}"
                            + "body.night-mode .okbHelpDocScope .controls{background:rgba(49,64,81,0.65);border-left-color:#7fa6ce;}"
                            + "body.night-mode .okbHelpDocScope a{color:#9bc8ff;}"
                            + "body.night-mode .okbHelpDocScope table,body.night-mode .okbHelpDocScope th,body.night-mode .okbHelpDocScope td{border-color:#5f7184;color:#e2ebf6 !important;}"
                            + "body.night-mode .okbHelpDocScope th{background:rgba(57,72,90,0.92);color:#f0f7ff !important;}"
                            + "body.night-mode .okbHelpDocScope hr{border-top-color:#5f7184;}"
                            + "body.night-mode .okbHelpDocScope .helpImage{border-color:#5f7184;background:rgba(35,47,61,0.9);}"
                            + "body.night-mode .okbHelpDocScope .helpImageCaption{color:#bfd5ec;}"
                            + "</style>";

                        string merged = string.IsNullOrWhiteSpace(globalSection)
                            ? (tabSection ?? "")
                            : (string.IsNullOrWhiteSpace(tabSection) ? globalSection : (globalSection + "\n" + tabSection));

                        return scopedStyle + "<div class='okbHelpDocScope'>" + merged + "</div>";
                    }
                    catch (Exception ex)
                    {
                        return "<p>Failed to load help content: " + WebUtility.HtmlEncode(ex.Message) + "</p>";
                    }
                }

                private static string ResolveHelpDocPath()
                {
                    try
                    {
                        string baseDir = AppDomain.CurrentDomain.BaseDirectory;
                        string asmDir = "";
                        try
                        {
                            string asmPath = typeof(OpenKneeboardBridge).Assembly.Location;
                            asmDir = string.IsNullOrWhiteSpace(asmPath) ? "" : Path.GetDirectoryName(asmPath);
                        }
                        catch
                        {
                        }

                        string vaAppsDocPath = GetVaAppsHelpDocPath();

                        string[] candidates = new[]
                        {
                            vaAppsDocPath,
                            Path.Combine(baseDir, "Extensions", "Kneeboard", "OKB", "docs", "OKBHelpDoc.html"),
                            Path.Combine(baseDir, "Extensions", "Kneeboard", "OKBHelpDoc.html"),
                            Path.Combine(baseDir, "OKBHelpDoc.html"),
                            Path.Combine(asmDir ?? "", "Extensions", "Kneeboard", "OKB", "docs", "OKBHelpDoc.html"),
                            Path.Combine(asmDir ?? "", "Extensions", "Kneeboard", "OKBHelpDoc.html"),
                            Path.Combine(asmDir ?? "", "OKBHelpDoc.html")
                        };

                        foreach (string candidate in candidates)
                        {
                            if (!string.IsNullOrWhiteSpace(candidate) && File.Exists(candidate))
                            {
                                return candidate;
                            }
                        }
                    }
                    catch
                    {
                    }

                    return "";
                }

                public static string GetOfflineHelpDocPath()
                {
                    try
                    {
                        EnsureHelpDocInVaAppsDocumentation();
                        string path = ResolveHelpDocPath();
                        if (!string.IsNullOrWhiteSpace(path) && File.Exists(path))
                        {
                            return path;
                        }
                    }
                    catch
                    {
                    }

                    return "";
                }

                public static string GetOfflineHelpDocBrowserPath()
                {
                    try
                    {
                        EnsureHelpDocInVaAppsDocumentation();

                        string vaAppsPath = GetVaAppsHelpDocPath();
                        if (!string.IsNullOrWhiteSpace(vaAppsPath) && File.Exists(vaAppsPath))
                        {
                            return CreateOfflineBrowserHelpDoc(vaAppsPath);
                        }

                        string resolved = ResolveHelpDocPath();
                        if (!string.IsNullOrWhiteSpace(resolved) && File.Exists(resolved))
                        {
                            return CreateOfflineBrowserHelpDoc(resolved);
                        }
                    }
                    catch
                    {
                    }

                    return "";
                }

                private static string CreateOfflineBrowserHelpDoc(string sourcePath)
                {
                    try
                    {
                        if (string.IsNullOrWhiteSpace(sourcePath) || !File.Exists(sourcePath))
                        {
                            return "";
                        }

                        string sourceDir = Path.GetDirectoryName(sourcePath) ?? "";
                        if (string.IsNullOrWhiteSpace(sourceDir))
                        {
                            return sourcePath;
                        }

                        string imageDir = Path.Combine(sourceDir, "Images");
                        if (Directory.Exists(imageDir))
                        {
                            EnsureBundledHelpImagesInVaAppsDocumentation(imageDir);
                        }

                        string html = File.ReadAllText(sourcePath);
                        if (string.IsNullOrWhiteSpace(html))
                        {
                            return sourcePath;
                        }

                        string offlineHtml = html.Replace("/okb/helpimg?name=", "Images/");
                        string offlinePath = Path.Combine(sourceDir, "OKBHelpDoc.offline.html");
                        File.WriteAllText(offlinePath, offlineHtml, new UTF8Encoding(false));
                        return offlinePath;
                    }
                    catch
                    {
                        return sourcePath;
                    }
                }

                private static string GetVaAppsHelpDocPath()
                {
                    try
                    {
                        string pluginRoot = GetPluginRootPath();
                        if (string.IsNullOrWhiteSpace(pluginRoot))
                        {
                            return "";
                        }

                        string docFolder = GetConfiguredSubFolder(GetRuntimeSettings().DocumentationSubFolder, "Documentation");
                        return Path.Combine(pluginRoot, docFolder, "OKBHelpDoc.html");
                    }
                    catch
                    {
                        return "";
                    }
                }

                private static string GetVaAppsHelpDocImageFolder()
                {
                    try
                    {
                        string helpDocPath = GetVaAppsHelpDocPath();
                        if (string.IsNullOrWhiteSpace(helpDocPath))
                        {
                            return "";
                        }

                        string docDir = Path.GetDirectoryName(helpDocPath);
                        if (string.IsNullOrWhiteSpace(docDir))
                        {
                            return "";
                        }

                        return Path.Combine(docDir, "Images");
                    }
                    catch
                    {
                        return "";
                    }
                }

                private static void EnsureHelpDocInVaAppsDocumentation()
                {
                    try
                    {
                        string targetPath = GetVaAppsHelpDocPath();
                        if (string.IsNullOrWhiteSpace(targetPath))
                        {
                            return;
                        }

                        string targetDir = Path.GetDirectoryName(targetPath);
                        if (string.IsNullOrWhiteSpace(targetDir))
                        {
                            return;
                        }

                        string imageDir = GetVaAppsHelpDocImageFolder();
                        if (!string.IsNullOrWhiteSpace(imageDir))
                        {
                            Directory.CreateDirectory(imageDir);
                            EnsureBundledHelpImagesInVaAppsDocumentation(imageDir);
                        }

                        string sourceHtml = GetBundledHelpDocHtml();
                        if (string.IsNullOrWhiteSpace(sourceHtml))
                        {
                            return;
                        }

                        Directory.CreateDirectory(targetDir);

                        if (!File.Exists(targetPath))
                        {
                            File.WriteAllText(targetPath, sourceHtml, new UTF8Encoding(false));
                            return;
                        }

                        string existing = "";
                        try
                        {
                            existing = File.ReadAllText(targetPath);
                        }
                        catch
                        {
                        }

                        if (!string.Equals(existing ?? "", sourceHtml, StringComparison.Ordinal))
                        {
                            File.WriteAllText(targetPath, sourceHtml, new UTF8Encoding(false));
                        }
                    }
                    catch
                    {
                    }
                }

                private static void EnsureBundledHelpImagesInVaAppsDocumentation(string imageRoot)
                {
                    try
                    {
                        if (string.IsNullOrWhiteSpace(imageRoot))
                        {
                            return;
                        }

                        Assembly asm = typeof(OpenKneeboardBridge).Assembly;
                        string[] resources = asm.GetManifestResourceNames()
                            .Where(n => n.StartsWith("OKBHelpImages/", StringComparison.OrdinalIgnoreCase)
                                || n.StartsWith("OKBHelpImages\\", StringComparison.OrdinalIgnoreCase)
                                || n.IndexOf("OKBHelpImages/", StringComparison.OrdinalIgnoreCase) >= 0
                                || n.IndexOf("OKBHelpImages\\", StringComparison.OrdinalIgnoreCase) >= 0)
                            .ToArray();

                        foreach (string resourceName in resources)
                        {
                            string relative = GetHelpImageRelativePathFromResource(resourceName);
                            if (string.IsNullOrWhiteSpace(relative))
                            {
                                continue;
                            }

                            string targetPath = Path.GetFullPath(Path.Combine(imageRoot, relative));
                            string fullRoot = Path.GetFullPath(imageRoot);
                            if (!targetPath.StartsWith(fullRoot, StringComparison.OrdinalIgnoreCase))
                            {
                                continue;
                            }

                            string targetDir = Path.GetDirectoryName(targetPath);
                            if (!string.IsNullOrWhiteSpace(targetDir))
                            {
                                Directory.CreateDirectory(targetDir);
                            }

                            using (Stream stream = asm.GetManifestResourceStream(resourceName))
                            {
                                if (stream == null) continue;

                                using (MemoryStream ms = new MemoryStream())
                                {
                                    stream.CopyTo(ms);
                                    byte[] payload = ms.ToArray();

                                    bool shouldWrite = true;
                                    if (File.Exists(targetPath))
                                    {
                                        try
                                        {
                                            byte[] existing = File.ReadAllBytes(targetPath);
                                            shouldWrite = !existing.SequenceEqual(payload);
                                        }
                                        catch
                                        {
                                            shouldWrite = true;
                                        }
                                    }

                                    if (shouldWrite)
                                    {
                                        File.WriteAllBytes(targetPath, payload);
                                    }
                                }
                            }
                        }
                    }
                    catch
                    {
                    }
                }

                private static string GetHelpImageRelativePathFromResource(string resourceName)
                {
                    try
                    {
                        if (string.IsNullOrWhiteSpace(resourceName))
                        {
                            return "";
                        }

                        string token = "OKBHelpImages";
                        int idxSlash = resourceName.IndexOf(token + "/", StringComparison.OrdinalIgnoreCase);
                        int idxBackslash = resourceName.IndexOf(token + "\\", StringComparison.OrdinalIgnoreCase);
                        int idx = idxSlash >= 0 ? idxSlash : idxBackslash;
                        if (idx < 0)
                        {
                            return "";
                        }

                        string rel = resourceName.Substring(idx + token.Length + 1);
                        rel = rel.Replace('/', Path.DirectorySeparatorChar).Replace('\\', Path.DirectorySeparatorChar);
                        rel = rel.Trim();
                        if (string.IsNullOrWhiteSpace(rel) || rel.Contains(".."))
                        {
                            return "";
                        }

                        return rel;
                    }
                    catch
                    {
                        return "";
                    }
                }

                private static string GetBundledHelpDocHtml()
                {
                    try
                    {
                        Assembly asm = typeof(OpenKneeboardBridge).Assembly;
                        string resourceName = asm
                            .GetManifestResourceNames()
                            .FirstOrDefault(n => n.EndsWith("Extensions.Kneeboard.OKBHelpDoc.html", StringComparison.OrdinalIgnoreCase)
                                || n.EndsWith("OKBHelpDoc.html", StringComparison.OrdinalIgnoreCase));

                        if (!string.IsNullOrWhiteSpace(resourceName))
                        {
                            using (Stream stream = asm.GetManifestResourceStream(resourceName))
                            {
                                if (stream != null)
                                {
                                    using (StreamReader reader = new StreamReader(stream, Encoding.UTF8, true))
                                    {
                                        string embedded = reader.ReadToEnd();
                                        if (!string.IsNullOrWhiteSpace(embedded))
                                        {
                                            return embedded;
                                        }
                                    }
                                }
                            }
                        }

                        string path = ResolveHelpDocPath();
                        if (!string.IsNullOrWhiteSpace(path) && File.Exists(path))
                        {
                            return File.ReadAllText(path);
                        }
                    }
                    catch
                    {
                    }

                    return "";
                }

                private static string NormalizeHelpDocSectionId(string tab)
                {
                    string token = (tab ?? "").Trim().ToUpperInvariant();
                    switch (token)
                    {
                        case "DTC":
                        case "FLT PLN":
                        case "FLTPLN":
                            return "fltpln";
                        case "ATC":
                        case "WX/ATC":
                            return "atc";
                        case "AWACS":
                            return "awacs";
                        case "JTAC":
                            return "jtac";
                        case "TANKER":
                            return "tanker";
                        case "AOCS":
                            return "aocs";
                        case "LSO/CVN":
                            return "lso-cvn";
                        case "FLIGHT":
                            return "flight";
                        case "AI CREW":
                        case "AICREW":
                            return "aicrew";
                        case "GND CREW":
                        case "GNDCREW":
                            return "gndcrew";
                        case "NOTES":
                            return "notes";
                        case "EFB":
                            return "efb";
                        case "LOG":
                        default:
                            return "log";
                    }
                }

                private static string ExtractSectionById(string html, string sectionId)
                {
                    if (string.IsNullOrWhiteSpace(html) || string.IsNullOrWhiteSpace(sectionId))
                    {
                        return "";
                    }

                    string pattern = "<section\\b[^>]*\\bid\\s*=\\s*['\\\"]" + Regex.Escape(sectionId) + "['\\\"][^>]*>.*?</section>";
                    Match match = Regex.Match(html, pattern, RegexOptions.IgnoreCase | RegexOptions.Singleline);
                    return match.Success ? match.Value : "";
                }

                private static byte[] ReadHelpDocImageBytes(string fileName, out string contentType)
                {
                    contentType = "application/octet-stream";

                    try
                    {
                        string normalized = (fileName ?? "").Trim();
                        if (string.IsNullOrWhiteSpace(normalized))
                        {
                            return null;
                        }

                        normalized = normalized.Replace('/', Path.DirectorySeparatorChar).Replace('\\', Path.DirectorySeparatorChar);
                        if (normalized.Contains(".."))
                        {
                            return null;
                        }

                        string ext = (Path.GetExtension(normalized) ?? "").ToLowerInvariant();
                        switch (ext)
                        {
                            case ".png": contentType = "image/png"; break;
                            case ".jpg":
                            case ".jpeg": contentType = "image/jpeg"; break;
                            case ".gif": contentType = "image/gif"; break;
                            case ".bmp": contentType = "image/bmp"; break;
                            case ".webp": contentType = "image/webp"; break;
                            case ".svg": contentType = "image/svg+xml"; break;
                            default: return null;
                        }

                        string baseFolder = GetVaAppsHelpDocImageFolder();
                        if (string.IsNullOrWhiteSpace(baseFolder) || !Directory.Exists(baseFolder))
                        {
                            return null;
                        }

                        string fullPath = Path.GetFullPath(Path.Combine(baseFolder, normalized));
                        string fullBase = Path.GetFullPath(baseFolder);
                        if (!fullPath.StartsWith(fullBase, StringComparison.OrdinalIgnoreCase))
                        {
                            return null;
                        }

                        if (!File.Exists(fullPath))
                        {
                            return null;
                        }

                        return File.ReadAllBytes(fullPath);
                    }
                    catch
                    {
                        return null;
                    }
                }

                private static string BuildSnapshotJson()
                {
                    try
                    {
                        OpenKneeboardBridgeRuntimeDataSnapshot runtimeData = GetRuntimeDataSnapshot();
                        bool moduleConnectedNow = IsModuleConnectedBroad(runtimeData);

                        // Only hard-clear runtime sections when disconnect is stable.
                        // Brief false pulses can occur during category/tab transitions.
                        if (!moduleConnectedNow && !IsWithinRuntimeDisconnectGracePeriod())
                        {
                            lock (Sync)
                            {
                                if (snapshot != null)
                                {
                                    if (snapshot.Server == null)
                                    {
                                        snapshot.Server = new OpenKneeboardServerSnapshot();
                                    }

                                    snapshot.Server.ModuleConnected = false;
                                    snapshot.Server.Aircraft = "";
                                    snapshot.Server.PlayerPosX = 0;
                                    snapshot.Server.PlayerPosY = 0;
                                    snapshot.Server.PlayerAltFeet = 0;
                                    snapshot.Server.Payload = null;
                                    snapshot.Server.Radios = new List<Servers.Server.RadioDevice>();
                                    snapshot.Server.AtcMetars = new Dictionary<string, string>();
                                    snapshot.Server.AtcIcaoTypes = new Dictionary<string, string>();
                                    snapshot.Server.Diagnostics = null;
                                    snapshot.Server.FlightMembers = new List<OpenKneeboardFlightMember>();
                                    snapshot.Server.FriendlyAssets = new List<OpenKneeboardFriendlyAsset>();
                                    snapshot.Server.MapMarkers = new List<OpenKneeboardMapMarker>();
                                    snapshot.Server.MapMarkersAuthoritativeEmpty = true;
                                }
                            }
                        }
                    }
                    catch
                    {
                    }

                    OpenKneeboardSnapshot responseModel;

                    lock (Sync)
                    {
                        responseModel = snapshot.Clone();
                    }

                    try
                    {
                        responseModel.Efb = OpenKneeboardNavigraphEfbState.BuildSnapshot(responseModel.Server);
                    }
                    catch
                    {
                    }

                    responseModel.Lso = LsoHistory.Snapshot(GetLsoHistoryPath(), State.activeconfig != null && State.activeconfig.OpenKneeboard_LsoEnabled, GetLsoContext());
                    try
                    {
                        return JsonConvert.SerializeObject(responseModel, Formatting.Indented);
                    }
                    catch
                    {
                        var fallback = new
                        {
                            ActiveCategory = responseModel.ActiveCategory,
                            NotesBuffer = responseModel.NotesBuffer,
                            AiCrewPhase = responseModel.AiCrewPhase,
                            UpdatedUtc = responseModel.UpdatedUtc,
                            Server = new
                            {
                                Theater = responseModel.Server?.Theater ?? "",
                                DcsLocation = responseModel.Server?.DcsLocation ?? "",
                                ModuleConnected = responseModel.Server?.ModuleConnected ?? false,
                                Aircraft = responseModel.Server?.Aircraft ?? "",
                                PlayerUsername = responseModel.Server?.PlayerUsername ?? "",
                                PlayerCallsign = responseModel.Server?.PlayerCallsign ?? "",
                                MissionTitle = responseModel.Server?.MissionTitle ?? "",
                                MissionBriefing = responseModel.Server?.MissionBriefing ?? "",
                                MissionDetails = responseModel.Server?.MissionDetails ?? "",
                                MissionTimeSeconds = responseModel.Server?.MissionTimeSeconds ?? 0,
                                PlayerPosX = responseModel.Server?.PlayerPosX ?? 0,
                                PlayerPosY = responseModel.Server?.PlayerPosY ?? 0,
                                PlayerAltFeet = responseModel.Server?.PlayerAltFeet ?? 0,
                                Multiplayer = responseModel.Server?.Multiplayer ?? false,
                                DebugMode = responseModel.Server?.DebugMode ?? false,
                                AtcMetars = responseModel.Server?.AtcMetars ?? new Dictionary<string, string>(),
                                FlightMembers = responseModel.Server?.FlightMembers ?? new List<OpenKneeboardFlightMember>(),
                                Diagnostics = (object)null,
                            },
                            Status = responseModel.Status,
                            AiCrewKeywords = responseModel.AiCrewKeywords,
                            AiCrewKeywordSections = responseModel.AiCrewKeywordSections,
                            RawServerMessages = responseModel.RawServerMessages,
                            Logs = responseModel.Logs,
                            Units = responseModel.Units,
                            UnitDetails = responseModel.UnitDetails,
                            AliasesChunk0 = responseModel.AliasesChunk0,
                            AliasesChunk1 = responseModel.AliasesChunk1,
                            Efb = responseModel.Efb,
                            DtcFiles = responseModel.DtcFiles,
                            DtcSelectedFile = responseModel.DtcSelectedFile,
                            DtcJson = responseModel.DtcJson,
                            DtcSourceType = responseModel.DtcSourceType,
                        };

                        return JsonConvert.SerializeObject(fallback, Formatting.Indented);
                    }
                }

                private static string BuildClockJson()
                {
                    double missionTimeSeconds = 0;
                    string missionIdentity = "";
                    DateTime sourceUtc = DateTime.UtcNow;

                    try
                    {
                        OpenKneeboardBridgeRuntimeDataSnapshot runtimeData = GetRuntimeDataSnapshot();
                        if (runtimeData.HasCurrentState)
                        {
                            missionTimeSeconds = GetMissionTimeSeconds(runtimeData);
                            missionIdentity = string.Join("|", new[]
                            {
                                runtimeData.CurrentStateTheatre ?? "",
                                runtimeData.CurrentStateMissionTitle ?? "",
                                runtimeData.CurrentStateModuleId ?? "",
                                runtimeData.CurrentStatePlayerCallsign ?? "",
                                runtimeData.CurrentStateMultiplayer ? "1" : "0"
                            });
                        }
                    }
                    catch
                    {
                    }

                    var payload = new
                    {
                        MissionTimeSeconds = missionTimeSeconds,
                        SourceUtc = sourceUtc,
                        MissionIdentity = missionIdentity,
                    };

                    return JsonConvert.SerializeObject(payload, Formatting.None);
                }

                private static string BuildOwnshipJson()
                {
                    try
                    {
                        string theater = "";
                        double posX = 0;
                        double posY = 0;
                        double altFeet = 0;
                        double headingDeg = 0;
                        bool hasHeading = false;
                        double groundSpeedKnots = 0;
                        bool hasGroundSpeed = false;
                        bool hasWow = false;
                        int wow = -1;
                        double missionTimeSeconds = 0;
                        bool hasPosition = false;
                        OpenKneeboardBridgeRuntimeDataSnapshot runtimeData = GetRuntimeDataSnapshot();
                        bool moduleConnectedNow = IsModuleConnectedStrict(runtimeData);

                        FastOwnshipState ownshipFast;
                        bool hasFastPosition = TryGetFastOwnship(out ownshipFast);
                        if (hasFastPosition)
                        {
                            posX = ownshipFast.X;
                            posY = ownshipFast.Y;
                            altFeet = ownshipFast.AltFeet;
                            hasPosition = true;
                            hasHeading = ownshipFast.HasHeading;
                            headingDeg = ownshipFast.HeadingDeg;
                            hasGroundSpeed = ownshipFast.HasGroundSpeed;
                            groundSpeedKnots = ownshipFast.GroundSpeedKnots;
                            hasWow = ownshipFast.HasWow;
                            wow = ownshipFast.Wow;
                        }

                        if (runtimeData.HasCurrentState)
                        {
                            theater = runtimeData.CurrentStateTheatre ?? "";

                            if (moduleConnectedNow)
                            {
                                // Use processed server-state airborne as authoritative WoW for stability across modules.
                                hasWow = true;
                                wow = runtimeData.CurrentStateAirborne ? 0 : 1;
                            }

                            if (!hasPosition && runtimeData.HasCurrentStateBpos)
                            {
                                posX = runtimeData.CurrentStatePosX;
                                posY = runtimeData.CurrentStatePosZ;
                                altFeet = runtimeData.CurrentStatePosY * 3.28084;
                                hasPosition = true;
                            }

                            missionTimeSeconds = GetMissionTimeSeconds(runtimeData);
                        }

                        if (!moduleConnectedNow)
                        {
                            hasWow = false;
                            wow = -1;
                        }

                        var payload = new
                        {
                            updatedUtc = DateTime.UtcNow,
                            theater = theater,
                            hasPosition = hasPosition,
                            posX = posX,
                            posY = posY,
                            altFeet = altFeet,
                            terrainAltitudeFresh = moduleConnectedNow && hasFastPosition && ownshipFast.PositionFresh,
                            terrainAltitudeAgeMs = hasFastPosition ? Math.Max(0, (DateTime.UtcNow - ownshipFast.UpdatedUtc).TotalMilliseconds) : -1,
                            hasHeading = hasHeading,
                            headingDeg = headingDeg,
                            hasGroundSpeed = hasGroundSpeed,
                            groundSpeedKnots = groundSpeedKnots,
                            hasWow = hasWow,
                            wow = wow,
                            missionTimeSeconds = missionTimeSeconds,
                        };

                        return JsonConvert.SerializeObject(payload, Formatting.None);
                    }
                    catch
                    {
                        return "{\"updatedUtc\":\"\",\"theater\":\"\",\"hasPosition\":false,\"posX\":0,\"posY\":0,\"altFeet\":0,\"missionTimeSeconds\":0}";
                    }
                }

                private static string BuildAvBusJson()
                {
                    try
                    {
                        OpenKneeboardBridgeRuntimeDataSnapshot runtimeData = GetRuntimeDataSnapshot();
                        bool moduleConnectedNow = IsModuleConnectedBroad(runtimeData);

                        FastAvBusState value;
                        bool hasAny = TryGetFastAvBus(out value);
                        bool fresh = hasAny && (DateTime.UtcNow - value.UpdatedUtc) <= TimeSpan.FromSeconds(2);

                        // AvBus stream itself is a strong runtime signal; avoid hard OFF when ID snapshots lag.
                        if (!moduleConnectedNow && hasAny)
                        {
                            moduleConnectedNow = true;
                        }

                        string state = "OFF";
                        if (moduleConnectedNow)
                        {
                            if (fresh)
                            {
                                state = value.HasFuel ? "LIVE" : "DEGRADED";
                            }
                            else if (hasAny)
                            {
                                state = "DEGRADED";
                            }
                            else
                            {
                                state = "OFF";
                            }
                        }

                        var payload = new
                        {
                            updatedUtc = hasAny ? value.UpdatedUtc : DateTime.MinValue,
                            moduleConnected = moduleConnectedNow,
                            hasData = hasAny,
                            isFresh = fresh,
                            state = state,
                            hasFuel = hasAny && value.HasFuel,
                            hasWow = hasAny && value.HasWow,
                            wow = hasAny ? value.Wow : -1,
                            hasFuelFraction = hasAny && value.HasFuelFraction,
                            fuelFraction = hasAny ? value.FuelFraction : 0,
                            hasFuelMassMaxKg = hasAny && value.HasFuelMassMaxKg,
                            fuelMassMaxKg = hasAny ? value.FuelMassMaxKg : 0,
                            hasTotalFuelKg = hasAny && value.HasTotalFuelKg,
                            totalFuelKg = hasAny ? value.TotalFuelKg : 0,
                            hasTotalFuelLbs = hasAny && value.HasTotalFuelLbs,
                            totalFuelLbs = hasAny ? value.TotalFuelLbs : 0,
                            hasInternalFuelKg = hasAny && value.HasInternalFuelKg,
                            internalFuelKg = hasAny ? value.InternalFuelKg : 0,
                            hasInternalFuelLbs = hasAny && value.HasInternalFuelLbs,
                            internalFuelLbs = hasAny ? value.InternalFuelLbs : 0,
                            hasExternalFuelKg = hasAny && value.HasExternalFuelKg,
                            externalFuelKg = hasAny ? value.ExternalFuelKg : 0,
                            hasExternalFuelLbs = hasAny && value.HasExternalFuelLbs,
                            externalFuelLbs = hasAny ? value.ExternalFuelLbs : 0,
                            fuelMassMaxSource = hasAny ? (value.FuelMassMaxSource ?? "") : "",
                        };

                        return JsonConvert.SerializeObject(payload, Formatting.None);
                    }
                    catch
                    {
                        return "{\"updatedUtc\":\"\",\"moduleConnected\":false,\"hasData\":false,\"isFresh\":false,\"state\":\"OFF\",\"hasFuel\":false}";
                    }
                }

                private static string BuildEfbTerrainGridJson(HttpListenerRequest request)
                {
                    double west, south, east, north;
                    var query = request.QueryString;
                    if (!double.TryParse(query["west"], NumberStyles.Float, CultureInfo.InvariantCulture, out west)
                        || !double.TryParse(query["south"], NumberStyles.Float, CultureInfo.InvariantCulture, out south)
                        || !double.TryParse(query["east"], NumberStyles.Float, CultureInfo.InvariantCulture, out east)
                        || !double.TryParse(query["north"], NumberStyles.Float, CultureInfo.InvariantCulture, out north)
                        || double.IsNaN(west) || double.IsNaN(south) || double.IsNaN(east) || double.IsNaN(north)
                        || west < -180 || east > 180 || south < -85 || north > 85 || east <= west || north <= south
                        || (Math.Floor(east) - Math.Floor(west) + 1) * (Math.Floor(north) - Math.Floor(south) + 1) > 9)
                    {
                        return "{\"ok\":false,\"error\":\"invalid_or_large_view\"}";
                    }
                    string theatre = GetCurrentTheatre();
                    if (string.IsNullOrWhiteSpace(theatre)) return "{\"ok\":false,\"error\":\"theatre_unavailable\"}";
                    const int size = 96;
                    try
                    {
                        var provider = (SrtmSkadiDemProvider)ElevationProvider;
                        return JsonConvert.SerializeObject(new { ok = true, size, elevationsMeters = provider.GetCachedGrid(theatre, west, south, east, north, size) });
                    }
                    catch (Exception ex)
                    {
                        Log.Write("TERR grid failed: " + ex.Message, Colors.Warning);
                        return "{\"ok\":false,\"error\":\"terrain_grid_failed\"}";
                    }
                }

                private static string BuildEfbElevationJson(HttpListenerRequest request)
                {
                    try
                    {
                        if (request == null)
                        {
                            return "{\"ok\":false,\"error\":\"invalid_request\"}";
                        }

                        double latitude;
                        double longitude;
                        bool latOk = double.TryParse(request.QueryString["lat"], NumberStyles.Float, CultureInfo.InvariantCulture, out latitude);
                        bool lonOk = double.TryParse(request.QueryString["lon"], NumberStyles.Float, CultureInfo.InvariantCulture, out longitude);
                        if (!latOk || !lonOk || double.IsNaN(latitude) || double.IsNaN(longitude) || double.IsInfinity(latitude) || double.IsInfinity(longitude))
                        {
                            return "{\"ok\":false,\"error\":\"invalid_coordinates\"}";
                        }

                        string theatre = request.QueryString["theatre"] ?? "";
                        if (string.IsNullOrWhiteSpace(theatre))
                        {
                            theatre = GetCurrentTheatre();
                        }

                        OpenKneeboardElevationResult result = ElevationProvider.GetElevation(new OpenKneeboardElevationRequest
                        {
                            Latitude = latitude,
                            Longitude = longitude,
                            Theatre = theatre ?? ""
                        });

                        double? meters = result == null ? null : result.ElevationMeters;
                        if (meters.HasValue && meters.Value < 0)
                        {
                            meters = 0;
                        }

                        double? feet = meters.HasValue ? (double?)(meters.Value * 3.280839895) : null;

                        var payload = new
                        {
                            ok = result != null && result.Success,
                            elevationMeters = meters,
                            elevationFeet = feet,
                            source = result == null ? "" : (result.Source ?? ""),
                            cache = result == null ? "" : (result.Cache ?? ""),
                            tile = result == null ? "" : (result.TileId ?? ""),
                            error = result == null ? "provider_unavailable" : (result.Error ?? "")
                        };

                        return JsonConvert.SerializeObject(payload, Formatting.None);
                    }
                    catch
                    {
                        return "{\"ok\":false,\"error\":\"elevation_request_failed\"}";
                    }
                }

                private static string BuildEfbAirportsJson()
                {
                    List<string> airports = new List<string>();
                    List<string> localAirports = new List<string>();
                    Dictionary<string, string> airportNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    bool useNavigraph = IsNavigraphContentAllowed();
                    string chartsRoot = GetEfbChartsRootPath();

                    if (useNavigraph)
                    {
                        try
                        {
                            string theatre = GetCurrentTheatre();
                            airports.AddRange(OpenKneeboardNavigraphApiProxy.GetTheatreAirportCandidates(theatre));
                            airportNames = OpenKneeboardNavigraphApiProxy.GetTheatreAirportDisplayNames(theatre);
                        }
                        catch
                        {
                            airportNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                        }
                    }

                    try
                    {
                        if (Directory.Exists(chartsRoot))
                        {
                            foreach (string dir in Directory.GetDirectories(chartsRoot, "*", SearchOption.TopDirectoryOnly))
                            {
                                string folderName = (Path.GetFileName(dir) ?? "").Trim().ToUpperInvariant();
                                string airport = ExtractAirportToken(folderName);
                                if (string.IsNullOrWhiteSpace(airport))
                                {
                                    airport = folderName;
                                }
                                if (string.IsNullOrWhiteSpace(airport))
                                {
                                    continue;
                                }

                                bool hasChartFiles = false;
                                try
                                {
                                    hasChartFiles = Directory.GetFiles(dir, "*.*", SearchOption.AllDirectories)
                                        .Any(path => IsSupportedEfbChartExtension(Path.GetExtension(path)));
                                }
                                catch
                                {
                                }

                                if (hasChartFiles)
                                {
                                    localAirports.Add(airport);
                                }
                            }
                        }
                    }
                    catch
                    {
                    }

                    airports.AddRange(localAirports);

                    airports = airports
                        .Distinct(StringComparer.OrdinalIgnoreCase)
                        .OrderBy(a => a, StringComparer.OrdinalIgnoreCase)
                        .ToList();

                    string currentTheatre = GetCurrentTheatre();
                    Dictionary<string, string> iataByIcao = OpenKneeboardNavigraphApiProxy.GetIataByIcao(airports, currentTheatre);

                    if (useNavigraph && airports.Count > 0)
                    {
                        try
                        {
                            Dictionary<string, string> overrideNames = OpenKneeboardNavigraphApiProxy.GetAirportDisplayNamesFromOverrides(airports);
                            foreach (var kv in overrideNames)
                            {
                                if (string.IsNullOrWhiteSpace(kv.Key) || string.IsNullOrWhiteSpace(kv.Value))
                                {
                                    continue;
                                }
                                if (!airportNames.ContainsKey(kv.Key) || string.IsNullOrWhiteSpace(airportNames[kv.Key]))
                                {
                                    airportNames[kv.Key] = kv.Value;
                                }
                            }

                            Dictionary<string, string> resolvedNames = OpenKneeboardNavigraphApiProxy.GetAirportNamesByIcao(airports);
                            foreach (var kv in resolvedNames)
                            {
                                if (string.IsNullOrWhiteSpace(kv.Key) || string.IsNullOrWhiteSpace(kv.Value))
                                {
                                    continue;
                                }
                                airportNames[kv.Key] = kv.Value;
                            }
                        }
                        catch
                        {
                        }
                    }

                    // A request may outlive the module connection while resolving names.
                    if (useNavigraph && !IsNavigraphContentAllowed())
                    {
                        airports = localAirports.Distinct(StringComparer.OrdinalIgnoreCase)
                            .OrderBy(a => a, StringComparer.OrdinalIgnoreCase).ToList();
                        airportNames.Clear();
                    }

                    var airportEntries = airports
                        .Select(a => new
                        {
                            icao = a,
                            iata = iataByIcao.ContainsKey(a) ? (iataByIcao[a] ?? "") : "",
                            name = airportNames.ContainsKey(a) ? (airportNames[a] ?? "") : "",
                        })
                        .ToList();

                    var payload = new
                    {
                        root = chartsRoot,
                        airports = airports,
                        airportEntries = airportEntries,
                    };

                    return JsonConvert.SerializeObject(payload, Formatting.None);
                }

                private static string BuildEfbChartsJson(string airport)
                {
                    string requestedAirport = string.IsNullOrWhiteSpace(airport)
                        ? "UNSET"
                        : airport.Trim().ToUpperInvariant();

                    string theatre = GetCurrentTheatre();
                    requestedAirport = OpenKneeboardNavigraphApiProxy.ResolveAirportCodeToIcao(requestedAirport, theatre);

                    string normalizedAirport = ExtractAirportToken(requestedAirport);
                    if (string.IsNullOrWhiteSpace(normalizedAirport))
                    {
                        normalizedAirport = requestedAirport;
                    }

                    string chartsRoot = GetEfbChartsRootPath();
                    string airportFolder = ResolveEfbAirportFolder(chartsRoot, normalizedAirport, requestedAirport);
                    List<object> charts = new List<object>();

                    try
                    {
                        if (Directory.Exists(airportFolder))
                        {
                            string[] files = Directory.GetFiles(airportFolder, "*.*", SearchOption.AllDirectories)
                                .Where(path => IsSupportedEfbChartExtension(Path.GetExtension(path)))
                                .OrderBy(path => path, StringComparer.OrdinalIgnoreCase)
                                .ToArray();

                            foreach (string file in files)
                            {
                                string chartId = BuildEfbChartId(normalizedAirport, airportFolder, file);
                                if (string.IsNullOrWhiteSpace(chartId))
                                {
                                    continue;
                                }

                                string displayName = BuildEfbChartDisplayName(airportFolder, file);
                                charts.Add(new
                                {
                                    id = chartId,
                                    name = displayName,
                                    type = "AIRPORT",
                                });
                            }
                        }
                    }
                    catch
                    {
                    }

                    var payload = new
                    {
                        airport = normalizedAirport,
                        charts = charts
                    };

                    return JsonConvert.SerializeObject(payload, Formatting.None);
                }

                private static string ResolveEfbAirportFolder(string chartsRoot, string normalizedAirport, string requestedAirport)
                {
                    try
                    {
                        string root = chartsRoot ?? "";
                        string norm = (normalizedAirport ?? "").Trim().ToUpperInvariant();
                        string requested = (requestedAirport ?? "").Trim().ToUpperInvariant();

                        if (!string.IsNullOrWhiteSpace(norm))
                        {
                            string exactNormalized = Path.Combine(root, norm);
                            if (Directory.Exists(exactNormalized))
                            {
                                return exactNormalized;
                            }
                        }

                        if (!string.IsNullOrWhiteSpace(requested))
                        {
                            string exactRequested = Path.Combine(root, requested);
                            if (Directory.Exists(exactRequested))
                            {
                                return exactRequested;
                            }
                        }

                        if (Directory.Exists(root) && !string.IsNullOrWhiteSpace(norm))
                        {
                            foreach (string dir in Directory.GetDirectories(root, "*", SearchOption.TopDirectoryOnly))
                            {
                                string folderName = (Path.GetFileName(dir) ?? "").Trim().ToUpperInvariant();
                                string token = ExtractAirportToken(folderName);
                                if (!string.IsNullOrWhiteSpace(token) && string.Equals(token, norm, StringComparison.OrdinalIgnoreCase))
                                {
                                    return dir;
                                }
                            }
                        }
                    }
                    catch
                    {
                    }

                    return Path.Combine(chartsRoot ?? "", normalizedAirport ?? "UNSET");
                }

                private static string ExtractAirportToken(string value)
                {
                    try
                    {
                        string text = (value ?? "").Trim().ToUpperInvariant();
                        if (string.IsNullOrWhiteSpace(text))
                        {
                            return "";
                        }

                        Match m = Regex.Match(text, @"\b([A-Z]{4})\b");
                        if (m.Success)
                        {
                            return (m.Groups[1].Value ?? "").Trim().ToUpperInvariant();
                        }

                        if (text.Length == 4 && text.All(c => c >= 'A' && c <= 'Z'))
                        {
                            return text;
                        }
                    }
                    catch
                    {
                    }

                    return "";
                }

                private static string GetEfbChartsRootPath()
                {
                    try
                    {
                        string firstExisting = null;
                        foreach (string savedGames in GetSavedGamesRoots())
                        {
                            if (string.IsNullOrWhiteSpace(savedGames) || !Directory.Exists(savedGames))
                            {
                                continue;
                            }

                            try
                            {
                                foreach (string dcsRoot in Directory.EnumerateDirectories(savedGames, "DCS*", SearchOption.TopDirectoryOnly))
                                {
                                    string chartsPath = Path.Combine(dcsRoot, "Kneeboard", "Vaicom Charts");
                                    if (Directory.Exists(chartsPath))
                                    {
                                        if (string.IsNullOrWhiteSpace(firstExisting))
                                        {
                                            firstExisting = chartsPath;
                                        }

                                        if (HasAnyEfbChartFiles(chartsPath))
                                        {
                                            return chartsPath;
                                        }
                                    }
                                }
                            }
                            catch
                            {
                            }

                            string fallbackChartsPath = Path.Combine(savedGames, "DCS", "Kneeboard", "Vaicom Charts");
                            if (Directory.Exists(fallbackChartsPath))
                            {
                                if (string.IsNullOrWhiteSpace(firstExisting))
                                {
                                    firstExisting = fallbackChartsPath;
                                }

                                if (HasAnyEfbChartFiles(fallbackChartsPath))
                                {
                                    return fallbackChartsPath;
                                }
                            }
                        }

                        if (!string.IsNullOrWhiteSpace(firstExisting))
                        {
                            return firstExisting;
                        }

                        string firstSavedGames = GetSavedGamesRoots().FirstOrDefault(p => !string.IsNullOrWhiteSpace(p));
                        if (!string.IsNullOrWhiteSpace(firstSavedGames))
                        {
                            return Path.Combine(firstSavedGames, "DCS", "Kneeboard", "Vaicom Charts");
                        }
                    }
                    catch
                    {
                    }

                    string profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                    return Path.Combine(profile, "Saved Games", "DCS", "Kneeboard", "Vaicom Charts");
                }

                private static bool HasAnyEfbChartFiles(string chartsRoot)
                {
                    try
                    {
                        if (string.IsNullOrWhiteSpace(chartsRoot) || !Directory.Exists(chartsRoot))
                        {
                            return false;
                        }

                        return Directory.EnumerateFiles(chartsRoot, "*.*", SearchOption.AllDirectories)
                            .Any(path => IsSupportedEfbChartExtension(Path.GetExtension(path)));
                    }
                    catch
                    {
                        return false;
                    }
                }

                private static bool IsSupportedEfbChartExtension(string extension)
                {
                    string ext = string.IsNullOrWhiteSpace(extension) ? "" : extension.Trim();
                    return EfbChartFileExtensions.Any(supported => string.Equals(supported, ext, StringComparison.OrdinalIgnoreCase));
                }

                private static string BuildEfbChartId(string airport, string airportFolder, string fullFilePath)
                {
                    try
                    {
                        if (string.IsNullOrWhiteSpace(fullFilePath))
                        {
                            return "";
                        }

                        string relative = fullFilePath;
                        if (!string.IsNullOrWhiteSpace(airportFolder)
                            && fullFilePath.StartsWith(airportFolder, StringComparison.OrdinalIgnoreCase))
                        {
                            relative = fullFilePath.Substring(airportFolder.Length)
                                .TrimStart(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                        }

                        if (string.IsNullOrWhiteSpace(relative))
                        {
                            return "";
                        }

                        string normalizedRelative = relative
                            .Replace(Path.DirectorySeparatorChar, '/')
                            .Replace(Path.AltDirectorySeparatorChar, '/');

                        return string.Concat(airport, "/", normalizedRelative);
                    }
                    catch
                    {
                        return "";
                    }
                }

                private static string BuildEfbChartDisplayName(string airportFolder, string fullFilePath)
                {
                    try
                    {
                        string relative = fullFilePath;
                        if (!string.IsNullOrWhiteSpace(airportFolder) && !string.IsNullOrWhiteSpace(fullFilePath)
                            && fullFilePath.StartsWith(airportFolder, StringComparison.OrdinalIgnoreCase))
                        {
                            relative = fullFilePath.Substring(airportFolder.Length).TrimStart(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                        }

                        string noExt = Path.ChangeExtension(relative, null) ?? relative;
                        return noExt.Replace(Path.DirectorySeparatorChar, '/').Replace(Path.AltDirectorySeparatorChar, '/');
                    }
                    catch
                    {
                        return Path.GetFileNameWithoutExtension(fullFilePath) ?? "Chart";
                    }
                }

                private static byte[] ReadEfbChartBytes(string chartId, out string contentType)
                {
                    contentType = "application/octet-stream";

                    if (string.IsNullOrWhiteSpace(chartId))
                    {
                        return null;
                    }

                    string[] parts = chartId.Split(new[] { '/' }, 2, StringSplitOptions.RemoveEmptyEntries);
                    if (parts.Length != 2)
                    {
                        return null;
                    }

                    string airport = (parts[0] ?? "").Trim().ToUpperInvariant();
                    string fileName = (parts[1] ?? "").Trim();
                    if (string.IsNullOrWhiteSpace(airport) || string.IsNullOrWhiteSpace(fileName))
                    {
                        return null;
                    }

                    string chartsRoot = GetEfbChartsRootPath();
                    string airportFolder = ResolveEfbAirportFolder(chartsRoot, airport, airport);
                    string fullPath;

                    try
                    {
                        fullPath = Path.GetFullPath(Path.Combine(airportFolder, fileName));
                    }
                    catch
                    {
                        return null;
                    }

                    string allowedRoot;
                    try
                    {
                        allowedRoot = Path.GetFullPath(airportFolder).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                            + Path.DirectorySeparatorChar;
                    }
                    catch
                    {
                        return null;
                    }

                    if (!fullPath.StartsWith(allowedRoot, StringComparison.OrdinalIgnoreCase))
                    {
                        return null;
                    }

                    string extension = Path.GetExtension(fullPath);
                    if (!IsSupportedEfbChartExtension(extension) || !File.Exists(fullPath))
                    {
                        return null;
                    }

                    contentType = GetEfbChartContentType(extension);
                    return File.ReadAllBytes(fullPath);
                }

                private static string GetEfbChartContentType(string extension)
                {
                    string ext = string.IsNullOrWhiteSpace(extension) ? "" : extension.Trim().ToLowerInvariant();
                    switch (ext)
                    {
                        case ".svg":
                            return "image/svg+xml";
                        case ".png":
                            return "image/png";
                        case ".jpg":
                        case ".jpeg":
                            return "image/jpeg";
                        case ".gif":
                            return "image/gif";
                        case ".bmp":
                            return "image/bmp";
                        case ".webp":
                            return "image/webp";
                        default:
                            return "application/octet-stream";
                    }
                }

                private static void WriteJson(HttpListenerResponse response, string payload)
                {
                    WriteText(response, payload, "application/json; charset=utf-8");
                }

                private static string ReadRequestBody(HttpListenerRequest request)
                {
                    try
                    {
                        if (request == null || request.InputStream == null)
                        {
                            return "";
                        }

                        Encoding enc = request.ContentEncoding ?? Encoding.UTF8;
                        using (var reader = new StreamReader(request.InputStream, enc))
                        {
                            return reader.ReadToEnd() ?? "";
                        }
                    }
                    catch
                    {
                        return "";
                    }
                }

                private static string ExtractSendKeysText(string rawJson)
                {
                    try
                    {
                        if (string.IsNullOrWhiteSpace(rawJson))
                        {
                            return "";
                        }

                        JObject obj = JObject.Parse(rawJson);
                        string text = (string)obj["text"] ?? "";
                        string cleaned = Regex.Replace(text.ToUpperInvariant(), "[^A-Z0-9/ -]", "");
                        if (cleaned.Length > 24)
                        {
                            cleaned = cleaned.Substring(0, 24);
                        }
                        return cleaned;
                    }
                    catch
                    {
                        return "";
                    }
                }

                private static bool TrySendTextToActiveWindow(string text)
                {
                    try
                    {
                        string token = text ?? "";
                        if (token.Length == 0)
                        {
                            return false;
                        }

                        Exception sendError = null;
                        var sendThread = new Thread(() =>
                        {
                            try
                            {
                                System.Windows.Forms.SendKeys.SendWait(token);
                            }
                            catch (Exception ex)
                            {
                                sendError = ex;
                            }
                        });
                        sendThread.IsBackground = true;
                        sendThread.SetApartmentState(ApartmentState.STA);
                        sendThread.Start();
                        sendThread.Join(2000);
                        if (sendThread.IsAlive)
                        {
                            return false;
                        }

                        if (sendError != null)
                        {
                            return false;
                        }

                        return true;
                    }
                    catch
                    {
                        return false;
                    }
                }

                private static void WriteText(HttpListenerResponse response, string payload, string contentType)
                {
                    byte[] bytes = Encoding.UTF8.GetBytes(payload ?? "");
                    response.ContentType = contentType;
                    response.ContentEncoding = Encoding.UTF8;
                    response.ContentLength64 = bytes.Length;
                    response.OutputStream.Write(bytes, 0, bytes.Length);
                    response.OutputStream.Close();
                }

                private static void WriteBinary(HttpListenerResponse response, byte[] payload, string contentType)
                {
                    byte[] bytes = payload ?? Array.Empty<byte>();
                    response.ContentType = contentType;
                    response.ContentLength64 = bytes.Length;
                    response.OutputStream.Write(bytes, 0, bytes.Length);
                    response.OutputStream.Close();
                }

                private static byte[] GetLogoBytes()
                {
                    try
                    {
                        Uri uri = new Uri("pack://application:,,,/VAICOMPRO;component/Resources/Images/VAICOMPRO logo icon 5 128.png", UriKind.Absolute);
                        var resourceInfo = Application.GetResourceStream(uri);
                        if (resourceInfo != null && resourceInfo.Stream != null)
                        {
                            using (MemoryStream ms = new MemoryStream())
                            {
                                resourceInfo.Stream.CopyTo(ms);
                                return ms.ToArray();
                            }
                        }
                    }
                    catch
                    {
                    }

                    return null;
                }

                public static void SetRawServerCaptureEnabled(bool enabled)
                {
                    bool allow = enabled;

                    lock (Sync)
                    {
                        captureRawServerMessages = allow;
                        if (!allow)
                        {
                            snapshot.RawServerMessages.Clear();
                        }
                    }
                }

                public static void AppendRawServerMessage(string rawMessage)
                {
                    if (string.IsNullOrWhiteSpace(rawMessage))
                    {
                        return;
                    }

                    bool doCapture;
                    lock (Sync)
                    {
                        doCapture = captureRawServerMessages;
                        if (!doCapture)
                        {
                            return;
                        }

                        const string probeMarker = " | vaicom.lso.probe ";
                        string entry = DateTime.UtcNow.ToString("o") + " | " + rawMessage;
                        snapshot.RawServerMessages.Add(entry);
                        if (rawMessage.StartsWith("vaicom.lso.probe ", StringComparison.Ordinal))
                        {
                            var probeEntries = snapshot.RawServerMessages.Where(item => item.Contains(probeMarker)).ToList();
                            if (probeEntries.Count > 20)
                            {
                                snapshot.RawServerMessages.Remove(probeEntries[0]);
                            }
                        }
                        if (snapshot.RawServerMessages.Count > 200)
                        {
                            int oldestOrdinary = snapshot.RawServerMessages.FindIndex(item => !item.Contains(probeMarker));
                            snapshot.RawServerMessages.RemoveAt(oldestOrdinary >= 0 ? oldestOrdinary : 0);
                        }
                        snapshot.UpdatedUtc = DateTime.UtcNow;
                    }

                    try
                    {
                        string logsFolder = GetLogFilesFolderPath();
                        if (string.IsNullOrWhiteSpace(logsFolder))
                        {
                            return;
                        }

                        string filePath = Path.Combine(logsFolder, "VAICOMPRO.ServerMessages.log");

                        lock (RawServerLogSync)
                        {
                            string line = DateTime.UtcNow.ToString("o") + " | " + rawMessage + Environment.NewLine;
                            Directory.CreateDirectory(logsFolder);
                            File.AppendAllText(filePath, line);
                        }
                    }
                    catch
                    {
                    }
                }

                private static void ResetRawServerMessagesLog()
                {
                    try
                    {
                        string logsFolder = GetLogFilesFolderPath();
                        if (string.IsNullOrWhiteSpace(logsFolder))
                        {
                            return;
                        }

                        string filePath = Path.Combine(logsFolder, "VAICOMPRO.ServerMessages.log");

                        lock (RawServerLogSync)
                        {
                            if (File.Exists(filePath))
                            {
                                File.Delete(filePath);
                            }
                        }
                    }
                    catch
                    {
                    }
                }

                private static Dictionary<string, List<string>> CloneAliasDictionary(SortedDictionary<string, List<string>> source)
                {
                    Dictionary<string, List<string>> result = new Dictionary<string, List<string>>();

                    if (source == null)
                    {
                        return result;
                    }

                    foreach (KeyValuePair<string, List<string>> pair in source)
                    {
                        result[pair.Key] = pair.Value == null ? new List<string>() : new List<string>(pair.Value);
                    }

                    return result;
                }

                private static void RefreshDtcFilesSnapshot()
                {
                    try
                    {
                        List<string> files = GetAvailableDtcFiles();

                        lock (Sync)
                        {
                            snapshot.DtcFiles = files;

                            if (!string.IsNullOrWhiteSpace(snapshot.DtcSelectedFile))
                            {
                                string selected = FindMatchingFlightPlanSelection(snapshot.DtcSelectedFile, files);
                                if (string.IsNullOrWhiteSpace(selected))
                                {
                                    snapshot.DtcSelectedFile = "";
                                    snapshot.DtcJson = "";
                                }
                                else
                                {
                                    snapshot.DtcSelectedFile = selected;
                                    if (TryReadValidatedFlightPlan(selected, out string json, out string sourceType))
                                    {
                                        snapshot.DtcJson = json;
                                        snapshot.DtcSourceType = sourceType;
                                    }
                                }
                            }

                            snapshot.UpdatedUtc = DateTime.UtcNow;
                        }
                    }
                    catch
                    {
                    }
                }

                private static bool SelectDtcFileSnapshot(string file)
                {
                    lock (Sync)
                    {
                        if (string.IsNullOrWhiteSpace(file))
                        {
                            snapshot.DtcSelectedFile = "";
                            snapshot.DtcJson = "";
                            snapshot.DtcSourceType = "";
                            snapshot.UpdatedUtc = DateTime.UtcNow;
                            return true;
                        }

                        string selected = FindMatchingFlightPlanSelection(file, snapshot.DtcFiles ?? new List<string>());

                        if (string.IsNullOrWhiteSpace(selected))
                        {
                            return false;
                        }

                        if (!TryReadValidatedFlightPlan(selected, out string json, out string sourceType))
                        {
                            return false;
                        }

                        snapshot.DtcSelectedFile = selected;
                        snapshot.DtcJson = json;
                        snapshot.DtcSourceType = sourceType;
                        snapshot.UpdatedUtc = DateTime.UtcNow;
                        return true;
                    }
                }

                private static string FindMatchingFlightPlanSelection(string requested, List<string> candidates)
                {
                    try
                    {
                        List<string> list = candidates ?? new List<string>();
                        string req = requested ?? "";

                        string direct = list.FirstOrDefault(f => string.Equals(f, req, StringComparison.OrdinalIgnoreCase));
                        if (!string.IsNullOrWhiteSpace(direct))
                        {
                            return direct;
                        }

                        string reqPath;
                        string reqRoute;
                        if (TryParseRouteSelectionToken(req, out reqPath, out reqRoute))
                        {
                            foreach (string c in list)
                            {
                                string cPath;
                                string cRoute;
                                if (!TryParseRouteSelectionToken(c, out cPath, out cRoute))
                                {
                                    continue;
                                }

                                if (string.Equals(reqRoute, cRoute, StringComparison.OrdinalIgnoreCase)
                                    && string.Equals(Path.GetFullPath(reqPath ?? ""), Path.GetFullPath(cPath ?? ""), StringComparison.OrdinalIgnoreCase))
                                {
                                    return c;
                                }
                            }
                        }

                        if (req.IndexOf(RouteSelectionPrefix, StringComparison.Ordinal) < 0)
                        {
                            string reqFull = Path.GetFullPath(req);
                            string pathMatch = list.FirstOrDefault(c =>
                            {
                                try { return string.Equals(Path.GetFullPath(c ?? ""), reqFull, StringComparison.OrdinalIgnoreCase); }
                                catch { return false; }
                            });
                            if (!string.IsNullOrWhiteSpace(pathMatch))
                            {
                                return pathMatch;
                            }
                        }
                    }
                    catch
                    {
                    }

                    return "";
                }

                private static List<string> GetAvailableDtcFiles()
                {
                    List<string> files = new List<string>();

                    foreach (string dtcDir in GetSavedGamesDtcFolders())
                    {
                        try
                        {
                            if (!Directory.Exists(dtcDir))
                            {
                                continue;
                            }

                            foreach (string candidate in Directory.EnumerateFiles(dtcDir, "*.*", SearchOption.AllDirectories))
                            {
                                if (!IsDtcExtension(candidate))
                                {
                                    continue;
                                }

                                if (!IsPathUnderDirectory(candidate, dtcDir))
                                {
                                    continue;
                                }

                                if (!TryReadValidatedFlightPlan(candidate, out _, out _))
                                {
                                    continue;
                                }

                                files.Add(Path.GetFullPath(candidate));
                                if (files.Count >= 250)
                                {
                                    break;
                                }
                            }
                        }
                        catch
                        {
                        }

                        if (files.Count >= 250)
                        {
                            break;
                        }
                    }

                    foreach (string missionsDir in GetSavedGamesMissionFolders())
                    {
                        try
                        {
                            if (!Directory.Exists(missionsDir))
                            {
                                continue;
                            }

                            foreach (string routeCandidate in Directory.EnumerateFiles(missionsDir, "*.rte", SearchOption.AllDirectories))
                            {
                                if (!IsPathUnderDirectory(routeCandidate, missionsDir))
                                {
                                    continue;
                                }

                                if (!TryReadValidatedFlightPlan(routeCandidate, out _, out _))
                                {
                                    continue;
                                }

                                files.Add(Path.GetFullPath(routeCandidate));
                                if (files.Count >= 250)
                                {
                                    break;
                                }
                            }
                        }
                        catch
                        {
                        }

                        if (files.Count >= 250)
                        {
                            break;
                        }
                    }

                    foreach (string routeToolFile in GetRouteToolPresetFiles())
                    {
                        try
                        {
                            if (string.IsNullOrWhiteSpace(routeToolFile) || !File.Exists(routeToolFile))
                            {
                                continue;
                            }

                            List<string> routeNames = ExtractRouteNamesFromLua(routeToolFile);
                            if (routeNames.Count == 0)
                            {
                                continue;
                            }

                            foreach (string routeName in routeNames)
                            {
                                string token = RouteSelectionPrefix + Uri.EscapeDataString(routeName) + "::" + Path.GetFullPath(routeToolFile);
                                files.Add(token);
                                if (files.Count >= 250)
                                {
                                    break;
                                }
                            }

                            if (files.Count >= 250)
                            {
                                break;
                            }
                        }
                        catch
                        {
                        }

                        if (files.Count >= 250)
                        {
                            break;
                        }
                    }

                    return files
                        .Distinct(StringComparer.OrdinalIgnoreCase)
                        .OrderByDescending(p =>
                        {
                            try
                            {
                                string routePath;
                                string routeName;
                                if (TryParseRouteSelectionToken(p, out routePath, out routeName))
                                {
                                    return File.GetLastWriteTimeUtc(routePath);
                                }

                                return File.GetLastWriteTimeUtc(p);
                            }
                            catch { return DateTime.MinValue; }
                        })
                        .ThenBy(p => p, StringComparer.OrdinalIgnoreCase)
                        .ToList();
                }

                private static List<string> GetSavedGamesDtcFolders()
                {
                    List<string> roots = new List<string>();

                    try
                    {
                        foreach (string savedGames in GetSavedGamesRoots())
                        {
                            if (!Directory.Exists(savedGames))
                            {
                                continue;
                            }

                            foreach (string dcsRoot in Directory.EnumerateDirectories(savedGames, "DCS*", SearchOption.TopDirectoryOnly))
                            {
                                try
                                {
                                    string name = Path.GetFileName(dcsRoot);
                                    if (string.IsNullOrWhiteSpace(name) || !name.StartsWith("DCS", StringComparison.OrdinalIgnoreCase))
                                    {
                                        continue;
                                    }

                                    roots.Add(Path.Combine(dcsRoot, "DTC"));
                                }
                                catch
                                {
                                }
                            }
                        }
                    }
                    catch
                    {
                    }

                    return roots
                        .Distinct(StringComparer.OrdinalIgnoreCase)
                        .ToList();
                }

                private static List<string> GetRouteToolPresetFiles()
                {
                    List<string> files = new List<string>();

                    try
                    {
                        foreach (string savedGames in GetSavedGamesRoots())
                        {
                            if (!Directory.Exists(savedGames))
                            {
                                continue;
                            }

                            foreach (string dcsRoot in Directory.EnumerateDirectories(savedGames, "DCS*", SearchOption.TopDirectoryOnly))
                            {
                                try
                                {
                                    string name = Path.GetFileName(dcsRoot);
                                    if (string.IsNullOrWhiteSpace(name) || !name.StartsWith("DCS", StringComparison.OrdinalIgnoreCase))
                                    {
                                        continue;
                                    }

                                    string routeDir = Path.Combine(dcsRoot, "Config", "RouteToolPresets");
                                    if (!Directory.Exists(routeDir))
                                    {
                                        continue;
                                    }

                                    string activeTheater = (GetCurrentTheatre() ?? "").Trim();

                                    if (!string.IsNullOrWhiteSpace(activeTheater))
                                    {
                                        string activeFile = Path.Combine(routeDir, activeTheater + ".lua");
                                        if (File.Exists(activeFile))
                                        {
                                            files.Add(Path.GetFullPath(activeFile));
                                            continue;
                                        }
                                    }

                                    foreach (string fallback in Directory.EnumerateFiles(routeDir, "*.lua", SearchOption.TopDirectoryOnly))
                                    {
                                        files.Add(Path.GetFullPath(fallback));
                                    }
                                }
                                catch
                                {
                                }
                            }
                        }
                    }
                    catch
                    {
                    }

                    return files
                        .Distinct(StringComparer.OrdinalIgnoreCase)
                        .OrderBy(p => p, StringComparer.OrdinalIgnoreCase)
                        .ToList();
                }

                private static List<string> GetSavedGamesMissionFolders()
                {
                    List<string> roots = new List<string>();

                    try
                    {
                        foreach (string savedGames in GetSavedGamesRoots())
                        {
                            if (!Directory.Exists(savedGames))
                            {
                                continue;
                            }

                            foreach (string dcsRoot in Directory.EnumerateDirectories(savedGames, "DCS*", SearchOption.TopDirectoryOnly))
                            {
                                try
                                {
                                    string name = Path.GetFileName(dcsRoot);
                                    if (string.IsNullOrWhiteSpace(name) || !name.StartsWith("DCS", StringComparison.OrdinalIgnoreCase))
                                    {
                                        continue;
                                    }

                                    roots.Add(Path.Combine(dcsRoot, "Missions"));
                                }
                                catch
                                {
                                }
                            }
                        }
                    }
                    catch
                    {
                    }

                    return roots
                        .Distinct(StringComparer.OrdinalIgnoreCase)
                        .ToList();
                }

                private static List<string> GetSavedGamesRoots()
                {
                    List<string> roots = new List<string>();

                    try
                    {
                        string knownFolderPath = GetKnownFolderPath(SavedGamesFolderId);
                        if (!string.IsNullOrWhiteSpace(knownFolderPath))
                        {
                            roots.Add(Path.GetFullPath(knownFolderPath));
                        }
                    }
                    catch
                    {
                    }

                    try
                    {
                        string userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                        if (!string.IsNullOrWhiteSpace(userProfile))
                        {
                            roots.Add(Path.GetFullPath(Path.Combine(userProfile, "Saved Games")));
                        }
                    }
                    catch
                    {
                    }

                    return roots
                        .Where(p => !string.IsNullOrWhiteSpace(p))
                        .Distinct(StringComparer.OrdinalIgnoreCase)
                        .ToList();
                }

                private static string GetKnownFolderPath(Guid folderId)
                {
                    IntPtr outPath = IntPtr.Zero;

                    try
                    {
                        int hr = SHGetKnownFolderPath(folderId, 0, IntPtr.Zero, out outPath);
                        if (hr != 0 || outPath == IntPtr.Zero)
                        {
                            return "";
                        }

                        return Marshal.PtrToStringUni(outPath) ?? "";
                    }
                    catch
                    {
                        return "";
                    }
                    finally
                    {
                        if (outPath != IntPtr.Zero)
                        {
                            Marshal.FreeCoTaskMem(outPath);
                        }
                    }
                }

                private static bool IsDtcExtension(string path)
                {
                    try
                    {
                        string ext = Path.GetExtension(path);
                        return DtcFileExtensions.Any(x => string.Equals(x, ext, StringComparison.OrdinalIgnoreCase));
                    }
                    catch
                    {
                        return false;
                    }
                }

                private static bool IsPathUnderDirectory(string filePath, string rootDirectory)
                {
                    try
                    {
                        string fullFile = Path.GetFullPath(filePath ?? "");
                        string fullRoot = Path.GetFullPath(rootDirectory ?? "").TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                            + Path.DirectorySeparatorChar;

                        return fullFile.StartsWith(fullRoot, StringComparison.OrdinalIgnoreCase);
                    }
                    catch
                    {
                        return false;
                    }
                }

                private static bool TryReadValidatedFlightPlan(string filePath, out string json, out string sourceType)
                {
                    json = "";
                    sourceType = "";

                    try
                    {
                        string routeSelectionPath;
                        string routeSelectionName;
                        if (TryParseRouteSelectionToken(filePath, out routeSelectionPath, out routeSelectionName))
                        {
                            return TryReadRouteSelection(routeSelectionPath, routeSelectionName, out json, out sourceType);
                        }

                        if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
                        {
                            return false;
                        }

                        string raw = File.ReadAllText(filePath);
                        if (string.IsNullOrWhiteSpace(raw))
                        {
                            return false;
                        }

                        string ext = Path.GetExtension(filePath ?? "");
                        if (string.Equals(ext, ".rte", StringComparison.OrdinalIgnoreCase)
                            || string.Equals(ext, ".lua", StringComparison.OrdinalIgnoreCase))
                        {
                            if (!TryConvertRouteToolLuaToJson(raw, out string rteJson))
                            {
                                return false;
                            }

                            JObject rteParsed = JObject.Parse(rteJson);
                            json = rteParsed.ToString(Formatting.None);
                            sourceType = "RTE";
                            return true;
                        }

                        JObject parsed = JObject.Parse(raw);
                        if (parsed == null)
                        {
                            return false;
                        }

                        JToken dataToken;
                        if (parsed.TryGetValue("data", StringComparison.OrdinalIgnoreCase, out dataToken))
                        {
                            if (dataToken == null || dataToken.Type != JTokenType.Object)
                            {
                                return false;
                            }
                        }

                        json = parsed.ToString(Formatting.None);
                        sourceType = "DTC";
                        return true;
                    }
                    catch
                    {
                        return false;
                    }
                }

                private static bool TryReadRouteSelection(string luaFilePath, string routeName, out string json, out string sourceType)
                {
                    json = "";
                    sourceType = "";

                    try
                    {
                        if (string.IsNullOrWhiteSpace(luaFilePath) || !File.Exists(luaFilePath))
                        {
                            return false;
                        }

                        string raw = File.ReadAllText(luaFilePath);
                        if (!TryConvertRouteToolLuaToJson(raw, out string rteJson))
                        {
                            return false;
                        }

                        JObject parsed = JObject.Parse(rteJson);
                        JObject data = parsed["data"] as JObject;
                        if (data == null)
                        {
                            return false;
                        }

                        JToken selectedRoute;
                        if (!data.TryGetValue(routeName ?? "", StringComparison.OrdinalIgnoreCase, out selectedRoute))
                        {
                            return false;
                        }

                        JObject wrapped = new JObject();
                        JObject routeContainer = new JObject();
                        routeContainer[routeName] = selectedRoute;
                        wrapped["data"] = routeContainer;

                        json = wrapped.ToString(Formatting.None);
                        sourceType = "RTE";
                        return true;
                    }
                    catch
                    {
                        return false;
                    }
                }

                private static bool TryParseRouteSelectionToken(string token, out string luaFilePath, out string routeName)
                {
                    luaFilePath = "";
                    routeName = "";

                    try
                    {
                        string text = token ?? "";
                        if (!text.StartsWith(RouteSelectionPrefix, StringComparison.Ordinal))
                        {
                            return false;
                        }

                        int sep = text.IndexOf("::", RouteSelectionPrefix.Length, StringComparison.Ordinal);
                        if (sep < 0)
                        {
                            return false;
                        }

                        string encodedRoute = text.Substring(RouteSelectionPrefix.Length, sep - RouteSelectionPrefix.Length);
                        routeName = Uri.UnescapeDataString(encodedRoute ?? "");
                        luaFilePath = text.Substring(sep + 2);

                        return !string.IsNullOrWhiteSpace(routeName) && !string.IsNullOrWhiteSpace(luaFilePath);
                    }
                    catch
                    {
                        return false;
                    }
                }

                private static List<string> ExtractRouteNamesFromLua(string luaFilePath)
                {
                    List<string> routes = new List<string>();

                    try
                    {
                        if (string.IsNullOrWhiteSpace(luaFilePath) || !File.Exists(luaFilePath))
                        {
                            return routes;
                        }

                        string raw = File.ReadAllText(luaFilePath);
                        if (!TryConvertRouteToolLuaToJson(raw, out string rteJson))
                        {
                            return routes;
                        }

                        JObject parsed = JObject.Parse(rteJson);
                        JObject data = parsed["data"] as JObject;
                        if (data == null)
                        {
                            return routes;
                        }

                        routes = data.Properties()
                            .Select(p => p.Name)
                            .Where(n => !string.IsNullOrWhiteSpace(n))
                            .Distinct(StringComparer.OrdinalIgnoreCase)
                            .OrderBy(n => n, StringComparer.OrdinalIgnoreCase)
                            .ToList();
                    }
                    catch
                    {
                    }

                    return routes;
                }

                private static bool TryConvertRouteToolLuaToJson(string luaText, out string json)
                {
                    json = "";

                    try
                    {
                        if (string.IsNullOrWhiteSpace(luaText))
                        {
                            return false;
                        }

                        string s = luaText;
                        s = Regex.Replace(s, @"--.*?$", "", RegexOptions.Multiline);
                        s = Regex.Replace(s, @"\bend of\b[\s\S]*$", "", RegexOptions.IgnoreCase);
                        s = Regex.Replace(s, @"\bpresets\s*=", "", RegexOptions.IgnoreCase);
                        s = s.Replace("\r", " ").Replace("\n", " ");
                        s = Regex.Replace(s, @"\s+", " ");

                        s = Regex.Replace(s, @"\[(\d+)\]\s*=", "\"$1\":");
                        s = Regex.Replace(s, @"\[\s*""((?:\\.|[^""\\])*)""\s*\]\s*=", "\"$1\":");
                        s = Regex.Replace(s, @"\b([A-Za-z_][A-Za-z0-9_]*)\s*=", "\"$1\":");

                        s = Regex.Replace(s, @",\s*([}\]])", "$1");
                        s = s.Trim();

                        if (!s.StartsWith("{", StringComparison.Ordinal))
                        {
                            return false;
                        }

                        if (TryParseRouteToolJsonCandidate(s, out json))
                        {
                            return true;
                        }

                        string singleQuotedNormalized = NormalizeLuaSingleQuotedStrings(s);
                        if (!string.Equals(singleQuotedNormalized, s, StringComparison.Ordinal)
                            && TryParseRouteToolJsonCandidate(singleQuotedNormalized, out json))
                        {
                            return true;
                        }

                        return false;
                    }
                    catch
                    {
                        return false;
                    }
                }

                private static bool TryParseRouteToolJsonCandidate(string candidate, out string json)
                {
                    json = "";

                    try
                    {
                        JToken parsed = JToken.Parse(candidate);
                        JObject wrapped = new JObject
                        {
                            ["data"] = parsed
                        };

                        json = wrapped.ToString(Formatting.None);
                        return true;
                    }
                    catch
                    {
                        return false;
                    }
                }

                private static string NormalizeLuaSingleQuotedStrings(string text)
                {
                    if (string.IsNullOrEmpty(text)) return text;

                    StringBuilder sb = new StringBuilder(text.Length + 16);
                    bool inDouble = false;
                    bool inSingle = false;
                    bool escaped = false;

                    for (int i = 0; i < text.Length; i++)
                    {
                        char ch = text[i];

                        if (inSingle)
                        {
                            if (escaped)
                            {
                                if (ch == '"' || ch == '\\')
                                {
                                    sb.Append('\\');
                                }
                                sb.Append(ch);
                                escaped = false;
                                continue;
                            }

                            if (ch == '\\')
                            {
                                escaped = true;
                                continue;
                            }

                            if (ch == '\'')
                            {
                                sb.Append('"');
                                inSingle = false;
                                continue;
                            }

                            if (ch == '"')
                            {
                                sb.Append("\\\"");
                            }
                            else
                            {
                                sb.Append(ch);
                            }

                            continue;
                        }

                        if (inDouble)
                        {
                            sb.Append(ch);

                            if (escaped)
                            {
                                escaped = false;
                                continue;
                            }

                            if (ch == '\\')
                            {
                                escaped = true;
                            }
                            else if (ch == '"')
                            {
                                inDouble = false;
                            }

                            continue;
                        }

                        if (ch == '\'')
                        {
                            sb.Append('"');
                            inSingle = true;
                            escaped = false;
                            continue;
                        }

                        if (ch == '"')
                        {
                            sb.Append(ch);
                            inDouble = true;
                            escaped = false;
                            continue;
                        }

                        sb.Append(ch);
                    }

                    if (inSingle || escaped)
                    {
                        return text;
                    }

                    return sb.ToString();
                }

                private static OpenKneeboardServerSnapshot BuildServerSnapshot()
                {
                    OpenKneeboardServerSnapshot server = new OpenKneeboardServerSnapshot();
                    OpenKneeboardServerSnapshot priorServer = snapshot == null ? null : snapshot.Server;

                    try
                    {
                        OpenKneeboardBridgeRuntimeDataSnapshot runtimeData = GetRuntimeDataSnapshot();
                        server.MetarMetric = runtimeData.CurrentModuleIsMetric;

                        // MP slot/cockpit transitions can temporarily desync currentmodule/currentstate IDs.
                        // Treat either runtime module identity source as sufficient while the core flag is true.
                        server.ModuleConnected = IsModuleConnectedBroad(runtimeData);

                        // Keep module-connected state stable across brief identity dropouts
                        // (e.g., tab/category transitions) so runtime COMMS/marker panels do not flicker blank.
                        if (!server.ModuleConnected
                            && runtimeData.ModuleConnected
                            && priorServer != null
                            && priorServer.ModuleConnected)
                        {
                            server.ModuleConnected = true;
                        }

                        // Some transitions briefly pulse State.moduleConnected=false while mission/runtime
                        // data is still valid. Hold connected state for a short grace window to prevent
                        // COMMS and MAP MARKERS from clearing then refilling on each tab switch.
                        if (!server.ModuleConnected
                            && priorServer != null
                            && priorServer.ModuleConnected
                            && IsWithinRuntimeDisconnectGracePeriod())
                        {
                            server.ModuleConnected = true;
                        }

                        if (server.ModuleConnected)
                        {
                            MarkRuntimeConnectedHeartbeat();
                        }

                        if (runtimeData.HasCurrentState)
                        {
                            server.Theater = runtimeData.CurrentStateTheatre;
                            server.DcsLocation = !string.IsNullOrWhiteSpace(runtimeData.CurrentStateDcsVersion)
                                ? runtimeData.CurrentStateDcsVersion
                                : (!string.IsNullOrWhiteSpace(runtimeData.CurrentStateClientVersion)
                                    ? runtimeData.CurrentStateClientVersion
                                    : runtimeData.CurrentStateRoot);
                            server.Aircraft = runtimeData.CurrentStateAircraft;
                            server.PlayerUsername = runtimeData.CurrentStatePlayerUsername;
                            server.PlayerCallsign = runtimeData.CurrentStatePlayerCallsign;
                            server.PlayerCoalition = runtimeData.CurrentStatePlayerCoalition;
                            server.MissionTitle = runtimeData.CurrentStateMissionTitle;
                            server.MissionBriefing = runtimeData.CurrentStateMissionBriefing;
                            server.MissionDetails = runtimeData.CurrentStateMissionDetails;
                            server.MissionTimeSeconds = GetMissionTimeSeconds(runtimeData);
                            server.MissionYear = runtimeData.CurrentStateMissionYear;
                            server.MissionMonth = runtimeData.CurrentStateMissionMonth;
                            server.MissionDay = runtimeData.CurrentStateMissionDay;
                            server.HasPlayerPosition = runtimeData.HasCurrentStateBpos;
                            server.PlayerPosX = runtimeData.HasCurrentStateBpos ? runtimeData.CurrentStatePosX : 0;
                            server.PlayerPosY = runtimeData.HasCurrentStateBpos ? runtimeData.CurrentStatePosZ : 0;
                            server.PlayerAltFeet = runtimeData.HasCurrentStateBpos ? (runtimeData.CurrentStatePosY * 3.28084) : 0;
                            server.Multiplayer = runtimeData.CurrentStateMultiplayer;
                            server.DebugMode = IsDebugModeEnabled();
                            server.Payload = runtimeData.CurrentStatePayload;
                            string runtimeRadioMissionIdentity = BuildRuntimeRadioMissionIdentity(runtimeData);
                            if (!string.IsNullOrWhiteSpace(runtimeRadioMissionIdentity)
                                && !string.Equals(lastRuntimeRadioMissionIdentity, runtimeRadioMissionIdentity, StringComparison.Ordinal))
                            {
                                lastRuntimeRadioMissionIdentity = runtimeRadioMissionIdentity;
                                lastRuntimeRadioSnapshot = new List<Servers.Server.RadioDevice>();
                            }

                            List<Servers.Server.RadioDevice> runtimeRadios = runtimeData.CurrentStateRadios == null
                                ? new List<Servers.Server.RadioDevice>()
                                : new List<Servers.Server.RadioDevice>(runtimeData.CurrentStateRadios);

                            if (runtimeRadios.Count > 0)
                            {
                                lastRuntimeRadioSnapshot = new List<Servers.Server.RadioDevice>(runtimeRadios);
                            }

                            // Keep comm rows stable across transient runtime frames where radios can arrive empty.
                            if (runtimeRadios.Count > 0)
                            {
                                server.Radios = runtimeRadios;
                            }
                            else if (server.ModuleConnected
                                && lastRuntimeRadioSnapshot != null
                                && lastRuntimeRadioSnapshot.Count > 0)
                            {
                                server.Radios = new List<Servers.Server.RadioDevice>(lastRuntimeRadioSnapshot);
                            }
                            else if (server.ModuleConnected
                                && priorServer != null
                                && priorServer.ModuleConnected
                                && priorServer.Radios != null
                                && priorServer.Radios.Count > 0)
                            {
                                server.Radios = new List<Servers.Server.RadioDevice>(priorServer.Radios);
                            }
                            else
                            {
                                server.Radios = runtimeRadios;
                            }
                            server.AtcMetars = runtimeData.CurrentStateAtcMetars == null
                                ? new Dictionary<string, string>()
                                : new Dictionary<string, string>(runtimeData.CurrentStateAtcMetars);
                            server.AtcIcaoTypes = runtimeData.CurrentStateAtcIcaoTypes == null
                                ? new Dictionary<string, string>()
                                : new Dictionary<string, string>(runtimeData.CurrentStateAtcIcaoTypes);
                            server.Diagnostics = runtimeData.CurrentStateDiagnostics;
                            server.FlightMembers = BuildFlightMemberSnapshot(runtimeData);
                            server.FriendlyAssets = BuildFriendlyAssetsSnapshot(runtimeData);
                            bool markerSnapshotAuthoritativeEmpty;
                            server.MapMarkers = BuildMapMarkerSnapshot(runtimeData, out markerSnapshotAuthoritativeEmpty);
                            server.MapMarkersAuthoritativeEmpty = markerSnapshotAuthoritativeEmpty;
                            server.MissionDrawings = runtimeData.CurrentStateMissionDrawings;
                        }

                        if (server.ModuleConnected
                            && !runtimeData.HasCurrentState
                            && priorServer != null)
                        {
                            // Preserve last-known runtime sections while currentstate is briefly unavailable.
                            // This avoids a one-frame empty payload during tab/category transitions.
                            OpenKneeboardServerSnapshot held = priorServer.Clone();
                            held.ModuleConnected = true;
                            server = held;
                        }

                        if (!server.ModuleConnected)
                        {
                            server.Aircraft = "";
                            server.MetarMetric = false;
                            server.PlayerPosX = 0;
                            server.PlayerPosY = 0;
                            server.PlayerAltFeet = 0;
                            server.PlayerCoalition = "";
                            server.Payload = null;
                            server.Radios = new List<Servers.Server.RadioDevice>();
                            server.AtcMetars = new Dictionary<string, string>();
                            server.AtcIcaoTypes = new Dictionary<string, string>();
                            server.Diagnostics = null;
                            server.FlightMembers = new List<OpenKneeboardFlightMember>();
                            server.FriendlyAssets = new List<OpenKneeboardFriendlyAsset>();
                            server.MapMarkers = new List<OpenKneeboardMapMarker>();
                            server.MapMarkersAuthoritativeEmpty = true;
                            lastRuntimeRadioMissionIdentity = "";
                            lastRuntimeRadioSnapshot = new List<Servers.Server.RadioDevice>();
                        }
                    }
                    catch
                    {
                    }

                    return server;
                }

                private static List<OpenKneeboardFlightMember> BuildFlightMemberSnapshot(OpenKneeboardBridgeRuntimeDataSnapshot runtimeData)
                {
                    List<OpenKneeboardFlightMember> members = new List<OpenKneeboardFlightMember>();

                    try
                    {
                        if (runtimeData == null || !runtimeData.HasCurrentState)
                        {
                            return members;
                        }

                        string playerCallsign = string.IsNullOrWhiteSpace(runtimeData.CurrentStatePlayerCallsign) ? "" : runtimeData.CurrentStatePlayerCallsign.Trim();
                        string playerName = string.IsNullOrWhiteSpace(runtimeData.CurrentStatePlayerUsername) ? "" : runtimeData.CurrentStatePlayerUsername.Trim();
                        int playerJet = ParseJetPositionFromCallsign(playerCallsign);

                        if (!string.IsNullOrWhiteSpace(playerCallsign) || !string.IsNullOrWhiteSpace(playerName))
                        {
                            members.Add(new OpenKneeboardFlightMember
                            {
                                Callsign = playerCallsign,
                                Pilot = playerName,
                                Jet = playerJet > 0 ? playerJet : 1,
                            });
                        }

                        List<Servers.Server.DcsUnit> flightUnits = null;
                        if (runtimeData.CurrentStateAvailableRecipients != null)
                        {
                            runtimeData.CurrentStateAvailableRecipients.TryGetValue("Flight", out flightUnits);
                        }

                        if (flightUnits != null)
                        {
                            foreach (Servers.Server.DcsUnit unit in flightUnits
                                .Where(u => u != null)
                                .OrderBy(u => u.range)
                                .ThenBy(u => u.callsign, StringComparer.OrdinalIgnoreCase))
                            {
                                string callsign = string.IsNullOrWhiteSpace(unit.callsign)
                                    ? (unit.fullname ?? "")
                                    : unit.callsign.Trim();

                                string pilot = "";
                                if (unit.ishuman)
                                {
                                    pilot = string.IsNullOrWhiteSpace(unit.playerid) ? "" : unit.playerid.Trim();
                                }

                                int jet = ParseJetPositionFromCallsign(callsign);
                                UpsertFlightMember(members, callsign, pilot, jet);
                            }
                        }

                        FillMissingFlightJets(members);

                        members = members
                            .Where(m => !string.IsNullOrWhiteSpace(m.Callsign) || !string.IsNullOrWhiteSpace(m.Pilot))
                            .OrderBy(m => m.Jet <= 0 ? 99 : m.Jet)
                            .ThenBy(m => m.Callsign, StringComparer.OrdinalIgnoreCase)
                            .Take(8)
                            .ToList();
                    }
                    catch
                    {
                    }

                    return members;
                }

                private static void UpsertFlightMember(List<OpenKneeboardFlightMember> members, string callsign, string pilot, int jet)
                {
                    if (members == null)
                    {
                        return;
                    }

                    string safeCallsign = string.IsNullOrWhiteSpace(callsign) ? "" : callsign.Trim();
                    string safePilot = string.IsNullOrWhiteSpace(pilot) ? "" : pilot.Trim();
                    if (string.IsNullOrWhiteSpace(safeCallsign) && string.IsNullOrWhiteSpace(safePilot))
                    {
                        return;
                    }

                    OpenKneeboardFlightMember existing = null;
                    if (!string.IsNullOrWhiteSpace(safeCallsign))
                    {
                        existing = members.FirstOrDefault(m => string.Equals(m.Callsign, safeCallsign, StringComparison.OrdinalIgnoreCase));
                    }

                    if (existing == null)
                    {
                        existing = new OpenKneeboardFlightMember
                        {
                            Callsign = safeCallsign,
                            Pilot = safePilot,
                            Jet = jet > 0 ? jet : 0,
                        };
                        members.Add(existing);
                        return;
                    }

                    if (string.IsNullOrWhiteSpace(existing.Pilot) && !string.IsNullOrWhiteSpace(safePilot))
                    {
                        existing.Pilot = safePilot;
                    }

                    if (string.IsNullOrWhiteSpace(existing.Callsign) && !string.IsNullOrWhiteSpace(safeCallsign))
                    {
                        existing.Callsign = safeCallsign;
                    }

                    if ((existing.Jet <= 0) && jet > 0)
                    {
                        existing.Jet = jet;
                    }
                }

                private static int ParseJetPositionFromCallsign(string callsign)
                {
                    try
                    {
                        string text = (callsign ?? "").Trim();
                        if (text.Length == 0)
                        {
                            return 0;
                        }

                        Match pair = Regex.Match(text, @"(\d{2})\s*$");
                        if (pair.Success)
                        {
                            string value = pair.Groups[1].Value;
                            if (value.Length >= 2)
                            {
                                int jet;
                                if (int.TryParse(value.Substring(value.Length - 1, 1), out jet) && jet > 0 && jet <= 9)
                                {
                                    return jet;
                                }
                            }
                        }

                        Match single = Regex.Match(text, @"(\d)\s*$");
                        if (single.Success)
                        {
                            int jet;
                            if (int.TryParse(single.Groups[1].Value, out jet) && jet > 0 && jet <= 9)
                            {
                                return jet;
                            }
                        }
                    }
                    catch
                    {
                    }

                    return 0;
                }

                private static void FillMissingFlightJets(List<OpenKneeboardFlightMember> members)
                {
                    if (members == null || members.Count == 0)
                    {
                        return;
                    }

                    HashSet<int> used = new HashSet<int>();
                    foreach (OpenKneeboardFlightMember member in members)
                    {
                        if (member != null && member.Jet > 0)
                        {
                            used.Add(member.Jet);
                        }
                    }

                    int fallback = 1;
                    foreach (OpenKneeboardFlightMember member in members)
                    {
                        if (member == null || member.Jet > 0)
                        {
                            continue;
                        }

                        while (used.Contains(fallback))
                        {
                            fallback++;
                        }

                        member.Jet = fallback;
                        used.Add(fallback);
                    }
                }

                private static bool IsLikelyAwacsUnit(Servers.Server.DcsUnit unit)
                {
                    if (unit == null)
                    {
                        return false;
                    }

                    string callsign = (unit.callsign ?? "").Trim();
                    bool isKnownAwacsCallsign = callsign.IndexOf("Darkstar", StringComparison.OrdinalIgnoreCase) >= 0
                        || callsign.IndexOf("Focus", StringComparison.OrdinalIgnoreCase) >= 0
                        || callsign.IndexOf("Magic", StringComparison.OrdinalIgnoreCase) >= 0
                        || callsign.IndexOf("Overlord", StringComparison.OrdinalIgnoreCase) >= 0
                        || callsign.IndexOf("Wizard", StringComparison.OrdinalIgnoreCase) >= 0;

                    string typeSource = ((unit.typename ?? "") + " " + (unit.fullname ?? "")).ToUpperInvariant();
                    bool isAwacsType = typeSource.Contains("HAWKEYE")
                        || typeSource.Contains("SENTRY")
                        || typeSource.Contains("WEDGETAIL")
                        || Regex.IsMatch(typeSource, @"(^|[^A-Z0-9])E[-\s]?2[A-Z]?([^A-Z0-9]|$)")
                        || Regex.IsMatch(typeSource, @"(^|[^A-Z0-9])E[-\s]?3[A-Z]?([^A-Z0-9]|$)")
                        || Regex.IsMatch(typeSource, @"(^|[^A-Z0-9])E[-\s]?7[A-Z]?([^A-Z0-9]|$)")
                        || Regex.IsMatch(typeSource, @"(^|[^A-Z0-9])A[-\s]?50([^A-Z0-9]|$)")
                        || Regex.IsMatch(typeSource, @"(^|[^A-Z0-9])KJ[-\s]?2000([^A-Z0-9]|$)")
                        || Regex.IsMatch(typeSource, @"(^|[^A-Z0-9])KJ[-\s]?500([^A-Z0-9]|$)");

                    return isKnownAwacsCallsign || isAwacsType;
                }

                private static string ResolveAtcIcaoType(Dictionary<string, string> atcIcaoTypes, string callsign, string atcName)
                {
                    try
                    {
                        if (atcIcaoTypes == null)
                        {
                            return string.Empty;
                        }

                        string keyCallsign = NormalizeAtcLookupKey(callsign);
                        string keyName = NormalizeAtcLookupKey(atcName);

                        string type;
                        if (!string.IsNullOrWhiteSpace(keyCallsign)
                            && atcIcaoTypes.TryGetValue(keyCallsign, out type))
                        {
                            return NormalizeAtcIcaoTypeValue(type);
                        }

                        if (!string.IsNullOrWhiteSpace(keyName)
                            && atcIcaoTypes.TryGetValue(keyName, out type))
                        {
                            return NormalizeAtcIcaoTypeValue(type);
                        }

                        foreach (KeyValuePair<string, string> pair in atcIcaoTypes)
                        {
                            string normalizedKey = NormalizeAtcLookupKey(pair.Key);
                            if (!string.IsNullOrWhiteSpace(keyCallsign)
                                && string.Equals(normalizedKey, keyCallsign, StringComparison.Ordinal))
                            {
                                return NormalizeAtcIcaoTypeValue(pair.Value);
                            }

                            if (!string.IsNullOrWhiteSpace(keyName)
                                && string.Equals(normalizedKey, keyName, StringComparison.Ordinal))
                            {
                                return NormalizeAtcIcaoTypeValue(pair.Value);
                            }
                        }
                    }
                    catch
                    {
                    }

                    return string.Empty;
                }

                private static string NormalizeAtcLookupKey(string value)
                {
                    string s = (value ?? string.Empty).Trim().ToUpperInvariant();
                    if (string.IsNullOrWhiteSpace(s))
                    {
                        return string.Empty;
                    }

                    s = Regex.Replace(s, @"[_\-/\.,\(\)]", " ");
                    s = Regex.Replace(s, @"\s+", " ").Trim();
                    return s;
                }

                private static string NormalizeAtcIcaoTypeValue(string value)
                {
                    string t = (value ?? string.Empty).Trim().ToUpperInvariant();
                    return (t == "MIL" || t == "CIV" || t == "JOINT") ? t : string.Empty;
                }

                private static string BuildMapMarkerMissionIdentity(OpenKneeboardBridgeRuntimeDataSnapshot runtimeData)
                {
                    try
                    {
                        if (runtimeData == null || !runtimeData.HasCurrentState)
                        {
                            return "";
                        }

                        string title = (runtimeData.CurrentStateMissionTitle ?? string.Empty).Trim();
                        string root = (runtimeData.CurrentStateRoot ?? string.Empty).Trim();
                        string theatre = (runtimeData.CurrentStateTheatre ?? string.Empty).Trim();
                        return string.Join("|", new[] { title, root, theatre });
                    }
                    catch
                    {
                        return "";
                    }
                }

                private static List<OpenKneeboardMapMarker> CloneMapMarkers(List<OpenKneeboardMapMarker> source)
                {
                    if (source == null || source.Count == 0)
                    {
                        return new List<OpenKneeboardMapMarker>();
                    }

                    List<OpenKneeboardMapMarker> copy = new List<OpenKneeboardMapMarker>(source.Count);
                    foreach (OpenKneeboardMapMarker marker in source)
                    {
                        if (marker == null)
                        {
                            continue;
                        }

                        copy.Add(new OpenKneeboardMapMarker
                        {
                            Id = marker.Id,
                            Text = marker.Text ?? string.Empty,
                            Author = marker.Author ?? string.Empty,
                            Coalition = marker.Coalition,
                            X = marker.X,
                            Y = marker.Y,
                            Z = marker.Z,
                        });
                    }

                    return copy;
                }

                private static List<OpenKneeboardMapMarker> BuildMapMarkerSnapshot(OpenKneeboardBridgeRuntimeDataSnapshot runtimeData, out bool authoritativeEmpty)
                {
                    authoritativeEmpty = false;
                    List<OpenKneeboardMapMarker> markers = new List<OpenKneeboardMapMarker>();
                    string missionIdentity = BuildMapMarkerMissionIdentity(runtimeData);

                    try
                    {
                        // Ignore transient empty identity frames; only reset marker cache on explicit mission identity changes.
                        if (!string.IsNullOrWhiteSpace(missionIdentity)
                            && !string.Equals(lastMapMarkerMissionIdentity, missionIdentity, StringComparison.Ordinal))
                        {
                            lastMapMarkerMissionIdentity = missionIdentity;
                            lastMapMarkerSnapshot = new List<OpenKneeboardMapMarker>();
                            consecutiveMapMarkerEmptyFrames = 0;
                        }

                        if (runtimeData == null || !runtimeData.HasCurrentState)
                        {
                            return CloneMapMarkers(lastMapMarkerSnapshot);
                        }

                        int markerCountHint = runtimeData.CurrentStateMarkerCount;
                        if (!runtimeData.CurrentStateHasMarkerDetails)
                        {
                            // Keep the last-known marker set when details are momentarily missing.
                            // This avoids blank/fill flicker when browsing away and back across tabs.
                            return CloneMapMarkers(lastMapMarkerSnapshot);
                        }

                        foreach (Servers.Server.MapMarkerState marker in runtimeData.CurrentStateMarkerDetails)
                        {
                            if (marker == null)
                            {
                                continue;
                            }

                            if (double.IsNaN(marker.x)
                                || double.IsInfinity(marker.x)
                                || double.IsNaN(marker.z)
                                || double.IsInfinity(marker.z))
                            {
                                continue;
                            }

                            markers.Add(new OpenKneeboardMapMarker
                            {
                                Id = marker.id,
                                Text = marker.text ?? string.Empty,
                                Author = marker.author ?? string.Empty,
                                Coalition = marker.coalition,
                                X = marker.x,
                                Y = marker.y,
                                Z = marker.z,
                            });

                            if (markers.Count >= 64)
                            {
                                break;
                            }
                        }

                        // If runtime still reports active markers but this frame has no marker details,
                        // hold the prior set to avoid UI flicker between update ticks.
                        if (markers.Count == 0 && markerCountHint > 0 && lastMapMarkerSnapshot.Count > 0)
                        {
                            consecutiveMapMarkerEmptyFrames = 0;
                            return CloneMapMarkers(lastMapMarkerSnapshot);
                        }

                        if (markers.Count == 0)
                        {
                            if (markerCountHint <= 0)
                            {
                                // Confirm empty marker state across a few frames,
                                // then clear stale cache so the last deleted marker does not stick.
                                consecutiveMapMarkerEmptyFrames = Math.Max(0, consecutiveMapMarkerEmptyFrames) + 1;
                                authoritativeEmpty = consecutiveMapMarkerEmptyFrames >= 3;
                                if (authoritativeEmpty)
                                {
                                    lastMapMarkerSnapshot = new List<OpenKneeboardMapMarker>();
                                    return new List<OpenKneeboardMapMarker>();
                                }
                            }
                            else
                            {
                                consecutiveMapMarkerEmptyFrames = 0;
                            }

                            if (lastMapMarkerSnapshot.Count > 0)
                            {
                                // Keep marker snapshot stable during transient empty frames.
                                return CloneMapMarkers(lastMapMarkerSnapshot);
                            }
                        }
                        else
                        {
                            consecutiveMapMarkerEmptyFrames = 0;
                        }

                        lastMapMarkerSnapshot = CloneMapMarkers(markers);
                        return markers;
                    }
                    catch
                    {
                    }

                    return CloneMapMarkers(lastMapMarkerSnapshot);
                }

                private static List<OpenKneeboardFriendlyAsset> BuildFriendlyAssetsSnapshot(OpenKneeboardBridgeRuntimeDataSnapshot runtimeData)
                {
                    List<OpenKneeboardFriendlyAsset> assets = new List<OpenKneeboardFriendlyAsset>();
                    const int maxFriendlyAssets = 128;

                    try
                    {
                        if (runtimeData == null || !runtimeData.HasCurrentState || runtimeData.CurrentStateAvailableRecipients == null)
                        {
                            return assets;
                        }

                        string playerCoalition = (runtimeData.CurrentStatePlayerCoalition ?? string.Empty).Trim();
                        // Keep ATC early so large mission recipient sets do not crowd out airfields
                        // before SA-map/WX overlays are assembled.
                        string[] categories = new[] { "Player", "ATC", "Flight", "Tanker", "AWACS", "JTAC", "Allies" };
                        HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

                        if (runtimeData.HasCurrentStateBpos)
                        {
                            double playerNorth = runtimeData.CurrentStatePosX;
                            double playerEast = runtimeData.CurrentStatePosZ;
                            if (!double.IsNaN(playerNorth) && !double.IsInfinity(playerNorth) && !double.IsNaN(playerEast) && !double.IsInfinity(playerEast))
                            {
                                string playerCallsign = string.IsNullOrWhiteSpace(runtimeData.CurrentStatePlayerCallsign) ? "" : runtimeData.CurrentStatePlayerCallsign.Trim();
                                string playerName = string.IsNullOrWhiteSpace(runtimeData.CurrentStateAircraft) ? "" : runtimeData.CurrentStateAircraft.Trim();
                                string playerUsername = string.IsNullOrWhiteSpace(runtimeData.CurrentStatePlayerUsername) ? "" : runtimeData.CurrentStatePlayerUsername.Trim();

                                List<Servers.Server.DcsUnit> playerUnits;
                                if (runtimeData.CurrentStateAvailableRecipients != null
                                    && runtimeData.CurrentStateAvailableRecipients.TryGetValue("Player", out playerUnits)
                                    && playerUnits != null)
                                {
                                    Servers.Server.DcsUnit ownUnit = playerUnits.FirstOrDefault(u => u != null && u.pos != null)
                                        ?? playerUnits.FirstOrDefault();
                                    if (ownUnit != null)
                                    {
                                        if (string.IsNullOrWhiteSpace(playerCallsign) && !string.IsNullOrWhiteSpace(ownUnit.callsign))
                                        {
                                            playerCallsign = ownUnit.callsign.Trim();
                                        }

                                        if (string.IsNullOrWhiteSpace(playerName))
                                        {
                                            playerName = !string.IsNullOrWhiteSpace(ownUnit.fullname)
                                                ? ownUnit.fullname.Trim()
                                                : (!string.IsNullOrWhiteSpace(ownUnit.callsign) ? ownUnit.callsign.Trim() : playerName);
                                        }

                                        if (string.IsNullOrWhiteSpace(playerUsername) && ownUnit.ishuman && !string.IsNullOrWhiteSpace(ownUnit.playerid))
                                        {
                                            playerUsername = ownUnit.playerid.Trim();
                                        }
                                    }
                                }

                                string playerDisplay = runtimeData.CurrentStateMultiplayer
                                    ? (!string.IsNullOrWhiteSpace(playerUsername) ? playerUsername : playerCallsign)
                                    : (!string.IsNullOrWhiteSpace(playerCallsign) ? playerCallsign : playerUsername);

                                if (string.IsNullOrWhiteSpace(playerDisplay))
                                {
                                    playerDisplay = !string.IsNullOrWhiteSpace(playerName) ? playerName : "OWNSHIP";
                                }

                                string playerKey = string.Format("{0}|{1}|{2}|{3}", playerCallsign, playerName, Math.Round(playerNorth), Math.Round(playerEast));
                                seen.Add(playerKey);
                                assets.Add(new OpenKneeboardFriendlyAsset
                                {
                                    Callsign = playerDisplay,
                                    Name = playerName,
                                    Category = "PLAYER",
                                    TypeName = string.IsNullOrWhiteSpace(runtimeData.CurrentStateAircraft) ? "" : runtimeData.CurrentStateAircraft,
                                    Frequency = "",
                                    Tacan = "",
                                    MpClientCallsign = playerUsername,
                                    RawLine = string.Empty,
                                    X = playerNorth,
                                    Y = playerEast,
                                    AltFeet = runtimeData.CurrentStatePosY * 3.28084,
                                });
                            }
                        }

                        foreach (string category in categories)
                        {
                            List<Servers.Server.DcsUnit> units;
                            if (!runtimeData.CurrentStateAvailableRecipients.TryGetValue(category, out units) || units == null)
                            {
                                continue;
                            }

                            bool categoryIsAtc = category.Equals("ATC", StringComparison.OrdinalIgnoreCase);

                            foreach (Servers.Server.DcsUnit unit in units)
                            {
                                if (unit == null || unit.pos == null)
                                {
                                    continue;
                                }

                                if (!string.IsNullOrWhiteSpace(playerCoalition))
                                {
                                    string unitCoalition = (unit.coalition ?? string.Empty).Trim();
                                    if (!string.IsNullOrWhiteSpace(unitCoalition)
                                        && !categoryIsAtc
                                        && !playerCoalition.Equals(unitCoalition, StringComparison.OrdinalIgnoreCase))
                                    {
                                        continue;
                                    }
                                }

                                double x = unit.pos.x;
                                double y = unit.pos.z;
                                if (double.IsNaN(x) || double.IsInfinity(x) || double.IsNaN(y) || double.IsInfinity(y))
                                {
                                    continue;
                                }

                                string callsign = string.IsNullOrWhiteSpace(unit.callsign) ? unit.fullname : unit.callsign;
                                string name = string.IsNullOrWhiteSpace(unit.fullname) ? unit.callsign : unit.fullname;
                                string dedupeKey = string.Format("{0}|{1}|{2}|{3}", callsign ?? "", name ?? "", Math.Round(x), Math.Round(y));
                                if (seen.Contains(dedupeKey))
                                {
                                    continue;
                                }
                                seen.Add(dedupeKey);

                                string normalizedCategory = category.ToUpperInvariant();
                                if (normalizedCategory.Equals("AWACS", StringComparison.OrdinalIgnoreCase)
                                    && !IsLikelyAwacsUnit(unit))
                                {
                                    normalizedCategory = "FLIGHT";
                                }

                                assets.Add(new OpenKneeboardFriendlyAsset
                                {
                                    Callsign = callsign ?? "",
                                    Name = name ?? "",
                                    Category = normalizedCategory,
                                    TypeName = string.IsNullOrWhiteSpace(unit.typename) ? "" : unit.typename,
                                    Frequency = string.IsNullOrWhiteSpace(unit.freq) ? "" : unit.freq,
                                    IcaoType = ResolveAtcIcaoType(runtimeData.CurrentStateAtcIcaoTypes, callsign, name),
                                    AltFrequencies = unit.altfreq == null
                                        ? new List<string>()
                                        : unit.altfreq.Where(f => !string.IsNullOrWhiteSpace(f)).ToList(),
                                    Tacan = string.IsNullOrWhiteSpace(unit.tacan) ? "" : unit.tacan,
                                    MpClientCallsign = unit.ishuman && !string.IsNullOrWhiteSpace(unit.playerid) ? unit.playerid : "",
                                    RawLine = string.Empty,
                                    X = x,
                                    Y = y,
                                    AltFeet = unit.pos.y * 3.28084,
                                });

                                if (assets.Count >= maxFriendlyAssets)
                                {
                                    return assets;
                                }
                            }
                        }
                    }
                    catch
                    {
                    }

                    return assets;
                }
            }

            public class OpenKneeboardSnapshot
            {
                public string ActiveCategory { get; set; } = "LOG";
                public string ActiveCategoryUpdateMode { get; set; } = "auto";
                public string NotesBuffer { get; set; } = "";
                public string AiCrewPhase { get; set; } = "Unknown";
                public DateTime UpdatedUtc { get; set; } = DateTime.UtcNow;
                public OpenKneeboardServerSnapshot Server { get; set; } = new OpenKneeboardServerSnapshot();
                public OpenKneeboardStatusSnapshot Status { get; set; } = new OpenKneeboardStatusSnapshot();
                public List<string> AiCrewKeywords { get; set; } = new List<string>();
                public Dictionary<string, List<string>> AiCrewKeywordSections { get; set; } = new Dictionary<string, List<string>>();
                public List<string> RawServerMessages { get; set; } = new List<string>();
                public Dictionary<string, string> Logs { get; set; } = new Dictionary<string, string>();
                public Dictionary<string, List<string>> Units { get; set; } = new Dictionary<string, List<string>>();
                public Dictionary<string, List<string>> UnitDetails { get; set; } = new Dictionary<string, List<string>>();
                public Dictionary<string, Dictionary<string, List<string>>> AliasesChunk0 { get; set; } = new Dictionary<string, Dictionary<string, List<string>>>();
                public Dictionary<string, Dictionary<string, List<string>>> AliasesChunk1 { get; set; } = new Dictionary<string, Dictionary<string, List<string>>>();
                public OpenKneeboardNavigraphEfbState.OpenKneeboardEfbSnapshot Efb { get; set; } = new OpenKneeboardNavigraphEfbState.OpenKneeboardEfbSnapshot();
                public LsoHistory.LsoSnapshot Lso { get; set; } = new LsoHistory.LsoSnapshot();
                public List<string> DtcFiles { get; set; } = new List<string>();
                public string DtcSelectedFile { get; set; } = "";
                public string DtcJson { get; set; } = "";
                public string DtcSourceType { get; set; } = "";

                public OpenKneeboardSnapshot Clone()
                {
                    OpenKneeboardSnapshot clone = new OpenKneeboardSnapshot
                    {
                        ActiveCategory = ActiveCategory,
                        ActiveCategoryUpdateMode = ActiveCategoryUpdateMode,
                        NotesBuffer = NotesBuffer,
                        AiCrewPhase = AiCrewPhase,
                        UpdatedUtc = UpdatedUtc,
                        Server = Server == null ? new OpenKneeboardServerSnapshot() : Server.Clone(),
                        Status = Status == null ? new OpenKneeboardStatusSnapshot() : Status.Clone(),
                        AiCrewKeywords = new List<string>(AiCrewKeywords ?? new List<string>()),
                        AiCrewKeywordSections = CloneListMap(AiCrewKeywordSections),
                        RawServerMessages = new List<string>(RawServerMessages ?? new List<string>()),
                        Logs = new Dictionary<string, string>(Logs),
                        Units = CloneListMap(Units),
                        UnitDetails = CloneListMap(UnitDetails),
                        AliasesChunk0 = CloneAliasMap(AliasesChunk0),
                        AliasesChunk1 = CloneAliasMap(AliasesChunk1),
                        Efb = Efb == null ? new OpenKneeboardNavigraphEfbState.OpenKneeboardEfbSnapshot() : Efb.Clone(),
                        DtcFiles = new List<string>(DtcFiles ?? new List<string>()),
                        DtcSelectedFile = DtcSelectedFile,
                        DtcJson = DtcJson,
                        DtcSourceType = DtcSourceType,
                    };

                    return clone;
                }

                private static Dictionary<string, List<string>> CloneListMap(Dictionary<string, List<string>> source)
                {
                    Dictionary<string, List<string>> result = new Dictionary<string, List<string>>();

                    foreach (KeyValuePair<string, List<string>> pair in source)
                    {
                        result[pair.Key] = pair.Value == null ? new List<string>() : new List<string>(pair.Value);
                    }

                    return result;
                }

                private static Dictionary<string, Dictionary<string, List<string>>> CloneAliasMap(Dictionary<string, Dictionary<string, List<string>>> source)
                {
                    Dictionary<string, Dictionary<string, List<string>>> result = new Dictionary<string, Dictionary<string, List<string>>>();

                    foreach (KeyValuePair<string, Dictionary<string, List<string>>> categoryPair in source)
                    {
                        Dictionary<string, List<string>> categoryValues = new Dictionary<string, List<string>>();
                        foreach (KeyValuePair<string, List<string>> aliasPair in categoryPair.Value)
                        {
                            categoryValues[aliasPair.Key] = aliasPair.Value == null ? new List<string>() : new List<string>(aliasPair.Value);
                        }

                        result[categoryPair.Key] = categoryValues;
                    }

                    return result;
                }
            }

            public class OpenKneeboardStatusSnapshot
            {
                public string Text { get; set; } = "";
                public string Level { get; set; } = "";
                public DateTime UpdatedUtc { get; set; } = DateTime.UtcNow;

                public OpenKneeboardStatusSnapshot Clone()
                {
                    return new OpenKneeboardStatusSnapshot
                    {
                        Text = Text,
                        Level = Level,
                        UpdatedUtc = UpdatedUtc,
                    };
                }
            }

            public class OpenKneeboardServerSnapshot
            {
                public string Theater { get; set; } = "";
                public string DcsLocation { get; set; } = "";
                public bool ModuleConnected { get; set; }
                public string Aircraft { get; set; } = "";
                public bool MetarMetric { get; set; }
                public string PlayerUsername { get; set; } = "";
                public string PlayerCallsign { get; set; } = "";
                public string PlayerCoalition { get; set; } = "";
                public string MissionTitle { get; set; } = "";
                public string MissionBriefing { get; set; } = "";
                public string MissionDetails { get; set; } = "";
                public double MissionTimeSeconds { get; set; }
                public int MissionYear { get; set; }
                public int MissionMonth { get; set; }
                public int MissionDay { get; set; }
                public bool HasPlayerPosition { get; set; }
                public double PlayerPosX { get; set; }
                public double PlayerPosY { get; set; }
                public double PlayerAltFeet { get; set; }
                public bool Multiplayer { get; set; }
                public bool DebugMode { get; set; }
                public object Payload { get; set; } = null;
                public List<Servers.Server.RadioDevice> Radios { get; set; } = new List<Servers.Server.RadioDevice>();
                public Dictionary<string, string> AtcMetars { get; set; } = new Dictionary<string, string>();
                public Dictionary<string, string> AtcIcaoTypes { get; set; } = new Dictionary<string, string>();
                public List<OpenKneeboardFlightMember> FlightMembers { get; set; } = new List<OpenKneeboardFlightMember>();
                public List<OpenKneeboardFriendlyAsset> FriendlyAssets { get; set; } = new List<OpenKneeboardFriendlyAsset>();
                public object Diagnostics { get; set; } = null;
                public List<OpenKneeboardMapMarker> MapMarkers { get; set; } = new List<OpenKneeboardMapMarker>();
                public bool MapMarkersAuthoritativeEmpty { get; set; }
                public object MissionDrawings { get; set; } = null;

                public OpenKneeboardServerSnapshot Clone()
                {
                    return new OpenKneeboardServerSnapshot
                    {
                        Theater = Theater,
                        DcsLocation = DcsLocation,
                        ModuleConnected = ModuleConnected,
                        Aircraft = Aircraft,
                        MetarMetric = MetarMetric,
                        PlayerUsername = PlayerUsername,
                        PlayerCallsign = PlayerCallsign,
                        PlayerCoalition = PlayerCoalition,
                        MissionTitle = MissionTitle,
                        MissionBriefing = MissionBriefing,
                        MissionDetails = MissionDetails,
                        MissionTimeSeconds = MissionTimeSeconds,
                        MissionYear = MissionYear,
                        MissionMonth = MissionMonth,
                        MissionDay = MissionDay,
                        HasPlayerPosition = HasPlayerPosition,
                        PlayerPosX = PlayerPosX,
                        PlayerPosY = PlayerPosY,
                        PlayerAltFeet = PlayerAltFeet,
                        Multiplayer = Multiplayer,
                        DebugMode = DebugMode,
                        Payload = Payload,
                        Radios = Radios == null ? new List<Servers.Server.RadioDevice>() : new List<Servers.Server.RadioDevice>(Radios),
                        AtcMetars = new Dictionary<string, string>(AtcMetars ?? new Dictionary<string, string>()),
                        AtcIcaoTypes = new Dictionary<string, string>(AtcIcaoTypes ?? new Dictionary<string, string>()),
                        FlightMembers = FlightMembers == null
                            ? new List<OpenKneeboardFlightMember>()
                            : FlightMembers.ConvertAll(member => member == null ? null : member.Clone()).FindAll(member => member != null),
                        FriendlyAssets = FriendlyAssets == null
                            ? new List<OpenKneeboardFriendlyAsset>()
                            : FriendlyAssets.ConvertAll(functionAsset => functionAsset == null ? null : functionAsset.Clone()).FindAll(functionAsset => functionAsset != null),
                        MapMarkers = MapMarkers == null
                            ? new List<OpenKneeboardMapMarker>()
                            : MapMarkers.ConvertAll(marker => marker == null ? null : marker.Clone()).FindAll(marker => marker != null),
                        MapMarkersAuthoritativeEmpty = MapMarkersAuthoritativeEmpty,
                        MissionDrawings = MissionDrawings,
                        Diagnostics = Diagnostics,
                    };
                }
            }

            public class OpenKneeboardMapMarker
            {
                public int Id { get; set; }
                public string Text { get; set; } = "";
                public string Author { get; set; } = "";
                public int Coalition { get; set; }
                public double X { get; set; }
                public double Y { get; set; }
                public double Z { get; set; }

                public OpenKneeboardMapMarker Clone()
                {
                    return new OpenKneeboardMapMarker
                    {
                        Id = Id,
                        Text = Text,
                        Author = Author,
                        Coalition = Coalition,
                        X = X,
                        Y = Y,
                        Z = Z,
                    };
                }
            }

            public class OpenKneeboardFlightMember
            {
                public string Pilot { get; set; } = "";
                public string Callsign { get; set; } = "";
                public int Jet { get; set; }

                public OpenKneeboardFlightMember Clone()
                {
                    return new OpenKneeboardFlightMember
                    {
                        Pilot = Pilot,
                        Callsign = Callsign,
                        Jet = Jet,
                    };
                }
            }

            public class OpenKneeboardFriendlyAsset
            {
                public string Callsign { get; set; } = "";
                public string Name { get; set; } = "";
                public string Category { get; set; } = "";
                public string TypeName { get; set; } = "";
                public string Frequency { get; set; } = "";
                public string IcaoType { get; set; } = "";
                public List<string> AltFrequencies { get; set; } = new List<string>();
                public string Tacan { get; set; } = "";
                public string MpClientCallsign { get; set; } = "";
                public string RawLine { get; set; } = "";
                public double X { get; set; }
                public double Y { get; set; }
            public double AltFeet { get; set; }

                public OpenKneeboardFriendlyAsset Clone()
                {
                    return new OpenKneeboardFriendlyAsset
                    {
                        Callsign = Callsign,
                        Name = Name,
                        Category = Category,
                        TypeName = TypeName,
                        Frequency = Frequency,
                        IcaoType = IcaoType,
                        AltFrequencies = AltFrequencies == null ? new List<string>() : new List<string>(AltFrequencies),
                        Tacan = Tacan,
                        MpClientCallsign = MpClientCallsign,
                        RawLine = RawLine,
                        X = X,
                        Y = Y,
                        AltFeet = AltFeet,
                    };
                }
            }
        }
    }
}
