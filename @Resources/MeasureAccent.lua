-- Matches the bar background and edge bevel to the live Windows taskbar and
-- picks matching text colours for contrast.
--
-- Colour sources (when UseAccentColor=1), written once at startup by
-- InfobarAppBar.exe:
--   1. %LOCALAPPDATA%\InfobarTop\taskbar.color - the dominant taskbar background.
--   2. %LOCALAPPDATA%\InfobarTop\taskbar.bevel - the taskbar's edge bevel.
--   3. [MeasureAccentRaw] - the raw Windows accent colour, used as fallback.
--   4. BgColor / BevelColor from Variables.inc when UseAccentColor=0.
local lastFill = nil
local lastBevel = nil
local lastText = nil
local lastDim = nil
local lastAccent = nil

function Initialize()
  lastFill = nil
  lastBevel = nil
  lastText = nil
  lastDim = nil
  lastAccent = nil
end

function GetAccent()
  local m = SKIN:GetMeasure("MeasureAccentRaw")
  if not m then return nil end
  local v = tonumber(m:GetValue())
  if not v or v <= 0 or v > 4294967295 then return nil end
  local r = math.floor(v % 256)
  local g = math.floor((v / 256) % 256)
  local b = math.floor((v / 65536) % 256)
  return r, g, b
end

function ReadColorFile(name)
  local base = os.getenv("LOCALAPPDATA")
  if not base then return nil end
  local f = io.open(base .. "\\InfobarTop\\" .. name, "r")
  if not f then return nil end
  local s = f:read("*all")
  f:close()
  local r, g, b = string.match(s or "", "(%d+)%s*,%s*(%d+)%s*,%s*(%d+)")
  r, g, b = tonumber(r), tonumber(g), tonumber(b)
  if not r or not g or not b then return nil end
  if r < 0 or r > 255 or g < 0 or g > 255 or b < 0 or b > 255 then return nil end
  return r, g, b
end

function Update()
  local ar, ag, ab = GetAccent()
  if ar then
    local accent = ar .. "," .. ag .. "," .. ab
    if accent ~= lastAccent then
      lastAccent = accent
      SKIN:Bang("!SetVariable", "AccentColor", accent)
    end
  end

  local useAccent = tonumber(SKIN:GetVariable("UseAccentColor", "1")) or 1
  local r, g, b
  if useAccent ~= 0 then
    r, g, b = ReadColorFile("taskbar.color")
    if not r then r, g, b = ar, ag, ab end
  end

  local fill
  if useAccent ~= 0 and r then
    -- The sampled taskbar colour is already the final composited colour, so
    -- draw it opaque to match the taskbar exactly.
    fill = string.format("%d,%d,%d,255", r, g, b)
  else
    fill = SKIN:GetVariable("BgColor", "0,0,0,235")
  end

  local bevelColor
  if useAccent ~= 0 then
    local br, bg, bb = ReadColorFile("taskbar.bevel")
    if br then
      bevelColor = string.format("%d,%d,%d,255", br, bg, bb)
    else
      bevelColor = SKIN:GetVariable("BevelColor", "255,255,255,40")
    end
  else
    bevelColor = SKIN:GetVariable("BevelColor", "255,255,255,40")
  end

  local changed = false
  if fill ~= lastFill then
    lastFill = fill
    SKIN:Bang("!SetVariable", "BarFillColor", fill)
    changed = true
  end
  if bevelColor ~= lastBevel then
    lastBevel = bevelColor
    SKIN:Bang("!SetVariable", "BarBevelColor", bevelColor)
    changed = true
  end

  local autoText = tonumber(SKIN:GetVariable("AutoTextColor", "1")) or 1
  local textColor, dimColor
  if useAccent ~= 0 and autoText ~= 0 and r then
    -- Perceived brightness; choose light text on dark bars and dark on light.
    local lum = (0.2126 * r + 0.7152 * g + 0.0722 * b) / 255
    if lum > 0.58 then
      textColor = "0,0,0,255"
      dimColor = "0,0,0,170"
    else
      textColor = "255,255,255,255"
      dimColor = "255,255,255,170"
    end
  else
    textColor = SKIN:GetVariable("TextColor", "255,255,255,255")
    dimColor = SKIN:GetVariable("TextDim", "150,150,150,255")
  end

  if textColor ~= lastText then
    lastText = textColor
    SKIN:Bang("!SetVariable", "BarTextColor", textColor)
    changed = true
  end
  if dimColor ~= lastDim then
    lastDim = dimColor
    SKIN:Bang("!SetVariable", "BarTextDim", dimColor)
    changed = true
  end
  if changed then
    SKIN:Bang("!UpdateMeter", "*")
    SKIN:Bang("!Redraw")
  end

  return r or 0
end
