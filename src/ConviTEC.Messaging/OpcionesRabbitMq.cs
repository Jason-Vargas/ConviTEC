using System;

namespace ConviTEC.Messaging;

/// <summary>
/// Conexión a RabbitMQ (sección <c>ConviTEC:RabbitMQ</c> de appsettings, sobrescribible por variables de entorno
/// <c>ConviTEC__RabbitMQ__Host</c> o argumentos <c>--ConviTEC:RabbitMQ:Host=...</c>).
/// Para correr sedes en otras computadoras basta con apuntar <see cref="Host"/> a la IP de la máquina del broker.
/// </summary>
public sealed class OpcionesRabbitMq
{
    public string Host { get; set; } = "localhost";

    public int Puerto { get; set; } = 5672;

    public string Usuario { get; set; } = "convitec";

    public string Clave { get; set; } = "convitec";

    public string VirtualHost { get; set; } = "/";

    /// <summary>Exchange DIRECT: cada sede recibe en su cola "sede.{codigo}" los mensajes con routing key = su código.</summary>
    public string ExchangeDirecto { get; set; } = "convitec.directo";

    /// <summary>Exchange FANOUT: actualizaciones de inventario y solicitudes de sincronización para todas.</summary>
    public string ExchangeDifusion { get; set; } = "convitec.broadcast";

    /// <summary>Segundos entre intentos de conexión cuando el broker no está disponible.</summary>
    public int SegundosEntreReintentos { get; set; } = 5;

    /// <summary>Lanza ArgumentException con un mensaje claro si algún valor es inválido.</summary>
    public void Validar()
    {
        if (string.IsNullOrWhiteSpace(Host))
        {
            throw new ArgumentException("RabbitMQ: el Host es obligatorio.");
        }
        if (Puerto <= 0 || Puerto > 65535)
        {
            throw new ArgumentException($"RabbitMQ: el puerto {Puerto} es inválido.");
        }
        if (string.IsNullOrWhiteSpace(Usuario))
        {
            throw new ArgumentException("RabbitMQ: el Usuario es obligatorio.");
        }
        if (string.IsNullOrWhiteSpace(ExchangeDirecto) || string.IsNullOrWhiteSpace(ExchangeDifusion))
        {
            throw new ArgumentException("RabbitMQ: los nombres de los exchanges son obligatorios.");
        }
        if (SegundosEntreReintentos <= 0)
        {
            throw new ArgumentException("RabbitMQ: SegundosEntreReintentos debe ser mayor que cero.");
        }
    }

    /// <summary>Cola de mensajes dirigidos a una sede.</summary>
    public static string ColaDirecta(string codigoSede) => $"sede.{codigoSede}";

    /// <summary>Cola donde una sede recibe las difusiones.</summary>
    public static string ColaDifusion(string codigoSede) => $"sede.{codigoSede}.difusion";
}
