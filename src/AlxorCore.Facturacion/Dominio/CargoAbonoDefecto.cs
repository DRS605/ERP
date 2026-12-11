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
}

/// <summary>
/// <b>Cargo o abono por defecto</b> de la empresa: un recargo o descuento de documento (p. ej. recargo
/// financiero, gastos de gestión, ecotasa, descuento comercial) que se <b>aplica automáticamente</b> a las
/// facturas de venta, salvo que se omita expresamente. Un porcentaje se calcula sobre el neto de las líneas;
/// un abono resta. Su <see cref="Ambito"/> decide a qué facturas alcanza: a todas (global), a las de un
/// tipo de cliente o a las de un cliente concreto. Pertenece a la empresa.
/// </summary>
public sealed class CargoAbonoDefecto : RaizAgregadoEmpresa<Guid>
{
    public const int LongitudConcepto = 100;
    public const int LongitudTipoCliente = 80;

    private CargoAbonoDefecto(Guid id)
        : base(id, Guid.Empty)
    {
        Concepto = null!;
        CodigoIva = null!;
    }

    private CargoAbonoDefecto(Guid id, Guid empresaId, string concepto, decimal valor, string codigoIva, bool porcentaje, bool esAbono, int orden, AmbitoCargoAbono ambito, string? tipoClienteDestino, Guid? clienteDestinoId, DateTimeOffset ahora)
        : base(id, empresaId)
    {
        Concepto = concepto;
        Valor = valor;
        CodigoIva = codigoIva;
        Porcentaje = porcentaje;
        EsAbono = esAbono;
        Orden = orden;
        Ambito = ambito;
        TipoClienteDestino = tipoClienteDestino;
        ClienteDestinoId = clienteDestinoId;
        Activo = true;
        CreadoEn = ahora;
        ActualizadoEn = ahora;
    }

    /// <summary>Descripción que aparecerá como línea en la factura.</summary>
    public string Concepto { get; private set; }

    /// <summary>Valor: importe fijo o porcentaje (según <see cref="Porcentaje"/>). Siempre ≥ 0; el signo lo da <see cref="EsAbono"/>.</summary>
    public decimal Valor { get; private set; }

    /// <summary>Código de IVA que se aplica a la línea del cargo/abono.</summary>
    public string CodigoIva { get; private set; }

    /// <summary>Si es <c>true</c>, <see cref="Valor"/> es un porcentaje sobre el neto de las líneas de producto.</summary>
    public bool Porcentaje { get; private set; }

    /// <summary>Si es <c>true</c>, resta (abono/descuento); si no, suma (cargo/recargo).</summary>
    public bool EsAbono { get; private set; }

    /// <summary>Si está activo, se aplica automáticamente al facturar.</summary>
    public bool Activo { get; private set; }

    /// <summary>Orden de aplicación (menor primero).</summary>
    public int Orden { get; private set; }

    /// <summary>Ámbito de aplicación: a toda la empresa, a un tipo de cliente o a un cliente concreto.</summary>
    public AmbitoCargoAbono Ambito { get; private set; }

    /// <summary>Tipo de cliente destino (solo si <see cref="Ambito"/> es <see cref="AmbitoCargoAbono.TipoCliente"/>).</summary>
    public string? TipoClienteDestino { get; private set; }

    /// <summary>Cliente destino (solo si <see cref="Ambito"/> es <see cref="AmbitoCargoAbono.Cliente"/>).</summary>
    public Guid? ClienteDestinoId { get; private set; }

    public DateTimeOffset CreadoEn { get; private set; }

    public DateTimeOffset ActualizadoEn { get; private set; }

    /// <summary>¿Se aplica este cargo/abono a una factura de este cliente (de este tipo)?</summary>
    public bool AplicaA(Guid clienteId, string? tipoCliente) => Ambito switch
    {
        AmbitoCargoAbono.Global => true,
        AmbitoCargoAbono.Cliente => ClienteDestinoId == clienteId,
        AmbitoCargoAbono.TipoCliente => !string.IsNullOrWhiteSpace(tipoCliente)
            && string.Equals(tipoCliente.Trim(), TipoClienteDestino, StringComparison.OrdinalIgnoreCase),
        _ => false,
    };

    public static Resultado<CargoAbonoDefecto> Crear(Guid empresaId, string? concepto, decimal valor, string? codigoIva, bool porcentaje, bool esAbono, int orden, AmbitoCargoAbono ambito, string? tipoClienteDestino, Guid? clienteDestinoId, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        var validado = Validar(concepto, valor, codigoIva, porcentaje);
        if (validado.EsFallo)
        {
            return Resultado.Fallo<CargoAbonoDefecto>(validado.Error);
        }

        var ambitoVal = ValidarAmbito(ambito, tipoClienteDestino, clienteDestinoId);
        if (ambitoVal.EsFallo)
        {
            return Resultado.Fallo<CargoAbonoDefecto>(ambitoVal.Error);
        }

        return Resultado.Ok(new CargoAbonoDefecto(
            Guid.NewGuid(), empresaId, validado.Valor.Concepto, valor, validado.Valor.CodigoIva, porcentaje, esAbono, orden,
            ambito, ambitoVal.Valor.TipoCliente, ambitoVal.Valor.ClienteId, reloj.AhoraUtc));
    }

    /// <summary>Actualiza los datos del cargo/abono.</summary>
    public Resultado Actualizar(string? concepto, decimal valor, string? codigoIva, bool porcentaje, bool esAbono, int orden, AmbitoCargoAbono ambito, string? tipoClienteDestino, Guid? clienteDestinoId, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        var validado = Validar(concepto, valor, codigoIva, porcentaje);
        if (validado.EsFallo)
        {
            return Resultado.Fallo(validado.Error);
        }

        var ambitoVal = ValidarAmbito(ambito, tipoClienteDestino, clienteDestinoId);
        if (ambitoVal.EsFallo)
        {
            return Resultado.Fallo(ambitoVal.Error);
        }

        Concepto = validado.Valor.Concepto;
        Valor = valor;
        CodigoIva = validado.Valor.CodigoIva;
        Porcentaje = porcentaje;
        EsAbono = esAbono;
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
            case AmbitoCargoAbono.Global:
                return Resultado.Ok<(string?, Guid?)>((null, null));
            case AmbitoCargoAbono.TipoCliente:
                var t = (tipoClienteDestino ?? string.Empty).Trim();
                if (t.Length == 0)
                {
                    return Resultado.Fallo<(string?, Guid?)>(Error.Validacion("cargo.tipo_cliente_obligatorio", "Indica el tipo de cliente al que se aplica."));
                }

                if (t.Length > LongitudTipoCliente)
                {
                    t = t[..LongitudTipoCliente];
                }

                return Resultado.Ok<(string?, Guid?)>((t, null));
            case AmbitoCargoAbono.Cliente:
                if (clienteDestinoId is not { } cid || cid == Guid.Empty)
                {
                    return Resultado.Fallo<(string?, Guid?)>(Error.Validacion("cargo.cliente_obligatorio", "Indica el cliente al que se aplica."));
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

    private static Resultado<(string Concepto, string CodigoIva)> Validar(string? concepto, decimal valor, string? codigoIva, bool porcentaje)
    {
        var c = (concepto ?? string.Empty).Trim();
        if (c.Length == 0)
        {
            return Resultado.Fallo<(string, string)>(Error.Validacion("cargo.concepto_obligatorio", "El concepto del cargo/abono es obligatorio."));
        }

        if (c.Length > LongitudConcepto)
        {
            c = c[..LongitudConcepto];
        }

        var iva = (codigoIva ?? string.Empty).Trim();
        if (iva.Length == 0)
        {
            return Resultado.Fallo<(string, string)>(Error.Validacion("cargo.iva_obligatorio", "El código de IVA del cargo/abono es obligatorio."));
        }

        if (valor < 0m)
        {
            return Resultado.Fallo<(string, string)>(Error.Validacion("cargo.valor_invalido", "El valor no puede ser negativo (use «abono» para restar)."));
        }

        if (porcentaje && valor > 100m)
        {
            return Resultado.Fallo<(string, string)>(Error.Validacion("cargo.porcentaje_invalido", "El porcentaje no puede superar 100."));
        }

        return Resultado.Ok((c, iva));
    }
}
