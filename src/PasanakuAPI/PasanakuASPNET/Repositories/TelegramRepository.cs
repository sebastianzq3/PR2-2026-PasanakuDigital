using Microsoft.Data.SqlClient;
using PasanakuAPI.Models;
using System.Data;

namespace PasanakuAPI.Repositories
{
    public class TelegramRepository : ITelegramRepository
    {
        private readonly string _connectionString;

        public TelegramRepository(IConfiguration configuration)
        {
            _connectionString = configuration.GetConnectionString("SqlServerConnection")
                ?? throw new InvalidOperationException("Cadena de conexión 'SqlServerConnection' no configurada.");
        }

        private async Task<SqlConnection> AbrirConexionAsync()
        {
            var conn = new SqlConnection(_connectionString);
            await conn.OpenAsync();
            return conn;
        }

        public async Task<bool> EstaVinculadoAsync(int idUsuario)
        {
            using var conn = await AbrirConexionAsync();
            using var cmd = new SqlCommand("SELECT TelegramChatId FROM Usuarios WHERE ID = @Id", conn);
            cmd.Parameters.Add("@Id", SqlDbType.Int).Value = idUsuario;
            object? valor = await cmd.ExecuteScalarAsync();
            return valor != null && valor != DBNull.Value;
        }

        public async Task GuardarCodigoVinculoAsync(int idUsuario, string codigo, DateTime expira)
        {
            using var conn = await AbrirConexionAsync();
            using var cmd = new SqlCommand(@"
                UPDATE Usuarios SET TelegramCodigo = @Codigo, TelegramCodigoExpira = @Expira
                WHERE ID = @Id AND Activo = 1", conn);
            cmd.Parameters.Add("@Id", SqlDbType.Int).Value = idUsuario;
            cmd.Parameters.Add("@Codigo", SqlDbType.VarChar, 16).Value = codigo;
            cmd.Parameters.Add("@Expira", SqlDbType.DateTime2).Value = expira;
            await cmd.ExecuteNonQueryAsync();
        }

        public async Task<string?> VincularPorCodigoAsync(string codigo, long chatId)
        {
            using var conn = await AbrirConexionAsync();
            using var cmd = new SqlCommand(@"
                UPDATE Usuarios
                SET TelegramChatId = @Chat, TelegramCodigo = NULL, TelegramCodigoExpira = NULL
                OUTPUT inserted.Nombre
                WHERE TelegramCodigo = @Codigo AND TelegramCodigoExpira >= SYSDATETIME() AND Activo = 1", conn);
            cmd.Parameters.Add("@Codigo", SqlDbType.VarChar, 16).Value = codigo;
            cmd.Parameters.Add("@Chat", SqlDbType.BigInt).Value = chatId;
            return await cmd.ExecuteScalarAsync() as string;
        }

        public async Task DesvincularAsync(int idUsuario)
        {
            using var conn = await AbrirConexionAsync();
            using var cmd = new SqlCommand(@"
                UPDATE Usuarios SET TelegramChatId = NULL, TelegramCodigo = NULL, TelegramCodigoExpira = NULL
                WHERE ID = @Id", conn);
            cmd.Parameters.Add("@Id", SqlDbType.Int).Value = idUsuario;
            await cmd.ExecuteNonQueryAsync();
        }

        public async Task<int> DesvincularPorChatAsync(long chatId)
        {
            using var conn = await AbrirConexionAsync();
            using var cmd = new SqlCommand("UPDATE Usuarios SET TelegramChatId = NULL WHERE TelegramChatId = @Chat", conn);
            cmd.Parameters.Add("@Chat", SqlDbType.BigInt).Value = chatId;
            return await cmd.ExecuteNonQueryAsync();
        }

        // Participantes de grupos activos sin pago vigente en el ciclo actual
        private const string SqlPendientes = @"
            SELECT g.ID, g.Nombre, g.MontoCuota, g.Frecuencia, g.FechaInicio, g.CicloActual,
                   t.Total,
                   u.ID, u.Nombre + ' ' + u.Apellido, u.TelegramChatId,
                   (SELECT TOP 1 r.Nombre + ' ' + r.Apellido
                      FROM Miembros_Grupo mr JOIN Usuarios r ON r.ID = mr.ID_Usuario
                     WHERE mr.ID_Grupo = g.ID AND mr.TurnoCobro = g.CicloActual),
                   CAST(CASE WHEN mg.TurnoCobro = g.CicloActual THEN 1 ELSE 0 END AS BIT)
            FROM Grupos g
            JOIN Miembros_Grupo mg ON mg.ID_Grupo = g.ID
            JOIN Usuarios u ON u.ID = mg.ID_Usuario
            CROSS APPLY (SELECT COUNT(*) AS Total FROM Miembros_Grupo x WHERE x.ID_Grupo = g.ID) t
            WHERE g.Estado = 'Activo' AND u.Activo = 1 AND g.CicloActual <= t.Total
              AND NOT EXISTS (SELECT 1 FROM Pagos p
                               WHERE p.ID_Grupo = g.ID AND p.ID_Usuario = u.ID
                                 AND p.CicloCorrespondiente = g.CicloActual AND p.Anulado = 0)";

        private async Task<List<PendientePagoTelegram>> LeerPendientesAsync(string filtro, Action<SqlParameterCollection>? parametros = null)
        {
            using var conn = await AbrirConexionAsync();
            using var cmd = new SqlCommand(SqlPendientes + " " + filtro + " ORDER BY g.ID, mg.TurnoCobro", conn);
            parametros?.Invoke(cmd.Parameters);
            using var reader = await cmd.ExecuteReaderAsync();
            var lista = new List<PendientePagoTelegram>();
            while (await reader.ReadAsync())
            {
                lista.Add(new PendientePagoTelegram
                {
                    IdGrupo = reader.GetInt32(0),
                    NombreGrupo = reader.GetString(1),
                    MontoCuota = reader.GetDecimal(2),
                    Frecuencia = reader.GetString(3),
                    FechaInicio = reader.GetDateTime(4),
                    CicloActual = reader.GetInt32(5),
                    TotalMiembros = reader.GetInt32(6),
                    IdUsuario = reader.GetInt32(7),
                    NombreUsuario = reader.GetString(8),
                    ChatId = reader.IsDBNull(9) ? null : reader.GetInt64(9),
                    NombreReceptor = reader.IsDBNull(10) ? null : reader.GetString(10),
                    EsReceptor = reader.GetBoolean(11)
                });
            }
            return lista;
        }

        public Task<List<PendientePagoTelegram>> ObtenerPendientesVinculadosAsync() =>
            LeerPendientesAsync("AND u.TelegramChatId IS NOT NULL");

        public Task<List<PendientePagoTelegram>> ObtenerPendientesPorChatAsync(long chatId) =>
            LeerPendientesAsync("AND u.TelegramChatId = @Chat",
                p => p.Add("@Chat", SqlDbType.BigInt).Value = chatId);

        public Task<List<PendientePagoTelegram>> ObtenerPendientesGrupoAsync(int idGrupo) =>
            LeerPendientesAsync("AND g.ID = @Grupo",
                p => p.Add("@Grupo", SqlDbType.Int).Value = idGrupo);

        public async Task<(bool Existe, int? IdOrganizador, string Estado)> ObtenerOrganizadorAsync(int idGrupo)
        {
            using var conn = await AbrirConexionAsync();
            using var cmd = new SqlCommand("SELECT ID_Organizador, Estado FROM Grupos WHERE ID = @Id", conn);
            cmd.Parameters.Add("@Id", SqlDbType.Int).Value = idGrupo;
            using var reader = await cmd.ExecuteReaderAsync();
            if (!await reader.ReadAsync()) return (false, null, string.Empty);
            return (true, reader.IsDBNull(0) ? null : reader.GetInt32(0), reader.GetString(1));
        }

        public async Task<DateTime?> UltimoRecordatorioManualAsync(int idGrupo)
        {
            using var conn = await AbrirConexionAsync();
            using var cmd = new SqlCommand(@"
                SELECT MAX(FechaEnvio) FROM NotificacionesTelegram
                WHERE ID_Grupo = @Id AND Tipo = 'Manual'", conn);
            cmd.Parameters.Add("@Id", SqlDbType.Int).Value = idGrupo;
            object? valor = await cmd.ExecuteScalarAsync();
            return valor is DateTime fecha ? fecha : null;
        }

        public async Task<bool> RegistrarAvisoAsync(int idGrupo, int idUsuario, int ciclo, string tipo)
        {
            using var conn = await AbrirConexionAsync();
            using var cmd = new SqlCommand(@"
                INSERT INTO NotificacionesTelegram (ID_Grupo, ID_Usuario, Ciclo, Tipo)
                VALUES (@Grupo, @Usuario, @Ciclo, @Tipo)", conn);
            cmd.Parameters.Add("@Grupo", SqlDbType.Int).Value = idGrupo;
            cmd.Parameters.Add("@Usuario", SqlDbType.Int).Value = idUsuario;
            cmd.Parameters.Add("@Ciclo", SqlDbType.Int).Value = ciclo;
            cmd.Parameters.Add("@Tipo", SqlDbType.VarChar, 20).Value = tipo;
            try
            {
                await cmd.ExecuteNonQueryAsync();
                return true;
            }
            catch (SqlException ex) when (ex.Number == 2627 || ex.Number == 2601)
            {
                return false; // ese aviso ya se envió
            }
        }

        public async Task AnularAvisoAsync(int idGrupo, int idUsuario, int ciclo, string tipo)
        {
            using var conn = await AbrirConexionAsync();
            using var cmd = new SqlCommand(@"
                DELETE TOP (1) FROM NotificacionesTelegram
                WHERE ID_Grupo = @Grupo AND ID_Usuario = @Usuario AND Ciclo = @Ciclo AND Tipo = @Tipo", conn);
            cmd.Parameters.Add("@Grupo", SqlDbType.Int).Value = idGrupo;
            cmd.Parameters.Add("@Usuario", SqlDbType.Int).Value = idUsuario;
            cmd.Parameters.Add("@Ciclo", SqlDbType.Int).Value = ciclo;
            cmd.Parameters.Add("@Tipo", SqlDbType.VarChar, 20).Value = tipo;
            await cmd.ExecuteNonQueryAsync();
        }
    }
}
