using AlxorCore.Tesoreria.Aplicacion;
using AlxorCore.Tesoreria.Dominio;
using Microsoft.EntityFrameworkCore;

namespace AlxorCore.Tesoreria.Infraestructura;

/// <summary>
/// Lee de una vez los documentos con importe pendiente. Con años de facturas, cargarlas todas para quedarse con unas pocas sería lento: lo que está saldado se descarta en la base de datos. Solo lectura,
/// y con la misma separación por empresa que sus tablas.
/// </summary>
internal sealed class LectorCartera : ILectorCartera
{
    private readonly TesoreriaDbContext _contexto;

    public LectorCartera(TesoreriaDbContext contexto) => _contexto = contexto;

    private sealed record Fila(Guid Id, string Numero, string? Registro, string? Concepto, Guid? TerceroId, string? Tercero, DateOnly Emision, DateOnly Vence, decimal Total, string Divisa, decimal? TotalDivisa,
        string? FormaPago, string? Medio, Guid? CuentaBancariaId, decimal Liquidado, decimal LiquidadoDivisa);

    private sealed record Plazo(Guid DocumentoId, int Numero, DateOnly Fecha, decimal Importe, decimal? ImporteDivisa);

    public async Task<IReadOnlyList<DocumentoEnCartera>> LeerAsync(Guid empresaId, FiltroCartera filtro, int maximo, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(filtro);
        var cobro = filtro.Sentido == SentidoMovimiento.Cobro;
        var patron = string.IsNullOrWhiteSpace(filtro.Texto) ? null
            : $"%{filtro.Texto.Trim().Replace("\\", "\\\\", StringComparison.Ordinal).Replace("%", "\\%", StringComparison.Ordinal).Replace("_", "\\_", StringComparison.Ordinal)}%";
        var suyos = Elegidas(cobro ? Facturas(empresaId) : Gastos(empresaId), filtro, patron);
        var iniciales = Elegidas(Iniciales(empresaId, filtro.Sentido.ToString()), filtro, patron);

        var tipo = cobro ? TipoDocumentoTesoreria.Factura : TipoDocumentoTesoreria.Gasto;
        var filas = await suyos.OrderBy(f => f.Vence).ThenBy(f => f.Id).Take(maximo).ToListAsync(ct).ConfigureAwait(false);
        var otras = await iniciales.OrderBy(f => f.Vence).ThenBy(f => f.Id).Take(maximo).ToListAsync(ct).ConfigureAwait(false);
        var ids = filas.Select(f => f.Id).ToArray();
        var plazos = (ids.Length == 0 ? [] : await (cobro
                ? _contexto.Database.SqlQuery<Plazo>($"""
                    SELECT factura_id AS "DocumentoId", numero AS "Numero", fecha AS "Fecha", importe AS "Importe", importe_divisa AS "ImporteDivisa" FROM facturacion.vencimiento_factura WHERE factura_id = ANY({ids})
                    """)
                : _contexto.Database.SqlQuery<Plazo>($"""
                    SELECT gasto_id AS "DocumentoId", numero AS "Numero", fecha AS "Fecha", importe AS "Importe", importe_divisa AS "ImporteDivisa" FROM gastos.vencimiento_gasto WHERE gasto_id = ANY({ids})
                    """)).ToListAsync(ct).ConfigureAwait(false)).ToLookup(p => p.DocumentoId);

        return filas.ConvertAll(f => De(f, tipo) with { Plazos = plazos[f.Id].OrderBy(p => p.Fecha).ThenBy(p => p.Numero).Select(p => new PlazoEnCartera(p.Numero, p.Fecha, p.Importe, p.ImporteDivisa)).ToList() })
            .Concat(otras.ConvertAll(f => De(f, TipoDocumentoTesoreria.CarteraInicial))).OrderBy(d => d.Vence).Take(maximo).ToList();
    }

    private static DocumentoEnCartera De(Fila f, TipoDocumentoTesoreria tipo) => new(tipo, f.Id, f.Numero, f.Registro, f.Concepto, f.TerceroId, f.Tercero ?? string.Empty, f.Emision, f.Vence, f.Total, f.Divisa, f.TotalDivisa,
        f.FormaPago, f.Medio, f.CuentaBancariaId, f.Liquidado, f.LiquidadoDivisa);

    private static IQueryable<Fila> Elegidas(IQueryable<Fila> filas, FiltroCartera filtro, string? patron)
    {
        var suyas = filtro.TerceroId is not { } tercero ? filas : filas.Where(f => f.TerceroId == tercero);
        if (filtro.Documentos?.ToArray() is { } documentos)
        {
            suyas = suyas.Where(f => documentos.Contains(f.Id));
        }

        return patron is null ? suyas : suyas.Where(f => EF.Functions.ILike(f.Numero, patron, "\\") || (f.Registro != null && EF.Functions.ILike(f.Registro, patron, "\\"))
            || (f.Tercero != null && EF.Functions.ILike(f.Tercero, patron, "\\")) || (f.Concepto != null && EF.Functions.ILike(f.Concepto, patron, "\\")));
    }

    // El ticket cambiado por una factura se cobra en el ticket, a nombre del cliente de la factura.
    private IQueryable<Fila> Facturas(Guid empresaId) => _contexto.Database.SqlQuery<Fila>($"""
        SELECT f.id AS "Id", f.numero_completo AS "Numero", NULL::text AS "Registro", f.referencia AS "Concepto", coalesce(c.cliente_id, f.cliente_id) AS "TerceroId",
            coalesce(c.cliente_nombre, f.cliente_nombre) AS "Tercero", f.fecha_emision AS "Emision", f.fecha_vencimiento AS "Vence", f.total AS "Total", f.divisa AS "Divisa", f.total_divisa AS "TotalDivisa",
            f.forma_pago_nombre AS "FormaPago", fp.medio AS "Medio", f.cuenta_cobro_id AS "CuentaBancariaId", coalesce(m.euros, 0) AS "Liquidado", coalesce(m.en_divisa, 0) AS "LiquidadoDivisa"
        FROM facturacion.factura f
        LEFT JOIN facturacion.factura c ON c.id = f.canjeada_en_id
        LEFT JOIN organizacion.forma_pago fp ON fp.id = f.forma_pago_id
        LEFT JOIN (SELECT documento_id, sum(importe) AS euros, sum(importe_divisa) AS en_divisa FROM tesoreria.movimiento WHERE empresa_id = {empresaId} AND tipo_documento = 'Factura' GROUP BY documento_id) m
            ON m.documento_id = f.id
        WHERE f.empresa_id = {empresaId} AND f.estado = 'Emitida' AND NOT f.es_canje AND f.total <> coalesce(m.euros, 0)
        """);

    private IQueryable<Fila> Gastos(Guid empresaId) => _contexto.Database.SqlQuery<Fila>($"""
        SELECT g.id AS "Id", coalesce(g.numero_factura_proveedor, g.serie || g.ejercicio || '/' || lpad(g.numero::text, 5, '0')) AS "Numero", g.serie || g.ejercicio || '/' || lpad(g.numero::text, 5, '0') AS "Registro",
            g.concepto AS "Concepto", g.proveedor_id AS "TerceroId", g.proveedor_texto AS "Tercero", g.fecha_factura AS "Emision", g.fecha_vencimiento AS "Vence", g.total AS "Total", g.divisa AS "Divisa",
            CASE WHEN g.divisa <> 'EUR' THEN g.total_divisa END AS "TotalDivisa", fp.nombre AS "FormaPago", fp.medio AS "Medio", ct.cuenta_bancaria_empresa_id AS "CuentaBancariaId",
            coalesce(m.euros, 0) AS "Liquidado", coalesce(m.en_divisa, 0) AS "LiquidadoDivisa"
        FROM gastos.gasto g
        LEFT JOIN organizacion.forma_pago fp ON fp.id = g.forma_pago_id
        LEFT JOIN terceros.condiciones_tercero_empresa ct ON ct.empresa_id = {empresaId} AND ct.tipo = 'Proveedor' AND ct.tercero_id = g.proveedor_id
        LEFT JOIN (SELECT documento_id, sum(importe) AS euros, sum(importe_divisa) AS en_divisa FROM tesoreria.movimiento WHERE empresa_id = {empresaId} AND tipo_documento = 'Gasto' GROUP BY documento_id) m
            ON m.documento_id = g.id
        WHERE g.empresa_id = {empresaId} AND g.estado = 'Registrado' AND g.total <> coalesce(m.euros, 0)
        """);

    private IQueryable<Fila> Iniciales(Guid empresaId, string sentido) => _contexto.Database.SqlQuery<Fila>($"""
        SELECT p.id AS "Id", coalesce(p.referencia, 'Saldo inicial') AS "Numero", NULL::text AS "Registro", CASE WHEN p.origen = 'SaldoInicial' THEN 'Cartera inicial' END AS "Concepto", p.tercero_id AS "TerceroId", p.tercero_nombre AS "Tercero",
            p.fecha_emision AS "Emision", p.vencimiento AS "Vence", p.importe AS "Total", 'EUR' AS "Divisa", NULL::numeric AS "TotalDivisa", NULL::text AS "FormaPago", NULL::text AS "Medio",
            NULL::uuid AS "CuentaBancariaId", coalesce(m.euros, 0) AS "Liquidado", 0::numeric AS "LiquidadoDivisa"
        FROM tesoreria.cartera_inicial p
        LEFT JOIN (SELECT documento_id, sum(importe) AS euros FROM tesoreria.movimiento WHERE empresa_id = {empresaId} AND tipo_documento = 'CarteraInicial' GROUP BY documento_id) m ON m.documento_id = p.id
        WHERE p.empresa_id = {empresaId} AND p.sentido = {sentido} AND p.importe <> coalesce(m.euros, 0)
        """);
}
