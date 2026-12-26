using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Recepcion.Dominio;
using AlxorCore.Terceros.Aplicacion;

namespace AlxorCore.Recepcion.Aplicacion;

/// <summary>Vista de una factura recibida (no incluye el binario del adjunto).</summary>
public sealed record FacturaRecibidaDto(
    Guid Id, string Origen, DateTimeOffset FechaRecepcion, string? RemitenteCorreo, string? AsuntoCorreo,
    string NombreArchivo, string TipoContenido, long TamanoBytes, string Estado,
    Guid? ProveedorId, string? ProveedorTexto, string? NumeroFactura, DateOnly? FechaFactura,
    decimal? BaseImponible, string? CodigoIva, decimal? PorcentajeIrpf, Guid? GastoId, string? MotivoRechazo)
{
    public static FacturaRecibidaDto Desde(FacturaRecibida f) => new(
        f.Id, f.Origen.ToString(), f.FechaRecepcion, f.RemitenteCorreo, f.AsuntoCorreo,
        f.NombreArchivo, f.TipoContenido, f.Tamano, f.Estado.ToString(),
        f.ProveedorId, f.ProveedorTexto, f.NumeroFactura, f.FechaFactura,
        f.BaseImponible, f.CodigoIva, f.PorcentajeIrpf, f.GastoId, f.MotivoRechazo)
    {
        Total = f.Total, Divisa = f.Divisa, Formato = f.Formato, NumeroRegistro = f.NumeroRegistro, RecibidaPor = f.RecibidaPor, ResueltaPor = f.ResueltaPor, ResueltaEn = f.ResueltaEn,
        Leida = f.Leida, Archivos = f.Archivos.Select(a => new ArchivoRecibidoDto(a.Id, a.Nombre, a.Tipo, a.Tamano)).ToList(),
    };

    /// <summary>El de la factura, en su moneda.</summary>
    public decimal? Total { get; init; }

    public string? Divisa { get; init; }

    /// <summary>Cómo se han leído sus datos. Null = no se ha intentado todavía.</summary>
    public FormatoFactura? Formato { get; init; }

    /// <summary>El de su factura de compra.</summary>
    public string? NumeroRegistro { get; init; }

    public string? RecibidaPor { get; init; }

    public string? ResueltaPor { get; init; }

    public DateTimeOffset? ResueltaEn { get; init; }

    /// <summary>Lo leído del documento. Solo al abrirla.</summary>
    public FacturaLeida? Leida { get; init; }

    /// <summary>Los demás ficheros de la misma factura.</summary>
    public IReadOnlyList<ArchivoRecibidoDto> Archivos { get; init; } = [];
}

public sealed record ArchivoRecibidoDto(Guid Id, string Nombre, string Tipo, long Tamano);

public enum SituacionRecibida
{
    Pendiente = 1,
    Registrada = 2,
    Rechazada = 3,
}

/// <param name="Desde">La fecha de recepción.</param>
/// <param name="Texto">En el proveedor, el número, el remitente, el asunto, el nombre del fichero y el texto del documento.</param>
public sealed record FiltroRecibidas(SituacionRecibida? Situacion = null, Guid? ProveedorId = null, DateOnly? Desde = null, DateOnly? Hasta = null, string? Texto = null);

/// <param name="HayMas">Hay más de las que se devuelven.</param>
/// <param name="Pendientes">Las que esperan en la empresa, con independencia del filtro.</param>
public sealed record ListaRecibidas(IReadOnlyList<FacturaRecibidaDto> Facturas, bool HayMas, int Pendientes);

/// <summary>Contenido descargable de un adjunto.</summary>
public sealed record ContenidoAdjunto(string NombreArchivo, string TipoContenido, byte[] Contenido);

/// <summary>Repositorio de facturas recibidas (escritura).</summary>
public interface IRepositorioFacturasRecibidas
{
    Task<FacturaRecibida?> ObtenerPorIdAsync(Guid id, CancellationToken ct = default);

    /// <summary>Las que se registraron en esa factura de compra.</summary>
    Task<IReadOnlyList<FacturaRecibida>> DeGastoAsync(Guid empresaId, Guid gastoId, CancellationToken ct = default);

    /// <summary>La recibida que tiene alguna de esas huellas, si la hay.</summary>
    Task<FacturaRecibidaDto?> ConHuellaAsync(Guid empresaId, IReadOnlyCollection<string> huellas, CancellationToken ct = default);

    /// <summary>El proveedor de las facturas ya registradas que envió ese remitente, si siempre es el mismo.</summary>
    Task<Guid?> ProveedorDeRemitenteAsync(Guid empresaId, string remitente, CancellationToken ct = default);

    void Agregar(FacturaRecibida factura);
}

/// <summary>Consultas de lectura de facturas recibidas.</summary>
public interface IConsultaFacturasRecibidas
{
    Task<FacturaRecibidaDto?> ObtenerAsync(Guid id, CancellationToken ct = default);

    Task<IReadOnlyList<FacturaRecibidaDto>> ListarAsync(Guid empresaId, string? estado = null, CancellationToken ct = default);

    /// <summary>Las últimas que cumplen el filtro, sin su contenido.</summary>
    Task<ListaRecibidas> BuscarAsync(Guid empresaId, FiltroRecibidas filtro, int limite, CancellationToken ct = default);

    /// <param name="archivoId">Null = el documento principal.</param>
    Task<ContenidoAdjunto?> ObtenerContenidoAsync(Guid id, Guid? archivoId = null, CancellationToken ct = default);
}

/// <summary>Unidad de trabajo del módulo Recepción.</summary>
public interface IUnidadDeTrabajoRecepcion : IUnidadDeTrabajo;

// --------------------------------------------------------------------------------------------
//  Puerto de contabilización (la costura que permite crecer a partida doble sin rehacer nada)
// --------------------------------------------------------------------------------------------

/// <summary>
/// Datos con los que se contabiliza una factura de proveedor. <paramref name="NumeroFactura"/> es el nº
/// con el que la expidió el proveedor (va al gasto, al libro de recibidas y al SII); el NIF, si el
/// proveedor es de la ficha, se toma de ella. Sin <paramref name="PorcentajeIrpf"/>, la retención es la de su ficha.
/// <paramref name="Lineas"/> reparte la base por artículos (la factura de un pedido), para llevar cada uno a su cuenta y
/// a su centro de coste; con <paramref name="CentroCosteId"/> (el del pedido) va todo a ese.
/// </summary>
public sealed record DatosContabilizacion(
    Guid? ProveedorId, string? ProveedorTexto, string Concepto, DateOnly Fecha,
    decimal BaseImponible, string CodigoIva, decimal? PorcentajeIrpf,
    string? NumeroFactura = null,
    string? ProveedorNif = null,
    Guid? CentroCosteId = null);

/// <summary>Resultado de contabilizar: el gasto generado (y, en el futuro, el asiento).</summary>
public sealed record ResultadoContabilizacion(Guid GastoId, Guid? AsientoId = null);

/// <summary>
/// Contabiliza una factura de proveedor. Hoy el único adaptador crea un <c>Gasto</c> con IVA
/// soportado (modo "un libro"); una futura implementación de partida doble generará además el
/// asiento contable. El resto del módulo no cambia: solo se sustituye este adaptador.
/// </summary>
public interface IContabilizador
{
    /// <summary>
    /// Contabiliza la factura creando un gasto. <paramref name="solicitanteUsuarioId"/> es el usuario
    /// que la contabiliza: si no es vacío y el gasto supera el umbral de aprobación, el gasto quedará
    /// pendiente de aprobación (no se contabiliza hasta validarlo). Los flujos sin usuario pasan
    /// <c>Guid.Empty</c> y no pasan por el control.
    /// </summary>
    Task<Resultado<ResultadoContabilizacion>> ContabilizarAsync(Guid empresaId, DatosContabilizacion datos, Guid solicitanteUsuarioId, CancellationToken ct = default);
}

// --------------------------------------------------------------------------------------------
//  Comandos
// --------------------------------------------------------------------------------------------

/// <summary>Alta manual de una factura en la bandeja (subiendo el PDF en base64).</summary>
public sealed record RecibirFacturaComando(
    string NombreArchivo, string ContenidoBase64, string? TipoContenido = null,
    string? RemitenteCorreo = null, string? AsuntoCorreo = null);

/// <summary>Validación (revisión humana) de una factura recibida.</summary>
public sealed record ValidarFacturaComando(
    decimal BaseImponible, DateOnly? FechaFactura, Guid? ProveedorId = null, string? ProveedorTexto = null,
    string? NumeroFactura = null, string? CodigoIva = null, decimal PorcentajeIrpf = 0m);

/// <summary>Rechazo de una factura recibida.</summary>
public sealed record RechazarFacturaComando(string? Motivo = null);

// --------------------------------------------------------------------------------------------
//  Casos de uso
// --------------------------------------------------------------------------------------------

/// <summary>Da entrada a una factura que sube un usuario.</summary>
public sealed class RecibirFactura
{
    private readonly EntradaDeFacturas _entrada;
    private readonly IUnidadDeTrabajoRecepcion _unidad;
    private readonly IUsuariosDeEmpresa _usuarios;

    public RecibirFactura(EntradaDeFacturas entrada, IUnidadDeTrabajoRecepcion unidad, IUsuariosDeEmpresa usuarios) => (_entrada, _unidad, _usuarios) = (entrada, unidad, usuarios);

    public async Task<Resultado<FacturaRecibidaDto>> EjecutarAsync(Guid empresaId, RecibirFacturaComando comando, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(comando);
        if (string.IsNullOrWhiteSpace(comando.NombreArchivo))
        {
            return Fallo(Error.Validacion("recepcion.archivo_vacio", "El documento debe tener un nombre de archivo."));
        }

        byte[] contenido;
        try
        {
            contenido = Convert.FromBase64String(comando.ContenidoBase64 ?? string.Empty);
        }
        catch (FormatException)
        {
            return Fallo(Error.Validacion("recepcion.base64_invalido", "El contenido del archivo no es un base64 válido."));
        }

        var quien = (await _usuarios.ActualAsync(ct).ConfigureAwait(false)).Nombre;
        var entrada = await _entrada.RecibirAsync(empresaId, new Remesa(OrigenRecepcion.Manual, comando.RemitenteCorreo, comando.AsuntoCorreo, quien, [new FicheroEntrante(comando.NombreArchivo.Trim(), contenido)]), ct).ConfigureAwait(false);
        if (entrada.Nuevas.Count == 0)
        {
            return Fallo(entrada.Repetida is { } r ? Error.Conflicto("recepcion.repetida", $"El documento ya se recibió{EstadoDe(r)}.") : entrada.Motivo ?? Error.Validacion("recepcion.formato", EntradaDeFacturas.FormatosAdmitidos));
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(FacturaRecibidaDto.Desde(entrada.Nuevas[0]));
    }

    private static string EstadoDe(FacturaRecibidaDto r) => r.Estado switch
    {
        nameof(EstadoRecepcion.Contabilizada) => r.NumeroRegistro is null ? " y está registrado" : $" y está registrado con el número {r.NumeroRegistro}",
        nameof(EstadoRecepcion.Rechazada) => " y está rechazado",
        _ => " y está pendiente de registrar",
    };

    private static Resultado<FacturaRecibidaDto> Fallo(Error error) => Resultado.Fallo<FacturaRecibidaDto>(error);
}

/// <summary>Valida (confirma o corrige) los datos de una factura recibida.</summary>
public sealed class ValidarFactura
{
    private readonly IRepositorioFacturasRecibidas _facturas;
    private readonly IConsultaProveedores _proveedores;
    private readonly IUnidadDeTrabajoRecepcion _unidad;
    private readonly IResolverIvaBasico? _resolverIva;

    public ValidarFactura(IRepositorioFacturasRecibidas facturas, IConsultaProveedores proveedores, IUnidadDeTrabajoRecepcion unidad, IResolverIvaBasico? resolverIva = null)
    {
        _facturas = facturas;
        _proveedores = proveedores;
        _unidad = unidad;
        _resolverIva = resolverIva;
    }

    public async Task<Resultado<FacturaRecibidaDto>> EjecutarAsync(Guid empresaId, Guid id, ValidarFacturaComando comando, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(comando);
        var factura = await _facturas.ObtenerPorIdAsync(id, ct).ConfigureAwait(false);
        if (factura is null)
        {
            return Resultado.Fallo<FacturaRecibidaDto>(Error.NoEncontrado("recepcion.no_encontrada", "No se encontró la factura recibida."));
        }

        var proveedorTexto = comando.ProveedorTexto;
        if (comando.ProveedorId is { } provId)
        {
            var proveedor = await _proveedores.ObtenerAsync(provId, ct).ConfigureAwait(false);
            if (proveedor is null)
            {
                return Resultado.Fallo<FacturaRecibidaDto>(Error.Validacion("recepcion.proveedor_desconocido", "El proveedor indicado no existe."));
            }

            proveedorTexto = proveedor.Nombre;
        }

        // El código de IVA se resuelve contra el catálogo editable de la empresa (con respaldo estatal).
        var iva = await ResolucionIva.ResolverAsync(_resolverIva, empresaId, comando.CodigoIva, ct: ct).ConfigureAwait(false);
        if (iva.EsFallo)
        {
            return Resultado.Fallo<FacturaRecibidaDto>(iva.Error);
        }

        var validado = factura.ValidarConTipo(comando.ProveedorId, proveedorTexto, comando.NumeroFactura,
            comando.FechaFactura, comando.BaseImponible, iva.Valor.Codigo, comando.PorcentajeIrpf);
        if (validado.EsFallo)
        {
            return Resultado.Fallo<FacturaRecibidaDto>(validado.Error);
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(FacturaRecibidaDto.Desde(factura));
    }
}

/// <summary>Contabiliza una factura validada delegando en el <see cref="IContabilizador"/>.</summary>
public sealed class ContabilizarFactura
{
    private readonly IRepositorioFacturasRecibidas _facturas;
    private readonly IContabilizador _contabilizador;
    private readonly IUnidadDeTrabajoRecepcion _unidad;
    private readonly IReloj _reloj;

    public ContabilizarFactura(IRepositorioFacturasRecibidas facturas, IContabilizador contabilizador, IUnidadDeTrabajoRecepcion unidad, IReloj reloj)
    {
        _facturas = facturas;
        _contabilizador = contabilizador;
        _unidad = unidad;
        _reloj = reloj;
    }

    public Task<Resultado<FacturaRecibidaDto>> EjecutarAsync(Guid empresaId, Guid id, CancellationToken ct = default)
        => EjecutarAsync(empresaId, id, Guid.Empty, ct);

    /// <summary>
    /// Contabiliza la factura recibida generando su gasto. <paramref name="solicitanteUsuarioId"/> es el
    /// usuario que la contabiliza: si el gasto supera el umbral de aprobación, quedará pendiente (no se
    /// contabiliza hasta que se apruebe) y no podrá aprobárselo él mismo (segregación de funciones).
    /// </summary>
    public async Task<Resultado<FacturaRecibidaDto>> EjecutarAsync(Guid empresaId, Guid id, Guid solicitanteUsuarioId, CancellationToken ct = default)
    {
        var factura = await _facturas.ObtenerPorIdAsync(id, ct).ConfigureAwait(false);
        if (factura is null)
        {
            return Resultado.Fallo<FacturaRecibidaDto>(Error.NoEncontrado("recepcion.no_encontrada", "No se encontró la factura recibida."));
        }

        if (factura.Estado is not EstadoRecepcion.Validada)
        {
            return Resultado.Fallo<FacturaRecibidaDto>(Error.Conflicto("recepcion.no_validada", "Valida la factura antes de contabilizarla."));
        }

        var concepto = ComponerConcepto(factura);
        var datos = new DatosContabilizacion(factura.ProveedorId, factura.ProveedorTexto, concepto,
            factura.FechaFactura!.Value, factura.BaseImponible!.Value, factura.CodigoIva!, factura.PorcentajeIrpf ?? 0m,
            NumeroFactura: factura.NumeroFactura);

        var contabilizado = await _contabilizador.ContabilizarAsync(empresaId, datos, solicitanteUsuarioId, ct).ConfigureAwait(false);
        if (contabilizado.EsFallo)
        {
            return Resultado.Fallo<FacturaRecibidaDto>(contabilizado.Error);
        }

        var marcada = factura.Contabilizar(contabilizado.Valor.GastoId, _reloj.AhoraUtc);
        if (marcada.EsFallo)
        {
            return Resultado.Fallo<FacturaRecibidaDto>(marcada.Error);
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(FacturaRecibidaDto.Desde(factura));
    }

    /// <summary>Concepto del gasto. El nº de la factura va en su propio campo (y en la referencia contable).</summary>
    private static string ComponerConcepto(FacturaRecibida f)
    {
        var proveedor = string.IsNullOrWhiteSpace(f.ProveedorTexto) ? "proveedor" : f.ProveedorTexto;
        return $"Factura de {proveedor}";
    }
}

/// <summary>Rechaza una factura recibida, o devuelve a pendiente la que se rechazó.</summary>
public sealed class RechazarFactura
{
    private readonly IRepositorioFacturasRecibidas _facturas;
    private readonly IUnidadDeTrabajoRecepcion _unidad;
    private readonly IUsuariosDeEmpresa _usuarios;
    private readonly IReloj _reloj;

    public RechazarFactura(IRepositorioFacturasRecibidas facturas, IUnidadDeTrabajoRecepcion unidad, IUsuariosDeEmpresa usuarios, IReloj reloj) => (_facturas, _unidad, _usuarios, _reloj) = (facturas, unidad, usuarios, reloj);

    public async Task<Resultado<FacturaRecibidaDto>> EjecutarAsync(Guid empresaId, Guid id, RechazarFacturaComando comando, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(comando);
        var quien = (await _usuarios.ActualAsync(ct).ConfigureAwait(false)).Nombre;
        return await CambiarAsync(empresaId, id, f => f.Rechazar(comando.Motivo, quien, _reloj.AhoraUtc), ct).ConfigureAwait(false);
    }

    public Task<Resultado<FacturaRecibidaDto>> RecuperarAsync(Guid empresaId, Guid id, CancellationToken ct = default) => CambiarAsync(empresaId, id, f => f.Recuperar(), ct);

    private async Task<Resultado<FacturaRecibidaDto>> CambiarAsync(Guid empresaId, Guid id, Func<FacturaRecibida, Resultado> accion, CancellationToken ct)
    {
        await _unidad.BloquearAsync(Turnos.De("recibida", id), ct).ConfigureAwait(false);
        if (await _facturas.ObtenerPorIdAsync(id, ct).ConfigureAwait(false) is not { } factura || factura.EmpresaId != empresaId)
        {
            return Resultado.Fallo<FacturaRecibidaDto>(ObtenerFacturaRecibida.NoExiste());
        }

        var hecho = accion(factura);
        if (hecho.EsFallo)
        {
            return Resultado.Fallo<FacturaRecibidaDto>(hecho.Error);
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(FacturaRecibidaDto.Desde(factura));
    }
}

/// <summary>Lista las facturas recibidas de la empresa (opcionalmente por estado).</summary>
public sealed class ListarFacturasRecibidas
{
    private readonly IConsultaFacturasRecibidas _consulta;

    public ListarFacturasRecibidas(IConsultaFacturasRecibidas consulta) => _consulta = consulta;

    public Task<IReadOnlyList<FacturaRecibidaDto>> EjecutarAsync(Guid empresaId, string? estado = null, CancellationToken ct = default)
        => _consulta.ListarAsync(empresaId, estado, ct);
}

/// <summary>Obtiene una factura recibida por id.</summary>
public sealed class ObtenerFacturaRecibida
{
    private readonly IConsultaFacturasRecibidas _consulta;

    public ObtenerFacturaRecibida(IConsultaFacturasRecibidas consulta) => _consulta = consulta;

    public static Error NoExiste() => Error.NoEncontrado("recepcion.no_encontrada", "No se encontró la factura recibida.");

    public Task<FacturaRecibidaDto?> EjecutarAsync(Guid id, CancellationToken ct = default) => _consulta.ObtenerAsync(id, ct);
}
