namespace PuntoMarket.Ventas.Infrastructure.Outbox;

// Señal en memoria: hay un mensaje recién guardado que todavía no se leyó.
public sealed class AvisoDeOutbox
{
    private int pendiente;

    public void Marcar() => Interlocked.Exchange(ref pendiente, 1);

    public bool Tomar() => Interlocked.Exchange(ref pendiente, 0) == 1;
}
