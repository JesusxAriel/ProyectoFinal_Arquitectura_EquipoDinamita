using Microsoft.Extensions.Http.Resilience;
using Polly;

namespace PuntoMarket.Reportes.Infrastructure.Ventas;

/// <summary>
/// Parámetros de resiliencia del HttpClient hacia Ventas (AddStandardResilienceHandler).
/// Orden en que actúan, de afuera hacia adentro: tiempo total → reintentos → circuit breaker → tiempo por intento.
/// </summary>
public static class ResilienciaVentas
{
    public static void Configurar(HttpStandardResilienceOptions o)
    {
        // --- Reintentos: ante un fallo pasajero (5xx, 408, 429, red caída) se vuelve a intentar sin molestar al usuario ---
        o.Retry.MaxRetryAttempts = 3;                           // Reintentos extra después del primer intento (4 intentos en total como máximo).
        o.Retry.Delay = TimeSpan.FromMilliseconds(500);         // Espera base antes del primer reintento.
        o.Retry.BackoffType = DelayBackoffType.Exponential;     // La espera se duplica en cada reintento: 0,5 s, 1 s, 2 s.
        o.Retry.UseJitter = true;                               // Variación aleatoria para que varios clientes no reintenten todos al mismo instante.

        // --- Tiempos máximos: nadie espera indefinidamente a un servicio colgado ---
        o.AttemptTimeout.Timeout = TimeSpan.FromSeconds(5);     // Máximo por cada intento individual; si pasa, ese intento se corta y cuenta como fallo.
        o.TotalRequestTimeout.Timeout = TimeSpan.FromSeconds(25); // Máximo de toda la operación con sus reintentos (4 × 5 s + esperas ≈ 23 s).

        // --- Circuit breaker: si Ventas está caído, se deja de golpearlo y se responde de inmediato ---
        o.CircuitBreaker.FailureRatio = 0.5;                    // El circuito se abre cuando falla el 50 % de las llamadas o más.
        o.CircuitBreaker.MinimumThroughput = 5;                 // ...pero solo si hubo al menos 5 llamadas en la ventana (evita abrirlo por una sola falla).
        o.CircuitBreaker.SamplingDuration = TimeSpan.FromSeconds(30); // Ventana de tiempo sobre la que se mide la tasa de fallos (debe ser ≥ 2 × tiempo por intento).
        o.CircuitBreaker.BreakDuration = TimeSpan.FromSeconds(15);    // Con el circuito abierto se rechaza todo durante 15 s; luego deja pasar una llamada de prueba.
    }
}
