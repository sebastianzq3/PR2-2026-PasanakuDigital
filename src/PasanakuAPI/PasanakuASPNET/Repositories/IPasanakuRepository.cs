using PasanakuAPI.Models;

namespace PasanakuAPI.Repositories
{
    /// <summary>
    /// Contrato de acceso a datos de Pasanaku Digital. Los controladores dependen
    /// de esta interfaz (no de la clase concreta), lo que permite probarlos con
    /// implementaciones falsas sin necesidad de SQL Server.
    /// </summary>
    public interface IPasanakuRepository
    {
        // Usuarios
        Task<UsuarioSimpleDto?> ValidarCredencialesAsync(string correo, string password);
        Task<ResultadoOperacion> RegistrarUsuarioAsync(RegistrarUsuarioRequest req);
        Task<List<UsuarioSimpleDto>> ObtenerUsuariosActivosAsync();
        Task<PerfilUsuarioDto?> ObtenerPerfilAsync(int idUsuario);
        Task<ResultadoOperacion> ActualizarPerfilAsync(int idUsuario, ActualizarPerfilRequest req);
        Task<ResultadoOperacion> CambiarPasswordAsync(int idUsuario, CambiarPasswordRequest req);
        Task<ResultadoOperacion> DarDeBajaUsuarioAsync(int idUsuario);
        Task<int> MigrarPasswordsTextoPlanoAsync();

        // Grupos
        Task<List<GrupoResumenDto>> ObtenerGruposDelUsuarioAsync(int idUsuario);
        Task<ResultadoOperacion> CrearGrupoConMiembrosAsync(CrearGrupoRequest req, int idOrganizador);
        Task<ResultadoOperacion> EditarGrupoAsync(int idGrupo, EditarGrupoRequest req, int idUsuarioSesion);
        Task<ResultadoOperacion> CancelarGrupoAsync(int idGrupo, int idUsuarioSesion);
        Task<(ResultadoOperacion Resultado, DashboardGrupoDto? Dashboard)> ObtenerDashboardGrupoAsync(int idGrupo, int idUsuarioSesion);

        // Pagos y turnos
        Task<ResultadoOperacion> ValidarPermisoPagoAsync(int idGrupo, int idUsuarioPagador, int idUsuarioSesion);
        Task<ResultadoOperacion> RegistrarPagoCicloActualAsync(int idGrupo, int idUsuarioPagador, string? comprobanteUrl, int idUsuarioSesion);
        Task<(ResultadoOperacion Resultado, List<PagoHistorialDto>? Pagos)> ObtenerHistorialPagosAsync(int idGrupo, int idUsuarioSesion);
        Task<ResultadoOperacion> AnularPagoAsync(int idGrupo, int idPago, string motivo, int idUsuarioSesion);
        Task<ResultadoOperacion> AvanzarSiguienteTurnoAsync(int idGrupo, int idUsuarioSesion);
    }
}
