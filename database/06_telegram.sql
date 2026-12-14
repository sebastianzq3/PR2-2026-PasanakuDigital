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

USE [PasanakuDB];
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
