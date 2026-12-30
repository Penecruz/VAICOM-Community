-- VAICOM PRO server-side script (Optimized Version)
-- VAICOM GameGUI TRANSPORT Hook V1
-- Original: VAICOMPRO.export.lua
-- Vaicom Discord at https://discord.gg/7c22BHNSCS 

local runtime = ... == "gamegui" and "gamegui" or "legacy"
local lfs = require("lfs")
local modePath = lfs.writedir() .. [[..\VAICOMPRO.transport]]
local mode = "legacy"
local modeFile, modeError, modeCode = io.open(modePath, "r")
if modeFile then
    mode = modeFile:read("*a"):match("^%s*(%a+)%s*$")
    modeFile:close()
    if mode ~= "legacy" and mode ~= "gamegui" then
        log.write("VAICOM", log.ERROR, "Invalid transport selection in " .. modePath)
        return
    end
elseif modeCode ~= 2 then
    log.write("VAICOM", log.ERROR, "Cannot read transport selection: " .. tostring(modeError))
    return
end
if mode ~= runtime then return end

package.path  = package.path..";.\\LuaSocket\\?.lua;" -- use windows path format for LuaSocket due to some picky systems
package.cpath = package.cpath..";.\\LuaSocket\\?.dll;"

local socket = require("socket")
local base = _G
local api = base
if runtime == "gamegui" then api = Export end
if type(api) ~= "table" then
    base.log.write("VAICOM", base.log.ERROR, "GameGUI Export API is unavailable")
    return
end
local LoGetMechInfo, LoGetEngineInfo = api.LoGetMechInfo, api.LoGetEngineInfo
local LoGetSelfData, LoGetVectorVelocity = api.LoGetSelfData, api.LoGetVectorVelocity
local LoGetPayloadInfo, GetDevice = api.LoGetPayloadInfo, api.GetDevice
base.log.write("VAICOM", base.log.INFO, "Selected transport: " .. runtime)

-- Debugging
local DEBUG = false
local function log(msg)
    if DEBUG then
        base.print("[VAICOM] " .. msg)
    end
end

local function safe_tostring(v)
    if v == nil then return "nil" end
    return tostring(v)
end

local function serialize_payload(payload)
    if type(payload) ~= "table" then
        return safe_tostring(payload)
    end

    local parts = {}

    if payload.CurrentWeapon ~= nil then
        table.insert(parts, "CurrentWeapon=" .. safe_tostring(payload.CurrentWeapon))
    end
    if type(payload.Cannon) == "table" then
        if payload.Cannon.shells ~= nil then
            table.insert(parts, "Cannon.shells=" .. safe_tostring(payload.Cannon.shells))
        end
    elseif payload.Cannon ~= nil then
        table.insert(parts, "Cannon=" .. safe_tostring(payload.Cannon))
    end
    if payload.Chaff ~= nil then
        table.insert(parts, "Chaff=" .. safe_tostring(payload.Chaff))
    end
    if payload.Flare ~= nil then
        table.insert(parts, "Flare=" .. safe_tostring(payload.Flare))
    end

    if type(payload.Stations) == "table" then
        local stationParts = {}
        for i, station in ipairs(payload.Stations) do
            if type(station) == "table" then
                local clsid = safe_tostring(station.CLSID)
                local count = safe_tostring(station.count)
                stationParts[#stationParts + 1] = i .. ":" .. clsid .. "x" .. count
            else
                stationParts[#stationParts + 1] = i .. ":" .. safe_tostring(station)
            end
        end
        table.insert(parts, "Stations=" .. table.concat(stationParts, "|"))
    end

    -- Capture any other simple top-level payload fields that may be module-specific
    for k, v in pairs(payload) do
        local key = safe_tostring(k)
        if key ~= "CurrentWeapon" and key ~= "Cannon" and key ~= "Chaff" and key ~= "Flare" and key ~= "Stations" then
            local vt = type(v)
            if vt == "number" or vt == "string" or vt == "boolean" then
                table.insert(parts, key .. "=" .. safe_tostring(v))
            end
        end
    end

        -- Mirror probe path directly: RadioCommandDialogsPanel uses data.pUnit:getDesc().fuelMassMax.
        -- In export, this is exposed through base.vaicom.state.playerunit when available.
        if fuelMassMaxKg == nil and base.vaicom and base.vaicom.state then
            local probeUnit = base.vaicom.state.playerunit
            if probeUnit and type(probeUnit.getDesc) == "function" then
                local okProbeDesc, probeDesc = pcall(probeUnit.getDesc, probeUnit)
                if okProbeDesc and type(probeDesc) == "table" then
                    if fuelMassMaxKg == nil then
                        fuelMassMaxKg = tonumber(probeDesc.fuelMassMax)
                        if fuelMassMaxKg ~= nil then fuelMassMaxSource = "vaicomPlayerUnitDesc" end
                    end
                    if fuelMassMaxKg == nil then
                        fuelMassMaxKg = tonumber(probeDesc.fuelMass)
                        if fuelMassMaxKg ~= nil then fuelMassMaxSource = "vaicomPlayerUnitDescFuelMass" end
                    end
                end
            end
        end

    return table.concat(parts, ";")
end

-- Socket utility function
local function create_udp_socket(address, port, timeout, is_server)
    local sock, err = socket.udp()
    if not sock then error("Cannot create UDP socket: " .. tostring(err)) end
    local ok
    if is_server then
        ok, err = sock:setsockname(address, port)
    else
        ok, err = sock:setpeername(address, port)
    end
    if ok then ok, err = sock:settimeout(timeout) end
    if not ok then
        local closed, closeError = sock:close()
        if not closed then base.log.write("VAICOM", base.log.ERROR, "Cannot close failed UDP socket: " .. tostring(closeError)) end
        error("Cannot configure UDP socket: " .. tostring(err))
    end
    return sock
end

local vaicom = {}
if runtime == "legacy" then base.vaicom = vaicom end

vaicom.config = {
    sendtoradio = { address = "127.0.0.1", port = 33334, timeout = 0 },
    receivefromclient = { address = "*", port = 33491, timeout = 0 },
    sendtoclient = { address = "127.0.0.1", port = 33492, timeout = 0 },
    beaconclose = "missiondata.update.beacon.unlock",
    ah64stateprefix = "missiondata.update.ah64state",
    ownshipprefix = "missiondata.update.ownship",
    avbusprefix = "missiondata.update.avbus"
}

vaicom.insert = {

    probe = {
        enabled = true,
        debugenabled = false,
        intervalSeconds = 0.1,
        lastPoll = 0,
        lastState = nil,
        lastAh64State = nil,
        lastAh64StatePoll = 0,
        intervalAh64StateSeconds = 3,
        lastFuelMassMaxKg = nil,
        lastOwnshipState = nil,
        logfile = nil,
        keylogfile = nil,
        statusfile = nil,
        loggedKeys = {},
    },

    ClassifyPayloadWeapons = function(self, payload)
        local gun = false
        local rockets = false
        local missiles = false

        local function contains_any_token(value, tokens, depth)
            depth = depth or 0
            if depth > 3 then return false end

            local vt = type(value)
            if vt == "string" then
                local text = string.upper(value)
                for _, token in ipairs(tokens) do
                    if string.find(text, token, 1, true) then
                        return true
                    end
                end
                return false
            end

            if vt == "table" then
                for k, v in pairs(value) do
                    if contains_any_token(k, tokens, depth + 1) or contains_any_token(v, tokens, depth + 1) then
                        return true
                    end
                end
            end

            return false
        end

        local function is_rocket_clsid(clsid)
            return string.find(clsid, "M261", 1, true)
                or string.find(clsid, "HYDRA", 1, true)
                or string.find(clsid, "APKWS", 1, true)
        end

        local function is_missile_clsid(clsid)
            return string.find(clsid, "AGM_114", 1, true)
                or string.find(clsid, "HELLFIRE", 1, true)
                or clsid == "{88D18A5E-99C8-4B04-B40B-1C02F2018B6E}"
        end

        local function is_guid_clsid(clsid)
            return string.find(clsid, "{", 1, true)
                and string.find(clsid, "}", 1, true)
                and string.find(clsid, "-", 1, true)
        end

        if type(payload) ~= "table" then
            return gun, rockets, missiles
        end

        if type(payload.Cannon) == "table" then
            local shells = tonumber(payload.Cannon.shells) or 0
            gun = shells > 0
        end

        if type(payload.Stations) == "table" then
            for _, station in ipairs(payload.Stations) do
                if type(station) == "table" then
                    local count = tonumber(station.count) or 0
                    if count > 0 then
                        local clsid = string.upper(safe_tostring(station.CLSID))
                        local hasRocketToken = contains_any_token(station, {"M261", "HYDRA", "APKWS", "ROCKET"})
                        local hasMissileToken = contains_any_token(station, {"AGM_114", "HELLFIRE", "MISSILE"})
                        local hasNonWeaponToken = contains_any_token(station, {"EFT", "FUEL", "TANK", "IAFS", "EMPTY"})

                        if is_missile_clsid(clsid) or hasMissileToken then
                            missiles = true
                        end

                        if is_rocket_clsid(clsid) or hasRocketToken then
                            rockets = true
                        end

                        if not missiles and not rockets and is_guid_clsid(clsid) and not hasNonWeaponToken then
                            missiles = true
                        end
                    end
                end
            end
        end

        return gun, rockets, missiles
    end,

    DetectOnGroundState = function(self)
        -- Detect if the aircraft is on the ground based on the landing gear rod positions
        -- When weight-on-wheel the rod positions are less than 0.
        if type(LoGetMechInfo) == "function" then
            local ok, mechInfo = pcall(LoGetMechInfo)
            if ok and type(mechInfo) == "table" then
                local gear = mechInfo["gear"]
                if type(gear) == "table" then
                    local left = gear["main"]["left"]["rod"]
                    local right = gear["main"]["right"]["rod"]

                    return left ~= 0 or right ~= 0
                end
            end
        end

        return false
    end,

    GetEngineRPMs = function(self)
        if type(LoGetEngineInfo) == "function" then
            local ok, engineInfo = pcall(LoGetEngineInfo)
            if ok and type(engineInfo) == "table" then
                local rpm = engineInfo["RPM"]
                if type(rpm) == "table" then
                    local left = rpm["left"]
                    local right = rpm["right"]

                    return math.floor(left), math.floor(right)
                end
            end
        end

        return 0, 0
    end,

    SendAh64StateUpdate = function(self, payload)
        if not vaicom.sendtoclient then return end

        local gun, rockets, missiles = self:ClassifyPayloadWeapons(payload)
        local apu = payload.apu
        local cmwsArmed = payload.cmwsArmed
        local cmwsBypass = payload.cmwsBypass
        local navigationLights = payload.navigationLights
        local formationLights = payload.formationLights
        local antiCollisionLights = payload.antiCollisionLights
        local wow = self:DetectOnGroundState()
        local leftRPM, rightRPM = self:GetEngineRPMs()

        local msg = string.format(
            "%s;gun=%d;rockets=%d;missiles=%d;wow=%d;rpmL=%d;rpmR=%d;apu=%d;cmwsArmed=%d;cmwsBypass=%d;navigationLights=%d;formationLights=%d;antiCollisionLights=%d",
            vaicom.config.ah64stateprefix,
            gun and 1 or 0,
            rockets and 1 or 0,
            missiles and 1 or 0,
            wow and 1 or 0,
            leftRPM,
            rightRPM,
            apu,
            cmwsArmed,
            cmwsBypass,
            navigationLights,
            formationLights,
            antiCollisionLights
        )

        local now = socket.gettime()
        -- Skip sending update if state hasn't changed and interval hasn't elapsed
        if msg == self.probe.lastAh64State and (now - self.probe.lastAh64StatePoll < self.probe.intervalAh64StateSeconds) then
            return
        end
        
        self.probe.lastAh64State = msg
        self.probe.lastAh64StatePoll = now

        pcall(function() vaicom.sendtoclient:send(msg) end)
    end,

    SendOwnshipStateUpdate = function(self) -- GPS simulation for VAICOM, fast position updates to ownship position with heading.
        if not vaicom.sendtoclient then return end

        local x = nil
        local y = nil
        local z = nil
        local hdg = nil
        local gs_ms = nil

        if type(LoGetSelfData) == "function" then
            local ok, selfData = pcall(LoGetSelfData)
            if ok and type(selfData) == "table" then
                if type(selfData.Position) == "table" then
                    x = tonumber(selfData.Position.x)
                    y = tonumber(selfData.Position.y)
                    z = tonumber(selfData.Position.z)
                    hdg = tonumber(selfData.Heading)
                end

                if type(selfData.Velocity) == "table" then
                    local vx = tonumber(selfData.Velocity.x)
                    local vz = tonumber(selfData.Velocity.z)
                    if vx ~= nil and vz ~= nil then
                        gs_ms = math.sqrt((vx * vx) + (vz * vz))
                    end
                end

                if gs_ms == nil then
                    local speedCandidate = tonumber(selfData.Speed)
                    if speedCandidate ~= nil then
                        gs_ms = math.abs(speedCandidate)
                    end
                end
            end
        end

        if gs_ms == nil and type(LoGetVectorVelocity) == "function" then
            local okVel, vel = pcall(LoGetVectorVelocity)
            if okVel and type(vel) == "table" then
                local vx = tonumber(vel.x)
                local vz = tonumber(vel.z)
                if vx ~= nil and vz ~= nil then
                    gs_ms = math.sqrt((vx * vx) + (vz * vz))
                end
            end
        end

        local positionFresh = x ~= nil and y ~= nil and z ~= nil
        local cachedOwnship = self.probe and self.probe.lastOwnshipState or nil
        if not positionFresh then
            if type(cachedOwnship) == "table" then
                x = tonumber(cachedOwnship.x)
                y = tonumber(cachedOwnship.y)
                z = tonumber(cachedOwnship.z)
            end
        end

        if hdg == nil and type(cachedOwnship) == "table" then
            hdg = tonumber(cachedOwnship.hdg)
        end

        if gs_ms == nil and type(cachedOwnship) == "table" then
            gs_ms = tonumber(cachedOwnship.gs_ms)
        end

        if x == nil or y == nil or z == nil then
            return
        end

        if self.probe then
            self.probe.lastOwnshipState = {
                x = x,
                y = y,
                z = z,
                hdg = hdg,
                gs_ms = gs_ms,
            }
        end

        local parts = {
            vaicom.config.ownshipprefix,
            string.format("x=%.3f", x),
            string.format("y=%.3f", y),
            string.format("z=%.3f", z),
            "position_fresh=" .. (positionFresh and "1" or "0"),
        }

        if hdg ~= nil then
            table.insert(parts, string.format("hdg=%.3f", hdg)) -- Heading is reported in radians, as per DCS API, converted to degrees upstream in the EFB.
        end

        if gs_ms ~= nil and gs_ms == gs_ms then
            table.insert(parts, string.format("gs_ms=%.3f", math.max(0, gs_ms)))
        end

        local msg = table.concat(parts, ";")

        pcall(function() vaicom.sendtoclient:send(msg) end)
    end,

    SendAvBusStateUpdate = function(self) -- Fast avionics bus simulation for FLT PLN live fuel data.
        if not vaicom.sendtoclient then return end

        local fuelFraction = nil
        local fuelInternalRatio = nil
        local fuelExternalRatio = nil
        local fuelTotalRatio = nil
        local fuelMassMaxKg = nil
        local fuelMassMaxSource = "none"
        local avModuleName = ""
        local payloadFuelMassKg = nil
        local wow = self:DetectOnGroundState() and 1 or 0

        if type(LoGetEngineInfo) == "function" then
            local okEngine, engineInfo = pcall(LoGetEngineInfo)
            if okEngine and type(engineInfo) == "table" then
                fuelInternalRatio = tonumber(engineInfo.fuel_internal)
                fuelExternalRatio = tonumber(engineInfo.fuel_external)
                fuelTotalRatio = tonumber(engineInfo.fuel_total)
                if fuelTotalRatio == nil and (fuelInternalRatio ~= nil or fuelExternalRatio ~= nil) then
                    fuelTotalRatio = (fuelInternalRatio or 0) + (fuelExternalRatio or 0)
                end
            end
        end

        if fuelFraction == nil and fuelInternalRatio ~= nil then
            fuelFraction = fuelInternalRatio
        elseif fuelFraction == nil and fuelTotalRatio ~= nil then
            fuelFraction = fuelTotalRatio
        end

        local selfData = nil
        if type(LoGetSelfData) == "function" then
            local okSelf, loadedSelfData = pcall(LoGetSelfData)
            if okSelf then
                selfData = loadedSelfData
                avModuleName = safe_tostring(selfData and selfData.Name or "")
            end
            if okSelf and type(selfData) == "table" and type(selfData.Desc) == "table" then
                if fuelMassMaxKg == nil then
                    fuelMassMaxKg = tonumber(selfData.Desc.fuelMassMax)
                    if fuelMassMaxKg ~= nil then fuelMassMaxSource = "selfDesc" end
                end
                if fuelMassMaxKg == nil and type(selfData.Desc.attributes) == "table" then
                    fuelMassMaxKg = tonumber(selfData.Desc.attributes.fuelMassMax)
                    if fuelMassMaxKg ~= nil then fuelMassMaxSource = "selfDescAttr" end
                end
                if fuelMassMaxKg == nil then
                    fuelMassMaxKg = tonumber(selfData.Desc.fuelMass)
                    if fuelMassMaxKg ~= nil then fuelMassMaxSource = "selfDescFuelMass" end
                end
            end
            if not okSelf then
                selfData = nil
            end
        end

        -- Some modules expose reliable max fuel only via Unit:getDesc() (probe path),
        -- so mirror that lookup here when available.
        if fuelMassMaxKg == nil and type(Unit) == "table" and type(Unit.getByName) == "function" then
            local unitName = nil
            if type(selfData) == "table" then
                unitName = selfData.UnitName or selfData.Name
            end
            if unitName ~= nil and unitName ~= "" then
                local okUnit, unitObj = pcall(Unit.getByName, unitName)
                if okUnit and unitObj and type(unitObj.getDesc) == "function" then
                    local okDesc, desc = pcall(unitObj.getDesc, unitObj)
                    if okDesc and type(desc) == "table" then
                        if fuelMassMaxKg == nil then
                            fuelMassMaxKg = tonumber(desc.fuelMassMax)
                            if fuelMassMaxKg ~= nil then fuelMassMaxSource = "unitDesc" end
                        end
                        if fuelMassMaxKg == nil then
                            fuelMassMaxKg = tonumber(desc.fuelMass)
                            if fuelMassMaxKg ~= nil then fuelMassMaxSource = "unitDescFuelMass" end
                        end
                    end
                end
            end
        end

        -- Intentionally avoid LoGetWorldObjects("self") as not useful in that context, misunderstanding on my part.
        -- export-side fallback not worth it as primary seems reliable; rely on lower-cost option plus cached last value 1/min.

        if type(LoGetPayloadInfo) == "function" then
            local okPayload, payloadInfo = pcall(LoGetPayloadInfo)
            if okPayload and type(payloadInfo) == "table" then
                payloadFuelMassKg = tonumber(payloadInfo.fuel)
            end
        end

        -- When Export-side descriptors do not expose fuelMassMax on some modules/states,
        -- derive internal capacity from payload mass and normalized fuel fraction.
        if fuelMassMaxKg == nil and payloadFuelMassKg ~= nil and fuelFraction ~= nil and fuelFraction > 0 then
            fuelMassMaxKg = payloadFuelMassKg / fuelFraction
            if fuelMassMaxKg ~= nil then fuelMassMaxSource = "payloadDerived" end
        end

        if fuelMassMaxKg == nil and self.probe and self.probe.lastFuelMassMaxKg ~= nil then
            fuelMassMaxKg = tonumber(self.probe.lastFuelMassMaxKg)
            if fuelMassMaxKg ~= nil then fuelMassMaxSource = "cached" end
        end

        if fuelMassMaxKg == nil and type(selfData) == "table" then
            local moduleName = safe_tostring(selfData.Name)
            local fallbackFuelMassByModule = {
                ["FA-18C_hornet"] = 4900,
                ["F/A-18C"] = 4900,
                ["FA18C"] = 4900,
            }
            fuelMassMaxKg = tonumber(fallbackFuelMassByModule[moduleName])
            if fuelMassMaxKg ~= nil then fuelMassMaxSource = "moduleFallback" end
        end

        if fuelMassMaxKg == nil and avModuleName ~= "" then
            local moduleUpper = string.upper(avModuleName)
            if string.find(moduleUpper, "18C", 1, true) ~= nil or string.find(moduleUpper, "HORNET", 1, true) ~= nil then
                fuelMassMaxKg = 4900
                fuelMassMaxSource = "moduleFallbackPattern"
            end
        end

        if fuelMassMaxKg ~= nil and fuelMassMaxKg > 0 and self.probe then
            self.probe.lastFuelMassMaxKg = fuelMassMaxKg
        end

        local totalFuelKg = nil
        local internalFuelKg = nil
        local externalFuelKg = nil

        if payloadFuelMassKg ~= nil then
            totalFuelKg = math.max(0, payloadFuelMassKg)
        elseif fuelMassMaxKg ~= nil and fuelFraction ~= nil then
            totalFuelKg = math.max(0, fuelFraction * fuelMassMaxKg)
        end

        if totalFuelKg ~= nil and fuelMassMaxKg ~= nil then
            internalFuelKg = math.min(totalFuelKg, fuelMassMaxKg)
            externalFuelKg = math.max(0, totalFuelKg - fuelMassMaxKg)
        end

        local kgToLbs = 2.20462262185
        local totalFuelLbs = totalFuelKg and (totalFuelKg * kgToLbs) or nil
        local internalFuelLbs = internalFuelKg and (internalFuelKg * kgToLbs) or nil
        local externalFuelLbs = externalFuelKg and (externalFuelKg * kgToLbs) or nil

        local hasFuel = totalFuelKg ~= nil and internalFuelKg ~= nil and externalFuelKg ~= nil
        local busState = hasFuel and "LIVE" or "DEGRADED"
        local hasFuelReason = "ok"
        if not hasFuel then
            if fuelFraction == nil then
                hasFuelReason = "missingFuelFraction"
            elseif fuelMassMaxKg == nil then
                hasFuelReason = "missingFuelMassMaxKg"
            elseif totalFuelKg == nil then
                hasFuelReason = "missingTotalFuelKg"
            elseif internalFuelKg == nil or externalFuelKg == nil then
                hasFuelReason = "missingSplitFuel"
            else
                hasFuelReason = "unknown"
            end
        end

        local parts = {
            vaicom.config.avbusprefix,
            string.format("state=%s", busState),
            string.format("wow=%d", wow),
            string.format("hasFuel=%d", hasFuel and 1 or 0),
            string.format("fuelMassMaxSource=%s", safe_tostring(fuelMassMaxSource)),
            string.format("hasFuelReason=%s", safe_tostring(hasFuelReason)),
        }

        if fuelFraction ~= nil then
            table.insert(parts, string.format("fuelFraction=%.6f", fuelFraction))
        end
        if fuelMassMaxKg ~= nil then
            table.insert(parts, string.format("fuelMassMaxKg=%.3f", fuelMassMaxKg))
        end
        table.insert(parts, string.format("avModule=%s", safe_tostring(avModuleName)))
        if payloadFuelMassKg ~= nil then
            table.insert(parts, string.format("payloadFuelKg=%.3f", payloadFuelMassKg))
        end
        if fuelInternalRatio ~= nil then
            table.insert(parts, string.format("engineFuelInternal=%.6f", fuelInternalRatio))
        end
        if fuelExternalRatio ~= nil then
            table.insert(parts, string.format("engineFuelExternal=%.6f", fuelExternalRatio))
        end
        if fuelTotalRatio ~= nil then
            table.insert(parts, string.format("engineFuelTotal=%.6f", fuelTotalRatio))
        end

        if totalFuelKg ~= nil then
            table.insert(parts, string.format("totalFuelKg=%.3f", totalFuelKg))
        end
        if totalFuelLbs ~= nil then
            table.insert(parts, string.format("totalFuelLbs=%.1f", totalFuelLbs))
        end
        if internalFuelKg ~= nil then
            table.insert(parts, string.format("internalFuelKg=%.3f", internalFuelKg))
        end
        if internalFuelLbs ~= nil then
            table.insert(parts, string.format("internalFuelLbs=%.1f", internalFuelLbs))
        end
        if externalFuelKg ~= nil then
            table.insert(parts, string.format("externalFuelKg=%.3f", externalFuelKg))
        end
        if externalFuelLbs ~= nil then
            table.insert(parts, string.format("externalFuelLbs=%.1f", externalFuelLbs))
        end

        local msg = table.concat(parts, ";")
        pcall(function() vaicom.sendtoclient:send(msg) end)
    end,

    WriteProbeStatus = function(self, msg)
        if self.probe and self.probe.statusfile then
            self.probe.statusfile:write(string.format("%.3f;%s\n", socket.gettime(), safe_tostring(msg)))
            self.probe.statusfile:flush()
        end
    end,

    IsProbeFileLoggingEnabled = function(self)
        return self.probe and self.probe.debugenabled == true
    end,

    UpdateProbeDebugFromClientMessage = function(self, raw)
        if type(raw) ~= "string" then
            return
        end

        local enabled = nil
        if string.find(raw, '"debug"%s*:%s*true') then
            enabled = true
        elseif string.find(raw, '"debug"%s*:%s*false') then
            enabled = false
        end

        if enabled == nil then
            return
        end

        if self.probe.debugenabled ~= enabled then
            self.probe.debugenabled = enabled
            if not enabled then
                self:CloseProbe()
            end
        end
    end,

    EnsureProbeFiles = function(self, enableFileLogging)
        if not enableFileLogging then
            self:CloseProbe()
            return
        end

        if self.probe.logfile and self.probe.keylogfile and self.probe.statusfile then
            return
        end

        local ok, lfs = pcall(require, "lfs")
        if not ok or not lfs or type(lfs.writedir) ~= "function" then
            log("Probe init failed: lfs.writedir unavailable")
            return
        end

        if not self.probe.statusfile then
            local statusPath = lfs.writedir() .. [[Logs\VAICOM_AH64D_ExportProbe_Status.csv]]
            local sf = io.open(statusPath, "a")
            if sf then
                self.probe.statusfile = sf
                self:WriteProbeStatus("InitProbe")
            end
        end

        if not self.probe.logfile then
            local path = lfs.writedir() .. [[Logs\VAICOM_AH64D_ExportProbe.csv]]
            local f, err = io.open(path, "a")
            if not f then
                log("Probe init failed: " .. safe_tostring(err))
                self:WriteProbeStatus("Main log open failed: " .. safe_tostring(err))
                return
            end

            self.probe.logfile = f
            self.probe.logfile:write("time;module;unit;payload\n")
            self.probe.logfile:flush()
        end

        if not self.probe.keylogfile then
            local keyPath = lfs.writedir() .. [[Logs\VAICOM_AH64D_ExportProbe_Keys.csv]]
            local kf, kerr = io.open(keyPath, "a")
            if not kf then
                log("Probe key file init failed: " .. safe_tostring(kerr))
                self:WriteProbeStatus("Key log open failed: " .. safe_tostring(kerr))
            else
                self.probe.keylogfile = kf
                self.probe.keylogfile:write("time;module;key;type\n")
                self.probe.keylogfile:flush()
                self:WriteProbeStatus("Key log open OK")
            end
        end

        if self.probe.logfile then
            self:WriteProbeStatus("Main log open OK")
        end
    end,

    InitProbe = function(self)
        if not self.probe.enabled then return end
        self:EnsureProbeFiles(self:IsProbeFileLoggingEnabled())
    end,

    LogPayloadKey = function(self, key, valuetype)
        if not self.probe.keylogfile then return end
        if self.probe.loggedKeys[key] then return end
        self.probe.loggedKeys[key] = true
        self.probe.keylogfile:write(string.format("%.3f;AH-64D;%s;%s\n", socket.gettime(), key, valuetype))
        self.probe.keylogfile:flush()
    end,

    RegisterPayloadSchema = function(self, payload)
        if type(payload) ~= "table" then return end

        for k, v in pairs(payload) do
            local key = safe_tostring(k)
            local vt = type(v)
            self:LogPayloadKey("payload." .. key, vt)

            if key == "Stations" and vt == "table" then
                for _, station in ipairs(v) do
                    if type(station) == "table" then
                        for sk, sv in pairs(station) do
                            self:LogPayloadKey("payload.Stations." .. safe_tostring(sk), type(sv))
                        end
                    end
                end
            elseif vt == "table" then
                for sk, sv in pairs(v) do
                    if type(sk) == "string" or type(sk) == "number" then
                        local nested = "payload." .. key .. "." .. safe_tostring(sk)
                        self:LogPayloadKey(nested, type(sv))
                    end
                end
            end
        end
    end,

    BuildProbeSnapshot = function(self)
        local moduleName = ""
        local unitName = ""
        local payloadText = ""
        local payloadTable = nil

        if type(LoGetSelfData) == "function" then
            local ok, selfData = pcall(LoGetSelfData)
            if ok and type(selfData) == "table" then
                moduleName = safe_tostring(selfData.Name)
                unitName = safe_tostring(selfData.UnitName)
            end
        end

        if type(LoGetPayloadInfo) == "function" then
            local ok, payload = pcall(LoGetPayloadInfo)
            if ok then
                payloadTable = payload
                self:RegisterPayloadSchema(payload)
                payloadText = serialize_payload(payload)
            end
        end

        return moduleName, unitName, payloadText, payloadTable
    end,

    PollProbe = function(self)
        if not self.probe.enabled then return end

        local enableFileLogging = self:IsProbeFileLoggingEnabled()
        self:EnsureProbeFiles(enableFileLogging)

        local now = socket.gettime()
        if (now - self.probe.lastPoll) < self.probe.intervalSeconds then
            return
        end
        self.probe.lastPoll = now

        local moduleName, unitName, payloadText, payloadTable = self:BuildProbeSnapshot()
        local isAh64 = string.find(moduleName or "", "AH-64D", 1, true) ~= nil

        if isAh64 then
            local device = type(GetDevice) == "function" and GetDevice(0) or nil
            if not device or not payloadTable then
                if not self.probe.ah64DataMissing then
                    base.log.write("VAICOM", base.log.ERROR, "AH-64 cockpit device or payload unavailable")
                    self.probe.ah64DataMissing = true
                end
                self:SendOwnshipStateUpdate()
                self:SendAvBusStateUpdate()
                return
            end
            self.probe.ah64DataMissing = false
            -- Get the current indicator light for the APU
            local apu = device:get_argument_value(406) -- 0=off, 1=on
            -- Get CMWS switch positions
            local cmwsArmed = device:get_argument_value(614)
			local cmwsBypass = device:get_argument_value(616)
            -- Get exterior lights positions
            local navigationLights = device:get_argument_value(326) -- -1=dim, 0=off, 1=bright
            local antiCollisionLights = device:get_argument_value(332) -- -1=red, 0=off, 1=white
            local formationLights = device:get_argument_value(329) -- 0=off, 1=on
            payloadTable.apu = apu
            payloadTable.cmwsArmed = cmwsArmed
            payloadTable.cmwsBypass = cmwsBypass
            payloadTable.navigationLights = navigationLights
            payloadTable.antiCollisionLights = antiCollisionLights
            payloadTable.formationLights = formationLights

            self:SendAh64StateUpdate(payloadTable)
        end

        self:SendOwnshipStateUpdate()
        self:SendAvBusStateUpdate()

        local state = moduleName .. ";" .. unitName .. ";" .. payloadText
        if enableFileLogging and self.probe.logfile and state ~= self.probe.lastState then
            self.probe.lastState = state
            self.probe.logfile:write(string.format("%.3f;%s\n", now, state))
            self.probe.logfile:flush()
        end
    end,

    CloseProbe = function(self)
        if self.probe and self.probe.logfile then
            pcall(function() self.probe.logfile:close() end)
            self.probe.logfile = nil
        end
        if self.probe and self.probe.keylogfile then
            pcall(function() self.probe.keylogfile:close() end)
            self.probe.keylogfile = nil
        end
        if self.probe and self.probe.statusfile then
            pcall(function() self.probe.statusfile:close() end)
            self.probe.statusfile = nil
        end
    end,

    Start = function(self)
        if vaicom.ownerLock then return end
        local owner, ownerError = socket.tcp()
        if not owner then error("Cannot create transport lock: " .. tostring(ownerError)) end
        vaicom.ownerLock = owner
        local bound, bindError = owner:bind("127.0.0.1", 33493)
        if not bound then error("Cannot acquire transport lock on 127.0.0.1:33493: " .. tostring(bindError)) end
        local listening, listenError = owner:listen(1)
        if not listening then error("Cannot hold transport lock: " .. tostring(listenError)) end
        log("Initializing sockets")
        vaicom.sendtoradio = create_udp_socket(
            vaicom.config.sendtoradio.address,
            vaicom.config.sendtoradio.port,
            vaicom.config.sendtoradio.timeout,
            false
        )

        -- The port can still be held by the previous mission for a few seconds.
        -- We set up a pending state for retries to run instead of aborting.
        vaicom.receiveRetries = 0
        vaicom.receiveNextTry = 0
        vaicom.receivePending = false
        local receiveOk = pcall(function()
            vaicom.receivefromclient = create_udp_socket(
                vaicom.config.receivefromclient.address,
                vaicom.config.receivefromclient.port,
                vaicom.config.receivefromclient.timeout,
                true
            )
        end)
        if not receiveOk then
            vaicom.receivePending = true
            base.log.write("VAICOM", base.log.ERROR, "Transport receive port unavailable; retrying")
        end

        vaicom.sendtoclient = create_udp_socket(
            vaicom.config.sendtoclient.address,
            vaicom.config.sendtoclient.port,
            vaicom.config.sendtoclient.timeout,
            false
        )

        self:InitProbe()
    end,

    BeforeNextFrame = function(self)
        self:PollProbe()

        -- If the receiving server socket is pending, retry every 0.5 seconds
        -- retry until successful or until 360 retries (about 3 minutes)
        if vaicom.receivePending then
            local now = socket.gettime()
            if now >= vaicom.receiveNextTry then
                vaicom.receiveNextTry = now + 0.5
                vaicom.receiveRetries = vaicom.receiveRetries + 1
                local ok, err = pcall(function()
                    vaicom.receivefromclient = create_udp_socket(
                        vaicom.config.receivefromclient.address,
                        vaicom.config.receivefromclient.port,
                        vaicom.config.receivefromclient.timeout,
                        true
                    )
                end)
                if ok then
                    vaicom.receivePending = false
                    base.log.write("VAICOM", base.log.INFO, "receiving server listening after " .. vaicom.receiveRetries .. " retries")
                elseif vaicom.receiveRetries >= 360 then
                    vaicom.receivePending = false
                    -- socket.try raises a table, not a string so get the actual error message
                    local msg = type(err) == "table" and tostring(err[1] or err.message or err) or tostring(err)
                    base.log.write("VAICOM", base.log.ERROR, "receiver server gave up after " .. vaicom.receiveRetries .. " retries: " .. msg)
                end
            end
        end

        if vaicom.receivefromclient then
            local newdata, err = vaicom.receivefromclient:receive()
            if newdata then
                self:UpdateProbeDebugFromClientMessage(newdata)
                log("Received data from client: " .. newdata)

                -- Check if the message is a WSO command
                if string.find(newdata, "wMsgWSO_") then
                    log("Forwarding WSO command to DCS: " .. newdata)
                end

                -- Check if the message is an hb_send_proxy command
                if string.find(newdata, "hb_send_proxy") then
                    log("Forwarding hb_send_proxy command to DCS: " .. newdata)
                end

                -- Forward the command to the backend
                local ok, send_err = vaicom.sendtoradio:send(newdata)
                if not ok then
                    log("Failed to send to radio: " .. tostring(send_err))
                end
            elseif err ~= "timeout" then
                log("Error receiving data from client: " .. tostring(err))
            end
        end
    end,

    AfterNextFrame = function(self)
        -- Reserved for future use
    end,

    Stop = function(self)
        log("Stopping sockets")

        self:CloseProbe()

        -- Send beacon close message to the client
        if vaicom.sendtoclient then
            local ok, err = pcall(function()
                vaicom.sendtoclient:send(vaicom.config.beaconclose)
            end)
            if not ok then
                log("Error sending beacon close message: " .. tostring(err))
            end
        end

        -- Close all sockets
        for _, sock in ipairs({"sendtoradio", "receivefromclient", "sendtoclient", "ownerLock"}) do
            if vaicom[sock] then
                local ok, err = pcall(function() socket.try(vaicom[sock]:close()) end)
                if not ok then
                    base.log.write("VAICOM", base.log.ERROR, "Error closing socket " .. sock .. ": " .. tostring(err))
                end
                vaicom[sock] = nil
            end
        end
    end
}

if runtime == "gamegui" then return vaicom.insert end

-- Keep other export hooks running if this transport fails.
local legacyRunning = false
local function append_export_hook(hook_name, fn)
    local existing = _G[hook_name]
    _G[hook_name] = function(...)
        local ok, err = pcall(fn, vaicom.insert)
        if not ok then
            base.log.write("VAICOM", base.log.ERROR, hook_name .. " failed: " .. tostring(err))
            legacyRunning = false
            local cleaned, cleanupError = pcall(vaicom.insert.Stop, vaicom.insert)
            if not cleaned then base.log.write("VAICOM", base.log.ERROR, "Transport cleanup failed: " .. tostring(cleanupError)) end
        end
        if existing then existing(...) end
    end
end

append_export_hook("LuaExportStart", function(self) self:Start(); legacyRunning = true end)
append_export_hook("LuaExportBeforeNextFrame", function(self) if legacyRunning then self:BeforeNextFrame() end end)
append_export_hook("LuaExportAfterNextFrame", function(self) if legacyRunning then self:AfterNextFrame() end end)
append_export_hook("LuaExportStop", function(self) if legacyRunning then legacyRunning = false; self:Stop() end end)