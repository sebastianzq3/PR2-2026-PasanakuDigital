namespace PasanakuAPI.Models
{
    /// <summary>
    /// Sección "Telegram" de la configuración. El token NUNCA va en el repositorio:
    ///   Local:    dotnet user-secrets set "Telegram:BotToken" "&lt;token de @BotFather&gt;"
    ///   Servidor: variable de entorno Telegram__BotToken
    /// Sin token las alertas quedan desactivadas y el resto de la app funciona igual.
    /// </summary>
    public class TelegramOpciones
    {
        public string BotToken { get; set; } = string.Empty;

        /// <summary>Usuario del bot (sin @). Si queda vacío se obtiene de Telegram con getMe.</summary>
        public string BotUsername { get; set; } = string.Empty;

        /// <summary>URL base de la Bot API (solo se cambia para pruebas con un servidor simulado).</summary>
        public string ApiBase { get; set; } = "https://api.telegram.org";

        /// <summary>Cada cuántos minutos se revisan los pagos pendientes.</summary>
        public int IntervaloMinutos { get; set; } = 5;

        /// <summary>Días antes del vencimiento en que se envía el recordatorio.</summary>
        public int DiasAvisoPrevio { get; set; } = 1;

        /// <summary>Horario (hora local del servidor) en que se envían avisos automáticos.</summary>
        public int HoraDesde { get; set; } = 8;
        public int HoraHasta { get; set; } = 21;

        /// <summary>Minutos que deben pasar entre dos recordatorios manuales del mismo grupo.</summary>
        public int MinutosEntreRecordatoriosManuales { get; set; } = 30;

        public bool Activo => !string.IsNullOrWhiteSpace(BotToken);
    }

    /// <summary>Un participante que todavía no pagó la cuota del ciclo actual de un grupo activo.</summary>
    public class PendientePagoTelegram
    {
        public int IdGrupo { get; set; }
        public string NombreGrupo { get; set; } = string.Empty;
        public decimal MontoCuota { get; set; }
        public string Frecuencia { get; set; } = string.Empty;
        public DateTime FechaInicio { get; set; }
        public int CicloActual { get; set; }
        public int TotalMiembros { get; set; }
        public int IdUsuario { get; set; }
        public string NombreUsuario { get; set; } = string.Empty;
        public long? ChatId { get; set; }
        public string? NombreReceptor { get; set; }
        public bool EsReceptor { get; set; }
    }

    public class TelegramEstadoDto
    {
        public bool Configurado { get; set; }
        public bool Vinculado { get; set; }
        public string? BotUsername { get; set; }
    }

    public class TelegramVinculoDto
    {
        public string Codigo { get; set; } = string.Empty;
        public string? Enlace { get; set; }
        public string? BotUsername { get; set; }
        public int MinutosValidez { get; set; }
    }
}
