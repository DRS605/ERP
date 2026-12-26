using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Dominio;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Facturacion.Dominio;

/// <summary>Ámbito de aplicación de un cargo/abono por defecto (cascada hacia el cliente de la factura).</summary>
public enum AmbitoCargoAbono
{
    /// <summary>Se aplica a todas las facturas de la empresa.</summary>
    Global = 0,

    /// <summary>Solo a las facturas de clientes de un <b>tipo</b> concreto (p. ej. «Minorista»).</summary>
    TipoCliente = 1,

    /// <summary>Solo a las facturas de un <b>cliente</b> concreto.</summary>
    Cliente = 2,

    /// <summary>Nunca sola: está guardado para elegirlo al hacer un documento.</summary>
    AMano = 3,
}

/// <summary>
/// <b>Cargo o abono por defecto</b> de la empresa: el que se <b>aplica solo</b> a las ventas, salvo que se omita (recargo financiero,
/// gastos de gestión, ecotasa, transporte propio…). Los que van aparte se añaden al facturar; los que entran en el precio o en el
/// coste, en el documento en el que se escribe la línea (presupuesto, pedido, albarán o factura), y ya no se vuelven a aplicar en
/// los siguientes. Su <see cref="Ambito"/> decide a quién alcanza: a todos los clientes, a los de un tipo, a uno o a ninguno, si solo se
/// guarda para elegirlo a mano. Es de la empresa.
/// </summary>
public sealed class CargoAbonoDefecto : RaizAgregadoEmpresa<Guid>
{
    public const int LongitudTipoCliente = 80;

    private CargoAbonoDefecto(Guid id)
        : base(id, Guid.Empty)
    {
        Concepto = null!;
        CodigoIva = null!;
    }

    private CargoAbonoDefecto(Guid id, Guid empresaId, DatosCargo datos, int orden, AmbitoCargoAbono ambito, string? tipoClienteDestino, Guid? clienteDestinoId, ArticulosDeConcepto articulos, DateTimeOffset ahora)
        : base(id, empresaId)
    {
        Concepto = null!;
        CodigoIva = null!;
        Tomar(datos);
        Orden = orden;
        Ambito = ambito;
        TipoClienteDestino = tipoClienteDestino;
        ClienteDestinoId = clienteDestinoId;
        (ProductoId, FamiliaId) = articulos;
        Activo = true;
        CreadoEn = ahora;
        ActualizadoEn = ahora;
    }

    /// <summary>Lo que dice su línea en la factura, si va aparte.</summary>
    public string Concepto { get; private set; }

    /// <summary>Cómo se llama en los otros idiomas de los documentos, por código de idioma.</summary>
    public IReadOnlyDictionary<string, string> ConceptoEnIdiomas { get; private set; } = Traducciones.Ninguna;

    public Resultado EstablecerConceptoEnIdiomas(IReadOnlyDictionary<string, string?>? conceptos)
    {
        var leidos = Traducciones.Leer(conceptos, DatosCargo.LongitudConcepto);
        if (leidos.EsFallo)
        {
            return Resultado.Fallo(leidos.Error);
        }

        ConceptoEnIdiomas = leidos.Valor;
        return Resultado.Ok();
    }

    /// <summary>El importe, el tanto por ciento o lo que se cobra por cada kilo, unidad, bulto o palé. Nunca negativo: el signo lo da <see cref="EsAbono"/>.</summary>
    public decimal Valor { get; private set; }

    /// <summary>El de su línea, si va aparte. En blanco, en uno que se limita a un artículo o a una familia: el de la línea en la que entre.</summary>
    public string CodigoIva { get; private set; }

    public CalculoCargo Calculo { get; private set; }

    public DestinoCargo Destino { get; private set; }

    public RepartoCargo Reparto { get; private set; }

    public BaseCargo Base { get; private set; }

    /// <summary>Si es <c>true</c>, resta (abono/descuento); si no, suma (cargo/recargo).</summary>
    public bool EsAbono { get; private set; }

    /// <summary>Se aplica a las ventas que se hagan. Si no, se guarda para más adelante.</summary>
    public bool Activo { get; private set; }

    /// <summary>Orden de aplicación (menor primero).</summary>
    public int Orden { get; private set; }

    /// <summary>Ámbito de aplicación: a toda la empresa, a un tipo de cliente o a un cliente concreto.</summary>
    public AmbitoCargoAbono Ambito { get; private set; }

    /// <summary>Tipo de cliente destino (solo si <see cref="Ambito"/> es <see cref="AmbitoCargoAbono.TipoCliente"/>).</summary>
    public string? TipoClienteDestino { get; private set; }

    /// <summary>Cliente destino (solo si <see cref="Ambito"/> es <see cref="AmbitoCargoAbono.Cliente"/>).</summary>
    public Guid? ClienteDestinoId { get; private set; }

    /// <summary>El artículo al que se limita. Null = a ninguno.</summary>
    public Guid? ProductoId { get; private set; }

    /// <summary>La familia a la que se limita, con sus subfamilias. Null = a ninguna.</summary>
    public Guid? FamiliaId { get; private set; }

    /// <summary>Con un artículo o una familia, entra en cada una de sus líneas; sin ellos, es de todo el documento.</summary>
    public ArticulosDeConcepto Articulos => new(ProductoId, FamiliaId);

    public DateTimeOffset CreadoEn { get; private set; }

    public DateTimeOffset ActualizadoEn { get; private set; }

    /// <summary>La de su línea en la factura, si va aparte. Null = la que digan las reglas de contabilización.</summary>
    public string? CuentaContable { get; private set; }

    /// <summary>El proveedor al que se lo paga la empresa.</summary>
    public Guid? AcreedorId { get; private set; }

    public string? AcreedorNombre { get; private set; }

    /// <summary>No cuenta para la comisión del comercial.</summary>
    public bool SinComision { get; private set; }

    private void Tomar(DatosCargo datos)
    {
        (Concepto, Valor, CodigoIva, Calculo, EsAbono, Destino, Reparto, Base, _) = datos;
        (CuentaContable, AcreedorId, AcreedorNombre, SinComision) = (datos.Detalle.Cuenta, datos.Detalle.Acreedor?.Id, datos.Detalle.Acreedor?.Nombre, datos.Detalle.SinComision);
    }

    /// <summary>Uno guardado para elegirlo a mano no es, en el documento, de los que la empresa aplica siempre.</summary>
    public DatosCargo Datos() => new(Concepto, Valor, CodigoIva, Calculo, EsAbono, Destino, Reparto, Base, PorDefecto: Ambito != AmbitoCargoAbono.AMano)
    {
        Detalle = new DetalleCargo(CuentaContable, AcreedorId is { } id ? new AcreedorCargo(id, AcreedorNombre ?? string.Empty) : null, SinComision),
    };

    /// <summary>¿Alcanza a este cliente, que es de este tipo?</summary>
    public bool AplicaA(Guid clienteId, string? tipoCliente) => Ambito switch
    {
        AmbitoCargoAbono.Global => true,
        AmbitoCargoAbono.Cliente => ClienteDestinoId == clienteId,
        AmbitoCargoAbono.TipoCliente => !string.IsNullOrWhiteSpace(tipoCliente)
            && string.Equals(tipoCliente.Trim(), TipoClienteDestino, StringComparison.OrdinalIgnoreCase),
        _ => false,
    };

    /// <param name="articulos">A los que se limita. Null = a ninguno.</param>
    public static Resultado<CargoAbonoDefecto> Crear(Guid empresaId, DatosCargo datos, int orden, AmbitoCargoAbono ambito, string? tipoClienteDestino, Guid? clienteDestinoId, IReloj reloj, ArticulosDeConcepto? articulos = null)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        ArgumentNullException.ThrowIfNull(datos);
        var ambitoVal = ValidarAmbito(ambito, tipoClienteDestino, clienteDestinoId);
        if (ambitoVal.EsFallo)
        {
            return Resultado.Fallo<CargoAbonoDefecto>(ambitoVal.Error);
        }

        var suyos = ArticulosDeConcepto.Crear(articulos?.ProductoId, articulos?.FamiliaId, datos, aPeticion: ambito == AmbitoCargoAbono.AMano);
        return suyos.EsFallo ? Resultado.Fallo<CargoAbonoDefecto>(suyos.Error)
            : Resultado.Ok(new CargoAbonoDefecto(Guid.NewGuid(), empresaId, datos, orden, ambito, ambitoVal.Valor.TipoCliente, ambitoVal.Valor.ClienteId, suyos.Valor, reloj.AhoraUtc));
    }

    /// <summary>Actualiza los datos del cargo/abono.</summary>
    /// <param name="articulos">A los que se limita. Null = a ninguno.</param>
    public Resultado Actualizar(DatosCargo datos, int orden, AmbitoCargoAbono ambito, string? tipoClienteDestino, Guid? clienteDestinoId, IReloj reloj, ArticulosDeConcepto? articulos = null)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        ArgumentNullException.ThrowIfNull(datos);
        var ambitoVal = ValidarAmbito(ambito, tipoClienteDestino, clienteDestinoId);
        if (ambitoVal.EsFallo)
        {
            return Resultado.Fallo(ambitoVal.Error);
        }

        var suyos = ArticulosDeConcepto.Crear(articulos?.ProductoId, articulos?.FamiliaId, datos, aPeticion: ambito == AmbitoCargoAbono.AMano);
        if (suyos.EsFallo)
        {
            return Resultado.Fallo(suyos.Error);
        }

        Tomar(datos);
        (ProductoId, FamiliaId) = suyos.Valor;
        Orden = orden;
        Ambito = ambito;
        TipoClienteDestino = ambitoVal.Valor.TipoCliente;
        ClienteDestinoId = ambitoVal.Valor.ClienteId;
        ActualizadoEn = reloj.AhoraUtc;
        return Resultado.Ok();
    }

    /// <summary>Normaliza y valida el ámbito: el destino debe estar presente y coherente con el ámbito.</summary>
    private static Resultado<(string? TipoCliente, Guid? ClienteId)> ValidarAmbito(AmbitoCargoAbono ambito, string? tipoClienteDestino, Guid? clienteDestinoId)
    {
        switch (ambito)
        {
            case AmbitoCargoAbono.Global or AmbitoCargoAbono.AMano:
                return Resultado.Ok<(string?, Guid?)>((null, null));
            case AmbitoCargoAbono.TipoCliente:
                var t = (tipoClienteDestino ?? string.Empty).Trim();
                if (t.Length == 0)
                {
                    return Resultado.Fallo<(string?, Guid?)>(Error.Validacion("cargo.tipo_cliente_obligatorio", "Indica el tipo de cliente."));
                }

                if (t.Length > LongitudTipoCliente)
                {
                    t = t[..LongitudTipoCliente];
                }

                return Resultado.Ok<(string?, Guid?)>((t, null));
            case AmbitoCargoAbono.Cliente:
                if (clienteDestinoId is not { } cid || cid == Guid.Empty)
                {
                    return Resultado.Fallo<(string?, Guid?)>(Error.Validacion("cargo.cliente_obligatorio", "Indica el cliente."));
                }

                return Resultado.Ok<(string?, Guid?)>((null, cid));
            default:
                return Resultado.Fallo<(string?, Guid?)>(Error.Validacion("cargo.ambito_invalido", "Ámbito de aplicación no válido."));
        }
    }

    /// <summary>Activa o desactiva el cargo/abono (sin borrarlo).</summary>
    public void Activar(bool activo, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        Activo = activo;
        ActualizadoEn = reloj.AhoraUtc;
    }
}
