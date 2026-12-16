/* Pasanaku Digital - hosting_setup.sql
   Esquema + datos de prueba + alertas Telegram en UN solo script, para ejecutar
   en la base de datos YA CREADA por el hosting (sin CREATE DATABASE ni USE).
   Generado a partir de 01_schema.sql, 02_seed.sql y 06_telegram.sql. */


/* ===== 01_schema.sql ===== */
/* =====================================================================
   Pasanaku Digital — 01_schema.sql
   Crea la base de datos PasanakuDB y su esquema (v2).
   Es repetible: si las tablas ya existen no las modifica ni borra datos.
   - Sin rutas fijas de archivos .mdf/.ldf: SQL Server usa las rutas
     por defecto de la instancia donde se ejecute.
   - AUTO_CLOSE OFF (recomendado en servidor).
   - Bajas lógicas (Usuarios.Activo, Grupos.Estado = 'Cancelado',
     Pagos.Anulado) en lugar de borrados físicos.
   Uso:  sqlcmd -S .\SQLEXPRESS -E -C -i database\01_schema.sql
   ===================================================================== */
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET ANSI_PADDING ON;
SET ANSI_WARNINGS ON;
SET ARITHABORT ON;
SET CONCAT_NULL_YIELDS_NULL ON;
SET NUMERIC_ROUNDABORT OFF;
GO

/* ---------- Usuarios ---------- */
IF OBJECT_ID(N'dbo.Usuarios', N'U') IS NULL
CREATE TABLE dbo.Usuarios (
    ID             INT IDENTITY(1,1) NOT NULL,
    Nombre         NVARCHAR(50)  NOT NULL,
    Apellido       NVARCHAR(50)  NOT NULL,
    Telefono       VARCHAR(20)   NOT NULL,
    Correo         VARCHAR(100)  NOT NULL,
    PasswordHash   VARCHAR(256)  NOT NULL,          -- hash BCrypt ($2a$/$2b$...)
    Activo         BIT           NOT NULL CONSTRAINT DF_Usuarios_Activo DEFAULT (1),
    FechaRegistro  DATETIME2(0)  NOT NULL CONSTRAINT DF_Usuarios_FechaRegistro DEFAULT (SYSDATETIME()),
    FechaBaja      DATETIME2(0)  NULL,
    CONSTRAINT PK_Usuarios PRIMARY KEY CLUSTERED (ID),
    CONSTRAINT UQ_Usuarios_Correo UNIQUE (Correo)
);
GO

/* ---------- Grupos ---------- */
IF OBJECT_ID(N'dbo.Grupos', N'U') IS NULL
CREATE TABLE dbo.Grupos (
    ID              INT IDENTITY(1,1) NOT NULL,
    Nombre          NVARCHAR(100) NOT NULL,
    MontoCuota      DECIMAL(10,2) NOT NULL,
    Frecuencia      VARCHAR(20)   NOT NULL,
    FechaInicio     DATE          NOT NULL,
    CicloActual     INT           NOT NULL CONSTRAINT DF_Grupos_CicloActual DEFAULT (1),
    Estado          VARCHAR(20)   NOT NULL CONSTRAINT DF_Grupos_Estado DEFAULT ('Activo'),
    ID_Organizador  INT           NULL,
    FechaCreacion   DATETIME2(0)  NOT NULL CONSTRAINT DF_Grupos_FechaCreacion DEFAULT (SYSDATETIME()),
    CONSTRAINT PK_Grupos PRIMARY KEY CLUSTERED (ID),
    CONSTRAINT FK_Grupos_Organizador FOREIGN KEY (ID_Organizador) REFERENCES dbo.Usuarios (ID),
    CONSTRAINT CK_Grupos_MontoCuota CHECK (MontoCuota > 0),
    CONSTRAINT CK_Grupos_Frecuencia CHECK (Frecuencia IN ('Semanal', 'Quincenal', 'Mensual')),
    CONSTRAINT CK_Grupos_Estado     CHECK (Estado IN ('Activo', 'Finalizado', 'Cancelado')),
    CONSTRAINT CK_Grupos_Ciclo      CHECK (CicloActual > 0)
);
GO

/* ---------- Miembros_Grupo ---------- */
IF OBJECT_ID(N'dbo.Miembros_Grupo', N'U') IS NULL
CREATE TABLE dbo.Miembros_Grupo (
    ID_Grupo     INT         NOT NULL,
    ID_Usuario   INT         NOT NULL,
    TurnoCobro   INT         NOT NULL,
    EstadoCobro  VARCHAR(20) NOT NULL CONSTRAINT DF_Miembros_EstadoCobro DEFAULT ('Pendiente'),
    CONSTRAINT PK_Miembros_Grupo PRIMARY KEY CLUSTERED (ID_Grupo, ID_Usuario),
    CONSTRAINT UQ_Grupo_Turno UNIQUE (ID_Grupo, TurnoCobro),
    -- Sin ON DELETE CASCADE: los datos financieros nunca se borran en cascada
    CONSTRAINT FK_Miembros_Grupo_Grupo   FOREIGN KEY (ID_Grupo)   REFERENCES dbo.Grupos (ID),
    CONSTRAINT FK_Miembros_Grupo_Usuario FOREIGN KEY (ID_Usuario) REFERENCES dbo.Usuarios (ID),
    CONSTRAINT CK_Miembros_EstadoCobro CHECK (EstadoCobro IN ('Cobrado', 'Pendiente')),
    CONSTRAINT CK_Miembros_Turno       CHECK (TurnoCobro > 0)
);
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_Miembros_Grupo_Usuario' AND object_id = OBJECT_ID(N'dbo.Miembros_Grupo'))
CREATE NONCLUSTERED INDEX IX_Miembros_Grupo_Usuario ON dbo.Miembros_Grupo (ID_Usuario);
GO

/* ---------- Pagos ---------- */
IF OBJECT_ID(N'dbo.Pagos', N'U') IS NULL
CREATE TABLE dbo.Pagos (
    ID                   INT IDENTITY(1,1) NOT NULL,
    ID_Grupo             INT            NOT NULL,
    ID_Usuario           INT            NOT NULL,
    Monto                DECIMAL(10,2)  NOT NULL,
    FechaPago            DATETIME       NOT NULL CONSTRAINT DF_Pagos_FechaPago DEFAULT (GETDATE()),
    CicloCorrespondiente INT            NOT NULL,
    ComprobanteUrl       NVARCHAR(300)  NULL,
    ID_UsuarioRegistro   INT            NULL,       -- quién registró el pago
    Anulado              BIT            NOT NULL CONSTRAINT DF_Pagos_Anulado DEFAULT (0),
    FechaAnulacion       DATETIME2(0)   NULL,
    MotivoAnulacion      NVARCHAR(250)  NULL,
    ID_UsuarioAnulo      INT            NULL,
    CONSTRAINT PK_Pagos PRIMARY KEY CLUSTERED (ID),
    CONSTRAINT FK_Pagos_Miembro FOREIGN KEY (ID_Grupo, ID_Usuario) REFERENCES dbo.Miembros_Grupo (ID_Grupo, ID_Usuario),
    CONSTRAINT FK_Pagos_UsuarioRegistro FOREIGN KEY (ID_UsuarioRegistro) REFERENCES dbo.Usuarios (ID),
    CONSTRAINT FK_Pagos_UsuarioAnulo    FOREIGN KEY (ID_UsuarioAnulo)    REFERENCES dbo.Usuarios (ID),
    CONSTRAINT CK_Pagos_Monto CHECK (Monto > 0),
    CONSTRAINT CK_Pagos_Ciclo CHECK (CicloCorrespondiente > 0),
    CONSTRAINT CK_Pagos_Anulacion CHECK (Anulado = 0 OR (FechaAnulacion IS NOT NULL AND MotivoAnulacion IS NOT NULL))
);
GO

-- Un solo pago VIGENTE por participante y ciclo (los anulados no cuentan)
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_Pagos_Vigente_Por_Ciclo' AND object_id = OBJECT_ID(N'dbo.Pagos'))
CREATE UNIQUE NONCLUSTERED INDEX UX_Pagos_Vigente_Por_Ciclo
    ON dbo.Pagos (ID_Grupo, ID_Usuario, CicloCorrespondiente)
    WHERE Anulado = 0;
GO

-- Acelera el dashboard y la verificación de cierre de turno
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_Pagos_Grupo_Ciclo' AND object_id = OBJECT_ID(N'dbo.Pagos'))
CREATE NONCLUSTERED INDEX IX_Pagos_Grupo_Ciclo
    ON dbo.Pagos (ID_Grupo, CicloCorrespondiente)
    INCLUDE (ID_Usuario, Anulado);
GO

PRINT 'Esquema PasanakuDB v2 listo (creado o ya existente).';
GO


/* ===== 02_seed.sql ===== */
/* =====================================================================
   Pasanaku Digital — 02_seed.sql
   Datos de demostración. Ejecutar DESPUÉS de 01_schema.sql.
   Todas las cuentas demo usan la contraseña: 123456
   (almacenada como hash BCrypt, nunca en texto plano).
   Uso:  sqlcmd -S .\SQLEXPRESS -E -C -i database\02_seed.sql
   ===================================================================== */
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET ANSI_PADDING ON;
SET ANSI_WARNINGS ON;
SET ARITHABORT ON;
SET CONCAT_NULL_YIELDS_NULL ON;
SET NUMERIC_ROUNDABORT OFF;
SET NOCOUNT ON;
GO

IF EXISTS (SELECT 1 FROM dbo.Usuarios)
BEGIN
    PRINT 'La base de datos ya contiene datos. Seed omitido.';
    SET NOEXEC ON;
END
GO

SET IDENTITY_INSERT dbo.Usuarios ON;
INSERT dbo.Usuarios (ID, Nombre, Apellido, Telefono, Correo, PasswordHash) VALUES
 (1, N'Valeria', N'Rojas',   '70712345', 'valeria@pasanaku.bo', '$2a$11$ct2koHXIZXxxREFDU75TleIs7LZJxERAgpPuc9Zt21GCSeRzxiaiS'),
 (2, N'Carlos',  N'Mendoza', '71498765', 'carlos@pasanaku.bo',  '$2a$11$Y4zrc1UFiQj99hCK1tsLyuA6TnJkR4/5zhDfWcl7Wah6N3rZg7rPi'),
 (3, N'Camila',  N'Vargas',  '76455432', 'camila@pasanaku.bo',  '$2a$11$OwG.MWbmwoBgu03MpV1/te4TVd1JQY92yQbuNal0uGRSJlVFeabQC'),
 (4, N'Diego',   N'Torrico', '72211223', 'diego@pasanaku.bo',   '$2a$11$56jzQtBC1p241tzGyC9WFe4Q0C1YJH/7p4kgbp9xgBtRVEmmDWyWW'),
 (5, N'Lucía',   N'Guzmán',  '79788990', 'lucia@pasanaku.bo',   '$2a$11$4m8G.2X7hw3mOoWZNuArMumm18L6Y3gGNopDuk5HX6jpHMDHG4Uym');
SET IDENTITY_INSERT dbo.Usuarios OFF;
GO

SET IDENTITY_INSERT dbo.Grupos ON;
INSERT dbo.Grupos (ID, Nombre, MontoCuota, Frecuencia, FechaInicio, CicloActual, Estado, ID_Organizador) VALUES
 (1, N'Pasanaku Amigos y Tecnología', 500.00, 'Semanal', '2026-11-01', 3, 'Activo', 1);
SET IDENTITY_INSERT dbo.Grupos OFF;
GO

INSERT dbo.Miembros_Grupo (ID_Grupo, ID_Usuario, TurnoCobro, EstadoCobro) VALUES
 (1, 1, 1, 'Cobrado'),
 (1, 2, 2, 'Cobrado'),
 (1, 3, 3, 'Pendiente'),
 (1, 4, 4, 'Pendiente'),
 (1, 5, 5, 'Pendiente');
GO

SET IDENTITY_INSERT dbo.Pagos ON;
INSERT dbo.Pagos (ID, ID_Grupo, ID_Usuario, Monto, FechaPago, CicloCorrespondiente, ComprobanteUrl, ID_UsuarioRegistro) VALUES
 ( 1, 1, 1, 500.00, '2026-11-13T14:10:45', 1, NULL, 1),
 ( 2, 1, 2, 500.00, '2026-11-13T14:10:45', 1, NULL, 1),
 ( 3, 1, 3, 500.00, '2026-11-13T14:10:45', 1, NULL, 1),
 ( 4, 1, 4, 500.00, '2026-11-13T14:10:45', 1, NULL, 1),
 ( 5, 1, 5, 500.00, '2026-11-13T14:10:45', 1, NULL, 1),
 ( 6, 1, 1, 500.00, '2026-11-13T14:10:45', 2, NULL, 1),
 ( 7, 1, 2, 500.00, '2026-11-13T14:10:45', 2, NULL, 1),
 ( 8, 1, 3, 500.00, '2026-11-13T16:05:24', 2, NULL, 1),
 ( 9, 1, 4, 500.00, '2026-11-13T16:05:41', 2, NULL, 1),
 (10, 1, 5, 500.00, '2026-11-13T16:05:44', 2, NULL, 1),
 (11, 1, 3, 500.00, '2026-11-16T10:23:23', 3, NULL, 1),
 (12, 1, 1, 500.00, '2026-11-16T10:23:27', 3, NULL, 1);
SET IDENTITY_INSERT dbo.Pagos OFF;
GO

PRINT 'Datos de demostración cargados (contraseña de todas las cuentas: 123456).';
GO
SET NOEXEC OFF;
GO


/* ===== 06_telegram.sql ===== */
/* =====================================================================
   Pasanaku Digital — 06_telegram.sql
   Alertas por Telegram: vincula cada cuenta con un chat de Telegram y
   registra los avisos enviados para no repetirlos.
   Es idempotente: puede ejecutarse varias veces sin perder datos.

   Uso:  sqlcmd -S .\SQLEXPRESS -E -C -i database\06_telegram.sql
   ===================================================================== */
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET ANSI_PADDING ON;
SET ANSI_WARNINGS ON;
SET ARITHABORT ON;
SET CONCAT_NULL_YIELDS_NULL ON;
SET NUMERIC_ROUNDABORT OFF;
SET NOCOUNT ON;
GO

/* ---------- Usuarios: chat vinculado + código temporal de vinculación ---------- */
IF COL_LENGTH('dbo.Usuarios', 'TelegramChatId') IS NULL
    ALTER TABLE dbo.Usuarios ADD TelegramChatId BIGINT NULL;
IF COL_LENGTH('dbo.Usuarios', 'TelegramCodigo') IS NULL
    ALTER TABLE dbo.Usuarios ADD TelegramCodigo VARCHAR(16) NULL;
IF COL_LENGTH('dbo.Usuarios', 'TelegramCodigoExpira') IS NULL
    ALTER TABLE dbo.Usuarios ADD TelegramCodigoExpira DATETIME2(0) NULL;
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_Usuarios_TelegramCodigo' AND object_id = OBJECT_ID(N'dbo.Usuarios'))
CREATE NONCLUSTERED INDEX IX_Usuarios_TelegramCodigo ON dbo.Usuarios (TelegramCodigo) WHERE TelegramCodigo IS NOT NULL;
GO

/* ---------- Registro de avisos enviados ---------- */
IF OBJECT_ID(N'dbo.NotificacionesTelegram', N'U') IS NULL
CREATE TABLE dbo.NotificacionesTelegram (
    ID          INT IDENTITY(1,1) NOT NULL,
    ID_Grupo    INT          NOT NULL,
    ID_Usuario  INT          NOT NULL,
    Ciclo       INT          NOT NULL,
    Tipo        VARCHAR(20)  NOT NULL,   -- Inicio | Recordatorio | Vence | Atrasado | Manual
    FechaEnvio  DATETIME2(0) NOT NULL CONSTRAINT DF_NotifTelegram_Fecha DEFAULT (SYSDATETIME()),
    CONSTRAINT PK_NotificacionesTelegram PRIMARY KEY CLUSTERED (ID),
    CONSTRAINT FK_NotifTelegram_Grupo   FOREIGN KEY (ID_Grupo)   REFERENCES dbo.Grupos (ID),
    CONSTRAINT FK_NotifTelegram_Usuario FOREIGN KEY (ID_Usuario) REFERENCES dbo.Usuarios (ID),
    CONSTRAINT CK_NotifTelegram_Tipo CHECK (Tipo IN ('Inicio', 'Recordatorio', 'Vence', 'Atrasado', 'Manual'))
);
GO

-- Cada aviso automático se envía una sola vez por participante y ciclo
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_NotifTelegram_Unico' AND object_id = OBJECT_ID(N'dbo.NotificacionesTelegram'))
CREATE UNIQUE NONCLUSTERED INDEX UX_NotifTelegram_Unico
    ON dbo.NotificacionesTelegram (ID_Grupo, ID_Usuario, Ciclo, Tipo)
    WHERE Tipo <> 'Manual';
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_NotifTelegram_Grupo_Fecha' AND object_id = OBJECT_ID(N'dbo.NotificacionesTelegram'))
CREATE NONCLUSTERED INDEX IX_NotifTelegram_Grupo_Fecha
    ON dbo.NotificacionesTelegram (ID_Grupo, Tipo, FechaEnvio);
GO

PRINT 'Telegram: columnas y tabla de avisos listas.';
GO
