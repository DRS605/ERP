using AlxorCore.Nucleo.Dominio;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Catalogo.Dominio;

/// <summary>
/// Familia (categoría) de artículos, organizada en <b>árbol</b>: cada familia puede colgar de una
/// familia padre (<see cref="PadreId"/>), lo que permite crear <b>subfamilias</b> con la profundidad
/// que haga falta (p. ej. «Alimentación &gt; Bebidas &gt; Refrescos»). Las familias raíz no tienen
/// padre. Sustituye al antiguo texto libre del artículo por un catálogo normalizado y reutilizable
/// (evita erratas como «Servicios» vs «servicios») y sirve para elegir la cuenta contable de sus
/// artículos: con sus propias cuentas en cada empresa (<see cref="CuentaArticulo"/>) o con las reglas
/// de contabilización.
/// </summary>
public sealed class Familia : RaizAgregadoGrupo<Guid>
{
    public const int LongitudMaximaNombre = 80;
    public const int LongitudMaximaCodigo = 20;
    public const int LongitudMaximaObservaciones = 1000;
    public const int MaximoCaracteristicas = 60;

    // Constructor sin parámetros para EF Core.
    private Familia(Guid id)
        : base(id, Guid.Empty)
    {
        Nombre = null!;
    }

    private Familia(Guid id, Guid grupoId, string nombre, Guid? padreId, string? codigo, DateTimeOffset ahora)
        : base(id, grupoId)
    {
        Nombre = nombre;
        PadreId = padreId;
        Codigo = codigo;
        Activo = true;
        CreadoEn = ahora;
        ActualizadoEn = ahora;
    }

    /// <summary>Nombre visible de la familia.</summary>
    public string Nombre { get; private set; }

    /// <summary>
    /// Código de la familia: único en el grupo sin distinguir mayúsculas. Si no se indica al darla de alta, el caso de uso
    /// le asigna el siguiente libre.
    /// </summary>
    public string? Codigo { get; private set; }

    /// <summary>Familia padre de la que cuelga esta. Null = familia raíz (primer nivel).</summary>
    public Guid? PadreId { get; private set; }

    public bool Activo { get; private set; }

    /// <summary>Notas internas de la familia. Null = sin notas.</summary>
    public string? Observaciones { get; private set; }

    // --- Lo que propone a sus artículos nuevos (null = lo hereda). Sus cuentas contables son de cada empresa: ver CuentaArticulo ---

    /// <summary>
    /// IVA de venta que toman los artículos nuevos de la familia (p. ej. <c>IVA21</c>). Null = el de la familia de la que
    /// cuelga y, sin ninguno, el general de la empresa.
    /// </summary>
    public string? CodigoIvaDefecto { get; private set; }

    /// <summary>IVA de compra que toman los artículos nuevos de la familia. Null = el de la familia de la que cuelga o el de venta.</summary>
    public string? CodigoIvaCompraDefecto { get; private set; }

    public Guid? ProveedorHabitualId { get; private set; }

    /// <summary>Margen que se quiere sobre el precio de venta (%). Con el coste del artículo da el PVP que se propone en su ficha.</summary>
    public decimal? MargenObjetivo { get; private set; }

    /// <summary>Comienzo de los códigos de sus artículos: el alta sin código toma el siguiente libre con él.</summary>
    public string? PrefijoArticulos { get; private set; }

    public ClaseArticulo? Clase { get; private set; }

    public string? Unidad { get; private set; }

    public bool? ControlarStock { get; private set; }

    public SeguimientoArticulo? Seguimiento { get; private set; }

    public bool? SeVende { get; private set; }

    public bool? SeCompra { get; private set; }

    public string? CodigoIntrastat { get; private set; }

    public string? PaisOrigen { get; private set; }

    /// <inheritdoc cref="ReglasLote" path="/param[@name='VidaUtilDias']"/>
    public int? VidaUtilDias { get; private set; }

    /// <inheritdoc cref="ReglasLote" path="/param[@name='DiasMinimosVida']"/>
    public int? DiasMinimosVida { get; private set; }

    public OrdenSalidaLote? SalidaLotes { get; private set; }

    /// <summary>Comisión de venta de sus artículos (%). Null = la de la familia de la que cuelga y, sin ninguna, la general del comercial.</summary>
    public decimal? ComisionVenta { get; private set; }

    /// <summary>Lo que fija la propia familia (sin lo heredado).</summary>
    public ValoresFamilia Valores => new(CodigoIvaDefecto, CodigoIvaCompraDefecto, ProveedorHabitualId, MargenObjetivo, PrefijoArticulos, Clase, Unidad,
        ControlarStock, Seguimiento, SeVende, SeCompra, CodigoIntrastat, PaisOrigen, VidaUtilDias, DiasMinimosVida, SalidaLotes, ComisionVenta);

    /// <summary>
    /// Características que añade la familia a las de las familias de las que cuelga, en su orden. Las llevan sus artículos y los
    /// de sus subfamilias.
    /// </summary>
    public IReadOnlyList<CaracteristicaDeFamilia> Caracteristicas { get; private set; } = [];

    public DateTimeOffset CreadoEn { get; private set; }

    public DateTimeOffset ActualizadoEn { get; private set; }

    /// <summary>Fija las características que añade la familia. Una repetida cuenta una vez.</summary>
    public Resultado EstablecerCaracteristicas(IReadOnlyList<CaracteristicaDeFamilia>? caracteristicas, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        var lista = (caracteristicas ?? []).DistinctBy(c => c.CaracteristicaId).ToList();
        if (lista.Count > MaximoCaracteristicas)
        {
            return Resultado.Fallo(Error.Validacion("familia.demasiadas_caracteristicas", $"Una familia admite {MaximoCaracteristicas} características."));
        }

        if (!lista.SequenceEqual(Caracteristicas))
        {
            Caracteristicas = lista;
            ActualizadoEn = reloj.AhoraUtc;
        }

        return Resultado.Ok();
    }

    /// <summary>Fija lo que propone la familia a sus artículos nuevos (todo opcional). Si algo no vale, no cambia nada.</summary>
    public Resultado EstablecerValores(ValoresFamilia valores, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(valores);
        ArgumentNullException.ThrowIfNull(reloj);
        var r = valores.Normalizar();
        if (r.EsFallo)
        {
            return Resultado.Fallo(r.Error);
        }

        var v = r.Valor;
        CodigoIvaDefecto = v.CodigoIva;
        CodigoIvaCompraDefecto = v.CodigoIvaCompra;
        ProveedorHabitualId = v.ProveedorHabitualId;
        MargenObjetivo = v.MargenObjetivo;
        PrefijoArticulos = v.PrefijoArticulos;
        Clase = v.Clase;
        Unidad = v.Unidad;
        ControlarStock = v.ControlarStock;
        Seguimiento = v.Seguimiento;
        SeVende = v.SeVende;
        SeCompra = v.SeCompra;
        CodigoIntrastat = v.CodigoIntrastat;
        PaisOrigen = v.PaisOrigen;
        VidaUtilDias = v.VidaUtilDias;
        DiasMinimosVida = v.DiasMinimosVida;
        SalidaLotes = v.SalidaLotes;
        ComisionVenta = v.ComisionVenta;
        ActualizadoEn = reloj.AhoraUtc;
        return Resultado.Ok();
    }

    /// <summary>Cambia la unidad que propone por otra del maestro (si se renombra o se unifica).</summary>
    public void CambiarUnidad(string? unidad, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        Unidad = string.IsNullOrWhiteSpace(unidad) ? null : unidad.Trim();
        ActualizadoEn = reloj.AhoraUtc;
    }

    public static Resultado<Familia> Crear(Guid grupoId, string? nombre, Guid? padreId, string? codigo, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);

        var error = Validar(ref nombre, ref codigo);
        if (error is not null)
        {
            return Resultado.Fallo<Familia>(error);
        }

        return Resultado.Ok(new Familia(Guid.NewGuid(), grupoId, nombre!, padreId, codigo, reloj.AhoraUtc));
    }

    /// <summary>Cambia el nombre, el código (sin código conserva el que tiene) y las notas.</summary>
    public Resultado Actualizar(string? nombre, string? codigo, string? observaciones, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);

        var error = Validar(ref nombre, ref codigo);
        if (error is not null)
        {
            return Resultado.Fallo(error);
        }

        var notas = string.IsNullOrWhiteSpace(observaciones) ? null : observaciones.Trim();
        if (notas is { Length: > LongitudMaximaObservaciones })
        {
            return Resultado.Fallo(Error.Validacion("familia.observaciones_largas", $"Las notas admiten {LongitudMaximaObservaciones} caracteres como máximo."));
        }

        Nombre = nombre!;
        Codigo = codigo ?? Codigo;
        Observaciones = notas;
        ActualizadoEn = reloj.AhoraUtc;
        return Resultado.Ok();
    }

    /// <summary>
    /// Mueve la familia bajo otra (o a la raíz si <paramref name="nuevoPadreId"/> es null). La
    /// comprobación de ciclos (no colgar una familia de sí misma o de un descendiente) la hace el
    /// caso de uso, que conoce el árbol completo.
    /// </summary>
    public Resultado Reubicar(Guid? nuevoPadreId, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);

        if (nuevoPadreId == Id)
        {
            return Resultado.Fallo(Error.Validacion("familia.padre_si_misma", "Una familia no puede ser su propio padre."));
        }

        PadreId = nuevoPadreId;
        ActualizadoEn = reloj.AhoraUtc;
        return Resultado.Ok();
    }

    public void Activar(IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        Activo = true;
        ActualizadoEn = reloj.AhoraUtc;
    }

    public void Desactivar(IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        Activo = false;
        ActualizadoEn = reloj.AhoraUtc;
    }

    private static Error? Validar(ref string? nombre, ref string? codigo)
    {
        nombre = string.IsNullOrWhiteSpace(nombre) ? null : nombre.Trim();
        if (nombre is null)
        {
            return Error.Validacion("familia.nombre_vacio", "La familia necesita un nombre.");
        }

        if (nombre.Length > LongitudMaximaNombre)
        {
            return Error.Validacion("familia.nombre_largo", $"El nombre no puede superar {LongitudMaximaNombre} caracteres.");
        }

        codigo = string.IsNullOrWhiteSpace(codigo) ? null : codigo.Trim();
        if (codigo is not null && codigo.Length > LongitudMaximaCodigo)
        {
            return Error.Validacion("familia.codigo_largo", $"El código no puede superar {LongitudMaximaCodigo} caracteres.");
        }

        if (codigo is not null && codigo.Any(char.IsControl))
        {
            return Error.Validacion("familia.codigo_no_valido", "El código no puede tener saltos de línea ni tabuladores.");
        }

        return null;
    }
}
