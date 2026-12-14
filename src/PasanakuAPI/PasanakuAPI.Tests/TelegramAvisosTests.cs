using PasanakuAPI.Models;
using PasanakuAPI.Services;

namespace PasanakuAPI.Tests
{
    public class TelegramAvisosTests
    {
        [Theory]
        [InlineData("Semanal", 1, "2026-01-05")]
        [InlineData("Semanal", 3, "2026-01-19")]
        [InlineData("Quincenal", 2, "2026-01-19")]
        [InlineData("Mensual", 2, "2026-02-05")]
        [InlineData("Mensual", 13, "2027-01-05")]
        public void FechaVencimiento_SegunFrecuenciaYCiclo(string frecuencia, int ciclo, string esperada)
        {
            var vence = TelegramAvisos.FechaVencimiento(new DateTime(2026, 1, 5), frecuencia, ciclo);
            Assert.Equal(DateTime.Parse(esperada), vence);
        }

        [Fact]
        public void FechaVencimiento_FinDeMes_NoSeSaleDelMes()
        {
            var vence = TelegramAvisos.FechaVencimiento(new DateTime(2026, 1, 31), "Mensual", 2);
            Assert.Equal(new DateTime(2026, 2, 28), vence);
        }

        [Theory]
        [InlineData(5, TelegramAvisos.Inicio)]
        [InlineData(1, TelegramAvisos.Recordatorio)]
        [InlineData(0, TelegramAvisos.Vence)]
        [InlineData(-2, TelegramAvisos.Atrasado)]
        public void TipoAutomatico_SegunDiasAlVencimiento(int diasHastaVencer, string esperado)
        {
            var hoy = new DateTime(2026, 3, 10, 14, 30, 0);
            Assert.Equal(esperado, TelegramAvisos.TipoAutomatico(hoy, hoy.Date.AddDays(diasHastaVencer), 1));
        }

        [Fact]
        public void Mensaje_EscapaHtmlDelNombreDelGrupo()
        {
            var p = new PendientePagoTelegram
            {
                NombreGrupo = "<script>Amigos</script>",
                MontoCuota = 150m,
                Frecuencia = "Semanal",
                FechaInicio = new DateTime(2026, 3, 1),
                CicloActual = 2,
                TotalMiembros = 4,
                NombreReceptor = "Ana & Luis"
            };

            string texto = TelegramAvisos.Mensaje(p, TelegramAvisos.Inicio, new DateTime(2026, 3, 2));

            Assert.DoesNotContain("<script>", texto);
            Assert.Contains("&lt;script&gt;", texto);
            Assert.Contains("Ana &amp; Luis", texto);
            Assert.Contains("turno 2 de 4", texto);
        }

        [Fact]
        public void ListaPendientes_SinPendientes_IndicaAlDia()
        {
            Assert.Contains("al día", TelegramAvisos.ListaPendientes(new List<PendientePagoTelegram>(), DateTime.Today));
        }
    }
}
