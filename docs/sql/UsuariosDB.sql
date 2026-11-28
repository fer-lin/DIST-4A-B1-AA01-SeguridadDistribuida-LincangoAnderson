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
    WHERE [MigrationId] = N'20261127152908_InitialUsuariosDb'
)
BEGIN
    CREATE TABLE [Perfiles] (
        [Id] int NOT NULL IDENTITY,
        [UsuarioId] nvarchar(100) NOT NULL,
        [NombreCompleto] nvarchar(150) NOT NULL,
        [Correo] nvarchar(256) NOT NULL,
        [Telefono] nvarchar(30) NULL,
        [Direccion] nvarchar(250) NULL,
        [Ciudad] nvarchar(100) NULL,
        [FechaCreacionUtc] datetime2 NOT NULL,
        [FechaActualizacionUtc] datetime2 NULL,
        CONSTRAINT [PK_Perfiles] PRIMARY KEY ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127152908_InitialUsuariosDb'
)
BEGIN
    CREATE TABLE [HistorialCambiosPerfil] (
        [Id] int NOT NULL IDENTITY,
        [PerfilUsuarioId] int NOT NULL,
        [UsuarioId] nvarchar(100) NOT NULL,
        [ModificadoPorUsuarioId] nvarchar(100) NOT NULL,
        [CamposModificados] nvarchar(500) NOT NULL,
        [FechaCambioUtc] datetime2 NOT NULL,
        CONSTRAINT [PK_HistorialCambiosPerfil] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_HistorialCambiosPerfil_Perfiles_PerfilUsuarioId] FOREIGN KEY ([PerfilUsuarioId]) REFERENCES [Perfiles] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127152908_InitialUsuariosDb'
)
BEGIN
    CREATE INDEX [IX_HistorialCambiosPerfil_PerfilUsuarioId] ON [HistorialCambiosPerfil] ([PerfilUsuarioId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127152908_InitialUsuariosDb'
)
BEGIN
    CREATE INDEX [IX_HistorialCambiosPerfil_UsuarioId] ON [HistorialCambiosPerfil] ([UsuarioId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127152908_InitialUsuariosDb'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Perfiles_Correo] ON [Perfiles] ([Correo]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127152908_InitialUsuariosDb'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Perfiles_UsuarioId] ON [Perfiles] ([UsuarioId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127152908_InitialUsuariosDb'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261127152908_InitialUsuariosDb', N'10.0.0');
END;

COMMIT;
GO

