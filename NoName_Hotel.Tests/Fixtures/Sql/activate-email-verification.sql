-- Manual alternative to the existing CLI. NEVER run automatically or from the website.
-- Keep app_offline.htm in place and ALL account writers stopped while running.
-- Edit the THREE operator assertions below only after backup/history checks.
SET NOCOUNT ON;
SET XACT_ABORT ON;
DECLARE @ExpectedDatabase sysname = N'REPLACE_WITH_PRODUCTION_DATABASE_NAME';
DECLARE @AllAccountWritersStopped bit = 0;
DECLARE @ExpectedExistingUserCount int = -1;

IF @ExpectedDatabase = N'REPLACE_WITH_PRODUCTION_DATABASE_NAME' OR DB_NAME() <> @ExpectedDatabase
    THROW 51001, 'Wrong/unconfirmed database. Set the exact expected database name.', 1;
IF @AllAccountWritersStopped <> 1
    THROW 51002, 'Confirm all website instances and other account writers are stopped.', 1;
IF @ExpectedExistingUserCount < 0
    THROW 51003, 'Set the expected user count from the maintenance-window preflight query.', 1;
IF NOT EXISTS (SELECT 1 FROM dbo.__EFMigrationsHistory WHERE MigrationId = N'20261123154033_EmailVerificationInfrastructure')
    THROW 51004, 'The verification schema migration must be applied first.', 1;

SET TRANSACTION ISOLATION LEVEL SERIALIZABLE;
BEGIN TRY
    BEGIN TRANSACTION;
    DECLARE @ActivatedAt datetime2;
    -- Exactly the same singleton lock acquired by EmailVerificationStore.RegisterAsync.
    SELECT @ActivatedAt = ActivatedAt FROM dbo.EmailVerificationStates WITH (UPDLOCK, HOLDLOCK) WHERE Id = 1;
    IF @@ROWCOUNT <> 1 THROW 51005, 'The singleton activation state is missing.', 1;
    IF @ActivatedAt IS NOT NULL
    BEGIN
        COMMIT TRANSACTION;
        SELECT N'Already active. No users were changed.' AS Result, @ActivatedAt AS ActivatedAtUtc;
        RETURN;
    END;
    IF (SELECT COUNT(*) FROM dbo.AspNetUsers) <> @ExpectedExistingUserCount
        THROW 51006, 'User count changed. Recheck stopped writers and rerun preflight.', 1;
    IF NOT EXISTS (SELECT 1 FROM dbo.AspNetUserRoles ur JOIN dbo.AspNetRoles r ON r.Id = ur.RoleId WHERE r.Name = N'Administrator')
        THROW 51007, 'No existing global administrator membership found. Review before activation.', 1;

    -- Do not call password/stamp/role update functions. Preserve every other column.
    UPDATE dbo.AspNetUsers SET EmailConfirmed = 1 WHERE EmailConfirmed = 0;
    DECLARE @Changed int = @@ROWCOUNT;
    UPDATE dbo.EmailVerificationStates
        SET ActivatedAt = SYSUTCDATETIME(), LegacyAccountsConfirmed = @Changed WHERE Id = 1;
    COMMIT TRANSACTION;
    SELECT N'Activated; existing accounts confirmed.' AS Result, ActivatedAt AS ActivatedAtUtc,
        LegacyAccountsConfirmed FROM dbo.EmailVerificationStates WHERE Id = 1;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
