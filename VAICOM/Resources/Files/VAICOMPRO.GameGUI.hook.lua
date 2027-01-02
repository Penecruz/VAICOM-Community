-- VAICOM experimental transport pipe without the need for hooking at export.lua
-- Thanks to the guys @SRS for the idea of bypassing the export.lua hook and using the GameGUI transport directly.
local function report(message)
    log.write("VAICOM", log.ERROR, "GameGUI transport: " .. tostring(message))
end

local transport
local running = false
local callbacks = {}

function callbacks.onSimulationStart() -- when the env actually starts
    if running then return end
    local loaded, result = pcall(function()
        local lfs = require("lfs")
        local path = lfs.writedir() .. [[Scripts\VAICOMPRO\VAICOMPRO.export.lua]]
        local chunk, err = loadfile(path)
        if not chunk then error(err) end
        return chunk("gamegui")
    end)
    if not loaded then report("load failed: " .. tostring(result)); return end
    transport = result
    if not transport then return end
    local started, err = pcall(transport.Start, transport)
    if not started then
        report("start failed: " .. tostring(err))
        local stopped, stopError = pcall(transport.Stop, transport)
        if not stopped then report("cleanup failed: " .. tostring(stopError)) end
        return
    end
    running = true -- good start uses this pipe and disregards the legacy pipe.
    log.write("VAICOM", log.INFO, "GameGUI transport started")
end

function callbacks.onSimulationFrame()
    if not running then return end
    local success, err = pcall(transport.BeforeNextFrame, transport)
    if not success then
        report("frame failed; transport stopped: " .. tostring(err))
        callbacks.onSimulationStop()
    end
end

function callbacks.onSimulationStop()
    if not running then return end
    running = false -- on shutdown stop to release vaicom from the module.
    local stopped, err = pcall(transport.Stop, transport)
    if not stopped then report("stop failed: " .. tostring(err)) end
    log.write("VAICOM", log.INFO, "GameGUI transport stopped")
end

-- Moose Airboss shows each pilot their own debrief on screen, so grades need no mission script changes.
do
    local sender

    local function send(payload)
        if not sender then
            if not string.find(package.path, ".\\LuaSocket\\?.lua", 1, true) then
                package.path = package.path .. ";.\\LuaSocket\\?.lua;"
            end
            if not string.find(package.cpath, ".\\LuaSocket\\?.dll", 1, true) then
                package.cpath = package.cpath .. ";.\\LuaSocket\\?.dll;"
            end
            local udp = assert(require("socket").udp())
            assert(udp:setpeername("127.0.0.1", 33492))
            udp:settimeout(0)
            sender = udp
        end
        assert(sender:send("vaicom.lso.probe " .. net.lua2json(payload)))
    end

    -- Returns nothing so DCS and other hooks still handle the message.
    function callbacks.onTriggerMessage(message)
        local ok, err = pcall(function()
            local text = tostring(message)
            -- Only the final debrief, e.g. "LSO: OK 4.0 PT - (F)X  3-wire" or "LSO: WOFD n/a PT - Foul deck".
            if not (string.find(text, "^LSO: [^\n]- %-?%d+%.%d PT %- ") or string.find(text, "^LSO: [^\n]- n/a PT %- ")) then return end
            send({ event = "moose_grade", attribution = "local_player", comment = string.sub(text, 1, 1500) })
        end)
        if not ok then report("LSO grade capture failed: " .. tostring(err)) end
    end
end

DCS.setUserCallbacks(callbacks)
