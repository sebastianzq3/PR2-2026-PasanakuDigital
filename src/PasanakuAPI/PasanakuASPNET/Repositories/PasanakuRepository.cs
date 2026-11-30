using Microsoft.Data.SqlClient;
using PasanakuAPI.Models;
using PasanakuAPI.Services;
using System.Data;

namespace PasanakuAPI.Repositories
{
    public class PasanakuRepository : IPasanakuRepository
    {
        private readonly string _connectionString;

        // Hash ficticio: se verifica contra él cuando el correo no existe, para que
        // el tiempo de respuesta no revele qué correos están registrados.
        private static readonly string HashFicticio = PasswordService.Hashear("pasanaku-hash-ficticio");

        private const string MsgSoloOrganizador = "Solo el organizador del Pasanaku puede realizar esta acción.";
        private const string MsgGrupoNoEncontrado = "Pasanaku no encontrado.";

        public PasanakuRepository(IConfiguration configuration)
        {
            string? cadena = configuration.GetConnectionString("SqlServerConnection");
            if (string.IsNullOrWhiteSpace(cadena))
                throw new InvalidOperationException(
                    "Cadena de conexión 'SqlServerConnection' no configurada. " +
                    "Defínela en appsettings.Development.json (local) o en la variable de entorno " +
                    "ConnectionStrings__SqlServerConnection (servidor).");
            _connectionString = cadena;
        }

        private async Task<SqlConnection> AbrirConexionAsync()
        {
            var conn = new SqlConnection(_connectionString);
            await conn.OpenAsync();
            return conn;
        }

        // =====================================================================
        // Información de grupo + permisos del usuario en sesión
        // =====================================================================
        private sealed class InfoGrupo
        {
            public string Estado { get; init; } = string.Empty;
            public int CicloActual { get; init; }
            public decimal MontoCuota { get; init; }
            public string Frecuencia { get; init; } = string.Empty;
            public DateTime FechaInicio { get; init; }
            public int? IdOrganizador { get; init; }
            public bool SesionEsMiembro { get; init; }
            public bool EsOrganizador(int idUsuario) => IdOrganizador == idUsuario;
            public bool PuedeVer(int idUsuario) => EsOrganizador(idUsuario) || SesionEsMiembro;
        }

        /// <param name="bloquear">
        /// true = lee la fila con UPDLOCK/HOLDLOCK dentro de la transacción. Así dos operaciones
        /// que cambian el estado del grupo (pagar, anular, avanzar turno) se ejecutan en serie.
        /// </param>
        private static async Task<InfoGrupo?> ObtenerInfoGrupoAsync(
            SqlConnection conn, SqlTransaction? tx, int idGrupo, int idUsuarioSesion, bool bloquear)
        {
            string hint = bloquear ? "WITH (UPDLOCK, HOLDLOCK)" : "";
            string sql = $@"
                SELECT g.Estado, g.CicloActual, g.MontoCuota, g.Frecuencia, g.FechaInicio, g.ID_Organizador,
                       CASE WHEN EXISTS (SELECT 1 FROM Miembros_Grupo m
                                         WHERE m.ID_Grupo = g.ID AND m.ID_Usuario = @IdUsuario)
                            THEN 1 ELSE 0 END
                FROM Grupos g {hint}
                WHERE g.ID = @IdGrupo;";

            using var cmd = new SqlCommand(sql, conn, tx);
            cmd.Parameters.Add("@IdGrupo", SqlDbType.Int).Value = idGrupo;
            cmd.Parameters.Add("@IdUsuario", SqlDbType.Int).Value = idUsuarioSesion;

            using var reader = await cmd.ExecuteReaderAsync();
            if (!await reader.ReadAsync()) return null;

            return new InfoGrupo
            {
                Estado = reader.GetString(0),
                CicloActual = reader.GetInt32(1),
                MontoCuota = reader.GetDecimal(2),
                Frecuencia = reader.GetString(3),
                FechaInicio = reader.GetDateTime(4),
                IdOrganizador = reader.IsDBNull(5) ? null : reader.GetInt32(5),
                SesionEsMiembro = reader.GetInt32(6) == 1
            };
        }

        private static bool EsViolacionUnica(SqlException ex) => ex.Number == 2627 || ex.Number == 2601;

        // =====================================================================
        // USUARIOS
        // =====================================================================

        // 1. Validar credenciales (BCrypt) + migración automática de contraseñas v1
        public async Task<UsuarioSimpleDto?> ValidarCredencialesAsync(string correo, string password)
        {
            using var conn = await AbrirConexionAsync();

            const string sql = @"
                SELECT ID, Nombre + ' ' + Apellido, Telefono, Correo, PasswordHash
                FROM Usuarios
                WHERE Correo = @Correo AND Activo = 1;";

            UsuarioSimpleDto? usuario = null;
            string? hashAlmacenado = null;

            using (var cmd = new SqlCommand(sql, conn))
            {
                cmd.Parameters.Add("@Correo", SqlDbType.VarChar, 100).Value = correo.Trim();
                using var reader = await cmd.ExecuteReaderAsync();
                if (await reader.ReadAsync())
                {
                    usuario = new UsuarioSimpleDto
                    {
                        IdUsuario = reader.GetInt32(0),
                        NombreCompleto = reader.GetString(1),
                        Telefono = reader.GetString(2),
                        Correo = reader.GetString(3)
                    };
                    hashAlmacenado = reader.GetString(4);
                }
            }

            if (usuario == null || hashAlmacenado == null)
            {
                PasswordService.Verificar(password, HashFicticio, out _);
                return null;
            }

            if (!PasswordService.Verificar(password, hashAlmacenado, out bool requiereRehash))
                return null;

            if (requiereRehash)
            {
                using var cmdRehash = new SqlCommand(
                    "UPDATE Usuarios SET PasswordHash = @Hash WHERE ID = @Id;", conn);
                cmdRehash.Parameters.Add("@Hash", SqlDbType.VarChar, 256).Value = PasswordService.Hashear(password);
                cmdRehash.Parameters.Add("@Id", SqlDbType.Int).Value = usuario.IdUsuario;
                await cmdRehash.ExecuteNonQueryAsync();
            }

            return usuario;
        }

        // 2. Registrar nuevo usuario/participante (contraseña hasheada)
        public async Task<ResultadoOperacion> RegistrarUsuarioAsync(RegistrarUsuarioRequest req)
        {
            using var conn = await AbrirConexionAsync();

            const string sql = @"
                INSERT INTO Usuarios (Nombre, Apellido, Telefono, Correo, PasswordHash)
                OUTPUT INSERTED.ID
                VALUES (@Nombre, @Apellido, @Telefono, @Correo, @Hash);";

            try
            {
                using var cmd = new SqlCommand(sql, conn);
                cmd.Parameters.Add("@Nombre", SqlDbType.NVarChar, 50).Value = req.Nombre.Trim();
                cmd.Parameters.Add("@Apellido", SqlDbType.NVarChar, 50).Value = req.Apellido.Trim();
                cmd.Parameters.Add("@Telefono", SqlDbType.VarChar, 20).Value = req.Telefono.Trim();
                cmd.Parameters.Add("@Correo", SqlDbType.VarChar, 100).Value = req.Correo.Trim();
                cmd.Parameters.Add("@Hash", SqlDbType.VarChar, 256).Value = PasswordService.Hashear(req.Password);

                int nuevoId = (int)(await cmd.ExecuteScalarAsync())!;
                return ResultadoOperacion.Ok("Participante registrado correctamente.", nuevoId);
            }
            catch (SqlException ex) when (EsViolacionUnica(ex))
            {
                return ResultadoOperacion.Conflicto("Ya existe un usuario registrado con ese correo electrónico.");
            }
        }

        // 3. Listar usuarios activos (para asignarlos a un nuevo Pasanaku)
        public async Task<List<UsuarioSimpleDto>> ObtenerUsuariosActivosAsync()
        {
            var lista = new List<UsuarioSimpleDto>();
            using var conn = await AbrirConexionAsync();

            const string sql = @"
                SELECT ID, Nombre + ' ' + Apellido, Telefono, Correo
                FROM Usuarios
                WHERE Activo = 1
                ORDER BY Nombre ASC;";
            using var cmd = new SqlCommand(sql, conn);
            using var reader = await cmd.ExecuteReaderAsync();

            while (await reader.ReadAsync())
            {
                lista.Add(new UsuarioSimpleDto
                {
                    IdUsuario = reader.GetInt32(0),
                    NombreCompleto = reader.GetString(1),
                    Telefono = reader.GetString(2),
                    Correo = reader.GetString(3)
                });
            }
            return lista;
        }

        // 4. Perfil del usuario en sesión
        public async Task<PerfilUsuarioDto?> ObtenerPerfilAsync(int idUsuario)
        {
            using var conn = await AbrirConexionAsync();
            const string sql = @"
                SELECT ID, Nombre, Apellido, Telefono, Correo, FechaRegistro
                FROM Usuarios
                WHERE ID = @Id AND Activo = 1;";

            using var cmd = new SqlCommand(sql, conn);
            cmd.Parameters.Add("@Id", SqlDbType.Int).Value = idUsuario;
            using var reader = await cmd.ExecuteReaderAsync();
            if (!await reader.ReadAsync()) return null;

            return new PerfilUsuarioDto
            {
                IdUsuario = reader.GetInt32(0),
                Nombre = reader.GetString(1),
                Apellido = reader.GetString(2),
                Telefono = reader.GetString(3),
                Correo = reader.GetString(4),
                FechaRegistro = reader.GetDateTime(5).ToString("dd/MM/yyyy")
            };
        }

        // 5. UPDATE Usuarios: editar perfil
        public async Task<ResultadoOperacion> ActualizarPerfilAsync(int idUsuario, ActualizarPerfilRequest req)
        {
            using var conn = await AbrirConexionAsync();
            const string sql = @"
                UPDATE Usuarios
                SET Nombre = @Nombre, Apellido = @Apellido, Telefono = @Telefono
                WHERE ID = @Id AND Activo = 1;";

            using var cmd = new SqlCommand(sql, conn);
            cmd.Parameters.Add("@Nombre", SqlDbType.NVarChar, 50).Value = req.Nombre.Trim();
            cmd.Parameters.Add("@Apellido", SqlDbType.NVarChar, 50).Value = req.Apellido.Trim();
            cmd.Parameters.Add("@Telefono", SqlDbType.VarChar, 20).Value = req.Telefono.Trim();
            cmd.Parameters.Add("@Id", SqlDbType.Int).Value = idUsuario;

            int filas = await cmd.ExecuteNonQueryAsync();
            return filas == 1
                ? ResultadoOperacion.Ok("Perfil actualizado correctamente.")
                : ResultadoOperacion.NoEncontrado("Usuario no encontrado o dado de baja.");
        }

        // 6. UPDATE Usuarios: cambiar contraseña (verifica la actual)
        public async Task<ResultadoOperacion> CambiarPasswordAsync(int idUsuario, CambiarPasswordRequest req)
        {
            using var conn = await AbrirConexionAsync();

            string? hashActual;
            using (var cmd = new SqlCommand("SELECT PasswordHash FROM Usuarios WHERE ID = @Id AND Activo = 1;", conn))
            {
                cmd.Parameters.Add("@Id", SqlDbType.Int).Value = idUsuario;
                hashActual = (string?)await cmd.ExecuteScalarAsync();
            }

            if (hashActual == null)
                return ResultadoOperacion.NoEncontrado("Usuario no encontrado o dado de baja.");

            if (!PasswordService.Verificar(req.PasswordActual, hashActual, out _))
                return ResultadoOperacion.Invalido("La contraseña actual no es correcta.");

            if (req.PasswordActual == req.PasswordNueva)
                return ResultadoOperacion.Invalido("La nueva contraseña debe ser diferente a la actual.");

            using (var cmd = new SqlCommand("UPDATE Usuarios SET PasswordHash = @Hash WHERE ID = @Id;", conn))
            {
                cmd.Parameters.Add("@Hash", SqlDbType.VarChar, 256).Value = PasswordService.Hashear(req.PasswordNueva);
                cmd.Parameters.Add("@Id", SqlDbType.Int).Value = idUsuario;
                await cmd.ExecuteNonQueryAsync();
            }

            return ResultadoOperacion.Ok("Contraseña actualizada correctamente.");
        }

        // 7. DELETE lógico de Usuarios: baja de la cuenta
        public async Task<ResultadoOperacion> DarDeBajaUsuarioAsync(int idUsuario)
        {
            using var conn = await AbrirConexionAsync();
            using var tx = (SqlTransaction)await conn.BeginTransactionAsync();

            const string sqlGruposActivos = @"
                SELECT COUNT(*)
                FROM Grupos g
                WHERE g.Estado = 'Activo'
                  AND (g.ID_Organizador = @Id
                       OR EXISTS (SELECT 1 FROM Miembros_Grupo m WHERE m.ID_Grupo = g.ID AND m.ID_Usuario = @Id));";

            using (var cmd = new SqlCommand(sqlGruposActivos, conn, tx))
            {
                cmd.Parameters.Add("@Id", SqlDbType.Int).Value = idUsuario;
                int activos = (int)(await cmd.ExecuteScalarAsync())!;
                if (activos > 0)
                {
                    await tx.RollbackAsync();
                    return ResultadoOperacion.Invalido(
                        $"No puedes dar de baja tu cuenta: participas en {activos} Pasanaku(s) activo(s). " +
                        "Espera a que finalicen o sean cancelados.");
                }
            }

            using (var cmd = new SqlCommand(
                "UPDATE Usuarios SET Activo = 0, FechaBaja = SYSDATETIME() WHERE ID = @Id AND Activo = 1;", conn, tx))
            {
                cmd.Parameters.Add("@Id", SqlDbType.Int).Value = idUsuario;
                int filas = await cmd.ExecuteNonQueryAsync();
                if (filas == 0)
                {
                    await tx.RollbackAsync();
                    return ResultadoOperacion.NoEncontrado("Usuario no encontrado o ya dado de baja.");
                }
            }

            await tx.CommitAsync();
            return ResultadoOperacion.Ok("Tu cuenta fue dada de baja. Tu historial de pagos se conserva.");
        }

        // 7b. Convierte a BCrypt cualquier contraseña v1 que siga en texto plano.
        //     Se ejecuta al iniciar la API: tras migrar una BD antigua no queda ninguna en claro.
        public async Task<int> MigrarPasswordsTextoPlanoAsync()
        {
            using var conn = await AbrirConexionAsync();

            var pendientes = new List<(int Id, string Valor)>();
            using (var cmd = new SqlCommand("SELECT ID, PasswordHash FROM Usuarios;", conn))
            using (var reader = await cmd.ExecuteReaderAsync())
            {
                while (await reader.ReadAsync())
                {
                    string valor = reader.GetString(1);
                    if (!PasswordService.EsHashBcrypt(valor))
                        pendientes.Add((reader.GetInt32(0), valor));
                }
            }

            foreach (var (id, valor) in pendientes)
            {
                using var cmd = new SqlCommand(
                    "UPDATE Usuarios SET PasswordHash = @Hash WHERE ID = @Id AND PasswordHash = @Anterior;", conn);
                cmd.Parameters.Add("@Hash", SqlDbType.VarChar, 256).Value = PasswordService.Hashear(valor);
                cmd.Parameters.Add("@Id", SqlDbType.Int).Value = id;
                cmd.Parameters.Add("@Anterior", SqlDbType.VarChar, 256).Value = valor;
                await cmd.ExecuteNonQueryAsync();
            }

            return pendientes.Count;
        }

        // =====================================================================
        // GRUPOS
        // =====================================================================

        // 8. Listar los grupos donde el usuario es organizador o miembro
        public async Task<List<GrupoResumenDto>> ObtenerGruposDelUsuarioAsync(int idUsuario)
        {
            var grupos = new List<GrupoResumenDto>();
            using var conn = await AbrirConexionAsync();

            const string sql = @"
                SELECT g.ID, g.Nombre, g.MontoCuota, g.Frecuencia, g.Estado
                FROM Grupos g
                WHERE g.ID_Organizador = @IdUsuario
                   OR EXISTS (SELECT 1 FROM Miembros_Grupo m WHERE m.ID_Grupo = g.ID AND m.ID_Usuario = @IdUsuario)
                ORDER BY g.ID DESC;";
            using var cmd = new SqlCommand(sql, conn);
            cmd.Parameters.Add("@IdUsuario", SqlDbType.Int).Value = idUsuario;
            using var reader = await cmd.ExecuteReaderAsync();

            while (await reader.ReadAsync())
            {
                grupos.Add(new GrupoResumenDto
                {
                    IdGrupo = reader.GetInt32(0),
                    Nombre = reader.GetString(1),
                    MontoCuota = reader.GetDecimal(2),
                    Frecuencia = reader.GetString(3),
                    Estado = reader.GetString(4)
                });
            }
            return grupos;
        }

        // 9. Crear un nuevo grupo de Pasanaku y sus turnos en una sola transacción
        public async Task<ResultadoOperacion> CrearGrupoConMiembrosAsync(CrearGrupoRequest req, int idOrganizador)
        {
            var ids = req.IdsUsuariosOrdenados ?? new List<int>();
            if (ids.Count < 2)
                return ResultadoOperacion.Invalido("Un Pasanaku necesita al menos 2 participantes asignados.");
            if (ids.Distinct().Count() != ids.Count)
                return ResultadoOperacion.Invalido("Un participante no puede tener más de un turno en el mismo Pasanaku.");
            if (req.FechaInicio == default)
                return ResultadoOperacion.Invalido("Debes indicar la fecha de inicio.");

            using var conn = await AbrirConexionAsync();
            using var tx = (SqlTransaction)await conn.BeginTransactionAsync();

            try
            {
                // Todos los participantes deben existir y estar activos
                var nombresParam = ids.Select((_, i) => $"@u{i}").ToList();
                string sqlValidar = $"SELECT COUNT(*) FROM Usuarios WHERE Activo = 1 AND ID IN ({string.Join(",", nombresParam)});";
                using (var cmdValidar = new SqlCommand(sqlValidar, conn, tx))
                {
                    for (int i = 0; i < ids.Count; i++)
                        cmdValidar.Parameters.Add(nombresParam[i], SqlDbType.Int).Value = ids[i];

                    int validos = (int)(await cmdValidar.ExecuteScalarAsync())!;
                    if (validos != ids.Count)
                    {
                        await tx.RollbackAsync();
                        return ResultadoOperacion.Invalido("Uno o más participantes no existen o fueron dados de baja.");
                    }
                }

                const string sqlGrupo = @"
                    INSERT INTO Grupos (Nombre, MontoCuota, Frecuencia, FechaInicio, CicloActual, Estado, ID_Organizador)
                    OUTPUT INSERTED.ID
                    VALUES (@Nombre, @MontoCuota, @Frecuencia, @FechaInicio, 1, 'Activo', @IdOrganizador);";

                int nuevoIdGrupo;
                using (var cmdGrupo = new SqlCommand(sqlGrupo, conn, tx))
                {
                    cmdGrupo.Parameters.Add("@Nombre", SqlDbType.NVarChar, 100).Value = req.Nombre.Trim();
                    cmdGrupo.Parameters.Add("@MontoCuota", SqlDbType.Decimal).Value = req.MontoCuota;
                    cmdGrupo.Parameters["@MontoCuota"].Precision = 10;
                    cmdGrupo.Parameters["@MontoCuota"].Scale = 2;
                    cmdGrupo.Parameters.Add("@Frecuencia", SqlDbType.VarChar, 20).Value = req.Frecuencia;
                    cmdGrupo.Parameters.Add("@FechaInicio", SqlDbType.Date).Value = req.FechaInicio.Date;
                    cmdGrupo.Parameters.Add("@IdOrganizador", SqlDbType.Int).Value = idOrganizador;

                    nuevoIdGrupo = (int)(await cmdGrupo.ExecuteScalarAsync())!;
                }

                const string sqlMiembro = @"
                    INSERT INTO Miembros_Grupo (ID_Grupo, ID_Usuario, TurnoCobro, EstadoCobro)
                    VALUES (@IdGrupo, @IdUsuario, @TurnoCobro, 'Pendiente');";

                for (int i = 0; i < ids.Count; i++)
                {
                    using var cmdMiembro = new SqlCommand(sqlMiembro, conn, tx);
                    cmdMiembro.Parameters.Add("@IdGrupo", SqlDbType.Int).Value = nuevoIdGrupo;
                    cmdMiembro.Parameters.Add("@IdUsuario", SqlDbType.Int).Value = ids[i];
                    cmdMiembro.Parameters.Add("@TurnoCobro", SqlDbType.Int).Value = i + 1;
                    await cmdMiembro.ExecuteNonQueryAsync();
                }

                await tx.CommitAsync();
                return ResultadoOperacion.Ok("Nuevo Pasanaku creado exitosamente con todos sus turnos.", nuevoIdGrupo);
            }
            catch (SqlException)
            {
                await tx.RollbackAsync();
                return ResultadoOperacion.Invalido("No se pudo crear el Pasanaku. Verifica los datos e inténtalo nuevamente.");
            }
        }

        // 10. UPDATE Grupos: editar datos. Cuota, frecuencia y fecha solo antes del primer pago.
        public async Task<ResultadoOperacion> EditarGrupoAsync(int idGrupo, EditarGrupoRequest req, int idUsuarioSesion)
        {
            if (req.FechaInicio == default)
                return ResultadoOperacion.Invalido("Debes indicar la fecha de inicio.");

            using var conn = await AbrirConexionAsync();
            using var tx = (SqlTransaction)await conn.BeginTransactionAsync();

            var info = await ObtenerInfoGrupoAsync(conn, tx, idGrupo, idUsuarioSesion, bloquear: true);
            if (info == null) { await tx.RollbackAsync(); return ResultadoOperacion.NoEncontrado(MsgGrupoNoEncontrado); }
            if (!info.EsOrganizador(idUsuarioSesion)) { await tx.RollbackAsync(); return ResultadoOperacion.SinPermiso(MsgSoloOrganizador); }
            if (info.Estado != "Activo") { await tx.RollbackAsync(); return ResultadoOperacion.Invalido("Solo se puede editar un Pasanaku activo."); }

            bool cambiaCondiciones = info.MontoCuota != req.MontoCuota
                                     || info.Frecuencia != req.Frecuencia
                                     || info.FechaInicio.Date != req.FechaInicio.Date;

            if (cambiaCondiciones)
            {
                using var cmdPagos = new SqlCommand("SELECT COUNT(*) FROM Pagos WHERE ID_Grupo = @IdGrupo;", conn, tx);
                cmdPagos.Parameters.Add("@IdGrupo", SqlDbType.Int).Value = idGrupo;
                int pagos = (int)(await cmdPagos.ExecuteScalarAsync())!;
                if (pagos > 0 || info.CicloActual > 1)
                {
                    await tx.RollbackAsync();
                    return ResultadoOperacion.Invalido(
                        "La cuota, la frecuencia y la fecha de inicio solo pueden cambiarse antes del primer pago. " +
                        "El nombre sí puede editarse.");
                }
            }

            const string sqlUpdate = @"
                UPDATE Grupos
                SET Nombre = @Nombre, MontoCuota = @MontoCuota, Frecuencia = @Frecuencia, FechaInicio = @FechaInicio
                WHERE ID = @IdGrupo;";
            using (var cmd = new SqlCommand(sqlUpdate, conn, tx))
            {
                cmd.Parameters.Add("@Nombre", SqlDbType.NVarChar, 100).Value = req.Nombre.Trim();
                cmd.Parameters.Add("@MontoCuota", SqlDbType.Decimal).Value = req.MontoCuota;
                cmd.Parameters["@MontoCuota"].Precision = 10;
                cmd.Parameters["@MontoCuota"].Scale = 2;
                cmd.Parameters.Add("@Frecuencia", SqlDbType.VarChar, 20).Value = req.Frecuencia;
                cmd.Parameters.Add("@FechaInicio", SqlDbType.Date).Value = req.FechaInicio.Date;
                cmd.Parameters.Add("@IdGrupo", SqlDbType.Int).Value = idGrupo;
                await cmd.ExecuteNonQueryAsync();
            }

            await tx.CommitAsync();
            return ResultadoOperacion.Ok("Pasanaku actualizado correctamente.");
        }

        // 11. DELETE lógico de Grupos: cancelar el Pasanaku (se conserva todo el historial)
        public async Task<ResultadoOperacion> CancelarGrupoAsync(int idGrupo, int idUsuarioSesion)
        {
            using var conn = await AbrirConexionAsync();
            using var tx = (SqlTransaction)await conn.BeginTransactionAsync();

            var info = await ObtenerInfoGrupoAsync(conn, tx, idGrupo, idUsuarioSesion, bloquear: true);
            if (info == null) { await tx.RollbackAsync(); return ResultadoOperacion.NoEncontrado(MsgGrupoNoEncontrado); }
            if (!info.EsOrganizador(idUsuarioSesion)) { await tx.RollbackAsync(); return ResultadoOperacion.SinPermiso(MsgSoloOrganizador); }
            if (info.Estado != "Activo") { await tx.RollbackAsync(); return ResultadoOperacion.Invalido("Solo se puede cancelar un Pasanaku activo."); }

            using (var cmd = new SqlCommand("UPDATE Grupos SET Estado = 'Cancelado' WHERE ID = @IdGrupo;", conn, tx))
            {
                cmd.Parameters.Add("@IdGrupo", SqlDbType.Int).Value = idGrupo;
                await cmd.ExecuteNonQueryAsync();
            }

            await tx.CommitAsync();
            return ResultadoOperacion.Ok("El Pasanaku fue cancelado. Su historial de turnos y pagos se conserva.");
        }

        // 12. Dashboard completo de un grupo (solo organizador o miembros)
        public async Task<(ResultadoOperacion Resultado, DashboardGrupoDto? Dashboard)> ObtenerDashboardGrupoAsync(int idGrupo, int idUsuarioSesion)
        {
            using var conn = await AbrirConexionAsync();

            var info = await ObtenerInfoGrupoAsync(conn, null, idGrupo, idUsuarioSesion, bloquear: false);
            if (info == null) return (ResultadoOperacion.NoEncontrado(MsgGrupoNoEncontrado), null);
            if (!info.PuedeVer(idUsuarioSesion))
                return (ResultadoOperacion.SinPermiso("No participas en este Pasanaku."), null);

            DashboardGrupoDto? dashboard = null;

            const string sqlGrupo = @"
                SELECT g.ID, g.Nombre, g.MontoCuota, g.Frecuencia, g.FechaInicio, g.CicloActual, g.Estado,
                       g.ID_Organizador, o.Nombre + ' ' + o.Apellido,
                       CASE WHEN EXISTS (SELECT 1 FROM Pagos p WHERE p.ID_Grupo = g.ID AND p.Anulado = 0) THEN 1 ELSE 0 END
                FROM Grupos g
                LEFT JOIN Usuarios o ON o.ID = g.ID_Organizador
                WHERE g.ID = @IdGrupo;";

            using (var cmdGrupo = new SqlCommand(sqlGrupo, conn))
            {
                cmdGrupo.Parameters.Add("@IdGrupo", SqlDbType.Int).Value = idGrupo;
                using var reader = await cmdGrupo.ExecuteReaderAsync();
                if (await reader.ReadAsync())
                {
                    var fechaInicio = reader.GetDateTime(4);
                    int? idOrganizador = reader.IsDBNull(7) ? null : reader.GetInt32(7);
                    dashboard = new DashboardGrupoDto
                    {
                        IdGrupo = reader.GetInt32(0),
                        NombreGrupo = reader.GetString(1),
                        MontoCuota = reader.GetDecimal(2),
                        Frecuencia = reader.GetString(3),
                        FechaInicio = fechaInicio.ToString("dd/MM/yyyy"),
                        FechaInicioIso = fechaInicio.ToString("yyyy-MM-dd"),
                        CicloActual = reader.GetInt32(5),
                        EstadoGrupo = reader.GetString(6),
                        IdOrganizador = idOrganizador,
                        NombreOrganizador = reader.IsDBNull(8) ? null : reader.GetString(8),
                        EsOrganizador = idOrganizador == idUsuarioSesion,
                        IdUsuarioSesion = idUsuarioSesion,
                        TienePagosVigentes = reader.GetInt32(9) == 1
                    };
                }
            }

            if (dashboard == null) return (ResultadoOperacion.NoEncontrado(MsgGrupoNoEncontrado), null);

            const string sqlMiembros = @"
                SELECT
                    u.ID,
                    u.Nombre + ' ' + u.Apellido AS NombreCompleto,
                    u.Telefono,
                    mg.TurnoCobro,
                    mg.EstadoCobro,
                    p.ID AS IdPago,
                    p.FechaPago,
                    p.ComprobanteUrl
                FROM Miembros_Grupo mg
                INNER JOIN Usuarios u ON mg.ID_Usuario = u.ID
                LEFT JOIN Pagos p ON mg.ID_Grupo = p.ID_Grupo
                                 AND mg.ID_Usuario = p.ID_Usuario
                                 AND p.CicloCorrespondiente = @CicloActual
                                 AND p.Anulado = 0
                WHERE mg.ID_Grupo = @IdGrupo
                ORDER BY mg.TurnoCobro ASC;";

            using (var cmdMiembros = new SqlCommand(sqlMiembros, conn))
            {
                cmdMiembros.Parameters.Add("@IdGrupo", SqlDbType.Int).Value = idGrupo;
                cmdMiembros.Parameters.Add("@CicloActual", SqlDbType.Int).Value = dashboard.CicloActual;

                using var reader = await cmdMiembros.ExecuteReaderAsync();
                while (await reader.ReadAsync())
                {
                    bool yaPago = !reader.IsDBNull(5);
                    dashboard.Miembros.Add(new MiembroEstadoDto
                    {
                        IdUsuario = reader.GetInt32(0),
                        NombreCompleto = reader.GetString(1),
                        Telefono = reader.GetString(2),
                        TurnoCobro = reader.GetInt32(3),
                        EstadoCobro = reader.GetString(4),
                        PagoCicloActual = yaPago,
                        IdPagoCicloActual = yaPago ? reader.GetInt32(5) : null,
                        FechaPagoCicloActual = yaPago ? reader.GetDateTime(6).ToString("dd/MM/yyyy HH:mm") : null,
                        ComprobanteUrl = !reader.IsDBNull(7) ? reader.GetString(7) : null
                    });
                }
            }

            dashboard.TotalMiembros = dashboard.Miembros.Count;
            dashboard.MontoRecaudadoCiclo = dashboard.Miembros.Count(m => m.PagoCicloActual) * dashboard.MontoCuota;
            dashboard.ReceptorActual = dashboard.Miembros.FirstOrDefault(m => m.TurnoCobro == dashboard.CicloActual);

            return (ResultadoOperacion.Ok("OK"), dashboard);
        }

        // =====================================================================
        // PAGOS Y TURNOS
        // =====================================================================

        // Regla de permisos: el organizador registra el pago de cualquier miembro;
        // un miembro solo puede registrar su propio pago.
        private static ResultadoOperacion EvaluarPermisoPago(InfoGrupo? info, bool pagadorEsMiembro, int idUsuarioPagador, int idUsuarioSesion)
        {
            if (info == null) return ResultadoOperacion.NoEncontrado("El grupo especificado no existe.");
            if (!info.PuedeVer(idUsuarioSesion)) return ResultadoOperacion.SinPermiso("No participas en este Pasanaku.");
            if (info.Estado != "Activo") return ResultadoOperacion.Invalido("El Pasanaku no se encuentra activo.");
            if (!pagadorEsMiembro) return ResultadoOperacion.Invalido("El participante indicado no pertenece a este Pasanaku.");
            if (!info.EsOrganizador(idUsuarioSesion) && idUsuarioPagador != idUsuarioSesion)
                return ResultadoOperacion.SinPermiso("Solo puedes registrar tu propio pago. El organizador puede registrar el de cualquier participante.");
            return ResultadoOperacion.Ok("OK");
        }

        private static async Task<bool> EsMiembroAsync(SqlConnection conn, SqlTransaction? tx, int idGrupo, int idUsuario)
        {
            using var cmd = new SqlCommand(
                "SELECT COUNT(*) FROM Miembros_Grupo WHERE ID_Grupo = @IdGrupo AND ID_Usuario = @IdUsuario;", conn, tx);
            cmd.Parameters.Add("@IdGrupo", SqlDbType.Int).Value = idGrupo;
            cmd.Parameters.Add("@IdUsuario", SqlDbType.Int).Value = idUsuario;
            return (int)(await cmd.ExecuteScalarAsync())! > 0;
        }

        // 13. Validación previa (antes de guardar el archivo del comprobante en disco)
        public async Task<ResultadoOperacion> ValidarPermisoPagoAsync(int idGrupo, int idUsuarioPagador, int idUsuarioSesion)
        {
            using var conn = await AbrirConexionAsync();
            var info = await ObtenerInfoGrupoAsync(conn, null, idGrupo, idUsuarioSesion, bloquear: false);
            bool pagadorEsMiembro = info != null && await EsMiembroAsync(conn, null, idGrupo, idUsuarioPagador);
            return EvaluarPermisoPago(info, pagadorEsMiembro, idUsuarioPagador, idUsuarioSesion);
        }

        // 14. CREATE Pagos: registrar cuota del ciclo actual (con bloqueo del grupo)
        public async Task<ResultadoOperacion> RegistrarPagoCicloActualAsync(int idGrupo, int idUsuarioPagador, string? comprobanteUrl, int idUsuarioSesion)
        {
            using var conn = await AbrirConexionAsync();
            using var tx = (SqlTransaction)await conn.BeginTransactionAsync();

            try
            {
                var info = await ObtenerInfoGrupoAsync(conn, tx, idGrupo, idUsuarioSesion, bloquear: true);
                bool pagadorEsMiembro = info != null && await EsMiembroAsync(conn, tx, idGrupo, idUsuarioPagador);
                var permiso = EvaluarPermisoPago(info, pagadorEsMiembro, idUsuarioPagador, idUsuarioSesion);
                if (!permiso.Exito)
                {
                    await tx.RollbackAsync();
                    return permiso;
                }

                const string sqlInsert = @"
                    INSERT INTO Pagos (ID_Grupo, ID_Usuario, Monto, FechaPago, CicloCorrespondiente, ComprobanteUrl, ID_UsuarioRegistro)
                    VALUES (@IdGrupo, @IdUsuario, @Monto, GETDATE(), @Ciclo, @ComprobanteUrl, @IdSesion);";

                using (var cmdInsert = new SqlCommand(sqlInsert, conn, tx))
                {
                    cmdInsert.Parameters.Add("@IdGrupo", SqlDbType.Int).Value = idGrupo;
                    cmdInsert.Parameters.Add("@IdUsuario", SqlDbType.Int).Value = idUsuarioPagador;
                    cmdInsert.Parameters.Add("@Monto", SqlDbType.Decimal).Value = info!.MontoCuota;
                    cmdInsert.Parameters["@Monto"].Precision = 10;
                    cmdInsert.Parameters["@Monto"].Scale = 2;
                    cmdInsert.Parameters.Add("@Ciclo", SqlDbType.Int).Value = info.CicloActual;
                    cmdInsert.Parameters.Add("@ComprobanteUrl", SqlDbType.NVarChar, 300).Value = (object?)comprobanteUrl ?? DBNull.Value;
                    cmdInsert.Parameters.Add("@IdSesion", SqlDbType.Int).Value = idUsuarioSesion;
                    await cmdInsert.ExecuteNonQueryAsync();
                }

                await tx.CommitAsync();
                return ResultadoOperacion.Ok("Pago y comprobante registrados exitosamente.");
            }
            catch (SqlException ex) when (EsViolacionUnica(ex))
            {
                await tx.RollbackAsync();
                return ResultadoOperacion.Conflicto("Este participante ya registró su cuota en el turno actual.");
            }
        }

        // 15. READ Pagos: historial completo del grupo (todos los ciclos, incluye anulados)
        public async Task<(ResultadoOperacion Resultado, List<PagoHistorialDto>? Pagos)> ObtenerHistorialPagosAsync(int idGrupo, int idUsuarioSesion)
        {
            using var conn = await AbrirConexionAsync();

            var info = await ObtenerInfoGrupoAsync(conn, null, idGrupo, idUsuarioSesion, bloquear: false);
            if (info == null) return (ResultadoOperacion.NoEncontrado(MsgGrupoNoEncontrado), null);
            if (!info.PuedeVer(idUsuarioSesion)) return (ResultadoOperacion.SinPermiso("No participas en este Pasanaku."), null);

            const string sql = @"
                SELECT p.ID, p.ID_Usuario, u.Nombre + ' ' + u.Apellido, p.Monto, p.FechaPago,
                       p.CicloCorrespondiente, p.ComprobanteUrl,
                       r.Nombre + ' ' + r.Apellido,
                       p.Anulado, p.FechaAnulacion, p.MotivoAnulacion,
                       a.Nombre + ' ' + a.Apellido
                FROM Pagos p
                INNER JOIN Usuarios u ON u.ID = p.ID_Usuario
                LEFT JOIN Usuarios r ON r.ID = p.ID_UsuarioRegistro
                LEFT JOIN Usuarios a ON a.ID = p.ID_UsuarioAnulo
                WHERE p.ID_Grupo = @IdGrupo
                ORDER BY p.CicloCorrespondiente DESC, p.FechaPago DESC;";

            var pagos = new List<PagoHistorialDto>();
            using var cmd = new SqlCommand(sql, conn);
            cmd.Parameters.Add("@IdGrupo", SqlDbType.Int).Value = idGrupo;
            using var reader = await cmd.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                pagos.Add(new PagoHistorialDto
                {
                    IdPago = reader.GetInt32(0),
                    IdUsuario = reader.GetInt32(1),
                    NombreCompleto = reader.GetString(2),
                    Monto = reader.GetDecimal(3),
                    FechaPago = reader.GetDateTime(4).ToString("dd/MM/yyyy HH:mm"),
                    Ciclo = reader.GetInt32(5),
                    ComprobanteUrl = reader.IsDBNull(6) ? null : reader.GetString(6),
                    RegistradoPor = reader.IsDBNull(7) ? null : reader.GetString(7),
                    Anulado = reader.GetBoolean(8),
                    FechaAnulacion = reader.IsDBNull(9) ? null : reader.GetDateTime(9).ToString("dd/MM/yyyy HH:mm"),
                    MotivoAnulacion = reader.IsDBNull(10) ? null : reader.GetString(10),
                    AnuladoPor = reader.IsDBNull(11) ? null : reader.GetString(11)
                });
            }

            return (ResultadoOperacion.Ok("OK"), pagos);
        }

        // 16. Anulación controlada de un pago erróneo (solo organizador, solo turno en curso)
        public async Task<ResultadoOperacion> AnularPagoAsync(int idGrupo, int idPago, string motivo, int idUsuarioSesion)
        {
            using var conn = await AbrirConexionAsync();
            using var tx = (SqlTransaction)await conn.BeginTransactionAsync();

            var info = await ObtenerInfoGrupoAsync(conn, tx, idGrupo, idUsuarioSesion, bloquear: true);
            if (info == null) { await tx.RollbackAsync(); return ResultadoOperacion.NoEncontrado(MsgGrupoNoEncontrado); }
            if (!info.EsOrganizador(idUsuarioSesion)) { await tx.RollbackAsync(); return ResultadoOperacion.SinPermiso(MsgSoloOrganizador); }
            if (info.Estado != "Activo") { await tx.RollbackAsync(); return ResultadoOperacion.Invalido("Solo se pueden anular pagos de un Pasanaku activo."); }

            const string sql = @"
                UPDATE Pagos
                SET Anulado = 1, FechaAnulacion = SYSDATETIME(), MotivoAnulacion = @Motivo, ID_UsuarioAnulo = @IdSesion
                WHERE ID = @IdPago AND ID_Grupo = @IdGrupo AND Anulado = 0 AND CicloCorrespondiente = @Ciclo;";

            using (var cmd = new SqlCommand(sql, conn, tx))
            {
                cmd.Parameters.Add("@Motivo", SqlDbType.NVarChar, 250).Value = motivo.Trim();
                cmd.Parameters.Add("@IdSesion", SqlDbType.Int).Value = idUsuarioSesion;
                cmd.Parameters.Add("@IdPago", SqlDbType.Int).Value = idPago;
                cmd.Parameters.Add("@IdGrupo", SqlDbType.Int).Value = idGrupo;
                cmd.Parameters.Add("@Ciclo", SqlDbType.Int).Value = info.CicloActual;

                if (await cmd.ExecuteNonQueryAsync() == 0)
                {
                    await tx.RollbackAsync();
                    return ResultadoOperacion.Invalido(
                        "Solo se pueden anular pagos vigentes del turno en curso (los turnos cerrados no se modifican).");
                }
            }

            await tx.CommitAsync();
            return ResultadoOperacion.Ok("Pago anulado. El participante puede volver a registrar su cuota de este turno.");
        }

        // 17. Entregar pozo y avanzar al siguiente turno (solo organizador, con bloqueo)
        public async Task<ResultadoOperacion> AvanzarSiguienteTurnoAsync(int idGrupo, int idUsuarioSesion)
        {
            using var conn = await AbrirConexionAsync();
            using var tx = (SqlTransaction)await conn.BeginTransactionAsync();

            try
            {
                // UPDLOCK/HOLDLOCK: si llegan dos peticiones a la vez, la segunda espera
                // a que la primera termine y luego ve el ciclo ya avanzado.
                var info = await ObtenerInfoGrupoAsync(conn, tx, idGrupo, idUsuarioSesion, bloquear: true);
                if (info == null) { await tx.RollbackAsync(); return ResultadoOperacion.NoEncontrado("Grupo no encontrado."); }
                if (!info.EsOrganizador(idUsuarioSesion)) { await tx.RollbackAsync(); return ResultadoOperacion.SinPermiso(MsgSoloOrganizador); }
                if (info.Estado != "Activo") { await tx.RollbackAsync(); return ResultadoOperacion.Invalido("El Pasanaku no se encuentra activo."); }

                int cicloActual = info.CicloActual;
                int totalMiembros, pagosRealizados;

                const string sqlConteo = @"
                    SELECT
                        (SELECT COUNT(*) FROM Miembros_Grupo WHERE ID_Grupo = @IdGrupo),
                        (SELECT COUNT(*) FROM Pagos WHERE ID_Grupo = @IdGrupo AND CicloCorrespondiente = @Ciclo AND Anulado = 0);";

                using (var cmdConteo = new SqlCommand(sqlConteo, conn, tx))
                {
                    cmdConteo.Parameters.Add("@IdGrupo", SqlDbType.Int).Value = idGrupo;
                    cmdConteo.Parameters.Add("@Ciclo", SqlDbType.Int).Value = cicloActual;
                    using var reader = await cmdConteo.ExecuteReaderAsync();
                    await reader.ReadAsync();
                    totalMiembros = reader.GetInt32(0);
                    pagosRealizados = reader.GetInt32(1);
                }

                if (pagosRealizados < totalMiembros)
                {
                    await tx.RollbackAsync();
                    return ResultadoOperacion.Invalido($"Aún faltan {totalMiembros - pagosRealizados} pagos para cerrar este turno.");
                }

                using (var cmdCobrado = new SqlCommand(@"
                    UPDATE Miembros_Grupo SET EstadoCobro = 'Cobrado'
                    WHERE ID_Grupo = @IdGrupo AND TurnoCobro = @Ciclo;", conn, tx))
                {
                    cmdCobrado.Parameters.Add("@IdGrupo", SqlDbType.Int).Value = idGrupo;
                    cmdCobrado.Parameters.Add("@Ciclo", SqlDbType.Int).Value = cicloActual;
                    await cmdCobrado.ExecuteNonQueryAsync();
                }

                bool esUltimoTurno = cicloActual >= totalMiembros;
                string sqlGrupo = esUltimoTurno
                    ? "UPDATE Grupos SET Estado = 'Finalizado' WHERE ID = @IdGrupo AND CicloActual = @Ciclo AND Estado = 'Activo';"
                    : "UPDATE Grupos SET CicloActual = CicloActual + 1 WHERE ID = @IdGrupo AND CicloActual = @Ciclo AND Estado = 'Activo';";

                using (var cmdGrupo = new SqlCommand(sqlGrupo, conn, tx))
                {
                    cmdGrupo.Parameters.Add("@IdGrupo", SqlDbType.Int).Value = idGrupo;
                    cmdGrupo.Parameters.Add("@Ciclo", SqlDbType.Int).Value = cicloActual;

                    // Control optimista adicional: si otra operación ya cambió el ciclo, no se aplica nada
                    if (await cmdGrupo.ExecuteNonQueryAsync() != 1)
                    {
                        await tx.RollbackAsync();
                        return ResultadoOperacion.Conflicto("El turno ya fue cerrado por otra operación. Actualiza el panel.");
                    }
                }

                await tx.CommitAsync();
                return esUltimoTurno
                    ? ResultadoOperacion.Ok("¡Pozo entregado! Todos los turnos han concluido y el Pasanaku ha finalizado.")
                    : ResultadoOperacion.Ok($"¡Pozo entregado! El Pasanaku avanzó al Turno #{cicloActual + 1}.");
            }
            catch (SqlException)
            {
                await tx.RollbackAsync();
                return ResultadoOperacion.Invalido("Error al procesar el cierre de turno. Inténtalo nuevamente.");
            }
        }
    }
}
