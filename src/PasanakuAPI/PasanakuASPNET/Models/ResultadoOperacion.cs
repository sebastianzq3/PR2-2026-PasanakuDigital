namespace PasanakuAPI.Models
{
    public enum TipoResultado
    {
        Exito,
        Invalido,      // 400 — datos o regla de negocio no cumplida
        NoEncontrado,  // 404
        SinPermiso,    // 403 — el usuario autenticado no puede hacer esta acción
        Conflicto      // 409 — duplicado o estado cambiado por otra operación
    }

    /// <summary>
    /// Resultado de una operación del repositorio. Permite al controlador
    /// devolver el código HTTP correcto sin lanzar excepciones.
    /// </summary>
    public record ResultadoOperacion(TipoResultado Tipo, string Mensaje, int? IdGenerado = null)
    {
        public bool Exito => Tipo == TipoResultado.Exito;

        public static ResultadoOperacion Ok(string mensaje, int? id = null) => new(TipoResultado.Exito, mensaje, id);
        public static ResultadoOperacion Invalido(string mensaje) => new(TipoResultado.Invalido, mensaje);
        public static ResultadoOperacion NoEncontrado(string mensaje) => new(TipoResultado.NoEncontrado, mensaje);
        public static ResultadoOperacion SinPermiso(string mensaje) => new(TipoResultado.SinPermiso, mensaje);
        public static ResultadoOperacion Conflicto(string mensaje) => new(TipoResultado.Conflicto, mensaje);
    }
}
