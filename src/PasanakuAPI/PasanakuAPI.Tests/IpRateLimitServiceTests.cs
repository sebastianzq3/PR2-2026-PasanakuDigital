using PasanakuAPI.Services;

namespace PasanakuAPI.Tests
{
    public class IpRateLimitServiceTests
    {
        private const string Ip = "10.0.0.7";

        [Fact]
        public void IpNueva_NoEstaBloqueada()
        {
            var servicio = new IpRateLimitService();

            var (bloqueada, segundos) = servicio.VerificarBloqueo(Ip);

            Assert.False(bloqueada);
            Assert.Equal(0, segundos);
        }

        [Fact]
        public void CuatroIntentosFallidos_NoBloquean_YDescuentanIntentos()
        {
            var servicio = new IpRateLimitService();

            for (int i = 1; i <= 4; i++)
            {
                var (bloqueada, restantes, _) = servicio.RegistrarIntentoFallido(Ip);
                Assert.False(bloqueada);
                Assert.Equal(5 - i, restantes);
            }

            Assert.False(servicio.VerificarBloqueo(Ip).EstaBloqueada);
        }

        [Fact]
        public void QuintoIntentoFallido_BloqueaLaIpCincoMinutos()
        {
            var servicio = new IpRateLimitService();
            for (int i = 0; i < 4; i++) servicio.RegistrarIntentoFallido(Ip);

            var (bloqueada, _, segundosBloqueo) = servicio.RegistrarIntentoFallido(Ip);

            Assert.True(bloqueada);
            Assert.Equal(300, segundosBloqueo);
            var (estaBloqueada, segundosRestantes) = servicio.VerificarBloqueo(Ip);
            Assert.True(estaBloqueada);
            Assert.InRange(segundosRestantes, 1, 300);
        }

        [Fact]
        public void LoginExitoso_ReiniciaLosIntentos()
        {
            var servicio = new IpRateLimitService();
            for (int i = 0; i < 4; i++) servicio.RegistrarIntentoFallido(Ip);

            servicio.ReiniciarIntentos(Ip);

            var (_, restantes, _) = servicio.RegistrarIntentoFallido(Ip);
            Assert.Equal(4, restantes);
        }

        [Fact]
        public void BloqueoDeUnaIp_NoAfectaAOtra()
        {
            var servicio = new IpRateLimitService();
            for (int i = 0; i < 5; i++) servicio.RegistrarIntentoFallido(Ip);

            Assert.False(servicio.VerificarBloqueo("10.0.0.8").EstaBloqueada);
        }
    }
}
