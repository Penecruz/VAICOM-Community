using System;
using System.Collections.Generic;
using System.IO;
using VAICOM.Servers;
using VAICOM.Static;

namespace VAICOM
{
    namespace FileManager
    {

        public static partial class FileHandler
        {
            public static partial class Lua
            {

                private static void ApplyDynamicLuaFileSettings()
                {
                    if (LuaFiles.ContainsKey("2.8 ATC.lua"))
                    {
                        var atcFile = LuaFiles["2.8 ATC.lua"];
                        bool carrierSuppressAutoEnabled = State.activeconfig != null && State.activeconfig.CarrierSuppressAuto;

                        if (carrierSuppressAutoEnabled)
                        {
                            atcFile.source = Properties.Resources.Append_Core_ATC;
                            atcFile.source_legacy = Properties.Resources.Append_Core_ATC;
                        }
                        else
                        {
                            atcFile.source = string.Empty;
                            atcFile.source_legacy = string.Empty;
                        }
                    }

                    if (!LuaFiles.ContainsKey("2.9 WSO Renderer.js"))
                    {
                        return;
                    }

                    var rendererFile = LuaFiles["2.9 WSO Renderer.js"];
                    bool hideDialog = State.activeconfig != null && State.activeconfig.HideF4EDialog;

                    if (hideDialog)
                    {
                        rendererFile.source = Properties.Resources.Append_F4E_Jester_Renderer;
                        rendererFile.source_legacy = Properties.Resources.Append_F4E_Jester_Renderer;
                        rendererFile.stringsource = Properties.Resources.Append_F4E_Jester_Renderer;
                    }
                    else
                    {
                        rendererFile.source = "";
                        rendererFile.source_legacy = "";
                        rendererFile.stringsource = "";
                    }
                }

                private static void EnsureIcaoOverridesFile(string savedGamesRoot, string dcsVersionFolder, bool forcequiet)
                {
                    try
                    {
                        string targetFolder = Path.Combine(savedGamesRoot, dcsVersionFolder, "Scripts", "VAICOMPRO");
                        if (!Directory.Exists(targetFolder))
                        {
                            Directory.CreateDirectory(targetFolder);
                        }

                        string targetPath = Path.Combine(targetFolder, "ICAOOverrides.lua");
                        string content = Properties.Resources.ResourceManager.GetString("ICAOOverrides_lua");
                        if (string.IsNullOrWhiteSpace(content))
                        {
                            Log.Write("ICAOOverrides.lua resource missing, skipping ICAO override file install.", Colors.Warning);
                            return;
                        }

                        File.WriteAllText(targetPath, content);

                        if (!forcequiet)
                        {
                            Log.Write("   Reset: ICAOOverrides.lua", Colors.Recognition);
                        }
                    }
                    catch (Exception e)
                    {
                        if (!forcequiet)
                        {
                            Log.Write("Could not install ICAOOverrides.lua: " + e.Message, Colors.Warning);
                        }
                    }
                }

                private const string WsoWheelBlockStart = "// VAICOM_WSO_WHEEL_START";
                private const string WsoWheelBlockEnd = "// VAICOM_WSO_WHEEL_END";

                private static bool IsWsoWheelMenusFile(Server.LuaFile thisfile)
                {
                    return thisfile.filename.Equals("menus.js", StringComparison.OrdinalIgnoreCase)
                        && thisfile.installfolder.Equals("Mods\\aircraft\\F-4E\\UI\\JesterWheel\\js", StringComparison.OrdinalIgnoreCase);
                }

                private static string BuildWsoWheelMenusContent(string existingContent, string source, bool restore)
                {
                    int start = existingContent.IndexOf(WsoWheelBlockStart, StringComparison.Ordinal);
                    int end = existingContent.IndexOf(WsoWheelBlockEnd, StringComparison.Ordinal);
                    if (start >= 0 || end >= 0)
                    {
                        if (start < 0 || end < start
                            || existingContent.IndexOf(WsoWheelBlockStart, start + WsoWheelBlockStart.Length, StringComparison.Ordinal) >= 0
                            || existingContent.IndexOf(WsoWheelBlockEnd, end + WsoWheelBlockEnd.Length, StringComparison.Ordinal) >= 0)
                        {
                            throw new InvalidDataException("Invalid VAICOM wheel bridge markers. Repair the F-4E module before reinstalling the bridge.");
                        }

                        // The separator belongs to our block; retain the module's original ending exactly.
                        if (start > 0 && existingContent[start - 1] == '\n')
                        {
                            start--;
                            if (start > 0 && existingContent[start - 1] == '\r')
                            {
                                start--;
                            }
                        }
                        existingContent = existingContent.Remove(start, end + WsoWheelBlockEnd.Length - start);
                    }

                    if (restore)
                    {
                        return existingContent;
                    }

                    string payload = source.TrimEnd('\r', '\n');
                    if (!payload.StartsWith(WsoWheelBlockStart, StringComparison.Ordinal)
                        || !payload.EndsWith(WsoWheelBlockEnd, StringComparison.Ordinal))
                    {
                        throw new InvalidDataException("VAICOM wheel bridge resource is missing its managed block markers.");
                    }

                    string newline = existingContent.Contains("\r\n") ? "\r\n" : "\n";
                    return existingContent + newline + NormalizeLineEndings(payload).Replace("\n", newline);
                }

                private static void UpdateWsoWheelMenusFile(string path, string source, bool restore)
                {
                    try
                    {
                        if (!File.Exists(path))
                        {
                            if (!restore && Directory.Exists(Path.GetDirectoryName(path)))
                            {
                                Log.Write("F-4E wheel bridge not installed: menus.js is missing. Update or repair the F-4E module.", Colors.Warning);
                            }
                            return;
                        }

                        string existing = File.ReadAllText(path);
                        string updated = BuildWsoWheelMenusContent(existing, source, restore);
                        if (!string.Equals(existing, updated, StringComparison.Ordinal))
                        {
                            File.WriteAllText(path, updated);
                            Log.Write(restore ? "Removed F-4E wheel bridge from menus.js." : "Installed F-4E wheel bridge in menus.js.", Colors.Text);
                        }
                    }
                    catch (IOException ex)
                    {
                        Log.Write("Could not update F-4E wheel bridge: " + ex.Message, Colors.Warning);
                    }
                    catch (UnauthorizedAccessException ex)
                    {
                        Log.Write("Could not update F-4E wheel bridge: " + ex.Message, Colors.Warning);
                    }
                }

                private const string VaicomManagedBlockStart = "-- VAICOM_MANAGED_BLOCK_START:RadioCommandDialogsPanel";
                private const string VaicomManagedBlockEnd = "-- VAICOM_MANAGED_BLOCK_END:RadioCommandDialogsPanel";

                private static bool IsManagedAppendBlockFile(Server.LuaFile thisfile)
                {
                    return thisfile != null
                        && thisfile.filename.Equals("RadioCommandDialogsPanel.lua", StringComparison.OrdinalIgnoreCase)
                        && thisfile.installfolder.Equals("Scripts\\UI\\RadioCommandDialogPanel", StringComparison.OrdinalIgnoreCase);
                }

                private static string NormalizeLineEndings(string content)
                {
                    return (content ?? string.Empty).Replace("\r\n", "\n").Replace("\r", "\n");
                }

                private static string ToEnvironmentLineEndings(string content)
                {
                    return (content ?? string.Empty).Replace("\n", Environment.NewLine);
                }

                private static string BuildManagedBlock(string source)
                {
                    string payload = NormalizeLineEndings(source).Trim('\n');
                    if (string.IsNullOrWhiteSpace(payload))
                    {
                        return string.Empty;
                    }

                    return VaicomManagedBlockStart + "\n" + payload + "\n" + VaicomManagedBlockEnd;
                }

                private static bool TryFindManagedBlock(string content, out int startIndex, out int endIndex)
                {
                    startIndex = content.IndexOf(VaicomManagedBlockStart, StringComparison.Ordinal);
                    if (startIndex < 0)
                    {
                        endIndex = -1;
                        return false;
                    }

                    int endMarkerIndex = content.IndexOf(VaicomManagedBlockEnd, startIndex, StringComparison.Ordinal);
                    if (endMarkerIndex < 0)
                    {
                        endIndex = -1;
                        return false;
                    }

                    endIndex = endMarkerIndex + VaicomManagedBlockEnd.Length;

                    while (endIndex < content.Length && (content[endIndex] == '\r' || content[endIndex] == '\n'))
                    {
                        endIndex++;
                    }

                    while (startIndex > 0 && (content[startIndex - 1] == '\r' || content[startIndex - 1] == '\n'))
                    {
                        startIndex--;
                    }

                    return true;
                }

                private static string RemoveManagedBlocks(string content)
                {
                    string normalized = NormalizeLineEndings(content);

                    int startIndex;
                    int endIndex;
                    while (TryFindManagedBlock(normalized, out startIndex, out endIndex))
                    {
                        normalized = normalized.Remove(startIndex, endIndex - startIndex);
                    }

                    return normalized;
                }

                private static string RemoveLegacyAppendPayload(string content, string source)
                {
                    string normalized = NormalizeLineEndings(content);
                    string payload = NormalizeLineEndings(source).Trim('\n');

                    if (string.IsNullOrWhiteSpace(payload))
                    {
                        return normalized;
                    }

                    normalized = normalized.Replace("\n" + payload, "\n");
                    normalized = normalized.Replace(payload, string.Empty);

                    return normalized;
                }

                private static string BuildManagedRadioCommandDialogsPanelContent(string existingContent, string originalContent, string appendContent, bool restore)
                {
                    string normalizedExisting = NormalizeLineEndings(existingContent);
                    string normalizedOriginal = NormalizeLineEndings(originalContent);
                    string normalizedAppend = NormalizeLineEndings(appendContent);

                    if (string.IsNullOrWhiteSpace(normalizedExisting))
                    {
                        normalizedExisting = normalizedOriginal;
                    }

                    int blockStartIndex;
                    int blockEndIndex;
                    bool hasManagedBlock = TryFindManagedBlock(normalizedExisting, out blockStartIndex, out blockEndIndex);
                    bool hasLegacyVaicomPayload = !string.IsNullOrWhiteSpace(normalizedAppend)
                        && normalizedExisting.IndexOf(normalizedAppend.Trim('\n'), StringComparison.Ordinal) >= 0;

                    if (!hasManagedBlock && hasLegacyVaicomPayload && !string.IsNullOrWhiteSpace(normalizedOriginal))
                    {
                        normalizedExisting = normalizedOriginal;
                    }

                    normalizedExisting = RemoveManagedBlocks(normalizedExisting);
                    normalizedExisting = RemoveLegacyAppendPayload(normalizedExisting, normalizedAppend);

                    if (restore)
                    {
                        return ToEnvironmentLineEndings(normalizedExisting);
                    }

                    string block = BuildManagedBlock(normalizedAppend);
                    if (string.IsNullOrWhiteSpace(block))
                    {
                        return ToEnvironmentLineEndings(normalizedExisting);
                    }

                    int insertAt = -1;
                    if (!string.IsNullOrWhiteSpace(normalizedOriginal))
                    {
                        if (normalizedExisting.StartsWith(normalizedOriginal, StringComparison.Ordinal))
                        {
                            insertAt = normalizedOriginal.Length;
                        }
                        else
                        {
                            int foundAt = normalizedExisting.IndexOf(normalizedOriginal, StringComparison.Ordinal);
                            if (foundAt >= 0)
                            {
                                insertAt = foundAt + normalizedOriginal.Length;
                            }
                        }
                    }

                    string finalContent;
                    if (insertAt >= 0)
                    {
                        string head = normalizedExisting.Substring(0, insertAt).TrimEnd('\n');
                        string tail = normalizedExisting.Substring(insertAt).TrimStart('\n');

                        finalContent = head + "\n\n" + block;
                        if (!string.IsNullOrWhiteSpace(tail))
                        {
                            finalContent += "\n\n" + tail;
                        }
                        finalContent += "\n";
                    }
                    else
                    {
                        string body = normalizedExisting.TrimStart('\n');
                        finalContent = block + "\n\n" + body;
                    }

                    return ToEnvironmentLineEndings(finalContent);
                }

                public static void LuaFiles_Install(bool restore, bool forcequiet)
                {
                    // --- finds all DCS install locations and manipulates lua files

                    try
                    {
                        ApplyDynamicLuaFileSettings();

                        State.dcsinstalled = false;
                        int installcounter = 0;

                        foreach (KeyValuePair<string, string> set in Server.dcsfolders)
                        {
                            try
                            {
                                // ------ find DCS install folder

                                string dcsprogramfilesfolder = "NOT FOUND";

                                bool customoverride = State.activeconfig.UseCustomFolders;

                                bool installfound = false; // for this version

                                // get sliders states

                                bool sliders_standalonerelease = State.activeconfig.Custom_Path_Setting2.Equals(0) && State.activeconfig.Custom_Path_Setting1.Equals(0);
                                bool sliders_standaloneopenbeta = State.activeconfig.Custom_Path_Setting2.Equals(0) && State.activeconfig.Custom_Path_Setting1.Equals(1);
                                bool sliders_steamrelease = State.activeconfig.Custom_Path_Setting2.Equals(1) && State.activeconfig.Custom_Path_Setting1.Equals(0);
                                bool sliders_steamopenbeta = State.activeconfig.Custom_Path_Setting2.Equals(1) && State.activeconfig.Custom_Path_Setting1.Equals(1);

                                // program files folder location options

                                string dcsinstallfolder_fromreg = Helpers.WinReg.GetDCSInstallFolder(set.Value);
                                string dcsinstallfolder_custom = Helpers.Common.TrimmedString(State.activeconfig.DCSfoldername1);
                                string dcsinstallfolder_steamdefault = Helpers.WinReg.GetSteamFolder().Replace("/", "\\") + "\\steamapps\\common\\" + "DCSWorld";
                                string dcsinstallfolder_regular = Environment.GetEnvironmentVariable("ProgramW6432") + "\\" + "Eagle Dynamics" + "\\" + set.Value;

                                // handling current version

                                bool currentcycleis_standalonerelease = set.Key.Equals("2.9");
                                bool currentcycleis_standaloneopenbeta = set.Key.Equals("2.9 OpenBeta");
                                bool currentcycleis_steam = set.Key.Equals("STEAM");

                                // decide whether to place openbeta or release lua code

                                bool uselegacy = currentcycleis_standalonerelease || (currentcycleis_steam && !customoverride) || (currentcycleis_steam && customoverride && sliders_steamrelease);

                                // start with custom folder (overrides others)

                                /// CUSTOM FOLDER

                                if (!installfound && customoverride && Directory.Exists(dcsinstallfolder_custom))
                                {

                                    bool versionmatch = (sliders_standalonerelease && currentcycleis_standalonerelease) || (sliders_standaloneopenbeta && currentcycleis_standaloneopenbeta) || ((sliders_steamrelease || sliders_steamopenbeta) && currentcycleis_steam);

                                    if (versionmatch)
                                    {
                                        string addstring = "";
                                        if (currentcycleis_steam && sliders_steamopenbeta)
                                        {
                                            addstring = " (open beta)";
                                        }

                                        if (!forcequiet)
                                        {
                                            Log.Write("   Using custom install path for " + set.Key + addstring, Colors.Text);
                                        }
                                        dcsprogramfilesfolder = dcsinstallfolder_custom;
                                        installfound = true;
                                    }
                                }

                                // REGISTRY
                                // get from registry (preferred)

                                if (!installfound && !customoverride && dcsinstallfolder_fromreg != null)
                                {
                                    if (!forcequiet)
                                    {
                                        Log.Write("DCS World installation found: version " + set.Key, Colors.Text);
                                        Log.Write("   Using Registry entry for " + set.Key, Colors.Text);
                                    }
                                    dcsprogramfilesfolder = dcsinstallfolder_fromreg;
                                    if (Directory.Exists(dcsprogramfilesfolder))
                                    {
                                        installfound = true;
                                    }
                                    else if (!forcequiet)
                                    {
                                        Log.Write("   Your registry key is invalid, fix it or create a custom path instead!", Colors.Warning);
                                    }
                                }

                                // STEAM DEFAULT FOLDER
                                // steam (standard path)

                                if (!installfound && !customoverride && currentcycleis_steam && Directory.Exists(dcsinstallfolder_steamdefault))
                                {
                                    if (!forcequiet)
                                    {
                                        Log.Write("DCS World installation found: version " + set.Key, Colors.Text);
                                        Log.Write("   Using default Steam install path for " + set.Key, Colors.Text);

                                    }

                                    dcsprogramfilesfolder = dcsinstallfolder_steamdefault;
                                    if (Directory.Exists(dcsprogramfilesfolder))
                                    {
                                        installfound = true;
                                    }
                                    else if (!forcequiet)
                                    {
                                        Log.Write("   Your Steam install path is wrong, set a custom path instead!", Colors.Warning);
                                    }
                                }

                                // REGULAR PATH (FAILSAFE)
                                // regular install path

                                if (!installfound && !customoverride && Directory.Exists(dcsinstallfolder_regular))
                                {
                                    if (!forcequiet)
                                    {
                                        Log.Write("DCS World installation found: version " + set.Key, Colors.Text);
                                        Log.Write("   Using Regular install path for " + set.Key, Colors.Text);
                                    }
                                    dcsprogramfilesfolder = dcsinstallfolder_regular;
                                    if (Directory.Exists(dcsprogramfilesfolder))
                                    {
                                        installfound = true;
                                    }
                                }

                                // ELSE VERSION NOT FOUND

                                //----------------------------------------

                                // VERSION FOUND: INSTALL LUA

                                if (installfound)
                                {

                                    // ---- set some flags ----------------------------

                                    State.dcsinstalled = true;

                                    if (set.Key.Equals("2.9"))
                                    {
                                        State.dcspath_release = dcsprogramfilesfolder;
                                    }
                                    if (set.Key.Equals("2.9 OpenBeta"))
                                    {
                                        State.dcspath_openbeta = dcsprogramfilesfolder;
                                    }
                                    if (set.Key.Equals("STEAM"))
                                    {
                                        State.dcspath_steam = dcsprogramfilesfolder;
                                    }

                                    if (!forcequiet)
                                    {
                                        Log.Write("   Install path = " + dcsprogramfilesfolder, Colors.Text);
                                    }

                                    // --- not used -----------------------------------

                                    State.wingmanspeechpath = dcsprogramfilesfolder + "\\" + "Sounds\\Speech\\Sound\\ENG\\Common\\";

                                    // ----- set Saved Games folder -------------------

                                    string UserSavedGamesFolder = Framework.SpecialFoldersRetrieve.GetSavedGames();
                                    if (!forcequiet)
                                    {
                                        Log.Write("   Saved Games folder = " + UserSavedGamesFolder + "\\" + Server.dcsversion[set.Key], Colors.Text);
                                    }

                                    if (!restore)
                                    {
                                        EnsureIcaoOverridesFile(UserSavedGamesFolder, Server.dcsversion[set.Key], forcequiet);
                                    }

                                    // ----- do LUA files -------------------
                                    // install/reset the lua files for this DCS version

                                    int updatecounter = 0;

                                    // loop through all lua files

                                    foreach (KeyValuePair<string, Server.LuaFile> serverfile in LuaFiles)
                                    {

                                        // get lua file object

                                        Server.LuaFile thisfile = serverfile.Value;

                                        //don't do kneeboard files
                                        if (thisfile.kneeboard)
                                        {
                                            continue;
                                        }

                                        // construct base install path

                                        string basepath;
                                        string path;

                                        // determine root/SG target location

                                        if (thisfile.root) // to DCS program folder
                                        {
                                            if (uselegacy)
                                            {
                                                basepath = dcsprogramfilesfolder + "\\" + thisfile.installfolder_legacy;
                                            }
                                            else
                                            {
                                                basepath = dcsprogramfilesfolder + "\\" + thisfile.installfolder;
                                            }
                                        }
                                        else // to Saved Games
                                        {
                                            bool isJesterModInstall = !string.IsNullOrWhiteSpace(thisfile.installfolder)
                                                && thisfile.installfolder.StartsWith("jester\\mods", StringComparison.OrdinalIgnoreCase);

                                            if (isJesterModInstall)
                                            {
                                                basepath = UserSavedGamesFolder + "\\DCS_F4E\\" + thisfile.installfolder;
                                            }
                                            else
                                            {
                                                basepath = UserSavedGamesFolder + "\\" + Server.dcsversion[set.Key] + "\\" + thisfile.installfolder;
                                            }
                                        }

                                        // Validate basepath
                                        if (string.IsNullOrEmpty(basepath) || basepath.Length <= 3)
                                        {
                                            Log.Write($"Invalid basepath: {basepath}. Skipping directory creation.", Colors.Warning);
                                            continue;
                                        }

                                        if (IsWsoWheelMenusFile(thisfile))
                                        {
                                            UpdateWsoWheelMenusFile(Path.Combine(basepath, thisfile.filename),
                                                uselegacy ? thisfile.source_legacy : thisfile.source, restore);
                                            continue;
                                        }

                                        // Debug logs for paths
                                        //Log.Write($"SavedGamesFolder: {UserSavedGamesFolder}", Colors.Text); // Tuned off for now
                                        //Log.Write($"dcsprogramfilesfolder: {dcsprogramfilesfolder}", Colors.Text);
                                        //Log.Write($"basepath: {basepath}", Colors.Text);

                                        // create folder if doesn't exit yet..

                                        if (!Directory.Exists(basepath))
                                        {
                                            Directory.CreateDirectory(basepath);
                                        }

                                        // construct file path

                                        path = basepath + "\\" + thisfile.filename;

                                        // normal file (i.e. not export.lua)

                                        if (!thisfile.filename.ToLower().Equals("export.lua"))
                                        {
                                            // ----- remove the file first (unless string replace type) ----

                                            bool isJesterModInstall = !string.IsNullOrWhiteSpace(thisfile.installfolder)
                                                && thisfile.installfolder.StartsWith("jester\\mods", StringComparison.OrdinalIgnoreCase);

                                            if ((State.luahardreset || isJesterModInstall) && thisfile.hardreset && !thisfile.stringreplace && !IsManagedAppendBlockFile(thisfile))
                                            {
                                                if (File.Exists(path))
                                                {
                                                    File.Delete(path);
                                                }
                                                if (File.Exists(path + ".old"))
                                                {
                                                    File.Delete(path + ".old");
                                                }
                                            }

                                            // -----  write the new file -----------------------------------------

                                                string writestring = "";

                                                string effectiveOrig = uselegacy && !string.IsNullOrEmpty(thisfile.orig_legacy)
                                                    ? thisfile.orig_legacy
                                                    : thisfile.orig;
                                                string effectiveSource = uselegacy && !string.IsNullOrEmpty(thisfile.source_legacy)
                                                    ? thisfile.source_legacy
                                                    : thisfile.source;

                                            if (thisfile.AIRIO) // 
                                            {
                                                bool isF14JesterMiniWheelFile =
                                                    (!string.IsNullOrWhiteSpace(thisfile.installfolder)
                                                     && thisfile.installfolder.Equals("Mods\\aircraft\\F14\\Cockpit\\Scripts\\JesterAI", StringComparison.OrdinalIgnoreCase)
                                                     && (thisfile.filename.Equals("JesterAI_Page.lua", StringComparison.OrdinalIgnoreCase)
                                                         || thisfile.filename.Equals("init.lua", StringComparison.OrdinalIgnoreCase)))
                                                    || (!string.IsNullOrWhiteSpace(thisfile.installfolder)
                                                        && thisfile.installfolder.Equals("Mods\\aircraft\\F14\\Cockpit", StringComparison.OrdinalIgnoreCase)
                                                        && thisfile.filename.Equals("proxy_device.lua", StringComparison.OrdinalIgnoreCase));

                                                bool airioFeatureEnabledForFile = State.dll_installed_rio
                                                    && (isF14JesterMiniWheelFile
                                                        ? State.activeconfig.RIO_MiniWheel_Enabled
                                                        : State.activeconfig.RIO_Enabled);

                                                if (thisfile.stringreplace)
                                                {
                                                    // repair if left in legacy state
                                                    string searchstr = thisfile.stringsource;
                                                    string replacestr = thisfile.stringorig;

                                                    // write the file
                                                    try
                                                    {
                                                        writestring = File.ReadAllText(path);
                                                        writestring = writestring.Replace(searchstr, replacestr);
                                                        File.WriteAllText(path, writestring);
                                                    }
                                                    catch
                                                    {
                                                    }
                                                }
                                                else // normal i.e. not string findreplace: Jester page
                                                {

                                                    if (!airioFeatureEnabledForFile || restore)
                                                    {
                                                        // AIRIO disabled: reset functions to original
                                                        writestring = effectiveOrig; // <-- this is used when RIO not enabled
                                                    }
                                                    else // normal, RIO is enabled
                                                    {

                                                        if (thisfile.append)
                                                        {
                                                            writestring = effectiveOrig;

                                                            if (!restore)
                                                            {
                                                                writestring += "\n" + effectiveSource;
                                                            }
                                                        }
                                                        else // replace type
                                                        {
                                                            if (thisfile.reset || restore)
                                                            {
                                                                writestring = effectiveOrig;
                                                            }
                                                            else
                                                            {
                                                                writestring = effectiveSource;
                                                            }
                                                        }
                                                    }

                                                    try
                                                    {
                                                        using (StreamWriter writer = new StreamWriter(path, false))
                                                        {
                                                            writer.Write(writestring);
                                                        }
                                                    }
                                                    catch
                                                    {
                                                    }
                                                }
                                            }
                                            else //not AIRIO i.e. for regular lua files
                                            {
                                                // append type

                                                if (thisfile.append)
                                                {
                                                    if (IsManagedAppendBlockFile(thisfile))
                                                    {
                                                        string existingContent = File.Exists(path) ? File.ReadAllText(path) : string.Empty;
                                                        string managedOrig = uselegacy ? thisfile.orig_legacy : thisfile.orig;
                                                        string managedSource = uselegacy ? thisfile.source_legacy : thisfile.source;

                                                        writestring = BuildManagedRadioCommandDialogsPanelContent(existingContent, managedOrig, managedSource, restore);
                                                    }
                                                    else if (uselegacy)
                                                    {
                                                        writestring = thisfile.orig_legacy;

                                                        if (!restore)
                                                        {
                                                            writestring += "\n" + thisfile.source_legacy;
                                                        }
                                                    }
                                                    else // for openbeta
                                                    {
                                                        writestring = thisfile.orig;

                                                        if (!restore)
                                                        {
                                                            writestring += "\n" + thisfile.source;
                                                        }

                                                    }
                                                }
                                                else // replace type
                                                {
                                                    if (thisfile.reset || restore)
                                                    {
                                                        if (uselegacy)
                                                        {
                                                            writestring = thisfile.orig_legacy;
                                                        }
                                                        else
                                                        {
                                                            writestring = thisfile.orig;
                                                        }
                                                    }
                                                    else // not restore
                                                    {
                                                        if (thisfile.filename.Equals("JesterAI_Page.lua", StringComparison.OrdinalIgnoreCase))
                                                        {
                                                            if (uselegacy)
                                                            {
                                                                writestring = thisfile.source_legacy;
                                                            }
                                                            else
                                                            {
                                                                writestring = thisfile.source;
                                                            }
                                                        }
                                                        else
                                                        {
                                                            if (uselegacy)
                                                            {
                                                                writestring = thisfile.orig_legacy + "\n" + thisfile.source_legacy;
                                                            }
                                                            else
                                                            {
                                                                writestring = thisfile.orig + "\n" + thisfile.source;
                                                            }
                                                        }
                                                    }
                                                }

                                                bool appendWriteMode = !IsManagedAppendBlockFile(thisfile);

                                                using (StreamWriter writer = new StreamWriter(path, appendWriteMode))
                                                {
                                                    writer.Write(writestring);
                                                }
                                            }

                                            // dots in log
                                            if (!thisfile.quiet)
                                            {
                                                updatecounter = updatecounter + 1;

                                                if (!forcequiet)
                                                {
                                                    Log.Write("   Reset: " + thisfile.filename, Colors.Recognition);
                                                }
                                            }

                                        }
                                        else // specifcally for export.lua:
                                        {

                                            if (!File.Exists(path)) // no file? create fresh export.lua
                                            {
                                                string writestring = thisfile.orig;

                                                if (!restore)
                                                {
                                                    writestring += "\n" + thisfile.source;
                                                }

                                                using (StreamWriter writer = new StreamWriter(path, true))
                                                {
                                                    writer.Write(writestring);
                                                }

                                                if (!forcequiet)
                                                {
                                                    Log.Write("   Reset: " + thisfile.filename, Colors.Recognition);
                                                }

                                                updatecounter = updatecounter + 1;
                                            }
                                            else // check/fix existing export file
                                            {
                                                string exportmatch = Properties.Resources.Exportmatch;
                                                string exportfile = File.ReadAllText(path);

                                                int desiredentryoccurrences = 1;
                                                if (restore)
                                                {
                                                    desiredentryoccurrences = 0;
                                                }

                                                int matchoccurences = (exportfile.Length - exportfile.Replace(exportmatch, "").Length) / exportmatch.Length;

                                                if (matchoccurences < desiredentryoccurrences) //not enough: need to add fresh entry
                                                {
                                                    string writestring = "\n" + thisfile.source;

                                                    using (StreamWriter writer = new StreamWriter(path, true))
                                                    {
                                                        writer.Write(writestring);
                                                    }

                                                    updatecounter = updatecounter + 1;

                                                    if (!forcequiet)
                                                    {
                                                        Log.Write("   Reset: " + thisfile.filename, Colors.Recognition);
                                                    }
                                                }
                                                else
                                                {
                                                    if (matchoccurences > desiredentryoccurrences) // need to do some repair here
                                                    {
                                                        exportfile = exportfile.Replace(exportmatch, "");

                                                        if (!restore)
                                                        {
                                                            exportfile = exportfile + "\n" + exportmatch;
                                                        }

                                                        string writestring = exportfile;

                                                        using (StreamWriter writer = new StreamWriter(path, false))
                                                        {
                                                            writer.Write(writestring);
                                                        }

                                                        updatecounter = updatecounter + 1;

                                                        if (!forcequiet)
                                                        {
                                                            Log.Write("   Repaired: " + thisfile.filename, Colors.Recognition);
                                                        }
                                                    }
                                                    else // ok, desired number of entry occurrences
                                                    {
                                                        if (!forcequiet)
                                                        {
                                                            Log.Write("   Unchanged: " + thisfile.filename, Colors.Recognition);
                                                        }
                                                    }
                                                }

                                            }

                                        }

                                        if (restore && thisfile.filename.ToLower().Equals("vaicompro.export.lua"))
                                        {
                                            Directory.Delete(basepath, true);
                                        }


                                    } //end foreach


                                    // lua for this DCS version processed

                                    installcounter = installcounter + 1;

                                    if (!forcequiet)
                                    {
                                        Log.Write("   " + updatecounter + "/9 DCS-side files were updated.", Colors.Text);
                                    }

                                    // Done, now install theme for this DCS version:

                                    Install_DCS_Theme(UserSavedGamesFolder + "\\" + Server.dcsversion[set.Key]);

                                }

                            }
                            catch (Exception e)
                            {
                                if (!forcequiet)
                                {
                                    Log.Write("Auto-install could not complete for DCS version " + set.Key, Colors.Text);
                                    Log.Write(e.Message, Colors.Text);
                                    Log.Write(e.StackTrace, Colors.Text);
                                }
                            }

                        }

                        // no installs done at all

                        if (installcounter == 0)
                        {
                            if (!forcequiet)
                            {
                                Log.Write("No DCS World installation was automatically detected on this machine.", Colors.Critical);
                                Log.Write("Use the plugin Configuration page to set a custom DCS install path.", Colors.Critical);
                            }
                        }

                    }
                    catch
                    {
                        if (!forcequiet)
                        {
                            Log.Write("Problems were reported during server files installation.", Colors.Text);
                        }
                    }
                }
            }
        }
    }
}

