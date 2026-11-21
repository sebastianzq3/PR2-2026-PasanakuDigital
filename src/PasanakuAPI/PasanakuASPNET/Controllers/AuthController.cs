using Microsoft.AspNetCore.Mvc;
using Microsoft.IdentityModel.Tokens;
using PasanakuAPI.Models;
using PasanakuAPI.Repositories;
using PasanakuAPI.Services;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;

namespace PasanakuAPI.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class AuthController : ControllerBase
    {
        private readonly PasanakuRepository _repository;
        private readonly IConfiguration _config;
        private readonly IpRateLimitService _rateLimitService;

        public AuthController(
            PasanakuRepository repository,
            IConfiguration config,
            IpRateLimitService rateLimitService)
        {
            _repository = repository;
            _config = config;
            _rateLimitService = rateLimitService;
        }

        private string ObtenerIpCliente()
        {
            // Soporta acceso detrás de proxy o directo por red local
            if (Request.Headers.TryGetValue("X-Forwarded-For", out var forwardedFor) && !string.IsNullOrWhiteSpace(forwardedFor))
            {
                return forwardedFor.ToString().Split(',')[0].Trim();
            }

            return HttpContext.Connection.RemoteIpAddress?.ToString() ?? "ip-desconocida";
        }

        [HttpPost("login")]
        public async Task<IActionResult> Login([FromBody] LoginRequest request)
        {
            string clientIp = ObtenerIpCliente();

            // 1. Verificar si la IP está temporalmente bloqueada
            var (estaBloqueada, segundosRestantes) = _rateLimitService.VerificarBloqueo(clientIp);
            if (estaBloqueada)
            {
                return StatusCode(StatusCodes.Status429TooManyRequests, new
                {
                    mensaje = "Demasiados intentos fallidos. Tu dirección IP ha sido bloqueada temporalmente por seguridad.",
                    segundosRestantes = segundosRestantes
                });
            }

            // 2. Validar credenciales contra SQL Server
            var usuario = await _repository.ValidarCredencialesAsync(request.Correo, request.Password);
            if (usuario == null)
            {
                var (quedoBloqueada, intentosRestantes, segundosBloqueo) = _rateLimitService.RegistrarIntentoFallido(clientIp);

                if (quedoBloqueada)
                {
                    return StatusCode(StatusCodes.Status429TooManyRequests, new
                    {
                        mensaje = "Has alcanzado el límite de 5 intentos fallidos. Acceso bloqueado temporalmente por 5 minutos.",
                        segundosRestantes = segundosBloqueo
                    });
                }

                return Unauthorized(new
                {
                    mensaje = $"Correo o contraseña incorrectos. Te quedan {intentosRestantes} intento(s) antes del bloqueo temporal."
                });
            }

            // 3. Login exitoso: limpiar historial de fallos de esa IP
            _rateLimitService.ReiniciarIntentos(clientIp);

            var key = Encoding.UTF8.GetBytes(_config["Jwt:Key"]!);
            var claims = new[]
            {
                new Claim(ClaimTypes.NameIdentifier, usuario.IdUsuario.ToString()),
                new Claim(ClaimTypes.Name, usuario.NombreCompleto),
                new Claim(ClaimTypes.Email, usuario.Correo)
            };

            var tokenDescriptor = new SecurityTokenDescriptor
            {
                Subject = new ClaimsIdentity(claims),
                Expires = DateTime.UtcNow.AddHours(8),
                SigningCredentials = new SigningCredentials(
                    new SymmetricSecurityKey(key),
                    SecurityAlgorithms.HmacSha256Signature)
            };

            var tokenHandler = new JwtSecurityTokenHandler();
            var token = tokenHandler.CreateToken(tokenDescriptor);

            return Ok(new
            {
                token = tokenHandler.WriteToken(token),
                usuario = usuario
            });
        }

        [HttpPost("registrar")]
        public async Task<IActionResult> Registrar([FromBody] RegistrarUsuarioRequest request)
        {
            var resultado = await _repository.RegistrarUsuarioAsync(request);
            if (!resultado.Exito)
                return BadRequest(new { mensaje = resultado.Mensaje });

            return Ok(new { mensaje = resultado.Mensaje, idUsuario = resultado.IdNuevo });
        }
    }
}