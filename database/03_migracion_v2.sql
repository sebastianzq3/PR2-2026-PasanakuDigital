/* =====================================================================
   Pasanaku Digital — 03_migracion_v2.sql
   Actualiza una base PasanakuDB EXISTENTE (creada con el script v1
   "PasanakuDB.sql") al esquema v2 SIN perder datos.
   Es idempotente: puede ejecutarse varias veces.
   NO es necesario si la BD se creó con 01_schema.sql + 02_seed.sql.

   Cambios:
   - AUTO_CLOSE OFF
   - Usuarios: Activo, FechaRegistro, FechaBaja (baja lógica)
   - Grupos: ID_Organizador, FechaCreacion; estado 'Pendiente' -> 'Cancelado'
   - Miembros_Grupo: FKs sin ON DELETE CASCADE + índice por usuario
   - Pagos: anulación controlada (Anulado, FechaAnulacion, MotivoAnulacion,
     ID_UsuarioAnulo), ID_UsuarioRegistro, índice único filtrado e índice
     por grupo/ciclo
   Las contraseñas en texto plano se convierten a BCrypt automáticamente
   la próxima vez que cada usuario inicia sesión.

   Uso:  sqlcmd -S .\SQLEXPRESS -E -C -i database\03_migracion_v2.sql
   ===================================================================== */
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET ANSI_PADDING ON;
SET ANSI_WARNINGS ON;
SET ARITHABORT ON;
SET CONCAT_NULL_YIELDS_NULL ON;
SET NUMERIC_ROUNDABORT OFF;
SET NOCOUNT ON;
SET XACT_ABORT ON;
GO

ALTER DATABASE [PasanakuDB] SET AUTO_CLOSE OFF;
GO
USE [PasanakuDB];
GO

BEGIN TRANSACTION;

/* ---------- Usuarios ---------- */
IF COL_LENGTH('dbo.Usuarios', 'Activo') IS NULL
    ALTER TABLE dbo.Usuarios ADD Activo BIT NOT NULL CONSTRAINT DF_Usuarios_Activo DEFAULT (1);
IF COL_LENGTH('dbo.Usuarios', 'FechaRegistro') IS NULL
    ALTER TABLE dbo.Usuarios ADD FechaRegistro DATETIME2(0) NOT NULL CONSTRAINT DF_Usuarios_FechaRegistro DEFAULT (SYSDATETIME());
IF COL_LENGTH('dbo.Usuarios', 'FechaBaja') IS NULL
    ALTER TABLE dbo.Usuarios ADD FechaBaja DATETIME2(0) NULL;

/* ---------- Grupos ---------- */
IF COL_LENGTH('dbo.Grupos', 'ID_Organizador') IS NULL
    ALTER TABLE dbo.Grupos ADD ID_Organizador INT NULL;
IF COL_LENGTH('dbo.Grupos', 'FechaCreacion') IS NULL
    ALTER TABLE dbo.Grupos ADD FechaCreacion DATETIME2(0) NOT NULL CONSTRAINT DF_Grupos_FechaCreacion DEFAULT (SYSDATETIME());

/* ---------- Pagos ---------- */
IF COL_LENGTH('dbo.Pagos', 'ID_UsuarioRegistro') IS NULL
    ALTER TABLE dbo.Pagos ADD ID_UsuarioRegistro INT NULL;
IF COL_LENGTH('dbo.Pagos', 'Anulado') IS NULL
    ALTER TABLE dbo.Pagos ADD Anulado BIT NOT NULL CONSTRAINT DF_Pagos_Anulado DEFAULT (0);
IF COL_LENGTH('dbo.Pagos', 'FechaAnulacion') IS NULL
    ALTER TABLE dbo.Pagos ADD FechaAnulacion DATETIME2(0) NULL;
IF COL_LENGTH('dbo.Pagos', 'MotivoAnulacion') IS NULL
    ALTER TABLE dbo.Pagos ADD MotivoAnulacion NVARCHAR(250) NULL;
IF COL_LENGTH('dbo.Pagos', 'ID_UsuarioAnulo') IS NULL
    ALTER TABLE dbo.Pagos ADD ID_UsuarioAnulo INT NULL;

COMMIT TRANSACTION;
GO

BEGIN TRANSACTION;

/* Organizador de grupos existentes: el miembro del Turno #1 */
UPDATE g
SET g.ID_Organizador = mg.ID_Usuario
FROM dbo.Grupos g
INNER JOIN dbo.Miembros_Grupo mg ON mg.ID_Grupo = g.ID AND mg.TurnoCobro = 1
WHERE g.ID_Organizador IS NULL;

IF OBJECT_ID('dbo.FK_Grupos_Organizador', 'F') IS NULL
    ALTER TABLE dbo.Grupos ADD CONSTRAINT FK_Grupos_Organizador
        FOREIGN KEY (ID_Organizador) REFERENCES dbo.Usuarios (ID);

/* Reemplaza el CHECK de Estado ('Pendiente' nunca se usó -> 'Cancelado') */
DECLARE @sql NVARCHAR(MAX) = N'';
SELECT @sql += N'ALTER TABLE dbo.Grupos DROP CONSTRAINT ' + QUOTENAME(cc.name) + N';'
FROM sys.check_constraints cc
WHERE cc.parent_object_id = OBJECT_ID('dbo.Grupos')
  AND cc.definition LIKE '%Estado%'
  AND cc.name <> 'CK_Grupos_Estado';
EXEC sp_executesql @sql;

UPDATE dbo.Grupos SET Estado = 'Activo' WHERE Estado = 'Pendiente';

IF OBJECT_ID('dbo.CK_Grupos_Estado', 'C') IS NULL
    ALTER TABLE dbo.Grupos ADD CONSTRAINT CK_Grupos_Estado
        CHECK (Estado IN ('Activo', 'Finalizado', 'Cancelado'));
IF OBJECT_ID('dbo.CK_Grupos_Ciclo', 'C') IS NULL
    ALTER TABLE dbo.Grupos ADD CONSTRAINT CK_Grupos_Ciclo CHECK (CicloActual > 0);

/* FKs de Miembros_Grupo sin borrado en cascada */
IF EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = 'FK_Miembros_Grupo_Grupo' AND delete_referential_action <> 0)
BEGIN
    ALTER TABLE dbo.Miembros_Grupo DROP CONSTRAINT FK_Miembros_Grupo_Grupo;
    ALTER TABLE dbo.Miembros_Grupo ADD CONSTRAINT FK_Miembros_Grupo_Grupo
        FOREIGN KEY (ID_Grupo) REFERENCES dbo.Grupos (ID);
END
IF EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = 'FK_Miembros_Grupo_Usuario' AND delete_referential_action <> 0)
BEGIN
    ALTER TABLE dbo.Miembros_Grupo DROP CONSTRAINT FK_Miembros_Grupo_Usuario;
    ALTER TABLE dbo.Miembros_Grupo ADD CONSTRAINT FK_Miembros_Grupo_Usuario
        FOREIGN KEY (ID_Usuario) REFERENCES dbo.Usuarios (ID);
END

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_Miembros_Grupo_Usuario' AND object_id = OBJECT_ID('dbo.Miembros_Grupo'))
    CREATE NONCLUSTERED INDEX IX_Miembros_Grupo_Usuario ON dbo.Miembros_Grupo (ID_Usuario);

/* Pagos: FKs de auditoría y regla de anulación */
IF OBJECT_ID('dbo.FK_Pagos_UsuarioRegistro', 'F') IS NULL
    ALTER TABLE dbo.Pagos ADD CONSTRAINT FK_Pagos_UsuarioRegistro
        FOREIGN KEY (ID_UsuarioRegistro) REFERENCES dbo.Usuarios (ID);
IF OBJECT_ID('dbo.FK_Pagos_UsuarioAnulo', 'F') IS NULL
    ALTER TABLE dbo.Pagos ADD CONSTRAINT FK_Pagos_UsuarioAnulo
        FOREIGN KEY (ID_UsuarioAnulo) REFERENCES dbo.Usuarios (ID);
IF OBJECT_ID('dbo.CK_Pagos_Anulacion', 'C') IS NULL
    ALTER TABLE dbo.Pagos ADD CONSTRAINT CK_Pagos_Anulacion
        CHECK (Anulado = 0 OR (FechaAnulacion IS NOT NULL AND MotivoAnulacion IS NOT NULL));

/* Un solo pago VIGENTE por ciclo: reemplaza el UNIQUE anterior por uno filtrado */
IF OBJECT_ID('dbo.UQ_Pago_Por_Ciclo', 'UQ') IS NOT NULL
    ALTER TABLE dbo.Pagos DROP CONSTRAINT UQ_Pago_Por_Ciclo;

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'UX_Pagos_Vigente_Por_Ciclo' AND object_id = OBJECT_ID('dbo.Pagos'))
    CREATE UNIQUE NONCLUSTERED INDEX UX_Pagos_Vigente_Por_Ciclo
        ON dbo.Pagos (ID_Grupo, ID_Usuario, CicloCorrespondiente)
        WHERE Anulado = 0;

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_Pagos_Grupo_Ciclo' AND object_id = OBJECT_ID('dbo.Pagos'))
    CREATE NONCLUSTERED INDEX IX_Pagos_Grupo_Ciclo
        ON dbo.Pagos (ID_Grupo, CicloCorrespondiente)
        INCLUDE (ID_Usuario, Anulado);

COMMIT TRANSACTION;
GO

PRINT 'Migración a PasanakuDB v2 completada.';
GO
