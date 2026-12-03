// =============================================================================
// Frontend de una sede de ConviTEC (JavaScript sin frameworks).
// Cada pestaña carga sus datos de la API de ESTA sede; la información de las demás sedes llega al backend por
// RabbitMQ y aquí solo se muestra (catálogo global con refresco periódico).
// =============================================================================
import { obtener, enviar, solicitar, ErrorApi } from "./api.js";
import { VistaGrafo } from "./grafo.js";

// ----------------------------------------------------------------------------- utilidades
const $ = selector => document.querySelector(selector);
const $$ = selector => Array.from(document.querySelectorAll(selector));

const formatoColones = new Intl.NumberFormat("es-CR", { style: "currency", currency: "CRC", maximumFractionDigits: 2 });
const colones = valor => formatoColones.format(valor ?? 0);
const entero = valor => new Intl.NumberFormat("es-CR").format(valor ?? 0);
const fechaHora = texto => (texto ? new Date(texto).toLocaleString("es-CR", { dateStyle: "short", timeStyle: "short" }) : "—");
const minutos = valor => `${entero(valor)} min`;

/** Escapa texto para insertarlo en HTML (todo dato que viene de la API pasa por aquí). */
function esc(valor) {
  return String(valor ?? "").replace(/[&<>"']/g, c => ({ "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;", "'": "&#39;" })[c]);
}

const NOMBRES_ESTADO = {
  Reservando: "Reservando",
  PendienteEntrega: "Pendiente de entrega",
  Entregado: "Entregado",
  Cancelado: "Cancelado",
};
const insigniaEstado = e => `<span class="insignia ${esc(e)}">${esc(NOMBRES_ESTADO[e] ?? e)}</span>`;

/** Muestra un mensaje (ok | error | advertencia | info) con lista opcional de detalles. */
function mostrarMensaje(elemento, tipo, texto, detalles = []) {
  elemento.className = `mensaje ${tipo}`;
  const lista = detalles.length ? `<ul>${detalles.map(d => `<li>${esc(d)}</li>`).join("")}</ul>` : "";
  elemento.innerHTML = `${esc(texto)}${lista}`;
  elemento.hidden = false;
}

const mensajeDeError = error => (error instanceof ErrorApi ? error.message : `Error inesperado: ${error.message}`);
const filaVacia = (columnas, texto) => `<tr><td class="vacio" colspan="${columnas}">${esc(texto)}</td></tr>`;

/** Deshabilita un botón mientras dura la operación (evita dobles envíos). */
async function conBoton(boton, operacion) {
  if (boton) boton.disabled = true;
  try {
    return await operacion();
  } finally {
    if (boton) boton.disabled = false;
  }
}

function leerSesion(clave, porDefecto) {
  try {
    const texto = sessionStorage.getItem(clave);
    return texto ? JSON.parse(texto) : porDefecto;
  } catch {
    return porDefecto;
  }
}
function guardarSesion(clave, valor) {
  try { sessionStorage.setItem(clave, JSON.stringify(valor)); } catch { /* almacenamiento no disponible */ }
}

// ----------------------------------------------------------------------------- estado
const estado = {
  sede: null,          // InfoSedeDto
  grafo: null,         // GrafoDto
  catalogo: null,      // CatalogoGlobalDto (último recibido)
  valoresCatalogo: {}, // "PRODUCTO|SEDE" -> disponible (para resaltar cambios)
  pestana: null,
  vistaPedidos: "pendientes",
  alcanceEstadisticas: "local",   // "local" (esta sede) o "global" (toda la cadena)
};
const vistaGrafo = new VistaGrafo($("#svg-grafo"));

// Recorrido paso a paso: el servidor no guarda en qué punto va; lo recuerda el navegador.
const recorridoInicial = () => ({ ubicacion: null, acumulado: 0, recorridos: [], paradas: [], bitacora: [], planificado: [], salida: null });
let recorrido = leerSesion("convitec.recorrido", recorridoInicial());
const guardarRecorrido = () => guardarSesion("convitec.recorrido", recorrido);

// ----------------------------------------------------------------------------- encabezado
async function cargarSede() {
  try {
    const sede = await obtener("/api/sede");
    estado.sede = sede;
    $("#nombre-sede").textContent = `${sede.nombre} (${sede.codigo})`;
    const coordenadas = sede.latitud != null && sede.longitud != null
      ? ` (${sede.latitud.toFixed(4)}, ${sede.longitud.toFixed(4)})` : "";
    $("#detalle-sede").textContent = `· ${sede.ubicacion ?? `nodo ${sede.nodo}`}${coordenadas}`;
    $("#detalle-sede").title = `Nodo del grafo: ${sede.nodo}`;
    document.title = `ConviTEC · ${sede.nombre}`;

    const rabbit = $("#estado-rabbit");
    rabbit.className = `pastilla ${sede.rabbitMqConectado ? "ok" : "mal"}`;
    rabbit.textContent = sede.rabbitMqConectado ? "RabbitMQ conectado" : "Sin conexión con RabbitMQ";
    rabbit.title = `Broker: ${sede.servidorRabbitMq}`;
    if (sede.otraInstanciaConectada) {
      rabbit.className = "pastilla mal";
      rabbit.textContent = "Otra instancia de esta sede está conectada";
      rabbit.title = "Dos procesos usan el mismo código de sede: RabbitMQ reparte los mensajes entre ambos y esta sede no los recibe todos. Cierre la otra instancia.";
    }

    const otras = sede.sedes.filter(s => !s.esLocal);
    const conDatos = otras.filter(s => s.tieneDatos).length;
    $("#estado-sedes").textContent = `${conDatos} de ${otras.length} sedes sincronizadas`;

    const avisos = $("#advertencias-carga");
    if (sede.advertenciasCarga.length) {
      avisos.innerHTML = `<strong>Advertencias al cargar los datos de la sede:</strong><ul>${sede.advertenciasCarga.map(a => `<li>${esc(a)}</li>`).join("")}</ul>`;
      avisos.hidden = false;
    } else {
      avisos.hidden = true;
    }
  } catch (error) {
    $("#nombre-sede").textContent = "sin conexión con el backend";
    const rabbit = $("#estado-rabbit");
    rabbit.className = "pastilla mal";
    rabbit.textContent = "Servidor no disponible";
    console.error(error);
  }
}

async function asegurarGrafo() {
  if (!estado.grafo) {
    estado.grafo = await obtener("/api/grafo");
    vistaGrafo.cargar(estado.grafo);
  }
  return estado.grafo;
}

async function cargarCatalogoDatos() {
  estado.catalogo = await obtener("/api/catalogo/global");
  return estado.catalogo;
}

function buscarEnCatalogo(codigo) {
  const buscado = (codigo ?? "").trim().toUpperCase();
  return estado.catalogo?.productos.find(p => p.codigo === buscado) ?? null;
}

// ----------------------------------------------------------------------------- pestañas
const cargadores = {
  inventario: cargarInventario,
  catalogo: cargarCatalogo,
  "nuevo-pedido": prepararNuevoPedido,
  pedidos: cargarPedidos,
  entregas: cargarEntregas,
  estadisticas: cargarEstadisticas,
};

function activarPestana(nombre) {
  if (!cargadores[nombre]) nombre = "inventario";
  estado.pestana = nombre;
  $$(".pestanas button").forEach(b => b.setAttribute("aria-selected", String(b.dataset.pestana === nombre)));
  $$("main > section").forEach(s => { s.hidden = s.id !== nombre; });
  if (location.hash !== `#${nombre}`) history.replaceState(null, "", `#${nombre}`);
  cargadores[nombre]();
}

// ----------------------------------------------------------------------------- inventario local
async function cargarInventario() {
  const cuerpo = $("#tabla-inventario");
  try {
    const [items] = await Promise.all([obtener("/api/inventario/local"), cargarCatalogoDatos().catch(() => null)]);
    cuerpo.innerHTML = items.length
      ? items.map(i => `<tr>
          <td>${esc(i.codigo)}</td><td>${esc(i.nombre)}</td><td>${esc(i.categoria)}</td>
          <td class="num">${colones(i.precio)}</td><td class="num">${entero(i.cantidad)}</td>
          <td class="num">${entero(i.reservada)}</td>
          <td class="num ${i.disponible === 0 ? "agotado" : ""}">${entero(i.disponible)}</td></tr>`).join("")
      : filaVacia(7, "Esta sede no tiene productos en inventario.");
    actualizarListaProductos();
  } catch (error) {
    cuerpo.innerHTML = filaVacia(7, mensajeDeError(error));
  }
}

function actualizarListaProductos() {
  const productos = estado.catalogo?.productos ?? [];
  $("#lista-productos").innerHTML = productos.map(p => `<option value="${esc(p.codigo)}">${esc(p.nombre)}</option>`).join("");
  actualizarPistaProducto();
}

/** Si el código no existe en ninguna sede, se piden los datos del producto nuevo. */
function actualizarPistaProducto() {
  const formulario = $("#form-agregar");
  const codigo = formulario.codigoProducto.value.trim();
  const producto = buscarEnCatalogo(codigo);
  const pista = $("#pista-producto");
  const camposNuevo = $("#campos-producto-nuevo");
  if (!codigo) {
    pista.textContent = "";
    camposNuevo.hidden = true;
  } else if (producto) {
    const local = producto.porSede.find(s => s.esLocal);
    pista.textContent = `${producto.nombre} · ${colones(producto.precio)}` +
      (local && local.disponible > 0 ? ` · disponible aquí: ${entero(local.disponible)}` : " · se registrará en esta sede");
    camposNuevo.hidden = true;
  } else {
    pista.textContent = "Código nuevo: complete los datos para registrarlo.";
    camposNuevo.hidden = false;
  }
}

async function agregarUnidades(evento) {
  evento.preventDefault();
  const formulario = evento.target;
  const mensaje = $("#mensaje-agregar");
  const cuerpo = {
    codigoProducto: formulario.codigoProducto.value.trim(),
    unidades: formulario.unidades.value === "" ? null : Number(formulario.unidades.value),
  };
  if (!$("#campos-producto-nuevo").hidden) {
    cuerpo.nombre = formulario.nombre.value.trim() || null;
    cuerpo.categoria = formulario.categoria.value.trim() || null;
    cuerpo.descripcion = formulario.descripcion.value.trim() || null;
    cuerpo.precio = formulario.precio.value === "" ? null : Number(formulario.precio.value);
  }

  await conBoton(formulario.querySelector("button[type=submit]"), async () => {
    try {
      const resultado = await enviar("/api/inventario/agregar", cuerpo);
      mostrarMensaje(mensaje, "ok", resultado.mensaje);
      formulario.reset();
      formulario.unidades.value = 1;
      await cargarInventario();
    } catch (error) {
      mostrarMensaje(mensaje, "error", mensajeDeError(error), error.detalles ?? []);
    }
  });
}

// ----------------------------------------------------------------------------- catálogo global
async function cargarCatalogo() {
  const cuerpo = $("#tabla-catalogo");
  try {
    const catalogo = await cargarCatalogoDatos();
    const sedes = catalogo.sedes;
    const local = estado.sede?.codigo;

    $("#cabecera-catalogo").innerHTML = `<tr><th>Código</th><th>Producto</th><th>Categoría</th><th class="num">Precio</th>
      ${sedes.map(s => `<th class="num ${s.codigo === local ? "local" : ""}" title="${esc(s.nombre)}">${esc(s.nombre)}</th>`).join("")}
      <th class="num">Total</th></tr>`;

    const anteriores = estado.valoresCatalogo;
    const nuevos = {};
    cuerpo.innerHTML = catalogo.productos.length
      ? catalogo.productos.map(p => `<tr>
          <td>${esc(p.codigo)}</td><td>${esc(p.nombre)}</td><td>${esc(p.categoria)}</td><td class="num">${colones(p.precio)}</td>
          ${p.porSede.map(d => {
            const clave = `${p.codigo}|${d.codigoSede}`;
            nuevos[clave] = d.tieneDatos ? d.disponible : null;
            const cambio = clave in anteriores && anteriores[clave] !== nuevos[clave];
            const clases = ["num", d.esLocal ? "local" : "", !d.tieneDatos ? "sin-datos" : d.disponible === 0 ? "agotado" : "", cambio ? "cambio" : ""];
            const titulo = d.esLocal ? "Dato exacto de esta sede"
              : d.tieneDatos ? `Último reporte de ${d.nombreSede}: ${fechaHora(d.actualizado)}` : `Sin datos de ${d.nombreSede} todavía`;
            return `<td class="${clases.join(" ")}" title="${esc(titulo)}">${d.tieneDatos ? entero(d.disponible) : "—"}</td>`;
          }).join("")}
          <td class="num"><strong>${entero(p.totalDisponible)}</strong></td></tr>`).join("")
      : filaVacia(sedes.length + 5, "No hay productos en el catálogo.");
    estado.valoresCatalogo = nuevos;

    $("#hora-catalogo").textContent = `Actualizado ${new Date(catalogo.generado).toLocaleTimeString("es-CR")}`;
    const estadosSede = estado.sede?.sedes ?? [];
    $("#estado-sedes-catalogo").innerHTML = estadosSede.map(s => {
      const texto = s.esLocal ? `${s.nombre}: esta sede`
        : s.tieneDatos ? `${s.nombre}: sincronizada ${new Date(s.actualizado).toLocaleTimeString("es-CR")}` : `${s.nombre}: sin datos`;
      return `<span class="chip ${s.esLocal || s.tieneDatos ? "ok" : "sin"}">${esc(texto)}</span>`;
    }).join("");
  } catch (error) {
    cuerpo.innerHTML = filaVacia(8, mensajeDeError(error));
  }
}

// ----------------------------------------------------------------------------- nuevo pedido
async function prepararNuevoPedido() {
  try {
    const [grafo] = await Promise.all([asegurarGrafo(), cargarCatalogoDatos()]);
    const select = $("#select-destino");
    const anterior = select.value;
    select.innerHTML = `<option value="">Seleccione el destino…</option>` + grafo.nodos.map(n => {
      const notas = [];
      if (n.esSedeLocal) notas.push("esta sede");
      else if (n.esSede) notas.push(`sede ${n.codigoSede}`);
      if (!n.alcanzable) notas.push("inalcanzable");
      return `<option value="${esc(n.nombre)}">${esc(n.nombre)}${notas.length ? ` (${esc(notas.join(", "))})` : ""}</option>`;
    }).join("");
    select.value = anterior;

    const lineas = $("#lineas-pedido");
    if (!lineas.children.length) {
      agregarLineaPedido();
    } else {
      // Refrescar las opciones (disponibilidad) conservando lo elegido.
      lineas.querySelectorAll(".linea-pedido").forEach(fila => {
        const elegido = fila.querySelector("select").value;
        fila.querySelector("select").innerHTML = opcionesProductos();
        fila.querySelector("select").value = elegido;
      });
      recalcularTotal();
    }
  } catch (error) {
    mostrarResultadoPedido("error", mensajeDeError(error));
  }
}

function opcionesProductos() {
  const productos = estado.catalogo?.productos ?? [];
  return `<option value="">Seleccione un producto…</option>` + productos.map(p =>
    `<option value="${esc(p.codigo)}">${esc(p.codigo)} · ${esc(p.nombre)} — ${colones(p.precio)} (disp. total ${entero(p.totalDisponible)})</option>`).join("");
}

function agregarLineaPedido() {
  const fila = document.createElement("div");
  fila.className = "linea-pedido";
  fila.innerHTML = `
    <select aria-label="Producto">${opcionesProductos()}</select>
    <input type="number" min="1" step="1" value="1" aria-label="Cantidad">
    <span class="num subtotal">₡0</span>
    <button type="button" class="icono" title="Quitar línea" aria-label="Quitar línea">✕</button>`;
  fila.querySelector("select").addEventListener("change", recalcularTotal);
  fila.querySelector("input").addEventListener("input", recalcularTotal);
  fila.querySelector("button").addEventListener("click", () => { fila.remove(); recalcularTotal(); });
  $("#lineas-pedido").appendChild(fila);
  recalcularTotal();
}

function recalcularTotal() {
  let total = 0;
  $$("#lineas-pedido .linea-pedido").forEach(fila => {
    const producto = buscarEnCatalogo(fila.querySelector("select").value);
    const cantidad = Number(fila.querySelector("input").value) || 0;
    const subtotal = producto ? producto.precio * Math.max(cantidad, 0) : 0;
    total += subtotal;
    fila.querySelector(".subtotal").textContent = colones(subtotal);
  });
  $("#total-pedido").textContent = colones(total);
}

function mostrarResultadoPedido(tipo, titulo, cuerpoHtml = "") {
  const caja = $("#resultado-pedido");
  caja.className = `resultado ${tipo}`;
  caja.innerHTML = `<h3>${esc(titulo)}</h3>${cuerpoHtml}`;
  caja.hidden = false;
}

function tablaLineasPedido(pedido) {
  return `<div class="tabla-contenedor"><table>
    <thead><tr><th>Producto</th><th class="num">Cantidad</th><th>Sede que aporta</th><th class="num">Subtotal</th></tr></thead>
    <tbody>${pedido.lineas.map(l => `<tr><td>${esc(l.codigoProducto)} · ${esc(l.nombreProducto)}</td>
      <td class="num">${entero(l.cantidad)}</td><td>${esc(l.sedeOrigen)}</td><td class="num">${colones(l.subtotal)}</td></tr>`).join("")}
    </tbody></table></div>`;
}

async function registrarPedido(evento) {
  evento.preventDefault();
  const lineas = $$("#lineas-pedido .linea-pedido").map(fila => ({
    codigoProducto: fila.querySelector("select").value || null,
    cantidad: fila.querySelector("input").value === "" ? null : Number(fila.querySelector("input").value),
  }));
  const cuerpo = { destino: $("#select-destino").value, lineas };

  await conBoton($("#boton-pedido"), async () => {
    try {
      const { estado: codigo, datos } = await solicitar("POST", "/api/pedidos", cuerpo);
      if (!datos || datos.aceptado === undefined) {
        // Error genérico de la API (ErrorDto), p. ej. 500 o 503.
        mostrarResultadoPedido("error", datos?.error ?? `Error HTTP ${codigo}`, (datos?.detalles ?? []).map(d => `<p>${esc(d)}</p>`).join(""));
        return;
      }
      const avisos = datos.advertencias.length ? `<ul>${datos.advertencias.map(a => `<li>${esc(a)}</li>`).join("")}</ul>` : "";
      if (datos.aceptado) {
        mostrarResultadoPedido("ok", `Pedido ${datos.pedido.id} aceptado`,
          `<p>${esc(datos.mensaje)}</p>${avisos}${tablaLineasPedido(datos.pedido)}`);
        $("#lineas-pedido").innerHTML = "";
        await prepararNuevoPedido();
      } else if (datos.pedido) {
        mostrarResultadoPedido("error", `Pedido ${datos.pedido.id} rechazado`,
          `<p>${esc(datos.pedido.motivoRechazo ?? datos.mensaje)}</p><p class="tenue pequeno">El pedido queda registrado como Cancelado en el historial.</p>`);
      } else {
        mostrarResultadoPedido("advertencia", "Revise los datos del pedido",
          `<ul>${datos.errores.map(e => `<li>${esc(e)}</li>`).join("")}</ul>`);
      }
    } catch (error) {
      mostrarResultadoPedido("error", mensajeDeError(error));
    }
  });
}

// ----------------------------------------------------------------------------- pedidos
function resumenLineas(pedido) {
  if (!pedido.lineas.length) return `<span class="tenue">—</span>`;
  return `<ul class="detalle-lineas">${pedido.lineas.map(l =>
    `<li>${entero(l.cantidad)} × ${esc(l.nombreProducto)} <span class="tenue">(${esc(l.sedeOrigen)})</span></li>`).join("")}</ul>`;
}

function informacionPedido(pedido) {
  if (pedido.estado === "Cancelado") return esc(pedido.motivoRechazo ?? "");
  if (pedido.estado === "Entregado") {
    return `Entregado ${esc(fechaHora(pedido.fechaEntrega))} · tramo ${minutos(pedido.tiempoTrasladoMinutos)}`;
  }
  return `<span class="tenue">—</span>`;
}

async function cargarPedidos() {
  const cuerpo = $("#tabla-pedidos");
  const historial = estado.vistaPedidos === "historial";
  $$(".filtro-historial").forEach(e => { e.hidden = !historial; });
  $$("[data-vista-pedidos]").forEach(b => b.classList.toggle("activo", b.dataset.vistaPedidos === estado.vistaPedidos));

  try {
    let ruta = "/api/pedidos/pendientes";
    if (historial) {
      const parametros = new URLSearchParams({ orden: $("#orden-pedidos").value });
      if ($("#filtro-estado").value) parametros.set("estado", $("#filtro-estado").value);
      ruta = `/api/pedidos?${parametros}`;
    }
    const pedidos = await obtener(ruta);
    let monto = 0;
    pedidos.forEach(p => { monto += p.monto; });
    $("#resumen-pedidos").textContent = historial
      ? `${pedidos.length} pedido(s) en el historial.`
      : `${pedidos.length} pedido(s) pendientes de entrega (los más antiguos primero) · ${colones(monto)}.`;

    cuerpo.innerHTML = pedidos.length
      ? pedidos.map(p => `<tr>
          <td><strong>${esc(p.id)}</strong></td><td>${esc(fechaHora(p.fechaCreacion))}</td><td>${esc(p.destino)}</td>
          <td>${insigniaEstado(p.estado)}</td><td class="num">${colones(p.monto)}</td>
          <td>${esc(p.sedesParticipantes.join(", ") || "—")}</td><td>${resumenLineas(p)}</td><td>${informacionPedido(p)}</td></tr>`).join("")
      : filaVacia(8, historial ? "No hay pedidos con ese filtro." : "No hay pedidos pendientes de entrega.");
  } catch (error) {
    cuerpo.innerHTML = filaVacia(8, mensajeDeError(error));
  }
}

// ----------------------------------------------------------------------------- entregas
/** "2026-12-03T11:00:00" → "2026-12-03T11:00" (formato que acepta la API en ?salida= y en el cuerpo). */
const textoSalida = iso => String(iso).slice(0, 16);
const etiquetaSalida = iso => new Date(iso).toLocaleString("es-CR", { weekday: "short", day: "numeric", month: "short", hour: "2-digit", minute: "2-digit" });

/**
 * Llena el selector con las salidas programadas (11:00 y 15:00 por defecto). Mientras hay un recorrido en curso la
 * salida queda fija: todas sus paradas deben pertenecer a la misma salida.
 */
async function cargarSalidas() {
  const salidas = await obtener("/api/entregas/salidas");
  const proxima = textoSalida(salidas.proxima);
  const enCurso = recorrido.paradas.length > 0 && recorrido.salida;
  const elegida = recorrido.salida ?? proxima;

  const opciones = salidas.disponibles.map(s => textoSalida(s));
  if (!opciones.includes(elegida)) opciones.unshift(elegida);   // Una salida ya iniciada puede haber dejado de ser "próxima".
  const select = $("#select-salida");
  select.innerHTML = opciones.map(valor =>
    `<option value="${esc(valor)}">${esc(etiquetaSalida(valor))}${valor === proxima ? " (próxima)" : ""}</option>`).join("");
  select.value = elegida;
  select.disabled = Boolean(enCurso);
  select.title = enCurso ? "Hay un recorrido en curso: use «Volver a la sede» para cambiar de salida." : "";
  $("#proxima-salida").textContent = `Próxima salida: ${etiquetaSalida(salidas.proxima)} (salidas diarias: ${salidas.horas.join(" y ")})`;
  return textoSalida(elegida);
}

async function cargarEntregas() {
  try {
    const grafo = await asegurarGrafo();
    if (!recorrido.ubicacion) recorrido.ubicacion = grafo.nodoLocal;
    const salida = await cargarSalidas();

    const consulta = new URLSearchParams({ desde: recorrido.ubicacion, acumulado: String(recorrido.acumulado), salida });
    const [pendientes, siguiente] = await Promise.all([
      obtener("/api/pedidos/pendientes"),
      obtener(`/api/entregas/siguiente?${consulta}`),
    ]);

    const porDestino = {};
    pendientes.forEach(p => { porDestino[p.destino] = (porDestino[p.destino] ?? 0) + 1; });
    $("#lista-pendientes").innerHTML = pendientes.map(p =>
      `<li><strong>${esc(p.id)}</strong> → ${esc(p.destino)} · ${colones(p.monto)}</li>`).join("");
    $("#cantidad-pendientes").textContent = entero(pendientes.length);
    $("#ubicacion-actual").textContent = recorrido.ubicacion;
    $("#tiempo-acumulado").textContent = minutos(recorrido.acumulado);

    const texto = $("#siguiente-entrega");
    texto.textContent = siguiente.mensaje;
    const noEntregables = siguiente.noEntregables.length
      ? ` (${siguiente.noEntregables.length} pedido(s) no se pueden entregar desde aquí: ${siguiente.noEntregables.map(n => `${n.idPedido} → ${n.destino}`).join(", ")})`
      : "";
    texto.textContent += noEntregables;
    if (siguiente.pendientesPosteriores > 0) {
      texto.textContent += ` ${siguiente.pendientesPosteriores} pedido(s) se crearon después de esta salida y esperan a la siguiente.`;
    }

    const previstas = recorrido.planificado.length ? recorrido.planificado : siguiente.parada ? [siguiente.parada.camino] : [];
    vistaGrafo.dibujar({
      ubicacion: recorrido.ubicacion,
      previstas,
      recorridos: recorrido.recorridos,
      paradas: recorrido.paradas,
      pendientesPorDestino: porDestino,
    });
    dibujarBitacora();
  } catch (error) {
    mostrarMensaje($("#mensaje-entregas"), "error", mensajeDeError(error), error.detalles ?? []);
  }
}

function dibujarBitacora() {
  $("#bitacora").innerHTML = recorrido.bitacora.map(linea => `<li>${linea}</li>`).join("");
  $("#total-recorrido").innerHTML = recorrido.paradas.length
    ? `Tiempo total del recorrido: <strong>${minutos(recorrido.acumulado)}</strong>` : "";
}

/** Registra en el estado del navegador las paradas entregadas (para dibujarlas y listarlas). */
function registrarParadas(resultado) {
  for (const parada of resultado.paradas) {
    recorrido.recorridos.push(parada.camino);
    recorrido.paradas.push({ destino: parada.destino, numero: recorrido.paradas.length + 1 });
    const pedidos = parada.pedidos.map(p => esc(p.id)).join(", ");
    recorrido.bitacora.push(`<strong>${esc(parada.destino)}</strong>: ${esc(parada.camino.join(" → "))} · tramo ${minutos(parada.tiempoTramoMinutos)}, ` +
      `acumulado ${minutos(parada.tiempoAcumuladoMinutos)}, llegada ${esc(fechaHora(parada.pedidos[0]?.fechaEntrega))} · ${pedidos}`);
  }
  recorrido.salida = textoSalida(resultado.salida);
  recorrido.ubicacion = resultado.ubicacionFinal;
  recorrido.acumulado = resultado.tiempoTotalMinutos;
  recorrido.planificado = [];
  guardarRecorrido();
}

async function ejecutarSiguienteEntrega(boton) {
  const mensaje = $("#mensaje-entregas");
  await conBoton(boton, async () => {
    try {
      const resultado = await enviar("/api/entregas/entregar-siguiente", { desde: recorrido.ubicacion, tiempoAcumulado: recorrido.acumulado, salida: $("#select-salida").value });
      if (resultado.huboEntregas) {
        registrarParadas(resultado);
        const ventas = resultado.ventas.reduce((suma, v) => suma + v.monto, 0);
        mostrarMensaje(mensaje, "ok", `${resultado.mensaje} Ventas registradas: ${colones(ventas)}.`);
      } else {
        mostrarMensaje(mensaje, "info", resultado.mensaje);
      }
      await cargarEntregas();
    } catch (error) {
      mostrarMensaje(mensaje, "error", mensajeDeError(error), error.detalles ?? []);
    }
  });
}

async function ejecutarRecorridoCompleto(boton) {
  const mensaje = $("#mensaje-entregas");
  await conBoton(boton, async () => {
    try {
      const resultado = await enviar("/api/entregas/recorrido-completo", { salida: $("#select-salida").value });
      if (resultado.huboEntregas) {
        // El recorrido completo siempre sale de la sede: la bitácora empieza de nuevo.
        recorrido = recorridoInicial();
        registrarParadas(resultado);
        recorrido.salida = null;   // Terminó esa salida: lo siguiente parte de la próxima.
        mostrarMensaje(mensaje, "ok", `${resultado.mensaje} Tiempo total: ${minutos(resultado.tiempoTotalMinutos)}.`);
      } else {
        mostrarMensaje(mensaje, "info", resultado.mensaje);
      }
      await cargarEntregas();
    } catch (error) {
      mostrarMensaje(mensaje, "error", mensajeDeError(error), error.detalles ?? []);
    }
  });
}

async function verPlan(boton) {
  const mensaje = $("#mensaje-entregas");
  await conBoton(boton, async () => {
    try {
      const plan = await obtener(`/api/entregas/plan?salida=${encodeURIComponent($("#select-salida").value)}`);
      if (!plan.paradas.length) {
        mostrarMensaje(mensaje, "info", "No hay entregas que planificar desde la sede.");
        return;
      }
      recorrido.planificado = plan.paradas.map(p => p.camino);
      guardarRecorrido();
      mostrarMensaje(mensaje, "info", `Plan para la salida de ${etiquetaSalida(plan.salida)}, desde ${plan.ubicacionInicial} (punteado en el mapa): ${plan.paradas.length} parada(s), ${minutos(plan.tiempoTotalMinutos)} en total.`,
        plan.paradas.map(p => `${p.numero}. ${p.destino} — tramo ${p.tiempoTramoMinutos} min, acumulado ${p.tiempoAcumuladoMinutos} min (${p.pedidos.length} pedido(s))`));
      await cargarEntregas();
    } catch (error) {
      mostrarMensaje(mensaje, "error", mensajeDeError(error), error.detalles ?? []);
    }
  });
}

async function reiniciarRecorrido() {
  recorrido = recorridoInicial();
  guardarRecorrido();
  $("#mensaje-entregas").hidden = true;
  await cargarEntregas();
}

// ----------------------------------------------------------------------------- ventas y estadísticas
async function cargarEstadisticas() {
  const global = estado.alcanceEstadisticas === "global";
  $$("[data-alcance-estadisticas]").forEach(b => b.classList.toggle("activo", b.dataset.alcanceEstadisticas === estado.alcanceEstadisticas));
  $$(".solo-global").forEach(e => { e.hidden = !global; });
  $("#aviso-historial").hidden = !global;
  $("#titulo-peores").textContent = global ? "Peores pedidos de la cadena (₡ por minuto de traslado)" : "Peores pedidos (₡ por minuto de traslado)";
  $("#titulo-ingresos").textContent = global ? "Ingresos por producto de la cadena" : "Ingresos por producto";
  $("#rotulo-ingresos").textContent = global ? "Ingresos totales de la cadena" : "Ingresos totales";
  $("#rotulo-ventas").textContent = global ? "Sedes con datos" : "Ventas registradas";
  $("#rotulo-estrella").textContent = global ? "Producto estrella de la cadena" : "Producto estrella";

  const n = $("#n-peores").value || "5";
  const base = global ? "/api/estadisticas/global" : "/api/estadisticas";
  const columnasPeores = global ? 7 : 6;
  try {
    const [ventas, estrella, peores, ingresos] = await Promise.all([
      obtener(`/api/ventas?orden=${encodeURIComponent($("#orden-ventas").value)}`),   // El historial es siempre local.
      obtener(`${base}/producto-estrella`),
      obtener(`${base}/peores-pedidos?n=${encodeURIComponent(n)}`),
      obtener(`${base}/ingresos-por-producto`),
    ]);
    const listaIngresos = global ? ingresos.productos : ingresos;

    $("#ingresos-totales").textContent = colones(global ? ingresos.ingresosTotales : ventas.ingresosTotales);
    if (global) {
      const conDatos = ingresos.cobertura.filter(s => s.tieneDatos).length;
      $("#cantidad-ventas").textContent = `${entero(conDatos)} de ${entero(ingresos.cobertura.length)}`;
    } else {
      $("#cantidad-ventas").textContent = entero(ventas.cantidadVentas);
    }
    mostrarCobertura(global ? ingresos : null);

    if (!estrella.hayVentas) {
      $("#producto-estrella").textContent = "Sin ventas";
      $("#detalle-estrella").textContent = estrella.mensaje;
    } else {
      $("#producto-estrella").textContent = estrella.productos.map(p => p.nombre).join(" · ");
      $("#detalle-estrella").textContent = estrella.hayEmpate
        ? `Empate: ${colones(estrella.ingresosMaximos)} cada uno`
        : `${colones(estrella.ingresosMaximos)} · ${entero(estrella.productos[0].unidadesVendidas)} unidades`;
    }

    $("#tabla-peores").innerHTML = peores.peores.length
      ? peores.peores.map((r, i) => `<tr><td>${i + 1}</td>${global ? `<td><strong>${esc(r.sede)}</strong></td>` : ""}
          <td>${esc(r.idPedido)}</td><td>${esc(r.destino)}</td>
          <td class="num">${colones(r.monto)}</td><td class="num">${minutos(r.tiempoTrasladoMinutos)}</td>
          <td class="num"><strong>${colones(r.colonesPorMinuto)}</strong></td></tr>`).join("")
      : filaVacia(columnasPeores, global ? "No hay pedidos entregados con traslado en las sedes con datos." : "No hay pedidos entregados con traslado.");
    const sinTraslado = peores.sinTraslado.length
      ? ` Sin traslado: ${peores.sinTraslado.map(r => `${global ? `${r.sede} ` : ""}${r.idPedido} (${r.destino}, ${colones(r.monto)})`).join(", ")}.` : "";
    $("#nota-peores").textContent = `${peores.nota}${sinTraslado} Evaluados: ${peores.totalEvaluados}.`;

    $("#tabla-ingresos").innerHTML = listaIngresos.length
      ? listaIngresos.map(p => `<tr><td>${esc(p.codigo)} · ${esc(p.nombre)}</td><td class="num">${entero(p.unidadesVendidas)}</td>
          <td class="num">${colones(p.ingresos)}</td>${global ? `<td class="pequeno">${p.porSede.map(a =>
            `<span class="chip"><strong>${esc(a.codigoSede)}</strong> ${colones(a.ingresos)}</span>`).join(" ")}</td>` : ""}</tr>`).join("")
      : filaVacia(global ? 4 : 3, "Todavía no hay ventas.");

    $("#tabla-ventas").innerHTML = ventas.ventas.length
      ? ventas.ventas.map(v => `<tr><td><strong>${esc(v.idPedido)}</strong></td><td>${esc(fechaHora(v.fecha))}</td>
          <td><ul class="detalle-lineas">${v.lineas.map(l => `<li>${entero(l.cantidad)} × ${esc(l.nombreProducto)} a ${colones(l.precioUnitario)} = ${colones(l.subtotal)}</li>`).join("")}</ul></td>
          <td class="num">${entero(v.cantidadArticulos)}</td><td class="num"><strong>${colones(v.monto)}</strong></td></tr>`).join("")
      : filaVacia(5, "Todavía no hay ventas. Se generan al entregar los pedidos.");
  } catch (error) {
    mostrarCobertura(null);
    $("#tabla-peores").innerHTML = filaVacia(columnasPeores, mensajeDeError(error));
    $("#nota-peores").textContent = (error.detalles ?? []).join(" ");
  }
}

/**
 * Nota de cobertura del modo Global: qué sedes no han enviado datos ("Sin datos de: LIB") y cuándo llegó lo de las demás.
 * Con datos de todas las sedes se muestra solo como información; si falta alguna, como advertencia.
 */
function mostrarCobertura(respuesta) {
  const nota = $("#nota-cobertura");
  nota.hidden = !respuesta;
  if (!respuesta) return;
  const actualizadas = respuesta.cobertura
    .filter(s => s.tieneDatos && !s.esLocal && s.fechaActualizacion)
    .map(s => `${s.codigo} ${fechaHora(s.fechaActualizacion)}`);
  const detalle = actualizadas.length ? ` Última actualización: ${actualizadas.join(" · ")}.` : "";
  nota.classList.toggle("advertencia", Boolean(respuesta.notaCobertura));
  nota.textContent = respuesta.notaCobertura
    ? `${respuesta.notaCobertura}.${detalle} Las cifras de la cadena no incluyen a esas sedes.`
    : `Hay datos de todas las sedes.${detalle}`;
}

// ----------------------------------------------------------------------------- eventos
function conectarEventos() {
  $$(".pestanas button").forEach(boton => boton.addEventListener("click", () => activarPestana(boton.dataset.pestana)));
  window.addEventListener("hashchange", () => activarPestana(location.hash.slice(1)));

  const acciones = {
    "recargar-inventario": cargarInventario,
    "recargar-catalogo": cargarCatalogo,
    "recargar-pedidos": cargarPedidos,
    "recargar-estadisticas": cargarEstadisticas,
    "agregar-linea": agregarLineaPedido,
    "siguiente-entrega": ejecutarSiguienteEntrega,
    "recorrido-completo": ejecutarRecorridoCompleto,
    "ver-plan": verPlan,
    "reiniciar-recorrido": reiniciarRecorrido,
  };
  $$("[data-accion]").forEach(boton => boton.addEventListener("click", () => acciones[boton.dataset.accion](boton)));

  $("#form-agregar").addEventListener("submit", agregarUnidades);
  $("#form-agregar").codigoProducto.addEventListener("input", actualizarPistaProducto);
  $("#form-pedido").addEventListener("submit", registrarPedido);

  $$("[data-vista-pedidos]").forEach(boton => boton.addEventListener("click", () => {
    estado.vistaPedidos = boton.dataset.vistaPedidos;
    cargarPedidos();
  }));
  $("#select-salida").addEventListener("change", () => {
    recorrido.salida = $("#select-salida").value;
    recorrido.planificado = [];
    guardarRecorrido();
    cargarEntregas();
  });
  $("#filtro-estado").addEventListener("change", cargarPedidos);
  $("#orden-pedidos").addEventListener("change", cargarPedidos);
  $$("[data-alcance-estadisticas]").forEach(boton => boton.addEventListener("click", () => {
    estado.alcanceEstadisticas = boton.dataset.alcanceEstadisticas;
    cargarEstadisticas();
  }));
  $("#orden-ventas").addEventListener("change", cargarEstadisticas);
  $("#n-peores").addEventListener("change", cargarEstadisticas);
}

// ----------------------------------------------------------------------------- inicio
document.addEventListener("DOMContentLoaded", async () => {
  conectarEventos();
  await cargarSede();
  activarPestana(location.hash.slice(1) || "inventario");

  // Refrescos periódicos: estado de la sede/RabbitMQ y catálogo global (para ver la sincronización entre sedes).
  setInterval(cargarSede, 10000);
  setInterval(() => {
    if (estado.pestana === "catalogo" && $("#auto-catalogo").checked && !document.hidden) cargarCatalogo();
  }, 5000);
});
