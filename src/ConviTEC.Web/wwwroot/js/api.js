// =============================================================================
// Acceso a la API de la sede. Todas las respuestas de error de la API tienen la forma
// { estado, error, detalles[] } (ver ManejadorErroresApi en el backend).
// =============================================================================

/** Error devuelto por la API (o por la red) con un mensaje listo para mostrar. */
export class ErrorApi extends Error {
  constructor(estado, mensaje, detalles = [], cuerpo = null) {
    super(mensaje);
    this.estado = estado;
    this.detalles = detalles;
    this.cuerpo = cuerpo;
  }
}

/**
 * Hace la solicitud y devuelve { ok, estado, datos } sin lanzar por códigos HTTP de error
 * (útil cuando el cuerpo de un 400/422 trae información, como en POST /api/pedidos).
 * Solo lanza ErrorApi si no hay conexión con el servidor.
 */
export async function solicitar(metodo, ruta, cuerpo) {
  const opciones = { method: metodo, headers: { Accept: "application/json" } };
  if (cuerpo !== undefined) {
    opciones.headers["Content-Type"] = "application/json";
    opciones.body = JSON.stringify(cuerpo);
  }

  let respuesta;
  try {
    respuesta = await fetch(ruta, opciones);
  } catch {
    throw new ErrorApi(0, "No hay conexión con el servidor de esta sede. ¿Sigue en ejecución?");
  }

  const texto = await respuesta.text();
  let datos = null;
  if (texto) {
    try {
      datos = JSON.parse(texto);
    } catch {
      datos = null; // Respuesta que no es JSON (p. ej. un proxy): se informa con el código HTTP.
    }
  }
  return { ok: respuesta.ok, estado: respuesta.status, datos };
}

function comoError(resultado) {
  const d = resultado.datos;
  return new ErrorApi(resultado.estado, d?.error ?? `Error HTTP ${resultado.estado}`, d?.detalles ?? [], d);
}

/** GET que devuelve los datos o lanza ErrorApi. */
export async function obtener(ruta) {
  const resultado = await solicitar("GET", ruta);
  if (!resultado.ok) throw comoError(resultado);
  return resultado.datos;
}

/** POST que devuelve los datos o lanza ErrorApi. */
export async function enviar(ruta, cuerpo) {
  const resultado = await solicitar("POST", ruta, cuerpo);
  if (!resultado.ok) throw comoError(resultado);
  return resultado.datos;
}
