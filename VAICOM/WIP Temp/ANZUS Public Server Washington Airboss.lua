-- Airboss script for USS george Washington patroling Near Guam
-- Create AIRBOSS object.
AirbossTED=AIRBOSS:New("USS George Washington")

--Set Carrier Options
AirbossTED:SetTACAN(73, "X", "WTN")
AirbossTED:SetICLS(11, "WTX")
AirbossTED:SetRadioUnitName("RR Helo2")
AirbossTED:SetMarshalRadio(124)
AirbossTED:SetLSORadio(225)
AirbossTED:SetPatrolAdInfinitum(true)
AirbossTED:SetMPWireCorrection(12)

-- Set folder of airboss sound files within miz file.
AirbossTED:SetSoundfilesFolder("Airboss Soundfiles 2/")
--Set Marshal voice to Gabrielle and LSO to Raynor.
AirbossTED:SetVoiceOversLSOByRaynor()
AirbossTED:SetVoiceOversMarshalByGabriella()

-- Single carrier menu optimization.
AirbossTED:SetMenuSingleCarrier()
AirbossTED:SetDefaultPlayerSkill("Naval Aviator")
AirbossTED:SetMaxSectionSize(4)
-- AI groups explicitly excluded from handling by the Airboss
local CarrierExcludeSet=SET_GROUP:New():FilterPrefixes({"BEW-E2D", "Texaco"}):FilterStart()
AirbossTED:SetExcludeAI(CarrierExcludeSet)

-- Skipper menu.
AirbossTED:SetMenuRecovery(30, 25, false)

-- Remove landed AI planes from flight deck.
AirbossTED:SetDespawnOnEngineShutdown()

-- Load all saved player grades from your "Saved Games\DCS" folder (if lfs was desanitized).
AirbossTED:Load()

-- Automatically save player results to your "Saved Games\DCS" folder each time a player get a final grade from the LSO.
AirbossTED:SetAutoSave()

-- Enable trap sheet.
AirbossTED:SetTrapSheet()


function AirbossTED:OnAfterLSOGrade(from, event, to, playerData, myGrade)
    
    local player_name = playerData.name
	
    player_name = player_name:gsub('[%p]', '')
    trapsheet = "AIRBOSS-Washington-trapsheet-" .. player_name
    
    AirbossTED:SetTrapSheet(nil, trapsheet)
    
    self:_SaveTrapSheet(playerData, myGrade)

    msg = {}
    msg.command = "onMissionEvent"
    msg.eventName = "S_EVENT_AIRBOSS"
    msg.initiator = {}
    msg.initiator.name = playerData.name
    msg.place = {}
    msg.place.name = myGrade.carriername
    msg.points = myGrade.points
    msg.grade = myGrade.grade
    msg.details = myGrade.details
	msg.case = myGrade.case
    msg.wire = playerData.wire
    msg.trapsheet = trapsheet
    msg.time = timer.getTime()
    dcsbot.sendBotTable(msg)
end   

  --Set Funkman on
AirbossTED:SetFunkManOn(10042)

  -- Add Funkman Socket for notifications for the USS Tarawa 
TEDSocket = SOCKET:New(10042) 

-- S-3B spawning on deck. and Flying Recovery Pattern at 6000ft
local tankerTED=RECOVERYTANKER:New("USS George Washington", "Texaco")

-- Custom settings:
tankerTED:SetRadio(271)
tankerTED:SetTACAN(71, "Y", "MLR")
tankerTED:SetCallsign(CALLSIGN.Tanker.Mauler)
tankerTED:SetModex(776) 

-- Start recovery tanker.
-- NOTE: If you spawn on deck, it seems prudent to delay the spawn a bit after the mission starts.
tankerTED:Start(10)
AirbossTED:SetRecoveryTanker(tankerTED)

-- E-2D @ USS Harry S Truman spawning in air.
local awacsTED=RECOVERYTANKER:New("USS George Washington", "BEWR-E2D")

-- Custom settings:

awacsTED:SetCallsign(CALLSIGN.AWACS.Wizard)
awacsTED:SetTakeoffAir()
awacsTED:SetAltitude(20000)
awacsTED:SetSpeed(300)
awacsTED:SetRadio(254)
awacsTED:SetTACAN(12, "Y", "WIZ")
awacsTED:SetRacetrackDistances(20, 10)
awacsTED:SetModex(727)

-- Start AWACS.
awacsTED:Start()
AirbossTED:SetAWACS(awacsTED)

-- Rescue Helo @ USS GW spawned hot on the USS Nicholas.
heloTED=RESCUEHELO:New("USS George Washington", "Rescue Helo GW")
heloTED:SetHomeBase(AIRBASE:FindByName("USS Nicholas"))
heloTED:SetModex(421)

-- MOOSE carrier illumination modes: -1 = AUTO, 2 = AC RECOVERY.
-- Requires a MOOSE version with AIRBOSS:SetCarrierIllumination and net.dostring_in.
local LIGHTS_AUTO = -1
local LIGHTS_RECOVERY = 2
local LIGHTS_REFRESH_SECONDS = 5
local recoveryLightsActive = false
local lightErrorReported = false

local function SetWashingtonLights(mode)
  local ok, err
  if type(AirbossTED.SetCarrierIllumination) ~= "function" then
	ok, err = false, "MOOSE AIRBOSS:SetCarrierIllumination is unavailable; update MOOSE"
  elseif not net or type(net.dostring_in) ~= "function" then
	ok, err = false, "net.dostring_in is unavailable for MOOSE carrier illumination"
  else
	ok, err = pcall(AirbossTED.SetCarrierIllumination, AirbossTED, mode)
  end

  if not ok and not lightErrorReported then
	env.error("Washington carrier lighting failed: " .. tostring(err))
	lightErrorReported = true
  elseif ok and lightErrorReported then
    env.info("Washington carrier lighting commands are available again.")
    lightErrorReported = false
  end
  return ok
end

function AirbossTED:OnAfterRecoveryStart(From, Event, To, Case, Offset)
  recoveryLightsActive = true
  SetWashingtonLights(LIGHTS_RECOVERY)
  env.info(string.format("Starting Recovery Case %d ops.", Case))
  heloTED:__Start(3)
  dcsbot.sendBotMessage("The USS George Washington on station off Guam has commenced CASE " ..Case.. " launch and recovery operations.")
end

-- A pause does not close the recovery window; keep recovery lighting until it stops.
function AirbossTED:OnAfterRecoveryStop(From, Event, To)
  recoveryLightsActive = not SetWashingtonLights(LIGHTS_AUTO)
  heloTED:__Stop(30)
  dcsbot.sendBotMessage("The USS George Washington on station off Guam has completed recovery operations. The deck is now closed.")
end

-- Reassert recovery lighting after client spawns, launches, or other DCS overrides.
-- Check the current Airboss state each time so an old refresh cannot reopen a closed window.
local function RefreshWashingtonLights(_, now)
  if AirbossTED:IsRecovering() or AirbossTED:IsPaused() then
	recoveryLightsActive = true
	SetWashingtonLights(LIGHTS_RECOVERY)
  elseif recoveryLightsActive then
	recoveryLightsActive = not SetWashingtonLights(LIGHTS_AUTO)
  end
  return now + LIGHTS_REFRESH_SECONDS
end

-- Register callbacks before starting Airboss and keep one refresh timer for the mission.
AirbossTED:Start()
timer.scheduleFunction(RefreshWashingtonLights, nil, timer.getTime() + LIGHTS_REFRESH_SECONDS)
