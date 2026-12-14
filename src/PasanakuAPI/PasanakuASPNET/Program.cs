using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.FileProviders;
using Microsoft.IdentityModel.Tokens;
using PasanakuAPI.Repositories;
using PasanakuAPI.Services;
using System.Text;

namespace PasanakuAPI
{
    public class Program
    {
        public static void Main(string[] args)
        {
            var builder = WebApplication.CreateBuilder(args);

            // Asegura que wwwroot/comprobantes exista antes de inicializar StaticFiles
            string comprobantesPath = Path.Combine(builder.Environment.ContentRootPath, "wwwroot", "comprobantes");
            Directory.CreateDirectory(comprobantesPath);

            builder.Services.AddControllers()
                .ConfigureApiBehaviorOptions(options =>
                {
                    // Errores de validación con el mismo formato { mensaje } que usa el frontend
                    options.InvalidModelStateResponseFactory = context =>
                    {
                        var errores = context.ModelState.Values
                            .SelectMany(v => v.Errors)
                            .Select(e => string.IsNullOrWhiteSpace(e.ErrorMessage) ? "Dato inválido." : e.ErrorMessage)
                            .Distinct();
                        return new BadRequestObjectResult(new { mensaje = string.Join(" ", errores) });
                    };
                });

            builder.Services.AddScoped<IPasanakuRepository, PasanakuRepository>();

            // ------------------------------------------------------------------
            // Alertas por Telegram (opcionales). El token NO está en el repositorio:
            //   Local:    dotnet user-secrets set "Telegram:BotToken" "<token de @BotFather>"
            //   Servidor: variable de entorno Telegram__BotToken
            // El HttpClient va sin loggers: la URL de la Bot API contiene el token.
            // ------------------------------------------------------------------
            builder.Services.Configure<Models.TelegramOpciones>(builder.Configuration.GetSection("Telegram"));
            builder.Services.AddScoped<ITelegramRepository, TelegramRepository>();
            builder.Services.AddHttpClient(TelegramBotClient.NombreCliente, c => c.Timeout = TimeSpan.FromSeconds(60)).RemoveAllLoggers();
            builder.Services.AddSingleton<TelegramBotClient>();
            builder.Services.AddHostedService<TelegramWorker>();

            // Servicio Singleton Anti-Bots (Baneo temporal de IP en memoria)
            builder.Services.AddSingleton<IpRateLimitService>();

            // ------------------------------------------------------------------
            // Secretos: la clave JWT NO está en el repositorio.
            //   Local:    dotnet user-secrets set "Jwt:Key" "<clave de 32+ caracteres>"
            //   Servidor: variable de entorno Jwt__Key
            // ------------------------------------------------------------------
            string? jwtKey = builder.Configuration["Jwt:Key"];
            if (string.IsNullOrWhiteSpace(jwtKey) || Encoding.UTF8.GetByteCount(jwtKey) < 32)
            {
                throw new InvalidOperationException(
                    "Falta la clave 'Jwt:Key' (mínimo 32 caracteres). " +
                    "En desarrollo ejecuta: dotnet user-secrets set \"Jwt:Key\" \"<clave>\" " +
                    "dentro de src/PasanakuAPI/PasanakuASPNET. En el servidor define la variable de entorno Jwt__Key.");
            }

            var key = Encoding.UTF8.GetBytes(jwtKey);
            builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
                .AddJwtBearer(options =>
                {
                    options.TokenValidationParameters = new TokenValidationParameters
                    {
                        ValidateIssuerSigningKey = true,
                        IssuerSigningKey = new SymmetricSecurityKey(key),
                        ValidateIssuer = false,
                        ValidateAudience = false,
                        ValidateLifetime = true
                    };
                });

            // ------------------------------------------------------------------
            // CORS: orígenes permitidos desde configuración (Cors:OrigenesPermitidos).
            // Si la lista está vacía: en Development se permite cualquier origen;
            // en Production solo el mismo origen (frontend servido por la API).
            // ------------------------------------------------------------------
            string[] origenes = builder.Configuration.GetSection("Cors:OrigenesPermitidos").Get<string[]>() ?? Array.Empty<string>();
            builder.Services.AddCors(options =>
            {
                options.AddPolicy("PermitirFrontend", policy =>
                {
                    if (origenes.Length > 0)
                        policy.WithOrigins(origenes).AllowAnyHeader().AllowAnyMethod();
                    else if (builder.Environment.IsDevelopment())
                        policy.AllowAnyOrigin().AllowAnyHeader().AllowAnyMethod();
                });
            });

            // IP real del cliente detrás de IIS/Nginx. Por defecto solo se confía en
            // proxies locales (loopback), así un cliente no puede falsificar X-Forwarded-For.
            builder.Services.Configure<ForwardedHeadersOptions>(options =>
            {
                options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
            });

            var app = builder.Build();

            // Seguridad: ninguna contraseña debe quedar en texto plano (datos de la v1)
            using (var scope = app.Services.CreateScope())
            {
                var repo = scope.ServiceProvider.GetRequiredService<IPasanakuRepository>();
                int convertidas = repo.MigrarPasswordsTextoPlanoAsync().GetAwaiter().GetResult();
                if (convertidas > 0)
                    app.Logger.LogWarning("Se convirtieron {Cantidad} contraseña(s) en texto plano a BCrypt.", convertidas);
            }

            app.UseForwardedHeaders();

            // En red local (run-lan.ps1) se usa solo HTTP: no redirigir a HTTPS.
            if (!builder.Configuration.GetValue<bool>("SoloHttp"))
                app.UseHttpsRedirection();

            // Frontend: en la versión publicada está en wwwroot; al ejecutar desde el código
            // se sirve directamente desde src/PasanakuFrontend. Así la API y la página comparten
            // origen y cualquier equipo de la red local solo necesita abrir http://<ip>:5200
            string frontendCodigo = Path.GetFullPath(Path.Combine(builder.Environment.ContentRootPath, "..", "..", "PasanakuFrontend"));
            if (!File.Exists(Path.Combine(builder.Environment.ContentRootPath, "wwwroot", "index.html")) && Directory.Exists(frontendCodigo))
            {
                var proveedor = new PhysicalFileProvider(frontendCodigo);
                app.UseDefaultFiles(new DefaultFilesOptions { FileProvider = proveedor });
                app.UseStaticFiles(new StaticFileOptions { FileProvider = proveedor });
            }

            // wwwroot: frontend publicado y comprobantes subidos (wwwroot/comprobantes)
            app.UseDefaultFiles();
            app.UseStaticFiles();

            app.UseCors("PermitirFrontend");

            app.UseAuthentication();
            app.UseAuthorization();

            app.MapControllers();

            // Comprobación rápida para QA: la API responde y llega a SQL Server
            app.MapGet("/api/salud", async (IConfiguration config) =>
            {
                string version = typeof(Program).Assembly.GetName().Version?.ToString(3) ?? "?";
                try
                {
                    await using var conn = new SqlConnection(config.GetConnectionString("SqlServerConnection"));
                    await conn.OpenAsync();
                    return Results.Ok(new { estado = "ok", version, baseDeDatos = "conectada" });
                }
                catch (Exception ex)
                {
                    return Results.Json(new { estado = "error", version, baseDeDatos = ex.Message }, statusCode: 503);
                }
            }).AllowAnonymous();

            app.Run();
        }
    }
}
