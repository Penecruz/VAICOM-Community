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

DCS.setUserCallbacks(callbacks)
