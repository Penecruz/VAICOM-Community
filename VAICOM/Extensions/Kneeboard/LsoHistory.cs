using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using VAICOM.Static;

namespace VAICOM.Extensions.Kneeboard
{
    // All mutations, including disk writes, are serialized so a pass cannot be lost to a UI request.
    public static class LsoHistory
    {
        private static readonly object Gate = new object();
        private static LsoSnapshot history;
        private static string storagePath;
        private static bool loadFailed;
        private static string recordingError;
        // The Moose debrief omits the carrier name, so it is taken from the DCS landing event just before it.
        private static string lastLandingPlace;
        private static string lastLandingMission;
        private static DateTime lastLandingUtc;

        public sealed class LsoPass
        {
            public string Id { get; set; }
            public string SessionId { get; set; }
            public string Event { get; set; }
            public string MissionDateTime { get; set; }
            public string DayNight { get; set; }
            public string Case { get; set; }
            public string Modex { get; set; } = "Unknown";
            public string Aircraft { get; set; }
            public string Carrier { get; set; }
            public string Grade { get; set; }
            public string Wire { get; set; }
            public string RawComment { get; set; }
            public string Source { get; set; } = "LSO";
        }

        public sealed class LsoSession
        {
            public string Id { get; set; }
            public string MissionIdentity { get; set; }
            public string MissionDateTime { get; set; }
            public string Aircraft { get; set; }
            public string Carrier { get; set; }
            public string Status { get; set; }
            public string DayNight { get; set; } = "Unknown";
        }

        public sealed class LsoSnapshot
        {
            public bool Enabled { get; set; }
            public string Error { get; set; } = "";
            public List<LsoSession> Sessions { get; set; } = new List<LsoSession>();
            public List<LsoPass> Passes { get; set; } = new List<LsoPass>();
            public Dictionary<string, int> EventCounts { get; set; } = new Dictionary<string, int>();
        }

        internal sealed class Context
        {
            public bool Connected;
            public string MissionIdentity;
            public string MissionDateTime;
            public int MissionDay;
            public string Aircraft;
            public string Modex;
            public string DayNight;
        }

        private static string Known(string text) => string.IsNullOrWhiteSpace(text) ? "Unknown" : text.Trim();

        private static string AllocateEvent(Context context)
        {
            if (context == null || string.IsNullOrWhiteSpace(context.MissionIdentity) || context.MissionDay < 1) return "Unknown";
            string key = context.MissionIdentity + "|" + context.MissionDay.ToString(CultureInfo.InvariantCulture);
            int count;
            history.EventCounts.TryGetValue(key, out count);
            count = checked(count + 1);
            history.EventCounts[key] = count;
            string suffix = "";
            for (int n = count; n > 0; n = (n - 1) / 26) suffix = (char)('A' + (n - 1) % 26) + suffix;
            return context.MissionDay.ToString(CultureInfo.InvariantCulture) + suffix;
        }

        private static void NormalizePass(LsoPass pass)
        {
            if (string.IsNullOrWhiteSpace(pass.Case))
            {
                pass.Case = "Unknown";
                if (pass.Source != "LSO(M)") pass.Case = "CASE I";
                else
                {
                    var match = System.Text.RegularExpressions.Regex.Match(pass.RawComment ?? "", @"\b(?:recovery\s+)?case\s*[:=#-]?\s*(III|II|I|[123])\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                    if (match.Success)
                    {
                        string value = match.Groups[1].Value.ToUpperInvariant();
                        pass.Case = "CASE " + (value == "1" ? "I" : value == "2" ? "II" : value == "3" ? "III" : value);
                    }
                }
            }
            if ((string.IsNullOrWhiteSpace(pass.Wire) || pass.Wire == "Unknown") &&
                System.Text.RegularExpressions.Regex.IsMatch((pass.Grade ?? "") + " " + (pass.RawComment ?? ""), @"\bbolter\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase))
                pass.Wire = "Bolter";
        }

        private static void EnsureLoaded(string path)
        {
            if (history != null && string.Equals(storagePath, path, StringComparison.OrdinalIgnoreCase)) return;
            storagePath = path;
            history = new LsoSnapshot();
            loadFailed = false;
            recordingError = null;
            try
            {
                if (string.IsNullOrWhiteSpace(path)) throw new IOException("VAICOM data folder is unavailable.");
                if (File.Exists(path))
                {
                    history = JsonConvert.DeserializeObject<LsoSnapshot>(File.ReadAllText(path)) ?? throw new InvalidDataException("Empty LSO history.");
                    if (history.Sessions == null || history.Passes == null) throw new InvalidDataException("Invalid LSO history.");
                    if (history.EventCounts == null) history.EventCounts = new Dictionary<string, int>();
                    foreach (var pass in history.Passes) NormalizePass(pass);
                }
                bool interrupted = false;
                foreach (var session in history.Sessions.Where(s => s.Status == "Active")) { session.Status = "Interrupted"; interrupted = true; }
                if (interrupted) Save();
            }
            catch (Exception ex)
            {
                loadFailed = true;
                history = new LsoSnapshot { Error = "LSO history unavailable: " + ex.Message };
                Log.Write(history.Error, Colors.Warning);
            }
        }

        private static bool Save()
        {
            if (loadFailed) return false;
            string temp = storagePath + ".new";
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(storagePath));
                var persisted = JsonConvert.DeserializeObject<LsoSnapshot>(JsonConvert.SerializeObject(history));
                persisted.Error = "";
                File.WriteAllText(temp, JsonConvert.SerializeObject(persisted, Formatting.Indented));
                if (File.Exists(storagePath)) File.Replace(temp, storagePath, null);
                else File.Move(temp, storagePath);
                history.Error = recordingError ?? "";
                return true;
            }
            catch (Exception ex)
            {
                history.Error = "LSO history could not be saved: " + ex.Message;
                Log.Write(history.Error, Colors.Warning);
                try { if (File.Exists(temp)) File.Delete(temp); }
                catch (Exception cleanupEx) { Log.Write("LSO history temporary file cleanup failed: " + cleanupEx.Message, Colors.Warning); }
                return false;
            }
        }

        private static void Trim()
        {
            while (history.Sessions.Count > 100)
            {
                string id = history.Sessions[0].Id;
                history.Sessions.RemoveAt(0);
                history.Passes.RemoveAll(p => p.SessionId == id);
            }
            while (history.Passes.Count > 2000) history.Passes.RemoveAt(0);
        }

        private static LsoSession Active() => history.Sessions.LastOrDefault(s => s.Status == "Active");

        internal static LsoSnapshot Snapshot(string path, bool enabled, Context context)
        {
            lock (Gate)
            {
                EnsureLoaded(path);
                InterruptIfChanged(context);
                history.Enabled = enabled;
                var snapshot = JsonConvert.DeserializeObject<LsoSnapshot>(JsonConvert.SerializeObject(history));
                if (recordingError != null && snapshot.Error != recordingError) snapshot.Error = string.IsNullOrEmpty(snapshot.Error) ? recordingError : snapshot.Error + " " + recordingError;
                return snapshot;
            }
        }

        private static bool InterruptIfChanged(Context context)
        {
            var active = Active();
            if (active != null && (context == null || !context.Connected || (!string.IsNullOrWhiteSpace(context.MissionIdentity) && !string.Equals(active.MissionIdentity, context.MissionIdentity, StringComparison.Ordinal))))
            {
                active.Status = "Interrupted";
                return Save();
            }
            return true;
        }

        internal static void Interrupt(string path)
        {
            lock (Gate) { EnsureLoaded(path); var active = Active(); if (active != null) { active.Status = "Interrupted"; Save(); } }
        }

        internal static bool Action(string path, string action, Context context, string id)
        {
            lock (Gate)
            {
                EnsureLoaded(path);
                if (loadFailed || !InterruptIfChanged(context)) return false;
                var before = JsonConvert.DeserializeObject<LsoSnapshot>(JsonConvert.SerializeObject(history));
                if (action == "start")
                {
                    if (Active() != null) { history.Error = "A CQ is already active."; return false; }
                    if (context == null || !context.Connected || string.IsNullOrWhiteSpace(context.MissionIdentity)) { history.Error = "Connect a module and wait for mission details before starting a new CQ."; return false; }
                    history.Sessions.Add(new LsoSession { Id = Guid.NewGuid().ToString("N"), MissionIdentity = context.MissionIdentity, MissionDateTime = Known(context.MissionDateTime), Aircraft = Known(context.Aircraft), Carrier = "Unknown", Status = "Active" });
                }
                else if (action == "end") { var session = Active(); if (session == null) { history.Error = "No active CQ to end."; return false; } session.Status = "Ended"; }
                else if (action == "clear") { if (Active() != null) { history.Error = "End CQ before clearing history."; return false; } history.Sessions.Clear(); history.Passes.Clear(); history.EventCounts.Clear(); }
                else if (action == "delete-session")
                {
                    var session = string.IsNullOrWhiteSpace(id) ? null : history.Sessions.FirstOrDefault(s => s.Id == id);
                    if (session == null) { history.Error = "Selected CQ session not found."; return false; }
                    if (session.Status == "Active") { history.Error = "End CQ before deleting its session."; return false; }
                    history.Passes.RemoveAll(p => p.SessionId == session.Id);
                    history.Sessions.Remove(session);
                }
                else if (action == "delete-pass")
                {
                    var pass = string.IsNullOrWhiteSpace(id) ? null : history.Passes.FirstOrDefault(p => p.Id == id);
                    if (pass == null) { history.Error = "Selected LSO pass not found."; return false; }
                    if (!string.IsNullOrWhiteSpace(pass.SessionId)) { history.Error = "CQ passes cannot be deleted individually; delete the session instead."; return false; }
                    history.Passes.Remove(pass);
                }
                else { history.Error = "Unknown LSO action."; return false; }
                Trim();
                if (Save()) return true;
                string error = history.Error;
                history = before;
                history.Error = error;
                return false;
            }
        }

        internal static void Record(string path, string json, Context context)
        {
            try
            {
                var packet = JObject.Parse(json);
                if ((string)packet["attribution"] != "local_player") return;
                string eventName = (string)packet["event"];
                if (eventName == "land")
                {
                    lock (Gate)
                    {
                        lastLandingPlace = (string)packet["place"];
                        lastLandingMission = context?.MissionIdentity;
                        lastLandingUtc = DateTime.UtcNow;
                    }
                    return;
                }
                bool moose = eventName == "moose_grade";
                if (!moose && eventName != "landing_quality_mark") return;
                string comment = (string)packet["comment"];
                if (string.IsNullOrWhiteSpace(comment)) return;
                var mooseGrade = moose ? System.Text.RegularExpressions.Regex.Match(comment, @"^LSO:\s+(?<grade>[^\n]+?)\s+(?:-?\d+\.\d|n/a)\s+PT\s+-\s") : null;
                if (moose && !mooseGrade.Success) return;
                lock (Gate)
                {
                    EnsureLoaded(path);
                    if (loadFailed || !InterruptIfChanged(context))
                    {
                        recordingError = history.Error = "LSO pass not recorded: " + history.Error;
                        Log.Write(history.Error, Colors.Warning);
                        return;
                    }
                    var before = JsonConvert.DeserializeObject<LsoSnapshot>(JsonConvert.SerializeObject(history));
                    var active = Active();
                    string carrier = Known((string)packet["place"]);
                    if (moose)
                    {
                        bool recentLanding = lastLandingPlace != null && (DateTime.UtcNow - lastLandingUtc).TotalSeconds < 60 && lastLandingMission == context?.MissionIdentity;
                        // A bolter or waveoff has no landing event, so fall back to the CQ carrier.
                        carrier = Known(recentLanding ? lastLandingPlace : active?.Carrier);
                        lastLandingPlace = null;
                    }
                    string modex = (string)packet["modex"] ?? context?.Modex;
                    if (!System.Text.RegularExpressions.Regex.IsMatch(modex ?? "", @"\A[0-9]{3}\z") || modex == "000") modex = "Unknown";
                    var pass = new LsoPass { Id = Guid.NewGuid().ToString("N"), SessionId = active?.Id, MissionDateTime = Known(context?.MissionDateTime), DayNight = Known(context?.DayNight), Modex = modex, Aircraft = Known(context?.Aircraft), Carrier = carrier, Grade = "Unknown", Wire = "Unknown", RawComment = comment };
                    // Extract only explicitly labelled fields; the original assessment remains authoritative.
                    var grade = System.Text.RegularExpressions.Regex.Match(comment, @"\bgrade\s*[:=]\s*([^\s:;,]+)", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                    var wire = System.Text.RegularExpressions.Regex.Match(comment, @"\bwire\s*[:=#]\s*([1-4])(?!\d)", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                    if (moose)
                    {
                        pass.Source = "LSO(M)";
                        grade = System.Text.RegularExpressions.Match.Empty;
                        pass.Grade = mooseGrade.Groups["grade"].Value;
                        wire = System.Text.RegularExpressions.Regex.Match(comment, @"\b([1-4])-wire\b");
                    }
                    if (grade.Success) pass.Grade = grade.Groups[1].Value;
                    if (wire.Success) pass.Wire = wire.Groups[1].Value;
                    NormalizePass(pass);
                    if (active == null) pass.Event = AllocateEvent(context);
                    history.Passes.Add(pass);
                    if (active != null)
                    {
                        if (active.Carrier == "Unknown" && carrier != "Unknown") active.Carrier = carrier;
                        if (pass.DayNight != "Unknown")
                        {
                            if (active.DayNight == "Unknown") active.DayNight = pass.DayNight;
                            else if (active.DayNight != pass.DayNight) active.DayNight = "Mixed";
                        }
                    }
                    Trim();
                    if (!Save())
                    {
                        string error = history.Error;
                        history = before;
                        recordingError = history.Error = "LSO pass not recorded: " + error;
                        Log.Write(history.Error, Colors.Warning);
                    }
                }
            }
            catch (Exception ex)
            {
                lock (Gate)
                {
                    EnsureLoaded(path);
                    recordingError = history.Error = "LSO pass not recorded: " + ex.Message;
                    Log.Write(history.Error, Colors.Warning);
                }
            }
        }
    }
}
