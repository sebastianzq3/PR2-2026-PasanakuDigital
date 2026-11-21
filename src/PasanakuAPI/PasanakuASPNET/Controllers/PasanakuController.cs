using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PasanakuAPI.Models;
using PasanakuAPI.Repositories;

namespace PasanakuAPI.Controllers
{
    [Authorize]
    [ApiController]
    [Route("api/[controller]")]
    public class PasanakuController : ControllerBase
    {
        private readonly PasanakuRepository _repository;
        private readonly IWebHostEnvironment _env;

        private static readonly string[] ExtensionesPermitidas = { ".jpg", ".jpeg", ".png", ".pdf" };
        private const long MaxTamanoArchivoBytes = 5 * 1024 * 1024; // 5 MB máximo

        public PasanakuController(PasanakuRepository repository, IWebHostEnvironment env)
        {
            _repository = repository;
            _env = env;
        }

        [HttpGet("grupos")]
        public async Task<IActionResult> ObtenerGrupos()
        {
            var grupos = await _repository.ObtenerGruposAsync();
            return Ok(grupos);
        }

        [HttpGet("usuarios")]
        public async Task<IActionResult> ObtenerUsuarios()
        {
            var usuarios = await _repository.ObtenerTodosLosUsuariosAsync();
            return Ok(usuarios);
        }

        [HttpPost("grupos")]
        public async Task<IActionResult> CrearGrupo([FromBody] CrearGrupoRequest request)
        {
            var resultado = await _repository.CrearGrupoConMiembrosAsync(request);
            if (!resultado.Exito)
                return BadRequest(new { mensaje = resultado.Mensaje });

            return Ok(new { mensaje = resultado.Mensaje, idGrupo = resultado.IdGrupoCreado });
        }

        [HttpGet("grupo/{idGrupo}")]
        public async Task<IActionResult> ObtenerDashboard(int idGrupo)
        {
            var data = await _repository.ObtenerDashboardGrupoAsync(idGrupo);
            if (data == null)
                return NotFound(new { mensaje = "Pasanaku no encontrado." });

            return Ok(data);
        }

        [HttpPost("pagar")]
        [Consumes("multipart/form-data")]
        public async Task<IActionResult> RegistrarPago([FromForm] RegistrarPagoFormRequest request)
        {
            if (request.Comprobante == null || request.Comprobante.Length == 0)
                return BadRequest(new { mensaje = "Debes adjuntar una imagen o PDF como comprobante de pago." });

            if (request.Comprobante.Length > MaxTamanoArchivoBytes)
                return BadRequest(new { mensaje = "El comprobante excede el tamaño máximo permitido de 5 MB." });

            string extension = Path.GetExtension(request.Comprobante.FileName).ToLowerInvariant();
            if (!ExtensionesPermitidas.Contains(extension))
                return BadRequest(new { mensaje = "Formato no permitido. Usa archivos .jpg, .jpeg, .png o .pdf." });

            string webRoot = _env.WebRootPath ?? Path.Combine(_env.ContentRootPath, "wwwroot");
            string carpetaComprobantes = Path.Combine(webRoot, "comprobantes");
            Directory.CreateDirectory(carpetaComprobantes);

            string nombreArchivo = $"pago_g{request.IdGrupo}_u{request.IdUsuario}_{Guid.NewGuid():N}{extension}";
            string rutaFisica = Path.Combine(carpetaComprobantes, nombreArchivo);

            using (var stream = new FileStream(rutaFisica, FileMode.Create))
            {
                await request.Comprobante.CopyToAsync(stream);
            }

            string urlRelativa = $"/comprobantes/{nombreArchivo}";
            var resultado = await _repository.RegistrarPagoCicloActualAsync(request.IdGrupo, request.IdUsuario, urlRelativa);

            if (!resultado.Exito)
            {
                // Si el registro en BD falla (ej. pago duplicado), eliminamos el archivo huérfano
                if (System.IO.File.Exists(rutaFisica))
                    System.IO.File.Delete(rutaFisica);

                return BadRequest(new { mensaje = resultado.Mensaje });
            }

            return Ok(new { mensaje = resultado.Mensaje, comprobanteUrl = urlRelativa });
        }

        [HttpPost("grupo/{idGrupo}/avanzar-turno")]
        public async Task<IActionResult> AvanzarTurno(int idGrupo)
        {
            var resultado = await _repository.AvanzarSiguienteTurnoAsync(idGrupo);
            if (!resultado.Exito)
                return BadRequest(new { mensaje = resultado.Mensaje });

            return Ok(new { mensaje = resultado.Mensaje });
        }
    }
}