using System;
using System.Diagnostics.CodeAnalysis;
using ConviTEC.DataStructures.Comun;
using ConviTEC.DataStructures.Lineales;

namespace ConviTEC.DataStructures.Arboles;

/// <summary>
/// Árbol AVL (árbol binario de búsqueda auto-balanceado) que asocia claves únicas con valores.
/// <para>
/// Invariante: para todo nodo, |altura(izquierdo) - altura(derecho)| ≤ 1. Por eso la altura es
/// O(log n) y Buscar, Insertar, Eliminar y Actualizar son O(log n) en el PEOR caso.
/// </para>
/// <para>
/// <b>Política de claves duplicadas (decisión explícita):</b> las claves son únicas.
/// <list type="bullet">
/// <item><see cref="Insertar"/> RECHAZA una clave existente lanzando <see cref="ClaveDuplicadaException"/>
/// (evita sobrescribir datos por error, p. ej. dos productos con el mismo código).</item>
/// <item><see cref="IntentarInsertar"/> devuelve false ante un duplicado, sin modificar el árbol.</item>
/// <item><see cref="Actualizar"/> modifica el valor de una clave EXISTENTE (lanza
/// <see cref="ElementoNoEncontradoException"/> si no existe).</item>
/// <item><see cref="InsertarOActualizar"/> es la operación explícita de "upsert" cuando se desea sobrescribir.</item>
/// </list>
/// </para>
/// Las claves nulas se rechazan con ArgumentNullException.
/// </summary>
public sealed class ArbolAVL<TClave, TValor> where TClave : IComparable<TClave>
{
    private sealed class NodoAVL
    {
        public NodoAVL(TClave clave, TValor valor)
        {
            Clave = clave;
            Valor = valor;
            Altura = 1;
        }

        public TClave Clave;
        public TValor Valor;
        public NodoAVL? Izquierdo;
        public NodoAVL? Derecho;

        /// <summary>Altura del subárbol con raíz en este nodo (una hoja tiene altura 1).</summary>
        public int Altura;
    }

    private NodoAVL? _raiz;
    private int _conteo;

    /// <summary>Cantidad de pares clave/valor almacenados.</summary>
    public int Conteo => _conteo;

    /// <summary>Indica si el árbol no tiene elementos.</summary>
    public bool EstaVacio => _conteo == 0;

    /// <summary>Altura del árbol: 0 si está vacío, 1 si solo tiene la raíz.</summary>
    public int Altura => AlturaDe(_raiz);

    /// <summary>
    /// Inserta un nuevo par. Lanza <see cref="ClaveDuplicadaException"/> si la clave ya existe.
    /// </summary>
    public void Insertar(TClave clave, TValor valor)
    {
        if (!IntentarInsertar(clave, valor))
        {
            throw new ClaveDuplicadaException(clave!);
        }
    }

    /// <summary>
    /// Inserta un nuevo par si la clave no existe. Devuelve false (sin modificar nada) si es duplicada.
    /// </summary>
    public bool IntentarInsertar(TClave clave, TValor valor)
    {
        ValidarClave(clave);
        if (BuscarNodo(clave) is not null)
        {
            return false;
        }
        _raiz = InsertarRecursivo(_raiz, clave, valor);
        _conteo++;
        return true;
    }

    /// <summary>
    /// Inserta la clave si no existe o reemplaza su valor si ya existe.
    /// Devuelve true si se insertó un elemento nuevo y false si se actualizó uno existente.
    /// </summary>
    public bool InsertarOActualizar(TClave clave, TValor valor)
    {
        ValidarClave(clave);
        NodoAVL? existente = BuscarNodo(clave);
        if (existente is not null)
        {
            existente.Valor = valor;
            return false;
        }
        _raiz = InsertarRecursivo(_raiz, clave, valor);
        _conteo++;
        return true;
    }

    /// <summary>
    /// Reemplaza el valor asociado a una clave existente.
    /// Lanza <see cref="ElementoNoEncontradoException"/> si la clave no existe.
    /// </summary>
    public void Actualizar(TClave clave, TValor nuevoValor)
    {
        ValidarClave(clave);
        NodoAVL? nodo = BuscarNodo(clave) ?? throw ClaveNoEncontrada(clave);
        nodo.Valor = nuevoValor;
    }

    /// <summary>
    /// Devuelve el valor asociado a la clave. Lanza <see cref="ElementoNoEncontradoException"/> si no existe.
    /// </summary>
    public TValor Buscar(TClave clave)
    {
        ValidarClave(clave);
        NodoAVL nodo = BuscarNodo(clave) ?? throw ClaveNoEncontrada(clave);
        return nodo.Valor;
    }

    /// <summary>Busca sin lanzar excepciones; devuelve false si la clave no existe.</summary>
    public bool IntentarBuscar(TClave clave, [MaybeNullWhen(false)] out TValor valor)
    {
        ValidarClave(clave);
        NodoAVL? nodo = BuscarNodo(clave);
        if (nodo is null)
        {
            valor = default;
            return false;
        }
        valor = nodo.Valor;
        return true;
    }

    /// <summary>Indica si la clave existe en el árbol. O(log n).</summary>
    public bool ContieneClave(TClave clave)
    {
        ValidarClave(clave);
        return BuscarNodo(clave) is not null;
    }

    /// <summary>
    /// Elimina la clave y rebalancea el árbol. Devuelve false si la clave no existía (resultado controlado).
    /// </summary>
    public bool Eliminar(TClave clave)
    {
        ValidarClave(clave);
        bool eliminado = false;
        _raiz = EliminarRecursivo(_raiz, clave, ref eliminado);
        if (eliminado)
        {
            _conteo--;
        }
        return eliminado;
    }

    /// <summary>Elimina todos los elementos.</summary>
    public void Limpiar()
    {
        _raiz = null;
        _conteo = 0;
    }

    /// <summary>
    /// Recorrido in-orden (claves en orden ascendente). Árbol vacío produce un arreglo vacío.
    /// Implementado de forma iterativa con la <see cref="Pila{T}"/> propia.
    /// </summary>
    public ParClaveValor<TClave, TValor>[] RecorridoInOrden()
    {
        var resultado = new ParClaveValor<TClave, TValor>[_conteo];
        int indice = 0;
        RecorrerInOrden(nodo => resultado[indice++] = new ParClaveValor<TClave, TValor>(nodo.Clave, nodo.Valor));
        return resultado;
    }

    /// <summary>Claves en orden ascendente.</summary>
    public TClave[] ClavesInOrden()
    {
        var claves = new TClave[_conteo];
        int indice = 0;
        RecorrerInOrden(nodo => claves[indice++] = nodo.Clave);
        return claves;
    }

    /// <summary>Valores ordenados según su clave ascendente.</summary>
    public TValor[] ValoresInOrden()
    {
        var valores = new TValor[_conteo];
        int indice = 0;
        RecorrerInOrden(nodo => valores[indice++] = nodo.Valor);
        return valores;
    }

    /// <summary>
    /// Verifica todas las invariantes del AVL: orden de búsqueda, alturas almacenadas correctas,
    /// factor de balance en [-1, 1] y conteo consistente. Uso exclusivo de pruebas.
    /// </summary>
    internal bool VerificarInvariantes()
    {
        int nodosContados = 0;
        bool valido = VerificarNodo(_raiz, false, default!, false, default!, ref nodosContados) >= 0;
        return valido && nodosContados == _conteo;
    }

    // ------------------------------------------------------------------
    // Implementación interna
    // ------------------------------------------------------------------

    private NodoAVL? BuscarNodo(TClave clave)
    {
        NodoAVL? actual = _raiz;
        while (actual is not null)
        {
            int comparacion = clave.CompareTo(actual.Clave);
            if (comparacion == 0)
            {
                return actual;
            }
            actual = comparacion < 0 ? actual.Izquierdo : actual.Derecho;
        }
        return null;
    }

    private NodoAVL InsertarRecursivo(NodoAVL? nodo, TClave clave, TValor valor)
    {
        if (nodo is null)
        {
            return new NodoAVL(clave, valor);
        }

        int comparacion = clave.CompareTo(nodo.Clave);
        if (comparacion < 0)
        {
            nodo.Izquierdo = InsertarRecursivo(nodo.Izquierdo, clave, valor);
        }
        else if (comparacion > 0)
        {
            nodo.Derecho = InsertarRecursivo(nodo.Derecho, clave, valor);
        }
        else
        {
            // No debería ocurrir: los métodos públicos verifican antes la existencia de la clave.
            throw new ClaveDuplicadaException(clave!);
        }

        return Balancear(nodo);
    }

    private NodoAVL? EliminarRecursivo(NodoAVL? nodo, TClave clave, ref bool eliminado)
    {
        if (nodo is null)
        {
            return null; // La clave no existe en este subárbol.
        }

        int comparacion = clave.CompareTo(nodo.Clave);
        if (comparacion < 0)
        {
            nodo.Izquierdo = EliminarRecursivo(nodo.Izquierdo, clave, ref eliminado);
        }
        else if (comparacion > 0)
        {
            nodo.Derecho = EliminarRecursivo(nodo.Derecho, clave, ref eliminado);
        }
        else
        {
            eliminado = true;

            // Caso 1 y 2: cero o un hijo -> el hijo (o null) ocupa su lugar.
            if (nodo.Izquierdo is null)
            {
                return nodo.Derecho;
            }
            if (nodo.Derecho is null)
            {
                return nodo.Izquierdo;
            }

            // Caso 3: dos hijos -> se reemplaza por su sucesor in-orden (mínimo del subárbol derecho).
            NodoAVL sucesor = nodo.Derecho;
            while (sucesor.Izquierdo is not null)
            {
                sucesor = sucesor.Izquierdo;
            }
            nodo.Clave = sucesor.Clave;
            nodo.Valor = sucesor.Valor;
            nodo.Derecho = EliminarMinimo(nodo.Derecho);
        }

        return Balancear(nodo);
    }

    private NodoAVL? EliminarMinimo(NodoAVL nodo)
    {
        if (nodo.Izquierdo is null)
        {
            return nodo.Derecho;
        }
        nodo.Izquierdo = EliminarMinimo(nodo.Izquierdo);
        return Balancear(nodo);
    }

    /// <summary>
    /// Recalcula la altura del nodo y aplica la rotación necesaria (simple o doble) si está desbalanceado.
    /// Sirve tanto después de insertar como después de eliminar.
    /// </summary>
    private static NodoAVL Balancear(NodoAVL nodo)
    {
        ActualizarAltura(nodo);
        int balance = FactorBalance(nodo);

        if (balance > 1)
        {
            // Cargado a la izquierda. Caso Izquierda-Derecha: primero rotar el hijo a la izquierda.
            if (FactorBalance(nodo.Izquierdo!) < 0)
            {
                nodo.Izquierdo = RotarIzquierda(nodo.Izquierdo!);
            }
            return RotarDerecha(nodo); // Caso Izquierda-Izquierda.
        }

        if (balance < -1)
        {
            // Cargado a la derecha. Caso Derecha-Izquierda: primero rotar el hijo a la derecha.
            if (FactorBalance(nodo.Derecho!) > 0)
            {
                nodo.Derecho = RotarDerecha(nodo.Derecho!);
            }
            return RotarIzquierda(nodo); // Caso Derecha-Derecha.
        }

        return nodo;
    }

    //        y                x
    //       / \              / \
    //      x   C    ==>     A   y
    //     / \                  / \
    //    A   B                B   C
    private static NodoAVL RotarDerecha(NodoAVL y)
    {
        NodoAVL x = y.Izquierdo!;
        y.Izquierdo = x.Derecho;
        x.Derecho = y;
        ActualizarAltura(y);
        ActualizarAltura(x);
        return x;
    }

    //      x                    y
    //     / \                  / \
    //    A   y      ==>       x   C
    //       / \              / \
    //      B   C            A   B
    private static NodoAVL RotarIzquierda(NodoAVL x)
    {
        NodoAVL y = x.Derecho!;
        x.Derecho = y.Izquierdo;
        y.Izquierdo = x;
        ActualizarAltura(x);
        ActualizarAltura(y);
        return y;
    }

    private static int AlturaDe(NodoAVL? nodo) => nodo?.Altura ?? 0;

    private static int FactorBalance(NodoAVL nodo) => AlturaDe(nodo.Izquierdo) - AlturaDe(nodo.Derecho);

    private static void ActualizarAltura(NodoAVL nodo)
    {
        int izquierda = AlturaDe(nodo.Izquierdo);
        int derecha = AlturaDe(nodo.Derecho);
        nodo.Altura = 1 + (izquierda > derecha ? izquierda : derecha);
    }

    private void RecorrerInOrden(Action<NodoAVL> visitar)
    {
        var pendientes = new Pila<NodoAVL>();
        NodoAVL? actual = _raiz;
        while (actual is not null || !pendientes.EstaVacia)
        {
            while (actual is not null)
            {
                pendientes.Apilar(actual);
                actual = actual.Izquierdo;
            }
            actual = pendientes.Desapilar();
            visitar(actual);
            actual = actual.Derecho;
        }
    }

    /// <summary>Devuelve la altura del subárbol si es válido, o -1 si viola alguna invariante.</summary>
    private static int VerificarNodo(NodoAVL? nodo, bool hayMinimo, TClave minimo, bool hayMaximo, TClave maximo,
        ref int nodosContados)
    {
        if (nodo is null)
        {
            return 0;
        }
        nodosContados++;

        if ((hayMinimo && nodo.Clave.CompareTo(minimo) <= 0) || (hayMaximo && nodo.Clave.CompareTo(maximo) >= 0))
        {
            return -1; // Viola el orden de árbol de búsqueda.
        }

        int alturaIzquierda = VerificarNodo(nodo.Izquierdo, hayMinimo, minimo, true, nodo.Clave, ref nodosContados);
        int alturaDerecha = VerificarNodo(nodo.Derecho, true, nodo.Clave, hayMaximo, maximo, ref nodosContados);
        if (alturaIzquierda < 0 || alturaDerecha < 0)
        {
            return -1;
        }

        int diferencia = alturaIzquierda - alturaDerecha;
        int alturaReal = 1 + (alturaIzquierda > alturaDerecha ? alturaIzquierda : alturaDerecha);
        if (diferencia > 1 || diferencia < -1 || nodo.Altura != alturaReal)
        {
            return -1; // Desbalanceado o altura almacenada incorrecta.
        }
        return alturaReal;
    }

    private static void ValidarClave(TClave clave)
    {
        if (clave is null)
        {
            throw new ArgumentNullException(nameof(clave), "La clave no puede ser nula.");
        }
    }

    private static ElementoNoEncontradoException ClaveNoEncontrada(TClave clave) =>
        new($"No existe ningún elemento con la clave '{clave}'.");
}
