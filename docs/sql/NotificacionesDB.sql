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
    WHERE [MigrationId] = N'20261127153137_InitialNotificacionesDb'
)
BEGIN
    CREATE TABLE [EnviosCorreo] (
        [Id] int NOT NULL IDENTITY,
        [UsuarioId] nvarchar(100) NULL,
        [Destinatario] nvarchar(256) NOT NULL,
        [TipoNotificacion] nvarchar(60) NOT NULL,
        [Asunto] nvarchar(200) NOT NULL,
        [Estado] nvarchar(30) NOT NULL,
        [MensajeError] nvarchar(500) NULL,
        [FechaIntentoUtc] datetime2 NOT NULL,
        CONSTRAINT [PK_EnviosCorreo] PRIMARY KEY ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127153137_InitialNotificacionesDb'
)
BEGIN
    CREATE TABLE [Plantillas] (
        [Id] int NOT NULL IDENTITY,
        [Codigo] nvarchar(60) NOT NULL,
        [AsuntoPredeterminado] nvarchar(200) NOT NULL,
        [CuerpoHtml] nvarchar(max) NOT NULL,
        [Activa] bit NOT NULL,
        CONSTRAINT [PK_Plantillas] PRIMARY KEY ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127153137_InitialNotificacionesDb'
)
BEGIN
    IF EXISTS (SELECT * FROM [sys].[identity_columns] WHERE [name] IN (N'Id', N'Activa', N'AsuntoPredeterminado', N'Codigo', N'CuerpoHtml') AND [object_id] = OBJECT_ID(N'[Plantillas]'))
        SET IDENTITY_INSERT [Plantillas] ON;
    EXEC(N'INSERT INTO [Plantillas] ([Id], [Activa], [AsuntoPredeterminado], [Codigo], [CuerpoHtml])
    VALUES (1, CAST(1 AS bit), N''Bienvenido al Sistema Comercial Distribuido'', N''BIENVENIDA'', N''<h2>¡Hola {{Nombre}}!</h2><p>Tu cuenta ha sido registrada exitosamente con el rol <strong>Cliente</strong>.</p><p>Ya puedes iniciar sesión y gestionar tu perfil de forma segura.</p>''),
    (2, CAST(1 AS bit), N''Recuperación de contraseña - Sistema Comercial'', N''RECUPERACION'', N''<h2>Solicitud de restablecimiento de contraseña</h2><p>Hola {{Nombre}},</p><p>Recibimos una solicitud para restablecer tu contraseña. Este enlace es de un solo uso y tiene vigencia limitada:</p><p><a href="{{Enlace}}" style="display:inline-block;padding:10px 18px;background:#0d6efd;color:#ffffff;text-decoration:none;border-radius:6px;">Restablecer contraseña</a></p><p>Si no solicitaste este cambio, ignora este correo.</p>''),
    (3, CAST(1 AS bit), N''Aviso de modificación de perfil'', N''PERFIL_ACTUALIZADO'', N''<h2>Perfil actualizado</h2><p>Hola {{Nombre}},</p><p>Te informamos que tus datos personales fueron actualizados el {{Fecha}} (UTC).</p><p>Campos modificados: {{Detalle}}.</p><p>Si no reconoces esta actividad, cambia tu contraseña inmediatamente.</p>'')');
    IF EXISTS (SELECT * FROM [sys].[identity_columns] WHERE [name] IN (N'Id', N'Activa', N'AsuntoPredeterminado', N'Codigo', N'CuerpoHtml') AND [object_id] = OBJECT_ID(N'[Plantillas]'))
        SET IDENTITY_INSERT [Plantillas] OFF;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127153137_InitialNotificacionesDb'
)
BEGIN
    CREATE INDEX [IX_EnviosCorreo_FechaIntentoUtc] ON [EnviosCorreo] ([FechaIntentoUtc]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127153137_InitialNotificacionesDb'
)
BEGIN
    CREATE INDEX [IX_EnviosCorreo_UsuarioId] ON [EnviosCorreo] ([UsuarioId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127153137_InitialNotificacionesDb'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Plantillas_Codigo] ON [Plantillas] ([Codigo]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127153137_InitialNotificacionesDb'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261127153137_InitialNotificacionesDb', N'10.0.0');
END;

COMMIT;
GO

