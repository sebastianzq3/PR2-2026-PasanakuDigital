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
        private readonly IPasanakuRepository _repository;
        private readonly IWebHostEnvironment _env;

        private static readonly string[] ExtensionesPermitidas = { ".jpg", ".jpeg", ".png", ".pdf" };
        private const long MaxTamanoArchivoBytes = 5 * 1024 * 1024; // 5 MB máximo

        public PasanakuController(IPasanakuRepository repository, IWebHostEnvironment env)
        {
            _repository = repository;
            _env = env;
        }

        // Solo los grupos donde el usuario en sesión es organizador o miembro
        [HttpGet("grupos")]
        public async Task<IActionResult> ObtenerGrupos()
        {
            var grupos = await _repository.ObtenerGruposDelUsuarioAsync(this.ObtenerIdUsuarioSesion());
            return Ok(grupos);
        }

        [HttpGet("usuarios")]
        public async Task<IActionResult> ObtenerUsuarios()
        {
            var usuarios = await _repository.ObtenerUsuariosActivosAsync();
            return Ok(usuarios);
        }

        // El usuario en sesión queda registrado como organizador del grupo
        [HttpPost("grupos")]
        public async Task<IActionResult> CrearGrupo([FromBody] CrearGrupoRequest request)
        {
            var resultado = await _repository.CrearGrupoConMiembrosAsync(request, this.ObtenerIdUsuarioSesion());
            return this.ResultadoHttp(resultado, new { mensaje = resultado.Mensaje, idGrupo = resultado.IdGenerado });
        }

        [HttpGet("grupo/{idGrupo:int}")]
        public async Task<IActionResult> ObtenerDashboard(int idGrupo)
        {
            var (resultado, dashboard) = await _repository.ObtenerDashboardGrupoAsync(idGrupo, this.ObtenerIdUsuarioSesion());
            return this.ResultadoHttp(resultado, dashboard);
        }

        [HttpPut("grupo/{idGrupo:int}")]
        public async Task<IActionResult> EditarGrupo(int idGrupo, [FromBody] EditarGrupoRequest request)
        {
            var resultado = await _repository.EditarGrupoAsync(idGrupo, request, this.ObtenerIdUsuarioSesion());
            return this.ResultadoHttp(resultado);
        }

        // Baja lógica: el grupo pasa a estado 'Cancelado', no se borra nada
        [HttpDelete("grupo/{idGrupo:int}")]
        public async Task<IActionResult> CancelarGrupo(int idGrupo)
        {
            var resultado = await _repository.CancelarGrupoAsync(idGrupo, this.ObtenerIdUsuarioSesion());
            return this.ResultadoHttp(resultado);
        }

        [HttpGet("grupo/{idGrupo:int}/pagos")]
        public async Task<IActionResult> ObtenerHistorialPagos(int idGrupo)
        {
            var (resultado, pagos) = await _repository.ObtenerHistorialPagosAsync(idGrupo, this.ObtenerIdUsuarioSesion());
            return this.ResultadoHttp(resultado, pagos);
        }

        [HttpPost("grupo/{idGrupo:int}/pagos/{idPago:int}/anular")]
        public async Task<IActionResult> AnularPago(int idGrupo, int idPago, [FromBody] AnularPagoRequest request)
        {
            var resultado = await _repository.AnularPagoAsync(idGrupo, idPago, request.Motivo, this.ObtenerIdUsuarioSesion());
            return this.ResultadoHttp(resultado);
        }

        [HttpPost("pagar")]
        [Consumes("multipart/form-data")]
        [RequestSizeLimit(6 * 1024 * 1024)]
        public async Task<IActionResult> RegistrarPago([FromForm] RegistrarPagoFormRequest request)
        {
            int idSesion = this.ObtenerIdUsuarioSesion();

            if (request.Comprobante == null || request.Comprobante.Length == 0)
                return BadRequest(new { mensaje = "Debes adjuntar una imagen o PDF como comprobante de pago." });

            if (request.Comprobante.Length > MaxTamanoArchivoBytes)
                return BadRequest(new { mensaje = "El comprobante excede el tamaño máximo permitido de 5 MB." });

            string extension = Path.GetExtension(request.Comprobante.FileName).ToLowerInvariant();
            if (!ExtensionesPermitidas.Contains(extension))
                return BadRequest(new { mensaje = "Formato no permitido. Usa archivos .jpg, .jpeg, .png o .pdf." });

            // Se valida el permiso ANTES de escribir el archivo en disco
            var permiso = await _repository.ValidarPermisoPagoAsync(request.IdGrupo, request.IdUsuario, idSesion);
            if (!permiso.Exito)
                return this.ResultadoHttp(permiso);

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
            var resultado = await _repository.RegistrarPagoCicloActualAsync(request.IdGrupo, request.IdUsuario, urlRelativa, idSesion);

            if (!resultado.Exito)
            {
                // Si el registro en BD falla (ej. pago duplicado), eliminamos el archivo huérfano
                if (System.IO.File.Exists(rutaFisica))
                    System.IO.File.Delete(rutaFisica);

                return this.ResultadoHttp(resultado);
            }

            return Ok(new { mensaje = resultado.Mensaje, comprobanteUrl = urlRelativa });
        }

        [HttpPost("grupo/{idGrupo:int}/avanzar-turno")]
        public async Task<IActionResult> AvanzarTurno(int idGrupo)
        {
            var resultado = await _repository.AvanzarSiguienteTurnoAsync(idGrupo, this.ObtenerIdUsuarioSesion());
            return this.ResultadoHttp(resultado);
        }
    }
}
