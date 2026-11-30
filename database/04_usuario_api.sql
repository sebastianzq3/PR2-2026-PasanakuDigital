/* =====================================================================
   Pasanaku Digital — 04_usuario_api.sql
   Crea un login SQL dedicado y de MÍNIMO PRIVILEGIO para la Web API.
   La API solo necesita leer y escribir datos: no puede crear/borrar
   tablas, ni administrar la instancia.

   La contraseña NO se guarda en el repositorio: se pasa como variable
   de sqlcmd al ejecutar el script:

     sqlcmd -S .\SQLEXPRESS -E -C -i database\04_usuario_api.sql -v ApiPassword="<contraseña-fuerte>"

   Luego la API se configura (variable de entorno en el servidor) con:
     ConnectionStrings__SqlServerConnection=
       Server=localhost\SQLEXPRESS;Database=PasanakuDB;User Id=pasanaku_api;
       Password=<contraseña-fuerte>;Encrypt=True;TrustServerCertificate=True;

   Requisito: la instancia debe tener habilitada la autenticación mixta
   (SQL Server y Windows).
   ===================================================================== */
SET NOCOUNT ON;
GO
USE [master];
GO
IF NOT EXISTS (SELECT 1 FROM sys.server_principals WHERE name = N'pasanaku_api')
    CREATE LOGIN [pasanaku_api]
        WITH PASSWORD = N'$(ApiPassword)',
             DEFAULT_DATABASE = [PasanakuDB],
             CHECK_POLICY = ON,
             CHECK_EXPIRATION = OFF;
ELSE
    ALTER LOGIN [pasanaku_api] WITH PASSWORD = N'$(ApiPassword)';
GO

USE [PasanakuDB];
GO
IF NOT EXISTS (SELECT 1 FROM sys.database_principals WHERE name = N'pasanaku_api')
    CREATE USER [pasanaku_api] FOR LOGIN [pasanaku_api];
GO

-- Solo lectura y escritura de datos (SELECT / INSERT / UPDATE / DELETE)
ALTER ROLE db_datareader ADD MEMBER [pasanaku_api];
ALTER ROLE db_datawriter ADD MEMBER [pasanaku_api];
-- Se niega explícitamente cualquier cambio de estructura
DENY ALTER ON SCHEMA::dbo TO [pasanaku_api];
GO

PRINT 'Login pasanaku_api configurado con permisos de solo datos.';
GO
