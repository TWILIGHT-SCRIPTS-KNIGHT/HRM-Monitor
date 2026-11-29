# Builds the shippable artifacts:
#   publish/win-x64/HRMMonitor.exe        - self-contained single-file app, signed
#   publish/setup/HRM Monitor Setup.exe   - small branded installer that downloads that app
#                                           from the newest GitHub release, signed
param([switch]$SkipSign)

$ErrorActionPreference = "Stop"
$root = Split-Path $PSScriptRoot -Parent
$appExe = Join-Path $root "publish\win-x64\HRMMonitor.exe"
$setupDir = Join-Path $root "publish\setup"
$setupExe = Join-Path $setupDir "HRM Monitor Setup.exe"
$payloadDir = Join-Path $PSScriptRoot "payload"

$publishArgs = @(
    "--self-contained", "true",
    "-p:PublishSingleFile=true",
    "-p:IncludeNativeLibrariesForSelfExtract=true",
    "-p:EnableCompressionInSingleFile=true",
    "-p:DebugType=none",
    "-r", "win-x64",
    "-c", "Release",
    "-nologo"
)

# Publisher copies running from publish\ lock the exe they were started from.
Get-Process HRMMonitor -ErrorAction SilentlyContinue |
    Where-Object { $_.Path -and $_.Path.StartsWith((Join-Path $root "publish"), [StringComparison]::OrdinalIgnoreCase) } |
    ForEach-Object {
        Write-Host "stopping build copy $($_.Id)"
        $_.Kill()
        Start-Sleep -Milliseconds 400
    }

Write-Host "== publishing app"
& dotnet publish (Join-Path $root "HRMMonitor.csproj") @publishArgs -o (Join-Path $root "publish\win-x64")
if ($LASTEXITCODE -ne 0) { throw "app publish failed" }

if (-not $SkipSign) {
    Write-Host "== signing app"
    & (Join-Path $PSScriptRoot "sign.ps1") -File $appExe
}

# Setup pulls the app from GitHub, so nothing gets embedded and Setup stays tiny.
if (Test-Path $payloadDir) {
    Write-Host "== dropping embedded payload"
    Remove-Item $payloadDir -Recurse -Force
}

# The setup reports its own version, so it must match the app it carries.
$appVersion = (Get-Item $appExe).VersionInfo.ProductVersion
if (-not $appVersion) { throw "could not read the app version" }
$appVersion = ($appVersion -split '\+')[0]
Write-Host "== publishing installer v$appVersion"
& dotnet publish (Join-Path $PSScriptRoot "HRMInstaller.csproj") @publishArgs -p:Version=$appVersion -p:AssemblyVersion=$appVersion -p:FileVersion=$appVersion -o $setupDir
if ($LASTEXITCODE -ne 0) { throw "installer publish failed" }

if (-not $SkipSign) {
    Write-Host "== signing installer"
    & (Join-Path $PSScriptRoot "sign.ps1") -File $setupExe
}

""
"app:     $appExe ({0:N1} MB)" -f ((Get-Item $appExe).Length / 1MB)
"setup:   $setupExe ({0:N1} MB)" -f ((Get-Item $setupExe).Length / 1MB)
