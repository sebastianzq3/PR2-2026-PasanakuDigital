using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using PasanakuAPI.Models;
using PasanakuAPI.Repositories;
using PasanakuAPI.Services;
using System.Security.Cryptography;

namespace PasanakuAPI.Controllers
{
    /// <summary>
    /// Alertas por Telegram: vincular la cuenta del usuario en sesión con su chat
    /// y que el organizador envíe un recordatorio inmediato a los que deben la cuota.
    /// </summary>
    [Authorize]
    [ApiController]
    [Route("api/[controller]")]
    public class TelegramController : ControllerBase
    {
        private const int MinutosValidezCodigo = 15;
        private const string Alfabeto = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789"; // sin 0/O ni 1/I

        private readonly ITelegramRepository _repository;
        private readonly TelegramBotClient _bot;
        private readonly TelegramOpciones _opciones;

        public TelegramController(ITelegramRepository repository, TelegramBotClient bot, IOptions<TelegramOpciones> opciones)
        {
            _repository = repository;
            _bot = bot;
            _opciones = opciones.Value;
        }

        [HttpGet("estado")]
        public async Task<IActionResult> Estado(CancellationToken ct)
        {
            if (!_opciones.Activo)
                return Ok(new TelegramEstadoDto { Configurado = false });

            string? usuarioBot = await ResolverBotSeguroAsync(ct);
            return Ok(new TelegramEstadoDto
            {
                Configurado = true,
                Vinculado = await _repository.EstaVinculadoAsync(this.ObtenerIdUsuarioSesion()),
                BotUsername = usuarioBot
            });
        }

        [HttpPost("vincular")]
        public async Task<IActionResult> GenerarVinculo(CancellationToken ct)
        {
            if (!_opciones.Activo)
                return BadRequest(new { mensaje = "Las alertas por Telegram no están activadas en este servidor." });

            string codigo = RandomNumberGenerator.GetString(Alfabeto, 8);
            await _repository.GuardarCodigoVinculoAsync(this.ObtenerIdUsuarioSesion(), codigo, DateTime.Now.AddMinutes(MinutosValidezCodigo));

            string? usuarioBot = await ResolverBotSeguroAsync(ct);
            return Ok(new TelegramVinculoDto
            {
                Codigo = codigo,
                BotUsername = usuarioBot,
                Enlace = usuarioBot == null ? null : $"https://t.me/{usuarioBot}?start={codigo}",
                MinutosValidez = MinutosValidezCodigo
            });
        }

        [HttpDelete("vincular")]
        public async Task<IActionResult> Desvincular()
        {
            await _repository.DesvincularAsync(this.ObtenerIdUsuarioSesion());
            return Ok(new { mensaje = "Telegram desconectado. Ya no recibirás avisos." });
        }

        /// <summary>El organizador avisa ahora mismo a todos los que deben la cuota del turno actual.</summary>
        [HttpPost("grupo/{idGrupo:int}/recordatorios")]
        public async Task<IActionResult> EnviarRecordatorios(int idGrupo, CancellationToken ct)
        {
            if (!_opciones.Activo)
                return BadRequest(new { mensaje = "Las alertas por Telegram no están activadas en este servidor." });

            var (existe, idOrganizador, estado) = await _repository.ObtenerOrganizadorAsync(idGrupo);
            if (!existe) return NotFound(new { mensaje = "Pasanaku no encontrado." });
            if (idOrganizador != this.ObtenerIdUsuarioSesion())
                return StatusCode(StatusCodes.Status403Forbidden, new { mensaje = "Solo el organizador puede enviar recordatorios." });
            if (estado != "Activo")
                return BadRequest(new { mensaje = "Este Pasanaku ya no está activo." });

            DateTime? ultimo = await _repository.UltimoRecordatorioManualAsync(idGrupo);
            int espera = Math.Max(0, _opciones.MinutosEntreRecordatoriosManuales);
            if (ultimo.HasValue && DateTime.Now - ultimo.Value < TimeSpan.FromMinutes(espera))
            {
                int faltan = (int)Math.Ceiling(espera - (DateTime.Now - ultimo.Value).TotalMinutes);
                return Conflict(new { mensaje = $"Ya se envió un recordatorio hace poco. Podrás volver a enviarlo en {faltan} min." });
            }

            var pendientes = await _repository.ObtenerPendientesGrupoAsync(idGrupo);
            if (pendientes.Count == 0)
                return Ok(new { mensaje = "Todos pagaron la cuota de este turno. No hay a quién recordar.", enviados = 0, sinTelegram = 0 });

            int enviados = 0;
            var sinTelegram = new List<string>();
            foreach (var p in pendientes)
            {
                if (p.ChatId is long chat &&
                    await _bot.EnviarMensajeAsync(chat, TelegramAvisos.Mensaje(p, TelegramAvisos.Manual, DateTime.Today), ct))
                {
                    enviados++;
                    await _repository.RegistrarAvisoAsync(p.IdGrupo, p.IdUsuario, p.CicloActual, TelegramAvisos.Manual);
                }
                else
                {
                    sinTelegram.Add(p.NombreUsuario);
                }
            }

            string mensaje = enviados == 0
                ? "Nadie con la cuota pendiente tiene Telegram conectado."
                : $"Recordatorio enviado a {enviados} participante(s).";
            if (sinTelegram.Count > 0)
                mensaje += $" Sin Telegram: {string.Join(", ", sinTelegram)}.";

            return Ok(new { mensaje, enviados, sinTelegram = sinTelegram.Count });
        }

        private async Task<string?> ResolverBotSeguroAsync(CancellationToken ct)
        {
            try { return await _bot.ResolverUsuarioBotAsync(ct); }
            catch (Exception) when (!ct.IsCancellationRequested) { return _bot.UsuarioBot; }
        }
    }
}
