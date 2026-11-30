using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PasanakuAPI.Models;
using PasanakuAPI.Repositories;

namespace PasanakuAPI.Controllers
{
    /// <summary>
    /// Operaciones del usuario autenticado sobre su propia cuenta.
    /// El ID siempre se toma del token: nadie puede modificar la cuenta de otro.
    /// </summary>
    [Authorize]
    [ApiController]
    [Route("api/[controller]")]
    public class UsuariosController : ControllerBase
    {
        private readonly IPasanakuRepository _repository;

        public UsuariosController(IPasanakuRepository repository)
        {
            _repository = repository;
        }

        [HttpGet("me")]
        public async Task<IActionResult> ObtenerPerfil()
        {
            var perfil = await _repository.ObtenerPerfilAsync(this.ObtenerIdUsuarioSesion());
            return perfil == null
                ? NotFound(new { mensaje = "Usuario no encontrado o dado de baja." })
                : Ok(perfil);
        }

        [HttpPut("me")]
        public async Task<IActionResult> ActualizarPerfil([FromBody] ActualizarPerfilRequest request)
        {
            var resultado = await _repository.ActualizarPerfilAsync(this.ObtenerIdUsuarioSesion(), request);
            return this.ResultadoHttp(resultado);
        }

        [HttpPut("me/password")]
        public async Task<IActionResult> CambiarPassword([FromBody] CambiarPasswordRequest request)
        {
            var resultado = await _repository.CambiarPasswordAsync(this.ObtenerIdUsuarioSesion(), request);
            return this.ResultadoHttp(resultado);
        }

        [HttpDelete("me")]
        public async Task<IActionResult> DarDeBaja()
        {
            var resultado = await _repository.DarDeBajaUsuarioAsync(this.ObtenerIdUsuarioSesion());
            return this.ResultadoHttp(resultado);
        }
    }
}
