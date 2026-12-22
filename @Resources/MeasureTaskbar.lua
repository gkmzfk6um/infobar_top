-- Reads the bar height detected by InfobarAppBar.exe (logical px for the
-- monitor the bar is on) and applies it to #ReserveHeight#, so the drawn bar
-- has the same physical pixel height as the Windows taskbar.
local last = nil

function Initialize()
  last = nil
end

function Update()
  local base = os.getenv("LOCALAPPDATA")
  if not base then return 0 end
  local f = io.open(base .. "\\InfobarTop\\taskbar.height", "r")
  if not f then return 0 end
  local s = f:read("*all")
  f:close()
  local n = tonumber(s)
  if not n or n < 10 or n > 250 then return 0 end
  n = math.floor(n * 100 + 0.5) / 100
  if n ~= last then
    last = n
    SKIN:Bang("!SetVariable", "ReserveHeight", string.format("%.2f", n))
    SKIN:Bang("!UpdateMeter", "*")
    SKIN:Bang("!Redraw")
  end
  return n
end
