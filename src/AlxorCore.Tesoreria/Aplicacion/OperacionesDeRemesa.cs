using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Tesoreria.Dominio;

namespace AlxorCore.Tesoreria.Aplicacion;

/// <summary>La remesa o el efecto del que sale una operación.</summary>
/// <param name="Nombre">«Remesa nº 3», «Pagaré nº 8200123»: el medio con el que se registran sus cobros o sus pagos.</param>
internal sealed record RemesaDeOrigen(Guid EmpresaId, Guid Id, OrigenOperacion Origen, SentidoMovimiento Sentido, string Nombre)
{
    public static RemesaDeOrigen De(RemesaAdeudos r) => new(r.EmpresaId, r.Id, OrigenOperacion.Remesa, SentidoMovimiento.Cobro, $"Remesa nº {r.Numero}");

    public static RemesaDeOrigen De(RemesaPago r) => new(r.EmpresaId, r.Id, OrigenOperacion.RemesaPago, SentidoMovimiento.Pago, $"Remesa de pagos nº {r.Numero}");

    public static RemesaDeOrigen De(Efecto e) => new(e.EmpresaId, e.Id, OrigenOperacion.Efecto, e.Sentido, e.Nombre);

    public TipoOperacion Tipo => Sentido == SentidoMovimiento.Pago ? TipoOperacion.Pago : TipoOperacion.Cobro;
}

/// <summary>Un vencimiento de una remesa o de un efecto que se cobra, se paga o se devuelve.</summary>
/// <param name="Id">El de su línea en la remesa o en el efecto.</param>
/// <param name="Descripcion">El documento y, si tiene varios, el plazo.</param>
/// <param name="Importe">En negativo, el documento vuelve a estar pendiente: es una devolución o un abono que se descuenta.</param>
internal sealed record VencimientoDeRemesa(Guid Id, TipoDocumentoTesoreria Tipo, Guid DocumentoId, int Vencimiento, string Referencia, string Descripcion, decimal Importe, Guid? TerceroId, string Tercero)
{
    public static VencimientoDeRemesa De(LineaRemesaAdeudo l, bool devuelto) =>
        new(l.Id, l.TipoDocumento, l.DocumentoId, l.NumeroVencimiento, l.Referencia, l.Descripcion, devuelto ? -l.Importe : l.Importe, l.ClienteId, l.ClienteNombre);

    public static VencimientoDeRemesa De(LineaRemesaPago l, bool devuelto) =>
        new(l.Id, l.TipoDocumento, l.DocumentoId, l.NumeroVencimiento, l.Referencia, l.Descripcion, devuelto ? -l.Importe : l.Importe, l.ProveedorId, l.ProveedorNombre);

    /// <summary>Al liquidarlo se cancela la cuenta de sus efectos comerciales, si se registró en ella. Al devolverlo se debe de nuevo el documento.</summary>
    public static VencimientoDeRemesa De(Efecto e, PartidaEfecto p, bool devuelto) =>
        new(p.Id, p.TipoDocumento, p.DocumentoId, p.NumeroVencimiento, p.Referencia, p.Descripcion, devuelto ? -p.Importe : p.Importe, e.TerceroId, e.Tercero)
        {
            Cuenta = devuelto || e.ContableId is null ? null : CuentasDeTesoreria.DeEfectos(e.Sentido),
        };

    /// <summary>La cuenta en la que está la deuda, si no es la del cliente o la del proveedor.</summary>
    public string? Cuenta { get; init; }
}

/// <summary>Las operaciones de la cuenta con lo que hace el banco con una remesa o con un efecto. Se guardan con ellos.</summary>
public sealed class OperacionesDeRemesa
{
    private readonly IRepositorioMovimientos _movimientos;
    private readonly IRepositorioOperaciones _operaciones;
    private readonly OperacionesAutomaticas _automaticas;
    private readonly LectorDocumentos _documentos;
    private readonly IUnidadDeTrabajoTesoreria _unidad;
    private readonly IUsuariosDeEmpresa _usuarios;
    private readonly IReloj _reloj;

    public OperacionesDeRemesa(IRepositorioMovimientos movimientos, IRepositorioOperaciones operaciones, OperacionesAutomaticas automaticas, LectorDocumentos documentos, IUnidadDeTrabajoTesoreria unidad,
        IUsuariosDeEmpresa usuarios, IReloj reloj) =>
        (_movimientos, _operaciones, _automaticas, _documentos, _unidad, _usuarios, _reloj) = (movimientos, operaciones, automaticas, documentos, unidad, usuarios, reloj);

    internal async Task BloquearSaldosAsync(IEnumerable<Guid> documentos, CancellationToken ct)
    {
        foreach (var documento in documentos.Distinct().Order())
        {
            await _unidad.BloquearAsync(Turnos.De("saldo", documento), ct).ConfigureAwait(false);
        }
    }

    /// <summary>La operación con unos vencimientos, y el movimiento de cada uno en <paramref name="hechos"/>.</summary>
    internal async Task<Resultado<OperacionTesoreria>> DeVencimientosAsync(RemesaDeOrigen remesa, IEnumerable<VencimientoDeRemesa> vencimientos, DateOnly fecha, string metodo, LugarDelDinero lugar,
        Dictionary<Guid, Guid> hechos, List<ConceptoAplicado> conceptos, CancellationToken ct)
    {
        var movimientos = new List<Movimiento>();
        var partidas = new List<PartidaOperacion>();
        foreach (var v in vencimientos)
        {
            var movimiento = v.Importe < 0m ? Movimiento.Devolver(remesa.EmpresaId, v.DocumentoId, -v.Importe, fecha, metodo, _reloj, tipo: v.Tipo, sentido: remesa.Sentido)
                : Movimiento.Crear(remesa.EmpresaId, v.Tipo, v.DocumentoId, remesa.Sentido, v.Importe, fecha, metodo, _reloj);
            if (movimiento.EsFallo)
            {
                return Resultado.Fallo<OperacionTesoreria>(movimiento.Error);
            }

            movimientos.Add(movimiento.Valor.Del(v.Vencimiento));
            var partida = await _documentos.LeerAsync(remesa.EmpresaId, v.Tipo, v.DocumentoId, ct).ConfigureAwait(false) is { } documento ? documento.Partida(movimiento.Valor)
                : new PartidaOperacion(v.Tipo, v.DocumentoId, v.Referencia, v.Vencimiento, movimiento.Valor.Importe, null, null, 0m, v.TerceroId, v.Tercero);
            partidas.Add(v.Cuenta is null ? partida : partida with { Cuenta = v.Cuenta });
            hechos[v.Id] = movimiento.Valor.Id;
        }

        var operacion = OperacionTesoreria.DeDocumentos(remesa.EmpresaId, remesa.Tipo, fecha, lugar, partidas, conceptos, new DatosOperacion(metodo), remesa.Origen, remesa.Id,
            await _usuarios.ActualAsync(ct).ConfigureAwait(false), _reloj.AhoraUtc);
        if (operacion.EsCorrecto)
        {
            await _automaticas.NumerarAsync(operacion.Valor, null, ct).ConfigureAwait(false);
            _operaciones.Agregar(operacion.Valor);
            movimientos.ForEach(m => _movimientos.Agregar(m.EnOperacion(operacion.Valor.Id)));
        }

        return operacion;
    }

    /// <summary>La operación con lo que carga o abona el banco sin saldar ningún documento.</summary>
    /// <param name="referencia">Lo que ha hecho el banco.</param>
    internal async Task<Resultado<OperacionTesoreria>> DirectaAsync(RemesaDeOrigen remesa, DateOnly fecha, LugarDelDinero lugar, string referencia, List<ConceptoAplicado> conceptos, CancellationToken ct)
    {
        var operacion = OperacionTesoreria.Directa(remesa.EmpresaId, fecha, lugar, conceptos, new DatosOperacion(remesa.Nombre, referencia), remesa.Origen, remesa.Id,
            await _usuarios.ActualAsync(ct).ConfigureAwait(false), _reloj.AhoraUtc);
        if (operacion.EsCorrecto)
        {
            await _automaticas.NumerarAsync(operacion.Valor, null, ct).ConfigureAwait(false);
            _operaciones.Agregar(operacion.Valor);
        }

        return operacion;
    }

    /// <summary>El último día en que se cobraron o se pagaron unos vencimientos. Null si ninguno lo está.</summary>
    internal async Task<DateOnly?> UltimaFechaAsync(IEnumerable<Guid?> movimientos, CancellationToken ct)
    {
        DateOnly? ultima = null;
        foreach (var id in movimientos.OfType<Guid>())
        {
            if (await _movimientos.ObtenerAsync(id, ct).ConfigureAwait(false) is { } m && (ultima is null || m.Fecha > ultima))
            {
                ultima = m.Fecha;
            }
        }

        return ultima;
    }

    /// <summary>Lo que falta por saldar de un documento. Null si ya no existe.</summary>
    internal async Task<decimal?> PendienteAsync(Guid empresaId, TipoDocumentoTesoreria tipo, Guid documentoId, CancellationToken ct) =>
        await _documentos.LeerAsync(empresaId, tipo, documentoId, ct).ConfigureAwait(false) is { } documento
            ? Redondeo.Dos(documento.Total - await _movimientos.SumaAsync(tipo, documentoId, ct).ConfigureAwait(false)) : null;

    /// <summary>Los conceptos con importe.</summary>
    internal static List<ConceptoAplicado> Conceptos(params (ConceptoOperacion Concepto, decimal Importe)[] importes) =>
        importes.Select(i => (i.Concepto, Importe: Redondeo.Dos(i.Importe))).Where(i => i.Importe != 0m).Select(i => ConceptosDeOperacion.De(i.Concepto).Por(i.Importe)).ToList();
}
