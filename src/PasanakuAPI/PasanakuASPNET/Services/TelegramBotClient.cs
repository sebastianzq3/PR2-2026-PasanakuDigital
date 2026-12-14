using Microsoft.Extensions.Options;
using PasanakuAPI.Models;
using System.Net.Http.Json;
using System.Text.Json.Serialization;

namespace PasanakuAPI.Services
{
    /// <summary>
    /// Cliente mínimo de la Bot API de Telegram (https://core.telegram.org/bots/api):
    /// getMe, getUpdates (long polling) y sendMessage. El token va en la ruta de la URL,
    /// por eso el HttpClient se registra sin loggers (ver Program.cs) y nunca se escribe en logs.
    /// </summary>
    public class TelegramBotClient
    {
        public const string NombreCliente = "telegram";

        private readonly IHttpClientFactory _fabrica;
        private readonly TelegramOpciones _opciones;
        private readonly ILogger<TelegramBotClient> _logger;
        private string? _usuarioBot;

        public TelegramBotClient(IHttpClientFactory fabrica, IOptions<TelegramOpciones> opciones, ILogger<TelegramBotClient> logger)
        {
            _fabrica = fabrica;
            _opciones = opciones.Value;
            _logger = logger;
            if (!string.IsNullOrWhiteSpace(_opciones.BotUsername))
                _usuarioBot = _opciones.BotUsername.TrimStart('@');
        }

        public bool Activo => _opciones.Activo;

        /// <summary>Usuario del bot (sin @), de la configuración o de getMe.</summary>
        public string? UsuarioBot => _usuarioBot;

        // JSON con Content-Length explícito (sin chunked transfer encoding)
        private static StringContent Json(object cuerpo) =>
            new(System.Text.Json.JsonSerializer.Serialize(cuerpo), System.Text.Encoding.UTF8, "application/json");

        private HttpClient Http => _fabrica.CreateClient(NombreCliente);

        private string Url(string metodo) => $"{_opciones.ApiBase.TrimEnd('/')}/bot{_opciones.BotToken.Trim()}/{metodo}";

        public async Task<string?> ResolverUsuarioBotAsync(CancellationToken ct)
        {
            if (_usuarioBot != null || !Activo) return _usuarioBot;
            var respuesta = await LlamarAsync<UsuarioTelegram>("getMe", null, ct);
            _usuarioBot = respuesta?.Username;
            return _usuarioBot;
        }

        public async Task<List<ActualizacionTelegram>> ObtenerActualizacionesAsync(long offset, int segundosEspera, CancellationToken ct)
        {
            var cuerpo = new { offset, timeout = segundosEspera, allowed_updates = new[] { "message" } };
            return await LlamarAsync<List<ActualizacionTelegram>>("getUpdates", cuerpo, ct) ?? new();
        }

        /// <summary>Envía un mensaje con formato HTML. Devuelve false si Telegram lo rechazó.</summary>
        public async Task<bool> EnviarMensajeAsync(long chatId, string html, CancellationToken ct = default)
        {
            if (!Activo) return false;
            var cuerpo = new { chat_id = chatId, text = html, parse_mode = "HTML", disable_web_page_preview = true };
            try
            {
                using var respuesta = await Http.PostAsync(Url("sendMessage"), Json(cuerpo), ct);
                if (respuesta.IsSuccessStatusCode) return true;
                _logger.LogWarning("Telegram rechazó el mensaje al chat {Chat}: HTTP {Codigo}.", chatId, (int)respuesta.StatusCode);
                return false;
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
            {
                _logger.LogWarning("No se pudo contactar a Telegram ({Tipo}).", ex.GetType().Name);
                return false;
            }
        }

        private async Task<T?> LlamarAsync<T>(string metodo, object? cuerpo, CancellationToken ct)
        {
            using var respuesta = await Http.PostAsync(Url(metodo), Json(cuerpo ?? new { }), ct);
            if (!respuesta.IsSuccessStatusCode)
            {
                _logger.LogWarning("Telegram {Metodo} respondió HTTP {Codigo}.", metodo, (int)respuesta.StatusCode);
                return default;
            }
            var envoltorio = await respuesta.Content.ReadFromJsonAsync<RespuestaTelegram<T>>(cancellationToken: ct);
            return envoltorio is { Ok: true } ? envoltorio.Result : default;
        }

        // ---------------- DTO de la Bot API (solo los campos usados) ----------------
        private sealed class RespuestaTelegram<T>
        {
            [JsonPropertyName("ok")] public bool Ok { get; set; }
            [JsonPropertyName("result")] public T? Result { get; set; }
        }

        public sealed class UsuarioTelegram
        {
            [JsonPropertyName("username")] public string? Username { get; set; }
            [JsonPropertyName("first_name")] public string? FirstName { get; set; }
        }

        public sealed class ChatTelegram
        {
            [JsonPropertyName("id")] public long Id { get; set; }
            [JsonPropertyName("type")] public string? Type { get; set; }
        }

        public sealed class MensajeTelegram
        {
            [JsonPropertyName("chat")] public ChatTelegram? Chat { get; set; }
            [JsonPropertyName("from")] public UsuarioTelegram? From { get; set; }
            [JsonPropertyName("text")] public string? Text { get; set; }
        }

        public sealed class ActualizacionTelegram
        {
            [JsonPropertyName("update_id")] public long UpdateId { get; set; }
            [JsonPropertyName("message")] public MensajeTelegram? Message { get; set; }
        }
    }
}
