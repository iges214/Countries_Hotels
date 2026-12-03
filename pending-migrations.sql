IF OBJECT_ID(N'[__EFMigrationsHistory]') IS NULL
BEGIN
    CREATE TABLE [__EFMigrationsHistory] (
        [MigrationId] nvarchar(150) NOT NULL,
        [ProductVersion] nvarchar(32) NOT NULL,
        CONSTRAINT [PK___EFMigrationsHistory] PRIMARY KEY ([MigrationId])
    );
END;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260923110457_FirstMigration'
)
BEGIN
    CREATE TABLE [Countries] (
        [CountryId] int NOT NULL IDENTITY,
        [Name] nvarchar(max) NOT NULL,
        [ShortName] nvarchar(max) NOT NULL,
        CONSTRAINT [PK_Countries] PRIMARY KEY ([CountryId])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260923110457_FirstMigration'
)
BEGIN
    CREATE TABLE [Hotels] (
        [Id] int NOT NULL IDENTITY,
        [Name] nvarchar(max) NOT NULL,
        [Address] nvarchar(max) NOT NULL,
        [Rating] float NOT NULL,
        [CountryId] int NOT NULL,
        CONSTRAINT [PK_Hotels] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_Hotels_Countries_CountryId] FOREIGN KEY ([CountryId]) REFERENCES [Countries] ([CountryId]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260923110457_FirstMigration'
)
BEGIN
    CREATE INDEX [IX_Hotels_CountryId] ON [Hotels] ([CountryId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260923110457_FirstMigration'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20260923110457_FirstMigration', N'10.0.15');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260923143706_AddingIdentity'
)
BEGIN
    CREATE TABLE [AspNetRoles] (
        [Id] nvarchar(450) NOT NULL,
        [Name] nvarchar(256) NULL,
        [NormalizedName] nvarchar(256) NULL,
        [ConcurrencyStamp] nvarchar(max) NULL,
        CONSTRAINT [PK_AspNetRoles] PRIMARY KEY ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260923143706_AddingIdentity'
)
BEGIN
    CREATE TABLE [AspNetUsers] (
        [Id] nvarchar(450) NOT NULL,
        [UserName] nvarchar(256) NULL,
        [NormalizedUserName] nvarchar(256) NULL,
        [Email] nvarchar(256) NULL,
        [NormalizedEmail] nvarchar(256) NULL,
        [EmailConfirmed] bit NOT NULL,
        [PasswordHash] nvarchar(max) NULL,
        [SecurityStamp] nvarchar(max) NULL,
        [ConcurrencyStamp] nvarchar(max) NULL,
        [PhoneNumber] nvarchar(max) NULL,
        [PhoneNumberConfirmed] bit NOT NULL,
        [TwoFactorEnabled] bit NOT NULL,
        [LockoutEnd] datetimeoffset NULL,
        [LockoutEnabled] bit NOT NULL,
        [AccessFailedCount] int NOT NULL,
        CONSTRAINT [PK_AspNetUsers] PRIMARY KEY ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260923143706_AddingIdentity'
)
BEGIN
    CREATE TABLE [AspNetRoleClaims] (
        [Id] int NOT NULL IDENTITY,
        [RoleId] nvarchar(450) NOT NULL,
        [ClaimType] nvarchar(max) NULL,
        [ClaimValue] nvarchar(max) NULL,
        CONSTRAINT [PK_AspNetRoleClaims] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_AspNetRoleClaims_AspNetRoles_RoleId] FOREIGN KEY ([RoleId]) REFERENCES [AspNetRoles] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260923143706_AddingIdentity'
)
BEGIN
    CREATE TABLE [AspNetUserClaims] (
        [Id] int NOT NULL IDENTITY,
        [UserId] nvarchar(450) NOT NULL,
        [ClaimType] nvarchar(max) NULL,
        [ClaimValue] nvarchar(max) NULL,
        CONSTRAINT [PK_AspNetUserClaims] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_AspNetUserClaims_AspNetUsers_UserId] FOREIGN KEY ([UserId]) REFERENCES [AspNetUsers] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260923143706_AddingIdentity'
)
BEGIN
    CREATE TABLE [AspNetUserLogins] (
        [LoginProvider] nvarchar(450) NOT NULL,
        [ProviderKey] nvarchar(450) NOT NULL,
        [ProviderDisplayName] nvarchar(max) NULL,
        [UserId] nvarchar(450) NOT NULL,
        CONSTRAINT [PK_AspNetUserLogins] PRIMARY KEY ([LoginProvider], [ProviderKey]),
        CONSTRAINT [FK_AspNetUserLogins_AspNetUsers_UserId] FOREIGN KEY ([UserId]) REFERENCES [AspNetUsers] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260923143706_AddingIdentity'
)
BEGIN
    CREATE TABLE [AspNetUserRoles] (
        [UserId] nvarchar(450) NOT NULL,
        [RoleId] nvarchar(450) NOT NULL,
        CONSTRAINT [PK_AspNetUserRoles] PRIMARY KEY ([UserId], [RoleId]),
        CONSTRAINT [FK_AspNetUserRoles_AspNetRoles_RoleId] FOREIGN KEY ([RoleId]) REFERENCES [AspNetRoles] ([Id]) ON DELETE CASCADE,
        CONSTRAINT [FK_AspNetUserRoles_AspNetUsers_UserId] FOREIGN KEY ([UserId]) REFERENCES [AspNetUsers] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260923143706_AddingIdentity'
)
BEGIN
    CREATE TABLE [AspNetUserTokens] (
        [UserId] nvarchar(450) NOT NULL,
        [LoginProvider] nvarchar(450) NOT NULL,
        [Name] nvarchar(450) NOT NULL,
        [Value] nvarchar(max) NULL,
        CONSTRAINT [PK_AspNetUserTokens] PRIMARY KEY ([UserId], [LoginProvider], [Name]),
        CONSTRAINT [FK_AspNetUserTokens_AspNetUsers_UserId] FOREIGN KEY ([UserId]) REFERENCES [AspNetUsers] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260923143706_AddingIdentity'
)
BEGIN
    CREATE INDEX [IX_AspNetRoleClaims_RoleId] ON [AspNetRoleClaims] ([RoleId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260923143706_AddingIdentity'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [RoleNameIndex] ON [AspNetRoles] ([NormalizedName]) WHERE [NormalizedName] IS NOT NULL');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260923143706_AddingIdentity'
)
BEGIN
    CREATE INDEX [IX_AspNetUserClaims_UserId] ON [AspNetUserClaims] ([UserId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260923143706_AddingIdentity'
)
BEGIN
    CREATE INDEX [IX_AspNetUserLogins_UserId] ON [AspNetUserLogins] ([UserId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260923143706_AddingIdentity'
)
BEGIN
    CREATE INDEX [IX_AspNetUserRoles_RoleId] ON [AspNetUserRoles] ([RoleId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260923143706_AddingIdentity'
)
BEGIN
    CREATE INDEX [EmailIndex] ON [AspNetUsers] ([NormalizedEmail]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260923143706_AddingIdentity'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [UserNameIndex] ON [AspNetUsers] ([NormalizedUserName]) WHERE [NormalizedUserName] IS NOT NULL');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260923143706_AddingIdentity'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20260923143706_AddingIdentity', N'10.0.15');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260923153838_AddingApplicationUserIdentity'
)
BEGIN
    ALTER TABLE [AspNetUsers] ADD [FirstName] nvarchar(max) NOT NULL DEFAULT N'';
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260923153838_AddingApplicationUserIdentity'
)
BEGIN
    ALTER TABLE [AspNetUsers] ADD [LastName] nvarchar(max) NOT NULL DEFAULT N'';
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260923153838_AddingApplicationUserIdentity'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20260923153838_AddingApplicationUserIdentity', N'10.0.15');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261008135310_AddBookingsTable'
)
BEGIN
    DECLARE @var nvarchar(max);
    SELECT @var = QUOTENAME([d].[name])
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[Hotels]') AND [c].[name] = N'Rating');
    IF @var IS NOT NULL EXEC(N'ALTER TABLE [Hotels] DROP CONSTRAINT ' + @var + ';');
    ALTER TABLE [Hotels] DROP COLUMN [Rating];
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261008135310_AddBookingsTable'
)
BEGIN
    ALTER TABLE [Hotels] ADD [PerNightRate] decimal(18,2) NOT NULL DEFAULT 0.0;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261008135310_AddBookingsTable'
)
BEGIN
    CREATE TABLE [ApiKeys] (
        [Id] int NOT NULL IDENTITY,
        [Key] nvarchar(256) NOT NULL,
        [AppName] nvarchar(200) NOT NULL,
        [ExpiresAtUtc] datetimeoffset NULL,
        [CreationDateUtc] datetimeoffset NOT NULL,
        CONSTRAINT [PK_ApiKeys] PRIMARY KEY ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261008135310_AddBookingsTable'
)
BEGIN
    CREATE TABLE [Bookings] (
        [Id] int NOT NULL IDENTITY,
        [HotelId] int NOT NULL,
        [UserId] nvarchar(450) NOT NULL,
        [CheckIn] date NOT NULL,
        [CheckOut] date NOT NULL,
        [Guest] int NOT NULL,
        [Totalprice] decimal(18,2) NOT NULL,
        [CreateAt] datetime2 NOT NULL,
        [UpdateAt] datetime2 NOT NULL,
        [Status] nvarchar(20) NOT NULL,
        CONSTRAINT [PK_Bookings] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_Bookings_AspNetUsers_UserId] FOREIGN KEY ([UserId]) REFERENCES [AspNetUsers] ([Id]) ON DELETE CASCADE,
        CONSTRAINT [FK_Bookings_Hotels_HotelId] FOREIGN KEY ([HotelId]) REFERENCES [Hotels] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261008135310_AddBookingsTable'
)
BEGIN
    CREATE TABLE [HotelAdmins] (
        [Id] int NOT NULL IDENTITY,
        [HotelId] int NOT NULL,
        [UserId] nvarchar(450) NOT NULL,
        CONSTRAINT [PK_HotelAdmins] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_HotelAdmins_AspNetUsers_UserId] FOREIGN KEY ([UserId]) REFERENCES [AspNetUsers] ([Id]) ON DELETE CASCADE,
        CONSTRAINT [FK_HotelAdmins_Hotels_HotelId] FOREIGN KEY ([HotelId]) REFERENCES [Hotels] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261008135310_AddBookingsTable'
)
BEGIN
    IF EXISTS (SELECT * FROM [sys].[identity_columns] WHERE [name] IN (N'Id', N'ConcurrencyStamp', N'Name', N'NormalizedName') AND [object_id] = OBJECT_ID(N'[AspNetRoles]'))
        SET IDENTITY_INSERT [AspNetRoles] ON;
    EXEC(N'INSERT INTO [AspNetRoles] ([Id], [ConcurrencyStamp], [Name], [NormalizedName])
    VALUES (N''36aac992-72ff-4527-9008-52e7c145ca39'', NULL, N''User'', N''USER''),
    (N''36aac992-72ff-4527-9008-52e7c145cb52'', NULL, N''Hotel Admin'', N''HOTEL ADMIN''),
    (N''c78e8f15-6a6c-4c8a-b5d1-98394b071953'', NULL, N''Administrator'', N''ADMINISTRATOR'')');
    IF EXISTS (SELECT * FROM [sys].[identity_columns] WHERE [name] IN (N'Id', N'ConcurrencyStamp', N'Name', N'NormalizedName') AND [object_id] = OBJECT_ID(N'[AspNetRoles]'))
        SET IDENTITY_INSERT [AspNetRoles] OFF;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261008135310_AddBookingsTable'
)
BEGIN
    CREATE UNIQUE INDEX [IX_ApiKeys_Key] ON [ApiKeys] ([Key]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261008135310_AddBookingsTable'
)
BEGIN
    CREATE INDEX [IX_Bookings_CheckIn_CheckOut] ON [Bookings] ([CheckIn], [CheckOut]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261008135310_AddBookingsTable'
)
BEGIN
    CREATE INDEX [IX_Bookings_HotelId] ON [Bookings] ([HotelId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261008135310_AddBookingsTable'
)
BEGIN
    CREATE INDEX [IX_Bookings_UserId] ON [Bookings] ([UserId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261008135310_AddBookingsTable'
)
BEGIN
    CREATE INDEX [IX_HotelAdmins_HotelId] ON [HotelAdmins] ([HotelId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261008135310_AddBookingsTable'
)
BEGIN
    CREATE INDEX [IX_HotelAdmins_UserId] ON [HotelAdmins] ([UserId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261008135310_AddBookingsTable'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261008135310_AddBookingsTable', N'10.0.15');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261022160740_Added some new models'
)
BEGIN
    DROP INDEX [IX_ApiKeys_Key] ON [ApiKeys];
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261022160740_Added some new models'
)
BEGIN
    ALTER TABLE [Hotels] ADD [Rating] float NOT NULL DEFAULT 0.0E0;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261022160740_Added some new models'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261022160740_Added some new models', N'10.0.15');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261024162737_StabilizeBookingsAndIndexes'
)
BEGIN
    IF EXISTS (SELECT 1 FROM Hotels WHERE DATALENGTH(Name) > 200 OR DATALENGTH(Address) > 300)
        THROW 50001, 'Hotel names or addresses exceed the new limits. Review these records before migrating.', 1;
    IF EXISTS (SELECT 1 FROM Countries WHERE DATALENGTH(Name) > 200 OR DATALENGTH(ShortName) > 20)
        THROW 50002, 'Country names exceed the new limits. Review these records before migrating.', 1;
    IF EXISTS (SELECT Name FROM Countries GROUP BY Name HAVING COUNT(*) > 1)
        THROW 50003, 'Duplicate country names must be resolved before migrating.', 1;
    IF EXISTS (SELECT CountryId, Name FROM Hotels GROUP BY CountryId, Name HAVING COUNT(*) > 1)
        THROW 50004, 'Duplicate hotel names within a country must be resolved before migrating.', 1;
    IF EXISTS (SELECT [Key] FROM ApiKeys GROUP BY [Key] HAVING COUNT(*) > 1)
        THROW 50005, 'Duplicate API keys must be resolved before migrating.', 1;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261024162737_StabilizeBookingsAndIndexes'
)
BEGIN
    DECLARE @var1 nvarchar(max);
    SELECT @var1 = QUOTENAME([d].[name])
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[Hotels]') AND [c].[name] = N'Name');
    IF @var1 IS NOT NULL EXEC(N'ALTER TABLE [Hotels] DROP CONSTRAINT ' + @var1 + ';');
    ALTER TABLE [Hotels] ALTER COLUMN [Name] nvarchar(100) NOT NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261024162737_StabilizeBookingsAndIndexes'
)
BEGIN
    DECLARE @var2 nvarchar(max);
    SELECT @var2 = QUOTENAME([d].[name])
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[Hotels]') AND [c].[name] = N'Address');
    IF @var2 IS NOT NULL EXEC(N'ALTER TABLE [Hotels] DROP CONSTRAINT ' + @var2 + ';');
    ALTER TABLE [Hotels] ALTER COLUMN [Address] nvarchar(150) NOT NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261024162737_StabilizeBookingsAndIndexes'
)
BEGIN
    ALTER TABLE [Hotels] ADD [TotalRooms] int NOT NULL DEFAULT 0;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261024162737_StabilizeBookingsAndIndexes'
)
BEGIN
    DECLARE @var3 nvarchar(max);
    SELECT @var3 = QUOTENAME([d].[name])
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[Countries]') AND [c].[name] = N'ShortName');
    IF @var3 IS NOT NULL EXEC(N'ALTER TABLE [Countries] DROP CONSTRAINT ' + @var3 + ';');
    ALTER TABLE [Countries] ALTER COLUMN [ShortName] nvarchar(10) NOT NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261024162737_StabilizeBookingsAndIndexes'
)
BEGIN
    DECLARE @var4 nvarchar(max);
    SELECT @var4 = QUOTENAME([d].[name])
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[Countries]') AND [c].[name] = N'Name');
    IF @var4 IS NOT NULL EXEC(N'ALTER TABLE [Countries] DROP CONSTRAINT ' + @var4 + ';');
    ALTER TABLE [Countries] ALTER COLUMN [Name] nvarchar(100) NOT NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261024162737_StabilizeBookingsAndIndexes'
)
BEGIN
    ALTER TABLE [Bookings] ADD [Rooms] int NOT NULL DEFAULT 1;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261024162737_StabilizeBookingsAndIndexes'
)
BEGIN
    ALTER TABLE [Bookings] ADD [RowVersion] rowversion NOT NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261024162737_StabilizeBookingsAndIndexes'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Hotels_CountryId_Name] ON [Hotels] ([CountryId], [Name]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261024162737_StabilizeBookingsAndIndexes'
)
BEGIN
    CREATE INDEX [IX_Hotels_CountryId_Rating] ON [Hotels] ([CountryId], [Rating]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261024162737_StabilizeBookingsAndIndexes'
)
BEGIN
    CREATE INDEX [IX_Hotels_Name] ON [Hotels] ([Name]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261024162737_StabilizeBookingsAndIndexes'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Countries_Name] ON [Countries] ([Name]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261024162737_StabilizeBookingsAndIndexes'
)
BEGIN
    CREATE INDEX [IX_Countries_ShortName] ON [Countries] ([ShortName]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261024162737_StabilizeBookingsAndIndexes'
)
BEGIN
    CREATE UNIQUE INDEX [IX_ApiKeys_Key] ON [ApiKeys] ([Key]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261024162737_StabilizeBookingsAndIndexes'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261024162737_StabilizeBookingsAndIndexes', N'10.0.15');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261101124606_IgesBranchRoomsAndOfferings'
)
BEGIN
    ALTER TABLE [Hotels] ADD [City] nvarchar(100) NOT NULL DEFAULT N'';
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261101124606_IgesBranchRoomsAndOfferings'
)
BEGIN
    ALTER TABLE [Hotels] ADD [CurrencyCode] nvarchar(3) NOT NULL DEFAULT N'NGN';
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261101124606_IgesBranchRoomsAndOfferings'
)
BEGIN
    ALTER TABLE [Hotels] ADD [State] nvarchar(100) NOT NULL DEFAULT N'';
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261101124606_IgesBranchRoomsAndOfferings'
)
BEGIN
    ALTER TABLE [Hotels] ADD [TimeZoneId] nvarchar(100) NOT NULL DEFAULT N'Africa/Lagos';
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261101124606_IgesBranchRoomsAndOfferings'
)
BEGIN
    CREATE TABLE [BranchOfferings] (
        [Id] int NOT NULL IDENTITY,
        [HotelId] int NOT NULL,
        [Kind] int NOT NULL,
        [Name] nvarchar(150) NOT NULL,
        [Description] nvarchar(2000) NOT NULL,
        [ImageUrl] nvarchar(1000) NOT NULL,
        [OpeningHours] nvarchar(300) NOT NULL,
        [Price] decimal(18,2) NULL,
        [IsPublished] bit NOT NULL,
        CONSTRAINT [PK_BranchOfferings] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_BranchOfferings_Hotels_HotelId] FOREIGN KEY ([HotelId]) REFERENCES [Hotels] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261101124606_IgesBranchRoomsAndOfferings'
)
BEGIN
    CREATE TABLE [Rooms] (
        [Id] int NOT NULL IDENTITY,
        [HotelId] int NOT NULL,
        [Number] int NOT NULL,
        [Description] nvarchar(2000) NOT NULL,
        [BedType] nvarchar(100) NOT NULL,
        [Amenities] nvarchar(2000) NOT NULL,
        [MaxGuests] int NOT NULL,
        [SizeSquareMetres] decimal(8,2) NOT NULL,
        [PerNightRate] decimal(18,2) NOT NULL,
        [IsPublished] bit NOT NULL,
        [IsOperational] bit NOT NULL,
        CONSTRAINT [PK_Rooms] PRIMARY KEY ([Id]),
        CONSTRAINT [CK_Room_Number] CHECK (([Number] BETWEEN 100 AND 200) OR ([Number] BETWEEN 210 AND 300) OR ([Number] BETWEEN 350 AND 400) OR ([Number] BETWEEN 480 AND 500)),
        CONSTRAINT [FK_Rooms_Hotels_HotelId] FOREIGN KEY ([HotelId]) REFERENCES [Hotels] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261101124606_IgesBranchRoomsAndOfferings'
)
BEGIN
    CREATE TABLE [BookingRooms] (
        [BookingId] int NOT NULL,
        [RoomId] int NOT NULL,
        [NightlyRate] decimal(18,2) NOT NULL,
        CONSTRAINT [PK_BookingRooms] PRIMARY KEY ([BookingId], [RoomId]),
        CONSTRAINT [FK_BookingRooms_Bookings_BookingId] FOREIGN KEY ([BookingId]) REFERENCES [Bookings] ([Id]) ON DELETE CASCADE,
        CONSTRAINT [FK_BookingRooms_Rooms_RoomId] FOREIGN KEY ([RoomId]) REFERENCES [Rooms] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261101124606_IgesBranchRoomsAndOfferings'
)
BEGIN
    CREATE TABLE [RoomPhotos] (
        [Id] int NOT NULL IDENTITY,
        [RoomId] int NOT NULL,
        [Kind] int NOT NULL,
        [Url] nvarchar(1000) NOT NULL,
        [Caption] nvarchar(200) NOT NULL,
        CONSTRAINT [PK_RoomPhotos] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_RoomPhotos_Rooms_RoomId] FOREIGN KEY ([RoomId]) REFERENCES [Rooms] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261101124606_IgesBranchRoomsAndOfferings'
)
BEGIN
    CREATE INDEX [IX_BookingRooms_RoomId] ON [BookingRooms] ([RoomId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261101124606_IgesBranchRoomsAndOfferings'
)
BEGIN
    CREATE INDEX [IX_BranchOfferings_HotelId_Kind_IsPublished] ON [BranchOfferings] ([HotelId], [Kind], [IsPublished]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261101124606_IgesBranchRoomsAndOfferings'
)
BEGIN
    CREATE INDEX [IX_RoomPhotos_RoomId] ON [RoomPhotos] ([RoomId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261101124606_IgesBranchRoomsAndOfferings'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Rooms_HotelId_Number] ON [Rooms] ([HotelId], [Number]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261101124606_IgesBranchRoomsAndOfferings'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261101124606_IgesBranchRoomsAndOfferings', N'10.0.15');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261101131121_TwinBedsAndHoneymoonSuites'
)
BEGIN
    ALTER TABLE [Rooms] ADD [IsHoneymoonSuite] bit NOT NULL DEFAULT CAST(0 AS bit);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261101131121_TwinBedsAndHoneymoonSuites'
)
BEGIN
    IF EXISTS (SELECT 1 FROM Rooms WHERE BedType = 'Twin' AND Number NOT BETWEEN 160 AND 200)
        THROW 50006, 'Twin rooms outside 160-200 need their numbers or bed specifications reviewed before migrating.', 1;
    IF EXISTS (
        SELECT 1 FROM Rooms r
        INNER JOIN BookingRooms br ON br.RoomId = r.Id
        INNER JOIN Bookings b ON b.Id = br.BookingId
        WHERE r.Number BETWEEN 160 AND 200
          AND (r.BedType <> 'Twin' OR r.MaxGuests < 2)
          AND b.Status <> 'Cancelled'
          AND b.CheckOut > DATEADD(day, -1, CONVERT(date, SYSUTCDATETIME())))
        THROW 50007, 'Rooms 160-200 with current or upcoming reservations need their bed layout reviewed before migrating.', 1;

    UPDATE Rooms
    SET IsPublished = CASE WHEN BedType <> 'Twin' OR MaxGuests < 2 THEN 0 ELSE IsPublished END,
        BedType = 'Twin',
        MaxGuests = CASE WHEN MaxGuests < 2 THEN 2 ELSE MaxGuests END
    WHERE Number BETWEEN 160 AND 200;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261101131121_TwinBedsAndHoneymoonSuites'
)
BEGIN
    EXEC(N'ALTER TABLE [Rooms] ADD CONSTRAINT [CK_Room_HoneymoonSuite] CHECK ([IsHoneymoonSuite] = 0 OR (([Number] BETWEEN 350 AND 400 OR [Number] BETWEEN 480 AND 500) AND [MaxGuests] >= 2))');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261101131121_TwinBedsAndHoneymoonSuites'
)
BEGIN
    EXEC(N'ALTER TABLE [Rooms] ADD CONSTRAINT [CK_Room_TwinBeds] CHECK ((([Number] BETWEEN 160 AND 200) AND [BedType] = ''Twin'' AND [MaxGuests] >= 2) OR (([Number] NOT BETWEEN 160 AND 200) AND [BedType] <> ''Twin''))');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261101131121_TwinBedsAndHoneymoonSuites'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261101131121_TwinBedsAndHoneymoonSuites', N'10.0.15');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261103092932_AdministrationWorkspace'
)
BEGIN
    ALTER TABLE [Bookings] ADD [ActualCheckInAt] datetime2 NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261103092932_AdministrationWorkspace'
)
BEGIN
    ALTER TABLE [Bookings] ADD [ActualCheckOutAt] datetime2 NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261103092932_AdministrationWorkspace'
)
BEGIN
    ALTER TABLE [BookingRooms] ADD [Guests] int NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261103092932_AdministrationWorkspace'
)
BEGIN
    CREATE TABLE [BranchWebsites] (
        [HotelId] int NOT NULL,
        [DisplayName] nvarchar(100) NOT NULL,
        [HeroImageUrl] nvarchar(1000) NOT NULL,
        [PublicEmail] nvarchar(254) NOT NULL,
        [Phone] nvarchar(30) NOT NULL,
        [PrivacyPolicy] nvarchar(max) NOT NULL,
        [BookingPolicy] nvarchar(max) NOT NULL,
        [ContactPublished] bit NOT NULL,
        [PrivacyPublished] bit NOT NULL,
        [BookingPolicyPublished] bit NOT NULL,
        [CheckoutTime] time NOT NULL,
        CONSTRAINT [PK_BranchWebsites] PRIMARY KEY ([HotelId]),
        CONSTRAINT [FK_BranchWebsites_Hotels_HotelId] FOREIGN KEY ([HotelId]) REFERENCES [Hotels] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261103092932_AdministrationWorkspace'
)
BEGIN
    CREATE TABLE [HotelMessages] (
        [Id] int NOT NULL IDENTITY,
        [HotelId] int NOT NULL,
        [SenderName] nvarchar(100) NOT NULL,
        [SenderEmail] nvarchar(254) NOT NULL,
        [Subject] nvarchar(200) NOT NULL,
        [Body] nvarchar(max) NOT NULL,
        [ReceivedAt] datetime2 NOT NULL,
        [IsRead] bit NOT NULL,
        [IsArchived] bit NOT NULL,
        CONSTRAINT [PK_HotelMessages] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_HotelMessages_Hotels_HotelId] FOREIGN KEY ([HotelId]) REFERENCES [Hotels] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261103092932_AdministrationWorkspace'
)
BEGIN
    CREATE TABLE [HotelMessageReplies] (
        [Id] uniqueidentifier NOT NULL,
        [HotelMessageId] int NOT NULL,
        [Body] nvarchar(max) NOT NULL,
        [AdministratorId] nvarchar(450) NOT NULL,
        [DeliveryStatus] nvarchar(30) NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        CONSTRAINT [PK_HotelMessageReplies] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_HotelMessageReplies_HotelMessages_HotelMessageId] FOREIGN KEY ([HotelMessageId]) REFERENCES [HotelMessages] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261103092932_AdministrationWorkspace'
)
BEGIN
    CREATE INDEX [IX_HotelMessageReplies_HotelMessageId] ON [HotelMessageReplies] ([HotelMessageId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261103092932_AdministrationWorkspace'
)
BEGIN
    CREATE INDEX [IX_HotelMessages_HotelId_ReceivedAt] ON [HotelMessages] ([HotelId], [ReceivedAt]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261103092932_AdministrationWorkspace'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261103092932_AdministrationWorkspace', N'10.0.15');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261104043000_PopulateCountries'
)
BEGIN
    INSERT INTO dbo.Countries (Name, ShortName)
    SELECT seed.Name, seed.ShortName
    FROM (VALUES
    (N'Afghanistan', N'AF'),
    (N'Albania', N'AL'),
    (N'Algeria', N'DZ'),
    (N'Andorra', N'AD'),
    (N'Angola', N'AO'),
    (N'Antigua and Barbuda', N'AG'),
    (N'Argentina', N'AR'),
    (N'Armenia', N'AM'),
    (N'Australia', N'AU'),
    (N'Austria', N'AT'),
    (N'Azerbaijan', N'AZ'),
    (N'Bahamas', N'BS'),
    (N'Bahrain', N'BH'),
    (N'Bangladesh', N'BD'),
    (N'Barbados', N'BB'),
    (N'Belarus', N'BY'),
    (N'Belgium', N'BE'),
    (N'Belize', N'BZ'),
    (N'Benin', N'BJ'),
    (N'Bhutan', N'BT'),
    (N'Bolivia', N'BO'),
    (N'Bosnia and Herzegovina', N'BA'),
    (N'Botswana', N'BW'),
    (N'Brazil', N'BR'),
    (N'Brunei', N'BN'),
    (N'Bulgaria', N'BG'),
    (N'Burkina Faso', N'BF'),
    (N'Burundi', N'BI'),
    (N'Cabo Verde', N'CV'),
    (N'Cambodia', N'KH'),
    (N'Cameroon', N'CM'),
    (N'Canada', N'CA'),
    (N'Central African Republic', N'CF'),
    (N'Chad', N'TD'),
    (N'Chile', N'CL'),
    (N'China', N'CN'),
    (N'Colombia', N'CO'),
    (N'Comoros', N'KM'),
    (N'Congo', N'CG'),
    (N'Congo (Democratic Republic)', N'CD'),
    (N'Costa Rica', N'CR'),
    (N'Croatia', N'HR'),
    (N'Cuba', N'CU'),
    (N'Cyprus', N'CY'),
    (N'Czech Republic', N'CZ'),
    (N'Denmark', N'DK'),
    (N'Djibouti', N'DJ'),
    (N'Dominica', N'DM'),
    (N'Dominican Republic', N'DO'),
    (N'Ecuador', N'EC'),
    (N'Egypt', N'EG'),
    (N'El Salvador', N'SV'),
    (N'Equatorial Guinea', N'GQ'),
    (N'Eritrea', N'ER'),
    (N'Estonia', N'EE'),
    (N'Eswatini', N'SZ'),
    (N'Ethiopia', N'ET'),
    (N'Fiji', N'FJ'),
    (N'Finland', N'FI'),
    (N'France', N'FR'),
    (N'Gabon', N'GA'),
    (N'Gambia', N'GM'),
    (N'Georgia', N'GE'),
    (N'Germany', N'DE'),
    (N'Ghana', N'GH'),
    (N'Greece', N'GR'),
    (N'Grenada', N'GD'),
    (N'Guatemala', N'GT'),
    (N'Guinea', N'GN'),
    (N'Guinea-Bissau', N'GW'),
    (N'Guyana', N'GY'),
    (N'Haiti', N'HT'),
    (N'Honduras', N'HN'),
    (N'Hungary', N'HU'),
    (N'Iceland', N'IS'),
    (N'India', N'IN'),
    (N'Indonesia', N'ID'),
    (N'Iran', N'IR'),
    (N'Iraq', N'IQ'),
    (N'Ireland', N'IE'),
    (N'Israel', N'IL'),
    (N'Italy', N'IT'),
    (N'Ivory Coast', N'CI'),
    (N'Jamaica', N'JM'),
    (N'Japan', N'JP'),
    (N'Jordan', N'JO'),
    (N'Kazakhstan', N'KZ'),
    (N'Kenya', N'KE'),
    (N'Kiribati', N'KI'),
    (N'Kuwait', N'KW'),
    (N'Kyrgyzstan', N'KG'),
    (N'Laos', N'LA'),
    (N'Latvia', N'LV'),
    (N'Lebanon', N'LB'),
    (N'Lesotho', N'LS'),
    (N'Liberia', N'LR'),
    (N'Libya', N'LY'),
    (N'Liechtenstein', N'LI'),
    (N'Lithuania', N'LT'),
    (N'Luxembourg', N'LU'),
    (N'Madagascar', N'MG'),
    (N'Malawi', N'MW'),
    (N'Malaysia', N'MY'),
    (N'Maldives', N'MV'),
    (N'Mali', N'ML'),
    (N'Malta', N'MT'),
    (N'Marshall Islands', N'MH'),
    (N'Mauritania', N'MR'),
    (N'Mauritius', N'MU'),
    (N'Mexico', N'MX'),
    (N'Micronesia', N'FM'),
    (N'Moldova', N'MD'),
    (N'Monaco', N'MC'),
    (N'Mongolia', N'MN'),
    (N'Montenegro', N'ME'),
    (N'Morocco', N'MA'),
    (N'Mozambique', N'MZ'),
    (N'Myanmar', N'MM'),
    (N'Namibia', N'NA'),
    (N'Nauru', N'NR'),
    (N'Nepal', N'NP'),
    (N'Netherlands', N'NL'),
    (N'New Zealand', N'NZ'),
    (N'Nicaragua', N'NI'),
    (N'Niger', N'NE'),
    (N'Nigeria', N'NG'),
    (N'North Korea', N'KP'),
    (N'North Macedonia', N'MK'),
    (N'Norway', N'NO'),
    (N'Oman', N'OM'),
    (N'Pakistan', N'PK'),
    (N'Palau', N'PW'),
    (N'Palestine', N'PS'),
    (N'Panama', N'PA'),
    (N'Papua New Guinea', N'PG'),
    (N'Paraguay', N'PY'),
    (N'Peru', N'PE'),
    (N'Philippines', N'PH'),
    (N'Poland', N'PL'),
    (N'Portugal', N'PT'),
    (N'Qatar', N'QA'),
    (N'Romania', N'RO'),
    (N'Russia', N'RU'),
    (N'Rwanda', N'RW'),
    (N'Saint Kitts and Nevis', N'KN'),
    (N'Saint Lucia', N'LC'),
    (N'Saint Vincent and the Grenadines', N'VC'),
    (N'Samoa', N'WS'),
    (N'San Marino', N'SM'),
    (N'Sao Tome and Principe', N'ST'),
    (N'Saudi Arabia', N'SA'),
    (N'Senegal', N'SN'),
    (N'Serbia', N'RS'),
    (N'Seychelles', N'SC'),
    (N'Sierra Leone', N'SL'),
    (N'Singapore', N'SG'),
    (N'Slovakia', N'SK'),
    (N'Slovenia', N'SI'),
    (N'Solomon Islands', N'SB'),
    (N'Somalia', N'SO'),
    (N'South Africa', N'ZA'),
    (N'South Korea', N'KR'),
    (N'South Sudan', N'SS'),
    (N'Spain', N'ES'),
    (N'Sri Lanka', N'LK'),
    (N'Sudan', N'SD'),
    (N'Suriname', N'SR'),
    (N'Sweden', N'SE'),
    (N'Switzerland', N'CH'),
    (N'Syria', N'SY'),
    (N'Taiwan', N'TW'),
    (N'Tajikistan', N'TJ'),
    (N'Tanzania', N'TZ'),
    (N'Thailand', N'TH'),
    (N'Timor-Leste', N'TL'),
    (N'Togo', N'TG'),
    (N'Tonga', N'TO'),
    (N'Trinidad and Tobago', N'TT'),
    (N'Tunisia', N'TN'),
    (N'Turkey', N'TR'),
    (N'Turkmenistan', N'TM'),
    (N'Tuvalu', N'TV'),
    (N'Uganda', N'UG'),
    (N'Ukraine', N'UA'),
    (N'United Arab Emirates', N'AE'),
    (N'United Kingdom', N'GB'),
    (N'United States', N'US'),
    (N'Uruguay', N'UY'),
    (N'Uzbekistan', N'UZ'),
    (N'Vanuatu', N'VU'),
    (N'Vatican City', N'VA'),
    (N'Venezuela', N'VE'),
    (N'Vietnam', N'VN'),
    (N'Yemen', N'YE'),
    (N'Zambia', N'ZM'),
    (N'Zimbabwe', N'ZW')
    ) AS seed(Name, ShortName)
    WHERE NOT EXISTS (
        SELECT 1 FROM dbo.Countries AS existing
        WHERE UPPER(LTRIM(RTRIM(existing.ShortName))) = seed.ShortName
           OR UPPER(LTRIM(RTRIM(existing.Name))) = UPPER(seed.Name)
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261104043000_PopulateCountries'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261104043000_PopulateCountries', N'10.0.15');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261104070132_BrowserSessionRenewal'
)
BEGIN
    CREATE TABLE [BrowserSessions] (
        [Id] uniqueidentifier NOT NULL,
        [UserId] nvarchar(450) NOT NULL,
        [SecurityStamp] nvarchar(128) NOT NULL,
        [IdleUntil] datetime2 NOT NULL,
        [ExpiresAt] datetime2 NOT NULL,
        [Revoked] bit NOT NULL,
        CONSTRAINT [PK_BrowserSessions] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_BrowserSessions_AspNetUsers_UserId] FOREIGN KEY ([UserId]) REFERENCES [AspNetUsers] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261104070132_BrowserSessionRenewal'
)
BEGIN
    CREATE TABLE [BrowserRefreshTokens] (
        [Hash] varchar(64) NOT NULL,
        [SessionId] uniqueidentifier NOT NULL,
        [Used] bit NOT NULL,
        CONSTRAINT [PK_BrowserRefreshTokens] PRIMARY KEY ([Hash]),
        CONSTRAINT [FK_BrowserRefreshTokens_BrowserSessions_SessionId] FOREIGN KEY ([SessionId]) REFERENCES [BrowserSessions] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261104070132_BrowserSessionRenewal'
)
BEGIN
    CREATE INDEX [IX_BrowserRefreshTokens_SessionId] ON [BrowserRefreshTokens] ([SessionId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261104070132_BrowserSessionRenewal'
)
BEGIN
    CREATE INDEX [IX_BrowserSessions_UserId_ExpiresAt] ON [BrowserSessions] ([UserId], [ExpiresAt]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261104070132_BrowserSessionRenewal'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261104070132_BrowserSessionRenewal', N'10.0.15');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261104175142_HomepageHeroCarousel'
)
BEGIN
    ALTER TABLE [BranchWebsites] ADD [HeroRoomImageUrl] nvarchar(1000) NOT NULL DEFAULT N'';
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261104175142_HomepageHeroCarousel'
)
BEGIN
    ALTER TABLE [BranchWebsites] ADD [HeroKitchenImageUrl] nvarchar(1000) NOT NULL DEFAULT N'';
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261104175142_HomepageHeroCarousel'
)
BEGIN
    ALTER TABLE [BranchWebsites] ADD [HeroBarImageUrl] nvarchar(1000) NOT NULL DEFAULT N'';
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261104175142_HomepageHeroCarousel'
)
BEGIN
    ALTER TABLE [BranchWebsites] ADD [HeroPoolImageUrl] nvarchar(1000) NOT NULL DEFAULT N'';
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261104175142_HomepageHeroCarousel'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261104175142_HomepageHeroCarousel', N'10.0.15');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114100000_ExplicitDefaultBranch'
)
BEGIN
    ALTER TABLE [Hotels] ADD [IsActive] bit NOT NULL DEFAULT CAST(1 AS bit);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114100000_ExplicitDefaultBranch'
)
BEGIN
    ALTER TABLE [Hotels] ADD [IsDefaultBranch] bit NOT NULL DEFAULT CAST(0 AS bit);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114100000_ExplicitDefaultBranch'
)
BEGIN
    EXEC(N'ALTER TABLE [Hotels] ADD CONSTRAINT [CK_Hotels_DefaultBranchMustBeActive] CHECK ([IsDefaultBranch] = 0 OR [IsActive] = 1)');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114100000_ExplicitDefaultBranch'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [IX_Hotels_ActiveDefaultBranch] ON [Hotels] ([IsDefaultBranch]) WHERE [IsDefaultBranch] = 1 AND [IsActive] = 1');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114100000_ExplicitDefaultBranch'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261114100000_ExplicitDefaultBranch', N'10.0.15');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261121140530_BookingRequestIdentity'
)
BEGIN
    ALTER TABLE [Bookings] ADD [ClientRequestId] uniqueidentifier NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261121140530_BookingRequestIdentity'
)
BEGIN
    ALTER TABLE [Bookings] ADD [CreateRequestHash] varchar(64) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261121140530_BookingRequestIdentity'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [IX_Bookings_UserId_ClientRequestId] ON [Bookings] ([UserId], [ClientRequestId]) WHERE [ClientRequestId] IS NOT NULL');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261121140530_BookingRequestIdentity'
)
BEGIN
    EXEC(N'ALTER TABLE [Bookings] ADD CONSTRAINT [CK_Bookings_RequestIdentity] CHECK (([ClientRequestId] IS NULL AND [CreateRequestHash] IS NULL) OR ([ClientRequestId] IS NOT NULL AND [CreateRequestHash] IS NOT NULL))');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261121140530_BookingRequestIdentity'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261121140530_BookingRequestIdentity', N'10.0.15');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123154033_EmailVerificationInfrastructure'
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
    WHERE [MigrationId] = N'20261123154033_EmailVerificationInfrastructure'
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
    WHERE [MigrationId] = N'20261123154033_EmailVerificationInfrastructure'
)
BEGIN
    IF EXISTS (SELECT * FROM [sys].[identity_columns] WHERE [name] IN (N'Id', N'ActivatedAt', N'DailyAttempts', N'DayStart', N'LegacyAccountsConfirmed', N'MonthStart', N'MonthlyAttempts', N'NextSendAt') AND [object_id] = OBJECT_ID(N'[EmailVerificationStates]'))
        SET IDENTITY_INSERT [EmailVerificationStates] ON;
    EXEC(N'INSERT INTO [EmailVerificationStates] ([Id], [ActivatedAt], [DailyAttempts], [DayStart], [LegacyAccountsConfirmed], [MonthStart], [MonthlyAttempts], [NextSendAt])
    VALUES (1, NULL, 0, ''0001-01-01T00:00:00.0000000'', 0, ''0001-01-01T00:00:00.0000000'', 0, ''0001-01-01T00:00:00.0000000'')');
    IF EXISTS (SELECT * FROM [sys].[identity_columns] WHERE [name] IN (N'Id', N'ActivatedAt', N'DailyAttempts', N'DayStart', N'LegacyAccountsConfirmed', N'MonthStart', N'MonthlyAttempts', N'NextSendAt') AND [object_id] = OBJECT_ID(N'[EmailVerificationStates]'))
        SET IDENTITY_INSERT [EmailVerificationStates] OFF;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123154033_EmailVerificationInfrastructure'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261123154033_EmailVerificationInfrastructure', N'10.0.15');
END;

COMMIT;
GO

