using AlxorCore.Inventario.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Inventario.Aplicacion;

// ---------------------------------------------------------------------------- Lo que llega

/// <summary>Una línea del documento que se guarda (véase <see cref="DatosLineaAlmacen"/>).</summary>
public sealed record GuardarLineaAlmacen(Guid ProductoId, decimal Cantidad, Guid? UbicacionId = null, string? Lote = null, DateOnly? Caducidad = null, DateOnly? FechaFabricacion = null,
    string? LoteProveedor = null, decimal? CosteUnitario = null, string? Observaciones = null, bool Exacta = false, Guid? UbicacionDestinoId = null);

/// <summary>El documento que se guarda.</summary>
/// <param name="Fecha">Null = hoy.</param>
/// <param name="Registrar">Registrarlo ya: toma número y mueve la mercancía. Si no se puede, no se guarda nada.</param>
public sealed record GuardarDocumentoAlmacen(TipoDocumentoAlmacen Tipo, Guid AlmacenId, Guid MotivoId, IReadOnlyList<GuardarLineaAlmacen>? Lineas, DateOnly? Fecha = null,
    Guid? ProveedorId = null, string? Referencia = null, string? Persona = null, Guid? CentroCosteId = null, Guid? ProyectoId = null, string? Observaciones = null, bool Registrar = false)
{
    /// <summary>En un traspaso, a qué almacén va.</summary>
    public Guid? AlmacenDestinoId { get; init; }

    /// <summary>En un traspaso, al registrarlo solo se envía: se recibe cuando llega.</summary>
    public bool RecepcionAparte { get; init; }

    public Guid? TransportistaId { get; init; }

    public string? Matricula { get; init; }

    public int? Bultos { get; init; }
}

/// <summary>Qué documentos se buscan.</summary>
/// <param name="AlmacenId">También los traspasos que van a él.</param>
/// <param name="SinTraspasos">Los traspasos tienen su propia lista.</param>
/// <param name="Texto">En su número, su referencia, la persona, el motivo, las observaciones, sus artículos y sus lotes.</param>
public sealed record FiltroDocumentosAlmacen(TipoDocumentoAlmacen? Tipo = null, EstadoDocumentoAlmacen? Estado = null, Guid? AlmacenId = null, Guid? MotivoId = null, Guid? ProductoId = null,
    Guid? ProveedorId = null, DateOnly? Desde = null, DateOnly? Hasta = null, string? Texto = null, bool SinTraspasos = false);

/// <summary>Qué movimientos se buscan.</summary>
/// <param name="Texto">En el motivo, la referencia, el lote y el artículo.</param>
public sealed record FiltroMovimientos(DateOnly? Desde = null, DateOnly? Hasta = null, Guid? AlmacenId = null, Guid? ProductoId = null, TipoMovimientoInventario? Tipo = null,
    Guid? UsuarioId = null, string? Texto = null)
{
    /// <summary>Los artículos a los que se refiere el texto.</summary>
    public IReadOnlyList<Guid> ArticulosDelTexto { get; init; } = [];
}

// ---------------------------------------------------------------------------- Lo que se enseña

/// <param name="Variacion">Lo que cambia el stock: + entra, − sale. En una regularización sin registrar aún no se sabe.</param>
/// <param name="Habia">En una regularización registrada, lo que decía el programa.</param>
/// <param name="CosteEstimado">El coste es lo que valía el artículo; no lo ha dicho nadie.</param>
/// <param name="LoteId">La ficha del lote, si la tiene.</param>
public sealed record LineaDocumentoAlmacenDto(Guid Id, int Orden, Guid ProductoId, string? Codigo, string Articulo, string? Unidad, decimal Cantidad, decimal? Habia, decimal Variacion,
    Guid? UbicacionId, string? Ubicacion, string? Lote, Guid? LoteId, DateOnly? Caducidad, DateOnly? FechaFabricacion, string? LoteProveedor, decimal? CosteUnitario, bool CosteEstimado,
    decimal Importe, Guid? CentroCosteId, string? CentroCoste, bool Exacta, string? Observaciones)
{
    /// <summary>En un traspaso, dónde se deja.</summary>
    public Guid? UbicacionDestinoId { get; init; }

    public string? UbicacionDestino { get; init; }

    public decimal Recibida { get; init; }

    /// <summary>Lo que no llegó y se dio de baja.</summary>
    public decimal Perdida { get; init; }

    /// <summary>Lo que volvió al origen.</summary>
    public decimal Devuelta { get; init; }

    /// <summary>Lo que sigue de camino.</summary>
    public decimal EnCamino { get; init; }

    /// <summary>Kilos de toda la línea. Null si la ficha del artículo no dice lo que pesa.</summary>
    public decimal? Peso { get; init; }
}

/// <summary>Una vez que llegó algo de un traspaso.</summary>
public sealed record RecepcionTraspasoDto(Guid Id, int Orden, DateOnly Fecha, string? Persona, string? Observaciones, string? MotivoBaja, Guid? UsuarioId, DateTimeOffset CreadoEn,
    IReadOnlyList<LineaRecepcionTraspasoDto> Lineas, string? Usuario = null);

public sealed record LineaRecepcionTraspasoDto(Guid LineaId, decimal Recibida, Guid? UbicacionId, string? Ubicacion, decimal Perdida, decimal Devuelta);

/// <summary>Un sitio del que sale o al que llega un traspaso, para el impreso.</summary>
public sealed record LugarTraspasoDto(string Nombre, string? Direccion, string? Responsable, string? Telefono, string? Horario);

/// <param name="Clase">La clase del motivo: con ella el impreso es un justificante de baja.</param>
/// <param name="Importe">Lo que cambia el valor del almacén, con su signo.</param>
/// <param name="CreadoPorNombre">Los nombres de las personas y del proveedor los pone la capa de fuera.</param>
public sealed record DocumentoAlmacenDto(Guid Id, string Tipo, string Estado, string? Numero, DateOnly Fecha, Guid AlmacenId, string Almacen, Guid MotivoId, string Motivo, string? Clase,
    Guid? ProveedorId, string? Referencia, string? Persona, Guid? CentroCosteId, string? CentroCoste, Guid? ProyectoId, string? Proyecto, string? Observaciones, decimal Importe,
    Guid? CreadoPor, DateTimeOffset CreadoEn, Guid? RegistradoPor, DateTimeOffset? RegistradoEn, Guid? AnuladoPor, DateTimeOffset? AnuladoEn, string? MotivoAnulacion,
    IReadOnlyList<LineaDocumentoAlmacenDto> Lineas, string? Proveedor = null, string? CreadoPorNombre = null, string? RegistradoPorNombre = null, string? AnuladoPorNombre = null)
{
    /// <summary>En una regularización que sale de un recuento, cuál.</summary>
    public Guid? RecuentoId { get; init; }

    /// <summary>En un traspaso, a qué almacén va.</summary>
    public Guid? AlmacenDestinoId { get; init; }

    public string? AlmacenDestino { get; init; }

    public bool RecepcionAparte { get; init; }

    public Guid? TransportistaId { get; init; }

    public string? Transportista { get; init; }

    public string? Matricula { get; init; }

    public int? Bultos { get; init; }

    /// <summary>Kilos de todo lo que lleva, de los artículos que dicen lo que pesan.</summary>
    public decimal? Peso { get; init; }

    public LugarTraspasoDto? Sale { get; init; }

    public LugarTraspasoDto? Llega { get; init; }

    public IReadOnlyList<RecepcionTraspasoDto> Recepciones { get; init; } = [];
}

/// <summary>Un documento en la lista.</summary>
/// <param name="Articulos">El primero y cuántos más.</param>
public sealed record ResumenDocumentoAlmacenDto(Guid Id, string Tipo, string Estado, string? Numero, DateOnly Fecha, Guid AlmacenId, string Almacen, string Motivo, string? Clase, Guid? ProveedorId,
    string? Referencia, string? Persona, string Articulos, int Lineas, decimal Importe, Guid? UsuarioId, DateTimeOffset CreadoEn, string? Proveedor = null, string? Usuario = null)
{
    public Guid? AlmacenDestinoId { get; init; }

    public string? AlmacenDestino { get; init; }

    /// <summary>En un traspaso, cuándo llegó lo último.</summary>
    public DateOnly? Llego { get; init; }

    /// <summary>En un traspaso, no llegó todo lo que salió.</summary>
    public bool ConDiferencias { get; init; }
}

public sealed record ListaDocumentosAlmacenDto(IReadOnlyList<ResumenDocumentoAlmacenDto> Documentos, bool HayMas);

/// <summary>Un movimiento de existencias con sus nombres.</summary>
/// <param name="CosteUnitario">A cuánto entró o lo que valía. Null si no se apuntó.</param>
/// <param name="Anulado">Hay otro movimiento que lo deshace.</param>
/// <param name="Anula">Deshace otro.</param>
/// <param name="OrigenTipo">El documento del que sale (véase <see cref="OrigenesMovimiento"/>).</param>
public sealed record MovimientoAlmacenDto(Guid Id, DateOnly Fecha, DateTimeOffset CreadoEn, string Tipo, Guid ProductoId, string? Codigo, string Articulo, string? Unidad, Guid AlmacenId, string Almacen,
    string? Ubicacion, string? Lote, Guid? LoteId, decimal Cantidad, decimal? CosteUnitario, decimal? Importe, bool CosteEstimado, string? Motivo, string? Referencia, Guid? UsuarioId,
    string? OrigenTipo, Guid? OrigenId, bool Anulado, bool Anula, string? Usuario = null);

public sealed record ListaMovimientosDto(IReadOnlyList<MovimientoAlmacenDto> Movimientos, bool HayMas);

/// <summary>Una línea propuesta para dar de baja lo que hay de un lote en un sitio.</summary>
/// <param name="Reservado">Lo que hay reservado de ese lote, aunque ya no se pueda servir.</param>
public sealed record LineaPropuestaDto(Guid ProductoId, string? Codigo, string Articulo, string? Unidad, decimal Cantidad, Guid? UbicacionId, string? Ubicacion, string? Lote, DateOnly? Caducidad);

/// <summary>Lo que habría que dar de baja en un almacén.</summary>
public sealed record PropuestaBajaDto(Guid AlmacenId, string Almacen, IReadOnlyList<LineaPropuestaDto> Lineas);

// ---------------------------------------------------------------------------- Puertos

/// <summary>Un movimiento guardado, con los nombres de su sitio.</summary>
public sealed record FilaMovimiento(MovimientoInventario Movimiento, string Almacen, string? Ubicacion, bool Anulado);

public interface IRepositorioDocumentosAlmacen
{
    void Agregar(DocumentoAlmacen documento);

    void Quitar(DocumentoAlmacen documento);

    Task<DocumentoAlmacen?> ObtenerAsync(Guid empresaId, Guid id, CancellationToken ct = default);

    /// <summary>Espera a que nadie más esté cambiando ese documento, hasta que se guarde. Va antes de leerlo.</summary>
    Task BloquearAsync(Guid id, CancellationToken ct = default);

    /// <summary>El número siguiente de su serie, que nadie más podrá tomar hasta que se guarde.</summary>
    Task<int> SiguienteNumeroAsync(Guid empresaId, TipoDocumentoAlmacen tipo, int ejercicio, CancellationToken ct = default);

    /// <summary>Los que cumplen el filtro, los últimos primero, y si hay más de los que se piden.</summary>
    Task<(IReadOnlyList<DocumentoAlmacen> Documentos, bool HayMas)> BuscarAsync(Guid empresaId, FiltroDocumentosAlmacen filtro, int maximo, CancellationToken ct = default);

    /// <summary>Los movimientos que cumplen el filtro, los últimos primero, y si hay más de los que se piden.</summary>
    Task<(IReadOnlyList<FilaMovimiento> Movimientos, bool HayMas)> MovimientosAsync(Guid empresaId, FiltroMovimientos filtro, int maximo, CancellationToken ct = default);
}

// ---------------------------------------------------------------------------- Casos de uso

/// <summary>
/// Entradas, salidas, regularizaciones y consumos con documento: se preparan en borrador, se registran (toman número y mueven la mercancía, todo o nada) y se
/// anulan (lo que movieron vuelve a su sitio).
/// </summary>
public sealed class GestionDocumentosAlmacen
{
    /// <summary>Los que salen como mucho en una lista.</summary>
    public const int MaximoLista = 2_000;

    private readonly IRepositorioDocumentosAlmacen _documentos;
    private readonly IRepositorioMotivosAlmacen _motivos;
    private readonly IRepositorioAlmacenes _almacenes;
    private readonly IRepositorioLotes _lotes;
    private readonly IConsultaArticulosInventario _articulos;
    private readonly LugaresStock _lugares;
    private readonly RegistroAlmacen _registro;
    private readonly RegistroTraspasos _traspasos;
    private readonly IConsultaCentrosCoste _centros;
    private readonly ImputacionCentros _imputacion;
    private readonly IImputacionesProyecto _proyectos;
    private readonly DespacharSalidaInventario _despachar;
    private readonly IUnidadDeTrabajoInventario _unidad;
    private readonly IReloj _reloj;

    public GestionDocumentosAlmacen(IRepositorioDocumentosAlmacen documentos, IRepositorioMotivosAlmacen motivos, IRepositorioAlmacenes almacenes, IRepositorioLotes lotes,
        IConsultaArticulosInventario articulos, LugaresStock lugares, RegistroAlmacen registro, RegistroTraspasos traspasos, IConsultaCentrosCoste centros, ImputacionCentros imputacion, IImputacionesProyecto proyectos,
        DespacharSalidaInventario despachar, IUnidadDeTrabajoInventario unidad, IReloj reloj)
    {
        _documentos = documentos;
        _motivos = motivos;
        _almacenes = almacenes;
        _lotes = lotes;
        _articulos = articulos;
        _lugares = lugares;
        _registro = registro;
        _traspasos = traspasos;
        _centros = centros;
        _imputacion = imputacion;
        _proyectos = proyectos;
        _despachar = despachar;
        _unidad = unidad;
        _reloj = reloj;
    }

    /// <summary>Da de alta un documento o cambia un borrador (<paramref name="id"/>) y, si se pide, lo registra.</summary>
    public async Task<Resultado<DocumentoAlmacenDto>> GuardarAsync(Guid empresaId, Guid? id, GuardarDocumentoAlmacen d, Guid? usuarioId, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(d);
        DocumentoAlmacen? documento = null;
        if (id is { } existente)
        {
            await _documentos.BloquearAsync(existente, ct).ConfigureAwait(false);
            documento = await _documentos.ObtenerAsync(empresaId, existente, ct).ConfigureAwait(false);
            if (documento is null)
            {
                return Fallo(NoEncontrado);
            }

            if (documento.Tipo != d.Tipo)
            {
                return Fallo(Error.Validacion("documento_almacen.otro_tipo", "El tipo de un documento no se cambia: elimina este y crea otro."));
            }
        }

        if (!Enum.IsDefined(d.Tipo))
        {
            return Fallo(Error.Validacion("documento_almacen.tipo", "El tipo de documento no es válido."));
        }

        var motivo = await _motivos.ObtenerAsync(d.MotivoId, ct).ConfigureAwait(false);
        if (await RevisarAsync(empresaId, d, documento, motivo, ct).ConfigureAwait(false) is { } error)
        {
            return Fallo(error);
        }

        var guardadas = d.Lineas ?? [];
        var articulos = await _articulos.PorIdsAsync(guardadas.Select(l => l.ProductoId).Distinct().ToList(), ct).ConfigureAwait(false);
        var lineas = new List<DatosLineaAlmacen>(guardadas.Count);
        foreach (var l in guardadas)
        {
            if (articulos.GetValueOrDefault(l.ProductoId) is not { } articulo)
            {
                return Fallo(Error.Validacion("documento_almacen.linea_no_valida", $"Línea {lineas.Count + 1}: selecciona el artículo."));
            }

            lineas.Add(new DatosLineaAlmacen(l.ProductoId, articulo.Nombre, articulo.Referencia, articulo.Unidad, l.Cantidad, l.UbicacionId, l.Lote, l.Caducidad, l.FechaFabricacion,
                l.LoteProveedor, d.Tipo == TipoDocumentoAlmacen.Entrada ? l.CosteUnitario : null, l.Observaciones, l.Exacta) { UbicacionDestinoId = l.UbicacionDestinoId });
        }

        var cabecera = new CabeceraDocumentoAlmacen(d.AlmacenId, d.Fecha ?? _reloj.Hoy, d.MotivoId, motivo!.Nombre, d.ProveedorId, d.Referencia, d.Persona, d.CentroCosteId, d.ProyectoId, d.Observaciones)
        {
            AlmacenDestinoId = d.AlmacenDestinoId,
            RecepcionAparte = d.RecepcionAparte,
            TransportistaId = d.TransportistaId,
            Matricula = d.Matricula,
            Bultos = d.Bultos,
        };
        if (documento is null)
        {
            var nuevo = DocumentoAlmacen.Crear(empresaId, d.Tipo, cabecera, lineas, usuarioId, _reloj);
            if (nuevo.EsFallo)
            {
                return Fallo(nuevo.Error);
            }

            documento = nuevo.Valor;
            _documentos.Agregar(documento);
        }
        else if (documento.Editar(cabecera, lineas, _reloj) is { EsFallo: true } cambio)
        {
            return Fallo(cambio.Error);
        }

        if (d.Registrar && await _registro.RegistrarAsync(documento, motivo, usuarioId, ct).ConfigureAwait(false) is { } noSePuede)
        {
            return Fallo(noSePuede);
        }

        return await TerminarAsync(documento, d.Registrar, ct).ConfigureAwait(false);
    }

    public async Task<Resultado<DocumentoAlmacenDto>> RegistrarAsync(Guid empresaId, Guid id, Guid? usuarioId, CancellationToken ct = default)
    {
        await _documentos.BloquearAsync(id, ct).ConfigureAwait(false);
        if (await _documentos.ObtenerAsync(empresaId, id, ct).ConfigureAwait(false) is not { } documento)
        {
            return Fallo(NoEncontrado);
        }

        var motivo = await _motivos.ObtenerAsync(documento.MotivoId, ct).ConfigureAwait(false);
        return await _registro.RegistrarAsync(documento, motivo, usuarioId, ct).ConfigureAwait(false) is { } error
            ? Fallo(error)
            : await TerminarAsync(documento, true, ct).ConfigureAwait(false);
    }

    /// <summary>Recibe lo que ha llegado de un traspaso que está en camino.</summary>
    public async Task<Resultado<DocumentoAlmacenDto>> RecibirAsync(Guid empresaId, Guid id, RecibirTraspaso r, Guid? usuarioId, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(r);
        await _documentos.BloquearAsync(id, ct).ConfigureAwait(false);
        if (await _documentos.ObtenerAsync(empresaId, id, ct).ConfigureAwait(false) is not { } documento)
        {
            return Fallo(NoEncontrado);
        }

        var motivo = r.MotivoId is { } m ? await _motivos.ObtenerAsync(m, ct).ConfigureAwait(false) : null;
        return await _traspasos.RecibirAsync(documento, r, motivo, usuarioId, ct).ConfigureAwait(false) is { } error
            ? Fallo(error)
            : await TerminarAsync(documento, true, ct).ConfigureAwait(false);
    }

    public async Task<Resultado<DocumentoAlmacenDto>> AnularAsync(Guid empresaId, Guid id, string? motivo, Guid? usuarioId, CancellationToken ct = default)
    {
        await _documentos.BloquearAsync(id, ct).ConfigureAwait(false);
        if (await _documentos.ObtenerAsync(empresaId, id, ct).ConfigureAwait(false) is not { } documento)
        {
            return Fallo(NoEncontrado);
        }

        return await _registro.AnularAsync(documento, motivo, usuarioId, ct).ConfigureAwait(false) is { } error
            ? Fallo(error)
            : await TerminarAsync(documento, true, ct).ConfigureAwait(false);
    }

    /// <summary>Un borrador se elimina; lo registrado se anula, para que no falte ningún número.</summary>
    public async Task<Resultado> EliminarAsync(Guid empresaId, Guid id, CancellationToken ct = default)
    {
        await _documentos.BloquearAsync(id, ct).ConfigureAwait(false);
        if (await _documentos.ObtenerAsync(empresaId, id, ct).ConfigureAwait(false) is not { } documento)
        {
            return Resultado.Fallo(NoEncontrado);
        }

        if (documento.Estado != EstadoDocumentoAlmacen.Borrador)
        {
            return Resultado.Fallo(Error.Conflicto("documento_almacen.no_es_borrador", "Solo se eliminan los borradores. Lo registrado se anula."));
        }

        _documentos.Quitar(documento);
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok();
    }

    public async Task<Resultado<DocumentoAlmacenDto>> ObtenerAsync(Guid empresaId, Guid id, CancellationToken ct = default) =>
        await _documentos.ObtenerAsync(empresaId, id, ct).ConfigureAwait(false) is { } documento
            ? Resultado.Ok(await ComponerAsync(documento, ct).ConfigureAwait(false))
            : Fallo(NoEncontrado);

    public async Task<ListaDocumentosAlmacenDto> ListarAsync(Guid empresaId, FiltroDocumentosAlmacen filtro, CancellationToken ct = default)
    {
        var (documentos, hayMas) = await _documentos.BuscarAsync(empresaId, filtro, MaximoLista, ct).ConfigureAwait(false);
        var almacenes = (await _almacenes.ListarAsync(ct).ConfigureAwait(false)).ToDictionary(a => a.Id, a => a.Nombre);
        var clases = (await _motivos.ListarAsync(ct).ConfigureAwait(false)).ToDictionary(m => m.Id, m => m.Clase.ToString());
        return new ListaDocumentosAlmacenDto(documentos.Select(d =>
        {
            var distintos = d.Lineas.Select(l => l.ProductoId).Distinct().Count();
            var articulos = d.Lineas.MinBy(l => l.Orden) is not { } primera ? string.Empty : primera.Articulo + (distintos > 1 ? $" y {distintos - 1} más" : string.Empty);
            return new ResumenDocumentoAlmacenDto(d.Id, d.Tipo.ToString(), d.Estado.ToString(), d.NumeroCompleto, d.Fecha, d.AlmacenId, almacenes.GetValueOrDefault(d.AlmacenId, "(almacén)"),
                d.Motivo, clases.GetValueOrDefault(d.MotivoId), d.ProveedorId, d.Referencia, d.Persona, articulos, d.Lineas.Count, d.Importe, d.RegistradoPor ?? d.CreadoPor, d.CreadoEn)
            {
                AlmacenDestinoId = d.AlmacenDestinoId,
                AlmacenDestino = d.AlmacenDestinoId is { } destino ? almacenes.GetValueOrDefault(destino, "(almacén)") : null,
                Llego = d.Recepciones.Count == 0 ? null : d.Recepciones.Max(r => r.Fecha),
                ConDiferencias = d.Lineas.Any(l => l.Perdida > 0m || l.Devuelta > 0m),
            };
        }).ToList(), hayMas);
    }

    /// <summary>Todos los movimientos de existencias de la empresa, vengan de donde vengan.</summary>
    public async Task<ListaMovimientosDto> MovimientosAsync(Guid empresaId, FiltroMovimientos filtro, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(filtro);
        if (!string.IsNullOrWhiteSpace(filtro.Texto))
        {
            filtro = filtro with { ArticulosDelTexto = await _articulos.QueCoincidenAsync(filtro.Texto.Trim(), ct).ConfigureAwait(false) };
        }

        var (filas, hayMas) = await _documentos.MovimientosAsync(empresaId, filtro, MaximoLista, ct).ConfigureAwait(false);
        var articulos = await _articulos.PorIdsAsync(filas.Select(f => f.Movimiento.ProductoId).Distinct().ToList(), ct).ConfigureAwait(false);
        var lotes = await FichasDeLotesAsync(empresaId, filas.Select(f => (f.Movimiento.ProductoId, f.Movimiento.Lote)), ct).ConfigureAwait(false);
        return new ListaMovimientosDto(filas.Select(f =>
        {
            var m = f.Movimiento;
            var a = articulos.GetValueOrDefault(m.ProductoId);
            return new MovimientoAlmacenDto(m.Id, m.Fecha, m.CreadoEn, m.Tipo.ToString(), m.ProductoId, a?.Referencia, a?.Nombre ?? "(artículo)", a?.Unidad, m.AlmacenId, f.Almacen, f.Ubicacion,
                m.Lote, lotes(m.ProductoId, m.Lote), m.Cantidad, m.CosteUnitario, m.CosteUnitario is { } coste ? Redondeo.Dos(m.Cantidad * coste) : null, m.CosteEstimado, m.Motivo, m.Referencia,
                m.UsuarioId, m.OrigenTipo, m.OrigenId, f.Anulado, m.AnulaMovimientoId is not null);
        }).ToList(), hayMas);
    }

    /// <summary>Lo que hay caducado en cada almacén, para darlo de baja. Con un lote, todo lo que queda de él.</summary>
    public async Task<Resultado<IReadOnlyList<PropuestaBajaDto>>> ProponerBajaAsync(Guid empresaId, Guid? almacenId, Guid? loteId, CancellationToken ct = default)
    {
        var propuestas = new List<PropuestaBajaDto>();
        Lote? lote = null;
        if (loteId is { } pedido && (lote = await _lotes.ObtenerPorIdAsync(empresaId, pedido, ct).ConfigureAwait(false)) is null)
        {
            return Resultado.Fallo<IReadOnlyList<PropuestaBajaDto>>(Error.NoEncontrado("lote.no_encontrado", "El lote no existe."));
        }

        var hoy = _reloj.Hoy;
        var caducados = lote is null
            ? (await _lotes.ListarConStockAsync(empresaId, null, almacenId, hoy.AddDays(-1), hoy, ct).ConfigureAwait(false)).ToDictionary(l => (l.ProductoId, l.Lote), l => l.Caducidad)
            : new Dictionary<(Guid, string), DateOnly?> { [(lote.ProductoId, lote.Codigo)] = lote.Caducidad };
        var articulos = await _articulos.PorIdsAsync(caducados.Keys.Select(c => c.Item1).Distinct().ToList(), ct).ConfigureAwait(false);
        foreach (var almacen in (await _almacenes.ListarAsync(ct).ConfigureAwait(false)).Where(a => almacenId is null || a.Id == almacenId))
        {
            var lineas = (await _almacen(almacen.Id).ConfigureAwait(false))
                .Where(e => e.Cantidad > 0m && e.Lote is not null && caducados.ContainsKey((e.ProductoId, e.Lote)))
                .Select(e =>
                {
                    var a = articulos.GetValueOrDefault(e.ProductoId);
                    return new LineaPropuestaDto(e.ProductoId, a?.Referencia, a?.Nombre ?? "(artículo)", a?.Unidad, e.Cantidad, e.UbicacionId, e.UbicacionCodigo, e.Lote, caducados[(e.ProductoId, e.Lote!)]);
                })
                .OrderBy(l => l.Articulo, StringComparer.OrdinalIgnoreCase).ThenBy(l => l.Caducidad).ThenBy(l => l.Ubicacion, StringComparer.OrdinalIgnoreCase).ToList();
            if (lineas.Count > 0)
            {
                propuestas.Add(new PropuestaBajaDto(almacen.Id, almacen.Nombre, lineas));
            }
        }

        return Resultado.Ok<IReadOnlyList<PropuestaBajaDto>>(propuestas);

        Task<IReadOnlyList<ExistenciaDto>> _almacen(Guid id) => _registro.ExistenciasDeAsync(empresaId, id, ct);
    }

    // ------------------------------------------------------------------------------ Apoyo

    private async Task<Resultado<DocumentoAlmacenDto>> TerminarAsync(DocumentoAlmacen documento, bool movido, CancellationToken ct)
    {
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        if (movido)
        {
            await _despachar.EjecutarAsync(ct: ct).ConfigureAwait(false);
        }

        return Resultado.Ok(await ComponerAsync(documento, ct).ConfigureAwait(false));
    }

    private async Task<Error?> RevisarAsync(Guid empresaId, GuardarDocumentoAlmacen d, DocumentoAlmacen? actual, MotivoAlmacen? motivo, CancellationToken ct)
    {
        if (motivo is null)
        {
            return Error.Validacion("documento_almacen.sin_motivo", "Selecciona el motivo.");
        }

        if (!motivo.Activo && actual?.MotivoId != motivo.Id)
        {
            return Error.Validacion("documento_almacen.motivo_de_baja", $"El motivo «{motivo.Nombre}» está de baja: selecciona otro.");
        }

        if (d.Tipo == TipoDocumentoAlmacen.Consumo && await _imputacion.ComprobarAsync(empresaId, d.CentroCosteId, actual?.CentroCosteId, ct).ConfigureAwait(false) is { } centro)
        {
            return centro;
        }

        if (d is { Tipo: TipoDocumentoAlmacen.Traspaso, AlmacenDestinoId: { } destino } && destino != Guid.Empty)
        {
            if (await _traspasos.RevisarAsync(d.AlmacenId, destino, ct).ConfigureAwait(false) is { } noVale)
            {
                return noVale;
            }

            foreach (var ubicacion in (d.Lineas ?? []).Select(l => l.UbicacionDestinoId).OfType<Guid>().Distinct())
            {
                if (await _lugares.ExisteAsync(destino, ubicacion, ct).ConfigureAwait(false) is { } sinSitio)
                {
                    return sinSitio;
                }
            }
        }

        foreach (var ubicacion in (d.Lineas ?? []).Select(l => l.UbicacionId).Append(null).Distinct())
        {
            if (await _lugares.ExisteAsync(d.AlmacenId, ubicacion, ct).ConfigureAwait(false) is { } sinSitio)
            {
                return sinSitio;
            }
        }

        return null;
    }

    private async Task<DocumentoAlmacenDto> ComponerAsync(DocumentoAlmacen d, CancellationToken ct)
    {
        var almacen = await _almacenes.ObtenerAsync(d.AlmacenId, ct).ConfigureAwait(false);
        var clase = (await _motivos.ObtenerAsync(d.MotivoId, ct).ConfigureAwait(false))?.Clase.ToString();
        var destino = d.AlmacenDestinoId is { } va ? await _almacenes.ObtenerAsync(va, ct).ConfigureAwait(false) : null;
        var sitios = d.Lineas.SelectMany(l => new[] { l.UbicacionId, l.UbicacionDestinoId }).Concat(d.Recepciones.SelectMany(r => r.Lineas).Select(l => l.UbicacionId)).OfType<Guid>().Distinct().ToList();
        var ubicaciones = (await _almacenes.UbicacionesAsync(sitios, ct).ConfigureAwait(false)).ToDictionary(u => u.Id, u => u.Codigo);
        var pesos = d.Tipo == TipoDocumentoAlmacen.Traspaso ? await _articulos.PorIdsAsync(d.Lineas.Select(l => l.ProductoId).Distinct().ToList(), ct).ConfigureAwait(false) : null;
        var centros = d.Tipo == TipoDocumentoAlmacen.Consumo ? (await _centros.ListarAsync(d.EmpresaId, ct).ConfigureAwait(false)).ToDictionary(c => c.Id, c => c.Texto) : [];
        var proyectos = d.ProyectoId is { } proyecto ? await _proyectos.NombresAsync(d.EmpresaId, [proyecto], ct).ConfigureAwait(false) : null;
        var lotes = await FichasDeLotesAsync(d.EmpresaId, d.Lineas.Select(l => (l.ProductoId, l.Lote)), ct).ConfigureAwait(false);
        var lineas = d.Lineas.OrderBy(l => l.Orden).Select(l => new LineaDocumentoAlmacenDto(l.Id, l.Orden, l.ProductoId, l.CodigoArticulo, l.Articulo, l.Unidad, l.Cantidad, l.Habia, l.Variacion(d.Tipo),
            l.UbicacionId, Nombre(ubicaciones, l.UbicacionId), l.Lote, lotes(l.ProductoId, l.Lote), l.Caducidad, l.FechaFabricacion, l.LoteProveedor, l.CosteUnitario, l.CosteEstimado,
            l.Importe(d.Tipo), l.CentroCosteId, Nombre(centros, l.CentroCosteId), l.Exacta, l.Observaciones)
        {
            UbicacionDestinoId = l.UbicacionDestinoId,
            UbicacionDestino = Nombre(ubicaciones, l.UbicacionDestinoId),
            Recibida = l.Recibida,
            Perdida = l.Perdida,
            Devuelta = l.Devuelta,
            EnCamino = d.Estado == EstadoDocumentoAlmacen.Enviado ? l.EnCamino : 0m,
            Peso = pesos?.GetValueOrDefault(l.ProductoId)?.Kilos is { } kilos and > 0m ? Redondeo.Dos(kilos * l.Cantidad) : null,
        }).ToList();
        return new DocumentoAlmacenDto(d.Id, d.Tipo.ToString(), d.Estado.ToString(), d.NumeroCompleto, d.Fecha, d.AlmacenId, almacen?.Nombre ?? "(almacén)", d.MotivoId, d.Motivo, clase,
            d.ProveedorId, d.Referencia, d.Persona, d.CentroCosteId, Nombre(centros, d.CentroCosteId), d.ProyectoId, d.ProyectoId is { } p ? proyectos?.GetValueOrDefault(p) : null, d.Observaciones,
            d.Importe, d.CreadoPor, d.CreadoEn, d.RegistradoPor, d.RegistradoEn, d.AnuladoPor, d.AnuladoEn, d.MotivoAnulacion, lineas)
        {
            AlmacenDestinoId = d.AlmacenDestinoId,
            AlmacenDestino = d.AlmacenDestinoId is null ? null : destino?.Nombre ?? "(almacén)",
            RecepcionAparte = d.RecepcionAparte,
            TransportistaId = d.TransportistaId,
            Matricula = d.Matricula,
            Bultos = d.Bultos,
            Peso = lineas.Exists(l => l.Peso is not null) ? lineas.Sum(l => l.Peso ?? 0m) : null,
            Sale = d.Tipo == TipoDocumentoAlmacen.Traspaso ? Lugar(almacen) : null,
            Llega = d.Tipo == TipoDocumentoAlmacen.Traspaso ? Lugar(destino) : null,
            Recepciones = d.Recepciones.OrderBy(r => r.Orden).Select(r => new RecepcionTraspasoDto(r.Id, r.Orden, r.Fecha, r.Persona, r.Observaciones, r.MotivoBaja, r.UsuarioId, r.CreadoEn,
                r.Lineas.Select(l => new LineaRecepcionTraspasoDto(l.LineaId, l.Recibida, l.UbicacionId, Nombre(ubicaciones, l.UbicacionId), l.Perdida, l.Devuelta)).ToList())).ToList(),
        };
    }

    private static LugarTraspasoDto? Lugar(Almacen? a) => a is null ? null : new LugarTraspasoDto(a.Nombre, a.Direccion.EnUnaLinea() is { Length: > 0 } donde ? donde : null, a.Responsable, a.Telefono, a.Horario);

    /// <summary>La ficha de cada lote, para enlazarla.</summary>
    private async Task<Func<Guid, string?, Guid?>> FichasDeLotesAsync(Guid empresaId, IEnumerable<(Guid ProductoId, string? Lote)> lotes, CancellationToken ct)
    {
        var claves = lotes.Where(l => l.Lote is not null).Select(l => (l.ProductoId, l.Lote!)).Distinct().ToList();
        var fichas = claves.Count == 0 ? new Dictionary<(Guid, string), Lote>() : await _lotes.PorCodigosAsync(empresaId, claves, ct).ConfigureAwait(false);
        return (producto, lote) => lote is null ? null : fichas.GetValueOrDefault((producto, lote))?.Id;
    }

    private static string? Nombre(IReadOnlyDictionary<Guid, string> nombres, Guid? id) => id is { } x ? nombres.GetValueOrDefault(x) : null;

    private static Resultado<DocumentoAlmacenDto> Fallo(Error error) => Resultado.Fallo<DocumentoAlmacenDto>(error);

    private static readonly Error NoEncontrado = Error.NoEncontrado("documento_almacen.no_encontrado", "El documento no existe.");
}
