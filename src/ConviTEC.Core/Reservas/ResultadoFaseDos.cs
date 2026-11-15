namespace ConviTEC.Core.Reservas;

/// <summary>
/// Resultado de enviar ConfirmarReserva o LiberarReserva a varias sedes. Estos mensajes son de una sola vía:
/// van a colas DURABLES, así que una sede apagada los procesa al volver. Solo fallan si no se pudieron publicar
/// (broker caído); en ese caso las sedes quedan en <see cref="ObtenerSedesConError"/> para reintentar.
/// </summary>
public sealed class ResultadoFaseDos
{
    private readonly string[] _notificadas;
    private readonly string[] _conError;

    internal ResultadoFaseDos(string[] notificadas, string[] conError)
    {
        _notificadas = notificadas;
        _conError = conError;
    }

    /// <summary>true si se notificó a todas las sedes.</summary>
    public bool Completo => _conError.Length == 0;

    public string[] ObtenerSedesNotificadas() => Copiar(_notificadas);

    public string[] ObtenerSedesConError() => Copiar(_conError);

    private static string[] Copiar(string[] origen)
    {
        var copia = new string[origen.Length];
        for (int i = 0; i < origen.Length; i++)
        {
            copia[i] = origen[i];
        }
        return copia;
    }
}
