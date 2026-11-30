/* =====================================================================
   Pasanaku Digital — 01_schema.sql
   Crea la base de datos PasanakuDB y su esquema (v2).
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

IF DB_ID(N'PasanakuDB') IS NULL
    CREATE DATABASE [PasanakuDB];
GO

ALTER DATABASE [PasanakuDB] SET AUTO_CLOSE OFF;
ALTER DATABASE [PasanakuDB] SET RECOVERY SIMPLE;
ALTER DATABASE [PasanakuDB] SET PAGE_VERIFY CHECKSUM;
GO

USE [PasanakuDB];
GO

/* ---------- Usuarios ---------- */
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

CREATE NONCLUSTERED INDEX IX_Miembros_Grupo_Usuario ON dbo.Miembros_Grupo (ID_Usuario);
GO

/* ---------- Pagos ---------- */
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
CREATE UNIQUE NONCLUSTERED INDEX UX_Pagos_Vigente_Por_Ciclo
    ON dbo.Pagos (ID_Grupo, ID_Usuario, CicloCorrespondiente)
    WHERE Anulado = 0;
GO

-- Acelera el dashboard y la verificación de cierre de turno
CREATE NONCLUSTERED INDEX IX_Pagos_Grupo_Ciclo
    ON dbo.Pagos (ID_Grupo, CicloCorrespondiente)
    INCLUDE (ID_Usuario, Anulado);
GO

PRINT 'Esquema PasanakuDB v2 creado correctamente.';
GO
