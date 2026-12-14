using Microsoft.Extensions.Options;
using PasanakuAPI.Models;
using PasanakuAPI.Repositories;

namespace PasanakuAPI.Services
{
    /// <summary>
    /// Servicio en segundo plano de las alertas por Telegram:
    ///  1. Atiende los mensajes al bot (long polling): /start CODIGO vincula la cuenta,
    ///     /pendientes lista las cuotas por pagar y /desvincular corta los avisos.
    ///  2. Cada <see cref="TelegramOpciones.IntervaloMinutos"/> revisa las cuotas pendientes
    ///     de los grupos activos y envía, una sola vez por ciclo, el aviso que corresponda:
    ///     Inicio (ya te toca pagar) → Recordatorio (vence pronto) → Vence (hoy) → Atrasado.
    /// Sin token configurado no hace nada.
    /// </summary>
    public class TelegramWorker : BackgroundService
    {
        private readonly TelegramBotClient _bot;
        private readonly IServiceScopeFactory _scopes;
        private readonly TelegramOpciones _opciones;
        private readonly ILogger<TelegramWorker> _logger;

        public TelegramWorker(TelegramBotClient bot, IServiceScopeFactory scopes, IOptions<TelegramOpciones> opciones, ILogger<TelegramWorker> logger)
        {
            _bot = bot;
            _scopes = scopes;
            _opciones = opciones.Value;
            _logger = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken ct)
        {
            if (!_opciones.Activo)
            {
                _logger.LogInformation("Alertas por Telegram desactivadas (falta Telegram:BotToken).");
                return;
            }

            await Task.Yield();
            try
            {
                string? usuario = await _bot.ResolverUsuarioBotAsync(ct);
                _logger.LogInformation("Alertas por Telegram activas con el bot @{Bot}.", usuario ?? "?");
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                _logger.LogWarning("No se pudo identificar el bot de Telegram ({Tipo}). Se reintentará.", ex.GetType().Name);
            }

            long offset = 0;
            DateTime proximaRevision = DateTime.Now.AddSeconds(15);
            var intervalo = TimeSpan.FromMinutes(Math.Clamp(_opciones.IntervaloMinutos, 1, 1440));

            while (!ct.IsCancellationRequested)
            {
                try
                {
                    var actualizaciones = await _bot.ObtenerActualizacionesAsync(offset, 20, ct);
                    foreach (var act in actualizaciones)
                    {
                        offset = Math.Max(offset, act.UpdateId + 1);
                        await AtenderMensajeAsync(act.Message, ct);
                    }

                    if (DateTime.Now >= proximaRevision)
                    {
                        proximaRevision = DateTime.Now + intervalo;
                        await RevisarPendientesAsync(ct);
                    }
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex)
                {
                    // Sin red, BD apagada o migración 06_telegram.sql sin ejecutar: se reintenta luego
                    _logger.LogWarning("Telegram: {Tipo}: {Mensaje}", ex.GetType().Name, ex.Message);
                    try { await Task.Delay(TimeSpan.FromSeconds(30), ct); } catch (OperationCanceledException) { break; }
                }
            }
        }

        private async Task AtenderMensajeAsync(TelegramBotClient.MensajeTelegram? mensaje, CancellationToken ct)
        {
            if (mensaje?.Chat == null || string.IsNullOrWhiteSpace(mensaje.Text)) return;
            if (mensaje.Chat.Type != null && mensaje.Chat.Type != "private") return;

            long chat = mensaje.Chat.Id;
            string[] partes = mensaje.Text.Trim().Split(' ', 2, StringSplitOptions.RemoveEmptyEntries);
            string comando = partes[0].Split('@')[0].ToLowerInvariant();
            string argumento = partes.Length > 1 ? partes[1].Trim() : string.Empty;

            using var scope = _scopes.CreateScope();
            var repo = scope.ServiceProvider.GetRequiredService<ITelegramRepository>();

            switch (comando)
            {
                case "/start" when argumento.Length > 0:
                    string? nombre = await repo.VincularPorCodigoAsync(argumento.ToUpperInvariant(), chat);
                    if (nombre == null)
                    {
                        await _bot.EnviarMensajeAsync(chat,
                            "❌ Ese código no es válido o ya venció.\nGenera uno nuevo en <b>Mi perfil → Conectar Telegram</b>.", ct);
                        return;
                    }
                    var pendientes = await repo.ObtenerPendientesPorChatAsync(chat);
                    await _bot.EnviarMensajeAsync(chat,
                        $"✅ ¡Listo, <b>{TelegramAvisos.H(nombre)}</b>! Tu cuenta quedó conectada.\n" +
                        "Te avisaré aquí cuando te toque pagar en cada Pasanaku.\n\n" +
                        TelegramAvisos.ListaPendientes(pendientes, DateTime.Today), ct);
                    break;

                case "/pendientes":
                    var lista = await repo.ObtenerPendientesPorChatAsync(chat);
                    await _bot.EnviarMensajeAsync(chat, TelegramAvisos.ListaPendientes(lista, DateTime.Today), ct);
                    break;

                case "/desvincular":
                case "/stop":
                    int filas = await repo.DesvincularPorChatAsync(chat);
                    await _bot.EnviarMensajeAsync(chat, filas > 0
                        ? "🔕 Listo, ya no recibirás avisos. Puedes volver a conectarte desde <b>Mi perfil</b>."
                        : "Este chat no está conectado a ninguna cuenta.", ct);
                    break;

                default:
                    await _bot.EnviarMensajeAsync(chat, TelegramAvisos.Ayuda, ct);
                    break;
            }
        }

        private async Task RevisarPendientesAsync(CancellationToken ct)
        {
            int hora = DateTime.Now.Hour;
            if (hora < _opciones.HoraDesde || hora >= _opciones.HoraHasta) return; // no molestar de noche

            using var scope = _scopes.CreateScope();
            var repo = scope.ServiceProvider.GetRequiredService<ITelegramRepository>();
            var pendientes = await repo.ObtenerPendientesVinculadosAsync();
            DateTime hoy = DateTime.Today;
            int enviados = 0;

            foreach (var p in pendientes)
            {
                if (ct.IsCancellationRequested || p.ChatId is not long chat) continue;

                DateTime vence = TelegramAvisos.FechaVencimiento(p.FechaInicio, p.Frecuencia, p.CicloActual);
                string tipo = TelegramAvisos.TipoAutomatico(hoy, vence, _opciones.DiasAvisoPrevio);

                if (!await repo.RegistrarAvisoAsync(p.IdGrupo, p.IdUsuario, p.CicloActual, tipo))
                    continue; // ya enviado en este ciclo

                if (await _bot.EnviarMensajeAsync(chat, TelegramAvisos.Mensaje(p, tipo, hoy), ct))
                    enviados++;
                else
                    await repo.AnularAvisoAsync(p.IdGrupo, p.IdUsuario, p.CicloActual, tipo); // se reintenta

                await Task.Delay(60, ct); // Telegram limita ~30 mensajes por segundo
            }

            if (enviados > 0)
                _logger.LogInformation("Telegram: {Cantidad} aviso(s) de pago enviados.", enviados);
        }
    }
}
