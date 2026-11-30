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
USE [PasanakuDB];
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
