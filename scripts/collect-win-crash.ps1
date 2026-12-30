param([string]$TraceExe)
$ErrorActionPreference = 'Stop'
$marker = 'AOSP Bugreport'
$folder = Join-Path ([Environment]::GetFolderPath('DesktopDirectory')) ("AOSP-Bugreport-" + (Get-Date -Format 'yyyyMMdd-HHmmssfff'))
New-Item -ItemType Directory -Path $folder | Out-Null
Write-Output "$marker - $folder"
$events = Join-Path $folder 'events.log'
$os = Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion'
"$marker | $(Get-Date -Format o) | $($os.EditionID) $($os.DisplayVersion) build $($os.CurrentBuild).$($os.UBR) | 64-bit OS: $([Environment]::Is64BitOperatingSystem)" |
    Set-Content -LiteralPath $events -Encoding UTF8

if ($TraceExe) {
    $exe = Get-Item -LiteralPath $TraceExe
    if ($exe.Name -ne 'AOSP.exe') { throw 'Specify the path to AOSP.exe' }
    if (Get-Process -Name AOSP -ErrorAction SilentlyContinue) { throw 'Quit AOSP from the tray first.' }
    $trace = Join-Path $folder 'host.log'
    $start = New-Object System.Diagnostics.ProcessStartInfo
    $start.FileName = $exe.FullName
    $start.WorkingDirectory = $exe.DirectoryName
    $start.UseShellExecute = $false
    $start.EnvironmentVariables['DOTNET_HOST_TRACE'] = '1'
    $start.EnvironmentVariables['DOTNET_HOST_TRACEFILE'] = $trace
    $start.EnvironmentVariables['AOSP_DISABLE_CRASH_UPLOAD'] = '1'
    [IO.File]::WriteAllText($trace, "$marker`r`n")
    $process = [Diagnostics.Process]::Start($start)
    Write-Output 'Reproduce the crash or quit AOSP from the tray to finish.'
    $process.WaitForExit()
    "Version $($exe.VersionInfo.FileVersion) | exit $($process.ExitCode)" | Add-Content -LiteralPath $events -Encoding UTF8
    Start-Sleep -Seconds 3
}

$filter = @{LogName='Application';  StartTime=(Get-Date).AddDays(-14)}
try {
    Get-WinEvent -FilterHashtable $filter | Where-Object { ($_.Id -in 1000,1001,1023,1026 -or $_.ProviderName -eq '.NET Runtime') -and $_.Message -match '\bAOSP\.exe\b' } |
        Select-Object -First 40 | ForEach-Object {
            "$marker | $($_.TimeCreated) | $($_.ProviderName) | $($_.Id)`r`n$($_.Message)"
        } | Add-Content -LiteralPath $events -Encoding UTF8
} catch {
    "$marker | $($_.Exception.Message)" | Add-Content -LiteralPath $events -Encoding UTF8
}
Write-Output 'Review paths and personal information before sharing.'
