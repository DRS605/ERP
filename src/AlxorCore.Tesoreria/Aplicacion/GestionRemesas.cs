using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Tesoreria.Dominio;

namespace AlxorCore.Tesoreria.Aplicacion;

/// <summary>Un adeudo de una remesa.</summary>
public sealed record LineaRemesaDto(
    Guid Id, string TipoDocumento, Guid DocumentoId, int NumeroVencimiento, int TotalVencimientos, string Referencia, string Descripcion,
    Guid? ClienteId, string ClienteNombre, DateOnly FechaVencimiento, DateOnly FechaCargo, decimal Importe, string IdentificadorAdeudo,
    string Estado, Guid? MovimientoId, string? MotivoDevolucion, DateTimeOffset? DevueltaEn,
    Guid? MandatoId = null, string? MandatoReferencia = null, string? Iban = null, string? Secuencia = null)
{
    public static LineaRemesaDto Desde(LineaRemesaAdeudo l) => new(
        l.Id, l.TipoDocumento.ToString(), l.DocumentoId, l.NumeroVencimiento, l.TotalVencimientos, l.Referencia, l.Descripcion,
        l.ClienteId, l.ClienteNombre, l.FechaVencimiento, l.FechaCargo, l.Importe, l.IdentificadorAdeudo,
        l.Estado.ToString(), l.MovimientoId, l.MotivoDevolucion, l.DevueltaEn,
        l.MandatoId, l.MandatoReferencia, l.Iban is null ? null : CuentaIban.Formatear(l.Iban), l.Secuencia);
}

/// <summary>Una remesa de adeudos (con sus líneas en el detalle).</summary>
public sealed record RemesaDto(
    Guid Id, int Numero, string Formato, string Esquema, string Secuencia, string Estado, string NombreArchivo, DateTimeOffset CreadoEn,
    DateOnly? FechaCargo, DateOnly? FechaCobro, int NumeroAdeudos, int Devueltos, decimal Total, DateTimeOffset? AnuladaEn, string? MotivoAnulacion,
    IReadOnlyList<LineaRemesaDto>? Lineas, Guid? CuentaBancariaId = null, string? IbanAbono = null)
{
    public static RemesaDto Desde(RemesaAdeudos r, bool detalle) => new(
        r.Id, r.Numero, r.Formato.ToString(), r.Esquema, r.Secuencia, r.Estado.ToString(), r.NombreArchivo, r.CreadoEn,
        r.Lineas.Count == 0 ? null : r.Lineas.Min(l => l.FechaCargo), r.FechaCobro,
        r.Lineas.Count(l => l.Estado != EstadoLineaRemesa.Devuelta), r.Lineas.Count(l => l.Estado == EstadoLineaRemesa.Devuelta), r.Total,
        r.AnuladaEn, r.MotivoAnulacion,
        detalle ? r.Lineas.OrderBy(l => l.FechaCargo).ThenBy(l => l.ClienteNombre, StringComparer.CurrentCulture).ThenBy(l => l.Referencia, StringComparer.Ordinal)
            .ThenBy(l => l.NumeroVencimiento).Select(LineaRemesaDto.Desde).ToList() : null,
        r.CuentaBancariaId, r.IbanAbono is null ? null : CuentaIban.Formatear(r.IbanAbono));
}

/// <summary>El fichero de una remesa, para volver a descargarlo.</summary>
public sealed record FicheroRemesaDto(string NombreArchivo, string Contenido, string TipoContenido);

/// <summary>Cobro de una remesa. Sin fecha, cada adeudo se cobra en su fecha de cargo.</summary>
public sealed record CobrarRemesaComando(DateOnly? Fecha = null);

/// <summary>Motivo de una anulación o de una devolución.</summary>
public sealed record MotivoRemesaComando(string? Motivo = null);

/// <summary>
/// Caso de uso: consultar y llevar el ciclo de las remesas de adeudos. <b>Cobrar</b> registra un cobro por
/// cada adeudo vivo (contra su factura o partida de cartera); <b>devolver</b> un adeudo deshace su cobro
/// (si lo tenía) y libera su vencimiento; <b>anular</b> una remesa aún no cobrada libera todos.
/// </summary>
public sealed class GestionRemesas
{
    private readonly IRepositorioRemesas _remesas;
    private readonly IRepositorioMovimientos _movimientos;
    private readonly IRepositorioCarteraInicial _cartera;
    private readonly IConsultaFacturas _facturas;
    private readonly IUnidadDeTrabajoTesoreria _unidad;
    private readonly IReloj _reloj;

    public GestionRemesas(IRepositorioRemesas remesas, IRepositorioMovimientos movimientos, IRepositorioCarteraInicial cartera,
        IConsultaFacturas facturas, IUnidadDeTrabajoTesoreria unidad, IReloj reloj)
    {
        _remesas = remesas;
        _movimientos = movimientos;
        _cartera = cartera;
        _facturas = facturas;
        _unidad = unidad;
        _reloj = reloj;
    }

    public async Task<IReadOnlyList<RemesaDto>> ListarAsync(Guid empresaId, CancellationToken ct = default) =>
        (await _remesas.ListarAsync(empresaId, ct).ConfigureAwait(false))
            .OrderByDescending(r => r.Numero)
            .Select(r => RemesaDto.Desde(r, detalle: false))
            .ToList();

    public async Task<Resultado<RemesaDto>> ObtenerAsync(Guid empresaId, Guid id, CancellationToken ct = default)
    {
        var remesa = await _remesas.ObtenerAsync(empresaId, id, ct).ConfigureAwait(false);
        return remesa is null ? NoExiste<RemesaDto>() : Resultado.Ok(RemesaDto.Desde(remesa, detalle: true));
    }

    public async Task<Resultado<FicheroRemesaDto>> FicheroAsync(Guid empresaId, Guid id, CancellationToken ct = default)
    {
        var remesa = await _remesas.ObtenerAsync(empresaId, id, ct).ConfigureAwait(false);
        if (remesa is null)
        {
            return NoExiste<FicheroRemesaDto>();
        }

        var tipo = remesa.Formato == FormatoRemesa.SepaXml ? "application/xml" : "text/plain";
        return Resultado.Ok(new FicheroRemesaDto(remesa.NombreArchivo, remesa.Fichero, tipo));
    }

    /// <summary>Registra el cobro de cada adeudo vivo y deja la remesa como cobrada.</summary>
    public async Task<Resultado<RemesaDto>> CobrarAsync(Guid empresaId, Guid id, CobrarRemesaComando comando, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(comando);
        var remesa = await _remesas.ObtenerAsync(empresaId, id, ct).ConfigureAwait(false);
        if (remesa is null)
        {
            return NoExiste<RemesaDto>();
        }

        if (remesa.Estado != EstadoRemesa.Generada)
        {
            return Resultado.Fallo<RemesaDto>(Error.Conflicto("remesa.no_generada",
                $"La remesa nº {remesa.Numero} está {remesa.Estado.ToString().ToLowerInvariant()}: solo se cobra una remesa generada."));
        }

        // Lo que queda por cobrar de cada documento, para no cobrar de más lo que ya se cobró a mano.
        var pendiente = new Dictionary<(TipoDocumentoTesoreria, Guid), decimal>();
        var problemas = new List<string>();
        foreach (var grupo in remesa.LineasIncluidas.GroupBy(l => (l.TipoDocumento, l.DocumentoId)))
        {
            var primera = grupo.First();
            var total = await TotalDocumentoAsync(empresaId, grupo.Key.TipoDocumento, grupo.Key.DocumentoId, ct).ConfigureAwait(false);
            if (total.Error is not null)
            {
                problemas.Add($"{primera.Referencia}: {total.Error}");
                continue;
            }

            var liquidado = await _movimientos.SumaAsync(grupo.Key.TipoDocumento, grupo.Key.DocumentoId, ct).ConfigureAwait(false);
            pendiente[grupo.Key] = Redondeo.Dos(total.Total - liquidado);
            if (grupo.Sum(l => l.Importe) > pendiente[grupo.Key])
            {
                problemas.Add($"{primera.Referencia}: le quedan {pendiente[grupo.Key]:F2} € por cobrar y la remesa carga {grupo.Sum(l => l.Importe):F2} € (¿se cobró a mano?)");
            }
        }

        if (problemas.Count > 0)
        {
            return Resultado.Fallo<RemesaDto>(Error.Conflicto("remesa.cobro_imposible",
                "No se puede cobrar la remesa: " + string.Join("; ", problemas) + ". Devuelve esos adeudos y vuelve a intentarlo."));
        }

        var metodo = $"Remesa nº {remesa.Numero}";
        var cobros = new Dictionary<Guid, Guid>();
        foreach (var linea in remesa.LineasIncluidas)
        {
            var movimiento = Movimiento.Crear(empresaId, linea.TipoDocumento, linea.DocumentoId, SentidoMovimiento.Cobro, linea.Importe,
                comando.Fecha ?? linea.FechaCargo, metodo, _reloj);
            if (movimiento.EsFallo)
            {
                return Resultado.Fallo<RemesaDto>(movimiento.Error);
            }

            _movimientos.Agregar(movimiento.Valor);
            cobros[linea.Id] = movimiento.Valor.Id;
        }

        var marcar = remesa.MarcarCobrada(comando.Fecha ?? DateOnly.FromDateTime(_reloj.AhoraUtc.UtcDateTime), cobros);
        if (marcar.EsFallo)
        {
            return Resultado.Fallo<RemesaDto>(marcar.Error);
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(RemesaDto.Desde(remesa, detalle: true));
    }

    /// <summary>Devuelve un adeudo: deshace su cobro, si lo tenía, y su vencimiento vuelve a estar libre.</summary>
    public async Task<Resultado<RemesaDto>> DevolverAsync(Guid empresaId, Guid id, Guid lineaId, MotivoRemesaComando comando, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(comando);
        var remesa = await _remesas.ObtenerAsync(empresaId, id, ct).ConfigureAwait(false);
        if (remesa is null)
        {
            return NoExiste<RemesaDto>();
        }

        var devuelta = remesa.DevolverLinea(lineaId, comando.Motivo, _reloj);
        if (devuelta.EsFallo)
        {
            return Resultado.Fallo<RemesaDto>(devuelta.Error);
        }

        if (devuelta.Valor is { } movimientoId && await _movimientos.ObtenerAsync(movimientoId, ct).ConfigureAwait(false) is { } cobro)
        {
            _movimientos.Eliminar(cobro);
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(RemesaDto.Desde(remesa, detalle: true));
    }

    /// <summary>Anula una remesa que aún no se ha cobrado.</summary>
    public async Task<Resultado<RemesaDto>> AnularAsync(Guid empresaId, Guid id, MotivoRemesaComando comando, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(comando);
        var remesa = await _remesas.ObtenerAsync(empresaId, id, ct).ConfigureAwait(false);
        if (remesa is null)
        {
            return NoExiste<RemesaDto>();
        }

        var anular = remesa.Anular(comando.Motivo, _reloj);
        if (anular.EsFallo)
        {
            return Resultado.Fallo<RemesaDto>(anular.Error);
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(RemesaDto.Desde(remesa, detalle: true));
    }

    private async Task<(decimal Total, string? Error)> TotalDocumentoAsync(Guid empresaId, TipoDocumentoTesoreria tipo, Guid documentoId, CancellationToken ct)
    {
        if (tipo == TipoDocumentoTesoreria.Factura)
        {
            var f = await _facturas.ObtenerAsync(documentoId, ct).ConfigureAwait(false);
            if (f is null)
            {
                return (0m, "la factura ya no existe");
            }

            return string.Equals(f.Estado, "Emitida", StringComparison.OrdinalIgnoreCase)
                ? (f.Total, null)
                : (0m, $"la factura está {f.Estado.ToLowerInvariant()}");
        }

        var p = await _cartera.ObtenerAsync(empresaId, documentoId, ct).ConfigureAwait(false);
        return p is null ? (0m, "la partida de cartera ya no existe") : (p.Importe, null);
    }

    private static Resultado<T> NoExiste<T>() => Resultado.Fallo<T>(Error.NoEncontrado("remesa.no_encontrada", "La remesa no existe."));
}
