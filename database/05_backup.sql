/* =====================================================================
   Pasanaku Digital — 05_backup.sql
   Respaldo completo y verificado (CHECKSUM) de PasanakuDB.
   La carpeta BackupDir debe existir y la cuenta del servicio de SQL
   Server debe tener permiso de escritura sobre ella.

   Ejecución manual:
     sqlcmd -S .\SQLEXPRESS -E -C -i database\05_backup.sql -v BackupDir="D:\Backups\Pasanaku"

   SQL Server Express no incluye SQL Agent, así que el respaldo diario se
   programa con el Programador de tareas de Windows (ejecutar como admin):

     schtasks /Create /TN "PasanakuDB Backup" /SC DAILY /ST 02:00 /RU SYSTEM ^
       /TR "sqlcmd -S .\SQLEXPRESS -E -C -i C:\Pasanaku\database\05_backup.sql -v BackupDir=\"D:\Backups\Pasanaku\""

   Política sugerida: 1 respaldo diario, conservar los últimos 14 días y
   copiar semanalmente un respaldo fuera del servidor.
   Además respaldar la carpeta wwwroot\comprobantes de la API.
   ===================================================================== */
SET NOCOUNT ON;
DECLARE @archivo NVARCHAR(400) =
    N'$(BackupDir)\PasanakuDB_' + FORMAT(SYSDATETIME(), 'yyyyMMdd_HHmmss') + N'.bak';

BACKUP DATABASE [PasanakuDB]
    TO DISK = @archivo
    WITH INIT, CHECKSUM, STATS = 25,
         NAME = N'PasanakuDB - Respaldo completo';

RESTORE VERIFYONLY FROM DISK = @archivo WITH CHECKSUM;

PRINT 'Respaldo generado y verificado: ' + @archivo;
GO
