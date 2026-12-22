-- Reads the taskbar height detected by InfobarAppBar.exe (logical 96-DPI px)
-- and applies it to #ReserveHeight#, so the drawn bar is exactly as tall as
-- the Windows taskbar for the current display / scaling.
local last = -1

function Initialize()
  last = -1
end

function Update()
  local base = os.getenv("LOCALAPPDATA")
  if not base then return 0 end
  local f = io.open(base .. "\\InfobarTop\\taskbar.height", "r")
  if not f then return 0 end
  local s = f:read("*all")
  f:close()
  local n = tonumber(s)
  if not n or n < 20 or n > 200 then return 0 end
  n = math.floor(n + 0.5)
  if n ~= last then
    last = n
    SKIN:Bang("!SetVariable", "ReserveHeight", tostring(n))
    SKIN:Bang("!UpdateMeter", "*")
    SKIN:Bang("!Redraw")
  end
  return n
end
