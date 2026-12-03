# Diagramas UML de ConviTEC

Todos los diagramas salen del código de `src/`. Muestran los **atributos y métodos públicos clave**, no todos.
GitHub dibuja los bloques Mermaid automáticamente.

- [1. Vista general](#1-vista-general)
- [2. Capa DataStructures](#2-capa-datastructures)
- [3. Capa Domain](#3-capa-domain)
- [4. Capa Core](#4-capa-core)
- [5. Persistence, Messaging y Web](#5-persistence-messaging-y-web)
- [6. Arquitectura de despliegue](#6-arquitectura-de-despliegue)
- [7. Diagramas de secuencia](#7-diagramas-de-secuencia)

**Notación:** `*--` composición · `o--` agregación · `-->` asociación (el objeto guarda la referencia) ·
`..>` dependencia (lo usa o lo crea) · `..|>` implementa una interfaz · `--|>` hereda. En los métodos asíncronos se
omiten el `CancellationToken` y el tipo `Task`.

## 1. Vista general

### Dependencia entre capas

Las flechas van de la capa que **usa** a la capa **usada**. `Core` no conoce ni `Persistence` ni `Messaging`: define
interfaces y esas capas las implementan.

```mermaid
flowchart TD
    Web["ConviTEC.Web<br/>API + frontend + composición"]
    Persistence["ConviTEC.Persistence<br/>archivos JSON"]
    Messaging["ConviTEC.Messaging<br/>RabbitMQ"]
    Core["ConviTEC.Core<br/>servicios, red, interfaces"]
    Domain["ConviTEC.Domain<br/>entidades"]
    DS["ConviTEC.DataStructures<br/>estructuras y algoritmos propios"]

    Web --> Persistence
    Web --> Messaging
    Web --> Core
    Persistence --> Core
    Messaging --> Core
    Core --> Domain
    Core --> DS
    Domain --> DS
```

### Clases principales

```mermaid
classDiagram
    direction LR
    class IRepositorioSede {
        <<interface>>
    }
    class IBusMensajes {
        <<interface>>
    }
    class RepositorioSedeJson
    class BusRabbitMq
    class ServicioPedidos {
        +RegistrarPedidoAsync(lineas, destino) ResultadoRegistroPedido
    }
    class CoordinadorReservas {
        +ReservarAsync(idPedido, asignaciones) ResultadoReservaDistribuida
        +ConfirmarAsync(idPedido, sedes) ResultadoFaseDos
        +LiberarAsync(idPedido, sedes, motivo) ResultadoFaseDos
    }
    class ParticipanteReservas {
        +ReservarAsync(...) RespuestaReservaCarga
    }
    class ProcesadorMensajesSede {
        +ProcesarAsync(mensaje)
    }
    class ServicioEntregas {
        +EjecutarSiguienteEntrega(...) ResultadoEntregas
        +EjecutarRecorridoCompleto(fecha) ResultadoEntregas
    }
    class PlanificadorEntregas
    class GrafoDistribucion {
        -int[,] matriz
    }
    class Dijkstra {
        <<static>>
    }
    class ServicioEstadisticas
    class ServicioEstadisticasGlobales
    class Pedido

    RepositorioSedeJson ..|> IRepositorioSede
    BusRabbitMq ..|> IBusMensajes
    ServicioPedidos --> CoordinadorReservas
    ServicioPedidos --> IRepositorioSede
    ServicioPedidos --> GrafoDistribucion
    ServicioPedidos ..> Pedido : crea
    CoordinadorReservas --> ParticipanteReservas : sede local
    CoordinadorReservas --> IBusMensajes
    ParticipanteReservas --> IRepositorioSede
    ParticipanteReservas --> IBusMensajes
    ProcesadorMensajesSede --> ParticipanteReservas
    ProcesadorMensajesSede --> IBusMensajes
    ServicioEntregas --> PlanificadorEntregas
    ServicioEntregas --> IRepositorioSede
    PlanificadorEntregas --> GrafoDistribucion
    PlanificadorEntregas ..> Dijkstra
    ServicioEstadisticas --> IRepositorioSede
    ServicioEstadisticasGlobales --> ServicioEstadisticas
```

## 2. Capa DataStructures

No depende de nada más. Todas las estructuras son genéricas (en el diagrama no se escriben los parámetros de tipo).
`QuickSort` está implementado y probado, pero la aplicación ordena con `MergeSort`.

```mermaid
classDiagram
    class ArbolAVL {
        -NodoAVL raiz
        +int Conteo
        +int Altura
        +Insertar(clave, valor)
        +IntentarInsertar(clave, valor) bool
        +InsertarOActualizar(clave, valor) bool
        +Actualizar(clave, valor)
        +Buscar(clave) TValor
        +IntentarBuscar(clave, out valor) bool
        +ContieneClave(clave) bool
        +Eliminar(clave) bool
        +RecorridoInOrden() ParClaveValor[]
        +ValoresInOrden() TValor[]
    }
    class NodoAVL {
        +Clave
        +Valor
        +int Altura
        +NodoAVL Izquierdo
        +NodoAVL Derecho
    }
    class ParClaveValor {
        +Clave
        +Valor
    }
    class ListaEnlazada {
        +int Conteo
        +AgregarAlFinal(valor)
        +AgregarAlInicio(valor)
        +Insertar(indice, valor)
        +Obtener(indice) T
        +EliminarEn(indice) T
        +EliminarPrimero(predicado) bool
        +IntentarBuscar(predicado, out r) bool
        +ToArray() T[]
    }
    class Cola {
        +Encolar(valor)
        +Desencolar() T
        +IntentarDesencolar(out valor) bool
    }
    class Pila {
        +Apilar(valor)
        +Desapilar() T
        +IntentarDesapilar(out valor) bool
    }
    class NodoEnlazado {
        +Valor
        +NodoEnlazado Siguiente
    }
    class MonticuloMinimo {
        -Entrada[] entradas
        +int Conteo
        +Insertar(valor, prioridad)
        +ExtraerMinimo() T
        +IntentarExtraerMinimo(out valor, out prioridad) bool
    }
    class MergeSort {
        <<static>>
        +Ordenar(arreglo, comparar)
    }
    class QuickSort {
        <<static>>
        +Ordenar(arreglo, comparar)
    }
    class Comparadores {
        <<static>>
        +Ascendente() Comparacion
        +Descendente() Comparacion
        +Invertir(c) Comparacion
        +PorClave(selector) Comparacion
        +Luego(primero, segundo) Comparacion
    }
    class Comparacion {
        <<delegate>>
    }
    class Predicado {
        <<delegate>>
    }

    ArbolAVL "1" *-- "0..*" NodoAVL
    NodoAVL "1" --> "0..2" NodoAVL : hijos
    ArbolAVL ..> ParClaveValor : devuelve
    ArbolAVL ..> Pila : recorrido in-orden
    ListaEnlazada "1" *-- "0..*" NodoEnlazado
    Cola "1" *-- "0..*" NodoEnlazado
    Pila "1" *-- "0..*" NodoEnlazado
    ListaEnlazada ..> Predicado
    MergeSort ..> Comparacion
    QuickSort ..> Comparacion
    Comparadores ..> Comparacion : fabrica
```

Excepciones propias (namespace `Comun`): `EstructuraVaciaException`, `ElementoNoEncontradoException` y
`ClaveDuplicadaException`.

## 3. Capa Domain

```mermaid
classDiagram
    class Producto {
        +string Codigo
        +string Nombre
        +string Categoria
        +decimal Precio
    }
    class ItemInventario {
        +int Cantidad
        +int CantidadReservada
        +int Disponible
        +AgregarExistencias(u)
        +Reservar(u)
        +LiberarReserva(u)
        +ConfirmarSalida(u)
    }
    class ReservaInventario {
        +string IdPedido
        +string SedeCoordinadora
        +EstadoReserva Estado
        +bool EsLapida
        +Confirmar(fecha) ReservaInventario
        +Liberar(fecha, motivo) ReservaInventario
        +CrearLapida(...) ReservaInventario
    }
    class LineaReserva {
        +string CodigoProducto
        +int Cantidad
    }
    class EstadoReserva {
        <<enumeration>>
        Reservada
        Confirmada
        Liberada
    }
    class InventarioRemoto {
        +string CodigoSede
        +DateTime FechaActualizacion
        +DisponibleDe(codigo) int
    }
    class ExistenciaRemota {
        +int CantidadDisponible
    }
    class Pedido {
        +string Id
        +DateTime FechaCreacion
        +EstadoPedido Estado
        +string SedeReceptora
        +string DestinoEntrega
        +string MotivoRechazo
        +double TiempoTrasladoMinutos
        +decimal MontoTotal
        +AgregarLinea(linea)
        +Confirmar()
        +Cancelar(motivo)
        +MarcarEntregado(minutos, fecha)
        +CapturarEstado() EstadoGuardadoPedido
        +RestaurarEstado(estado)
        +ObtenerSedesParticipantes() string[]
    }
    class EstadoGuardadoPedido {
        <<record struct>>
        +EstadoPedido Estado
        +string MotivoRechazo
        +double TiempoTrasladoMinutos
        +DateTime FechaEntrega
    }
    class LineaPedido {
        +string CodigoProducto
        +int Cantidad
        +decimal PrecioUnitario
        +string SedeOrigen
        +decimal Subtotal
    }
    class EstadoPedido {
        <<enumeration>>
        Reservando
        PendienteEntrega
        Entregado
        Cancelado
    }
    class Venta {
        +string IdPedido
        +string CodigoSede
        +DateTime Fecha
        +decimal MontoTotal
    }
    class LineaVenta {
        +string CodigoProducto
        +string NombreProducto
        +int Cantidad
        +decimal PrecioUnitario
    }
    class Sede {
        +string Codigo
        +string Nombre
        +string UbicacionNodo
        +string Ubicacion
        +double Latitud
        +double Longitud
        +ValidarCoordenadas(latitud, longitud)$ string
    }
    class Ruta {
        +string Id
        +string Origen
        +string Destino
        +int TiempoMinutos
    }

    ItemInventario "0..*" --> "1" Producto
    ExistenciaRemota "0..*" --> "1" Producto
    InventarioRemoto "1" *-- "0..*" ExistenciaRemota : AVL por producto
    ReservaInventario "1" *-- "0..*" LineaReserva : 0 solo en lápida
    ReservaInventario --> EstadoReserva
    Pedido "1" *-- "0..*" LineaPedido : lista enlazada
    Pedido --> EstadoPedido
    Pedido ..> EstadoGuardadoPedido : captura y restaura
    Venta "1" *-- "1..*" LineaVenta
    Venta "0..1" ..> "1" Pedido : por IdPedido
```

### Estados de un pedido

```mermaid
stateDiagram-v2
    [*] --> Reservando
    Reservando --> PendienteEntrega : Confirmar()
    Reservando --> Cancelado : Cancelar(motivo)
    PendienteEntrega --> Entregado : MarcarEntregado()
    PendienteEntrega --> Cancelado : Cancelar(motivo)
    Entregado --> [*]
    Cancelado --> [*]
```

El dominio permite `PendienteEntrega → Cancelado`, pero la aplicación no ofrece ninguna operación que cancele un
pedido ya aceptado.

## 4. Capa Core

### 4.1 Red y entregas (`Core.Red`, `Core.Entregas`)

```mermaid
classDiagram
    class GrafoDistribucion {
        +SinArista$ int
        -int[,] matriz
        -ArbolAVL indicePorNombre
        +AgregarVertice(nombre) int
        +AgregarRuta(ruta)
        +RegistrarSede(sede)
        +EsAlcanzable(origen, destino) bool
        +ObtenerAlcanzables(origen) string[]
        +ObtenerMatrizAdyacencia() int[,]
        +ObtenerSedes() Sede[]
    }
    class Dijkstra {
        <<static>>
        +Calcular(grafo, origen) ResultadoDijkstra
        +BuscarCamino(grafo, origen, destino) CaminoMasCorto
    }
    class ResultadoDijkstra {
        +ObtenerDistancias() int[]
        +ObtenerPredecesores() int[]
        +TiempoHasta(destino) int
        +ObtenerCamino(destino) CaminoMasCorto
    }
    class CaminoMasCorto {
        +bool EsAlcanzable
        +int TiempoMinutos
        +string[] Nodos
    }
    class PlanificadorEntregas {
        +PlanificarRecorrido(inicio, pendientes) RecorridoEntregas
        +CalcularSiguienteEntrega(ubicacion, pendientes, acumulado) SiguienteEntrega
        +RegistrarEntregas(recorrido, salida)$
        +RegistrarParada(parada, salida)$
    }
    class RecorridoEntregas {
        +string UbicacionFinal
        +int TiempoTotalMinutos
    }
    class SiguienteEntrega {
        +EstadoSiguienteEntrega Estado
    }
    class ParadaEntrega {
        +string Destino
        +int TiempoTramoMinutos
        +int TiempoAcumuladoMinutos
        +ObtenerCamino() string[]
    }
    class PedidoNoEntregable {
        +MotivoNoEntregable Motivo
        +string Detalle
    }
    class HorarioSalidas {
        +int CantidadPorDia
        +Desde(textos)$ HorarioSalidas
        +ProximaSalida(ahora) DateTime
        +ProximasSalidas(ahora, cantidad) DateTime[]
        +EsSalidaProgramada(salida) bool
    }
    class ServicioEntregas {
        +ObtenerPendientes() Pedido[]
        +ObtenerPendientesParaSalida(salida) Pedido[]
        +CalcularSiguienteEntrega(ubicacion, acumulado, salida) SiguienteEntrega
        +PlanificarRecorrido(salida) RecorridoEntregas
        +EjecutarSiguienteEntrega(...) ResultadoEntregas
        +EjecutarRecorridoCompleto(salida) ResultadoEntregas
        +RegistrarVentasFaltantes() int
    }
    class ResultadoEntregas {
        +bool HuboEntregas
        +ObtenerVentas() Venta[]
    }

    GrafoDistribucion "1" o-- "0..*" Ruta
    GrafoDistribucion "1" o-- "0..*" Sede
    Dijkstra ..> GrafoDistribucion
    Dijkstra ..> MonticuloMinimo
    Dijkstra ..> ResultadoDijkstra : crea
    ResultadoDijkstra ..> CaminoMasCorto : crea
    ResultadoDijkstra ..> Pila : reconstruye camino
    GrafoDistribucion ..> Cola : BFS
    PlanificadorEntregas --> GrafoDistribucion
    PlanificadorEntregas ..> Dijkstra
    PlanificadorEntregas ..> RecorridoEntregas : crea
    PlanificadorEntregas ..> SiguienteEntrega : crea
    RecorridoEntregas "1" *-- "0..*" ParadaEntrega
    RecorridoEntregas "1" *-- "0..*" PedidoNoEntregable
    SiguienteEntrega "1" *-- "0..1" ParadaEntrega
    ParadaEntrega "1" o-- "1..*" Pedido
    HorarioSalidas ..> MergeSort : ordena las horas
    ServicioEntregas --> PlanificadorEntregas
    ServicioEntregas --> GrafoDistribucion
    ServicioEntregas --> IRepositorioSede
    ServicioEntregas --> ServicioInventario : nombres de productos
    ServicioEntregas ..> ResultadoEntregas : crea
```

### 4.2 Inventario, pedidos y reservas (`Core.Inventario`, `Core.Pedidos`, `Core.Reservas`)

```mermaid
classDiagram
    class ServicioInventario {
        +ConsultarInventarioLocal() ItemInventario[]
        +AgregarUnidadesAsync(codigo, unidades) ItemInventario
        +RegistrarProductoNuevoAsync(producto, cantidad) ItemInventario
        +ObtenerCatalogoGlobal() DisponibilidadProducto[]
    }
    class DisponibilidadProducto {
        +Producto Producto
        +int TotalDisponible
        +DisponibleEn(sede) int
    }
    class DisponibilidadSede {
        +string CodigoSede
        +int Disponible
        +bool TieneDatos
    }
    class ServicioPedidos {
        +RegistrarPedidoAsync(lineas, destino) ResultadoRegistroPedido
        +RecuperarAsync() ResultadoRecuperacion
    }
    class PlanificadorAbastecimiento {
        <<static>>
        +Planificar(sedeLocal, lineas, disponibilidades) PlanAbastecimiento
    }
    class PlanAbastecimiento {
        +bool Suficiente
        +string Motivo
        +ObtenerLineas() LineaPedido[]
        +ObtenerAsignaciones() AsignacionReserva[]
    }
    class AsignacionReserva {
        +string CodigoSede
        +ObtenerLineas() LineaReserva[]
    }
    class CoordinadorReservas {
        -TimeSpan plazoRespuesta
        +ReservarAsync(idPedido, asignaciones) ResultadoReservaDistribuida
        +ConfirmarAsync(idPedido, sedes) ResultadoFaseDos
        +LiberarAsync(idPedido, sedes, motivo) ResultadoFaseDos
    }
    class ParticipanteReservas {
        -SemaphoreSlim cerrojo
        +ReservarAsync(...) RespuestaReservaCarga
        +ConfirmarAsync(idPedido, idMensaje) ResultadoOperacionReserva
        +LiberarAsync(...) ResultadoOperacionReserva
        +AgregarExistenciasAsync(codigo, unidades) ItemInventario
        +RegistrarProductoAsync(producto, cantidad) ItemInventario
        +PublicarInventarioAsync(sedeDestino)
    }
    class ResultadoReservaDistribuida {
        +bool Exitosa
        +string Motivo
    }
    class RespuestaSedeReserva {
        +string CodigoSede
        +EstadoRespuestaSede Estado
    }
    class IRepositorioSede {
        <<interface>>
        +ObtenerInventario() ItemInventario[]
        +GuardarOperacionReserva(items, reserva, idMensaje)
        +FueMensajeProcesado(idMensaje) bool
        +GenerarIdPedido() string
        +AgregarPedido(pedido)
        +ActualizarPedido(pedido)
        +ObtenerPedidos() Pedido[]
        +ObtenerPedidosPendientes() Pedido[]
        +RegistrarVenta(venta)
        +ActualizarInventarioRemoto(inventario)
        +ObtenerInventariosRemotos() InventarioRemoto[]
    }

    ServicioInventario --> ParticipanteReservas : modifica a través de
    ServicioInventario --> IRepositorioSede
    ServicioInventario ..> DisponibilidadProducto : crea
    DisponibilidadProducto "1" *-- "1..*" DisponibilidadSede : una por sede
    ServicioPedidos --> ServicioInventario
    ServicioPedidos --> CoordinadorReservas
    ServicioPedidos --> IRepositorioSede
    ServicioPedidos --> GrafoDistribucion
    ServicioPedidos ..> PlanificadorAbastecimiento
    PlanificadorAbastecimiento ..> PlanAbastecimiento : crea
    PlanificadorAbastecimiento ..> MergeSort : ordena sedes candidatas
    PlanAbastecimiento "1" *-- "0..*" AsignacionReserva
    AsignacionReserva "1" *-- "1..*" LineaReserva
    CoordinadorReservas --> ParticipanteReservas : sede local
    CoordinadorReservas --> GestorRespuestasPendientes
    CoordinadorReservas --> IBusMensajes
    CoordinadorReservas ..> ResultadoReservaDistribuida : crea
    ResultadoReservaDistribuida "1" *-- "1..*" RespuestaSedeReserva
    ParticipanteReservas --> IRepositorioSede
    ParticipanteReservas --> IBusMensajes
```

### 4.3 Mensajería (`Core.Mensajeria`)

```mermaid
classDiagram
    class IBusMensajes {
        <<interface>>
        +bool EstaConectado
        +EstablecerManejador(manejador)
        +PublicarAsync(mensaje)
    }
    class MensajeSede {
        +TipoMensaje Tipo
        +string IdMensaje
        +string IdCorrelacion
        +string SedeOrigen
        +string SedeDestino
        +DateTime Timestamp
        +bool EsDifusion
        +Crear(origen, destino, carga)$ MensajeSede
    }
    class TipoMensaje {
        <<enumeration>>
        SolicitudReserva
        RespuestaReserva
        ConfirmarReserva
        LiberarReserva
        ActualizacionInventario
        SolicitudSincronizacion
        ActualizacionEstadisticas
    }
    class CargaMensaje {
        <<abstract>>
        +ObtenerTipo() TipoMensaje
    }
    class SolicitudReservaCarga
    class RespuestaReservaCarga
    class ConfirmarReservaCarga
    class LiberarReservaCarga
    class ActualizacionInventarioCarga
    class SolicitudSincronizacionCarga
    class ActualizacionEstadisticasCarga
    class GestorRespuestasPendientes {
        -ArbolAVL pendientes
        +Registrar(idCorrelacion, plazo) MensajeSede
        +EntregarRespuesta(respuesta) bool
        +Descartar(idCorrelacion) bool
    }
    class ProcesadorMensajesSede {
        +Conectar()
        +SincronizarAsync()
        +ProcesarAsync(mensaje)
    }

    MensajeSede --> TipoMensaje
    MensajeSede "1" *-- "1" CargaMensaje
    SolicitudReservaCarga --|> CargaMensaje
    RespuestaReservaCarga --|> CargaMensaje
    ConfirmarReservaCarga --|> CargaMensaje
    LiberarReservaCarga --|> CargaMensaje
    ActualizacionInventarioCarga --|> CargaMensaje
    SolicitudSincronizacionCarga --|> CargaMensaje
    ActualizacionEstadisticasCarga --|> CargaMensaje
    IBusMensajes ..> MensajeSede
    ProcesadorMensajesSede --> IBusMensajes
    ProcesadorMensajesSede --> GestorRespuestasPendientes
    ProcesadorMensajesSede --> ParticipanteReservas
    ProcesadorMensajesSede --> IRepositorioSede : copias de inventario
    ProcesadorMensajesSede "1" --> "0..1" SincronizadorEstadisticas
```

### 4.4 Estadísticas locales y globales (`Core.Estadisticas`)

```mermaid
classDiagram
    class ServicioEstadisticas {
        +ObtenerHistorialVentas(orden) Venta[]
        +ObtenerHistorialPedidos(estado, orden) Pedido[]
        +ObtenerPedidosPendientes() Pedido[]
        +ObtenerIngresosTotales() decimal
        +ObtenerIngresosPorProducto() IngresoProducto[]
        +ObtenerProductoEstrella() ResultadoProductoEstrella
        +ObtenerPeoresPedidos(n) ResultadoPeoresPedidos
    }
    class ServicioEstadisticasGlobales {
        +CrearInstantaneaLocal() EstadisticasSede
        +ObtenerCobertura() CoberturaSede[]
        +ObtenerIngresosPorProducto() ResultadoIngresosGlobales
        +ObtenerProductoEstrella() ResultadoProductoEstrellaGlobal
        +ObtenerPeoresPedidos(n) ResultadoPeoresPedidosGlobales
    }
    class SincronizadorEstadisticas {
        +PublicarAsync(sedeDestino)
        +Recibir(mensaje, carga)
    }
    class IRepositorioEstadisticasGlobales {
        <<interface>>
        +ActualizarEstadisticasRemotas(estadisticas)
        +IntentarObtenerEstadisticasRemotas(sede, out e) bool
        +ObtenerEstadisticasRemotas() EstadisticasSede[]
    }
    class EstadisticasSede {
        +string CodigoSede
        +DateTime FechaActualizacion
        +ACarga() ActualizacionEstadisticasCarga
        +Desde(sede, fecha, carga, advertir)$ EstadisticasSede
    }
    class IngresoProducto {
        +string CodigoProducto
        +int UnidadesVendidas
        +decimal Ingresos
    }
    class PedidoEntregadoSede {
        +string IdPedido
        +decimal Monto
        +double TiempoTrasladoMinutos
    }
    class RendimientoPedido {
        +decimal ColonesPorMinuto
        +bool SinTraslado
    }
    class RendimientoPedidoGlobal {
        +string CodigoSede
        +decimal ColonesPorMinuto
        +bool SinTraslado
    }
    class IngresoProductoGlobal {
        +decimal Ingresos
    }
    class AporteSede {
        +string CodigoSede
        +decimal Ingresos
    }
    class CoberturaSede {
        +string CodigoSede
        +bool TieneDatos
        +DateTime FechaActualizacion
    }

    ServicioEstadisticas --> IRepositorioSede : solo lectura
    ServicioEstadisticas ..> RendimientoPedido : crea
    ServicioEstadisticas ..> IngresoProducto : crea
    ServicioEstadisticasGlobales --> ServicioEstadisticas
    ServicioEstadisticasGlobales --> IRepositorioEstadisticasGlobales
    ServicioEstadisticasGlobales --> GrafoDistribucion : lista de sedes
    ServicioEstadisticasGlobales ..> RendimientoPedidoGlobal : crea
    ServicioEstadisticasGlobales ..> IngresoProductoGlobal : crea
    ServicioEstadisticasGlobales ..> CoberturaSede : crea
    SincronizadorEstadisticas --> ServicioEstadisticasGlobales
    SincronizadorEstadisticas --> IRepositorioEstadisticasGlobales
    SincronizadorEstadisticas --> IBusMensajes
    IRepositorioEstadisticasGlobales "1" o-- "0..*" EstadisticasSede : una por sede remota
    EstadisticasSede "1" *-- "0..*" IngresoProducto
    EstadisticasSede "1" *-- "0..*" PedidoEntregadoSede
    RendimientoPedidoGlobal --> PedidoEntregadoSede
    IngresoProductoGlobal "1" *-- "1..*" AporteSede
```

Cada resultado global (`ResultadoIngresosGlobales`, `ResultadoProductoEstrellaGlobal` y
`ResultadoPeoresPedidosGlobales`) incluye un `CoberturaSede[]` con una entrada por cada sede de la red.

## 5. Persistence, Messaging y Web

### 5.1 Persistence y Messaging

```mermaid
classDiagram
    direction LR
    class IRepositorioSede {
        <<interface>>
    }
    class IRepositorioEstadisticasGlobales {
        <<interface>>
    }
    class IBusMensajes {
        <<interface>>
    }
    class RepositorioSedeJson {
        -ArbolAVL inventario
        -ArbolAVL pedidos
        -ArbolAVL pendientes
        -ListaEnlazada ventas
        -ArbolAVL inventariosRemotos
        -ArbolAVL reservas
    }
    class RepositorioEstadisticasGlobalesJson {
        -ArbolAVL remotas
    }
    class ArchivoJson {
        <<static>>
        +Leer(ruta)
        +EscribirAtomico(ruta, contenido)
        +MoverARespaldo(ruta, etiqueta)
    }
    class MapeadorDtos {
        <<static>>
    }
    class CargadorSemilla {
        <<static>>
    }
    class CargadorRedJson {
        <<static>>
        +Cargar(ruta) ResultadoCargaRed
    }
    class BusRabbitMq {
        +event Conectado
        +bool HayOtraInstanciaConectada
        +IniciarAsync()
        +PublicarAsync(mensaje)
        +VerificarInstanciaUnicaAsync() bool
    }
    class OpcionesRabbitMq {
        +string Host
        +int Puerto
    }
    class SerializadorMensajes {
        <<static>>
        +Serializar(mensaje) byte[]
        +Deserializar(cuerpo) MensajeSede
    }

    RepositorioSedeJson ..|> IRepositorioSede
    RepositorioEstadisticasGlobalesJson ..|> IRepositorioEstadisticasGlobales
    BusRabbitMq ..|> IBusMensajes
    RepositorioSedeJson ..> ArchivoJson
    RepositorioSedeJson ..> MapeadorDtos
    RepositorioSedeJson ..> CargadorSemilla : si falta inventario.json
    RepositorioEstadisticasGlobalesJson ..> ArchivoJson
    CargadorRedJson ..> ArchivoJson
    CargadorRedJson ..> GrafoDistribucion : construye
    BusRabbitMq --> OpcionesRabbitMq
    BusRabbitMq ..> SerializadorMensajes
```

### 5.2 Web

```mermaid
classDiagram
    direction LR
    class Program {
        composición de dependencias
    }
    class OpcionesSede {
        +string CodigoSede
        +string DirectorioDatos
        +Cargar(configuracion, raiz)$ OpcionesSede
    }
    class ArgumentosSede {
        <<static>>
        +Traducir(args) string[]
    }
    class ServicioMensajeriaSede {
        <<BackgroundService>>
    }
    class RutasApi {
        <<static>>
        +MapearApiConviTEC()
    }
    class Endpoints {
        Sede, Inventario, Pedidos
        Entregas, Estadisticas
        EstadisticasGlobales
    }
    class ManejadorErroresApi {
        +InvokeAsync(contexto)
        +Traducir(excepcion)$ ErrorDto
    }
    class MapeadorDtos {
        <<static>>
        dominio a DTO
    }

    Program ..> ArgumentosSede
    Program ..> OpcionesSede
    Program ..> RutasApi
    Program ..> ManejadorErroresApi
    Program ..> ServicioMensajeriaSede
    RutasApi ..> Endpoints
    Endpoints ..> MapeadorDtos
    Endpoints ..> ServiciosDeCore : solo llaman servicios
    ServicioMensajeriaSede --> BusRabbitMq
    ServicioMensajeriaSede --> ProcesadorMensajesSede
    ServicioMensajeriaSede --> ServicioPedidos
    ServicioMensajeriaSede --> ServicioEntregas
```

Hay dos clases llamadas `MapeadorDtos`: una en `Persistence.Mapeo` (dominio ↔ archivos, diagrama 5.1) y otra en
`Web.Api` (dominio → API, diagrama 5.2). `ServiciosDeCore` no es una clase: representa a los servicios de la
sección 4. Los endpoints de `/api/sede` y `/api/grafo` además consultan directamente el grafo, el repositorio y el bus.

## 6. Arquitectura de despliegue

Cuatro instancias de la **misma** aplicación. Entre sedes no hay llamadas HTTP, archivos compartidos ni base de
datos: solo RabbitMQ. Cada sede lee además su copia de `data/grafo.json` y `data/seed/`.

```mermaid
flowchart TB
    subgraph LIB["Sede LIB (puerto 5101)"]
        NL["Navegador"] -->|HTTP| AL["ConviTEC.Web<br/>API + wwwroot"]
        AL --> FL[("data/LIB/*.json")]
    end
    subgraph ALA["Sede ALA (puerto 5102)"]
        NA["Navegador"] -->|HTTP| AA["ConviTEC.Web<br/>API + wwwroot"]
        AA --> FA[("data/ALA/*.json")]
    end
    subgraph MQ["RabbitMQ (puerto 5672)"]
        D{{"convitec.directo<br/>(direct)"}}
        F{{"convitec.broadcast<br/>(fanout)"}}
        QD["colas sede.CODIGO"]
        QF["colas sede.CODIGO.difusion"]
        D -->|"routing key = código"| QD
        F -->|copia a todas| QF
    end
    subgraph SJO["Sede SJO (puerto 5103)"]
        NS["Navegador"] -->|HTTP| AS["ConviTEC.Web<br/>API + wwwroot"]
        AS --> FS[("data/SJO/*.json")]
    end
    subgraph LIM["Sede LIM (puerto 5104)"]
        NM["Navegador"] -->|HTTP| AM["ConviTEC.Web<br/>API + wwwroot"]
        AM --> FM[("data/LIM/*.json")]
    end
    AL <-->|AMQP| MQ
    AA <-->|AMQP| MQ
    AS <-->|AMQP| MQ
    AM <-->|AMQP| MQ
```

Archivos de cada sede en `data/{CODIGO}/`: `inventario.json` (existencias, reservas y mensajes procesados),
`pedidos.json`, `ventas.json`, `inventario_global.json` y `estadisticas_global.json`.

## 7. Diagramas de secuencia

### 7.1 Pedido con stock de otra sede (reserva en dos fases)

Ejemplo: SJO recibe un pedido de P014, un producto que solo tiene LIM.

```mermaid
sequenceDiagram
    autonumber
    actor U as Usuario
    participant SP as SJO ServicioPedidos
    participant C as SJO CoordinadorReservas
    participant G as SJO GestorRespuestasPendientes
    participant PS as SJO ProcesadorMensajesSede
    participant MQ as RabbitMQ
    participant PL as LIM ProcesadorMensajesSede
    participant RL as LIM ParticipanteReservas

    U->>SP: POST /api/pedidos
    SP->>SP: validar, EsAlcanzable (BFS) solo del destino y PlanificadorAbastecimiento (cualquier sede con stock)
    SP->>SP: AgregarPedido (Reservando)
    SP->>C: ReservarAsync(id, asignaciones)
    Note over C: Las sedes se piden en paralelo. La parte local no usa mensajes
    C->>G: Registrar(IdMensaje, plazo de 5 s)
    C->>MQ: SolicitudReserva (directo a LIM)
    MQ->>PL: cola sede.LIM
    PL->>RL: ReservarAsync
    RL->>RL: con cerrojo: reservar copias y GuardarOperacionReserva
    RL->>MQ: ActualizacionInventario (difusión)
    RL-->>PL: RespuestaReservaCarga
    PL->>MQ: RespuestaReserva (IdCorrelacion = IdMensaje de la solicitud)
    MQ->>PS: cola sede.SJO
    PS->>G: EntregarRespuesta
    G-->>C: completa la espera

    alt Todas las sedes aceptan
        C-->>SP: Exitosa
        SP->>C: ConfirmarAsync(id, sedes)
        C->>MQ: ConfirmarReserva
        Note over C,MQ: No espera respuesta. Si no se puede publicar, el pedido queda aceptado con advertencia
        MQ->>PL: ConfirmarReserva
        PL->>RL: ConfirmarAsync: ConfirmarSalida (descuenta)
        RL->>MQ: ActualizacionInventario (difusión)
        SP->>SP: pedido.Confirmar y ActualizarPedido
        SP-->>U: 201 PendienteEntrega
    else Una sede rechaza, no responde o no hay broker
        Note over C: Se libera en las que aceptaron y en las que no respondieron
        C->>MQ: LiberarReserva
        MQ->>PL: LiberarReserva
        PL->>RL: LiberarAsync (si no había reserva, guarda una lápida)
        C-->>SP: no exitosa, con motivo
        SP->>SP: pedido.Cancelar(motivo)
        SP-->>U: 422 Cancelado
    end
```

Si LIM está apagada, la solicitud y la liberación quedan en su cola durable y en ese orden. Al volver, reserva y
enseguida libera: el efecto neto es cero.

### 7.2 Sincronización de inventario y estadísticas

```mermaid
sequenceDiagram
    autonumber
    participant S as ALA ServicioMensajeriaSede
    participant P as ALA ProcesadorMensajesSede
    participant MQ as RabbitMQ
    participant O as Otra sede (SJO)

    S->>P: bus conectado o reconectado: SincronizarAsync
    P->>MQ: ActualizacionInventario (difusión)
    P->>MQ: ActualizacionEstadisticas (difusión)
    P->>MQ: SolicitudSincronizacion (difusión)
    MQ->>O: cola sede.SJO.difusion
    O->>O: guarda la copia en inventario_global.json si no es más vieja
    O->>O: guarda la copia en estadisticas_global.json si no es más vieja
    O->>MQ: ActualizacionInventario (directo a ALA)
    O->>MQ: ActualizacionEstadisticas (directo a ALA)
    MQ->>P: cola sede.ALA
    P->>P: actualiza sus copias remotas
    S->>S: después, ServicioPedidos.RecuperarAsync

    Note over O,MQ: Después, cada cambio de inventario difunde ActualizacionInventario
    Note over O,MQ: y cada entrega que genera ventas difunde ActualizacionEstadisticas
```

Cada actualización es una **instantánea completa**: recibirla dos veces no cambia el resultado. El eco de la propia
difusión se ignora.

### 7.3 Entrega paso a paso con Dijkstra

El servidor no guarda el avance del recorrido. El navegador guarda la ubicación, el tiempo acumulado y la **salida**
(11:00 o 15:00) en `sessionStorage` y los reenvía en cada paso.

```mermaid
sequenceDiagram
    autonumber
    actor U as Navegador
    participant API as EndpointsEntregas
    participant SE as ServicioEntregas
    participant PE as PlanificadorEntregas
    participant D as Dijkstra
    participant R as IRepositorioSede
    participant ES as SincronizadorEstadisticas

    U->>API: GET /api/entregas/siguiente?desde=X&acumulado=T&salida=S
    API->>API: ElegirSalida: la indicada (hora configurada) o HorarioSalidas.ProximaSalida(ahora)
    API->>SE: CalcularSiguienteEntrega(X, T, S)
    SE->>SE: ObtenerPendientesParaSalida(S): solo pedidos creados antes de S
    SE->>PE: CalcularSiguienteEntrega (sin efectos)
    PE->>PE: agrupar pendientes por destino
    PE->>D: Calcular(grafo, X)
    D-->>PE: distancias y predecesores
    PE->>PE: descartar inalcanzables y elegir el destino más cercano
    API-->>U: parada, camino y tiempo del tramo

    U->>API: POST /api/entregas/entregar-siguiente {desde X, tiempoAcumulado T, salida S}
    API->>SE: EjecutarSiguienteEntrega(S, X, T)
    SE->>PE: CalcularSiguienteEntrega
    SE->>PE: RegistrarParada: MarcarEntregado(tramo, salida + acumulado)
    loop cada pedido de la parada
        SE->>R: ActualizarPedido
        SE->>R: RegistrarVenta
    end
    SE-->>API: ResultadoEntregas
    API->>ES: PublicarAsync (solo si hubo ventas)
    API-->>U: ubicacionFinal y tiempoTotalMinutos
    U->>U: guarda X nuevo y T nuevo y repite
```
