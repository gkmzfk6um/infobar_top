-- Drives the animated highlight of the selected power plan.
-- Plan codes: 1 = High (H), 2 = Balanced (B), 3 = Saver (L).
local totalSteps = 14
local ready = false
local animating = false
local animStep = 0
local startX = 0
local targetX = 0
local currentX = 0

function Initialize()
  ready = false
  animating = false
  animStep = 0
  startX = 0
  targetX = 0
  currentX = 0
end

function GetPlanCode()
  local m = SKIN:GetMeasure("MeasurePlanCode")
  if not m then return nil end
  local s = m:GetStringValue()
  if not s then return nil end
  s = string.gsub(s, "%s+", "")
  local code = tonumber(s)
  if code == 1 or code == 2 or code == 3 then return code end
  return nil
end

function TargetFor(code)
  local sw = tonumber(SKIN:GetVariable("SCREENAREAWIDTH", "1920")) or 1920
  local pw = tonumber(SKIN:GetVariable("PowerWidth", "110")) or 110
  local pillX = (sw - pw) / 2
  if code == 1 then return pillX + 3 end
  if code == 2 then return pillX + (pw / 3) + 3 end
  if code == 3 then return pillX + (pw * 2 / 3) + 3 end
  return nil
end

function SetX(x)
  SKIN:Bang("!SetVariable", "HiX", string.format("%.2f", x))
  SKIN:Bang("!UpdateMeter", "HiSel")
  SKIN:Bang("!Redraw")
end

function StartAnimation()
  startX = currentX
  animStep = 0
  animating = true
  SKIN:Bang("!CommandMeasure", "PlanAnim", "Execute 1")
end

function Update()
  local code = GetPlanCode()
  if not code then return 0 end
  local tgt = TargetFor(code)
  if not tgt then return 0 end

  if not ready then
    ready = true
    currentX = tgt
    targetX = tgt
    animating = false
    SetX(currentX)
    SKIN:Bang("!ShowMeter", "HiSel")
    SKIN:Bang("!Redraw")
    return code
  end

  if tgt ~= targetX then
    targetX = tgt
    StartAnimation()
    return code
  end

  if animating then
    animStep = animStep + 1
    local t = animStep / totalSteps
    if t >= 1 then
      currentX = targetX
      animating = false
    else
      local ease = 1 - (1 - t) * (1 - t) * (1 - t)
      currentX = startX + (targetX - startX) * ease
    end
    SetX(currentX)
  end

  return code
end
