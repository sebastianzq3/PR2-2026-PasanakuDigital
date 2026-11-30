using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.Extensions.FileProviders;
using PasanakuAPI.Controllers;
using PasanakuAPI.Models;
using PasanakuAPI.Repositories;
using System.Security.Claims;
using System.Text;

namespace PasanakuAPI.Tests
{
    /// <summary>
    /// Pruebas del controlador con un repositorio falso (sin SQL Server),
    /// posibles gracias a la interfaz IPasanakuRepository.
    /// </summary>
    public class PasanakuControllerTests : IDisposable
    {
        private const int IdSesion = 3;
        private readonly string _carpetaTemporal = Path.Combine(Path.GetTempPath(), "pasanaku-tests-" + Guid.NewGuid().ToString("N"));

        public void Dispose()
        {
            if (Directory.Exists(_carpetaTemporal)) Directory.Delete(_carpetaTemporal, recursive: true);
        }

        private PasanakuController CrearControlador(RepositorioFalso repo)
        {
            var controlador = new PasanakuController(repo, new EntornoFalso(_carpetaTemporal));
            var identidad = new ClaimsIdentity(new[] { new Claim(ClaimTypes.NameIdentifier, IdSesion.ToString()) }, "Test");
            controlador.ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(identidad) }
            };
            return controlador;
        }

        private static IFormFile CrearArchivo(string nombre, int bytes = 10)
        {
            var stream = new MemoryStream(Encoding.UTF8.GetBytes(new string('x', bytes)));
            return new FormFile(stream, 0, stream.Length, "Comprobante", nombre);
        }

        private static int? CodigoHttp(IActionResult resultado) => (resultado as IStatusCodeActionResult)?.StatusCode;

        [Fact]
        public async Task RegistrarPago_SinComprobante_Devuelve400()
        {
            var controlador = CrearControlador(new RepositorioFalso());

            var resultado = await controlador.RegistrarPago(new RegistrarPagoFormRequest { IdGrupo = 1, IdUsuario = IdSesion });

            Assert.Equal(400, CodigoHttp(resultado));
        }

        [Fact]
        public async Task RegistrarPago_ExtensionNoPermitida_Devuelve400()
        {
            var controlador = CrearControlador(new RepositorioFalso());

            var resultado = await controlador.RegistrarPago(new RegistrarPagoFormRequest
            {
                IdGrupo = 1, IdUsuario = IdSesion, Comprobante = CrearArchivo("virus.exe")
            });

            Assert.Equal(400, CodigoHttp(resultado));
        }

        [Fact]
        public async Task RegistrarPago_SinPermiso_Devuelve403_YNoGuardaNada()
        {
            var repo = new RepositorioFalso
            {
                ResultadoPermisoPago = ResultadoOperacion.SinPermiso("Solo puedes registrar tu propio pago.")
            };
            var controlador = CrearControlador(repo);

            var resultado = await controlador.RegistrarPago(new RegistrarPagoFormRequest
            {
                IdGrupo = 1, IdUsuario = 99, Comprobante = CrearArchivo("pago.png")
            });

            Assert.Equal(403, CodigoHttp(resultado));
            Assert.False(repo.SeLlamoRegistrarPago);
            Assert.False(Directory.Exists(Path.Combine(_carpetaTemporal, "comprobantes")));
        }

        [Fact]
        public async Task RegistrarPago_Valido_GuardaComprobante_YUsaElUsuarioDelToken()
        {
            var repo = new RepositorioFalso();
            var controlador = CrearControlador(repo);

            var resultado = await controlador.RegistrarPago(new RegistrarPagoFormRequest
            {
                IdGrupo = 1, IdUsuario = IdSesion, Comprobante = CrearArchivo("pago.PNG")
            });

            Assert.Equal(200, CodigoHttp(resultado));
            Assert.Equal(IdSesion, repo.IdSesionRecibido);
            Assert.Single(Directory.GetFiles(Path.Combine(_carpetaTemporal, "comprobantes"), "*.png"));
        }

        [Fact]
        public async Task RegistrarPago_Duplicado_Devuelve409_YEliminaArchivoHuerfano()
        {
            var repo = new RepositorioFalso
            {
                ResultadoRegistrarPago = ResultadoOperacion.Conflicto("Este participante ya registró su cuota en el turno actual.")
            };
            var controlador = CrearControlador(repo);

            var resultado = await controlador.RegistrarPago(new RegistrarPagoFormRequest
            {
                IdGrupo = 1, IdUsuario = IdSesion, Comprobante = CrearArchivo("pago.pdf")
            });

            Assert.Equal(409, CodigoHttp(resultado));
            Assert.Empty(Directory.GetFiles(Path.Combine(_carpetaTemporal, "comprobantes")));
        }

        [Theory]
        [InlineData(TipoResultado.Exito, 200)]
        [InlineData(TipoResultado.Invalido, 400)]
        [InlineData(TipoResultado.SinPermiso, 403)]
        [InlineData(TipoResultado.NoEncontrado, 404)]
        [InlineData(TipoResultado.Conflicto, 409)]
        public async Task AvanzarTurno_TraduceResultadoACodigoHttp(TipoResultado tipo, int codigoEsperado)
        {
            var repo = new RepositorioFalso { ResultadoAvanzar = new ResultadoOperacion(tipo, "mensaje") };
            var controlador = CrearControlador(repo);

            var resultado = await controlador.AvanzarTurno(1);

            Assert.Equal(codigoEsperado, CodigoHttp(resultado));
            Assert.Equal(IdSesion, repo.IdSesionRecibido);
        }

        // ------------------------------------------------------------------
        // Dobles de prueba
        // ------------------------------------------------------------------
        private sealed class EntornoFalso : IWebHostEnvironment
        {
            public EntornoFalso(string raiz)
            {
                ContentRootPath = raiz;
                WebRootPath = raiz;
            }
            public string WebRootPath { get; set; }
            public IFileProvider WebRootFileProvider { get; set; } = new NullFileProvider();
            public string ApplicationName { get; set; } = "PasanakuAPI.Tests";
            public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
            public string ContentRootPath { get; set; }
            public string EnvironmentName { get; set; } = "Testing";
        }

        private sealed class RepositorioFalso : IPasanakuRepository
        {
            public ResultadoOperacion ResultadoPermisoPago { get; set; } = ResultadoOperacion.Ok("OK");
            public ResultadoOperacion ResultadoRegistrarPago { get; set; } = ResultadoOperacion.Ok("Pago registrado.");
            public ResultadoOperacion ResultadoAvanzar { get; set; } = ResultadoOperacion.Ok("Turno avanzado.");
            public bool SeLlamoRegistrarPago { get; private set; }
            public int? IdSesionRecibido { get; private set; }

            public Task<ResultadoOperacion> ValidarPermisoPagoAsync(int idGrupo, int idUsuarioPagador, int idUsuarioSesion)
                => Task.FromResult(ResultadoPermisoPago);

            public Task<ResultadoOperacion> RegistrarPagoCicloActualAsync(int idGrupo, int idUsuarioPagador, string? comprobanteUrl, int idUsuarioSesion)
            {
                SeLlamoRegistrarPago = true;
                IdSesionRecibido = idUsuarioSesion;
                return Task.FromResult(ResultadoRegistrarPago);
            }

            public Task<ResultadoOperacion> AvanzarSiguienteTurnoAsync(int idGrupo, int idUsuarioSesion)
            {
                IdSesionRecibido = idUsuarioSesion;
                return Task.FromResult(ResultadoAvanzar);
            }

            public Task<UsuarioSimpleDto?> ValidarCredencialesAsync(string correo, string password) => throw new NotImplementedException();
            public Task<ResultadoOperacion> RegistrarUsuarioAsync(RegistrarUsuarioRequest req) => throw new NotImplementedException();
            public Task<List<UsuarioSimpleDto>> ObtenerUsuariosActivosAsync() => throw new NotImplementedException();
            public Task<PerfilUsuarioDto?> ObtenerPerfilAsync(int idUsuario) => throw new NotImplementedException();
            public Task<ResultadoOperacion> ActualizarPerfilAsync(int idUsuario, ActualizarPerfilRequest req) => throw new NotImplementedException();
            public Task<ResultadoOperacion> CambiarPasswordAsync(int idUsuario, CambiarPasswordRequest req) => throw new NotImplementedException();
            public Task<ResultadoOperacion> DarDeBajaUsuarioAsync(int idUsuario) => throw new NotImplementedException();
            public Task<int> MigrarPasswordsTextoPlanoAsync() => throw new NotImplementedException();
            public Task<List<GrupoResumenDto>> ObtenerGruposDelUsuarioAsync(int idUsuario) => throw new NotImplementedException();
            public Task<ResultadoOperacion> CrearGrupoConMiembrosAsync(CrearGrupoRequest req, int idOrganizador) => throw new NotImplementedException();
            public Task<ResultadoOperacion> EditarGrupoAsync(int idGrupo, EditarGrupoRequest req, int idUsuarioSesion) => throw new NotImplementedException();
            public Task<ResultadoOperacion> CancelarGrupoAsync(int idGrupo, int idUsuarioSesion) => throw new NotImplementedException();
            public Task<(ResultadoOperacion Resultado, DashboardGrupoDto? Dashboard)> ObtenerDashboardGrupoAsync(int idGrupo, int idUsuarioSesion) => throw new NotImplementedException();
            public Task<(ResultadoOperacion Resultado, List<PagoHistorialDto>? Pagos)> ObtenerHistorialPagosAsync(int idGrupo, int idUsuarioSesion) => throw new NotImplementedException();
            public Task<ResultadoOperacion> AnularPagoAsync(int idGrupo, int idPago, string motivo, int idUsuarioSesion) => throw new NotImplementedException();
        }
    }
}
