param(
    [switch]$Standalone,
    [string]$OutDir = "",
    [string]$OutputName = "EasyPlayer.exe"
)

$ErrorActionPreference = "Stop"

$Root = Split-Path -Parent $MyInvocation.MyCommand.Path

Write-Host "=== 1/2 Building Frontend ===" -ForegroundColor Cyan
Push-Location (Join-Path $Root "frontend")
try {
    if (-not (Test-Path "node_modules")) {
        npm install
        if ($LASTEXITCODE -ne 0) { throw "npm install failed." }
    }
    npm run build
    if ($LASTEXITCODE -ne 0) { throw "Frontend build failed." }
}
finally {
    Pop-Location
}

$DistDir = if ([string]::IsNullOrWhiteSpace($OutDir)) { Join-Path $Root "dist" } else { $OutDir }
New-Item -ItemType Directory -Force -Path $DistDir | Out-Null

$modeLabel = if ($Standalone) { "Standalone (Self-Contained)" } else { "Lite (Framework-Dependent)" }
Write-Host "=== 2/2 Publishing $modeLabel EasyPlayer ===" -ForegroundColor Cyan

$publishArgs = @(
    "publish",
    (Join-Path $Root "src\EasyPlayer\EasyPlayer.csproj"),
    "-c", "Release",
    "-r", "win-x64",
    "-p:PublishSingleFile=true",
    "-o", $DistDir
)

if ($Standalone) {
    $publishArgs += "--self-contained", "true", "-p:EnableCompressionInSingleFile=true"
}
else {
    $publishArgs += "--self-contained", "false"
}

& dotnet @publishArgs
if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed." }

$builtExe = Join-Path $DistDir "EasyPlayer.exe"
$targetExe = Join-Path $DistDir $OutputName
if ($OutputName -ne "EasyPlayer.exe" -and (Test-Path $builtExe)) {
    Move-Item -Path $builtExe -Destination $targetExe -Force
}

Write-Host "Build succeeded: $targetExe" -ForegroundColor Green
