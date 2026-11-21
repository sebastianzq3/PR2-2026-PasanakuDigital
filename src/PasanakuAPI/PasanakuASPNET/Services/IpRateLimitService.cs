using System.Collections.Concurrent;

namespace PasanakuAPI.Services
{
    public class IpAttemptInfo
    {
        public int IntentosFallidos { get; set; }
        public DateTime? BloqueadoHastaUtc { get; set; }
    }

    public class IpRateLimitService
    {
        private readonly ConcurrentDictionary<string, IpAttemptInfo> _registroIps = new();
        private const int MaxIntentosFallidos = 5;
        private static readonly TimeSpan DuracionBloqueo = TimeSpan.FromMinutes(5);

        public (bool EstaBloqueada, int SegundosRestantes) VerificarBloqueo(string ip)
        {
            if (!_registroIps.TryGetValue(ip, out var info))
                return (false, 0);

            lock (info)
            {
                if (info.BloqueadoHastaUtc.HasValue)
                {
                    var restante = info.BloqueadoHastaUtc.Value - DateTime.UtcNow;
                    if (restante > TimeSpan.Zero)
                    {
                        return (true, (int)Math.Ceiling(restante.TotalSeconds));
                    }

                    // El bloqueo ya expiró: reiniciamos el estado de la IP
                    info.IntentosFallidos = 0;
                    info.BloqueadoHastaUtc = null;
                }
            }

            return (false, 0);
        }

        public (bool QuedoBloqueada, int IntentosRestantes, int SegundosBloqueo) RegistrarIntentoFallido(string ip)
        {
            var info = _registroIps.GetOrAdd(ip, _ => new IpAttemptInfo());

            lock (info)
            {
                info.IntentosFallidos++;

                if (info.IntentosFallidos >= MaxIntentosFallidos)
                {
                    info.BloqueadoHastaUtc = DateTime.UtcNow.Add(DuracionBloqueo);
                    return (true, 0, (int)DuracionBloqueo.TotalSeconds);
                }

                return (false, MaxIntentosFallidos - info.IntentosFallidos, 0);
            }
        }

        public void ReiniciarIntentos(string ip)
        {
            _registroIps.TryRemove(ip, out _);
        }
    }
}