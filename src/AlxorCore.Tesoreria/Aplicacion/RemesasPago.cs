using System.Globalization;
using AlxorCore.Gastos.Aplicacion;
using AlxorCore.Gastos.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Organizacion.Aplicacion.Modelos;
using AlxorCore.Organizacion.Aplicacion.Puertos;
using AlxorCore.Terceros.Aplicacion;
using AlxorCore.Tesoreria.Dominio;

namespace AlxorCore.Tesoreria.Aplicacion;

/// <summary>Persistencia de las remesas de pagos.</summary>
public interface IRepositorioRemesasPago
{
    void Agregar(RemesaPago remesa);

    Task<RemesaPago?> ObtenerAsync(Guid empresaId, Guid id, CancellationToken ct = default);

    /// <summary>La lista, las más recientes primero, sin sus ficheros.</summary>
    /// <param name="desde">El instante desde el que se generaron.</param>
    Task<IReadOnlyList<FilaRemesaPago>> ResumirAsync(Guid empresaId, FiltroRemesas filtro, DateTimeOffset? desde, DateTimeOffset? antesDe, int maximo, CancellationToken ct = default);

    /// <summary>Las de unos ficheros, por el identificador de su mensaje. Solo para consultar.</summary>
    Task<IReadOnlyList<RemesaPago>> PorMensajeAsync(Guid empresaId, IReadOnlyCollection<string> mensajes, CancellationToken ct = default);

    /// <summary>Las remesas a las que pertenecen unos vencimientos.</summary>
    Task<IReadOnlyList<Guid>> DeLineasAsync(Guid empresaId, IReadOnlyCollection<Guid> lineaIds, CancellationToken ct = default);

    Task<int> SiguienteNumeroAsync(Guid empresaId, CancellationToken ct = default);
}

/// <summary>Los vencimientos por pagar, con la cuenta a la que se paga cada uno y si puede ir en una remesa.</summary>
public sealed class CarteraDePagos
{
    private readonly ConsultarCartera _cartera;
    private readonly IConsultaEmpresas _empresas;
    private readonly DependenciasPago _dependencias;
    private readonly IReloj _reloj;

    public CarteraDePagos(ConsultarCartera cartera, IConsultaEmpresas empresas, IConsultaProveedores proveedores, IConsultaCuentasTerceros cuentas, ControlBloqueosTercero bloqueos, ICondicionesTerceros condiciones,
        IRepositorioCuentasBancarias bancos, IReloj reloj) =>
        (_cartera, _empresas, _dependencias, _reloj) = (cartera, empresas, new DependenciasPago(proveedores, cuentas, bloqueos, condiciones, bancos), reloj);

    /// <summary>Los vencimientos pendientes y los abonos, por orden de vencimiento.</summary>
    /// <param name="cuentaBancariaId">La cuenta de cargo. Null = la de los datos de cobro de la empresa.</param>
    public async Task<Resultado<IReadOnlyList<VencimientoPagableDto>>> VencimientosAsync(Guid empresaId, FormatoRemesaPago formato, Guid? cuentaBancariaId = null, DateOnly? hasta = null, CancellationToken ct = default)
    {
        var cargo = await CuentaAsync(empresaId, cuentaBancariaId, ct).ConfigureAwait(false);
        if (cargo.EsFallo)
        {
            return Resultado.Fallo<IReadOnlyList<VencimientoPagableDto>>(cargo.Error);
        }

        var lineas = (await _cartera.EjecutarAsync(empresaId, new FiltroCartera(SentidoMovimiento.Pago, Hasta: hasta), ct).ConfigureAwait(false)).Lineas;
        var destinos = await DestinosAsync(empresaId, lineas, formato, cargo.Valor, _reloj.Hoy, ct).ConfigureAwait(false);
        return Resultado.Ok<IReadOnlyList<VencimientoPagableDto>>(lineas.Select(l =>
        {
            var destino = destinos[l.DocumentoId];
            var motivo = MotivoDe(destino, formato);
            return new VencimientoPagableDto(l.Tipo, l.DocumentoId, l.Vencimiento ?? 1, l.Plazos, l.Numero, l.Registro, l.Concepto, l.TerceroId, destino.Nombre, l.Emision, l.Vence, l.Importe, l.Pendiente, l.FormaPago,
                destino.Cuenta is { } c ? CuentaIban.Formatear(c.Iban) : null, destino.Cuenta?.Titular, destino.Banco?.Id, destino.Banco?.Alias, motivo is null && l.Libre,
                motivo is null ? l.Efecto is { } e ? $"Está documentado en {e.ConArticulo}." : null : char.ToUpperInvariant(motivo[0]) + motivo[1..], destino.Bloqueado, l.RemesaId, l.Remesa);
        }).ToList());
    }

    /// <summary>Los gastos con algo por pagar que no está en una remesa, por su primer vencimiento.</summary>
    /// <param name="hasta">Los que vencen hasta ese día.</param>
    public async Task<Resultado<IReadOnlyList<GastoPagableDto>>> GastosAsync(Guid empresaId, Guid? cuentaBancariaId = null, DateOnly? hasta = null, CancellationToken ct = default)
    {
        var cargo = await CuentaAsync(empresaId, cuentaBancariaId, ct).ConfigureAwait(false);
        if (cargo.EsFallo)
        {
            return Resultado.Fallo<IReadOnlyList<GastoPagableDto>>(cargo.Error);
        }

        var hoy = _reloj.Hoy;
        var lineas = (await _cartera.EjecutarAsync(empresaId, new FiltroCartera(SentidoMovimiento.Pago), ct).ConfigureAwait(false)).Lineas
            .Where(l => l.Tipo == TipoDocumentoTesoreria.Gasto && l.Pendiente > 0m && l.Libre).ToList();
        var destinos = await DestinosAsync(empresaId, lineas, null, cargo.Valor, hoy, ct).ConfigureAwait(false);
        return Resultado.Ok<IReadOnlyList<GastoPagableDto>>(lineas.GroupBy(l => l.DocumentoId).Select(g =>
            {
                var (primera, destino) = (g.First(), destinos[g.Key]);
                return new GastoPagableDto(
                    g.Key, primera.Concepto ?? primera.Numero, primera.Numero == primera.Registro ? null : primera.Numero, primera.TerceroId, destino.Nombre, primera.Emision,
                    primera.Vence, g.Count(), primera.Plazos, primera.Vence < hoy, Redondeo.Dos(g.Sum(l => l.Pendiente)),
                    destino.Cuenta is { } c ? CuentaIban.Formatear(c.Iban) : null, destino.Cuenta?.Titular, destino.Banco?.Id, destino.Banco?.Alias,
                    destino.Motivo is null, destino.Motivo, destino.Motivo is null && destino.MotivoTransferencia is null, destino.MotivoTransferencia, destino.Bloqueado,
                    destino.Motivo is null && destino.MotivoConfirming is null, destino.MotivoConfirming, destino.Medio, destino.FormaPago);
            })
            .Where(g => hasta is null || g.Vence <= hasta).OrderBy(g => g.Vence).ThenBy(g => g.ProveedorNombre, StringComparer.CurrentCultureIgnoreCase).ToList());
    }

    /// <summary>Lo pendiente de unos documentos.</summary>
    internal async Task<IReadOnlyList<LineaCartera>> DeAsync(Guid empresaId, IReadOnlyCollection<Guid> documentos, CancellationToken ct) =>
        (await _cartera.EjecutarAsync(empresaId, new FiltroCartera(SentidoMovimiento.Pago) { Documentos = documentos }, ct).ConfigureAwait(false)).Lineas;

    /// <param name="formato">Null = se quieren los motivos de los dos.</param>
    internal Task<IReadOnlyDictionary<Guid, DestinoPago>> DestinosAsync(Guid empresaId, IEnumerable<LineaCartera> lineas, FormatoRemesaPago? formato, string? ibanCargo, DateOnly fecha, CancellationToken ct) =>
        Pagos.DestinosAsync(empresaId, lineas.Select(l => l.Pendiente < 0m && formato is { } f
            // Un abono se descuenta de lo que se paga, sea cual sea la forma de pago con la que se registró.
            ? DocumentoDePago.De(l) with { Medio = f == FormatoRemesaPago.Confirming ? MedioPago.Confirming : MedioPago.Transferencia } : DocumentoDePago.De(l)).ToList(), ibanCargo, fecha, _dependencias, ct);

    /// <summary>Por qué no puede ir en una remesa de ese formato. Null si puede.</summary>
    internal static string? MotivoDe(DestinoPago destino, FormatoRemesaPago formato) => destino.Motivo ?? (formato == FormatoRemesaPago.Confirming ? destino.MotivoConfirming : destino.MotivoTransferencia);

    private async Task<Resultado<string?>> CuentaAsync(Guid empresaId, Guid? cuentaBancariaId, CancellationToken ct)
    {
        if (await _empresas.ObtenerAsync(empresaId, ct).ConfigureAwait(false) is not { } empresa)
        {
            return Resultado.Fallo<string?>(Error.NoEncontrado("empresa.no_encontrada", "La empresa no existe."));
        }

        if (cuentaBancariaId is null && string.IsNullOrWhiteSpace(empresa.Iban))
        {
            return Resultado.Ok<string?>(null);
        }

        var cargo = await Pagos.CuentaCargoAsync(empresaId, empresa, cuentaBancariaId, _dependencias.Bancos, ct).ConfigureAwait(false);
        return cargo.EsFallo ? Resultado.Fallo<string?>(cargo.Error) : Resultado.Ok<string?>(cargo.Valor.Iban);
    }
}

/// <summary>Los ficheros que se entregan al banco para que pague.</summary>
public sealed class FicherosDePago
{
    private readonly IRepositorioCuentasBancarias _bancos;
    private readonly IConsultaProveedores _proveedores;
    private readonly IDestinatariosCorreo _correos;
    private readonly IAvisosPeticion _avisos;
    private readonly IReloj _reloj;

    public FicherosDePago(IRepositorioCuentasBancarias bancos, IConsultaProveedores proveedores, IDestinatariosCorreo correos, IAvisosPeticion avisos, IReloj reloj) =>
        (_bancos, _proveedores, _correos, _avisos, _reloj) = (bancos, proveedores, correos, avisos, reloj);

    /// <summary>Rehace el fichero de una remesa guardada, con su cuenta de cargo.</summary>
    internal async Task<Error?> RehacerAsync(RemesaPago remesa, EmpresaDto empresa, CancellationToken ct) =>
        await GenerarAsync(remesa, empresa, await CuentaAsync(remesa, ct).ConfigureAwait(false), ct).ConfigureAwait(false);

    /// <summary>Construye el fichero de la remesa con lo que lleva en ese momento.</summary>
    internal async Task<Error?> GenerarAsync(RemesaPago remesa, EmpresaDto empresa, CuentaCargoPago cargo, CancellationToken ct)
    {
        var ahora = _reloj.Ahora;
        var nombre = string.Create(CultureInfo.InvariantCulture, $"{remesa.Numero:D5}-{remesa.FechaEjecucion:yyyyMMdd}");
        if (remesa.Formato == FormatoRemesaPago.Confirming)
        {
            if (cargo.Confirming == FormatoConfirming.Cuaderno68 && FicheroConfirming.PagosCuaderno68(remesa) > FicheroConfirming.PagosMaximosCuaderno68)
            {
                return Error.Validacion("remesa.demasiados_pagos", $"El Cuaderno 68 admite hasta {FicheroConfirming.PagosMaximosCuaderno68} pagos por remesa: repártelos en varias.");
            }

            remesa.AdjuntarFichero($"confirming-{nombre}.txt", FicheroConfirming.Construir(remesa, empresa, cargo, await ProveedoresAsync(remesa, ct).ConfigureAwait(false)), null);
            return null;
        }

        var mensaje = FicheroTransferencias.Identificador(remesa.Numero, ahora);
        remesa.AdjuntarFichero($"transferencias-{nombre}.xml",
            FicheroTransferencias.Construir(remesa, new OrdenanteDePagos(empresa.RazonSocial, cargo.NifSufijo(empresa.Nif), remesa.IbanCargo, cargo.Bic, cargo.Version), mensaje, ahora), mensaje);
        return null;
    }

    /// <summary>La cuenta de cargo de una remesa ya generada, esté como esté en el maestro.</summary>
    private async Task<CuentaCargoPago> CuentaAsync(RemesaPago remesa, CancellationToken ct) =>
        CuentaCargoPago.De(remesa.CuentaBancariaId is { } id ? await _bancos.ObtenerAsync(remesa.EmpresaId, id, ct).ConfigureAwait(false) : null, remesa.IbanCargo);

    /// <summary>En un confirming el banco trata con el proveedor: necesita su domicilio y su correo.</summary>
    private async Task<IReadOnlyDictionary<Guid, ProveedorDeConfirming>> ProveedoresAsync(RemesaPago remesa, CancellationToken ct)
    {
        var suyos = new Dictionary<Guid, ProveedorDeConfirming>();
        foreach (var id in remesa.Lineas.Where(l => l.Estado == EstadoLineaPago.Incluida).Select(l => l.ProveedorId).OfType<Guid>().Distinct())
        {
            if (await _proveedores.ObtenerAsync(id, ct).ConfigureAwait(false) is not { } proveedor)
            {
                continue;
            }

            var correos = await _correos.DeProveedorAsync(id, UsoCorreo.Pagos, ct).ConfigureAwait(false);
            suyos[id] = ProveedorDeConfirming.De(proveedor, correos.OrderByDescending(c => c.Recomendado).Select(c => c.Email).FirstOrDefault() ?? proveedor.Email);
        }

        if (suyos.Values.Where(p => p.Falta.Count > 0).Select(p => $"{p.Nombre} ({string.Join(", ", p.Falta)})").ToList() is { Count: > 0 } incompletos)
        {
            _avisos.Avisar($"Datos obligatorios del confirming sin completar en la ficha del proveedor: {string.Join("; ", incompletos)}.");
        }

        return suyos;
    }

    /// <summary>El primer día, después de uno, en el que trabajan los bancos.</summary>
    public static DateOnly SiguienteLaborable(DateOnly dia)
    {
        do
        {
            dia = dia.AddDays(1);
        }
        while (dia.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday);

        return dia;
    }
}

/// <summary>La aprobación de las remesas de pagos, cuando la empresa la pide por su importe.</summary>
public sealed class AprobacionDeRemesas
{
    /// <summary>El código con el que las conoce Aprobaciones.</summary>
    public const string TipoDocumento = "RemesaPago";

    private readonly IFlujoAprobaciones _aprobaciones;
    private readonly IUsuariosDeEmpresa _usuarios;

    public AprobacionDeRemesas(IFlujoAprobaciones aprobaciones, IUsuariosDeEmpresa usuarios) => (_aprobaciones, _usuarios) = (aprobaciones, usuarios);

    private static DocumentoPorAprobar PorAprobar(RemesaPago remesa) => new(TipoDocumento, remesa.Total);

    internal Task<bool> RequiereAsync(RemesaPago remesa, CancellationToken ct) => _aprobaciones.RequiereAprobacionAsync(remesa.EmpresaId, PorAprobar(remesa), ct);

    /// <summary>Después de guardar la remesa: avisa a quien tiene que aprobarla.</summary>
    internal async Task AbrirAsync(RemesaPago remesa, CancellationToken ct) =>
        await _aprobaciones.AbrirSolicitudAsync(remesa.EmpresaId, PorAprobar(remesa), remesa.Id, $"Remesa de pagos nº {remesa.Numero}", (await _usuarios.ActualAsync(ct).ConfigureAwait(false)).Id ?? Guid.Empty, ct).ConfigureAwait(false);

    internal Task AnularAsync(RemesaPago remesa, CancellationToken ct) => _aprobaciones.AnularSolicitudAsync(remesa.EmpresaId, TipoDocumento, remesa.Id, ct);
}

/// <summary>
/// Genera una remesa de pagos: agrupa los vencimientos en transferencias, descuenta los abonos y construye el fichero del banco. Lo que no se puede pagar con ella se queda fuera, con su motivo.
/// </summary>
public sealed class GenerarRemesaPago
{
    private readonly CarteraDePagos _cartera;
    private readonly IConsultaGastos _gastos;
    private readonly IConsultaEmpresas _empresas;
    private readonly IRepositorioCuentasBancarias _cuentas;
    private readonly IRepositorioRemesasPago _remesas;
    private readonly OperacionesDeRemesa _banco;
    private readonly AprobacionDeRemesas _aprobacion;
    private readonly GestionRemesasPago _gestion;
    private readonly FicherosDePago _ficheros;
    private readonly IUnidadDeTrabajoTesoreria _unidad;
    private readonly IUsuariosDeEmpresa _usuarios;
    private readonly IReloj _reloj;

    public GenerarRemesaPago(CarteraDePagos cartera, IConsultaGastos gastos, IConsultaEmpresas empresas, IRepositorioCuentasBancarias cuentas, IRepositorioRemesasPago remesas, OperacionesDeRemesa banco,
        AprobacionDeRemesas aprobacion, GestionRemesasPago gestion, FicherosDePago ficheros, IUnidadDeTrabajoTesoreria unidad, IUsuariosDeEmpresa usuarios, IReloj reloj)
    {
        (_cartera, _gastos, _empresas, _cuentas, _remesas, _banco) = (cartera, gastos, empresas, cuentas, remesas, banco);
        (_aprobacion, _gestion, _ficheros, _unidad, _usuarios, _reloj) = (aprobacion, gestion, ficheros, unidad, usuarios, reloj);
    }

    /// <summary>Un vencimiento que va en la remesa, con lo que se paga de él.</summary>
    private sealed record Elegido(LineaCartera Linea, decimal Importe, DestinoPago Destino, DateOnly Cargo)
    {
        public string? Iban => CuentaIban.Normalizar(Destino.Cuenta?.Iban);

        /// <summary>A quién se paga.</summary>
        public (string Proveedor, string? Iban) Destinatario => (Linea.TerceroId?.ToString() ?? Destino.Nombre, Iban);
    }

    public async Task<Resultado<RemesaPagoGenerada>> EjecutarAsync(Guid empresaId, GenerarRemesaPagoComando comando, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(comando);
        var sueltos = (comando.Vencimientos ?? []).DistinctBy(v => (v.Tipo, v.DocumentoId, v.Numero)).ToList();
        var enteros = (comando.GastoIds ?? []).Distinct().ToList();
        if (sueltos.Count == 0 && enteros.Count == 0)
        {
            return Fallo(Error.Validacion("pagos.sin_gastos", "Selecciona al menos un vencimiento para pagar."));
        }

        if (!Enum.IsDefined(comando.Formato))
        {
            return Fallo(Error.Validacion("remesa.formato_no_valido", "Indica el formato de la remesa: transferencia o confirming."));
        }

        if (await _empresas.ObtenerAsync(empresaId, ct).ConfigureAwait(false) is not { } empresa)
        {
            return Fallo(Error.NoEncontrado("empresa.no_encontrada", "La empresa no existe."));
        }

        var cargo = await Pagos.CuentaCargoAsync(empresaId, empresa, comando.CuentaBancariaId, _cuentas, ct).ConfigureAwait(false);
        if (cargo.EsFallo)
        {
            return Fallo(cargo.Error);
        }

        var hoy = _reloj.Hoy;
        var fecha = comando.Fecha ?? FicherosDePago.SiguienteLaborable(hoy);
        if (fecha < hoy)
        {
            return Fallo(FechaPasada);
        }

        // Un vencimiento no puede ir en dos remesas hechas a la vez, ni pagarse por otro lado mientras se prepara.
        await _unidad.BloquearAsync(Turnos.Remesas(empresaId), ct).ConfigureAwait(false);
        var documentos = sueltos.Select(v => v.DocumentoId).Concat(enteros).Distinct().ToList();
        await _banco.BloquearSaldosAsync(documentos, ct).ConfigureAwait(false);

        var omitidos = new List<string>();
        var pendiente = (await _cartera.DeAsync(empresaId, documentos, ct).ConfigureAwait(false)).ToLookup(l => l.DocumentoId);
        var pedidos = new List<(LineaCartera Linea, decimal Importe)>();
        foreach (var id in enteros)
        {
            pedidos.AddRange(pendiente[id].Select(l => (l, l.Pendiente)));
            if (!pendiente[id].Any())
            {
                omitidos.Add(await SinPendienteAsync(id, null, ct).ConfigureAwait(false));
            }
        }

        foreach (var v in sueltos.Where(v => !enteros.Contains(v.DocumentoId)))
        {
            if (pendiente[v.DocumentoId].Where(l => l.Tipo == v.Tipo && (l.Vencimiento ?? 1) == v.Numero).MaxBy(l => l.Libre) is not { } linea)
            {
                omitidos.Add(await SinPendienteAsync(v.DocumentoId, v.Numero, ct).ConfigureAwait(false));
                continue;
            }

            var importe = v.Importe is { } escrito ? Redondeo.Dos(escrito) : linea.Pendiente;
            if (Math.Sign(importe) != Math.Sign(linea.Pendiente) || Math.Abs(importe) > Math.Abs(linea.Pendiente))
            {
                omitidos.Add($"{Nombre(linea)}: el importe indicado, {Redondeo.Formatear(importe)} €, no corresponde a los {Redondeo.Formatear(linea.Pendiente)} € pendientes.");
                continue;
            }

            pedidos.Add((linea, importe));
        }

        var elegidos = await ElegirAsync(empresaId, pedidos, comando.Formato, cargo.Valor.Iban, fecha, omitidos, ct).ConfigureAwait(false);
        if (elegidos.Count == 0)
        {
            return Fallo(Error.Validacion("pagos.sin_pagos", "Ninguno de los vencimientos seleccionados se puede pagar. " + string.Join(" ", omitidos)));
        }

        var numero = await _remesas.SiguienteNumeroAsync(empresaId, ct).ConfigureAwait(false);
        var remesa = RemesaPago.Crear(empresaId, numero, comando.Formato, EnTransferencias(elegidos, comando.Agrupar, numero),
            new DatosRemesaPago(cargo.Valor.Id, cargo.Valor.Iban, fecha, comando.Agrupar, comando.CargoUnico, comando.Inmediata, comando.Notas), await _usuarios.ActualAsync(ct).ConfigureAwait(false), _reloj);
        if (remesa.EsFallo)
        {
            return Fallo(remesa.Error);
        }

        if (await _ficheros.GenerarAsync(remesa.Valor, empresa, cargo.Valor, ct).ConfigureAwait(false) is { } noSale)
        {
            return Fallo(noSale);
        }

        var aprobar = await _aprobacion.RequiereAsync(remesa.Valor, ct).ConfigureAwait(false);
        if (aprobar)
        {
            remesa.Valor.PedirAprobacion();
        }

        _remesas.Agregar(remesa.Valor);
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        if (aprobar)
        {
            await _aprobacion.AbrirAsync(remesa.Valor, ct).ConfigureAwait(false);
        }

        return Resultado.Ok(new RemesaPagoGenerada(await _gestion.FichaAsync(remesa.Valor, ct).ConfigureAwait(false), omitidos));
    }

    /// <summary>Los que se pueden pagar, con el día en que los carga el banco. Los demás van a <paramref name="omitidos"/>.</summary>
    private async Task<List<Elegido>> ElegirAsync(Guid empresaId, List<(LineaCartera Linea, decimal Importe)> pedidos, FormatoRemesaPago formato, string ibanCargo, DateOnly fecha, List<string> omitidos, CancellationToken ct)
    {
        var destinos = await _cartera.DestinosAsync(empresaId, pedidos.Select(p => p.Linea), formato, ibanCargo, fecha, ct).ConfigureAwait(false);
        var elegidos = new List<Elegido>();
        foreach (var (linea, importe) in pedidos)
        {
            var destino = destinos[linea.DocumentoId];
            if ((linea.Efecto is { } efecto ? $"está documentado en {efecto.ConArticulo}." : linea.Remesa is { } otra ? $"ya está en la remesa de pagos nº {otra}." : CarteraDePagos.MotivoDe(destino, formato)) is { } motivo)
            {
                omitidos.Add($"{Nombre(linea)}: {motivo}");
                continue;
            }

            elegidos.Add(new Elegido(linea, importe, destino, RemesaPago.CargoDe(formato, linea.Vence, fecha)));
        }

        // Los abonos se descuentan del pago más alto a ese proveedor. Si lo superan no hay nada que transferirle.
        foreach (var grupo in elegidos.GroupBy(e => e.Destinatario).Where(g => g.Any(e => e.Importe < 0m)).ToList())
        {
            var pagos = grupo.Where(e => e.Importe > 0m).GroupBy(e => e.Cargo).OrderByDescending(g => g.Sum(e => e.Importe)).FirstOrDefault();
            var abonos = grupo.Where(e => e.Importe < 0m).ToList();
            elegidos.RemoveAll(e => abonos.Contains(e));
            if (pagos is not null && pagos.Sum(e => e.Importe) + abonos.Sum(e => e.Importe) > 0m)
            {
                elegidos.AddRange(abonos.Select(a => a with { Cargo = pagos.Key }));
                continue;
            }

            omitidos.AddRange(abonos.Select(a => $"{Nombre(a.Linea)}: el abono no se puede descontar porque supera lo que se paga a {a.Destino.Nombre} en la remesa. Compénsalo con sus facturas."));
            var suyas = grupo.Where(e => e.Importe > 0m).ToList();
            elegidos.RemoveAll(e => suyas.Contains(e));
            omitidos.AddRange(suyas.Select(e => $"{Nombre(e.Linea)}: {e.Destino.Nombre} tiene abonos en la selección por un importe mayor."));
        }

        return elegidos;
    }

    /// <summary>Reparte los vencimientos en transferencias: una por factura o, agrupados o con abonos, una por proveedor, cuenta y día.</summary>
    private static List<PagoDeRemesa> EnTransferencias(List<Elegido> elegidos, bool agrupar, int numero)
    {
        var conAbonos = elegidos.Where(e => e.Importe < 0m).Select(e => (e.Destinatario, e.Cargo)).ToHashSet();
        var orden = 0;
        return elegidos.GroupBy(e => (e.Destinatario, e.Cargo, Documento: agrupar || conAbonos.Contains((e.Destinatario, e.Cargo)) ? Guid.Empty : e.Linea.DocumentoId))
            .OrderBy(g => g.Key.Cargo).ThenBy(g => g.First().Destino.Nombre, StringComparer.CurrentCultureIgnoreCase).ThenBy(g => g.Min(e => e.Linea.Vence)).ThenBy(g => g.First().Linea.Numero, StringComparer.Ordinal)
            .SelectMany(g =>
            {
                var transferencia = string.Create(CultureInfo.InvariantCulture, $"PAG{numero:D5}-{++orden:D4}");
                return g.Select(e => new PagoDeRemesa(e.Linea.Tipo, e.Linea.DocumentoId, e.Linea.Vencimiento ?? 1, e.Linea.Plazos, e.Linea.Numero, e.Linea.Registro == e.Linea.Numero ? null : e.Linea.Registro, e.Linea.TerceroId,
                    e.Destino.Nombre, e.Linea.Emision, e.Linea.Vence, e.Cargo, e.Importe, transferencia, e.Iban, e.Destino.Cuenta?.Bic, e.Destino.Cuenta?.Titular));
            }).ToList();
    }

    /// <summary>Por qué no hay nada que pagar de un documento o de uno de sus vencimientos.</summary>
    private async Task<string> SinPendienteAsync(Guid documentoId, int? plazo, CancellationToken ct)
    {
        if (await _gastos.ObtenerAsync(documentoId, ct).ConfigureAwait(false) is not { } g)
        {
            return $"{documentoId}: el documento no existe o ya está pagado.";
        }

        var nombre = g.NumeroFacturaProveedor ?? g.Concepto;
        return EstadosGasto.Computa(g.Estado) ? $"{(plazo is { } n && g.Plazos.Count > 1 ? $"{nombre} · plazo {n}" : nombre)}: ya está pagado."
            : $"{nombre}: {(g.Estado == nameof(EstadoGasto.Anulado) ? "está anulado" : "está pendiente de aprobación")}.";
    }

    /// <summary>El número del proveedor o, si no lo hay, el concepto.</summary>
    private static string Nombre(LineaCartera l)
    {
        var nombre = l.Numero == l.Registro && !string.IsNullOrWhiteSpace(l.Concepto) ? l.Concepto : l.Numero;
        return l is { Vencimiento: { } n, Plazos: > 1 } ? $"{nombre} · plazo {n}/{l.Plazos}" : nombre;
    }

    internal static readonly Error FechaPasada = Error.Validacion("remesa.fecha_pasada", "La fecha de ejecución no puede ser anterior a hoy.");

    private static Resultado<RemesaPagoGenerada> Fallo(Error error) => Resultado.Fallo<RemesaPagoGenerada>(error);
}
