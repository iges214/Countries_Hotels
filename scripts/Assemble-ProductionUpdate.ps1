param(
    [Parameter(Mandatory)][string]$BuildDirectory,
    [string]$ReleaseDirectory = (Join-Path $PSScriptRoot '..\..\IGES-Hotel-Production-Update')
)
$ErrorActionPreference = 'Stop'
$repo = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$build = (Resolve-Path -LiteralPath $BuildDirectory).Path
$release = [IO.Path]::GetFullPath($ReleaseDirectory)
if (Test-Path -LiteralPath $release) { throw 'Release directory already exists; choose a new directory to preserve prior work.' }
$zip = Join-Path $build 'NoNameHotel-SmarterASP.zip'
$rawSql = Join-Path $build 'database-migrations-idempotent.sql'
if (!(Test-Path $zip) -or !(Test-Path $rawSql)) { throw 'Build with Publish-SmarterAsp.ps1 -PublicUpdate first.' }
New-Item -ItemType Directory -Path $release | Out-Null
foreach ($folder in @('database','configuration','maintenance','reports')) { New-Item -ItemType Directory -Path (Join-Path $release $folder) | Out-Null }
$publish = Join-Path $build 'publish'
$publicSettings = Get-Content -Raw -LiteralPath (Join-Path $publish 'appsettings.json') | ConvertFrom-Json
if (![string]::IsNullOrWhiteSpace($publicSettings.ConnectionStrings.NoName_HotelDbConnectionString) -or
    ![string]::IsNullOrWhiteSpace($publicSettings.jwtSettings.key) -or ![string]::IsNullOrWhiteSpace($publicSettings.Resend.ApiKey)) {
    throw 'Public staging contains private settings; refusing release.'
}
foreach ($forbidden in @('appsettings.Production.json','appsettings.Development.json','wwwroot/uploads','Logs')) {
    if (Test-Path -LiteralPath (Join-Path $publish $forbidden)) { throw "Forbidden staging item: $forbidden" }
}
$publicSettings | Add-Member -NotePropertyName Serilog -Force -NotePropertyValue @{
    Using=@('Serilog.Sinks.Console','Serilog.Sinks.File')
    MinimumLevel=@{Default='Information';Override=@{Microsoft='Warning';'Microsoft.Hosting.Lifetime'='Information';'Microsoft.EntityFrameworkCore'='Warning'}}
    WriteTo=@(@{Name='Console'},@{Name='File';Args=@{path='Logs/log-.txt';rollingInterval='Day';retainedFileCountLimit=14}})
}
$publicSettings | ConvertTo-Json -Depth 20 | Set-Content -LiteralPath (Join-Path $publish 'appsettings.json') -Encoding utf8
$stagingPrefix = [IO.Path]::GetFullPath($publish).TrimEnd([IO.Path]::DirectorySeparatorChar) + [IO.Path]::DirectorySeparatorChar
foreach ($symbol in @(Get-ChildItem -LiteralPath $publish -Recurse -File -Filter '*.pdb')) {
    if (!$symbol.FullName.StartsWith($stagingPrefix,[StringComparison]::OrdinalIgnoreCase)) { throw 'Symbol cleanup escaped staging.' }
    Remove-Item -LiteralPath $symbol.FullName
}
Add-Type -AssemblyName System.IO.Compression.FileSystem
[IO.Compression.ZipFile]::CreateFromDirectory($publish, (Join-Path $release 'NoNameHotel-SmarterASP-Update.zip'), [IO.Compression.CompressionLevel]::Optimal, $false)
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'Activate-EmailVerification-Offline.sql') -Destination (Join-Path $release 'database/03-activate-email-verification-offline.sql')
$migrations = @(Get-ChildItem (Join-Path $repo 'NoName_Hotel.Infrastructure/Migrations') -Filter '*.cs' | Where-Object {$_.Name -notmatch 'Designer|Snapshot'} | Sort-Object Name | ForEach-Object BaseName)
$values = for ($i=0; $i -lt $migrations.Count; $i++) { "($($i+1),N'$($migrations[$i].Replace("'","''"))')" }
$guard = @'
-- MANUAL SCHEMA UPDATE ONLY. No activation or account backfill occurs here.
-- Keep app_offline.htm installed. Confirm/download backups and inspect history first.
-- One batch (no GO), one transaction. Any DDL/history error rolls back the whole update.
SET NOCOUNT ON;
SET XACT_ABORT ON;
DECLARE @ExpectedDatabase sysname = N'REPLACE_WITH_PRODUCTION_DATABASE_NAME';
DECLARE @AllAccountWritersStopped bit = 0;
IF @ExpectedDatabase = N'REPLACE_WITH_PRODUCTION_DATABASE_NAME' OR DB_NAME() <> @ExpectedDatabase
    THROW 51101, 'Set the exact expected production database name; wrong/unconfirmed target.', 1;
IF @AllAccountWritersStopped <> 1
    THROW 51102, 'Stop/drain every website instance and other account writer before updating.', 1;
IF OBJECT_ID(N'dbo.__EFMigrationsHistory', N'U') IS NULL
    THROW 51103, 'No EF history. This package is for an existing database, not a new installation.', 1;
DECLARE @Known TABLE (Sequence int PRIMARY KEY, MigrationId nvarchar(150));
INSERT INTO @Known VALUES
'@
$guard += "`r`n" + ($values -join ",`r`n") + ";`r`n"
$guard += @'
IF EXISTS (SELECT 1 FROM dbo.__EFMigrationsHistory h LEFT JOIN @Known k ON k.MigrationId=h.MigrationId WHERE k.MigrationId IS NULL)
    THROW 51104, 'Unknown migration history. Obtain a release-specific review; do not apply this update.', 1;
IF EXISTS (SELECT 1 FROM @Known k WHERE k.Sequence <= 11 AND NOT EXISTS (SELECT 1 FROM dbo.__EFMigrationsHistory h WHERE h.MigrationId=k.MigrationId))
    THROW 51105, 'This update requires complete history through BrowserSessionRenewal. Older databases need separate review.', 1;
DECLARE @Highest int = (SELECT MAX(k.Sequence) FROM @Known k JOIN dbo.__EFMigrationsHistory h ON h.MigrationId=k.MigrationId);
IF EXISTS (SELECT 1 FROM @Known k WHERE k.Sequence <= @Highest AND NOT EXISTS (SELECT 1 FROM dbo.__EFMigrationsHistory h WHERE h.MigrationId=k.MigrationId))
    THROW 51106, 'Migration history contains gaps. Stop and investigate.', 1;
BEGIN TRY
    BEGIN TRANSACTION;
'@
# Each EF-generated batch is dynamically compiled in order, so newly added tables/
# columns exist when subsequent statements compile. Preserve the EF history guards.
# Replace EF's per-migration transaction wrappers with one outer atomic transaction.
$batches = [regex]::Split((Get-Content -Raw -LiteralPath $rawSql), '(?im)^GO\s*\r?$')
$body = foreach ($batch in $batches) {
    $sql = [regex]::Replace($batch, '(?im)^\s*(BEGIN TRANSACTION;|COMMIT;)\s*$', '').Trim()
    if ($sql) { "    EXEC sys.sp_executesql N'$($sql.Replace("'","''"))';" }
}
$footer = @'
    COMMIT TRANSACTION;
    SELECT N'Schema update complete. Activation is a separate manual step.' AS Result;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
'@
($guard + "`r`n" + ($body -join "`r`n") + "`r`n" + $footer) | Set-Content -LiteralPath (Join-Path $release 'database/02-schema-update-idempotent.sql') -Encoding utf8
$preflight = @'
-- READ ONLY: select the existing site database in Webconnect/SSMS first.
SET NOCOUNT ON;
SELECT DB_NAME() AS DatabaseName, CONVERT(nvarchar(128), SERVERPROPERTY('ServerName')) AS ServerName;
SELECT MigrationId, ProductVersion FROM dbo.__EFMigrationsHistory ORDER BY MigrationId;
SELECT COUNT(*) AS ExistingUserCount, SUM(CASE WHEN EmailConfirmed=1 THEN 1 ELSE 0 END) AS ConfirmedUsers FROM dbo.AspNetUsers;
SELECT r.Name AS RoleName, COUNT(*) AS Members FROM dbo.AspNetUserRoles ur JOIN dbo.AspNetRoles r ON r.Id=ur.RoleId GROUP BY r.Name;
SELECT COUNT(*) AS Bookings FROM dbo.Bookings;
SELECT COUNT(*) AS Hotels FROM dbo.Hotels;
SELECT COUNT(*) AS Rooms FROM dbo.Rooms;
SELECT COUNT(*) AS BrowserSessions FROM dbo.BrowserSessions;
SELECT COUNT(*) AS BranchAdministratorAssignments FROM dbo.HotelAdmins;
IF OBJECT_ID(N'dbo.EmailVerificationStates',N'U') IS NOT NULL
    EXEC(N'SELECT Id, ActivatedAt, LegacyAccountsConfirmed, DailyAttempts, MonthlyAttempts FROM dbo.EmailVerificationStates;');
'@
$preflight | Set-Content -LiteralPath (Join-Path $release 'database/01-read-only-preflight.sql') -Encoding utf8
($preflight + "`r`n" + @'
SELECT name FROM sys.columns WHERE object_id=OBJECT_ID(N'dbo.Bookings') AND name IN (N'ClientRequestId',N'CreateRequestHash');
SELECT name FROM sys.columns WHERE object_id=OBJECT_ID(N'dbo.Hotels') AND name IN (N'IsActive',N'IsDefaultBranch');
SELECT name FROM sys.tables WHERE name IN (N'EmailVerificationStates',N'AccountEmailThrottles');
-- After first activation and BEFORE reopening registration, no existing user should remain unconfirmed.
SELECT COUNT(*) AS UnconfirmedUsers FROM dbo.AspNetUsers WHERE EmailConfirmed=0;
SELECT COUNT(*) AS ConfirmedGlobalAdministrators FROM dbo.AspNetUsers u
JOIN dbo.AspNetUserRoles ur ON ur.UserId=u.Id JOIN dbo.AspNetRoles r ON r.Id=ur.RoleId
WHERE r.Name=N'Administrator' AND u.EmailConfirmed=1;
'@) | Set-Content -LiteralPath (Join-Path $release 'database/04-post-deployment-checks.sql') -Encoding utf8
$merge = @{
    HotelMail=@{Provider='Resend';Limits=@{DailyLimit=90;MonthlyLimit=2500;MinimumIntervalSeconds=1}}
    Resend=@{SendingDomain='igeshotel.online';From='IGES Hotel and Suites <no-reply@igeshotel.online>'}
    EmailVerification=@{FrontendUrl='https://igeshotel.online';TokenLifetimeHours=24;ResendCooldownSeconds=60;MaxEmailsPerHour=5}
    PasswordReset=@{FrontendUrl='https://igeshotel.online'}
    Monitoring=@{EnableHealthChecksUI=$false}
    Registration=@{Enabled=$false}
}
$merge | ConvertTo-Json -Depth 10 | Set-Content -LiteralPath (Join-Path $release 'configuration/appsettings.Production.merge-example.json') -Encoding utf8
'<!doctype html><html lang="en"><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1"><title>IGES Hotel maintenance</title><body style="font:18px Arial;padding:48px;max-width:650px;margin:auto;color:#163b31"><h1>We will be back shortly.</h1><p>IGES Hotel and Suites is undergoing scheduled maintenance. Please return shortly.</p></body></html>' | Set-Content -LiteralPath (Join-Path $release 'maintenance/app_offline.htm') -Encoding utf8
Copy-Item -Path (Join-Path $repo 'docs/production-update/*.md') -Destination $release
[pscustomobject]@{ReleaseDirectory=$release;ApplicationZip='NoNameHotel-SmarterASP-Update.zip';MigrationCount=$migrations.Count;Layout='API root + React wwwroot; no separate frontend ZIP';AutomaticDeployment=$false;AutomaticActivation=$false} | ConvertTo-Json -Compress
