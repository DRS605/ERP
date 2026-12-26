using System.Globalization;
using System.Xml.Linq;
using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Organizacion.Aplicacion.Modelos;
using AlxorCore.Organizacion.Aplicacion.Puertos;
using AlxorCore.Terceros.Aplicacion;
using AlxorCore.Terceros.Dominio;
using AlxorCore.Tesoreria.Dominio;

namespace AlxorCore.Tesoreria.Aplicacion;

/// <summary>Resultado de generar una remesa de adeudos SEPA (Norma 19).</summary>
public sealed record RemesaSepaDto(string FicheroXml, string NombreArchivo, int NumeroAdeudos, decimal Total, IReadOnlyList<string> Omitidas, Guid RemesaId, int Numero);

/// <summary>Un vencimiento concreto que se quiere remesar.</summary>
/// <param name="Tipo">Factura o CarteraInicial.</param>
/// <param name="Numero">Número del vencimiento dentro del documento (1 si es de un solo plazo).</param>
public sealed record VencimientoSeleccionado(TipoDocumentoTesoreria Tipo, Guid DocumentoId, int Numero);

/// <summary>
/// Datos para generar una remesa de adeudos. Se eligen vencimientos (<paramref name="Vencimientos"/>) o
/// documentos enteros (<paramref name="FacturaIds"/>, <paramref name="CarteraIds"/>: todos sus
/// vencimientos pendientes, hasta <paramref name="VencimientoHasta"/> si se indica).
/// <paramref name="FechaCobro"/> es la fecha de cargo más temprana: un vencimiento posterior se carga en su
/// fecha. <paramref name="Esquema"/> = CORE o B2B: en SEPA solo entran los adeudos con un mandato de ese
/// esquema (vacío = automático: B2B si todos lo son, si no CORE). <paramref name="Secuencia"/> ya no se usa en
/// SEPA: la secuencia de cada adeudo sale de su mandato (FRST, RCUR u OOFF). <paramref name="CuentaBancariaId"/>
/// es el banco propio en el que se abona (vacío = el IBAN de los datos de cobro de la empresa): los clientes
/// que tienen fijado otro banco propio en sus condiciones se quedan fuera.
/// </summary>
public sealed record GenerarRemesaComando(
    IReadOnlyList<Guid>? FacturaIds = null,
    DateOnly? FechaCobro = null,
    string? Esquema = null,
    string? Secuencia = null,
    IReadOnlyList<Guid>? CarteraIds = null,
    IReadOnlyList<VencimientoSeleccionado>? Vencimientos = null,
    DateOnly? VencimientoHasta = null,
    Guid? CuentaBancariaId = null,
    ModalidadRemesa Modalidad = ModalidadRemesa.Cobro);

/// <summary>Un adeudo vivo (incluido) en alguna remesa: ocupa su vencimiento.</summary>
public sealed record LineaRemesaViva(TipoDocumentoTesoreria Tipo, Guid DocumentoId, int NumeroVencimiento, decimal Importe, Guid? MovimientoId, Guid RemesaId, int RemesaNumero, EstadoRemesa EstadoRemesa)
{
    /// <summary>Va en una remesa de pagos.</summary>
    public bool DePago { get; init; }

    /// <summary>El efecto que lo documenta, si no es una remesa.</summary>
    public EfectoDeVencimiento? Efecto { get; init; }

    public Guid? EfectoId => Efecto?.Id;

    /// <summary>«la remesa nº 3», «el pagaré nº 8200123».</summary>
    public string Donde => Efecto?.ConArticulo ?? (DePago ? $"la remesa de pagos nº {RemesaNumero}" : $"la remesa nº {RemesaNumero}");

    /// <summary>«está incluido en la remesa nº 3», «está documentado en el pagaré nº 8200123».</summary>
    public string Situacion => Efecto is null ? $"está incluido en {Donde}" : $"está documentado en {Donde}";

    /// <summary>El banco ya ha anticipado su importe.</summary>
    public bool Anticipada { get; init; }

    /// <summary>El banco aún lo puede cargar: no se ha cobrado ni pagado.</summary>
    public bool PorCargar => EstadoRemesa == EstadoRemesa.Generada && MovimientoId is null;
}

/// <summary>La remesa de un cobro o de un pago.</summary>
public sealed record RemesaDeMovimiento(Guid Id, int Numero);

/// <summary>Una devolución de un vencimiento que sigue pendiente.</summary>
public sealed record DevolucionAnterior(Guid DocumentoId, int NumeroVencimiento, int RemesaNumero, DateOnly? Fecha, string? Codigo, string? Motivo);

/// <summary>Persistencia de las remesas de adeudos.</summary>
public interface IRepositorioRemesas
{
    void Agregar(RemesaAdeudos remesa);

    Task<RemesaAdeudos?> ObtenerAsync(Guid empresaId, Guid id, CancellationToken ct = default);

    /// <summary>La lista, las más recientes primero, sin sus ficheros.</summary>
    /// <param name="desde">El instante desde el que se generaron.</param>
    Task<IReadOnlyList<FilaRemesa>> ResumirAsync(Guid empresaId, FiltroRemesas filtro, DateTimeOffset? desde, DateTimeOffset? antesDe, int maximo, CancellationToken ct = default);

    /// <summary>Las de unos ficheros, por el identificador de su mensaje. Solo para consultar.</summary>
    Task<IReadOnlyList<RemesaAdeudos>> PorMensajeAsync(Guid empresaId, IReadOnlyCollection<string> mensajes, CancellationToken ct = default);

    /// <summary>Las remesas a las que pertenecen unos adeudos.</summary>
    Task<IReadOnlyList<Guid>> DeLineasAsync(Guid empresaId, IReadOnlyCollection<Guid> lineaIds, CancellationToken ct = default);

    /// <summary>Las que tienen adeudos cobrados o devueltos con unos movimientos, para cambiarlas.</summary>
    Task<IReadOnlyList<RemesaAdeudos>> DeCobrosAsync(Guid empresaId, IReadOnlyCollection<Guid> movimientoIds, CancellationToken ct = default);

    /// <summary>Lo que ha anticipado el banco por cada cuenta y aún no ha recuperado.</summary>
    Task<IReadOnlyDictionary<Guid, decimal>> RiesgoDescuentoAsync(Guid empresaId, CancellationToken ct = default);

    /// <summary>Las devoluciones que han tenido los vencimientos de unos documentos.</summary>
    Task<IReadOnlyList<DevolucionAnterior>> DevolucionesAsync(Guid empresaId, IReadOnlyCollection<Guid> documentoIds, CancellationToken ct = default);

    Task<int> SiguienteNumeroAsync(Guid empresaId, CancellationToken ct = default);

    /// <summary>Adeudos incluidos (que ocupan su vencimiento) de los documentos indicados.</summary>
    Task<IReadOnlyList<LineaRemesaViva>> LineasVivasAsync(Guid empresaId, IReadOnlyCollection<Guid> documentoIds, CancellationToken ct = default);

    /// <summary>El adeudo que se cobró o se devolvió con el movimiento indicado (null si no es de una remesa).</summary>
    Task<LineaRemesaViva?> LineaDelCobroAsync(Guid empresaId, Guid movimientoId, CancellationToken ct = default);

    /// <summary>La remesa con la que se hizo cada movimiento, o con la que lo deshizo el banco. Los que no son de ninguna no aparecen.</summary>
    Task<IReadOnlyDictionary<Guid, RemesaDeMovimiento>> DeMovimientosAsync(Guid empresaId, IReadOnlyCollection<Guid> movimientoIds, CancellationToken ct = default);
}

/// <summary>Un vencimiento con lo que queda por cobrar de él.</summary>
public sealed record PendienteVencimiento(int Numero, DateOnly Fecha, decimal Importe, decimal Pendiente);

/// <summary>Reparto de lo cobrado de un documento entre sus vencimientos: lo que se cobró de uno concreto salda ese; el resto se reparte <b>FIFO</b>, cubriendo antes los más antiguos.</summary>
public static class RepartoVencimientos
{
    /// <summary>Lo mismo en la moneda de una factura que no va en euros, que no se puede remesar.</summary>
    public static IReadOnlyList<PendienteVencimiento> EnDivisa(IReadOnlyList<VencimientoFacturaDto> vencimientos, decimal liquidado, IReadOnlyDictionary<int, decimal>? asignado = null) =>
        Calcular(vencimientos.Select(v => v with { Importe = v.ImporteDivisa ?? v.Importe }).ToList(), liquidado, asignado);

    /// <param name="asignado">Lo que se cobró de cada vencimiento, dentro de lo <paramref name="liquidado"/>.</param>
    public static IReadOnlyList<PendienteVencimiento> Calcular(IReadOnlyList<VencimientoFacturaDto> vencimientos, decimal liquidado, IReadOnlyDictionary<int, decimal>? asignado = null)
    {
        ArgumentNullException.ThrowIfNull(vencimientos);
        var importes = vencimientos.ToDictionary(v => v.Numero, v => v.Importe);
        return RepartoPlazos.Pendiente(vencimientos.Select(v => new PlazoPendiente(v.Numero, v.Fecha, v.Importe)), liquidado, asignado)
            .Select(p => new PendienteVencimiento(p.Numero, p.Fecha, importes[p.Numero], p.Importe)).ToList();
    }
}

/// <summary>Un vencimiento de cobro con su situación para remesarlo.</summary>
/// <param name="Domiciliable">El cliente tiene los datos para domiciliarlo (en SEPA, un mandato vigente con su cuenta; en Cuaderno 19, un IBAN).</param>
/// <param name="Motivo">Por qué no se puede domiciliar (si no se puede).</param>
/// <param name="RemesaNumero">Remesa en la que ya está (si está en una).</param>
/// <param name="MandatoReferencia">Mandato SEPA con el que se cargaría.</param>
/// <param name="Esquema">CORE o B2B (el del mandato).</param>
/// <param name="Secuencia">Con qué secuencia iría: FRST (primer adeudo del mandato), RCUR u OOFF (mandato único).</param>
/// <param name="Iban">Cuenta en la que se cargaría (la del mandato).</param>
/// <param name="BancoPropioId">Banco propio por el que se le cobra en esta empresa (sus condiciones), si lo tiene fijado.</param>
/// <param name="BancoPropio">Alias de ese banco propio.</param>
public sealed record VencimientoRemesableDto(
    string Tipo, Guid DocumentoId, int Numero, int TotalPlazos, string Referencia, Guid? ClienteId, string ClienteNombre,
    DateOnly FechaVencimiento, decimal Importe, decimal Pendiente, bool Domiciliable, string? Motivo, Guid? RemesaId, int? RemesaNumero,
    string? MandatoReferencia = null, string? Esquema = null, string? Secuencia = null, string? Iban = null,
    Guid? BancoPropioId = null, string? BancoPropio = null);

/// <summary>El banco propio de la empresa por el que se le cobra a un cliente (de sus condiciones en la empresa).</summary>
internal sealed record BancoPropioRemesa(Guid Id, string Alias, string Iban);

/// <summary>La cuenta de la empresa en la que se abona una remesa.</summary>
internal sealed record CuentaAbonoRemesa(Guid? Id, string Iban, string? Bic, string? IdentificadorAcreedor = null, VersionSepa Version = VersionSepa.V2009);

/// <summary>
/// Cartera remesable: los vencimientos de cobro (facturas emitidas y cartera inicial de clientes) con lo
/// que queda pendiente de cada uno, si el cliente se puede domiciliar (con qué mandato) y si ya van en una remesa.
/// </summary>
public sealed class CarteraRemesable
{
    private readonly IConsultaFacturas _facturas;
    private readonly IConsultaClientes _clientes;
    private readonly IConsultaTesoreria _movimientos;
    private readonly IRepositorioCarteraInicial _cartera;
    private readonly IRepositorioRemesas _remesas;
    private readonly IConsultaMandatosSepa? _mandatos;
    private readonly IReloj _reloj;
    private readonly ControlBloqueosTercero? _bloqueos;
    private readonly ICondicionesTerceros? _condiciones;
    private readonly IConsultaCuentasTerceros? _cuentasTerceros;
    private readonly IRepositorioCuentasBancarias? _bancos;
    private readonly IConsultaFormasPago? _formasPago;

    public CarteraRemesable(IConsultaFacturas facturas, IConsultaClientes clientes, IConsultaTesoreria movimientos,
        IRepositorioCarteraInicial cartera, IRepositorioRemesas remesas, IConsultaMandatosSepa? mandatos = null, IReloj? reloj = null,
        ControlBloqueosTercero? bloqueos = null, ICondicionesTerceros? condiciones = null, IConsultaCuentasTerceros? cuentasTerceros = null,
        IRepositorioCuentasBancarias? bancos = null, IConsultaFormasPago? formasPago = null)
    {
        _formasPago = formasPago;
        _bloqueos = bloqueos;
        _condiciones = condiciones;
        _cuentasTerceros = cuentasTerceros;
        _bancos = bancos;
        _facturas = facturas;
        _clientes = clientes;
        _movimientos = movimientos;
        _cartera = cartera;
        _remesas = remesas;
        _mandatos = mandatos;
        _reloj = reloj ?? new RelojSistema();
    }

    /// <summary>
    /// Vencimientos pendientes de cobro de toda la empresa (para elegir qué remesar). Con <paramref name="cuentaBancariaId"/>
    /// (el banco propio en el que se va a abonar) los de clientes que se cobran por otro banco salen como no domiciliables.
    /// </summary>
    public async Task<IReadOnlyList<VencimientoRemesableDto>> ListarAsync(Guid empresaId, DateOnly? hasta, FormatoRemesa formato, Guid? cuentaBancariaId = null,
        CancellationToken ct = default)
    {
        var facturas = (await _facturas.ListarAsync(empresaId, ct).ConfigureAwait(false))
            .Where(f => f.ClienteId is not null && string.Equals(f.Estado, "Emitida", StringComparison.OrdinalIgnoreCase) && f.Total > 0m)
            .Select(f => f.Id).ToList();
        var cartera = (await _cartera.ListarAsync(empresaId, SentidoMovimiento.Cobro, ct).ConfigureAwait(false))
            .Where(p => p.TerceroId is not null).Select(p => p.Id).ToList();

        var docs = await CalcularAsync(empresaId, facturas, cartera, formato, ct).ConfigureAwait(false);
        var hoy = _reloj.Hoy;
        var ibanAbono = cuentaBancariaId is { } cid && _bancos is not null
            ? CuentaIban.Normalizar((await _bancos.ObtenerAsync(empresaId, cid, ct).ConfigureAwait(false))?.Iban)
            : null;
        return docs.Where(d => d.Omision is null)
            .SelectMany(d => d.Vencimientos.Select(v => d.Vista(v, hoy, ibanAbono)))
            .Where(v => v.Pendiente > 0m && (hasta is null || v.FechaVencimiento <= hasta))
            .OrderBy(v => v.FechaVencimiento).ThenBy(v => v.ClienteNombre, StringComparer.CurrentCulture).ThenBy(v => v.Referencia, StringComparer.Ordinal)
            .ToList();
    }

    /// <summary>Situación de los documentos indicados, vencimiento a vencimiento (en SEPA, con los mandatos de cada cliente).</summary>
    internal async Task<IReadOnlyList<DocumentoRemesable>> CalcularAsync(Guid empresaId, IReadOnlyCollection<Guid> facturaIds, IReadOnlyCollection<Guid> carteraIds,
        FormatoRemesa formato, CancellationToken ct)
    {
        var resultado = new List<DocumentoRemesable>();
        var clientes = new Dictionary<Guid, ClienteDto?>();
        async Task<ClienteDto?> ClienteAsync(Guid id)
        {
            if (!clientes.TryGetValue(id, out var c))
            {
                c = await _clientes.ObtenerAsync(id, ct).ConfigureAwait(false);
                clientes[id] = c;
            }

            return c;
        }

        var todos = facturaIds.Concat(carteraIds).Distinct().ToList();
        var vivas = (await _remesas.LineasVivasAsync(empresaId, todos, ct).ConfigureAwait(false))
            .GroupBy(l => (l.Tipo, l.DocumentoId)).ToDictionary(g => g.Key, g => g.ToList());

        if (facturaIds.Count > 0)
        {
            // Medio de cobro de cada forma de pago: una factura que se cobra por transferencia, efectivo… no va en una remesa de recibos.
            var formas = new Dictionary<Guid, FormaPagoDto?>();
            async Task<string?> MotivoMedioAsync(FacturaDto factura)
            {
                if (!DivisasConocidas.EsEuro(factura.Divisa))
                {
                    return $"está en {factura.Divisa}, y los recibos se domicilian en euros.";
                }

                if (_formasPago is null || factura.FormaPagoId is not { } fp)
                {
                    return null;
                }

                if (!formas.TryGetValue(fp, out var forma))
                {
                    forma = await _formasPago.ObtenerAsync(fp, ct).ConfigureAwait(false);
                    formas[fp] = forma;
                }

                return forma is null || MediosPago.AdmiteRemesaRecibos(forma.Medio) ? null
                    : $"se cobra por {MediosPago.EnFrase(forma.Medio)} (forma de pago «{factura.FormaPagoNombre ?? forma.Nombre}»), no con recibo domiciliado.";
            }

            var liquidado = await _movimientos.LiquidadoPorDocumentosAsync(TipoDocumentoTesoreria.Factura, facturaIds, ct).ConfigureAwait(false);
            var asignado = await _movimientos.AsignadoPorVencimientoAsync(TipoDocumentoTesoreria.Factura, facturaIds, ct).ConfigureAwait(false);
            var vencimientos = await _facturas.VencimientosPorFacturaAsync(empresaId, facturaIds, ct).ConfigureAwait(false);
            foreach (var id in facturaIds.Distinct())
            {
                var f = await _facturas.ObtenerAsync(id, ct).ConfigureAwait(false);
                if (f is null || f.ClienteId is null)
                {
                    resultado.Add(DocumentoRemesable.Omitido(TipoDocumentoTesoreria.Factura, id, id.ToString(), "factura no encontrada o sin cliente."));
                    continue;
                }

                if (!string.Equals(f.Estado, "Emitida", StringComparison.OrdinalIgnoreCase))
                {
                    resultado.Add(DocumentoRemesable.Omitido(TipoDocumentoTesoreria.Factura, id, f.NumeroCompleto, $"está {f.Estado.ToLowerInvariant()}, no se cobra."));
                    continue;
                }

                IReadOnlyList<VencimientoFacturaDto> plazos = vencimientos.TryGetValue(id, out var vs) && vs.Count > 0 ? vs : [new VencimientoFacturaDto(1, f.FechaVencimiento, f.Total)];
                var cliente = await ClienteAsync(f.ClienteId.Value).ConfigureAwait(false);
                resultado.Add(DocumentoRemesable.Crear(TipoDocumentoTesoreria.Factura, id, f.NumeroCompleto, f.ClienteId, cliente?.Nombre ?? f.ClienteNombre,
                    cliente, formato, plazos, liquidado.GetValueOrDefault(id), vivas.GetValueOrDefault((TipoDocumentoTesoreria.Factura, id)) ?? [], asignado.GetValueOrDefault(id))
                    with { MotivoMedio = await MotivoMedioAsync(f).ConfigureAwait(false) });
            }
        }

        if (carteraIds.Count > 0)
        {
            var liquidado = await _movimientos.LiquidadoPorDocumentosAsync(TipoDocumentoTesoreria.CarteraInicial, carteraIds, ct).ConfigureAwait(false);
            foreach (var id in carteraIds.Distinct())
            {
                var p = await _cartera.ObtenerAsync(empresaId, id, ct).ConfigureAwait(false);
                if (p is null || p.Sentido != SentidoMovimiento.Cobro)
                {
                    resultado.Add(DocumentoRemesable.Omitido(TipoDocumentoTesoreria.CarteraInicial, id, id.ToString(), "partida de cartera no encontrada o no es un cobro."));
                    continue;
                }

                var referencia = p.Referencia ?? "Cartera inicial";
                if (p.TerceroId is null)
                {
                    resultado.Add(DocumentoRemesable.Omitido(TipoDocumentoTesoreria.CarteraInicial, id, referencia, "la partida no está vinculada a un cliente, no se puede domiciliar."));
                    continue;
                }

                var cliente = await ClienteAsync(p.TerceroId.Value).ConfigureAwait(false);
                resultado.Add(DocumentoRemesable.Crear(TipoDocumentoTesoreria.CarteraInicial, id, referencia, p.TerceroId, cliente?.Nombre ?? p.TerceroNombre,
                    cliente, formato, [new VencimientoFacturaDto(1, p.Vencimiento, p.Importe)], liquidado.GetValueOrDefault(id),
                    vivas.GetValueOrDefault((TipoDocumentoTesoreria.CarteraInicial, id)) ?? []));
            }
        }

        resultado = await AplicarCondicionesAsync(empresaId, resultado, ct).ConfigureAwait(false);

        // Clientes bloqueados para cobros (o para todo): sus vencimientos no se giran; los avisos se anotan.
        if (_bloqueos is not null)
        {
            var hoy = _reloj.Hoy;
            var vetados = await _bloqueos.VetadosAsync(
                resultado.Where(d => d.Cliente is not null).Select(d => TerceroControlado.De(d.Cliente!)), ProcesoBloqueado.Cobros, hoy, ct: ct).ConfigureAwait(false);
            if (vetados.Count > 0)
            {
                resultado = resultado.Select(d => d.Cliente?.SujetoId is { } s && vetados.TryGetValue(s, out var motivo) ? d with { Bloqueo = motivo } : d).ToList();
            }
        }

        if (formato != FormatoRemesa.SepaXml || _mandatos is null)
        {
            return resultado;
        }

        var sujetos = resultado.Where(d => d.Cliente?.SujetoId is not null).Select(d => d.Cliente!.SujetoId!.Value).Distinct().ToList();
        var mandatos = (await _mandatos.DeSujetosAsync(empresaId, sujetos, ct).ConfigureAwait(false))
            .GroupBy(m => m.SujetoId).ToDictionary(g => g.Key, g => (IReadOnlyList<MandatoSepaDto>)g.ToList());
        return resultado.Select(d => d.Cliente?.SujetoId is { } s && mandatos.TryGetValue(s, out var ms) ? d with { Mandatos = ms } : d).ToList();
    }

    // Condiciones del cliente en esta empresa: la cuenta por la que se le cobra (si sigue activa y es suya) y el
    // banco propio por el que se le gira (si es una cuenta activa de la empresa).
    private async Task<List<DocumentoRemesable>> AplicarCondicionesAsync(Guid empresaId, List<DocumentoRemesable> documentos, CancellationToken ct)
    {
        var clienteIds = documentos.Where(d => d.Cliente is not null && d.ClienteId is not null).Select(d => d.ClienteId!.Value).Distinct().ToList();
        if (_condiciones is null || clienteIds.Count == 0)
        {
            return documentos;
        }

        var condiciones = await _condiciones.ClientesAsync(empresaId, clienteIds, ct).ConfigureAwait(false);
        if (condiciones.Count == 0)
        {
            return documentos;
        }

        var cuentaIds = condiciones.Values.Where(c => c.CuentaBancariaSujetoId is not null).Select(c => c.CuentaBancariaSujetoId!.Value).ToList();
        var cuentas = _cuentasTerceros is null
            ? null
            : await _cuentasTerceros.ActivasAsync(cuentaIds, ct).ConfigureAwait(false);
        var bancos = _bancos is null || condiciones.Values.All(c => c.CuentaBancariaEmpresaId is null)
            ? []
            : await _bancos.ListarAsync(empresaId, ct).ConfigureAwait(false);

        return documentos.Select(d =>
        {
            if (d.ClienteId is not { } id || !condiciones.TryGetValue(id, out var c))
            {
                return d;
            }

            var cuenta = c.CuentaBancariaSujetoId is { } cid && cuentas is not null && cuentas.TryGetValue(cid, out var cc) && cc.SujetoId == d.Cliente!.SujetoId ? cc : null;
            var banco = c.CuentaBancariaEmpresaId is { } bid ? bancos.FirstOrDefault(b => b.Id == bid && b.Activa) : null;
            return d with
            {
                CuentaCobro = cuenta,
                BancoPropio = banco is null ? null : new BancoPropioRemesa(banco.Id, banco.Alias, CuentaIban.Normalizar(banco.Iban) ?? banco.Iban),
            };
        }).ToList();
    }
}

/// <summary>Un documento de cobro (factura o partida de cartera) con sus vencimientos y su situación.</summary>
internal sealed record DocumentoRemesable(
    TipoDocumentoTesoreria Tipo, Guid DocumentoId, string Referencia, Guid? ClienteId, string ClienteNombre, ClienteDto? Cliente,
    string? Omision, FormatoRemesa Formato, IReadOnlyList<PendienteVencimiento> Vencimientos, IReadOnlyList<LineaRemesaViva> Vivas)
{
    /// <summary>Mandatos SEPA del cliente en la empresa (vacío en Cuaderno 19).</summary>
    public IReadOnlyList<MandatoSepaDto> Mandatos { get; init; } = [];

    /// <summary>Bloqueo del cliente para cobros (su mensaje), si lo tiene: entonces no se domicilia.</summary>
    public string? Bloqueo { get; init; }

    /// <summary>Por qué el medio de la forma de pago del documento no admite recibo domiciliado (transferencia, efectivo…), o null.</summary>
    public string? MotivoMedio { get; init; }

    /// <summary>La cuenta del cliente por la que se le cobra en esta empresa (sus condiciones); null = la predeterminada.</summary>
    public CuentaPredeterminadaDto? CuentaCobro { get; init; }

    /// <summary>El banco propio por el que se le cobra en esta empresa (sus condiciones); null = cualquiera.</summary>
    public BancoPropioRemesa? BancoPropio { get; init; }

    /// <summary>El IBAN en el que se le carga en Cuaderno 19: el de sus condiciones o el predeterminado para cobros.</summary>
    private string? IbanCuaderno19 => CuentaCobro?.Iban ?? Cliente?.Iban;

    public static DocumentoRemesable Omitido(TipoDocumentoTesoreria tipo, Guid id, string referencia, string motivo) =>
        new(tipo, id, referencia, null, string.Empty, null, motivo, FormatoRemesa.SepaXml, [], []);

    public static DocumentoRemesable Crear(TipoDocumentoTesoreria tipo, Guid id, string referencia, Guid? clienteId, string clienteNombre, ClienteDto? cliente,
        FormatoRemesa formato, IReadOnlyList<VencimientoFacturaDto> plazos, decimal liquidado, IReadOnlyList<LineaRemesaViva> vivas, PagadoPorPlazo? asignado = null)
    {
        var pendientes = RepartoVencimientos.Calcular(plazos, liquidado, asignado?.Euros);
        return new DocumentoRemesable(tipo, id, referencia, clienteId, clienteNombre, cliente, null, formato, pendientes, vivas);
    }

    public int TotalPlazos => Vencimientos.Count;

    public LineaRemesaViva? Viva(int numero) => Vivas.FirstOrDefault(l => l.NumeroVencimiento == numero);

    public string Describir(int numero) => TotalPlazos > 1 ? $"{Referencia} · plazo {numero}/{TotalPlazos}" : Referencia;

    /// <summary>
    /// Con qué se domicilia un cargo en <paramref name="cargo"/>: en SEPA, el mandato vigente del cliente (del
    /// <paramref name="esquema"/> pedido, preferiblemente el de la cuenta de sus condiciones); en Cuaderno 19, la
    /// cuenta de sus condiciones o su predeterminada para cobros. Si se abona en <paramref name="ibanAbono"/> y el
    /// cliente se cobra por otro banco propio, no entra. Con motivo si no se puede.
    /// </summary>
    public EleccionMandato Domiciliacion(DateOnly cargo, EsquemaMandato? esquema, string? ibanAbono = null)
    {
        if (Bloqueo is not null)
        {
            return new EleccionMandato(null, Bloqueo);
        }

        if (MotivoMedio is not null)
        {
            return new EleccionMandato(null, MotivoMedio);
        }

        if (ibanAbono is not null && BancoPropio is { } banco && !string.Equals(banco.Iban, ibanAbono, StringComparison.Ordinal))
        {
            return new EleccionMandato(null, $"se cobra por {banco.Alias} ({CuentaIban.Formatear(banco.Iban)}): inclúyelo en una remesa de esa cuenta.");
        }

        if (Formato == FormatoRemesa.SepaXml)
        {
            return Cliente is null
                ? new EleccionMandato(null, "el cliente no existe o no tiene mandato SEPA de domiciliación.")
                : MandatosSepa.Elegir(Mandatos, cargo, esquema, CuentaCobro?.CuentaId);
        }

        if (Cliente is null || string.IsNullOrWhiteSpace(IbanCuaderno19))
        {
            return new EleccionMandato(null, "el cliente no tiene IBAN.");
        }

        return !CuentaIban.EsValido(IbanCuaderno19)
            ? new EleccionMandato(null, $"el IBAN {CuentaIban.Formatear(IbanCuaderno19)} del cliente no es válido; corrígelo en su pestaña Bancos.")
            : new EleccionMandato(null, null);
    }

    /// <summary>El IBAN en el que se carga un adeudo: el del mandato en SEPA; en Cuaderno 19, el de sus condiciones o su predeterminado.</summary>
    public string? IbanCargo(MandatoSepaDto? mandato) => mandato?.Iban ?? (Formato == FormatoRemesa.Cuaderno19 ? CuentaIban.Normalizar(IbanCuaderno19) : null);

    public VencimientoRemesableDto Vista(PendienteVencimiento v, DateOnly hoy, string? ibanAbono = null)
    {
        var viva = Viva(v.Numero);
        var e = Domiciliacion(v.Fecha > hoy ? v.Fecha : hoy, null, ibanAbono);
        var m = e.Mandato;
        var iban = m?.IbanFormateado ?? (IbanCargo(null) is { } i ? CuentaIban.Formatear(i) : null);
        var (motivo, enRemesa) = viva?.Efecto is null ? (e.Motivo, viva) : ($"{viva.Situacion}.", null);
        return new VencimientoRemesableDto(Tipo.ToString(), DocumentoId, v.Numero, TotalPlazos, Referencia, ClienteId, ClienteNombre, v.Fecha, v.Importe,
            v.Pendiente, motivo is null, motivo, enRemesa?.RemesaId, enRemesa?.RemesaNumero, m?.Referencia, m?.CodigoEsquema, m?.SiguienteSecuencia, iban,
            BancoPropio?.Id, BancoPropio?.Alias);
    }
}

/// <summary>Un adeudo listo para el fichero, con los datos del deudor y, en SEPA, de su mandato.</summary>
/// <param name="Deudor">Nombre del titular de la cuenta (el del cliente si no tiene otro).</param>
/// <param name="Modificacion">Cambio del mandato que hay que comunicar al banco en este adeudo.</param>
internal sealed record AdeudoFichero(
    AdeudoRemesa Adeudo, string Iban, string? MandatoReferencia, DateOnly? MandatoFecha, string Concepto,
    string? Bic = null, string? Deudor = null, string? Secuencia = null, ModificacionMandato? Modificacion = null);

/// <summary>Datos de la empresa necesarios para cobrar por domiciliación (con la cuenta en la que se abona).</summary>
internal sealed record AcreedorRemesa(string RazonSocial, string Nif, string Iban, string IdentificadorAcreedor, string? BicCuenta = null, VersionSepa Version = VersionSepa.V2009)
{
    /// <summary>BIC del banco de la empresa: el de su cuenta o, si no lo tiene escrito, el que corresponde a su IBAN.</summary>
    public string? Bic => string.IsNullOrWhiteSpace(BicCuenta) ? EntidadesBancarias.DeIban(Iban)?.Bic : BicCuenta.Trim();

    /// <summary>Lo que el Cuaderno 19 llama «NIF + sufijo» (12): sale del identificador de acreedor SEPA.</summary>
    public string NifSufijo =>
        IdentificadorAcreedorSepa.EsValido(IdentificadorAcreedor) && IdentificadorAcreedorSepa.Nacional(IdentificadorAcreedor) is { Length: 9 } nif
            ? nif + IdentificadorAcreedorSepa.Sufijo(IdentificadorAcreedor)
            : IdentificadorAcreedor;
}

/// <summary>Una remesa preparada: creada (sin guardar) con sus adeudos y lo que se dejó fuera.</summary>
internal sealed record RemesaPreparada(RemesaAdeudos Remesa, AcreedorRemesa Acreedor, IReadOnlyList<AdeudoFichero> Adeudos, IReadOnlyList<string> Omitidas);

/// <summary>
/// Caso de uso común a la remesa SEPA y al Cuaderno 19: elige los vencimientos (uno por adeudo, cada
/// uno con lo que queda pendiente de él), descarta los que ya van en otra remesa, crea la remesa con su
/// número y guarda el fichero que se entrega al banco. Así un vencimiento nunca se cobra dos veces.
/// En SEPA cada adeudo va con el mandato vigente de su cliente y la secuencia que le toca (FRST si es el
/// primero del mandato, RCUR los siguientes, OOFF si es de pago único); una remesa es de un solo esquema
/// (CORE o B2B: los bancos los reciben en ficheros distintos).
/// </summary>
public sealed class GenerarRemesaAdeudos
{
    private readonly CarteraRemesable _cartera;
    private readonly IConsultaEmpresas _empresas;
    private readonly IRepositorioRemesas _remesas;
    private readonly IUnidadDeTrabajoTesoreria _unidad;
    private readonly IReloj _reloj;
    private readonly IRepositorioCuentasBancarias? _bancos;

    public GenerarRemesaAdeudos(CarteraRemesable cartera, IConsultaEmpresas empresas, IRepositorioRemesas remesas, IUnidadDeTrabajoTesoreria unidad, IReloj reloj,
        IRepositorioCuentasBancarias? bancos = null)
    {
        _bancos = bancos;
        _cartera = cartera;
        _empresas = empresas;
        _remesas = remesas;
        _unidad = unidad;
        _reloj = reloj;
    }

    internal async Task<Resultado<RemesaPreparada>> PrepararAsync(Guid empresaId, GenerarRemesaComando comando, FormatoRemesa formato, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(comando);
        var facturaIds = comando.FacturaIds ?? [];
        var carteraIds = comando.CarteraIds ?? [];
        var sueltos = comando.Vencimientos ?? [];
        if (facturaIds.Count == 0 && carteraIds.Count == 0 && sueltos.Count == 0)
        {
            return Resultado.Fallo<RemesaPreparada>(Error.Validacion("remesa.sin_facturas", "Selecciona al menos un vencimiento, factura o partida de cartera para domiciliar."));
        }

        var esquemaPedido = LeerEsquema(comando.Esquema);
        if (esquemaPedido.EsFallo)
        {
            return Resultado.Fallo<RemesaPreparada>(esquemaPedido.Error);
        }

        var empresa = await _empresas.ObtenerAsync(empresaId, ct).ConfigureAwait(false);
        if (empresa is null)
        {
            return Resultado.Fallo<RemesaPreparada>(Error.NoEncontrado("empresa.no_encontrada", "La empresa no existe."));
        }

        // Cuenta en la que se abona: el banco propio elegido o, si no, el IBAN de los datos de cobro de la empresa.
        CuentaAbonoRemesa? abono = null;
        if (comando.CuentaBancariaId is { } cuentaId && cuentaId != Guid.Empty)
        {
            var cuenta = _bancos is null ? null : await _bancos.ObtenerAsync(empresaId, cuentaId, ct).ConfigureAwait(false);
            if (cuenta is null || !cuenta.Activa)
            {
                return Resultado.Fallo<RemesaPreparada>(Error.Validacion("remesa.cuenta_abono_no_valida", "La cuenta de abono seleccionada no es una cuenta bancaria activa de la empresa."));
            }

            abono = new CuentaAbonoRemesa(cuenta.Id, CuentaIban.Normalizar(cuenta.Iban) ?? cuenta.Iban, cuenta.Bic, cuenta.IdentificadorAcreedor, cuenta.VersionSepa);
        }
        else if (!string.IsNullOrWhiteSpace(empresa.Iban))
        {
            // La cuenta de los datos de cobro suele estar en el maestro: la remesa queda en ella, con sus condiciones y su saldo.
            var iban = CuentaIban.Normalizar(empresa.Iban) ?? empresa.Iban;
            var suya = _bancos is null ? null : (await _bancos.ListarAsync(empresaId, ct).ConfigureAwait(false)).FirstOrDefault(c => c.Activa && c.Iban == iban);
            abono = new CuentaAbonoRemesa(suya?.Id, iban, suya?.Bic, suya?.IdentificadorAcreedor, suya?.VersionSepa ?? VersionSepa.V2009);
        }

        // El identificador con el que se cobra en esa cuenta; si no tiene uno propio, el de la empresa.
        var idAcreedor = abono?.IdentificadorAcreedor ?? empresa.IdentificadorAcreedor;
        if (abono is null || string.IsNullOrWhiteSpace(idAcreedor))
        {
            return Resultado.Fallo<RemesaPreparada>(Error.Validacion("remesa.empresa_sin_datos_cobro", "Configura el IBAN y el identificador de acreedor de la empresa (Ajustes → Datos de cobro)."));
        }

        if (formato == FormatoRemesa.SepaXml && !IdentificadorAcreedorSepa.EsValido(idAcreedor))
        {
            return Resultado.Fallo<RemesaPreparada>(Error.Validacion("remesa.identificador_acreedor_invalido",
                $"El identificador de acreedor de la empresa ({idAcreedor}) no es válido: corrígelo en Ajustes → Datos de cobro antes de remesar."));
        }

        // Antes de mirar lo que está sin remesar: el mismo recibo no puede ir en dos remesas hechas a la vez.
        await _unidad.BloquearAsync(Turnos.Remesas(empresaId), ct).ConfigureAwait(false);

        // Qué vencimientos de cada documento: todos (null) o solo los elegidos.
        var seleccion = new Dictionary<(TipoDocumentoTesoreria Tipo, Guid Id), HashSet<int>?>();
        foreach (var id in facturaIds)
        {
            seleccion[(TipoDocumentoTesoreria.Factura, id)] = null;
        }

        foreach (var id in carteraIds)
        {
            seleccion[(TipoDocumentoTesoreria.CarteraInicial, id)] = null;
        }

        foreach (var v in sueltos)
        {
            if (!seleccion.TryGetValue((v.Tipo, v.DocumentoId), out var numeros))
            {
                seleccion[(v.Tipo, v.DocumentoId)] = [v.Numero];
            }
            else
            {
                numeros?.Add(v.Numero);
            }
        }

        var documentos = await _cartera.CalcularAsync(empresaId,
            seleccion.Keys.Where(k => k.Tipo == TipoDocumentoTesoreria.Factura).Select(k => k.Id).ToList(),
            seleccion.Keys.Where(k => k.Tipo == TipoDocumentoTesoreria.CarteraInicial).Select(k => k.Id).ToList(),
            formato, ct).ConfigureAwait(false);

        var hoy = _reloj.Hoy;
        var cargoMinimo = comando.FechaCobro ?? (formato == FormatoRemesa.SepaXml ? hoy.AddDays(3) : hoy);
        var omitidas = new List<string>();
        var candidatos = new List<Candidato>();

        foreach (var d in documentos)
        {
            if (d.Omision is not null)
            {
                omitidas.Add($"{d.Referencia}: {d.Omision}");
                continue;
            }

            var elegidos = seleccion[(d.Tipo, d.DocumentoId)];
            foreach (var numero in elegidos?.Where(n => d.Vencimientos.All(v => v.Numero != n)) ?? [])
            {
                omitidas.Add($"{d.Referencia}: no tiene el plazo {numero}.");
            }

            var plazos = d.Vencimientos.Where(v => elegidos is null || elegidos.Contains(v.Numero)).ToList();
            if (plazos.Count == 0)
            {
                continue;
            }

            if (plazos.All(v => v.Pendiente <= 0m))
            {
                omitidas.Add($"{(elegidos is null || plazos.Count > 1 ? d.Referencia : d.Describir(plazos[0].Numero))}: ya está cobrada.");
                continue;
            }

            foreach (var v in plazos)
            {
                var texto = d.Describir(v.Numero);
                if (v.Pendiente <= 0m)
                {
                    // Al pedir el documento entero, los plazos ya cobrados se saltan sin avisar.
                    if (elegidos is not null)
                    {
                        omitidas.Add($"{texto}: ya está cobrado.");
                    }

                    continue;
                }

                if (d.Viva(v.Numero) is { } viva)
                {
                    omitidas.Add(viva.Efecto is null ? $"{texto}: ya está en {viva.Donde}." : $"{texto}: {viva.Situacion}.");
                    continue;
                }

                if (comando.VencimientoHasta is { } hasta && v.Fecha > hasta)
                {
                    omitidas.Add($"{texto}: vence el {v.Fecha.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)}, después del corte.");
                    continue;
                }

                candidatos.Add(new Candidato(d, v, texto, v.Fecha > cargoMinimo ? v.Fecha : cargoMinimo));
            }
        }

        // Una remesa SEPA es de un solo esquema: el pedido o, si no se pide, B2B solo si todos los adeudos lo son.
        EsquemaMandato? esquema = null;
        if (formato == FormatoRemesa.SepaXml)
        {
            var esquemas = candidatos.Select(c => c.Documento.Domiciliacion(c.Cargo, null, abono.Iban).Mandato?.Esquema).Where(e => e is not null).ToList();
            esquema = esquemaPedido.Valor ?? (esquemas.Count > 0 && esquemas.All(e => e == EsquemaMandato.B2B) ? EsquemaMandato.B2B : EsquemaMandato.Core);
        }

        var validos = new List<(Candidato C, MandatoSepaDto? Mandato)>();
        var fallidos = new List<(Candidato C, string Motivo)>();
        foreach (var c in candidatos)
        {
            var e = c.Documento.Domiciliacion(c.Cargo, esquema, abono.Iban);
            if (e.Motivo is not null)
            {
                fallidos.Add((c, e.Motivo));
            }
            else
            {
                validos.Add((c, e.Mandato));
            }
        }

        // Si todos los plazos de un documento fallan por lo mismo, un solo aviso para el documento.
        foreach (var g in fallidos.GroupBy(f => (f.C.Documento.Tipo, f.C.Documento.DocumentoId)))
        {
            var doc = g.First().C.Documento;
            var motivos = g.Select(f => f.Motivo).Distinct(StringComparer.Ordinal).ToList();
            if (motivos.Count == 1 && candidatos.Count(c => c.Documento.DocumentoId == doc.DocumentoId && c.Documento.Tipo == doc.Tipo) == g.Count())
            {
                omitidas.Add($"{doc.Referencia}: {motivos[0]}");
            }
            else
            {
                omitidas.AddRange(g.Select(f => $"{f.C.Texto}: {f.Motivo}"));
            }
        }

        // Secuencia de cada adeudo: el primero de cada mandato (por fecha de cargo) lleva la que le toca al
        // mandato y, si cambió de referencia o de cuenta, la modificación; los siguientes, RCUR. Un mandato
        // de pago único solo admite un adeudo.
        var secuencias = new Dictionary<Candidato, (string Secuencia, ModificacionMandato? Modificacion)>();
        foreach (var g in validos.Where(x => x.Mandato is not null).GroupBy(x => x.Mandato!.Id))
        {
            var orden = g.OrderBy(x => x.C.Cargo).ThenBy(x => x.C.Texto, StringComparer.Ordinal).ToList();
            for (var i = 0; i < orden.Count; i++)
            {
                var m = orden[i].Mandato!;
                if (i > 0 && m.Tipo == TipoMandato.Unico)
                {
                    omitidas.Add($"{orden[i].C.Texto}: el mandato {m.Referencia} es de un solo adeudo y ya va otro vencimiento en esta remesa.");
                    continue;
                }

                secuencias[orden[i].C] = i == 0 ? (m.SiguienteSecuencia, m.Modificacion) : ("RCUR", null);
            }
        }

        var adeudos = new List<AdeudoFichero>();
        var identificadores = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (c, m) in validos)
        {
            var secuencia = (string?)null;
            ModificacionMandato? modificacion = null;
            if (m is not null)
            {
                if (!secuencias.TryGetValue(c, out var s))
                {
                    continue;
                }

                (secuencia, modificacion) = s;
            }

            var d = c.Documento;
            var identificador = Limitar(d.TotalPlazos > 1 ? $"{d.Referencia}-{c.Vencimiento.Numero}" : d.Referencia, 35);
            if (!identificadores.Add(identificador))
            {
                identificador = $"{Limitar(identificador, 28)}-{adeudos.Count + 1}";
                identificadores.Add(identificador);
            }

            var iban = d.IbanCargo(m)!;
            var concepto = d.Tipo == TipoDocumentoTesoreria.Factura ? $"Factura {c.Texto}" : c.Texto;
            adeudos.Add(new AdeudoFichero(
                new AdeudoRemesa(d.Tipo, d.DocumentoId, c.Vencimiento.Numero, d.TotalPlazos, d.Referencia, d.ClienteId, d.ClienteNombre, c.Vencimiento.Fecha, c.Cargo,
                    c.Vencimiento.Pendiente, identificador, m?.Id, m?.Referencia, iban, secuencia),
                iban, m?.Referencia, m?.FechaFirma, concepto, m?.Bic, m?.Titular ?? d.ClienteNombre, secuencia, modificacion));
        }

        if (adeudos.Count == 0)
        {
            return Resultado.Fallo<RemesaPreparada>(Error.Validacion("remesa.sin_adeudos",
                "Ninguno de los vencimientos seleccionados se puede domiciliar. " + string.Join(" ", omitidas)));
        }

        var numeroRemesa = await _remesas.SiguienteNumeroAsync(empresaId, ct).ConfigureAwait(false);
        var remesa = RemesaAdeudos.Crear(empresaId, numeroRemesa, formato, esquema is { } e2 ? MandatoSepa.Codigo(e2) : comando.Esquema, comando.Secuencia,
            adeudos.Select(a => a.Adeudo).ToList(), _reloj);
        if (remesa.EsFallo)
        {
            return Resultado.Fallo<RemesaPreparada>(remesa.Error);
        }

        remesa.Valor.EstablecerCuentaAbono(abono.Id, abono.Iban);
        if (remesa.Valor.EnModalidad(comando.Modalidad) is { EsFallo: true } modalidad)
        {
            return Resultado.Fallo<RemesaPreparada>(modalidad.Error);
        }

        var acreedor = new AcreedorRemesa(empresa.RazonSocial, empresa.Nif, abono.Iban, idAcreedor, abono.Bic, abono.Version);
        return Resultado.Ok(new RemesaPreparada(remesa.Valor, acreedor, adeudos, omitidas));
    }

    /// <summary>Guarda la remesa con su fichero.</summary>
    /// <param name="identificador">El del mensaje SEPA, que es el que traen las devoluciones.</param>
    internal async Task GuardarAsync(RemesaAdeudos remesa, string nombreArchivo, string fichero, string? identificador, CancellationToken ct)
    {
        remesa.AdjuntarFichero(nombreArchivo, fichero, identificador);
        _remesas.Agregar(remesa);
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
    }

    internal static string Limitar(string valor, int max) => valor.Length <= max ? valor : valor[..max];

    // CORE, B2B o vacío (automático: B2B solo si todos los adeudos son B2B).
    private static Resultado<EsquemaMandato?> LeerEsquema(string? texto) => texto?.Trim().ToUpperInvariant() switch
    {
        null or "" or "AUTO" or "TODOS" => Resultado.Ok<EsquemaMandato?>(null),
        "CORE" => Resultado.Ok<EsquemaMandato?>(EsquemaMandato.Core),
        "B2B" => Resultado.Ok<EsquemaMandato?>(EsquemaMandato.B2B),
        _ => Resultado.Fallo<EsquemaMandato?>(Error.Validacion("remesa.esquema_invalido", $"El esquema «{texto}» no existe: CORE o B2B.")),
    };

    /// <summary>Un vencimiento que entra en la remesa si su cliente se puede domiciliar.</summary>
    private sealed record Candidato(DocumentoRemesable Documento, PendienteVencimiento Vencimiento, string Texto, DateOnly Cargo);
}

/// <summary>
/// Caso de uso: genera una <b>remesa de adeudos directos SEPA</b> (fichero <c>pain.008.001.02</c>,
/// equivalente a la Norma 19). Un adeudo por <b>vencimiento</b>, con lo que queda pendiente de él y
/// cargado en su fecha (o en la fecha de cobro pedida, si es posterior), con el mandato de su cliente; los
/// adeudos se agrupan en un bloque de pago por fecha de cargo y secuencia. La remesa queda guardada con su
/// número y su fichero, y sus vencimientos no pueden volver a remesarse mientras no se anule la remesa o se
/// devuelva el adeudo.
/// </summary>
public sealed class GenerarRemesaSepa
{
    private static readonly XNamespace Ns = "urn:iso:std:iso:20022:tech:xsd:pain.008.001.02";

    private readonly GenerarRemesaAdeudos _generar;
    private readonly IReloj _reloj;

    public GenerarRemesaSepa(GenerarRemesaAdeudos generar, IReloj reloj)
    {
        _generar = generar;
        _reloj = reloj;
    }

    public async Task<Resultado<RemesaSepaDto>> EjecutarAsync(Guid empresaId, GenerarRemesaComando comando, CancellationToken ct = default)
    {
        var preparada = await _generar.PrepararAsync(empresaId, comando, FormatoRemesa.SepaXml, ct).ConfigureAwait(false);
        if (preparada.EsFallo)
        {
            return Resultado.Fallo<RemesaSepaDto>(preparada.Error);
        }

        var p = preparada.Valor;
        var ahora = _reloj.Ahora;
        var mensaje = FicheroAdeudos.Identificador(p.Remesa.Numero, ahora);
        var xml = Construir(p.Remesa, p.Acreedor, p.Adeudos, ahora, mensaje);
        var nombre = string.Create(CultureInfo.InvariantCulture, $"remesa-{p.Remesa.Numero:D4}-{ahora:yyyyMMdd}.xml");
        await _generar.GuardarAsync(p.Remesa, nombre, xml, mensaje, ct).ConfigureAwait(false);
        return Resultado.Ok(new RemesaSepaDto(xml, nombre, p.Adeudos.Count, p.Remesa.Total, p.Omitidas, p.Remesa.Id, p.Remesa.Numero));
    }

    private static XElement Entidad(string elemento, string? bic) => new(
        Ns + elemento,
        new XElement(Ns + "FinInstnId", bic is null ? new XElement(Ns + "Othr", new XElement(Ns + "Id", "NOTPROVIDED")) : new XElement(Ns + "BIC", bic)));

    private static XElement Mandato(AdeudoFichero a)
    {
        var mandato = new XElement(
            Ns + "MndtRltdInf",
            new XElement(Ns + "MndtId", GenerarRemesaAdeudos.Limitar(a.MandatoReferencia ?? string.Empty, 35)),
            new XElement(Ns + "DtOfSgntr", (a.MandatoFecha ?? a.Adeudo.FechaVencimiento).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)));
        if (a.Modificacion is { } mod)
        {
            // Modificación del mandato (AMD): referencia anterior, cuenta anterior del mismo banco o «SMNDA» si cambió de banco.
            mandato.Add(
                new XElement(Ns + "AmdmntInd", "true"),
                new XElement(
                    Ns + "AmdmntInfDtls",
                    mod.ReferenciaAnterior is null ? null : new XElement(Ns + "OrgnlMndtId", mod.ReferenciaAnterior),
                    mod.IbanAnterior is null ? null : new XElement(Ns + "OrgnlDbtrAcct", new XElement(Ns + "Id", new XElement(Ns + "IBAN", mod.IbanAnterior))),
                    mod.OtraEntidad ? new XElement(Ns + "OrgnlDbtrAgt", new XElement(Ns + "FinInstnId", new XElement(Ns + "Othr", new XElement(Ns + "Id", "SMNDA")))) : null));
        }

        return mandato;
    }

    private static string Construir(RemesaAdeudos remesa, AcreedorRemesa acreedor, IReadOnlyList<AdeudoFichero> adeudos, DateTimeOffset ahora, string mensajeId)
    {
        static string Importe(decimal v) => Redondeo.Dos(v).ToString("F2", CultureInfo.InvariantCulture);
        static string Limitar(string v, int max) => GenerarRemesaAdeudos.Limitar(v, max);

        // Un bloque de pago (PmtInf) por fecha de cargo y secuencia: la fecha (ReqdColltnDt) y la secuencia (SeqTp) son del bloque.
        var bloques = adeudos.GroupBy(a => (a.Adeudo.FechaCargo, Secuencia: a.Secuencia ?? remesa.Secuencia))
            .OrderBy(g => g.Key.FechaCargo).ThenBy(g => OrdenSecuencia(g.Key.Secuencia))
            .Select((g, i) => new XElement(
            Ns + "PmtInf",
            new XElement(Ns + "PmtInfId", $"{mensajeId}-{(i + 1).ToString(CultureInfo.InvariantCulture)}"),
            new XElement(Ns + "PmtMtd", "DD"),
            new XElement(Ns + "NbOfTxs", g.Count().ToString(CultureInfo.InvariantCulture)),
            new XElement(Ns + "CtrlSum", Importe(g.Sum(a => a.Adeudo.Importe))),
            new XElement(
                Ns + "PmtTpInf",
                new XElement(Ns + "SvcLvl", new XElement(Ns + "Cd", "SEPA")),
                new XElement(Ns + "LclInstrm", new XElement(Ns + "Cd", remesa.Esquema)),
                new XElement(Ns + "SeqTp", g.Key.Secuencia)),
            new XElement(Ns + "ReqdColltnDt", g.Key.FechaCargo.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)),
            new XElement(Ns + "Cdtr", new XElement(Ns + "Nm", Limitar(acreedor.RazonSocial, 70))),
            new XElement(Ns + "CdtrAcct", new XElement(Ns + "Id", new XElement(Ns + "IBAN", acreedor.Iban))),
            Entidad("CdtrAgt", acreedor.Bic),
            new XElement(
                Ns + "CdtrSchmeId",
                new XElement(
                    Ns + "Id",
                    new XElement(
                        Ns + "PrvtId",
                        new XElement(
                            Ns + "Othr",
                            new XElement(Ns + "Id", acreedor.IdentificadorAcreedor),
                            new XElement(Ns + "SchmeNm", new XElement(Ns + "Prtry", "SEPA")))))),
            g.Select(a => new XElement(
                Ns + "DrctDbtTxInf",
                new XElement(Ns + "PmtId", new XElement(Ns + "EndToEndId", a.Adeudo.IdentificadorAdeudo)),
                new XElement(Ns + "InstdAmt", new XAttribute("Ccy", "EUR"), Importe(a.Adeudo.Importe)),
                new XElement(Ns + "DrctDbtTx", Mandato(a)),
                Entidad("DbtrAgt", a.Bic),
                new XElement(Ns + "Dbtr", new XElement(Ns + "Nm", Limitar(a.Deudor ?? a.Adeudo.ClienteNombre, 70))),
                new XElement(Ns + "DbtrAcct", new XElement(Ns + "Id", new XElement(Ns + "IBAN", a.Iban))),
                new XElement(Ns + "RmtInf", new XElement(Ns + "Ustrd", Limitar(a.Concepto, 140))))))).ToList();

        var documento = new XDocument(
            new XDeclaration("1.0", "UTF-8", null),
            new XElement(
                Ns + "Document",
                new XElement(
                    Ns + "CstmrDrctDbtInitn",
                    new XElement(
                        Ns + "GrpHdr",
                        new XElement(Ns + "MsgId", mensajeId),
                        new XElement(Ns + "CreDtTm", ahora.ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture)),
                        new XElement(Ns + "NbOfTxs", adeudos.Count.ToString(CultureInfo.InvariantCulture)),
                        new XElement(Ns + "CtrlSum", Importe(adeudos.Sum(a => a.Adeudo.Importe))),
                        new XElement(Ns + "InitgPty", new XElement(Ns + "Nm", Limitar(acreedor.RazonSocial, 70)),
                            new XElement(Ns + "Id", new XElement(Ns + "OrgId", new XElement(Ns + "Othr", new XElement(Ns + "Id", acreedor.IdentificadorAcreedor)))))),
                    bloques)));

        return VersionesSepa.Escribir(documento, acreedor.Version);
    }

    private static int OrdenSecuencia(string secuencia) => secuencia switch
    {
        "FRST" => 0,
        "OOFF" => 1,
        "RCUR" => 2,
        _ => 3,
    };
}
