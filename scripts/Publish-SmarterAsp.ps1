param(
    [string]$OutputRoot = (Join-Path $PSScriptRoot "..\artifacts\smarterasp"),
    [switch]$PublicUpdate,
    [switch]$SkipFrontendBuild
)

$ErrorActionPreference = "Stop"
$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path
$frontendDir = Join-Path (Split-Path $repoRoot -Parent) "Frontend"
$apiDir = Join-Path $repoRoot "NoName_Hotel.api"
$projectFile = Join-Path $apiDir "NoName_Hotel.api.csproj"
$productionConfig = Join-Path $apiDir "appsettings.Production.json"
if (-not $PublicUpdate -and -not (Test-Path $productionConfig)) {
    throw "Create NoName_Hotel.api/appsettings.Production.json from docs/appsettings.SmarterAsp.example.json, fill in the SmarterASP SQL connection and a unique JWT key, then rerun this script."
}

if (-not $PublicUpdate) {
    $settings = Get-Content -Raw $productionConfig | ConvertFrom-Json
    $connection = [string]$settings.ConnectionStrings.NoName_HotelDbConnectionString
    $jwtKey = [string]$settings.JwtSettings.key
    if ([string]::IsNullOrWhiteSpace($connection) -or $connection -match "YOUR_SQL_SERVER|YOUR_DATABASE|REPLACE_WITH|localdb") {
        throw "Production SQL connection is missing, still contains template text, or points to LocalDB."
    }
    if ([string]::IsNullOrWhiteSpace($jwtKey) -or $jwtKey -match "REPLACE_WITH" -or [Text.Encoding]::UTF8.GetByteCount($jwtKey) -lt 32) {
        throw "Production JwtSettings.key must be a unique random value with at least 32 UTF-8 bytes."
    }
}

$timestamp = Get-Date -Format "yyyyMMdd-HHmmss"
$outputPath = Join-Path (Resolve-Path (New-Item -ItemType Directory -Force -Path $OutputRoot).FullName).Path $timestamp
$publishPath = Join-Path $outputPath "publish"
$privatePath = Join-Path $outputPath "private-config"
New-Item -ItemType Directory -Force -Path $publishPath | Out-Null
if (-not $PublicUpdate) { New-Item -ItemType Directory -Force -Path $privatePath | Out-Null }

Write-Host "Building React frontend..."
if (-not $SkipFrontendBuild) {
Push-Location $frontendDir
try {
    $previousApiOrigin = $env:VITE_API_URL
    if ($PublicUpdate) { $env:VITE_API_URL = '' }
    npm run build
    if ($LASTEXITCODE -ne 0) { throw "npm run build failed with exit code $LASTEXITCODE." }
} finally {
    if ($PublicUpdate) { $env:VITE_API_URL = $previousApiOrigin }
    Pop-Location
}
} else { Write-Host 'Using the already-built React dist directory.' }
$frontendDist = Join-Path $frontendDir "dist"
if (-not (Test-Path (Join-Path $frontendDist "index.html"))) {
    throw "Frontend build did not produce dist/index.html."
}

Write-Host "Publishing ASP.NET Core API for SmarterASP Windows hosting..."
Push-Location $repoRoot
try {
    $publishArgs = @('publish', $projectFile, '--configuration', 'Release', '--framework', 'net10.0', '--self-contained', 'false', '--output', $publishPath, '--disable-build-servers', '-m:1')
    if ($PublicUpdate) { $publishArgs += ('-p:CustomAfterMicrosoftCommonTargets=' + (Join-Path $PSScriptRoot 'ProductionUpdate.targets')) }
    & dotnet @publishArgs
    if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed with exit code $LASTEXITCODE." }
} finally {
    Pop-Location
}

$wwwroot = Join-Path $publishPath "wwwroot"
New-Item -ItemType Directory -Force -Path $wwwroot | Out-Null
Copy-Item -Path (Join-Path $frontendDist "*") -Destination $wwwroot -Recurse -Force

# Keep production secrets out of the deploy ZIP; upload this file separately to the site root.
$publishedConfig = Join-Path $publishPath "appsettings.Production.json"
if ($PublicUpdate) {
    if (Test-Path $publishedConfig) { throw 'A private production file reached public staging; refusing to package.' }
    $publicSettings = Get-Content -Raw (Join-Path $apiDir 'appsettings.json') | ConvertFrom-Json
    $publicSettings.ConnectionStrings.NoName_HotelDbConnectionString = ''
    $publicSettings.PasswordReset.FrontendUrl = 'https://igeshotel.online'
    $publicSettings.EmailVerification.FrontendUrl = 'https://igeshotel.online'
    $publicSettings.HotelMail.Provider = 'Resend'
    $publicSettings.Resend.SendingDomain = 'igeshotel.online'
    $publicSettings.Resend.From = 'IGES Hotel and Suites <no-reply@igeshotel.online>'
    $publicSettings.Resend.PSObject.Properties.Remove('ApiKey')
    $publicSettings.ApiKey = ''
    foreach ($property in @('Password','Username','Host','From')) { $publicSettings.HotelMail.PSObject.Properties.Remove($property) }
    $publicSettings.jwtSettings.key = ''
    $publicSettings | Add-Member -NotePropertyName Monitoring -NotePropertyValue @{ EnableHealthChecksUI = $false } -Force
    $publicSettings | Add-Member -NotePropertyName Registration -NotePropertyValue @{ Enabled = $false } -Force
    $publicSettings | ConvertTo-Json -Depth 20 | Set-Content -LiteralPath (Join-Path $publishPath 'appsettings.json') -Encoding utf8
    # Static Web Assets can publish uploads after ComputeFilesToPublish. Remove only
    # generated staging copies, with checked absolute paths; never touch source/hosted data.
    $stagingPrefix = [IO.Path]::GetFullPath($publishPath).TrimEnd([IO.Path]::DirectorySeparatorChar) + [IO.Path]::DirectorySeparatorChar
    foreach ($relative in @('wwwroot/uploads','Logs')) {
        $generatedPath = [IO.Path]::GetFullPath((Join-Path $publishPath $relative))
        if (!$generatedPath.StartsWith($stagingPrefix, [StringComparison]::OrdinalIgnoreCase)) { throw 'Staging cleanup escaped publish directory.' }
        if (Test-Path -LiteralPath $generatedPath) { Remove-Item -LiteralPath $generatedPath -Recurse -Force }
    }
} elseif (Test-Path $publishedConfig) {
    Move-Item -LiteralPath $publishedConfig -Destination (Join-Path $privatePath "appsettings.Production.json")
} else {
    Copy-Item -LiteralPath $productionConfig -Destination (Join-Path $privatePath "appsettings.Production.json")
}

$migrationScript = Join-Path $outputPath "database-migrations-idempotent.sql"
Push-Location $repoRoot
try {
    $migrationArgs = @('ef','migrations','script')
    if ($PublicUpdate) { $migrationArgs += @('20261104070132_BrowserSessionRenewal','20261123154033_EmailVerificationInfrastructure') }
    $migrationArgs += @('--idempotent','--configuration','Release','--no-build','--project',(Join-Path $repoRoot 'NoName_Hotel.Infrastructure'),'--startup-project',$projectFile,'--output',$migrationScript)
    & dotnet @migrationArgs
    if ($LASTEXITCODE -ne 0) { throw "EF migration script generation failed with exit code $LASTEXITCODE." }
} finally {
    Pop-Location
}

$zipPath = Join-Path $outputPath "NoNameHotel-SmarterASP.zip"
if ($PublicUpdate -and ((Test-Path (Join-Path $publishPath 'wwwroot/uploads')) -or (Test-Path (Join-Path $publishPath 'appsettings.Development.json')) -or (Test-Path (Join-Path $publishPath 'appsettings.Production.json')))) {
    throw 'Private/development/local-data files remain in staging; refusing ZIP.'
}
Compress-Archive -Path (Join-Path $publishPath "*") -DestinationPath $zipPath

Write-Host "Deployment files created:"
Write-Host "  Package (no secrets): $zipPath"
if (-not $PublicUpdate) { Write-Host "  Private production settings (upload separately): $(Join-Path $privatePath 'appsettings.Production.json')" }
Write-Host "  Idempotent database migration script: $migrationScript"
if ($PublicUpdate) { Write-Host 'Public update: preserve hosted private configuration, web.config customizations, key storage and uploads. Follow the release guide.' }
else { Write-Host "Upload package contents to the website root, then upload appsettings.Production.json beside web.config." }
