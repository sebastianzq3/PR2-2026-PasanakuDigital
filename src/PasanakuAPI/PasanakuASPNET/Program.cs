using Microsoft.AspNetCore.Authentication.JwtBearer;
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

            builder.Services.AddControllers();
            builder.Services.AddScoped<PasanakuRepository>();

            // Servicio Singleton Anti-Bots (Baneo temporal de IP en memoria)
            builder.Services.AddSingleton<IpRateLimitService>();

            // Configuración de Autenticación JWT
            var key = Encoding.UTF8.GetBytes(builder.Configuration["Jwt:Key"]!);
            builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
                .AddJwtBearer(options =>
                {
                    options.TokenValidationParameters = new TokenValidationParameters
                    {
                        ValidateIssuerSigningKey = true,
                        IssuerSigningKey = new SymmetricSecurityKey(key),
                        ValidateIssuer = false,
                        ValidateAudience = false
                    };
                });

            builder.Services.AddCors(options =>
            {
                options.AddPolicy("PermitirFrontend", policy =>
                {
                    policy.AllowAnyOrigin()
                          .AllowAnyHeader()
                          .AllowAnyMethod();
                });
            });

            var app = builder.Build();

            app.UseHttpsRedirection();

            // Habilita el acceso público a archivos estáticos en wwwroot/comprobantes
            app.UseStaticFiles();

            app.UseCors("PermitirFrontend");

            app.UseAuthentication();
            app.UseAuthorization();

            app.MapControllers();

            app.Run();
        }
    }
}