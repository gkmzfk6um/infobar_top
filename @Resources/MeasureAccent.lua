-- Reads the current Windows accent colour from [MeasureAccentRaw] and applies it
-- to the bar background (#BarFillColor#). The accent is stored by Windows as a
-- DWORD in 0xAABBGGRR order, so the low byte is red. Updates live when the
-- user changes their Windows accent colour.
local lastFill = nil
local lastAccent = nil

function Initialize()
  lastFill = nil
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

function Update()
  local r, g, b = GetAccent()
  if not r then return 0 end

  local accent = r .. "," .. g .. "," .. b
  if accent ~= lastAccent then
    lastAccent = accent
    SKIN:Bang("!SetVariable", "AccentColor", accent)
  end

  local useAccent = tonumber(SKIN:GetVariable("UseAccentColor", "1")) or 1
  local fill
  if useAccent ~= 0 then
    local bg = SKIN:GetVariable("BgColor", "0,0,0,235")
    local alpha = tonumber(string.match(bg, "(%d+)%s*$")) or 235
    fill = string.format("%d,%d,%d,%d", r, g, b, alpha)
  else
    fill = SKIN:GetVariable("BgColor", "0,0,0,235")
  end

  if fill ~= lastFill then
    lastFill = fill
    SKIN:Bang("!SetVariable", "BarFillColor", fill)
    SKIN:Bang("!UpdateMeter", "*")
    SKIN:Bang("!Redraw")
  end
  return r
end
