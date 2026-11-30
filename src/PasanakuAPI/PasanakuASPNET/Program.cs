using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Mvc;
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
            app.UseHttpsRedirection();

            // Sirve el frontend (si se copia a wwwroot) y los comprobantes en wwwroot/comprobantes
            app.UseDefaultFiles();
            app.UseStaticFiles();

            app.UseCors("PermitirFrontend");

            app.UseAuthentication();
            app.UseAuthorization();

            app.MapControllers();

            app.Run();
        }
    }
}
