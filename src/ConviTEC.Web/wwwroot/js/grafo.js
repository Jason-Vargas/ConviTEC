// =============================================================================
// Dibujo de la red de distribución en SVG.
// Las posiciones no vienen en grafo.json (las sedes y rutas son configurables), así que se calculan con un
// algoritmo de fuerzas determinista: resortes en las aristas (más largos cuanto mayor el tiempo), repulsión entre
// nodos y una gravedad suave hacia el centro. Cada componente conexa (p. ej. Liberia–Cañas) va en su propia franja.
// =============================================================================

const SVG_NS = "http://www.w3.org/2000/svg";
const ANCHO = 900;
const ALTO = 600;
const MARGEN = 60;

/**
 * Calcula posiciones { nombre: {x, y} } dentro del lienzo. Siempre da el mismo resultado para la misma red.
 * Cada componente conexa se acomoda por separado y luego se reparten de izquierda a derecha (la más grande primero),
 * con un ancho proporcional a la raíz de su cantidad de nodos: así una componente aislada pequeña no encoge al resto.
 */
export function calcularDisposicion(nodos, aristas) {
  if (nodos.length === 0) return {};
  const componentes = separarComponentes(nodos, aristas);

  let pesoTotal = 0;
  const pesos = componentes.map(c => { const peso = Math.sqrt(c.length); pesoTotal += peso; return peso; });

  const posiciones = {};
  let inicioX = 0;
  componentes.forEach((componente, k) => {
    const anchoFranja = (ANCHO * pesos[k]) / pesoTotal;
    const nombres = new Set(componente);
    const propias = aristas.filter(a => nombres.has(a.origen) && nombres.has(a.destino));
    const locales = disponerComponente(componente, propias);
    encajar(locales, componente, inicioX, anchoFranja, posiciones);
    inicioX += anchoFranja;
  });
  return posiciones;
}

/** Componentes conexas (BFS), ordenadas de mayor a menor tamaño; en empate, por orden de aparición. */
function separarComponentes(nodos, aristas) {
  const vecinos = {};
  nodos.forEach(n => { vecinos[n.nombre] = []; });
  aristas.forEach(a => {
    if (vecinos[a.origen] && vecinos[a.destino]) { vecinos[a.origen].push(a.destino); vecinos[a.destino].push(a.origen); }
  });

  const visitado = new Set();
  const componentes = [];
  for (const nodo of nodos) {
    if (visitado.has(nodo.nombre)) continue;
    const componente = [];
    const cola = [nodo.nombre];
    visitado.add(nodo.nombre);
    while (cola.length) {
      const actual = cola.shift();
      componente.push(actual);
      for (const vecino of vecinos[actual]) {
        if (!visitado.has(vecino)) { visitado.add(vecino); cola.push(vecino); }
      }
    }
    // Inserción ordenada por tamaño descendente (estable).
    let posicion = componentes.length;
    while (posicion > 0 && componentes[posicion - 1].length < componente.length) posicion--;
    componentes.splice(posicion, 0, componente);
  }
  return componentes;
}

/** Algoritmo de fuerzas para una componente; devuelve coordenadas en unidades arbitrarias. */
function disponerComponente(nombres, aristas) {
  const n = nombres.length;
  const indice = {};
  nombres.forEach((nombre, i) => { indice[nombre] = i; });

  // Posición inicial: círculo en el orden del grafo (determinista).
  const x = new Array(n), y = new Array(n);
  for (let i = 0; i < n; i++) {
    const angulo = (2 * Math.PI * i) / n;
    x[i] = Math.cos(angulo) * 2;
    y[i] = Math.sin(angulo) * 2;
  }

  let suma = 0;
  aristas.forEach(a => { suma += a.tiempoMinutos; });
  const promedio = aristas.length ? suma / aristas.length : 1;
  const resortes = aristas.map(a => ({ i: indice[a.origen], j: indice[a.destino], largo: Math.sqrt(a.tiempoMinutos / promedio) }));

  const ITERACIONES = 700;
  for (let iteracion = 0; iteracion < ITERACIONES; iteracion++) {
    const temperatura = 0.15 * (1 - iteracion / ITERACIONES) + 0.005;
    const dx = new Array(n).fill(0), dy = new Array(n).fill(0);

    for (let i = 0; i < n; i++) {
      for (let j = i + 1; j < n; j++) {
        let ex = x[i] - x[j], ey = y[i] - y[j];
        let d2 = ex * ex + ey * ey;
        if (d2 < 1e-4) { ex = 0.01 * (i - j); ey = 0.01; d2 = 1e-4; }
        const d = Math.sqrt(d2);
        const fuerza = 0.35 / d2;
        dx[i] += (ex / d) * fuerza; dy[i] += (ey / d) * fuerza;
        dx[j] -= (ex / d) * fuerza; dy[j] -= (ey / d) * fuerza;
      }
    }
    for (const r of resortes) {
      const ex = x[r.j] - x[r.i], ey = y[r.j] - y[r.i];
      const d = Math.max(Math.sqrt(ex * ex + ey * ey), 1e-3);
      const fuerza = 0.6 * (d - r.largo);
      dx[r.i] += (ex / d) * fuerza; dy[r.i] += (ey / d) * fuerza;
      dx[r.j] -= (ex / d) * fuerza; dy[r.j] -= (ey / d) * fuerza;
    }
    for (let i = 0; i < n; i++) {
      dx[i] -= x[i] * 0.04; dy[i] -= y[i] * 0.04;
      const paso = Math.sqrt(dx[i] * dx[i] + dy[i] * dy[i]);
      if (paso > temperatura) { dx[i] *= temperatura / paso; dy[i] *= temperatura / paso; }
      x[i] += dx[i]; y[i] += dy[i];
    }
  }

  // Rotar para que el eje más largo de la componente quede horizontal (el lienzo es más ancho que alto).
  let cx = 0, cy = 0;
  for (let i = 0; i < n; i++) { cx += x[i]; cy += y[i]; }
  cx /= n; cy /= n;
  let sxx = 0, syy = 0, sxy = 0;
  for (let i = 0; i < n; i++) {
    const ex = x[i] - cx, ey = y[i] - cy;
    sxx += ex * ex; syy += ey * ey; sxy += ex * ey;
  }
  const angulo = -0.5 * Math.atan2(2 * sxy, sxx - syy);
  const cos = Math.cos(angulo), sen = Math.sin(angulo);

  const resultado = {};
  nombres.forEach((nombre, i) => {
    const ex = x[i] - cx, ey = y[i] - cy;
    resultado[nombre] = { x: ex * cos - ey * sen, y: ex * sen + ey * cos };
  });
  return resultado;
}

/** Escala una componente para que quepa en su franja [inicioX, inicioX + ancho] × alto, conservando proporciones. */
function encajar(locales, nombres, inicioX, ancho, destino) {
  let minX = Infinity, maxX = -Infinity, minY = Infinity, maxY = -Infinity;
  for (const nombre of nombres) {
    const p = locales[nombre];
    minX = Math.min(minX, p.x); maxX = Math.max(maxX, p.x);
    minY = Math.min(minY, p.y); maxY = Math.max(maxY, p.y);
  }
  const rangoX = maxX - minX, rangoY = maxY - minY;
  const libreX = Math.max(ancho - 2 * MARGEN, 1), libreY = ALTO - 2 * MARGEN;
  // Una componente de un solo nodo (o alineada) no tiene rango: se centra.
  const escala = Math.min(rangoX > 1e-6 ? libreX / rangoX : Infinity, rangoY > 1e-6 ? libreY / rangoY : Infinity);
  const factor = Number.isFinite(escala) ? escala : 0;
  const desplX = inicioX + (ancho - rangoX * factor) / 2;
  const desplY = (ALTO - rangoY * factor) / 2;
  for (const nombre of nombres) {
    const p = locales[nombre];
    destino[nombre] = { x: desplX + (p.x - minX) * factor, y: desplY + (p.y - minY) * factor };
  }
}

function crear(etiqueta, atributos = {}, padre = null) {
  const elemento = document.createElementNS(SVG_NS, etiqueta);
  for (const [clave, valor] of Object.entries(atributos)) elemento.setAttribute(clave, valor);
  if (padre) padre.appendChild(elemento);
  return elemento;
}

const claveArista = (a, b) => (a < b ? `${a}|${b}` : `${b}|${a}`);

/** Vista del grafo: se carga una vez con la red y se vuelve a dibujar con el estado del recorrido. */
export class VistaGrafo {
  constructor(svg) {
    this.svg = svg;
    this.red = null;
    this.posiciones = {};
  }

  cargar(red) {
    this.red = red;
    this.posiciones = calcularDisposicion(red.nodos, red.aristas);
  }

  /**
   * estado = {
   *   ubicacion: nodo donde está el repartidor,
   *   previstas: [[nodos], ...] caminos por recorrer: siguiente tramo o plan completo (línea punteada),
   *   recorridos: [[nodos], ...] caminos ya recorridos (línea sólida),
   *   paradas: [{ destino, numero }] para numerar paradas,
   *   pendientesPorDestino: { destino: cantidad }
   * }
   */
  dibujar(estado = {}) {
    const svg = this.svg;
    while (svg.firstChild) svg.removeChild(svg.firstChild);
    if (!this.red) return;

    const recorridas = new Set();
    for (const camino of estado.recorridos ?? []) {
      for (let i = 1; i < camino.length; i++) recorridas.add(claveArista(camino[i - 1], camino[i]));
    }
    const previstas = new Set();
    for (const camino of estado.previstas ?? []) {
      for (let i = 1; i < camino.length; i++) previstas.add(claveArista(camino[i - 1], camino[i]));
    }

    const alcanzable = {};
    this.red.nodos.forEach(nodo => { alcanzable[nodo.nombre] = nodo.alcanzable; });

    // Aristas (primero, para que queden debajo de los nodos).
    const capaAristas = crear("g", {}, svg);
    for (const arista of this.red.aristas) {
      const a = this.posiciones[arista.origen], b = this.posiciones[arista.destino];
      if (!a || !b) continue;
      const clave = claveArista(arista.origen, arista.destino);
      let clase = "arista";
      if (!alcanzable[arista.origen]) clase += " inalcanzable";
      if (recorridas.has(clave)) clase += " recorrida";
      if (previstas.has(clave)) clase += " prevista";
      const grupo = crear("g", { class: clase }, capaAristas);
      crear("line", { x1: a.x, y1: a.y, x2: b.x, y2: b.y }, grupo);
      const mx = (a.x + b.x) / 2, my = (a.y + b.y) / 2;
      const texto = `${arista.tiempoMinutos}′`;
      crear("rect", { x: mx - 15, y: my - 9, width: 30, height: 18, rx: 4 }, grupo);
      const etiqueta = crear("text", { x: mx, y: my }, grupo);
      etiqueta.textContent = texto;
      const titulo = crear("title", {}, grupo);
      titulo.textContent = `${arista.id}: ${arista.origen} – ${arista.destino} (${arista.tiempoMinutos} min)`;
    }

    // Nodos.
    const pendientes = estado.pendientesPorDestino ?? {};
    const capaNodos = crear("g", {}, svg);
    for (const nodo of this.red.nodos) {
      const p = this.posiciones[nodo.nombre];
      let clase = "nodo";
      if (nodo.esSedeLocal) clase += " sede-local";
      else if (nodo.esSede) clase += " sede";
      if (!nodo.alcanzable) clase += " inalcanzable";
      if (pendientes[nodo.nombre]) clase += " destino";
      const grupo = crear("g", { class: clase, transform: `translate(${p.x},${p.y})` }, capaNodos);
      const radio = nodo.esSede ? 17 : 9;
      crear("circle", { r: radio }, grupo);
      if (nodo.esSede) {
        const codigo = crear("text", { class: "codigo", y: 0 }, grupo);
        codigo.textContent = nodo.codigoSede;
      }
      const nombre = crear("text", { y: radio + 16 }, grupo);
      nombre.textContent = nodo.nombre;
      const titulo = crear("title", {}, grupo);
      titulo.textContent = nodo.esSede
        ? `${nodo.nombre} — sede ${nodo.codigoSede}${nodo.esSedeLocal ? " (esta sede)" : ""}`
        : nodo.nombre + (nodo.alcanzable ? "" : " (inalcanzable desde esta sede)");

      if (pendientes[nodo.nombre]) {
        crear("circle", { class: "contador", cx: radio + 4, cy: -radio - 2, r: 9 }, grupo);
        const cantidad = crear("text", { class: "contador-texto", x: radio + 4, y: -radio - 2 }, grupo);
        cantidad.textContent = pendientes[nodo.nombre];
      }
    }

    // Números de parada ya entregadas.
    for (const parada of estado.paradas ?? []) {
      const p = this.posiciones[parada.destino];
      if (!p) continue;
      crear("circle", { class: "numero-parada", cx: p.x - 20, cy: p.y - 20, r: 9 }, svg);
      const numero = crear("text", { class: "numero-parada-texto", x: p.x - 20, y: p.y - 20 }, svg);
      numero.textContent = parada.numero;
    }

    // Repartidor.
    if (estado.ubicacion && this.posiciones[estado.ubicacion]) {
      const p = this.posiciones[estado.ubicacion];
      const camion = crear("path", {
        class: "camion",
        d: `M ${p.x} ${p.y - 22} l -9 -15 a 10.5 10.5 0 1 1 18 0 z`,
      }, svg);
      const titulo = crear("title", {}, camion);
      titulo.textContent = `Repartidor en ${estado.ubicacion}`;
    }
  }
}
