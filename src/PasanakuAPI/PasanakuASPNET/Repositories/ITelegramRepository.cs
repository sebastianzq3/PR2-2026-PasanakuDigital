using PasanakuAPI.Models;

namespace PasanakuAPI.Repositories
{
    /// <summary>Acceso a datos de las alertas por Telegram (separado de IPasanakuRepository).</summary>
    public interface ITelegramRepository
    {
        Task<bool> EstaVinculadoAsync(int idUsuario);
        Task GuardarCodigoVinculoAsync(int idUsuario, string codigo, DateTime expira);
        /// <summary>Asocia el chat al usuario dueño del código vigente. Devuelve su nombre o null si el código no sirve.</summary>
        Task<string?> VincularPorCodigoAsync(string codigo, long chatId);
        Task DesvincularAsync(int idUsuario);
        Task<int> DesvincularPorChatAsync(long chatId);

        /// <summary>Participantes vinculados con la cuota del ciclo actual pendiente (todos los grupos activos).</summary>
        Task<List<PendientePagoTelegram>> ObtenerPendientesVinculadosAsync();
        Task<List<PendientePagoTelegram>> ObtenerPendientesPorChatAsync(long chatId);
        /// <summary>Pendientes de un grupo, vinculados o no (para el recordatorio manual del organizador).</summary>
        Task<List<PendientePagoTelegram>> ObtenerPendientesGrupoAsync(int idGrupo);

        /// <summary>null si el grupo no existe; si existe, el ID del organizador.</summary>
        Task<(bool Existe, int? IdOrganizador, string Estado)> ObtenerOrganizadorAsync(int idGrupo);
        Task<DateTime?> UltimoRecordatorioManualAsync(int idGrupo);

        /// <summary>Registra un aviso; false si ese aviso automático ya se había enviado.</summary>
        Task<bool> RegistrarAvisoAsync(int idGrupo, int idUsuario, int ciclo, string tipo);
        Task AnularAvisoAsync(int idGrupo, int idUsuario, int ciclo, string tipo);
    }
}
