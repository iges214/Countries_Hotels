-- IGES Hotel authentication release 2026-12-01. MANUAL USE ONLY.
-- Connect manually in SSMS to sql8007.site4now.net / db_ad1074_igeshoteldb.
-- No connection or credentials are embedded. This script does not activate verification.
SET NOCOUNT ON;
SET XACT_ABORT ON;
DECLARE @ExpectedDatabase sysname = N'REPLACE_WITH_TEST_DATABASE_NAME';
IF DB_NAME()<>@ExpectedDatabase THROW 51200, 'Wrong database. Select the exact reviewed target in SSMS.', 1;
IF TRY_CONVERT(int,SERVERPROPERTY('ProductMajorVersion'))<13
    THROW 51201, 'SQL Server 2016 or newer is required for these guarded checks.', 1;
IF (SELECT compatibility_level FROM sys.databases WHERE database_id=DB_ID())<130
    THROW 51202, 'Review SQL compatibility level; this release expects at least 130. No setting is changed here.', 1;
IF OBJECT_ID('dbo.__EFMigrationsHistory','U') IS NULL THROW 51203, 'Missing EF history; do not bootstrap an unknown database.', 1;
DECLARE @Known TABLE (MigrationId nvarchar(150) PRIMARY KEY);
INSERT INTO @Known VALUES
(N'20260923110457_FirstMigration'),
(N'20260923143706_AddingIdentity'),
(N'20260923153838_AddingApplicationUserIdentity'),
(N'20261008135310_AddBookingsTable'),
(N'20261022160740_Added some new models'),
(N'20261024162737_StabilizeBookingsAndIndexes'),
(N'20261101124606_IgesBranchRoomsAndOfferings'),
(N'20261101131121_TwinBedsAndHoneymoonSuites'),
(N'20261103092932_AdministrationWorkspace'),
(N'20261104043000_PopulateCountries'),
(N'20261104070132_BrowserSessionRenewal'),
(N'20261104175142_HomepageHeroCarousel'),
(N'20261114100000_ExplicitDefaultBranch'),
(N'20261121140530_BookingRequestIdentity'),
(N'20261123154033_EmailVerificationInfrastructure'),
(N'20261129113058_AuthenticationRecoveryAndGoogle');

IF EXISTS (SELECT 1 FROM dbo.__EFMigrationsHistory h WHERE NOT EXISTS (SELECT 1 FROM @Known k WHERE k.MigrationId=h.MigrationId))
    THROW 51204, 'Unknown migration history. Stop rather than infer a schema.', 1;
IF EXISTS (SELECT 1 FROM @Known k WHERE k.MigrationId<>N'20261129113058_AuthenticationRecoveryAndGoogle' AND NOT EXISTS
    (SELECT 1 FROM dbo.__EFMigrationsHistory h WHERE h.MigrationId=k.MigrationId))
    THROW 51205, 'Expected complete 15-migration baseline is missing. Do not apply this release.', 1;
DECLARE @AlreadyApplied bit = CASE WHEN EXISTS (SELECT 1 FROM dbo.__EFMigrationsHistory WHERE MigrationId=N'20261129113058_AuthenticationRecoveryAndGoogle') THEN 1 ELSE 0 END;
IF OBJECT_ID('dbo.EmailVerificationStates','U') IS NULL
    THROW 51206, 'Verification infrastructure is missing.', 1;
DECLARE @Activation datetime2, @LegacyCount int, @PolicyRows bigint;
EXEC sys.sp_executesql N'SELECT @n=COUNT_BIG(*) FROM dbo.EmailVerificationStates; SELECT @a=ActivatedAt,@l=LegacyAccountsConfirmed FROM dbo.EmailVerificationStates WHERE Id=1;',
    N'@n bigint OUTPUT,@a datetime2 OUTPUT,@l int OUTPUT',@n=@PolicyRows OUTPUT,@a=@Activation OUTPUT,@l=@LegacyCount OUTPUT;
IF @PolicyRows<>1 OR @Activation IS NULL OR @LegacyCount IS NULL OR @LegacyCount<0
    THROW 51207, 'Production verification must already be active with its singleton policy intact. Do NOT rerun activation.', 1;
IF @AlreadyApplied=0 AND (COL_LENGTH('dbo.AspNetUsers','CredentialsChangedAtUtc') IS NOT NULL
    OR OBJECT_ID('dbo.GoogleAuthenticationAttempts') IS NOT NULL OR OBJECT_ID('dbo.PasswordRecoveryRequests') IS NOT NULL OR OBJECT_ID('dbo.PasswordRecoveryStates') IS NOT NULL)
    THROW 51208, 'Partial authentication schema exists without matching history. Stop for review.', 1;

-- Change these ONLY after backups and all-instance maintenance are confirmed.
-- Shared-host @@SERVERNAME can differ from the connection's DNS alias: verify
-- sql8007.site4now.net in SSMS connection properties, then acknowledge it here.
DECLARE @ConnectedToExpectedServerConfirmed bit = 1;
DECLARE @AllAccountWritersStopped bit = 1;
DECLARE @BackupConfirmed bit = 1;
IF @ConnectedToExpectedServerConfirmed<>1 OR @AllAccountWritersStopped<>1 OR @BackupConfirmed<>1
    THROW 51220, 'Confirm the SSMS server, verified backups and ALL stopped writers before executing.', 1;
BEGIN TRY
    SET TRANSACTION ISOLATION LEVEL SERIALIZABLE;
    SET LOCK_TIMEOUT 15000;
    BEGIN TRANSACTION;
    DECLARE @LockResult int;
    EXEC @LockResult=sys.sp_getapplock @Resource=N'IGES.AuthenticationRelease.20261201',@LockMode='Exclusive',@LockOwner='Transaction',@LockTimeout=0;
    IF @LockResult<0 THROW 51221, 'Another authentication migration is running.', 1;
    SELECT @AlreadyApplied=CASE WHEN EXISTS(SELECT 1 FROM dbo.__EFMigrationsHistory WITH(UPDLOCK,HOLDLOCK)
        WHERE MigrationId=N'20261129113058_AuthenticationRecoveryAndGoogle') THEN 1 ELSE 0 END;
EXEC sys.sp_executesql N'
DECLARE @Columns TABLE (SchemaName sysname, TableName sysname, ColumnName sysname, StoreType nvarchar(128), IsNullable bit);
INSERT INTO @Columns VALUES
(N''dbo'',N''AccountEmailThrottles'',N''UserId'',N''nvarchar(450)'',0),
(N''dbo'',N''AccountEmailThrottles'',N''Purpose'',N''nvarchar(32)'',0),
(N''dbo'',N''AccountEmailThrottles'',N''Attempts'',N''int'',0),
(N''dbo'',N''AccountEmailThrottles'',N''NextAllowedAt'',N''datetime2'',0),
(N''dbo'',N''AccountEmailThrottles'',N''WindowStart'',N''datetime2'',0),
(N''dbo'',N''ApiKeys'',N''Id'',N''int'',0),
(N''dbo'',N''ApiKeys'',N''AppName'',N''nvarchar(200)'',0),
(N''dbo'',N''ApiKeys'',N''CreationDateUtc'',N''datetimeoffset'',0),
(N''dbo'',N''ApiKeys'',N''ExpiresAtUtc'',N''datetimeoffset'',1),
(N''dbo'',N''ApiKeys'',N''Key'',N''nvarchar(256)'',0),
(N''dbo'',N''AspNetRoleClaims'',N''Id'',N''int'',0),
(N''dbo'',N''AspNetRoleClaims'',N''ClaimType'',N''nvarchar(max)'',1),
(N''dbo'',N''AspNetRoleClaims'',N''ClaimValue'',N''nvarchar(max)'',1),
(N''dbo'',N''AspNetRoleClaims'',N''RoleId'',N''nvarchar(450)'',0),
(N''dbo'',N''AspNetRoles'',N''Id'',N''nvarchar(450)'',0),
(N''dbo'',N''AspNetRoles'',N''ConcurrencyStamp'',N''nvarchar(max)'',1),
(N''dbo'',N''AspNetRoles'',N''Name'',N''nvarchar(256)'',1),
(N''dbo'',N''AspNetRoles'',N''NormalizedName'',N''nvarchar(256)'',1),
(N''dbo'',N''AspNetUserClaims'',N''Id'',N''int'',0),
(N''dbo'',N''AspNetUserClaims'',N''ClaimType'',N''nvarchar(max)'',1),
(N''dbo'',N''AspNetUserClaims'',N''ClaimValue'',N''nvarchar(max)'',1),
(N''dbo'',N''AspNetUserClaims'',N''UserId'',N''nvarchar(450)'',0),
(N''dbo'',N''AspNetUserLogins'',N''LoginProvider'',N''nvarchar(450)'',0),
(N''dbo'',N''AspNetUserLogins'',N''ProviderKey'',N''nvarchar(450)'',0),
(N''dbo'',N''AspNetUserLogins'',N''ProviderDisplayName'',N''nvarchar(max)'',1),
(N''dbo'',N''AspNetUserLogins'',N''UserId'',N''nvarchar(450)'',0),
(N''dbo'',N''AspNetUserRoles'',N''UserId'',N''nvarchar(450)'',0),
(N''dbo'',N''AspNetUserRoles'',N''RoleId'',N''nvarchar(450)'',0),
(N''dbo'',N''AspNetUsers'',N''Id'',N''nvarchar(450)'',0),
(N''dbo'',N''AspNetUsers'',N''AccessFailedCount'',N''int'',0),
(N''dbo'',N''AspNetUsers'',N''ConcurrencyStamp'',N''nvarchar(max)'',1),
(N''dbo'',N''AspNetUsers'',N''Email'',N''nvarchar(256)'',1),
(N''dbo'',N''AspNetUsers'',N''EmailConfirmed'',N''bit'',0),
(N''dbo'',N''AspNetUsers'',N''FirstName'',N''nvarchar(max)'',0),
(N''dbo'',N''AspNetUsers'',N''LastName'',N''nvarchar(max)'',0),
(N''dbo'',N''AspNetUsers'',N''LockoutEnabled'',N''bit'',0),
(N''dbo'',N''AspNetUsers'',N''LockoutEnd'',N''datetimeoffset'',1),
(N''dbo'',N''AspNetUsers'',N''NormalizedEmail'',N''nvarchar(256)'',1),
(N''dbo'',N''AspNetUsers'',N''NormalizedUserName'',N''nvarchar(256)'',1),
(N''dbo'',N''AspNetUsers'',N''PasswordHash'',N''nvarchar(max)'',1),
(N''dbo'',N''AspNetUsers'',N''PhoneNumber'',N''nvarchar(max)'',1),
(N''dbo'',N''AspNetUsers'',N''PhoneNumberConfirmed'',N''bit'',0),
(N''dbo'',N''AspNetUsers'',N''SecurityStamp'',N''nvarchar(max)'',1),
(N''dbo'',N''AspNetUsers'',N''TwoFactorEnabled'',N''bit'',0),
(N''dbo'',N''AspNetUsers'',N''UserName'',N''nvarchar(256)'',1),
(N''dbo'',N''AspNetUserTokens'',N''UserId'',N''nvarchar(450)'',0),
(N''dbo'',N''AspNetUserTokens'',N''LoginProvider'',N''nvarchar(450)'',0),
(N''dbo'',N''AspNetUserTokens'',N''Name'',N''nvarchar(450)'',0),
(N''dbo'',N''AspNetUserTokens'',N''Value'',N''nvarchar(max)'',1),
(N''dbo'',N''BookingRooms'',N''BookingId'',N''int'',0),
(N''dbo'',N''BookingRooms'',N''RoomId'',N''int'',0),
(N''dbo'',N''BookingRooms'',N''Guests'',N''int'',1),
(N''dbo'',N''BookingRooms'',N''NightlyRate'',N''decimal(18,2)'',0),
(N''dbo'',N''Bookings'',N''Id'',N''int'',0),
(N''dbo'',N''Bookings'',N''ActualCheckInAt'',N''datetime2'',1),
(N''dbo'',N''Bookings'',N''ActualCheckOutAt'',N''datetime2'',1),
(N''dbo'',N''Bookings'',N''CheckIn'',N''date'',0),
(N''dbo'',N''Bookings'',N''CheckOut'',N''date'',0),
(N''dbo'',N''Bookings'',N''ClientRequestId'',N''uniqueidentifier'',1),
(N''dbo'',N''Bookings'',N''CreateAt'',N''datetime2'',0),
(N''dbo'',N''Bookings'',N''CreateRequestHash'',N''varchar(64)'',1),
(N''dbo'',N''Bookings'',N''Guest'',N''int'',0),
(N''dbo'',N''Bookings'',N''HotelId'',N''int'',0),
(N''dbo'',N''Bookings'',N''Rooms'',N''int'',0),
(N''dbo'',N''Bookings'',N''RowVersion'',N''timestamp'',0),
(N''dbo'',N''Bookings'',N''Status'',N''nvarchar(20)'',0),
(N''dbo'',N''Bookings'',N''Totalprice'',N''decimal(18,2)'',0),
(N''dbo'',N''Bookings'',N''UpdateAt'',N''datetime2'',0),
(N''dbo'',N''Bookings'',N''UserId'',N''nvarchar(450)'',0),
(N''dbo'',N''BranchOfferings'',N''Id'',N''int'',0),
(N''dbo'',N''BranchOfferings'',N''Description'',N''nvarchar(2000)'',0),
(N''dbo'',N''BranchOfferings'',N''HotelId'',N''int'',0),
(N''dbo'',N''BranchOfferings'',N''ImageUrl'',N''nvarchar(1000)'',0),
(N''dbo'',N''BranchOfferings'',N''IsPublished'',N''bit'',0),
(N''dbo'',N''BranchOfferings'',N''Kind'',N''int'',0),
(N''dbo'',N''BranchOfferings'',N''Name'',N''nvarchar(150)'',0),
(N''dbo'',N''BranchOfferings'',N''OpeningHours'',N''nvarchar(300)'',0),
(N''dbo'',N''BranchOfferings'',N''Price'',N''decimal(18,2)'',1),
(N''dbo'',N''BranchWebsites'',N''HotelId'',N''int'',0),
(N''dbo'',N''BranchWebsites'',N''BookingPolicy'',N''nvarchar(max)'',0),
(N''dbo'',N''BranchWebsites'',N''BookingPolicyPublished'',N''bit'',0),
(N''dbo'',N''BranchWebsites'',N''CheckoutTime'',N''time'',0),
(N''dbo'',N''BranchWebsites'',N''ContactPublished'',N''bit'',0),
(N''dbo'',N''BranchWebsites'',N''DisplayName'',N''nvarchar(100)'',0),
(N''dbo'',N''BranchWebsites'',N''HeroBarImageUrl'',N''nvarchar(1000)'',0),
(N''dbo'',N''BranchWebsites'',N''HeroImageUrl'',N''nvarchar(1000)'',0),
(N''dbo'',N''BranchWebsites'',N''HeroKitchenImageUrl'',N''nvarchar(1000)'',0),
(N''dbo'',N''BranchWebsites'',N''HeroPoolImageUrl'',N''nvarchar(1000)'',0),
(N''dbo'',N''BranchWebsites'',N''HeroRoomImageUrl'',N''nvarchar(1000)'',0),
(N''dbo'',N''BranchWebsites'',N''Phone'',N''nvarchar(30)'',0),
(N''dbo'',N''BranchWebsites'',N''PrivacyPolicy'',N''nvarchar(max)'',0),
(N''dbo'',N''BranchWebsites'',N''PrivacyPublished'',N''bit'',0),
(N''dbo'',N''BranchWebsites'',N''PublicEmail'',N''nvarchar(254)'',0),
(N''dbo'',N''BrowserRefreshTokens'',N''Hash'',N''varchar(64)'',0),
(N''dbo'',N''BrowserRefreshTokens'',N''SessionId'',N''uniqueidentifier'',0),
(N''dbo'',N''BrowserRefreshTokens'',N''Used'',N''bit'',0),
(N''dbo'',N''BrowserSessions'',N''Id'',N''uniqueidentifier'',0),
(N''dbo'',N''BrowserSessions'',N''ExpiresAt'',N''datetime2'',0),
(N''dbo'',N''BrowserSessions'',N''IdleUntil'',N''datetime2'',0),
(N''dbo'',N''BrowserSessions'',N''Revoked'',N''bit'',0),
(N''dbo'',N''BrowserSessions'',N''SecurityStamp'',N''nvarchar(128)'',0),
(N''dbo'',N''BrowserSessions'',N''UserId'',N''nvarchar(450)'',0),
(N''dbo'',N''Countries'',N''CountryId'',N''int'',0),
(N''dbo'',N''Countries'',N''Name'',N''nvarchar(100)'',0),
(N''dbo'',N''Countries'',N''ShortName'',N''nvarchar(10)'',0),
(N''dbo'',N''EmailVerificationStates'',N''Id'',N''int'',0),
(N''dbo'',N''EmailVerificationStates'',N''ActivatedAt'',N''datetime2'',1),
(N''dbo'',N''EmailVerificationStates'',N''DailyAttempts'',N''int'',0),
(N''dbo'',N''EmailVerificationStates'',N''DayStart'',N''datetime2'',0),
(N''dbo'',N''EmailVerificationStates'',N''LegacyAccountsConfirmed'',N''int'',0),
(N''dbo'',N''EmailVerificationStates'',N''MonthStart'',N''datetime2'',0),
(N''dbo'',N''EmailVerificationStates'',N''MonthlyAttempts'',N''int'',0),
(N''dbo'',N''EmailVerificationStates'',N''NextSendAt'',N''datetime2'',0),
(N''dbo'',N''HotelAdmins'',N''Id'',N''int'',0),
(N''dbo'',N''HotelAdmins'',N''HotelId'',N''int'',0),
(N''dbo'',N''HotelAdmins'',N''UserId'',N''nvarchar(450)'',0),
(N''dbo'',N''HotelMessageReplies'',N''Id'',N''uniqueidentifier'',0),
(N''dbo'',N''HotelMessageReplies'',N''AdministratorId'',N''nvarchar(450)'',0),
(N''dbo'',N''HotelMessageReplies'',N''Body'',N''nvarchar(max)'',0),
(N''dbo'',N''HotelMessageReplies'',N''CreatedAt'',N''datetime2'',0),
(N''dbo'',N''HotelMessageReplies'',N''DeliveryStatus'',N''nvarchar(30)'',0),
(N''dbo'',N''HotelMessageReplies'',N''HotelMessageId'',N''int'',0),
(N''dbo'',N''HotelMessages'',N''Id'',N''int'',0),
(N''dbo'',N''HotelMessages'',N''Body'',N''nvarchar(max)'',0),
(N''dbo'',N''HotelMessages'',N''HotelId'',N''int'',0),
(N''dbo'',N''HotelMessages'',N''IsArchived'',N''bit'',0),
(N''dbo'',N''HotelMessages'',N''IsRead'',N''bit'',0),
(N''dbo'',N''HotelMessages'',N''ReceivedAt'',N''datetime2'',0),
(N''dbo'',N''HotelMessages'',N''SenderEmail'',N''nvarchar(254)'',0),
(N''dbo'',N''HotelMessages'',N''SenderName'',N''nvarchar(100)'',0),
(N''dbo'',N''HotelMessages'',N''Subject'',N''nvarchar(200)'',0),
(N''dbo'',N''Hotels'',N''Id'',N''int'',0),
(N''dbo'',N''Hotels'',N''Address'',N''nvarchar(150)'',0),
(N''dbo'',N''Hotels'',N''City'',N''nvarchar(100)'',0),
(N''dbo'',N''Hotels'',N''CountryId'',N''int'',0),
(N''dbo'',N''Hotels'',N''CurrencyCode'',N''nvarchar(3)'',0),
(N''dbo'',N''Hotels'',N''IsActive'',N''bit'',0),
(N''dbo'',N''Hotels'',N''IsDefaultBranch'',N''bit'',0),
(N''dbo'',N''Hotels'',N''Name'',N''nvarchar(100)'',0),
(N''dbo'',N''Hotels'',N''PerNightRate'',N''decimal(18,2)'',0),
(N''dbo'',N''Hotels'',N''Rating'',N''float'',0),
(N''dbo'',N''Hotels'',N''State'',N''nvarchar(100)'',0),
(N''dbo'',N''Hotels'',N''TimeZoneId'',N''nvarchar(100)'',0),
(N''dbo'',N''Hotels'',N''TotalRooms'',N''int'',0),
(N''dbo'',N''RoomPhotos'',N''Id'',N''int'',0),
(N''dbo'',N''RoomPhotos'',N''Caption'',N''nvarchar(200)'',0),
(N''dbo'',N''RoomPhotos'',N''Kind'',N''int'',0),
(N''dbo'',N''RoomPhotos'',N''RoomId'',N''int'',0),
(N''dbo'',N''RoomPhotos'',N''Url'',N''nvarchar(1000)'',0),
(N''dbo'',N''Rooms'',N''Id'',N''int'',0),
(N''dbo'',N''Rooms'',N''Amenities'',N''nvarchar(2000)'',0),
(N''dbo'',N''Rooms'',N''BedType'',N''nvarchar(100)'',0),
(N''dbo'',N''Rooms'',N''Description'',N''nvarchar(2000)'',0),
(N''dbo'',N''Rooms'',N''HotelId'',N''int'',0),
(N''dbo'',N''Rooms'',N''IsHoneymoonSuite'',N''bit'',0),
(N''dbo'',N''Rooms'',N''IsOperational'',N''bit'',0),
(N''dbo'',N''Rooms'',N''IsPublished'',N''bit'',0),
(N''dbo'',N''Rooms'',N''MaxGuests'',N''int'',0),
(N''dbo'',N''Rooms'',N''Number'',N''int'',0),
(N''dbo'',N''Rooms'',N''PerNightRate'',N''decimal(18,2)'',0),
(N''dbo'',N''Rooms'',N''SizeSquareMetres'',N''decimal(8,2)'',0);
DECLARE @Keys TABLE (SchemaName sysname, TableName sysname, KeyName sysname, KeyColumns nvarchar(max));
INSERT INTO @Keys VALUES
(N''dbo'',N''AccountEmailThrottles'',N''PK_AccountEmailThrottles'',N''UserId,Purpose''),
(N''dbo'',N''ApiKeys'',N''PK_ApiKeys'',N''Id''),
(N''dbo'',N''AspNetRoleClaims'',N''PK_AspNetRoleClaims'',N''Id''),
(N''dbo'',N''AspNetRoles'',N''PK_AspNetRoles'',N''Id''),
(N''dbo'',N''AspNetUserClaims'',N''PK_AspNetUserClaims'',N''Id''),
(N''dbo'',N''AspNetUserLogins'',N''PK_AspNetUserLogins'',N''LoginProvider,ProviderKey''),
(N''dbo'',N''AspNetUserRoles'',N''PK_AspNetUserRoles'',N''UserId,RoleId''),
(N''dbo'',N''AspNetUsers'',N''PK_AspNetUsers'',N''Id''),
(N''dbo'',N''AspNetUserTokens'',N''PK_AspNetUserTokens'',N''UserId,LoginProvider,Name''),
(N''dbo'',N''BookingRooms'',N''PK_BookingRooms'',N''BookingId,RoomId''),
(N''dbo'',N''Bookings'',N''PK_Bookings'',N''Id''),
(N''dbo'',N''BranchOfferings'',N''PK_BranchOfferings'',N''Id''),
(N''dbo'',N''BranchWebsites'',N''PK_BranchWebsites'',N''HotelId''),
(N''dbo'',N''BrowserRefreshTokens'',N''PK_BrowserRefreshTokens'',N''Hash''),
(N''dbo'',N''BrowserSessions'',N''PK_BrowserSessions'',N''Id''),
(N''dbo'',N''Countries'',N''PK_Countries'',N''CountryId''),
(N''dbo'',N''EmailVerificationStates'',N''PK_EmailVerificationStates'',N''Id''),
(N''dbo'',N''HotelAdmins'',N''PK_HotelAdmins'',N''Id''),
(N''dbo'',N''HotelMessageReplies'',N''PK_HotelMessageReplies'',N''Id''),
(N''dbo'',N''HotelMessages'',N''PK_HotelMessages'',N''Id''),
(N''dbo'',N''Hotels'',N''PK_Hotels'',N''Id''),
(N''dbo'',N''RoomPhotos'',N''PK_RoomPhotos'',N''Id''),
(N''dbo'',N''Rooms'',N''PK_Rooms'',N''Id'');

IF EXISTS (
    SELECT 1 FROM @Columns e
    LEFT JOIN sys.schemas s ON s.name=e.SchemaName
    LEFT JOIN sys.tables t ON t.schema_id=s.schema_id AND t.name=e.TableName
    LEFT JOIN sys.columns c ON c.object_id=t.object_id AND c.name=e.ColumnName
    OUTER APPLY (SELECT LOWER(TYPE_NAME(c.user_type_id)) AS TypeName) k
    OUTER APPLY (SELECT k.TypeName + CASE
      WHEN k.TypeName IN (''nvarchar'',''nchar'') THEN ''(''+CASE WHEN c.max_length=-1 THEN ''max'' ELSE CONVERT(varchar(10),c.max_length/2) END+'')''
      WHEN k.TypeName IN (''varchar'',''char'',''varbinary'',''binary'') THEN ''(''+CASE WHEN c.max_length=-1 THEN ''max'' ELSE CONVERT(varchar(10),c.max_length) END+'')''
      WHEN k.TypeName IN (''decimal'',''numeric'') THEN ''(''+CONVERT(varchar(10),c.precision)+'',''+CONVERT(varchar(10),c.scale)+'')''
      WHEN k.TypeName IN (''datetime2'',''datetimeoffset'',''time'') AND c.scale<>7 THEN ''(''+CONVERT(varchar(10),c.scale)+'')''
      ELSE '''' END AS StoreType) actual
    WHERE c.column_id IS NULL OR c.is_nullable<>e.IsNullable OR actual.StoreType<>e.StoreType
) THROW 51210, ''Schema mismatch: a required EF column is missing or has incompatible type/nullability. Stop for review.'', 1;
IF EXISTS (
    SELECT 1 FROM @Keys e
    LEFT JOIN sys.schemas s ON s.name=e.SchemaName
    LEFT JOIN sys.tables t ON t.schema_id=s.schema_id AND t.name=e.TableName
    LEFT JOIN sys.key_constraints p ON p.parent_object_id=t.object_id AND p.type=''PK'' AND p.name=e.KeyName
    OUTER APPLY (SELECT STUFF((SELECT '',''+c.name FROM sys.index_columns ic
       JOIN sys.columns c ON c.object_id=ic.object_id AND c.column_id=ic.column_id
       WHERE ic.object_id=t.object_id AND ic.index_id=p.unique_index_id AND ic.key_ordinal>0
       ORDER BY ic.key_ordinal FOR XML PATH(''''), TYPE).value(''.'',''nvarchar(max)''),1,1,'''') AS Names) cols
    WHERE p.object_id IS NULL OR cols.Names<>e.KeyColumns
) THROW 51211, ''Schema mismatch: a required primary key is missing or incompatible.'', 1;
';

CREATE TABLE #Preserved (ObjectId int PRIMARY KEY, QualifiedName nvarchar(517), ColumnsSql nvarchar(max), OrderSql nvarchar(max), DataHash varbinary(32));
DECLARE @Object int,@Name nvarchar(517),@Cols nvarchar(max),@Order nvarchar(max),@Sql nvarchar(max),@Hash varbinary(32),@AfterHash varbinary(32);
DECLARE preserve_cursor CURSOR LOCAL FAST_FORWARD FOR
    SELECT t.object_id,QUOTENAME(s.name)+'.'+QUOTENAME(t.name) FROM sys.tables t JOIN sys.schemas s ON s.schema_id=t.schema_id
    WHERE t.is_ms_shipped=0 AND NOT(s.name='dbo' AND t.name='__EFMigrationsHistory') ORDER BY s.name,t.name;
OPEN preserve_cursor; FETCH NEXT FROM preserve_cursor INTO @Object,@Name;
WHILE @@FETCH_STATUS=0
BEGIN
    SELECT @Cols=STUFF((SELECT ','+QUOTENAME(c.name) FROM sys.columns c WHERE c.object_id=@Object ORDER BY c.column_id FOR XML PATH(''),TYPE).value('.','nvarchar(max)'),1,1,'');
    SELECT @Order=STUFF((SELECT ','+QUOTENAME(c.name) FROM sys.key_constraints pk JOIN sys.index_columns ic ON ic.object_id=pk.parent_object_id AND ic.index_id=pk.unique_index_id JOIN sys.columns c ON c.object_id=ic.object_id AND c.column_id=ic.column_id WHERE pk.parent_object_id=@Object AND pk.type='PK' AND ic.key_ordinal>0 ORDER BY ic.key_ordinal FOR XML PATH(''),TYPE).value('.','nvarchar(max)'),1,1,'');
    IF @Order IS NULL THROW 51222, 'A pre-existing table lacks a deterministic primary key. Stop for review.', 1;
    SET @Sql=N'SELECT @h=HASHBYTES(''SHA2_256'',CONVERT(varbinary(max),COALESCE((SELECT '+@Cols+N' FROM '+@Name+N' WITH(TABLOCKX,HOLDLOCK) ORDER BY '+@Order+N' FOR JSON PATH,INCLUDE_NULL_VALUES),N''[]'')));';
    EXEC sys.sp_executesql @Sql,N'@h varbinary(32) OUTPUT',@h=@Hash OUTPUT;
    INSERT INTO #Preserved VALUES(@Object,@Name,@Cols,@Order,@Hash);
    FETCH NEXT FROM preserve_cursor INTO @Object,@Name;
END;
CLOSE preserve_cursor; DEALLOCATE preserve_cursor;

IF @AlreadyApplied=0
BEGIN
EXEC sys.sp_executesql N'
ALTER TABLE [dbo].[AspNetUsers] ADD [CredentialsChangedAtUtc] datetime2 NULL;

CREATE TABLE [dbo].[GoogleAuthenticationAttempts] (
    [Id] uniqueidentifier NOT NULL,
    [NonceHash] varchar(64) NOT NULL,
    [BrowserHash] varchar(64) NOT NULL,
    [Purpose] nvarchar(16) NOT NULL,
    [UserId] nvarchar(450) NULL,
    [SessionId] nvarchar(36) NULL,
    [SecurityStampHash] varchar(64) NULL,
    [CreatedAt] datetime2 NOT NULL,
    [ExpiresAt] datetime2 NOT NULL,
    [ConsumedAt] datetime2 NULL,
    CONSTRAINT [PK_GoogleAuthenticationAttempts] PRIMARY KEY ([Id]),
    CONSTRAINT [FK_GoogleAuthenticationAttempts_AspNetUsers_UserId] FOREIGN KEY ([UserId]) REFERENCES [dbo].[AspNetUsers] ([Id]) ON DELETE CASCADE
);

CREATE TABLE [dbo].[PasswordRecoveryRequests] (
    [Id] uniqueidentifier NOT NULL,
    [ProtectedEmail] nvarchar(2048) NOT NULL,
    [CreatedAt] datetime2 NOT NULL,
    [ClaimedAt] datetime2 NULL,
    CONSTRAINT [PK_PasswordRecoveryRequests] PRIMARY KEY ([Id])
);

CREATE TABLE [dbo].[PasswordRecoveryStates] (
    [UserId] nvarchar(450) NOT NULL,
    [ChallengeId] uniqueidentifier NOT NULL,
    [ProtectedOtpHash] nvarchar(2048) NULL,
    [Salt] nvarchar(32) NOT NULL,
    [OtpExpiresAt] datetime2 NOT NULL,
    [FailureWindowStart] datetime2 NOT NULL,
    [FailedAttempts] int NOT NULL,
    [SecurityStampHash] varchar(64) NOT NULL,
    [GrantHash] varchar(64) NULL,
    [GrantExpiresAt] datetime2 NULL,
    [UpdatedAt] datetime2 NOT NULL,
    CONSTRAINT [PK_PasswordRecoveryStates] PRIMARY KEY ([UserId]),
    CONSTRAINT [FK_PasswordRecoveryStates_AspNetUsers_UserId] FOREIGN KEY ([UserId]) REFERENCES [dbo].[AspNetUsers] ([Id]) ON DELETE CASCADE
);

CREATE INDEX [IX_GoogleAuthenticationAttempts_ExpiresAt] ON [dbo].[GoogleAuthenticationAttempts] ([ExpiresAt]);

CREATE INDEX [IX_GoogleAuthenticationAttempts_UserId] ON [dbo].[GoogleAuthenticationAttempts] ([UserId]);

CREATE INDEX [IX_PasswordRecoveryRequests_ClaimedAt_CreatedAt] ON [dbo].[PasswordRecoveryRequests] ([ClaimedAt], [CreatedAt]);

CREATE UNIQUE INDEX [IX_PasswordRecoveryStates_ChallengeId] ON [dbo].[PasswordRecoveryStates] ([ChallengeId]);

INSERT INTO [dbo].[__EFMigrationsHistory] ([MigrationId], [ProductVersion])
VALUES (N''20261129113058_AuthenticationRecoveryAndGoogle'', N''10.0.15'');
';
END;
EXEC sys.sp_executesql N'
DECLARE @Columns TABLE (SchemaName sysname, TableName sysname, ColumnName sysname, StoreType nvarchar(128), IsNullable bit);
INSERT INTO @Columns VALUES
(N''dbo'',N''AccountEmailThrottles'',N''UserId'',N''nvarchar(450)'',0),
(N''dbo'',N''AccountEmailThrottles'',N''Purpose'',N''nvarchar(32)'',0),
(N''dbo'',N''AccountEmailThrottles'',N''Attempts'',N''int'',0),
(N''dbo'',N''AccountEmailThrottles'',N''NextAllowedAt'',N''datetime2'',0),
(N''dbo'',N''AccountEmailThrottles'',N''WindowStart'',N''datetime2'',0),
(N''dbo'',N''ApiKeys'',N''Id'',N''int'',0),
(N''dbo'',N''ApiKeys'',N''AppName'',N''nvarchar(200)'',0),
(N''dbo'',N''ApiKeys'',N''CreationDateUtc'',N''datetimeoffset'',0),
(N''dbo'',N''ApiKeys'',N''ExpiresAtUtc'',N''datetimeoffset'',1),
(N''dbo'',N''ApiKeys'',N''Key'',N''nvarchar(256)'',0),
(N''dbo'',N''AspNetRoleClaims'',N''Id'',N''int'',0),
(N''dbo'',N''AspNetRoleClaims'',N''ClaimType'',N''nvarchar(max)'',1),
(N''dbo'',N''AspNetRoleClaims'',N''ClaimValue'',N''nvarchar(max)'',1),
(N''dbo'',N''AspNetRoleClaims'',N''RoleId'',N''nvarchar(450)'',0),
(N''dbo'',N''AspNetRoles'',N''Id'',N''nvarchar(450)'',0),
(N''dbo'',N''AspNetRoles'',N''ConcurrencyStamp'',N''nvarchar(max)'',1),
(N''dbo'',N''AspNetRoles'',N''Name'',N''nvarchar(256)'',1),
(N''dbo'',N''AspNetRoles'',N''NormalizedName'',N''nvarchar(256)'',1),
(N''dbo'',N''AspNetUserClaims'',N''Id'',N''int'',0),
(N''dbo'',N''AspNetUserClaims'',N''ClaimType'',N''nvarchar(max)'',1),
(N''dbo'',N''AspNetUserClaims'',N''ClaimValue'',N''nvarchar(max)'',1),
(N''dbo'',N''AspNetUserClaims'',N''UserId'',N''nvarchar(450)'',0),
(N''dbo'',N''AspNetUserLogins'',N''LoginProvider'',N''nvarchar(450)'',0),
(N''dbo'',N''AspNetUserLogins'',N''ProviderKey'',N''nvarchar(450)'',0),
(N''dbo'',N''AspNetUserLogins'',N''ProviderDisplayName'',N''nvarchar(max)'',1),
(N''dbo'',N''AspNetUserLogins'',N''UserId'',N''nvarchar(450)'',0),
(N''dbo'',N''AspNetUserRoles'',N''UserId'',N''nvarchar(450)'',0),
(N''dbo'',N''AspNetUserRoles'',N''RoleId'',N''nvarchar(450)'',0),
(N''dbo'',N''AspNetUsers'',N''Id'',N''nvarchar(450)'',0),
(N''dbo'',N''AspNetUsers'',N''AccessFailedCount'',N''int'',0),
(N''dbo'',N''AspNetUsers'',N''ConcurrencyStamp'',N''nvarchar(max)'',1),
(N''dbo'',N''AspNetUsers'',N''CredentialsChangedAtUtc'',N''datetime2'',1),
(N''dbo'',N''AspNetUsers'',N''Email'',N''nvarchar(256)'',1),
(N''dbo'',N''AspNetUsers'',N''EmailConfirmed'',N''bit'',0),
(N''dbo'',N''AspNetUsers'',N''FirstName'',N''nvarchar(max)'',0),
(N''dbo'',N''AspNetUsers'',N''LastName'',N''nvarchar(max)'',0),
(N''dbo'',N''AspNetUsers'',N''LockoutEnabled'',N''bit'',0),
(N''dbo'',N''AspNetUsers'',N''LockoutEnd'',N''datetimeoffset'',1),
(N''dbo'',N''AspNetUsers'',N''NormalizedEmail'',N''nvarchar(256)'',1),
(N''dbo'',N''AspNetUsers'',N''NormalizedUserName'',N''nvarchar(256)'',1),
(N''dbo'',N''AspNetUsers'',N''PasswordHash'',N''nvarchar(max)'',1),
(N''dbo'',N''AspNetUsers'',N''PhoneNumber'',N''nvarchar(max)'',1),
(N''dbo'',N''AspNetUsers'',N''PhoneNumberConfirmed'',N''bit'',0),
(N''dbo'',N''AspNetUsers'',N''SecurityStamp'',N''nvarchar(max)'',1),
(N''dbo'',N''AspNetUsers'',N''TwoFactorEnabled'',N''bit'',0),
(N''dbo'',N''AspNetUsers'',N''UserName'',N''nvarchar(256)'',1),
(N''dbo'',N''AspNetUserTokens'',N''UserId'',N''nvarchar(450)'',0),
(N''dbo'',N''AspNetUserTokens'',N''LoginProvider'',N''nvarchar(450)'',0),
(N''dbo'',N''AspNetUserTokens'',N''Name'',N''nvarchar(450)'',0),
(N''dbo'',N''AspNetUserTokens'',N''Value'',N''nvarchar(max)'',1),
(N''dbo'',N''BookingRooms'',N''BookingId'',N''int'',0),
(N''dbo'',N''BookingRooms'',N''RoomId'',N''int'',0),
(N''dbo'',N''BookingRooms'',N''Guests'',N''int'',1),
(N''dbo'',N''BookingRooms'',N''NightlyRate'',N''decimal(18,2)'',0),
(N''dbo'',N''Bookings'',N''Id'',N''int'',0),
(N''dbo'',N''Bookings'',N''ActualCheckInAt'',N''datetime2'',1),
(N''dbo'',N''Bookings'',N''ActualCheckOutAt'',N''datetime2'',1),
(N''dbo'',N''Bookings'',N''CheckIn'',N''date'',0),
(N''dbo'',N''Bookings'',N''CheckOut'',N''date'',0),
(N''dbo'',N''Bookings'',N''ClientRequestId'',N''uniqueidentifier'',1),
(N''dbo'',N''Bookings'',N''CreateAt'',N''datetime2'',0),
(N''dbo'',N''Bookings'',N''CreateRequestHash'',N''varchar(64)'',1),
(N''dbo'',N''Bookings'',N''Guest'',N''int'',0),
(N''dbo'',N''Bookings'',N''HotelId'',N''int'',0),
(N''dbo'',N''Bookings'',N''Rooms'',N''int'',0),
(N''dbo'',N''Bookings'',N''RowVersion'',N''timestamp'',0),
(N''dbo'',N''Bookings'',N''Status'',N''nvarchar(20)'',0),
(N''dbo'',N''Bookings'',N''Totalprice'',N''decimal(18,2)'',0),
(N''dbo'',N''Bookings'',N''UpdateAt'',N''datetime2'',0),
(N''dbo'',N''Bookings'',N''UserId'',N''nvarchar(450)'',0),
(N''dbo'',N''BranchOfferings'',N''Id'',N''int'',0),
(N''dbo'',N''BranchOfferings'',N''Description'',N''nvarchar(2000)'',0),
(N''dbo'',N''BranchOfferings'',N''HotelId'',N''int'',0),
(N''dbo'',N''BranchOfferings'',N''ImageUrl'',N''nvarchar(1000)'',0),
(N''dbo'',N''BranchOfferings'',N''IsPublished'',N''bit'',0),
(N''dbo'',N''BranchOfferings'',N''Kind'',N''int'',0),
(N''dbo'',N''BranchOfferings'',N''Name'',N''nvarchar(150)'',0),
(N''dbo'',N''BranchOfferings'',N''OpeningHours'',N''nvarchar(300)'',0),
(N''dbo'',N''BranchOfferings'',N''Price'',N''decimal(18,2)'',1),
(N''dbo'',N''BranchWebsites'',N''HotelId'',N''int'',0),
(N''dbo'',N''BranchWebsites'',N''BookingPolicy'',N''nvarchar(max)'',0),
(N''dbo'',N''BranchWebsites'',N''BookingPolicyPublished'',N''bit'',0),
(N''dbo'',N''BranchWebsites'',N''CheckoutTime'',N''time'',0),
(N''dbo'',N''BranchWebsites'',N''ContactPublished'',N''bit'',0),
(N''dbo'',N''BranchWebsites'',N''DisplayName'',N''nvarchar(100)'',0),
(N''dbo'',N''BranchWebsites'',N''HeroBarImageUrl'',N''nvarchar(1000)'',0),
(N''dbo'',N''BranchWebsites'',N''HeroImageUrl'',N''nvarchar(1000)'',0),
(N''dbo'',N''BranchWebsites'',N''HeroKitchenImageUrl'',N''nvarchar(1000)'',0),
(N''dbo'',N''BranchWebsites'',N''HeroPoolImageUrl'',N''nvarchar(1000)'',0),
(N''dbo'',N''BranchWebsites'',N''HeroRoomImageUrl'',N''nvarchar(1000)'',0),
(N''dbo'',N''BranchWebsites'',N''Phone'',N''nvarchar(30)'',0),
(N''dbo'',N''BranchWebsites'',N''PrivacyPolicy'',N''nvarchar(max)'',0),
(N''dbo'',N''BranchWebsites'',N''PrivacyPublished'',N''bit'',0),
(N''dbo'',N''BranchWebsites'',N''PublicEmail'',N''nvarchar(254)'',0),
(N''dbo'',N''BrowserRefreshTokens'',N''Hash'',N''varchar(64)'',0),
(N''dbo'',N''BrowserRefreshTokens'',N''SessionId'',N''uniqueidentifier'',0),
(N''dbo'',N''BrowserRefreshTokens'',N''Used'',N''bit'',0),
(N''dbo'',N''BrowserSessions'',N''Id'',N''uniqueidentifier'',0),
(N''dbo'',N''BrowserSessions'',N''ExpiresAt'',N''datetime2'',0),
(N''dbo'',N''BrowserSessions'',N''IdleUntil'',N''datetime2'',0),
(N''dbo'',N''BrowserSessions'',N''Revoked'',N''bit'',0),
(N''dbo'',N''BrowserSessions'',N''SecurityStamp'',N''nvarchar(128)'',0),
(N''dbo'',N''BrowserSessions'',N''UserId'',N''nvarchar(450)'',0),
(N''dbo'',N''Countries'',N''CountryId'',N''int'',0),
(N''dbo'',N''Countries'',N''Name'',N''nvarchar(100)'',0),
(N''dbo'',N''Countries'',N''ShortName'',N''nvarchar(10)'',0),
(N''dbo'',N''EmailVerificationStates'',N''Id'',N''int'',0),
(N''dbo'',N''EmailVerificationStates'',N''ActivatedAt'',N''datetime2'',1),
(N''dbo'',N''EmailVerificationStates'',N''DailyAttempts'',N''int'',0),
(N''dbo'',N''EmailVerificationStates'',N''DayStart'',N''datetime2'',0),
(N''dbo'',N''EmailVerificationStates'',N''LegacyAccountsConfirmed'',N''int'',0),
(N''dbo'',N''EmailVerificationStates'',N''MonthStart'',N''datetime2'',0),
(N''dbo'',N''EmailVerificationStates'',N''MonthlyAttempts'',N''int'',0),
(N''dbo'',N''EmailVerificationStates'',N''NextSendAt'',N''datetime2'',0),
(N''dbo'',N''GoogleAuthenticationAttempts'',N''Id'',N''uniqueidentifier'',0),
(N''dbo'',N''GoogleAuthenticationAttempts'',N''BrowserHash'',N''varchar(64)'',0),
(N''dbo'',N''GoogleAuthenticationAttempts'',N''ConsumedAt'',N''datetime2'',1),
(N''dbo'',N''GoogleAuthenticationAttempts'',N''CreatedAt'',N''datetime2'',0),
(N''dbo'',N''GoogleAuthenticationAttempts'',N''ExpiresAt'',N''datetime2'',0),
(N''dbo'',N''GoogleAuthenticationAttempts'',N''NonceHash'',N''varchar(64)'',0),
(N''dbo'',N''GoogleAuthenticationAttempts'',N''Purpose'',N''nvarchar(16)'',0),
(N''dbo'',N''GoogleAuthenticationAttempts'',N''SecurityStampHash'',N''varchar(64)'',1),
(N''dbo'',N''GoogleAuthenticationAttempts'',N''SessionId'',N''nvarchar(36)'',1),
(N''dbo'',N''GoogleAuthenticationAttempts'',N''UserId'',N''nvarchar(450)'',1),
(N''dbo'',N''HotelAdmins'',N''Id'',N''int'',0),
(N''dbo'',N''HotelAdmins'',N''HotelId'',N''int'',0),
(N''dbo'',N''HotelAdmins'',N''UserId'',N''nvarchar(450)'',0),
(N''dbo'',N''HotelMessageReplies'',N''Id'',N''uniqueidentifier'',0),
(N''dbo'',N''HotelMessageReplies'',N''AdministratorId'',N''nvarchar(450)'',0),
(N''dbo'',N''HotelMessageReplies'',N''Body'',N''nvarchar(max)'',0),
(N''dbo'',N''HotelMessageReplies'',N''CreatedAt'',N''datetime2'',0),
(N''dbo'',N''HotelMessageReplies'',N''DeliveryStatus'',N''nvarchar(30)'',0),
(N''dbo'',N''HotelMessageReplies'',N''HotelMessageId'',N''int'',0),
(N''dbo'',N''HotelMessages'',N''Id'',N''int'',0),
(N''dbo'',N''HotelMessages'',N''Body'',N''nvarchar(max)'',0),
(N''dbo'',N''HotelMessages'',N''HotelId'',N''int'',0),
(N''dbo'',N''HotelMessages'',N''IsArchived'',N''bit'',0),
(N''dbo'',N''HotelMessages'',N''IsRead'',N''bit'',0),
(N''dbo'',N''HotelMessages'',N''ReceivedAt'',N''datetime2'',0),
(N''dbo'',N''HotelMessages'',N''SenderEmail'',N''nvarchar(254)'',0),
(N''dbo'',N''HotelMessages'',N''SenderName'',N''nvarchar(100)'',0),
(N''dbo'',N''HotelMessages'',N''Subject'',N''nvarchar(200)'',0),
(N''dbo'',N''Hotels'',N''Id'',N''int'',0),
(N''dbo'',N''Hotels'',N''Address'',N''nvarchar(150)'',0),
(N''dbo'',N''Hotels'',N''City'',N''nvarchar(100)'',0),
(N''dbo'',N''Hotels'',N''CountryId'',N''int'',0),
(N''dbo'',N''Hotels'',N''CurrencyCode'',N''nvarchar(3)'',0),
(N''dbo'',N''Hotels'',N''IsActive'',N''bit'',0),
(N''dbo'',N''Hotels'',N''IsDefaultBranch'',N''bit'',0),
(N''dbo'',N''Hotels'',N''Name'',N''nvarchar(100)'',0),
(N''dbo'',N''Hotels'',N''PerNightRate'',N''decimal(18,2)'',0),
(N''dbo'',N''Hotels'',N''Rating'',N''float'',0),
(N''dbo'',N''Hotels'',N''State'',N''nvarchar(100)'',0),
(N''dbo'',N''Hotels'',N''TimeZoneId'',N''nvarchar(100)'',0),
(N''dbo'',N''Hotels'',N''TotalRooms'',N''int'',0),
(N''dbo'',N''PasswordRecoveryRequests'',N''Id'',N''uniqueidentifier'',0),
(N''dbo'',N''PasswordRecoveryRequests'',N''ClaimedAt'',N''datetime2'',1),
(N''dbo'',N''PasswordRecoveryRequests'',N''CreatedAt'',N''datetime2'',0),
(N''dbo'',N''PasswordRecoveryRequests'',N''ProtectedEmail'',N''nvarchar(2048)'',0),
(N''dbo'',N''PasswordRecoveryStates'',N''UserId'',N''nvarchar(450)'',0),
(N''dbo'',N''PasswordRecoveryStates'',N''ChallengeId'',N''uniqueidentifier'',0),
(N''dbo'',N''PasswordRecoveryStates'',N''FailedAttempts'',N''int'',0),
(N''dbo'',N''PasswordRecoveryStates'',N''FailureWindowStart'',N''datetime2'',0),
(N''dbo'',N''PasswordRecoveryStates'',N''GrantExpiresAt'',N''datetime2'',1),
(N''dbo'',N''PasswordRecoveryStates'',N''GrantHash'',N''varchar(64)'',1),
(N''dbo'',N''PasswordRecoveryStates'',N''OtpExpiresAt'',N''datetime2'',0),
(N''dbo'',N''PasswordRecoveryStates'',N''ProtectedOtpHash'',N''nvarchar(2048)'',1),
(N''dbo'',N''PasswordRecoveryStates'',N''Salt'',N''nvarchar(32)'',0),
(N''dbo'',N''PasswordRecoveryStates'',N''SecurityStampHash'',N''varchar(64)'',0),
(N''dbo'',N''PasswordRecoveryStates'',N''UpdatedAt'',N''datetime2'',0),
(N''dbo'',N''RoomPhotos'',N''Id'',N''int'',0),
(N''dbo'',N''RoomPhotos'',N''Caption'',N''nvarchar(200)'',0),
(N''dbo'',N''RoomPhotos'',N''Kind'',N''int'',0),
(N''dbo'',N''RoomPhotos'',N''RoomId'',N''int'',0),
(N''dbo'',N''RoomPhotos'',N''Url'',N''nvarchar(1000)'',0),
(N''dbo'',N''Rooms'',N''Id'',N''int'',0),
(N''dbo'',N''Rooms'',N''Amenities'',N''nvarchar(2000)'',0),
(N''dbo'',N''Rooms'',N''BedType'',N''nvarchar(100)'',0),
(N''dbo'',N''Rooms'',N''Description'',N''nvarchar(2000)'',0),
(N''dbo'',N''Rooms'',N''HotelId'',N''int'',0),
(N''dbo'',N''Rooms'',N''IsHoneymoonSuite'',N''bit'',0),
(N''dbo'',N''Rooms'',N''IsOperational'',N''bit'',0),
(N''dbo'',N''Rooms'',N''IsPublished'',N''bit'',0),
(N''dbo'',N''Rooms'',N''MaxGuests'',N''int'',0),
(N''dbo'',N''Rooms'',N''Number'',N''int'',0),
(N''dbo'',N''Rooms'',N''PerNightRate'',N''decimal(18,2)'',0),
(N''dbo'',N''Rooms'',N''SizeSquareMetres'',N''decimal(8,2)'',0);
DECLARE @Keys TABLE (SchemaName sysname, TableName sysname, KeyName sysname, KeyColumns nvarchar(max));
INSERT INTO @Keys VALUES
(N''dbo'',N''AccountEmailThrottles'',N''PK_AccountEmailThrottles'',N''UserId,Purpose''),
(N''dbo'',N''ApiKeys'',N''PK_ApiKeys'',N''Id''),
(N''dbo'',N''AspNetRoleClaims'',N''PK_AspNetRoleClaims'',N''Id''),
(N''dbo'',N''AspNetRoles'',N''PK_AspNetRoles'',N''Id''),
(N''dbo'',N''AspNetUserClaims'',N''PK_AspNetUserClaims'',N''Id''),
(N''dbo'',N''AspNetUserLogins'',N''PK_AspNetUserLogins'',N''LoginProvider,ProviderKey''),
(N''dbo'',N''AspNetUserRoles'',N''PK_AspNetUserRoles'',N''UserId,RoleId''),
(N''dbo'',N''AspNetUsers'',N''PK_AspNetUsers'',N''Id''),
(N''dbo'',N''AspNetUserTokens'',N''PK_AspNetUserTokens'',N''UserId,LoginProvider,Name''),
(N''dbo'',N''BookingRooms'',N''PK_BookingRooms'',N''BookingId,RoomId''),
(N''dbo'',N''Bookings'',N''PK_Bookings'',N''Id''),
(N''dbo'',N''BranchOfferings'',N''PK_BranchOfferings'',N''Id''),
(N''dbo'',N''BranchWebsites'',N''PK_BranchWebsites'',N''HotelId''),
(N''dbo'',N''BrowserRefreshTokens'',N''PK_BrowserRefreshTokens'',N''Hash''),
(N''dbo'',N''BrowserSessions'',N''PK_BrowserSessions'',N''Id''),
(N''dbo'',N''Countries'',N''PK_Countries'',N''CountryId''),
(N''dbo'',N''EmailVerificationStates'',N''PK_EmailVerificationStates'',N''Id''),
(N''dbo'',N''GoogleAuthenticationAttempts'',N''PK_GoogleAuthenticationAttempts'',N''Id''),
(N''dbo'',N''HotelAdmins'',N''PK_HotelAdmins'',N''Id''),
(N''dbo'',N''HotelMessageReplies'',N''PK_HotelMessageReplies'',N''Id''),
(N''dbo'',N''HotelMessages'',N''PK_HotelMessages'',N''Id''),
(N''dbo'',N''Hotels'',N''PK_Hotels'',N''Id''),
(N''dbo'',N''PasswordRecoveryRequests'',N''PK_PasswordRecoveryRequests'',N''Id''),
(N''dbo'',N''PasswordRecoveryStates'',N''PK_PasswordRecoveryStates'',N''UserId''),
(N''dbo'',N''RoomPhotos'',N''PK_RoomPhotos'',N''Id''),
(N''dbo'',N''Rooms'',N''PK_Rooms'',N''Id'');

IF EXISTS (
    SELECT 1 FROM @Columns e
    LEFT JOIN sys.schemas s ON s.name=e.SchemaName
    LEFT JOIN sys.tables t ON t.schema_id=s.schema_id AND t.name=e.TableName
    LEFT JOIN sys.columns c ON c.object_id=t.object_id AND c.name=e.ColumnName
    OUTER APPLY (SELECT LOWER(TYPE_NAME(c.user_type_id)) AS TypeName) k
    OUTER APPLY (SELECT k.TypeName + CASE
      WHEN k.TypeName IN (''nvarchar'',''nchar'') THEN ''(''+CASE WHEN c.max_length=-1 THEN ''max'' ELSE CONVERT(varchar(10),c.max_length/2) END+'')''
      WHEN k.TypeName IN (''varchar'',''char'',''varbinary'',''binary'') THEN ''(''+CASE WHEN c.max_length=-1 THEN ''max'' ELSE CONVERT(varchar(10),c.max_length) END+'')''
      WHEN k.TypeName IN (''decimal'',''numeric'') THEN ''(''+CONVERT(varchar(10),c.precision)+'',''+CONVERT(varchar(10),c.scale)+'')''
      WHEN k.TypeName IN (''datetime2'',''datetimeoffset'',''time'') AND c.scale<>7 THEN ''(''+CONVERT(varchar(10),c.scale)+'')''
      ELSE '''' END AS StoreType) actual
    WHERE c.column_id IS NULL OR c.is_nullable<>e.IsNullable OR actual.StoreType<>e.StoreType
) THROW 51210, ''Schema mismatch: a required EF column is missing or has incompatible type/nullability. Stop for review.'', 1;
IF EXISTS (
    SELECT 1 FROM @Keys e
    LEFT JOIN sys.schemas s ON s.name=e.SchemaName
    LEFT JOIN sys.tables t ON t.schema_id=s.schema_id AND t.name=e.TableName
    LEFT JOIN sys.key_constraints p ON p.parent_object_id=t.object_id AND p.type=''PK'' AND p.name=e.KeyName
    OUTER APPLY (SELECT STUFF((SELECT '',''+c.name FROM sys.index_columns ic
       JOIN sys.columns c ON c.object_id=ic.object_id AND c.column_id=ic.column_id
       WHERE ic.object_id=t.object_id AND ic.index_id=p.unique_index_id AND ic.key_ordinal>0
       ORDER BY ic.key_ordinal FOR XML PATH(''''), TYPE).value(''.'',''nvarchar(max)''),1,1,'''') AS Names) cols
    WHERE p.object_id IS NULL OR cols.Names<>e.KeyColumns
) THROW 51211, ''Schema mismatch: a required primary key is missing or incompatible.'', 1;

IF EXISTS (SELECT 1 FROM sys.columns c JOIN sys.tables t ON t.object_id=c.object_id
    JOIN sys.schemas s ON s.schema_id=t.schema_id
    WHERE s.name=''dbo'' AND t.name IN (''GoogleAuthenticationAttempts'',''PasswordRecoveryRequests'',''PasswordRecoveryStates'')
    AND (c.is_identity=1 OR c.is_computed=1 OR c.default_object_id<>0 OR NOT EXISTS
        (SELECT 1 FROM @Columns e WHERE e.SchemaName=s.name AND e.TableName=t.name AND e.ColumnName=c.name)))
    THROW 51212, ''Authentication schema contains unexpected columns/defaults/computed values.'', 1;
DECLARE @Indexes TABLE (TableName sysname, IndexName sysname, IsUnique bit, KeyColumns nvarchar(256));
INSERT INTO @Indexes VALUES
(''GoogleAuthenticationAttempts'',''IX_GoogleAuthenticationAttempts_ExpiresAt'',0,''ExpiresAt''),
(''GoogleAuthenticationAttempts'',''IX_GoogleAuthenticationAttempts_UserId'',0,''UserId''),
(''PasswordRecoveryRequests'',''IX_PasswordRecoveryRequests_ClaimedAt_CreatedAt'',0,''ClaimedAt,CreatedAt''),
(''PasswordRecoveryStates'',''IX_PasswordRecoveryStates_ChallengeId'',1,''ChallengeId'');
IF EXISTS (SELECT 1 FROM @Indexes e
    LEFT JOIN sys.indexes i ON i.object_id=OBJECT_ID(''dbo.''+e.TableName) AND i.name=e.IndexName
    OUTER APPLY (SELECT STUFF((SELECT '',''+c.name FROM sys.index_columns ic
        JOIN sys.columns c ON c.object_id=ic.object_id AND c.column_id=ic.column_id
        WHERE ic.object_id=i.object_id AND ic.index_id=i.index_id AND ic.key_ordinal>0
        ORDER BY ic.key_ordinal FOR XML PATH(''''),TYPE).value(''.'',''nvarchar(max)''),1,1,'''') AS Names) cols
    WHERE i.index_id IS NULL OR i.is_unique<>e.IsUnique OR i.is_disabled=1 OR i.has_filter=1 OR cols.Names<>e.KeyColumns
       OR EXISTS (SELECT 1 FROM sys.index_columns ic WHERE ic.object_id=i.object_id AND ic.index_id=i.index_id AND ic.is_included_column=1))
    THROW 51213, ''Authentication indexes are missing, disabled or incompatible.'', 1;
IF EXISTS (SELECT 1 FROM sys.indexes i WHERE i.object_id IN
    (OBJECT_ID(''dbo.GoogleAuthenticationAttempts''),OBJECT_ID(''dbo.PasswordRecoveryRequests''),OBJECT_ID(''dbo.PasswordRecoveryStates''))
    AND i.index_id>0 AND i.is_primary_key=0 AND NOT EXISTS
       (SELECT 1 FROM @Indexes e WHERE OBJECT_ID(''dbo.''+e.TableName)=i.object_id AND e.IndexName=i.name))
    THROW 51214, ''Unexpected authentication index. Stop and review schema drift.'', 1;
DECLARE @ForeignKeys TABLE (TableName sysname, KeyName sysname);
INSERT INTO @ForeignKeys VALUES
(''GoogleAuthenticationAttempts'',''FK_GoogleAuthenticationAttempts_AspNetUsers_UserId''),
(''PasswordRecoveryStates'',''FK_PasswordRecoveryStates_AspNetUsers_UserId'');
IF EXISTS (SELECT 1 FROM @ForeignKeys e LEFT JOIN sys.foreign_keys f
    ON f.parent_object_id=OBJECT_ID(''dbo.''+e.TableName) AND f.name=e.KeyName
    WHERE f.object_id IS NULL OR f.referenced_object_id<>OBJECT_ID(''dbo.AspNetUsers'')
       OR f.delete_referential_action<>1 OR f.update_referential_action<>0 OR f.is_disabled=1 OR f.is_not_trusted=1
       OR (SELECT COUNT(*) FROM sys.foreign_key_columns c WHERE c.constraint_object_id=f.object_id)<>1
       OR NOT EXISTS (SELECT 1 FROM sys.foreign_key_columns c
          WHERE c.constraint_object_id=f.object_id AND COL_NAME(c.parent_object_id,c.parent_column_id)=''UserId''
            AND COL_NAME(c.referenced_object_id,c.referenced_column_id)=''Id''))
    THROW 51215, ''Authentication foreign keys are missing or incompatible.'', 1;
IF (SELECT COUNT(*) FROM sys.foreign_keys WHERE parent_object_id IN
    (OBJECT_ID(''dbo.GoogleAuthenticationAttempts''),OBJECT_ID(''dbo.PasswordRecoveryRequests''),OBJECT_ID(''dbo.PasswordRecoveryStates'')))<>2
    THROW 51216, ''Unexpected authentication foreign key.'', 1;
IF EXISTS (SELECT 1 FROM sys.columns WHERE object_id=OBJECT_ID(''dbo.AspNetUsers'') AND name=''CredentialsChangedAtUtc''
    AND (is_identity=1 OR is_computed=1 OR default_object_id<>0))
    THROW 51217, ''Credential marker contains an unexpected default or generated value.'', 1;
';

    IF @AlreadyApplied=0
    BEGIN
        DECLARE @UnexpectedMarkers bigint;
        EXEC sys.sp_executesql N'SELECT @n=COUNT_BIG(*) FROM dbo.AspNetUsers WHERE CredentialsChangedAtUtc IS NOT NULL;',N'@n bigint OUTPUT',@n=@UnexpectedMarkers OUTPUT;
        IF @UnexpectedMarkers<>0 THROW 51225, 'Credential markers must be null for all existing accounts after first migration.', 1;
        EXEC sys.sp_executesql N'SELECT @n=(SELECT COUNT_BIG(*) FROM dbo.GoogleAuthenticationAttempts)+(SELECT COUNT_BIG(*) FROM dbo.PasswordRecoveryRequests)+(SELECT COUNT_BIG(*) FROM dbo.PasswordRecoveryStates);',N'@n bigint OUTPUT',@n=@UnexpectedMarkers OUTPUT;
        IF @UnexpectedMarkers<>0 THROW 51226, 'New authentication tables must be empty after first migration.', 1;
    END;

DECLARE compare_cursor CURSOR LOCAL FAST_FORWARD FOR SELECT ObjectId,QualifiedName,ColumnsSql,OrderSql,DataHash FROM #Preserved ORDER BY QualifiedName;
OPEN compare_cursor; FETCH NEXT FROM compare_cursor INTO @Object,@Name,@Cols,@Order,@Hash;
WHILE @@FETCH_STATUS=0
BEGIN
    SET @Sql=N'SELECT @h=HASHBYTES(''SHA2_256'',CONVERT(varbinary(max),COALESCE((SELECT '+@Cols+N' FROM '+@Name+N' WITH(TABLOCKX,HOLDLOCK) ORDER BY '+@Order+N' FOR JSON PATH,INCLUDE_NULL_VALUES),N''[]'')));';
    EXEC sys.sp_executesql @Sql,N'@h varbinary(32) OUTPUT',@h=@AfterHash OUTPUT;
    IF @AfterHash IS NULL OR @Hash IS NULL OR @Hash<>@AfterHash
    BEGIN
        DECLARE @DataError nvarchar(2048)=N'Existing table data changed unexpectedly in '+@Name+N'; entire migration is rolled back.';
        THROW 51223, @DataError, 1;
    END;
    FETCH NEXT FROM compare_cursor INTO @Object,@Name,@Cols,@Order,@Hash;
END;
CLOSE compare_cursor; DEALLOCATE compare_cursor;
DROP TABLE #Preserved;

    IF NOT EXISTS(SELECT 1 FROM dbo.__EFMigrationsHistory WHERE MigrationId=N'20261129113058_AuthenticationRecoveryAndGoogle')
        THROW 51224, 'Missing migration history after DDL; rolling back.', 1;
    COMMIT TRANSACTION;
    SET TRANSACTION ISOLATION LEVEL READ COMMITTED;
    SELECT CASE WHEN @AlreadyApplied=1 THEN 'Already applied; schema and data validated without updates.' ELSE 'Authentication migration applied atomically; existing data hashes unchanged.' END AS Outcome;
END TRY
BEGIN CATCH
    IF XACT_STATE()<>0 ROLLBACK TRANSACTION;
    SET TRANSACTION ISOLATION LEVEL READ COMMITTED;
    THROW;
END CATCH;
