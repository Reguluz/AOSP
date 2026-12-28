@echo off
setlocal EnableExtensions DisableDelayedExpansion
title AOSP Bugreport
set "report=%TEMP%\AOSP-Bugreport-%RANDOM%-%RANDOM%"
mkdir "%report%" || goto failed
echo AOSP Bugreport - %report%
if /i "%~1"=="trace" goto trace
goto collect

:trace
if not exist "%~dp0AOSP.exe" (
    echo Place this file beside AOSP.exe first.
    goto failed
)
tasklist /fi "imagename eq AOSP.exe" | findstr /i /l "AOSP.exe" >nul
if not errorlevel 1 (
    echo Quit AOSP from the tray first.
    goto failed
)
set "DOTNET_HOST_TRACE=1"
set "DOTNET_HOST_TRACEFILE=%report%\host.log"
set "AOSP_DISABLE_CRASH_UPLOAD=1"
> "%report%\host.log" echo AOSP Bugreport
echo Reproduce the crash or quit AOSP from the tray to finish.
> "%report%\runtime.log" echo AOSP Bugreport
start "" /wait /d "%~dp0." "%~dp0AOSP.exe" >> "%report%\runtime.log" 2>&1
set "AOSP_TRACE_EXIT=%errorlevel%"
set "DOTNET_HOST_TRACE="
set "DOTNET_HOST_TRACEFILE="
timeout /t 3 /nobreak >nul

:collect
"%SystemRoot%\System32\WindowsPowerShell\v1.0\powershell.exe" -NoProfile -NonInteractive -Command ^
 "$ErrorActionPreference='Stop'; $m='AOSP Bugreport'; $file=Join-Path $env:report 'events.log';" ^
 "$os=Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion';" ^
 "($m+' | '+(Get-Date -Format o)+' | '+$os.EditionID+' '+$os.DisplayVersion+' build '+$os.CurrentBuild+'.'+$os.UBR+' | 64-bit OS: '+[Environment]::Is64BitOperatingSystem) | Set-Content -LiteralPath $file -Encoding UTF8;" ^
 "if ($env:AOSP_TRACE_EXIT) { ($m+' | AOSP exit '+$env:AOSP_TRACE_EXIT) | Add-Content -LiteralPath $file -Encoding UTF8 };" ^
 "try { $hits=Get-WinEvent -FilterHashtable @{LogName='Application';StartTime=(Get-Date).AddDays(-14)} | Where-Object { ($_.Id -in 1000,1001,1023,1026 -or $_.ProviderName -eq '.NET Runtime') -and $_.Message -match '\bAOSP\.exe\b' } | Select-Object -First 40 }" ^
 "catch { if ($_.FullyQualifiedErrorId -notlike 'NoMatchingEventsFound*') { throw } };" ^
 "if (!$hits) { ($m+' | No matching events in the past 14 days.') | Add-Content -LiteralPath $file -Encoding UTF8 };" ^
 "foreach ($e in $hits) { ($m+' | '+$e.TimeCreated+' | '+$e.ProviderName+' | '+$e.Id+[Environment]::NewLine+$e.Message) | Add-Content -LiteralPath $file -Encoding UTF8 }"
if errorlevel 1 goto failed
echo Review paths and personal information before sharing.
if /i "%~1"=="quiet" exit /b 0
start "" "%SystemRoot%\explorer.exe" "%report%"
pause
exit /b 0

:failed
echo AOSP Bugreport - collection failed. Check the error above.
if /i not "%~1"=="quiet" pause
exit /b 1
