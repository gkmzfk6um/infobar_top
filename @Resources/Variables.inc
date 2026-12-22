[Variables]
; ===================================================================
;  infobar_top settings - edit, save, then right-click the bar >
;  "Refresh (apply settings)".
; ===================================================================

; ---- Colours (R,G,B,A) ----
BgColor=0,0,0,235
TextColor=255,255,255,255
TextDim=150,150,150,255

; ---- Font ----
FontFace=Segoe UI
FontHeight=13

; ---- Layout ----
; Height of the power/clock pills, in pixels.
BarHeight=32
; Width of the power pill (H B L).
PowerWidth=110
; Width of the clock pill.
ClockWidth=200

; ---- Work area (taskbar behaviour) ----
; Height of the bar in logical (96 DPI) pixels. This is only the fallback /
; initial value: the helper detects the real Windows taskbar height for the
; current resolution and scaling (e.g. 48 on 100%, or the scaled equivalent)
; and the skin follows it automatically. 0 = do not reserve any work area.
ReserveHeight=48
; 1 = reserve the work area, 0 = leave Windows alone.
Enabled=1

; ---- Remembered monitor (managed automatically, do not edit) ----
; Where the bar was last seen. Read at load for WindowX/WindowY, before
; Rainmeter knows which monitor the skin is on.
BarScreenX=2560
BarScreenY=-1120
BarScreenW=1152
