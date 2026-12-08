-- MANUAL SCHEMA UPDATE ONLY. No activation or account backfill occurs here.
-- Keep app_offline.htm installed. Confirm/download backups and inspect history first.
-- One batch (no GO), one transaction. Any DDL/history error rolls back the whole update.
SET NOCOUNT ON;
SET XACT_ABORT ON;
DECLARE @ExpectedDatabase sysname = N'db_ad1074_igeshoteldb';
DECLARE @AllAccountWritersStopped bit = 1;
IF @ExpectedDatabase =  N'REPLACE_WITH_PRODUCTION_DATABASE_NAME' OR DB_NAME() <> @ExpectedDatabase
    THROW 51101, 'Set the exact expected production database name; wrong/unconfirmed target.', 1;
IF @AllAccountWritersStopped <> 1
    THROW 51102, 'Stop/drain every website instance and other account writer before updating.', 1;
IF OBJECT_ID(N'dbo.__EFMigrationsHistory', N'U') IS NULL
    THROW 51103, 'No EF history. This package is for an existing database, not a new installation.', 1;
DECLARE @Known TABLE (Sequence int PRIMARY KEY, MigrationId nvarchar(150));
INSERT INTO @Known VALUES
(1,N'20260923110457_FirstMigration'),
(2,N'20260923143706_AddingIdentity'),
(3,N'20260923153838_AddingApplicationUserIdentity'),
(4,N'20261008135310_AddBookingsTable'),
(5,N'20261022160740_Added some new models'),
(6,N'20261024162737_StabilizeBookingsAndIndexes'),
(7,N'20261101124606_IgesBranchRoomsAndOfferings'),
(8,N'20261101131121_TwinBedsAndHoneymoonSuites'),
(9,N'20261103092932_AdministrationWorkspace'),
(10,N'20261104043000_PopulateCountries'),
(11,N'20261104070132_BrowserSessionRenewal'),
(12,N'20261104175142_HomepageHeroCarousel'),
(13,N'20261114100000_ExplicitDefaultBranch'),
(14,N'20261121140530_BookingRequestIdentity'),
(15,N'20261123154033_EmailVerificationInfrastructure');
IF EXISTS (SELECT 1 FROM dbo.__EFMigrationsHistory h LEFT JOIN @Known k ON k.MigrationId=h.MigrationId WHERE k.MigrationId IS NULL)
    THROW 51104, 'Unknown migration history. Obtain a release-specific review; do not apply this update.', 1;
IF EXISTS (SELECT 1 FROM @Known k WHERE k.Sequence <= 11 AND NOT EXISTS (SELECT 1 FROM dbo.__EFMigrationsHistory h WHERE h.MigrationId=k.MigrationId))
    THROW 51105, 'This update requires complete history through BrowserSessionRenewal. Older databases need separate review.', 1;
DECLARE @Highest int = (SELECT MAX(k.Sequence) FROM @Known k JOIN dbo.__EFMigrationsHistory h ON h.MigrationId=k.MigrationId);
IF EXISTS (SELECT 1 FROM @Known k WHERE k.Sequence <= @Highest AND NOT EXISTS (SELECT 1 FROM dbo.__EFMigrationsHistory h WHERE h.MigrationId=k.MigrationId))
    THROW 51106, 'Migration history contains gaps. Stop and investigate.', 1;
BEGIN TRY
    BEGIN TRANSACTION;
    EXEC sys.sp_executesql N'IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N''20261104175142_HomepageHeroCarousel''
)
BEGIN
    ALTER TABLE [BranchWebsites] ADD [HeroRoomImageUrl] nvarchar(1000) NOT NULL DEFAULT N'''';
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N''20261104175142_HomepageHeroCarousel''
)
BEGIN
    ALTER TABLE [BranchWebsites] ADD [HeroKitchenImageUrl] nvarchar(1000) NOT NULL DEFAULT N'''';
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N''20261104175142_HomepageHeroCarousel''
)
BEGIN
    ALTER TABLE [BranchWebsites] ADD [HeroBarImageUrl] nvarchar(1000) NOT NULL DEFAULT N'''';
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N''20261104175142_HomepageHeroCarousel''
)
BEGIN
    ALTER TABLE [BranchWebsites] ADD [HeroPoolImageUrl] nvarchar(1000) NOT NULL DEFAULT N'''';
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N''20261104175142_HomepageHeroCarousel''
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N''20261104175142_HomepageHeroCarousel'', N''10.0.15'');
END;';
    EXEC sys.sp_executesql N'IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N''20261114100000_ExplicitDefaultBranch''
)
BEGIN
    ALTER TABLE [Hotels] ADD [IsActive] bit NOT NULL DEFAULT CAST(1 AS bit);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N''20261114100000_ExplicitDefaultBranch''
)
BEGIN
    ALTER TABLE [Hotels] ADD [IsDefaultBranch] bit NOT NULL DEFAULT CAST(0 AS bit);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N''20261114100000_ExplicitDefaultBranch''
)
BEGIN
    EXEC(N''ALTER TABLE [Hotels] ADD CONSTRAINT [CK_Hotels_DefaultBranchMustBeActive] CHECK ([IsDefaultBranch] = 0 OR [IsActive] = 1)'');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N''20261114100000_ExplicitDefaultBranch''
)
BEGIN
    EXEC(N''CREATE UNIQUE INDEX [IX_Hotels_ActiveDefaultBranch] ON [Hotels] ([IsDefaultBranch]) WHERE [IsDefaultBranch] = 1 AND [IsActive] = 1'');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N''20261114100000_ExplicitDefaultBranch''
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N''20261114100000_ExplicitDefaultBranch'', N''10.0.15'');
END;';
    EXEC sys.sp_executesql N'IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N''20261121140530_BookingRequestIdentity''
)
BEGIN
    ALTER TABLE [Bookings] ADD [ClientRequestId] uniqueidentifier NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N''20261121140530_BookingRequestIdentity''
)
BEGIN
    ALTER TABLE [Bookings] ADD [CreateRequestHash] varchar(64) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N''20261121140530_BookingRequestIdentity''
)
BEGIN
    EXEC(N''CREATE UNIQUE INDEX [IX_Bookings_UserId_ClientRequestId] ON [Bookings] ([UserId], [ClientRequestId]) WHERE [ClientRequestId] IS NOT NULL'');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N''20261121140530_BookingRequestIdentity''
)
BEGIN
    EXEC(N''ALTER TABLE [Bookings] ADD CONSTRAINT [CK_Bookings_RequestIdentity] CHECK (([ClientRequestId] IS NULL AND [CreateRequestHash] IS NULL) OR ([ClientRequestId] IS NOT NULL AND [CreateRequestHash] IS NOT NULL))'');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N''20261121140530_BookingRequestIdentity''
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N''20261121140530_BookingRequestIdentity'', N''10.0.15'');
END;';
    EXEC sys.sp_executesql N'IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N''20261123154033_EmailVerificationInfrastructure''
)
BEGIN
    CREATE TABLE [AccountEmailThrottles] (
        [UserId] nvarchar(450) NOT NULL,
        [Purpose] nvarchar(32) NOT NULL,
        [NextAllowedAt] datetime2 NOT NULL,
        [WindowStart] datetime2 NOT NULL,
        [Attempts] int NOT NULL,
        CONSTRAINT [PK_AccountEmailThrottles] PRIMARY KEY ([UserId], [Purpose]),
        CONSTRAINT [FK_AccountEmailThrottles_AspNetUsers_UserId] FOREIGN KEY ([UserId]) REFERENCES [AspNetUsers] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N''20261123154033_EmailVerificationInfrastructure''
)
BEGIN
    CREATE TABLE [EmailVerificationStates] (
        [Id] int NOT NULL,
        [ActivatedAt] datetime2 NULL,
        [LegacyAccountsConfirmed] int NOT NULL,
        [DayStart] datetime2 NOT NULL,
        [DailyAttempts] int NOT NULL,
        [MonthStart] datetime2 NOT NULL,
        [MonthlyAttempts] int NOT NULL,
        [NextSendAt] datetime2 NOT NULL,
        CONSTRAINT [PK_EmailVerificationStates] PRIMARY KEY ([Id]),
        CONSTRAINT [CK_EmailVerificationStates_Singleton] CHECK ([Id] = 1)
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N''20261123154033_EmailVerificationInfrastructure''
)
BEGIN
    IF EXISTS (SELECT * FROM [sys].[identity_columns] WHERE [name] IN (N''Id'', N''ActivatedAt'', N''DailyAttempts'', N''DayStart'', N''LegacyAccountsConfirmed'', N''MonthStart'', N''MonthlyAttempts'', N''NextSendAt'') AND [object_id] = OBJECT_ID(N''[EmailVerificationStates]''))
        SET IDENTITY_INSERT [EmailVerificationStates] ON;
    EXEC(N''INSERT INTO [EmailVerificationStates] ([Id], [ActivatedAt], [DailyAttempts], [DayStart], [LegacyAccountsConfirmed], [MonthStart], [MonthlyAttempts], [NextSendAt])
    VALUES (1, NULL, 0, ''''0001-01-01T00:00:00.0000000'''', 0, ''''0001-01-01T00:00:00.0000000'''', 0, ''''0001-01-01T00:00:00.0000000'''')'');
    IF EXISTS (SELECT * FROM [sys].[identity_columns] WHERE [name] IN (N''Id'', N''ActivatedAt'', N''DailyAttempts'', N''DayStart'', N''LegacyAccountsConfirmed'', N''MonthStart'', N''MonthlyAttempts'', N''NextSendAt'') AND [object_id] = OBJECT_ID(N''[EmailVerificationStates]''))
        SET IDENTITY_INSERT [EmailVerificationStates] OFF;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N''20261123154033_EmailVerificationInfrastructure''
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N''20261123154033_EmailVerificationInfrastructure'', N''10.0.15'');
END;';
    COMMIT TRANSACTION;
    SELECT N'Schema update complete. Activation is a separate manual step.' AS Result;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
