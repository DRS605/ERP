using System.Globalization;
using System.Xml.Linq;
using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Organizacion.Aplicacion.Puertos;
using AlxorCore.Terceros.Aplicacion;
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
/// fecha. <paramref name="Esquema"/> = CORE (particulares) o B2B (empresas). <paramref name="Secuencia"/> =
/// OOFF (único), FRST (primero), RCUR (recurrente) o FNAL (último).
/// </summary>
public sealed record GenerarRemesaComando(
    IReadOnlyList<Guid>? FacturaIds = null,
    DateOnly? FechaCobro = null,
    string? Esquema = null,
    string? Secuencia = null,
    IReadOnlyList<Guid>? CarteraIds = null,
    IReadOnlyList<VencimientoSeleccionado>? Vencimientos = null,
    DateOnly? VencimientoHasta = null);

/// <summary>Un adeudo vivo (incluido) en alguna remesa: ocupa su vencimiento.</summary>
public sealed record LineaRemesaViva(TipoDocumentoTesoreria Tipo, Guid DocumentoId, int NumeroVencimiento, decimal Importe, Guid? MovimientoId, Guid RemesaId, int RemesaNumero, EstadoRemesa EstadoRemesa);

/// <summary>Persistencia de las remesas de adeudos.</summary>
public interface IRepositorioRemesas
{
    void Agregar(RemesaAdeudos remesa);

    Task<RemesaAdeudos?> ObtenerAsync(Guid empresaId, Guid id, CancellationToken ct = default);

    Task<IReadOnlyList<RemesaAdeudos>> ListarAsync(Guid empresaId, CancellationToken ct = default);

    Task<int> SiguienteNumeroAsync(Guid empresaId, CancellationToken ct = default);

    /// <summary>Adeudos incluidos (que ocupan su vencimiento) de los documentos indicados.</summary>
    Task<IReadOnlyList<LineaRemesaViva>> LineasVivasAsync(Guid empresaId, IReadOnlyCollection<Guid> documentoIds, CancellationToken ct = default);

    /// <summary>Adeudo incluido cuyo cobro es el movimiento indicado (null si el cobro no es de una remesa).</summary>
    Task<LineaRemesaViva?> LineaDelCobroAsync(Guid empresaId, Guid movimientoId, CancellationToken ct = default);
}

/// <summary>Un vencimiento con lo que queda por cobrar de él.</summary>
public sealed record PendienteVencimiento(int Numero, DateOnly Fecha, decimal Importe, decimal Pendiente);

/// <summary>
/// Reparto de lo cobrado de un documento entre sus vencimientos. Lo cobrado con una remesa se imputa al
/// vencimiento de su adeudo; el resto de cobros (los registrados a mano contra el documento) se reparten
/// <b>FIFO</b>, cubriendo antes los vencimientos más antiguos.
/// </summary>
public static class RepartoVencimientos
{
    public static IReadOnlyList<PendienteVencimiento> Calcular(
        IReadOnlyList<VencimientoFacturaDto> vencimientos, decimal liquidado, IReadOnlyDictionary<int, decimal>? cobradoPorRemesa = null)
    {
        ArgumentNullException.ThrowIfNull(vencimientos);
        cobradoPorRemesa ??= new Dictionary<int, decimal>();

        var ordenados = vencimientos.OrderBy(v => v.Fecha).ThenBy(v => v.Numero).ToList();
        var pendientes = ordenados.ToDictionary(v => v.Numero, v => Math.Max(0m, v.Importe - cobradoPorRemesa.GetValueOrDefault(v.Numero)));
        var libre = Math.Max(0m, liquidado - cobradoPorRemesa.Values.Sum());
        foreach (var v in ordenados)
        {
            var aplicado = Math.Min(libre, pendientes[v.Numero]);
            pendientes[v.Numero] -= aplicado;
            libre -= aplicado;
        }

        return ordenados.Select(v => new PendienteVencimiento(v.Numero, v.Fecha, v.Importe, Redondeo.Dos(pendientes[v.Numero]))).ToList();
    }
}

/// <summary>Un vencimiento de cobro con su situación para remesarlo.</summary>
/// <param name="Domiciliable">El cliente tiene los datos para domiciliarlo (IBAN y, en SEPA, mandato).</param>
/// <param name="Motivo">Por qué no se puede domiciliar (si no se puede).</param>
/// <param name="RemesaNumero">Remesa en la que ya está (si está en una).</param>
public sealed record VencimientoRemesableDto(
    string Tipo, Guid DocumentoId, int Numero, int TotalPlazos, string Referencia, Guid? ClienteId, string ClienteNombre,
    DateOnly FechaVencimiento, decimal Importe, decimal Pendiente, bool Domiciliable, string? Motivo, Guid? RemesaId, int? RemesaNumero);

/// <summary>
/// Cartera remesable: los vencimientos de cobro (facturas emitidas y cartera inicial de clientes) con lo
/// que queda pendiente de cada uno, si el cliente se puede domiciliar y si ya van en una remesa.
/// </summary>
public sealed class CarteraRemesable
{
    private readonly IConsultaFacturas _facturas;
    private readonly IConsultaClientes _clientes;
    private readonly IConsultaTesoreria _movimientos;
    private readonly IRepositorioCarteraInicial _cartera;
    private readonly IRepositorioRemesas _remesas;

    public CarteraRemesable(IConsultaFacturas facturas, IConsultaClientes clientes, IConsultaTesoreria movimientos,
        IRepositorioCarteraInicial cartera, IRepositorioRemesas remesas)
    {
        _facturas = facturas;
        _clientes = clientes;
        _movimientos = movimientos;
        _cartera = cartera;
        _remesas = remesas;
    }

    /// <summary>Vencimientos pendientes de cobro de toda la empresa (para elegir qué remesar).</summary>
    public async Task<IReadOnlyList<VencimientoRemesableDto>> ListarAsync(Guid empresaId, DateOnly? hasta, FormatoRemesa formato, CancellationToken ct = default)
    {
        var facturas = (await _facturas.ListarAsync(empresaId, ct).ConfigureAwait(false))
            .Where(f => f.ClienteId is not null && string.Equals(f.Estado, "Emitida", StringComparison.OrdinalIgnoreCase) && f.Total > 0m)
            .Select(f => f.Id).ToList();
        var cartera = (await _cartera.ListarAsync(empresaId, SentidoMovimiento.Cobro, ct).ConfigureAwait(false))
            .Where(p => p.TerceroId is not null).Select(p => p.Id).ToList();

        var docs = await CalcularAsync(empresaId, facturas, cartera, formato, ct).ConfigureAwait(false);
        return docs.Where(d => d.Omision is null)
            .SelectMany(d => d.Vencimientos.Select(d.Vista))
            .Where(v => v.Pendiente > 0m && (hasta is null || v.FechaVencimiento <= hasta))
            .OrderBy(v => v.FechaVencimiento).ThenBy(v => v.ClienteNombre, StringComparer.CurrentCulture).ThenBy(v => v.Referencia, StringComparer.Ordinal)
            .ToList();
    }

    /// <summary>Situación de los documentos indicados, vencimiento a vencimiento.</summary>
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
            var liquidado = await _movimientos.LiquidadoPorDocumentosAsync(TipoDocumentoTesoreria.Factura, facturaIds, ct).ConfigureAwait(false);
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
                    cliente, formato, plazos, liquidado.GetValueOrDefault(id), vivas.GetValueOrDefault((TipoDocumentoTesoreria.Factura, id)) ?? []));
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

        return resultado;
    }
}

/// <summary>Un documento de cobro (factura o partida de cartera) con sus vencimientos y su situación.</summary>
internal sealed record DocumentoRemesable(
    TipoDocumentoTesoreria Tipo, Guid DocumentoId, string Referencia, Guid? ClienteId, string ClienteNombre, ClienteDto? Cliente,
    string? Omision, string? NoDomiciliable, IReadOnlyList<PendienteVencimiento> Vencimientos, IReadOnlyList<LineaRemesaViva> Vivas)
{
    public static DocumentoRemesable Omitido(TipoDocumentoTesoreria tipo, Guid id, string referencia, string motivo) =>
        new(tipo, id, referencia, null, string.Empty, null, motivo, null, [], []);

    public static DocumentoRemesable Crear(TipoDocumentoTesoreria tipo, Guid id, string referencia, Guid? clienteId, string clienteNombre, ClienteDto? cliente,
        FormatoRemesa formato, IReadOnlyList<VencimientoFacturaDto> plazos, decimal liquidado, IReadOnlyList<LineaRemesaViva> vivas)
    {
        var cobradoPorRemesa = vivas.Where(l => l.MovimientoId is not null)
            .GroupBy(l => l.NumeroVencimiento).ToDictionary(g => g.Key, g => g.Sum(l => l.Importe));
        var pendientes = RepartoVencimientos.Calcular(plazos, liquidado, cobradoPorRemesa);
        return new DocumentoRemesable(tipo, id, referencia, clienteId, clienteNombre, cliente, null, MotivoNoDomiciliable(cliente, formato), pendientes, vivas);
    }

    public int TotalPlazos => Vencimientos.Count;

    public LineaRemesaViva? Viva(int numero) => Vivas.FirstOrDefault(l => l.NumeroVencimiento == numero);

    public string Describir(int numero) => TotalPlazos > 1 ? $"{Referencia} · plazo {numero}/{TotalPlazos}" : Referencia;

    public VencimientoRemesableDto Vista(PendienteVencimiento v)
    {
        var viva = Viva(v.Numero);
        return new VencimientoRemesableDto(Tipo.ToString(), DocumentoId, v.Numero, TotalPlazos, Referencia, ClienteId, ClienteNombre, v.Fecha, v.Importe,
            v.Pendiente, NoDomiciliable is null, NoDomiciliable, viva?.RemesaId, viva?.RemesaNumero);
    }

    private static string? MotivoNoDomiciliable(ClienteDto? cliente, FormatoRemesa formato)
    {
        if (cliente is null || string.IsNullOrWhiteSpace(cliente.Iban))
        {
            return formato == FormatoRemesa.SepaXml ? "el cliente no tiene IBAN y mandato de domiciliación." : "el cliente no tiene IBAN.";
        }

        if (!CuentaIban.EsValido(cliente.Iban))
        {
            return $"el IBAN {CuentaIban.Formatear(cliente.Iban)} del cliente no es válido; corrígelo en su pestaña Bancos.";
        }

        if (formato == FormatoRemesa.SepaXml && !CuentaIban.EsSepa(cliente.Iban))
        {
            return $"la cuenta {CuentaIban.Formatear(cliente.Iban)} del cliente no es de la zona SEPA.";
        }

        if (formato == FormatoRemesa.SepaXml && (string.IsNullOrWhiteSpace(cliente.MandatoReferencia) || cliente.MandatoFecha is null))
        {
            return "el cliente no tiene IBAN y mandato de domiciliación.";
        }

        return null;
    }
}

/// <summary>Un adeudo listo para el fichero, con los datos del deudor.</summary>
internal sealed record AdeudoFichero(AdeudoRemesa Adeudo, string Iban, string? MandatoReferencia, DateOnly? MandatoFecha, string Concepto);

/// <summary>Datos de la empresa necesarios para cobrar por domiciliación.</summary>
internal sealed record AcreedorRemesa(string RazonSocial, string Nif, string Iban, string IdentificadorAcreedor);

/// <summary>Una remesa preparada: creada (sin guardar) con sus adeudos y lo que se dejó fuera.</summary>
internal sealed record RemesaPreparada(RemesaAdeudos Remesa, AcreedorRemesa Acreedor, IReadOnlyList<AdeudoFichero> Adeudos, IReadOnlyList<string> Omitidas);

/// <summary>
/// Caso de uso común a la remesa SEPA y al Cuaderno 19: elige los vencimientos (uno por adeudo, cada
/// uno con lo que queda pendiente de él), descarta los que ya van en otra remesa, crea la remesa con su
/// número y guarda el fichero que se entrega al banco. Así un vencimiento nunca se cobra dos veces.
/// </summary>
public sealed class GenerarRemesaAdeudos
{
    private readonly CarteraRemesable _cartera;
    private readonly IConsultaEmpresas _empresas;
    private readonly IRepositorioRemesas _remesas;
    private readonly IUnidadDeTrabajoTesoreria _unidad;
    private readonly IReloj _reloj;

    public GenerarRemesaAdeudos(CarteraRemesable cartera, IConsultaEmpresas empresas, IRepositorioRemesas remesas, IUnidadDeTrabajoTesoreria unidad, IReloj reloj)
    {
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

        var empresa = await _empresas.ObtenerAsync(empresaId, ct).ConfigureAwait(false);
        if (empresa is null)
        {
            return Resultado.Fallo<RemesaPreparada>(Error.NoEncontrado("empresa.no_encontrada", "La empresa no existe."));
        }

        if (string.IsNullOrWhiteSpace(empresa.Iban) || string.IsNullOrWhiteSpace(empresa.IdentificadorAcreedor))
        {
            return Resultado.Fallo<RemesaPreparada>(Error.Validacion("remesa.empresa_sin_datos_cobro", "Configura el IBAN y el identificador de acreedor de la empresa (Ajustes → Datos de cobro)."));
        }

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

        var hoy = DateOnly.FromDateTime(_reloj.AhoraUtc.UtcDateTime);
        var cargoMinimo = comando.FechaCobro ?? (formato == FormatoRemesa.SepaXml ? hoy.AddDays(3) : hoy);
        var adeudos = new List<AdeudoFichero>();
        var omitidas = new List<string>();
        var identificadores = new HashSet<string>(StringComparer.Ordinal);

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

            if (d.NoDomiciliable is not null)
            {
                omitidas.Add($"{d.Referencia}: {d.NoDomiciliable}");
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
                    omitidas.Add($"{texto}: ya está en la remesa nº {viva.RemesaNumero}.");
                    continue;
                }

                if (comando.VencimientoHasta is { } hasta && v.Fecha > hasta)
                {
                    omitidas.Add($"{texto}: vence el {v.Fecha.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)}, después del corte.");
                    continue;
                }

                var identificador = Limitar(d.TotalPlazos > 1 ? $"{d.Referencia}-{v.Numero}" : d.Referencia, 35);
                if (!identificadores.Add(identificador))
                {
                    identificador = $"{Limitar(identificador, 28)}-{adeudos.Count + 1}";
                    identificadores.Add(identificador);
                }

                var cargo = v.Fecha > cargoMinimo ? v.Fecha : cargoMinimo;
                var concepto = d.Tipo == TipoDocumentoTesoreria.Factura ? $"Factura {texto}" : texto;
                adeudos.Add(new AdeudoFichero(
                    new AdeudoRemesa(d.Tipo, d.DocumentoId, v.Numero, d.TotalPlazos, d.Referencia, d.ClienteId, d.ClienteNombre, v.Fecha, cargo, v.Pendiente, identificador),
                    d.Cliente!.Iban!, d.Cliente.MandatoReferencia, d.Cliente.MandatoFecha, concepto));
            }
        }

        if (adeudos.Count == 0)
        {
            return Resultado.Fallo<RemesaPreparada>(Error.Validacion("remesa.sin_adeudos",
                "Ninguno de los vencimientos seleccionados se puede domiciliar. " + string.Join(" ", omitidas)));
        }

        var numeroRemesa = await _remesas.SiguienteNumeroAsync(empresaId, ct).ConfigureAwait(false);
        var remesa = RemesaAdeudos.Crear(empresaId, numeroRemesa, formato, comando.Esquema, comando.Secuencia, adeudos.Select(a => a.Adeudo).ToList(), _reloj);
        if (remesa.EsFallo)
        {
            return Resultado.Fallo<RemesaPreparada>(remesa.Error);
        }

        var acreedor = new AcreedorRemesa(empresa.RazonSocial, empresa.Nif, empresa.Iban!, empresa.IdentificadorAcreedor!);
        return Resultado.Ok(new RemesaPreparada(remesa.Valor, acreedor, adeudos, omitidas));
    }

    /// <summary>Guarda la remesa con su fichero.</summary>
    internal async Task GuardarAsync(RemesaAdeudos remesa, string nombreArchivo, string fichero, CancellationToken ct)
    {
        remesa.AdjuntarFichero(nombreArchivo, fichero);
        _remesas.Agregar(remesa);
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
    }

    internal static string Limitar(string valor, int max) => valor.Length <= max ? valor : valor[..max];
}

/// <summary>
/// Caso de uso: genera una <b>remesa de adeudos directos SEPA</b> (fichero <c>pain.008.001.02</c>,
/// equivalente a la Norma 19). Un adeudo por <b>vencimiento</b>, con lo que queda pendiente de él y
/// cargado en su fecha (o en la fecha de cobro pedida, si es posterior); los adeudos se agrupan en un
/// bloque de pago por fecha de cargo. La remesa queda guardada con su número y su fichero, y sus
/// vencimientos no pueden volver a remesarse mientras no se anule la remesa o se devuelva el adeudo.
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
        var ahora = _reloj.AhoraUtc;
        var xml = Construir(p.Remesa, p.Acreedor, p.Adeudos, ahora);
        var nombre = string.Create(CultureInfo.InvariantCulture, $"remesa-{p.Remesa.Numero:D4}-{ahora:yyyyMMdd}.xml");
        await _generar.GuardarAsync(p.Remesa, nombre, xml, ct).ConfigureAwait(false);
        return Resultado.Ok(new RemesaSepaDto(xml, nombre, p.Adeudos.Count, p.Remesa.Total, p.Omitidas, p.Remesa.Id, p.Remesa.Numero));
    }

    private static string Construir(RemesaAdeudos remesa, AcreedorRemesa acreedor, IReadOnlyList<AdeudoFichero> adeudos, DateTimeOffset ahora)
    {
        static string Importe(decimal v) => Redondeo.Dos(v).ToString("F2", CultureInfo.InvariantCulture);
        static string Limitar(string v, int max) => GenerarRemesaAdeudos.Limitar(v, max);
        var mensajeId = string.Create(CultureInfo.InvariantCulture, $"REM{remesa.Numero:D5}-{ahora:yyyyMMddHHmmss}");

        // Un bloque de pago (PmtInf) por fecha de cargo: la fecha (ReqdColltnDt) es del bloque, no del adeudo.
        var bloques = adeudos.GroupBy(a => a.Adeudo.FechaCargo).OrderBy(g => g.Key).Select((g, i) => new XElement(
            Ns + "PmtInf",
            new XElement(Ns + "PmtInfId", $"{mensajeId}-{(i + 1).ToString(CultureInfo.InvariantCulture)}"),
            new XElement(Ns + "PmtMtd", "DD"),
            new XElement(Ns + "NbOfTxs", g.Count().ToString(CultureInfo.InvariantCulture)),
            new XElement(Ns + "CtrlSum", Importe(g.Sum(a => a.Adeudo.Importe))),
            new XElement(
                Ns + "PmtTpInf",
                new XElement(Ns + "SvcLvl", new XElement(Ns + "Cd", "SEPA")),
                new XElement(Ns + "LclInstrm", new XElement(Ns + "Cd", remesa.Esquema)),
                new XElement(Ns + "SeqTp", remesa.Secuencia)),
            new XElement(Ns + "ReqdColltnDt", g.Key.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)),
            new XElement(Ns + "Cdtr", new XElement(Ns + "Nm", Limitar(acreedor.RazonSocial, 70))),
            new XElement(Ns + "CdtrAcct", new XElement(Ns + "Id", new XElement(Ns + "IBAN", acreedor.Iban))),
            new XElement(Ns + "CdtrAgt", new XElement(Ns + "FinInstnId", new XElement(Ns + "Othr", new XElement(Ns + "Id", "NOTPROVIDED")))),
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
                new XElement(
                    Ns + "DrctDbtTx",
                    new XElement(
                        Ns + "MndtRltdInf",
                        new XElement(Ns + "MndtId", Limitar(a.MandatoReferencia ?? string.Empty, 35)),
                        new XElement(Ns + "DtOfSgntr", (a.MandatoFecha ?? a.Adeudo.FechaVencimiento).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)))),
                new XElement(Ns + "DbtrAgt", new XElement(Ns + "FinInstnId", new XElement(Ns + "Othr", new XElement(Ns + "Id", "NOTPROVIDED")))),
                new XElement(Ns + "Dbtr", new XElement(Ns + "Nm", Limitar(a.Adeudo.ClienteNombre, 70))),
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
                        new XElement(Ns + "InitgPty", new XElement(Ns + "Nm", Limitar(acreedor.RazonSocial, 70)))),
                    bloques)));

        return documento.Declaration + Environment.NewLine + documento.ToString();
    }
}
