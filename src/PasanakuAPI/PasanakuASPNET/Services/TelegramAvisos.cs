using PasanakuAPI.Models;
using System.Globalization;

namespace PasanakuAPI.Services
{
    /// <summary>
    /// Reglas de las alertas (sin dependencias, fácil de probar):
    /// cuándo vence la cuota de un ciclo, qué aviso corresponde hoy y el texto de cada mensaje.
    /// </summary>
    public static class TelegramAvisos
    {
        public const string Inicio = "Inicio";
        public const string Recordatorio = "Recordatorio";
        public const string Vence = "Vence";
        public const string Atrasado = "Atrasado";
        public const string Manual = "Manual";

        private static readonly CultureInfo Cultura = CultureInfo.GetCultureInfo("es-BO");

        /// <summary>
        /// Fecha límite de pago del ciclo: el ciclo 1 vence en la fecha de inicio y cada
        /// ciclo siguiente una semana, dos semanas o un mes después.
        /// </summary>
        public static DateTime FechaVencimiento(DateTime fechaInicio, string frecuencia, int ciclo)
        {
            int pasos = Math.Max(0, ciclo - 1);
            DateTime inicio = fechaInicio.Date;
            return frecuencia switch
            {
                "Semanal" => inicio.AddDays(7 * pasos),
                "Quincenal" => inicio.AddDays(14 * pasos),
                "Mensual" => inicio.AddMonths(pasos),
                _ => inicio.AddDays(7 * pasos)
            };
        }

        /// <summary>Aviso automático que toca hoy para una cuota pendiente.</summary>
        public static string TipoAutomatico(DateTime hoy, DateTime vence, int diasAvisoPrevio)
        {
            int dias = (vence.Date - hoy.Date).Days;
            if (dias < 0) return Atrasado;
            if (dias == 0) return Vence;
            if (dias <= Math.Max(1, diasAvisoPrevio)) return Recordatorio;
            return Inicio;
        }

        public static string Dinero(decimal monto) => "Bs " + monto.ToString("N2", Cultura);

        public static string Fecha(DateTime fecha) =>
            fecha.ToString("dddd d 'de' MMMM", Cultura);

        /// <summary>Escape mínimo para el modo HTML de Telegram (solo &lt; &gt; &amp;; los acentos quedan legibles).</summary>
        public static string H(string? texto) =>
            (texto ?? string.Empty).Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;");

        private static string Cobra(PendientePagoTelegram p) =>
            p.EsReceptor ? "<b>¡tú!</b> 🎉" : $"<b>{H(p.NombreReceptor ?? "—")}</b>";

        public static string Mensaje(PendientePagoTelegram p, string tipo, DateTime hoy)
        {
            DateTime vence = FechaVencimiento(p.FechaInicio, p.Frecuencia, p.CicloActual);
            int dias = (vence.Date - hoy.Date).Days;
            string grupo = $"<b>{H(p.NombreGrupo)}</b> · turno {p.CicloActual} de {p.TotalMiembros}";
            string cuota = $"<b>{Dinero(p.MontoCuota)}</b>";

            string cuerpo = tipo switch
            {
                Inicio =>
                    $"🔔 {grupo}\n" +
                    $"Ya te toca pagar tu cuota: {cuota}\n" +
                    $"Fecha límite: <b>{Fecha(vence)}</b>\n" +
                    $"Este turno cobra: {Cobra(p)}",
                Recordatorio =>
                    $"⏰ {grupo}\n" +
                    $"Tu cuota de {cuota} vence <b>{(dias == 1 ? "mañana" : $"en {dias} días")}</b> ({Fecha(vence)}).\n" +
                    $"Este turno cobra: {Cobra(p)}",
                Vence =>
                    $"📅 {grupo}\n" +
                    $"<b>Hoy vence</b> tu cuota de {cuota}.\n" +
                    $"Este turno cobra: {Cobra(p)}",
                Atrasado =>
                    $"⚠️ {grupo}\n" +
                    $"Tu cuota de {cuota} está <b>atrasada</b> desde el {Fecha(vence)} " +
                    $"({-dias} {(dias == -1 ? "día" : "días")}).\n" +
                    $"{(p.EsReceptor ? "Este turno cobras tú: ponte al día para recibir el pozo." : $"{H(p.NombreReceptor ?? "El receptor")} espera el pozo de este turno.")}",
                _ =>
                    $"📣 {grupo}\n" +
                    $"El organizador te recuerda pagar tu cuota de {cuota}.\n" +
                    $"Fecha límite: <b>{Fecha(vence)}</b>"
            };

            return cuerpo + "\n\n<i>Cuando pagues, registra el comprobante en Pasanaku Digital.</i>";
        }

        public static string ListaPendientes(IReadOnlyList<PendientePagoTelegram> pendientes, DateTime hoy)
        {
            if (pendientes.Count == 0)
                return "✅ <b>Estás al día.</b> No tienes cuotas pendientes en ningún Pasanaku.";

            var lineas = new List<string> { $"Tienes <b>{pendientes.Count}</b> cuota(s) pendiente(s):" };
            foreach (var p in pendientes)
            {
                DateTime vence = FechaVencimiento(p.FechaInicio, p.Frecuencia, p.CicloActual);
                int dias = (vence.Date - hoy.Date).Days;
                string estado = dias < 0 ? $"<b>atrasada {-dias} d</b>" : dias == 0 ? "<b>vence hoy</b>" : $"vence {Fecha(vence)}";
                lineas.Add($"• <b>{H(p.NombreGrupo)}</b>: {Dinero(p.MontoCuota)} — {estado}");
            }
            return string.Join("\n", lineas);
        }

        public const string Ayuda =
            "Soy el bot de <b>Pasanaku Digital</b>. Te aviso cuando te toca pagar tu cuota.\n\n" +
            "Para conectarte, abre <b>Mi perfil → Conectar Telegram</b> en la página y pulsa el enlace.\n\n" +
            "Comandos:\n/pendientes — tus cuotas por pagar\n/desvincular — dejar de recibir avisos";
    }
}
