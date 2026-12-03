param(
    [Parameter(Mandatory)][string]$ReleaseDirectory
)

# Application-only update for an EXISTING, migrated, already-activated site.
# Run the Release build, tests and same-origin frontend build BEFORE this script.
# No EF tooling, database connection, activation command or hosted operation is used.
$ErrorActionPreference = 'Stop'
$repo = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$workspace = Split-Path $repo -Parent
$release = [IO.Path]::GetFullPath($ReleaseDirectory)
if (Test-Path -LiteralPath $release) { throw 'Choose a new release directory; existing releases are preserved.' }
$frontend = Join-Path $workspace 'Frontend/dist'
if (!(Test-Path (Join-Path $frontend 'index.html'))) { throw 'Build the frontend first.' }
if (!(Test-Path (Join-Path $repo 'NoName_Hotel.api/bin/Release/net10.0/NoName_Hotel.api.dll'))) {
    throw 'Build and test the backend in Release first.'
}
New-Item -ItemType Directory -Path $release | Out-Null
$staging = Join-Path $release 'staging'
$reference = Join-Path $release 'reference-only'
New-Item -ItemType Directory -Path $reference | Out-Null
Push-Location $repo
try {
    & dotnet publish NoName_Hotel.api/NoName_Hotel.api.csproj -c Release -f net10.0 --self-contained false --no-build --no-restore --disable-build-servers -m:1 --output $staging ('-p:CustomAfterMicrosoftCommonTargets=' + (Join-Path $PSScriptRoot 'ProductionUpdate.targets'))
    if ($LASTEXITCODE -ne 0) { throw 'Publishing failed; no ZIP created.' }
} finally { Pop-Location }
$webroot = Join-Path $staging 'wwwroot'
New-Item -ItemType Directory -Force -Path $webroot | Out-Null
Copy-Item -Path (Join-Path $frontend '*') -Destination $webroot -Recurse -Force

# Keep ALL hosted settings and the customized IIS file. References contain no secrets.
if (Test-Path (Join-Path $staging 'web.config')) {
    Copy-Item -LiteralPath (Join-Path $staging 'web.config') -Destination (Join-Path $reference 'web.config.generated-reference.txt')
}
@{
    Registration = @{ Enabled = $true }
    HotelMail = @{ Provider = 'Resend'; Limits = @{ DailyLimit = 90; MonthlyLimit = 2500; MinimumIntervalSeconds = 1 } }
    Resend = @{ SendingDomain = 'igeshotel.online'; From = 'IGES Hotel and Suites <no-reply@igeshotel.online>' }
    EmailVerification = @{ FrontendUrl = 'https://igeshotel.online'; TokenLifetimeHours = 24; ResendCooldownSeconds = 60; MaxEmailsPerHour = 5 }
    PasswordReset = @{ FrontendUrl = 'https://igeshotel.online' }
    Monitoring = @{ EnableHealthChecksUI = $false }
} | ConvertTo-Json -Depth 10 | Set-Content -LiteralPath (Join-Path $reference 'required-settings.merge-reference.json') -Encoding utf8

$prefix = [IO.Path]::GetFullPath($staging).TrimEnd([IO.Path]::DirectorySeparatorChar) + [IO.Path]::DirectorySeparatorChar
function Remove-GeneratedItem([string]$Path) {
    $absolute = [IO.Path]::GetFullPath($Path)
    if (!$absolute.StartsWith($prefix, [StringComparison]::OrdinalIgnoreCase)) { throw 'Cleanup escaped staging.' }
    if (Test-Path -LiteralPath $absolute) { Remove-Item -LiteralPath $absolute -Recurse -Force }
}
# Only generated copies are removed. Source and hosted files are never edited.
foreach ($relative in @('wwwroot/uploads', 'Logs', 'DataProtection-Keys', 'DataProtectionKeys', 'keys', 'app_offline.htm', 'web.config')) {
    Remove-GeneratedItem (Join-Path $staging $relative)
}
Get-ChildItem -LiteralPath $staging -Recurse -File | Where-Object {
    $_.Name -like 'appsettings*.json' -or $_.Extension -in @('.pdb','.pfx','.pem','.key','.db','.mdf','.ldf','.bak','.sql') -or
    $_.Name -like 'key-*.xml' -or $_.Name -eq 'launchSettings.json'
} | ForEach-Object { Remove-GeneratedItem $_.FullName }

$files = @(Get-ChildItem -LiteralPath $staging -Recurse -File)
foreach ($file in $files) {
    $relative = $file.FullName.Substring($prefix.Length).Replace('\','/')
    if ($relative -match '(?i)(^|/)(uploads|logs|keys|node_modules|\.git|private-config|reference-only)(/|$)|appsettings.*\.json$|web\.config$|app_offline\.htm$|\.sql$|\.pdb$|key-[^/]+\.xml$') {
        throw "Forbidden payload file: $relative"
    }
}
foreach ($required in @('NoName_Hotel.api.dll', 'NoName_Hotel.api.deps.json', 'NoName_Hotel.api.runtimeconfig.json', 'wwwroot/index.html')) {
    if (!(Test-Path (Join-Path $staging $required))) { throw "Missing payload file: $required" }
}

# The shipped application assemblies must be the ones validated by Release tests.
$assemblies = @('NoName_Hotel.api','NoName_Hotel.Application','NoName_Hotel.Infrastructure','NoName_Hotel.Domain','NoName_Hotel.Common')
foreach ($assembly in $assemblies) {
    $tested = Join-Path $repo "$assembly/bin/Release/net10.0/$assembly.dll"
    $packed = Join-Path $staging "$assembly.dll"
    if ((Get-FileHash -LiteralPath $tested).Hash -ne (Get-FileHash -LiteralPath $packed).Hash) {
        throw "Published assembly differs from the tested build: $assembly"
    }
}
$fileHashes = @($files | Sort-Object FullName | ForEach-Object {
    @{ Path = $_.FullName.Substring($prefix.Length).Replace('\','/'); SHA256 = (Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash.ToLowerInvariant(); Bytes = $_.Length }
})
$fileHashes | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $release 'application-files.sha256.json') -Encoding utf8
Add-Type -AssemblyName System.IO.Compression.FileSystem
$zip = Join-Path $release 'IGESHotel-SmarterASP-Application-Update.zip'
[IO.Compression.ZipFile]::CreateFromDirectory($staging, $zip, [IO.Compression.CompressionLevel]::Optimal, $false)
"$((Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash.ToLowerInvariant())  $([IO.Path]::GetFileName($zip))" |
    Set-Content -LiteralPath (Join-Path $release 'SHA256SUMS.txt') -Encoding ascii
@{
    CreatedUtc = [DateTime]::UtcNow.ToString('O'); Package = [IO.Path]::GetFileName($zip)
    Destination = '/IGESHotel'; PayloadFiles = $files.Count; Framework = 'net10.0'; SelfContained = $false
    DatabaseChanges = 'None. Existing schema and activation state are retained.'
    Preserved = @('all hosted appsettings files','web.config','wwwroot/uploads','Data Protection keys','app_offline.htm')
    BackendCommit = (& git -C $repo rev-parse HEAD); FrontendCommit = (& git -C (Join-Path $workspace 'Frontend') rev-parse HEAD)
    SourceState = 'Current working trees, including existing uncommitted work; not just committed HEAD.'
} | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $release 'release-manifest.json') -Encoding utf8
Write-Host "Application-only ZIP: $zip"
Write-Host "Payload files: $($files.Count). Hosted configuration and IIS settings are excluded, not replaced."
Write-Host 'Do not run migrations or activation. Follow this release manual before removing the hosted app_offline.htm.'
