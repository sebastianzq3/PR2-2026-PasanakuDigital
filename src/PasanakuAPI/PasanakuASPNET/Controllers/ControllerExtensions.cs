using Microsoft.AspNetCore.Mvc;
using PasanakuAPI.Models;
using System.Security.Claims;

namespace PasanakuAPI.Controllers
{
    public static class ControllerExtensions
    {
        /// <summary>ID del usuario autenticado, tomado del token JWT (nunca del cuerpo de la petición).</summary>
        public static int ObtenerIdUsuarioSesion(this ControllerBase controller)
        {
            string? valor = controller.User.FindFirstValue(ClaimTypes.NameIdentifier)
                            ?? controller.User.FindFirstValue("nameid")
                            ?? controller.User.FindFirstValue("sub");

            if (!int.TryParse(valor, out int id))
                throw new UnauthorizedAccessException("El token no contiene un identificador de usuario válido.");
            return id;
        }

        /// <summary>Traduce un <see cref="ResultadoOperacion"/> al código HTTP correspondiente.</summary>
        public static IActionResult ResultadoHttp(this ControllerBase controller, ResultadoOperacion resultado, object? cuerpoExito = null)
        {
            object cuerpoError = new { mensaje = resultado.Mensaje };
            return resultado.Tipo switch
            {
                TipoResultado.Exito => controller.Ok(cuerpoExito ?? new { mensaje = resultado.Mensaje }),
                TipoResultado.NoEncontrado => controller.NotFound(cuerpoError),
                TipoResultado.SinPermiso => controller.StatusCode(StatusCodes.Status403Forbidden, cuerpoError),
                TipoResultado.Conflicto => controller.Conflict(cuerpoError),
                _ => controller.BadRequest(cuerpoError)
            };
        }
    }
}
