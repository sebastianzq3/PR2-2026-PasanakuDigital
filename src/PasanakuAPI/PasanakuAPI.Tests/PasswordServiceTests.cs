using PasanakuAPI.Services;

namespace PasanakuAPI.Tests
{
    public class PasswordServiceTests
    {
        [Fact]
        public void Hashear_GeneraHashBcryptDistintoAlTextoPlano()
        {
            string hash = PasswordService.Hashear("123456");

            Assert.NotEqual("123456", hash);
            Assert.True(PasswordService.EsHashBcrypt(hash));
        }

        [Fact]
        public void Hashear_MismaContrasena_GeneraHashesDistintos_PorLaSal()
        {
            Assert.NotEqual(PasswordService.Hashear("123456"), PasswordService.Hashear("123456"));
        }

        [Fact]
        public void Verificar_ContrasenaCorrecta_DevuelveTrueSinRehash()
        {
            string hash = PasswordService.Hashear("clave-segura");

            bool ok = PasswordService.Verificar("clave-segura", hash, out bool requiereRehash);

            Assert.True(ok);
            Assert.False(requiereRehash);
        }

        [Fact]
        public void Verificar_ContrasenaIncorrecta_DevuelveFalse()
        {
            string hash = PasswordService.Hashear("clave-segura");

            Assert.False(PasswordService.Verificar("otra-clave", hash, out _));
        }

        [Fact]
        public void Verificar_TextoPlanoV1Correcto_PideRehash()
        {
            bool ok = PasswordService.Verificar("123456", "123456", out bool requiereRehash);

            Assert.True(ok);
            Assert.True(requiereRehash);
        }

        [Fact]
        public void Verificar_TextoPlanoV1Incorrecto_DevuelveFalseSinRehash()
        {
            bool ok = PasswordService.Verificar("654321", "123456", out bool requiereRehash);

            Assert.False(ok);
            Assert.False(requiereRehash);
        }

        [Theory]
        [InlineData("")]
        [InlineData("123456")]
        [InlineData("$2a$11$corto")]
        public void EsHashBcrypt_ValoresQueNoSonHash_DevuelveFalse(string valor)
        {
            Assert.False(PasswordService.EsHashBcrypt(valor));
        }
    }
}
