using System.ComponentModel.DataAnnotations;

namespace PasanakuAPI.Models
{
    // ==========================================
    // Peticiones (entrada) — validadas con DataAnnotations
    // ==========================================
    public class LoginRequest
    {
        [Required(ErrorMessage = "El correo es obligatorio.")]
        [EmailAddress(ErrorMessage = "El correo no tiene un formato válido.")]
        public string Correo { get; set; } = string.Empty;

        [Required(ErrorMessage = "La contraseña es obligatoria.")]
        public string Password { get; set; } = string.Empty;
    }

    public class RegistrarUsuarioRequest
    {
        [Required(ErrorMessage = "El nombre es obligatorio.")]
        [StringLength(50, ErrorMessage = "El nombre admite hasta 50 caracteres.")]
        public string Nombre { get; set; } = string.Empty;

        [Required(ErrorMessage = "El apellido es obligatorio.")]
        [StringLength(50, ErrorMessage = "El apellido admite hasta 50 caracteres.")]
        public string Apellido { get; set; } = string.Empty;

        [Required(ErrorMessage = "El teléfono es obligatorio.")]
        [StringLength(20, ErrorMessage = "El teléfono admite hasta 20 caracteres.")]
        public string Telefono { get; set; } = string.Empty;

        [Required(ErrorMessage = "El correo es obligatorio.")]
        [EmailAddress(ErrorMessage = "El correo no tiene un formato válido.")]
        [StringLength(100, ErrorMessage = "El correo admite hasta 100 caracteres.")]
        public string Correo { get; set; } = string.Empty;

        [Required(ErrorMessage = "La contraseña es obligatoria.")]
        [StringLength(72, MinimumLength = 6, ErrorMessage = "La contraseña debe tener entre 6 y 72 caracteres.")]
        public string Password { get; set; } = string.Empty;
    }

    public class ActualizarPerfilRequest
    {
        [Required(ErrorMessage = "El nombre es obligatorio.")]
        [StringLength(50, ErrorMessage = "El nombre admite hasta 50 caracteres.")]
        public string Nombre { get; set; } = string.Empty;

        [Required(ErrorMessage = "El apellido es obligatorio.")]
        [StringLength(50, ErrorMessage = "El apellido admite hasta 50 caracteres.")]
        public string Apellido { get; set; } = string.Empty;

        [Required(ErrorMessage = "El teléfono es obligatorio.")]
        [StringLength(20, ErrorMessage = "El teléfono admite hasta 20 caracteres.")]
        public string Telefono { get; set; } = string.Empty;
    }

    public class CambiarPasswordRequest
    {
        [Required(ErrorMessage = "La contraseña actual es obligatoria.")]
        public string PasswordActual { get; set; } = string.Empty;

        [Required(ErrorMessage = "La nueva contraseña es obligatoria.")]
        [StringLength(72, MinimumLength = 6, ErrorMessage = "La nueva contraseña debe tener entre 6 y 72 caracteres.")]
        public string PasswordNueva { get; set; } = string.Empty;
    }

    public class CrearGrupoRequest
    {
        [Required(ErrorMessage = "El nombre del Pasanaku es obligatorio.")]
        [StringLength(100, ErrorMessage = "El nombre admite hasta 100 caracteres.")]
        public string Nombre { get; set; } = string.Empty;

        [Range(typeof(decimal), "0.01", "99999999", ParseLimitsInInvariantCulture = true, ConvertValueInInvariantCulture = true, ErrorMessage = "La cuota debe ser mayor a 0.")]
        public decimal MontoCuota { get; set; }

        [RegularExpression("^(Semanal|Quincenal|Mensual)$", ErrorMessage = "La frecuencia debe ser Semanal, Quincenal o Mensual.")]
        public string Frecuencia { get; set; } = "Semanal";

        public DateTime FechaInicio { get; set; }

        // Lista de IDs de usuarios en el orden exacto en que cobrarán (Turno 1, Turno 2, etc.)
        public List<int> IdsUsuariosOrdenados { get; set; } = new();
    }

    public class EditarGrupoRequest
    {
        [Required(ErrorMessage = "El nombre del Pasanaku es obligatorio.")]
        [StringLength(100, ErrorMessage = "El nombre admite hasta 100 caracteres.")]
        public string Nombre { get; set; } = string.Empty;

        [Range(typeof(decimal), "0.01", "99999999", ParseLimitsInInvariantCulture = true, ConvertValueInInvariantCulture = true, ErrorMessage = "La cuota debe ser mayor a 0.")]
        public decimal MontoCuota { get; set; }

        [RegularExpression("^(Semanal|Quincenal|Mensual)$", ErrorMessage = "La frecuencia debe ser Semanal, Quincenal o Mensual.")]
        public string Frecuencia { get; set; } = "Semanal";

        public DateTime FechaInicio { get; set; }
    }

    public class AnularPagoRequest
    {
        [Required(ErrorMessage = "Debes indicar el motivo de la anulación.")]
        [StringLength(250, MinimumLength = 5, ErrorMessage = "El motivo debe tener entre 5 y 250 caracteres.")]
        public string Motivo { get; set; } = string.Empty;
    }

    public class RegistrarPagoFormRequest
    {
        public int IdGrupo { get; set; }
        public int IdUsuario { get; set; }
        public IFormFile? Comprobante { get; set; }
    }

    // ==========================================
    // DTOs (salida)
    // ==========================================
    public class UsuarioSimpleDto
    {
        public int IdUsuario { get; set; }
        public string NombreCompleto { get; set; } = string.Empty;
        public string Telefono { get; set; } = string.Empty;
        public string Correo { get; set; } = string.Empty;
    }

    public class PerfilUsuarioDto
    {
        public int IdUsuario { get; set; }
        public string Nombre { get; set; } = string.Empty;
        public string Apellido { get; set; } = string.Empty;
        public string Telefono { get; set; } = string.Empty;
        public string Correo { get; set; } = string.Empty;
        public string FechaRegistro { get; set; } = string.Empty;
    }

    public class GrupoResumenDto
    {
        public int IdGrupo { get; set; }
        public string Nombre { get; set; } = string.Empty;
        public decimal MontoCuota { get; set; }
        public string Frecuencia { get; set; } = string.Empty;
        public string Estado { get; set; } = string.Empty;
    }

    public class DashboardGrupoDto
    {
        public int IdGrupo { get; set; }
        public string NombreGrupo { get; set; } = string.Empty;
        public decimal MontoCuota { get; set; }
        public decimal PozoTotal => MontoCuota * TotalMiembros;
        public decimal MontoRecaudadoCiclo { get; set; }
        public string Frecuencia { get; set; } = string.Empty;
        public string FechaInicio { get; set; } = string.Empty;
        public string FechaInicioIso { get; set; } = string.Empty;
        public int CicloActual { get; set; }
        public int TotalMiembros { get; set; }
        public string EstadoGrupo { get; set; } = string.Empty;
        public int? IdOrganizador { get; set; }
        public string? NombreOrganizador { get; set; }
        public bool EsOrganizador { get; set; }
        public int IdUsuarioSesion { get; set; }
        public bool TienePagosVigentes { get; set; }
        public MiembroEstadoDto? ReceptorActual { get; set; }
        public List<MiembroEstadoDto> Miembros { get; set; } = new();
    }

    public class MiembroEstadoDto
    {
        public int IdUsuario { get; set; }
        public string NombreCompleto { get; set; } = string.Empty;
        public string Telefono { get; set; } = string.Empty;
        public int TurnoCobro { get; set; }
        public string EstadoCobro { get; set; } = string.Empty;
        public bool PagoCicloActual { get; set; }
        public int? IdPagoCicloActual { get; set; }
        public string? FechaPagoCicloActual { get; set; }
        public string? ComprobanteUrl { get; set; }
    }

    public class PagoHistorialDto
    {
        public int IdPago { get; set; }
        public int IdUsuario { get; set; }
        public string NombreCompleto { get; set; } = string.Empty;
        public decimal Monto { get; set; }
        public string FechaPago { get; set; } = string.Empty;
        public int Ciclo { get; set; }
        public string? ComprobanteUrl { get; set; }
        public string? RegistradoPor { get; set; }
        public bool Anulado { get; set; }
        public string? FechaAnulacion { get; set; }
        public string? MotivoAnulacion { get; set; }
        public string? AnuladoPor { get; set; }
    }
}
