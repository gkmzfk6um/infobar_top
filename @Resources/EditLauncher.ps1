$bindir = Join-Path $env:LOCALAPPDATA 'InfobarTop'
if (-not (Test-Path -LiteralPath $bindir)) { New-Item -ItemType Directory -Path $bindir -Force | Out-Null }
$exe = Join-Path $bindir 'powershell.exe'
if (-not (Test-Path -LiteralPath $exe)) { Copy-Item -LiteralPath (Join-Path $PSHOME 'powershell.exe') -Destination $exe -Force }

$target = Join-Path $PSScriptRoot 'Edit.ps1'
Start-Process -FilePath $exe -WindowStyle Hidden -ArgumentList @('-NoProfile','-ExecutionPolicy','Bypass','-WindowStyle','Hidden','-File',('"' + $target + '"'))

