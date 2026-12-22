[Variables]
; ===================================================================
;  infobar_top settings - edit, save, then right-click the bar >
;  "Refresh (apply settings)".
; ===================================================================

; ---- Colours (R,G,B,A) ----
; 1 = match the live Windows taskbar/accent colour (sampled from the taskbar),
; 0 = use BgColor below instead.
UseAccentColor=1
BgColor=0,0,0,235
; Filled in automatically from the Windows accent / taskbar.
AccentColor=1,133,116
BarFillColor=1,133,116,235
; Bar edge bevel. BarBevelColor is filled with the sampled taskbar bevel.
BevelColor=255,255,255,40
BarBevelColor=255,255,255,40
TextColor=255,255,255,255
TextDim=150,150,150,255
; 1 = choose text colours from the bar background so they match and stay readable.
AutoTextColor=1
BarTextColor=255,255,255,255
BarTextDim=255,255,255,170

; ---- Font ----
FontFace=Segoe UI
FontHeight=13

; ---- Layout ----
; Height of the power/clock pills, in pixels.
BarHeight=32
; Width of the power pill (H B L).
PowerWidth=110
; Animated highlight position (managed by MeasurePower.lua).
HiX=0
; Width of the clock pill.
ClockWidth=200

; ---- Work area (taskbar behaviour) ----
; Fallback / initial height of the bar in logical (96 DPI) pixels. The helper
; detects the real Windows taskbar height in physical pixels and converts it
; for the bar's monitor scaling, so the bar matches the taskbar's physical
; height on every display. 0 = do not reserve any work area.
ReserveHeight=48
; 1 = reserve the work area, 0 = leave Windows alone.
Enabled=1

; ---- Remembered monitor (managed automatically, do not edit) ----
; Where the bar was last seen. Read at load for WindowX/WindowY, before
; Rainmeter knows which monitor the skin is on.
BarScreenX=2560
BarScreenY=-1120
BarScreenW=1152
