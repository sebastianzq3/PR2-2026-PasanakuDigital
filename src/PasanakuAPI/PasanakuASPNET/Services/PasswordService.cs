using System.Security.Cryptography;
using System.Text;

namespace PasanakuAPI.Services
{
    /// <summary>
    /// Hash y verificación de contraseñas con BCrypt (sal aleatoria por usuario).
    /// Soporta la migración transparente de contraseñas antiguas en texto plano.
    /// </summary>
    public static class PasswordService
    {
        public const int FactorTrabajo = 11;

        public static string Hashear(string password) =>
            BCrypt.Net.BCrypt.HashPassword(password, FactorTrabajo);

        public static bool EsHashBcrypt(string? valorAlmacenado) =>
            !string.IsNullOrEmpty(valorAlmacenado)
            && valorAlmacenado.Length == 60
            && valorAlmacenado.StartsWith("$2", StringComparison.Ordinal);

        /// <summary>
        /// Verifica la contraseña. <paramref name="requiereRehash"/> es true cuando el valor
        /// almacenado era texto plano (datos v1) y debe reemplazarse por un hash BCrypt.
        /// </summary>
        public static bool Verificar(string password, string valorAlmacenado, out bool requiereRehash)
        {
            requiereRehash = false;
            if (string.IsNullOrEmpty(password) || string.IsNullOrEmpty(valorAlmacenado))
                return false;

            if (EsHashBcrypt(valorAlmacenado))
            {
                try
                {
                    return BCrypt.Net.BCrypt.Verify(password, valorAlmacenado);
                }
                catch (BCrypt.Net.SaltParseException)
                {
                    return false;
                }
            }

            // Compatibilidad v1: comparación en tiempo constante y rehash posterior
            bool coincide = CryptographicOperations.FixedTimeEquals(
                Encoding.UTF8.GetBytes(password),
                Encoding.UTF8.GetBytes(valorAlmacenado));
            requiereRehash = coincide;
            return coincide;
        }
    }
}
