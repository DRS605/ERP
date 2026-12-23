using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Dominio;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Terceros.Dominio;

/// <summary>Clase de comercial: de la casa (empleado) o agente externo que cobra comisión y la factura.</summary>
public enum TipoComercial
{
    /// <summary>Vendedor de la casa: empleado; su comisión es un informe (la nómina queda fuera del ERP).</summary>
    Vendedor = 1,

    /// <summary>Agente externo (comisionista): factura sus comisiones como acreedor, con su IVA y su retención.</summary>
    Agente = 2,
}

/// <summary>Cuándo gana un comercial su comisión (lo que entra en sus liquidaciones).</summary>
public enum DevengoComision
{
    /// <summary>Al facturar: toda la comisión de la factura en cuanto se emite.</summary>
    AlFacturar = 1,

    /// <summary>Al cobrar: en proporción a lo cobrado de cada factura.</summary>
    AlCobrar = 2,
}

/// <summary>Datos de la ficha de un comercial (todo menos el código y las comisiones particulares).</summary>
public sealed record DatosFichaComercial(
    string? Nombre,
    string? NifFiscal,
    TipoComercial Tipo,
    string? Email,
    Direccion Direccion,
    decimal ComisionPorcentaje,
    Guid? ResponsableId,
    Guid? ProveedorId,
    string? Observaciones,
    DevengoComision Devengo = DevengoComision.AlFacturar);

/// <summary>Comisión particular pactada con un comercial para un cliente, una familia de artículos o los dos.</summary>
public sealed record DatosComisionComercial(Guid? ClienteId, Guid? FamiliaId, decimal Porcentaje);

/// <summary>
/// Comisión particular de un comercial (VendedorComisiones de Hispatec): para un cliente, para una familia de
/// artículos (y sus subfamilias) o para un cliente en una familia. Gana la más concreta.
/// </summary>
public sealed class ComisionComercial
{
    private ComisionComercial()
    {
    }

    internal ComisionComercial(Guid id, Guid? clienteId, Guid? familiaId, decimal porcentaje)
    {
        Id = id;
        ClienteId = clienteId;
        FamiliaId = familiaId;
        Porcentaje = porcentaje;
    }

    public Guid Id { get; private set; }

    public Guid? ClienteId { get; private set; }

    public Guid? FamiliaId { get; private set; }

    public decimal Porcentaje { get; private set; }
}

/// <summary>De dónde sale el porcentaje de comisión de una venta.</summary>
public enum OrigenComision
{
    /// <summary>La comisión general del comercial.</summary>
    General = 0,

    /// <summary>Una particular para la familia del artículo (o una familia superior).</summary>
    Familia = 1,

    /// <summary>Una particular para el cliente.</summary>
    Cliente = 2,

    /// <summary>Una particular para el cliente en la familia del artículo.</summary>
    ClienteYFamilia = 3,

    /// <summary>La que tiene puesta el artículo (o su familia) para cualquier comercial.</summary>
    Articulo = 4,
}

/// <summary>Porcentaje de comisión que corresponde a una venta y la regla de la que sale.</summary>
public readonly record struct ComisionAplicable(decimal Porcentaje, OrigenComision Origen);

/// <summary>
/// <b>Comercial</b> (vendedor o agente) del grupo. Es un rol de un <see cref="Sujeto"/>: su NIF, teléfonos, emails y
/// direcciones son los del sujeto, como en clientes y proveedores. Atiende a los clientes que lo tienen asignado,
/// cobra una comisión general sobre la base de sus ventas y puede tener comisiones particulares por cliente y familia.
/// Puede depender de otro comercial (su responsable o jefe de ventas). Si es un agente que factura sus comisiones, se
/// enlaza con su ficha de acreedor (el proveedor que las factura).
/// </summary>
public sealed class Comercial : RaizAgregadoGrupo<Guid>, IRolDeSujeto
{
    public const int LongitudMaximaNombre = 120;
    public const int LongitudMaximaCodigo = 12;
    public const int LongitudMaximaNif = 25;
    public const int LongitudMaximaObservaciones = 2000;
    public const decimal ComisionMaxima = 100m;
    public const int MaximoComisiones = 500;

    private readonly List<ComisionComercial> _comisiones = [];

    private Comercial(Guid id)
        : base(id, Guid.Empty)
    {
        Nombre = null!;
        Direccion = Direccion.Vacia;
    }

    private Comercial(Guid id, Guid grupoId, DateTimeOffset ahora)
        : base(id, grupoId)
    {
        Nombre = null!;
        Direccion = Direccion.Vacia;
        Tipo = TipoComercial.Vendedor;
        Devengo = DevengoComision.AlFacturar;
        Activo = true;
        CreadoEn = ahora;
        ActualizadoEn = ahora;
    }

    /// <summary>Código del comercial (numérico, como los de clientes y proveedores).</summary>
    public string? Codigo { get; private set; }

    /// <summary>Nombre y apellidos o razón social (la del sujeto).</summary>
    public string Nombre { get; private set; }

    /// <summary>NIF (el del sujeto).</summary>
    public string? NifFiscal { get; private set; }

    /// <summary>Sujeto del que es rol (su identidad, contacto, direcciones y bancos).</summary>
    public Guid? SujetoId { get; private set; }

    public TipoComercial Tipo { get; private set; }

    /// <summary>Email de la ficha (al que se le envían sus liquidaciones).</summary>
    public string? Email { get; private set; }

    /// <summary>Domicilio del comercial.</summary>
    public Direccion Direccion { get; private set; }

    /// <summary>Comisión general (0–100 %) sobre la base de las ventas de sus clientes.</summary>
    public decimal ComisionPorcentaje { get; private set; }

    /// <summary>Cuándo gana la comisión: al facturar o al cobrar (lo que se le liquida).</summary>
    public DevengoComision Devengo { get; private set; }

    /// <summary>Comercial del que depende (jefe de ventas, supervisor de zona). Null = no depende de nadie.</summary>
    public Guid? ResponsableId { get; private set; }

    /// <summary>Ficha de acreedor con la que factura sus comisiones (solo agentes).</summary>
    public Guid? ProveedorId { get; private set; }

    public string? Observaciones { get; private set; }

    public bool Activo { get; private set; }

    public DateTimeOffset? FechaBaja { get; private set; }

    public DateTimeOffset CreadoEn { get; private set; }

    public DateTimeOffset ActualizadoEn { get; private set; }

    /// <summary>Comisiones particulares por cliente y familia.</summary>
    public IReadOnlyList<ComisionComercial> Comisiones => _comisiones;

    public static Resultado<Comercial> Crear(Guid grupoId, DatosFichaComercial datos, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        var comercial = new Comercial(Guid.NewGuid(), grupoId, reloj.AhoraUtc);
        var r = comercial.Actualizar(datos, reloj);
        return r.EsFallo ? Resultado.Fallo<Comercial>(r.Error) : Resultado.Ok(comercial);
    }

    /// <summary>Fija los datos de la ficha. Si alguno no es válido no cambia nada.</summary>
    public Resultado Actualizar(DatosFichaComercial datos, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(datos);
        ArgumentNullException.ThrowIfNull(reloj);

        if (string.IsNullOrWhiteSpace(datos.Nombre))
        {
            return Resultado.Fallo(Error.Validacion("comercial.nombre_vacio", "Indica el nombre y apellidos o la razón social del comercial."));
        }

        if (datos.Nombre.Trim().Length > LongitudMaximaNombre)
        {
            return Resultado.Fallo(Error.Validacion("comercial.nombre_largo", $"El nombre del comercial no puede pasar de {LongitudMaximaNombre} caracteres."));
        }

        if (!Enum.IsDefined(datos.Tipo))
        {
            return Resultado.Fallo(Error.Validacion("comercial.tipo_invalido", "El comercial es un vendedor de la casa o un agente externo."));
        }

        if (datos.ComisionPorcentaje is < 0m or > ComisionMaxima)
        {
            return Resultado.Fallo(Error.Validacion("comercial.comision_invalida", "La comisión debe estar entre 0 y 100 %."));
        }

        if (!Enum.IsDefined(datos.Devengo))
        {
            return Resultado.Fallo(Error.Validacion("comercial.devengo_invalido", "La comisión se gana al facturar o al cobrar."));
        }

        if (datos.ResponsableId is { } resp && resp == Id)
        {
            return Resultado.Fallo(Error.Validacion("comercial.responsable_propio", "Un comercial no puede ser su propio responsable."));
        }

        if (datos.ProveedorId is not null && datos.Tipo != TipoComercial.Agente)
        {
            return Resultado.Fallo(Error.Validacion("comercial.acreedor_sin_agente",
                "Solo un agente externo factura sus comisiones: un vendedor de la casa no tiene ficha de acreedor."));
        }

        var observaciones = Texto(datos.Observaciones);
        if (observaciones is { Length: > LongitudMaximaObservaciones })
        {
            return Resultado.Fallo(Error.Validacion("comercial.observaciones_largas", $"Las observaciones no pueden pasar de {LongitudMaximaObservaciones} caracteres."));
        }

        var nif = Texto(datos.NifFiscal)?.ToUpperInvariant();
        if (nif is { Length: > LongitudMaximaNif })
        {
            return Resultado.Fallo(Error.Validacion("comercial.nif_largo", "El NIF es demasiado largo."));
        }

        Nombre = datos.Nombre.Trim();
        NifFiscal = nif;
        Tipo = datos.Tipo;
        Email = Texto(datos.Email);
        Direccion = datos.Direccion ?? Direccion.Vacia;
        ComisionPorcentaje = datos.ComisionPorcentaje;
        Devengo = datos.Devengo;
        ResponsableId = datos.ResponsableId is { } r && r != Guid.Empty ? r : null;
        ProveedorId = datos.ProveedorId is { } p && p != Guid.Empty ? p : null;
        Observaciones = observaciones is null ? null : datos.Observaciones;
        ActualizadoEn = reloj.AhoraUtc;
        return Resultado.Ok();
    }

    /// <summary>Fija el código (ya normalizado y comprobado que no se repite).</summary>
    public void EstablecerCodigo(string? codigo)
    {
        var limpio = Texto(codigo);
        Codigo = limpio is { Length: > LongitudMaximaCodigo } ? limpio[..LongitudMaximaCodigo] : limpio;
    }

    /// <summary>
    /// Sustituye las comisiones particulares. Cada una es para un cliente, una familia o los dos, de 0 a 100 %, y no
    /// puede haber dos para lo mismo.
    /// </summary>
    public Resultado EstablecerComisiones(IReadOnlyList<DatosComisionComercial>? comisiones, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        var lista = comisiones ?? [];
        if (lista.Count > MaximoComisiones)
        {
            return Resultado.Fallo(Error.Validacion("comercial.demasiadas_comisiones", $"Un comercial puede tener como mucho {MaximoComisiones} comisiones particulares."));
        }

        var vistas = new HashSet<(Guid?, Guid?)>();
        var nuevas = new List<ComisionComercial>();
        for (var i = 0; i < lista.Count; i++)
        {
            var c = lista[i];
            var cliente = c.ClienteId is { } ci && ci != Guid.Empty ? ci : (Guid?)null;
            var familia = c.FamiliaId is { } fi && fi != Guid.Empty ? fi : (Guid?)null;
            if (cliente is null && familia is null)
            {
                return Resultado.Fallo(Error.Validacion("comercial.comision_sin_ambito",
                    $"Comisión particular {i + 1}: indica el cliente, la familia o los dos (la general va en Datos)."));
            }

            if (c.Porcentaje is < 0m or > ComisionMaxima)
            {
                return Resultado.Fallo(Error.Validacion("comercial.comision_invalida", $"Comisión particular {i + 1}: el porcentaje va de 0 a 100 %."));
            }

            if (!vistas.Add((cliente, familia)))
            {
                return Resultado.Fallo(Error.Validacion("comercial.comision_repetida",
                    $"Comisión particular {i + 1}: ya hay otra para el mismo cliente y familia."));
            }

            nuevas.Add(new ComisionComercial(Guid.NewGuid(), cliente, familia, Math.Round(c.Porcentaje, 2, MidpointRounding.AwayFromZero)));
        }

        _comisiones.Clear();
        _comisiones.AddRange(nuevas);
        ActualizadoEn = reloj.AhoraUtc;
        return Resultado.Ok();
    }

    /// <summary>Quita las comisiones particulares de un cliente (cuando el cliente se elimina).</summary>
    public bool QuitarComisionesDeCliente(Guid clienteId, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        var quitadas = _comisiones.RemoveAll(c => c.ClienteId == clienteId);
        if (quitadas > 0)
        {
            ActualizadoEn = reloj.AhoraUtc;
        }

        return quitadas > 0;
    }

    /// <summary>
    /// Comisión de una venta a un cliente de un artículo de una familia. <paramref name="familias"/> es la familia del
    /// artículo seguida de sus familias superiores (la más cercana primero; vacía si el artículo no tiene familia).
    /// Gana la regla más concreta: cliente y familia, cliente, familia y, si no hay ninguna pactada con él, la que tenga el
    /// artículo (<paramref name="delArticulo"/>, suya o de su familia) y al final la general. Entre dos reglas de familia gana la
    /// de la familia más cercana al artículo.
    /// </summary>
    public ComisionAplicable ComisionPara(Guid? clienteId, IReadOnlyList<Guid> familias, decimal? delArticulo = null)
    {
        ArgumentNullException.ThrowIfNull(familias);
        ComisionComercial? mejor = null;
        var mejorRango = -1;
        var mejorProfundidad = int.MaxValue;
        foreach (var c in _comisiones)
        {
            if (c.ClienteId is { } cli && cli != clienteId)
            {
                continue;
            }

            var profundidad = 0;
            if (c.FamiliaId is { } fam)
            {
                profundidad = IndiceDe(familias, fam);
                if (profundidad < 0)
                {
                    continue;
                }
            }

            var rango = (c.ClienteId is not null ? 2 : 0) + (c.FamiliaId is not null ? 1 : 0);
            if (rango > mejorRango || (rango == mejorRango && profundidad < mejorProfundidad))
            {
                mejor = c;
                mejorRango = rango;
                mejorProfundidad = profundidad;
            }
        }

        return mejor is null
            ? delArticulo is { } suya ? new ComisionAplicable(suya, OrigenComision.Articulo) : new ComisionAplicable(ComisionPorcentaje, OrigenComision.General)
            : new ComisionAplicable(mejor.Porcentaje, (OrigenComision)mejorRango);
    }

    /// <summary>Da de baja al comercial: deja de ofrecerse en los documentos nuevos y conserva su histórico.</summary>
    public void Desactivar(IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        if (!Activo)
        {
            return;
        }

        Activo = false;
        FechaBaja = reloj.AhoraUtc;
        ActualizadoEn = reloj.AhoraUtc;
    }

    /// <summary>Vuelve a dar de alta a un comercial dado de baja.</summary>
    public void Reactivar(IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        Activo = true;
        FechaBaja = null;
        ActualizadoEn = reloj.AhoraUtc;
    }

    public void CambiarIdentidad(string nombre, string? nifFiscal, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        if (string.IsNullOrWhiteSpace(nombre))
        {
            return;
        }

        var limpio = nombre.Trim();
        Nombre = limpio.Length > LongitudMaximaNombre ? limpio[..LongitudMaximaNombre] : limpio;
        var nif = Texto(nifFiscal)?.ToUpperInvariant();
        NifFiscal = nif is { Length: > LongitudMaximaNif } ? nif[..LongitudMaximaNif] : nif;
        ActualizadoEn = reloj.AhoraUtc;
    }

    public void VincularSujeto(Guid? sujetoId) => SujetoId = sujetoId is { } s && s != Guid.Empty ? s : null;

    private static int IndiceDe(IReadOnlyList<Guid> lista, Guid valor)
    {
        for (var i = 0; i < lista.Count; i++)
        {
            if (lista[i] == valor)
            {
                return i;
            }
        }

        return -1;
    }

    private static string? Texto(string? valor) => string.IsNullOrWhiteSpace(valor) ? null : valor.Trim();
}
