using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Persistencia;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AlxorCore.Facturacion.Infraestructura;

internal sealed class ConfiguracionTicketAparcado : IEntityTypeConfiguration<TicketAparcado>
{
    public void Configure(EntityTypeBuilder<TicketAparcado> builder)
    {
        builder.ToTable("ticket_aparcado");
        builder.HasKey(t => t.Id);
        builder.Property(t => t.Id).HasColumnName("id");
        builder.Property(t => t.EmpresaId).HasColumnName("empresa_id").IsRequired();
        builder.Property(t => t.Nombre).HasColumnName("nombre").HasMaxLength(TicketAparcado.LongitudMaximaNombre).IsRequired();
        builder.Property(t => t.ClienteId).HasColumnName("cliente_id");
        builder.Property(t => t.ClienteNombre).HasColumnName("cliente_nombre").HasMaxLength(200);
        builder.Property(t => t.ConFactura).HasColumnName("con_factura").IsRequired();
        builder.Property(t => t.Lineas).HasColumnName("lineas").HasColumnType("jsonb").IsRequired().HasDefaultValueSql("'[]'::jsonb")
            .HasConversion(ConversionJson.Lista<LineaAparcada>(), ConversionJson.ComparadorLista<LineaAparcada>());
        builder.Property(t => t.Total).HasColumnName("total").HasColumnType("numeric(14,2)").IsRequired();
        builder.Property(t => t.AparcadoEn).HasColumnName("aparcado_en").IsRequired();
        builder.Property(t => t.AparcadoPorId).HasColumnName("aparcado_por_id");
        builder.Property(t => t.AparcadoPorNombre).HasColumnName("aparcado_por_nombre").HasMaxLength(Autor.LongitudMaximaNombre).IsRequired();
        builder.HasIndex(t => new { t.EmpresaId, t.AparcadoEn }).HasDatabaseName("ix_ticket_aparcado_empresa");
        builder.Ignore(t => t.EventosDominio);
    }
}

internal sealed class RepositorioTicketsAparcados : IRepositorioTicketsAparcados
{
    private readonly FacturacionDbContext _contexto;

    public RepositorioTicketsAparcados(FacturacionDbContext contexto) => _contexto = contexto;

    public void Agregar(TicketAparcado ticket) => _contexto.TicketsAparcados.Add(ticket);

    public async Task<IReadOnlyList<TicketAparcado>> ListarAsync(Guid empresaId, CancellationToken ct = default) =>
        await _contexto.TicketsAparcados.AsNoTracking().Where(t => t.EmpresaId == empresaId).OrderBy(t => t.AparcadoEn).ThenBy(t => t.Id).ToListAsync(ct).ConfigureAwait(false);

    public Task<TicketAparcado?> ObtenerAsync(Guid empresaId, Guid id, CancellationToken ct = default) =>
        _contexto.TicketsAparcados.AsNoTracking().FirstOrDefaultAsync(t => t.EmpresaId == empresaId && t.Id == id, ct);

    public async Task<bool> QuitarAsync(Guid empresaId, Guid id, CancellationToken ct = default) =>
        await _contexto.TicketsAparcados.Where(t => t.EmpresaId == empresaId && t.Id == id).ExecuteDeleteAsync(ct).ConfigureAwait(false) == 1;
}

internal sealed class ConsultaMostrador : IConsultaMostrador
{
    private readonly FacturacionDbContext _contexto;

    public ConsultaMostrador(FacturacionDbContext contexto) => _contexto = contexto;

    public async Task<IReadOnlyList<Guid>> MasVendidosAsync(Guid empresaId, DateOnly desde, int cuantos, CancellationToken ct = default) =>
        await _contexto.Facturas.AsNoTracking()
            .Where(f => f.EmpresaId == empresaId && f.FechaEmision >= desde && f.Estado == EstadoFactura.Emitida && f.TipoFactura != TipoFactura.Rectificativa && f.PreciosConIvaIncluido && !f.EsCanje)
            .SelectMany(f => f.Lineas).Where(l => l.ProductoId != null)
            .GroupBy(l => l.ProductoId!.Value)
            .Select(g => new { Articulo = g.Key, Veces = g.Count() })
            .OrderByDescending(x => x.Veces).ThenBy(x => x.Articulo)
            .Take(cuantos).Select(x => x.Articulo).ToListAsync(ct).ConfigureAwait(false);

    public async Task<IReadOnlyList<VentaReciente>> UltimasAsync(Guid empresaId, int cuantas, string? texto = null, CancellationToken ct = default)
    {
        var patron = string.IsNullOrWhiteSpace(texto) ? null : $"%{RepositorioPedidosVenta.Literal(texto.Trim())}%";
        var ventas = await _contexto.Facturas.AsNoTracking()
            .Where(f => f.EmpresaId == empresaId && f.PreciosConIvaIncluido && f.TipoFactura != TipoFactura.Rectificativa && !f.EsCanje
                && (patron == null || EF.Functions.ILike(f.NumeroCompleto, patron, "\\") || (f.CanjeadaEnNumero != null && EF.Functions.ILike(f.CanjeadaEnNumero, patron, "\\"))
                    || (f.ClienteId != null && EF.Functions.ILike(f.ClienteNombre, patron, "\\"))))
            .OrderByDescending(f => f.CreadoEn).ThenByDescending(f => f.Numero)
            .Take(cuantas)
            .Select(f => new { f.Id, f.NumeroCompleto, f.TipoFactura, f.FechaEmision, f.ClienteId, f.ClienteNombre, f.Total, f.FormaPagoNombre, f.Mostrador, f.Estado, f.CanjeadaEnId, f.CanjeadaEnNumero })
            .ToListAsync(ct).ConfigureAwait(false);
        return ventas.Select(f => new VentaReciente(f.Id, f.NumeroCompleto, f.TipoFactura == TipoFactura.Ordinaria, f.FechaEmision, f.Mostrador?.Hora, f.ClienteId is null ? null : f.ClienteNombre, f.Total,
            f.Mostrador is null ? f.FormaPagoNombre : f.Mostrador.Metodos, f.Mostrador?.Pendiente ?? 0m, f.Estado == EstadoFactura.Anulada)
        {
            ClienteId = f.ClienteId,
            FacturaId = f.CanjeadaEnId,
            Factura = f.CanjeadaEnNumero,
            Corregida = f.Estado == EstadoFactura.Rectificada,
        }).ToList();
    }

    public async Task<VentasDeTurno> DeTurnoAsync(Guid empresaId, Guid turnoCajaId, CancellationToken ct = default)
    {
        var todas = (await _contexto.Facturas.AsNoTracking().AsSplitQuery().Where(f => f.EmpresaId == empresaId && f.TurnoCajaId == turnoCajaId).ToListAsync(ct).ConfigureAwait(false))
            .OrderBy(f => f.CreadoEn).ThenBy(f => f.Numero).ToList();
        var buenas = todas.Where(f => f.Estado != EstadoFactura.Anulada).ToList();
        var impuestos = buenas.SelectMany(f => FacturaDto.Desde(f).Impuestos)
            .GroupBy(i => (i.PorcentajeIva, i.PorcentajeRecargo, i.EsIgic))
            .Select(g => new LineaCuadroImpuestos(g.Key.PorcentajeIva, g.Sum(i => i.Base), g.Sum(i => i.CuotaIva), g.Key.PorcentajeRecargo, g.Sum(i => i.CuotaRecargo), g.Key.EsIgic))
            .OrderBy(i => i.EsIgic).ThenByDescending(i => i.PorcentajeIva).ThenBy(i => i.PorcentajeRecargo).ToList();
        var personas = buenas.GroupBy(f => f.Mostrador?.Atendio).Select(g => new VentasDePersona(g.Key, g.Count(), g.Sum(f => f.Total))).OrderByDescending(p => p.Total).ToList();
        return new VentasDeTurno(Grupo(buenas.Where(f => f.TipoFactura == TipoFactura.Simplificada)), Grupo(buenas.Where(f => f.TipoFactura != TipoFactura.Simplificada)),
            todas.Where(f => f.Estado == EstadoFactura.Anulada).Select(f => f.NumeroCompleto).ToList(), buenas.Sum(f => f.Mostrador?.Pendiente ?? 0m), impuestos, personas);

        static GrupoDeVentas Grupo(IEnumerable<Factura> facturas)
        {
            var suyas = facturas.ToList();
            return new GrupoDeVentas(suyas.Count, suyas.Sum(f => f.Total), suyas.FirstOrDefault()?.NumeroCompleto, suyas.LastOrDefault()?.NumeroCompleto);
        }
    }

    public async Task<IReadOnlyDictionary<Guid, (string Numero, string? Cliente)>> NombresAsync(Guid empresaId, IReadOnlyCollection<Guid> facturas, CancellationToken ct = default) =>
        facturas is { Count: > 0 }
            ? (await _contexto.Facturas.AsNoTracking().Where(f => f.EmpresaId == empresaId && facturas.Contains(f.Id)).Select(f => new { f.Id, f.NumeroCompleto, f.ClienteId, f.ClienteNombre }).ToListAsync(ct).ConfigureAwait(false))
                .ToDictionary(f => f.Id, f => (f.NumeroCompleto, f.ClienteId is null ? null : f.ClienteNombre))
            : new Dictionary<Guid, (string, string?)>();
}
