using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Consultas;
using AlxorCore.Nucleo.Dominio;
using AlxorCore.Nucleo.Multiempresa;
using AlxorCore.Persistencia;
using AlxorCore.Terceros.Aplicacion;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AlxorCore.Facturacion.Infraestructura;

/// <summary>Contexto de persistencia del módulo Facturación.</summary>
public sealed class FacturacionDbContext : DbContextEmpresaBase, IUnidadDeTrabajoFacturacion
{
    public FacturacionDbContext(DbContextOptions<FacturacionDbContext> opciones, IPublicadorEventos publicador, IContextoEmpresa contexto)
        : base(opciones, publicador, contexto)
    {
    }

    public const string Esquema = "facturacion";

    public DbSet<Factura> Facturas => Set<Factura>();

    public DbSet<FacturaRecurrente> FacturasRecurrentes => Set<FacturaRecurrente>();

    public DbSet<Presupuesto> Presupuestos => Set<Presupuesto>();

    public DbSet<PedidoVenta> PedidosVenta => Set<PedidoVenta>();

    public DbSet<AlbaranVenta> AlbaranesVenta => Set<AlbaranVenta>();

    public DbSet<CartaPorte> CartasPorte => Set<CartaPorte>();

    public DbSet<FicheroDeca> FicherosDeca => Set<FicheroDeca>();

    public DbSet<LiquidacionComisiones> LiquidacionesComisiones => Set<LiquidacionComisiones>();

    public DbSet<MensajeSalida> MensajesSalida => Set<MensajeSalida>();

    public DbSet<CargoAbonoDefecto> CargosAbonoDefecto => Set<CargoAbonoDefecto>();

    public DbSet<SolicitudFacturaPendiente> SolicitudesFactura => Set<SolicitudFacturaPendiente>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Esquema);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(FacturacionDbContext).Assembly);
        AplicarFiltroMultiempresa(modelBuilder);
    }
}

internal sealed class ConfiguracionFactura : IEntityTypeConfiguration<Factura>
{
    private static PortesFactura ParsePortes(string? valor) =>
        Enum.TryParse<PortesFactura>(valor, out var p) ? p : PortesFactura.NoAplica;

    public void Configure(EntityTypeBuilder<Factura> builder)
    {
        builder.ToTable("factura");
        builder.HasKey(f => f.Id);
        builder.Property(f => f.Id).HasColumnName("id");
        builder.Property(f => f.EmpresaId).HasColumnName("empresa_id").IsRequired();

        builder.Property(f => f.Prefijo).HasColumnName("prefijo").HasMaxLength(10).IsRequired();
        builder.Property(f => f.Ejercicio).HasColumnName("ejercicio").IsRequired();
        builder.Property(f => f.Numero).HasColumnName("numero").IsRequired();
        builder.Property(f => f.NumeroCompleto).HasColumnName("numero_completo").HasMaxLength(30).IsRequired();
        builder.HasIndex(f => new { f.EmpresaId, f.Prefijo, f.Ejercicio, f.Numero })
            .IsUnique().HasDatabaseName("ux_factura_numero");

        // Modelo multi-tenant (BD compartida): los listados y los informes filtran y ordenan por
        // empresa + fecha de emisión (ver Persistencia.cs: OrderByDescending(FechaEmision) y los
        // filtros FechaEmision >= desde / <= hasta). Índice de cabecera empresa_id para que esas
        // consultas escalen por tenant, igual que presupuesto y gasto.
        builder.HasIndex(f => new { f.EmpresaId, f.FechaEmision }).HasDatabaseName("ix_factura_empresa_fecha");

        // Para hallar el extremo de la cadena VeriFactu (registro cuya huella no sigue ningún otro).
        builder.HasIndex(f => f.RectificaFacturaId).HasDatabaseName("ix_factura_rectifica").HasFilter("rectifica_factura_id IS NOT NULL");
        builder.HasIndex(f => new { f.EmpresaId, f.HuellaAnterior }).HasDatabaseName("ix_factura_huella_anterior");
        builder.HasIndex(f => new { f.EmpresaId, f.HuellaAnteriorAnulacion }).HasDatabaseName("ix_factura_huella_anterior_anulacion");

        builder.Property(f => f.FechaEmision).HasColumnName("fecha_emision").IsRequired();
        builder.Property(f => f.FechaOperacion).HasColumnName("fecha_operacion").IsRequired();
        builder.Property(f => f.FechaDevengo).HasColumnName("fecha_devengo").IsRequired();
        builder.Property(f => f.FechaVencimiento).HasColumnName("fecha_vencimiento").IsRequired();

        builder.Property(f => f.ClienteId).HasColumnName("cliente_id");
        builder.Property(f => f.ClienteNombre).HasColumnName("cliente_nombre").HasMaxLength(200).IsRequired();
        builder.Property(f => f.ClienteNif).HasColumnName("cliente_nif").HasMaxLength(20);
        builder.Property(f => f.ClienteCalle).HasColumnName("cliente_calle").HasMaxLength(200);
        builder.Property(f => f.ClienteCodigoPostal).HasColumnName("cliente_cp").HasMaxLength(10);
        builder.Property(f => f.ClientePoblacion).HasColumnName("cliente_poblacion").HasMaxLength(120);
        builder.Property(f => f.ClienteProvincia).HasColumnName("cliente_provincia").HasMaxLength(120);
        builder.Property(f => f.Pais).HasColumnName("pais").HasMaxLength(2).IsRequired();
        builder.Property(f => f.ActividadNegocioId).HasColumnName("actividad_negocio_id");
        builder.Property(f => f.CentroCosteId).HasColumnName("centro_coste_id");
        builder.Property(f => f.RepartoCentros).HasColumnName("reparto_centros").HasColumnType("jsonb").IsRequired().HasDefaultValueSql("'[]'::jsonb")
            .HasConversion(AlxorCore.Persistencia.ConversionJson.Lista<AlxorCore.Nucleo.Aplicacion.ImporteCentro>(),
                AlxorCore.Persistencia.ConversionJson.ComparadorLista<AlxorCore.Nucleo.Aplicacion.ImporteCentro>());
        builder.Property(f => f.MencionFiscal).HasColumnName("mencion_fiscal").HasMaxLength(500);
        builder.Property(f => f.MencionPlastico).HasColumnName("mencion_plastico").HasMaxLength(Factura.LongitudMaximaMencionPlastico);
        builder.Ignore(f => f.ImpuestoPlasticoAparte);
        builder.Property(f => f.Referencia).HasColumnName("referencia").HasMaxLength(Factura.LongitudMaximaReferencia);
        builder.Property(f => f.Observaciones).HasColumnName("observaciones").HasMaxLength(Factura.LongitudMaximaObservaciones);
        builder.Property(f => f.ComercialId).HasColumnName("comercial_id");
        builder.Property(f => f.ComercialNombre).HasColumnName("comercial_nombre").HasMaxLength(Factura.LongitudMaximaComercial);
        builder.Property(f => f.FormaPagoId).HasColumnName("forma_pago_id");
        builder.Property(f => f.FormaPagoNombre).HasColumnName("forma_pago_nombre").HasMaxLength(Factura.LongitudMaximaFormaPago);
        builder.Property(f => f.AlmacenId).HasColumnName("almacen_id");
        builder.Property(f => f.AlmacenNombre).HasColumnName("almacen_nombre").HasMaxLength(Factura.LongitudMaximaComercial);
        builder.Property(f => f.DireccionEnvio).HasColumnName("direccion_envio").HasMaxLength(Factura.LongitudMaximaDireccionEnvio);
        builder.Property(f => f.Incoterm).HasColumnName("incoterm").HasMaxLength(3);
        builder.Property(f => f.TransportistaId).HasColumnName("transportista_id");
        builder.Property(f => f.TransportistaNombre).HasColumnName("transportista_nombre").HasMaxLength(Factura.LongitudMaximaComercial);
        builder.Property(f => f.Portes).HasColumnName("portes").HasMaxLength(10)
            .HasConversion(v => v.ToString(), v => ParsePortes(v));
        builder.Property(f => f.DescuentoProntoPago).HasColumnName("descuento_pronto_pago").HasColumnType("numeric(5,2)");

        builder.Property(f => f.BaseImponible).HasColumnName("base_imponible").HasColumnType("numeric(14,2)").IsRequired();
        builder.Property(f => f.CuotaIva).HasColumnName("cuota_iva").HasColumnType("numeric(14,2)").IsRequired();
        builder.Property(f => f.PorcentajeIrpf).HasColumnName("porcentaje_irpf").HasColumnType("numeric(5,2)").IsRequired();
        builder.Property(f => f.RetencionIrpf).HasColumnName("retencion_irpf").HasColumnType("numeric(14,2)").IsRequired();
        builder.Property(f => f.RecargoEquivalencia).HasColumnName("recargo_equivalencia").IsRequired();
        builder.Property(f => f.RecargoTotal).HasColumnName("recargo_total").HasColumnType("numeric(14,2)").IsRequired();
        builder.Property(f => f.Total).HasColumnName("total").HasColumnType("numeric(14,2)").IsRequired();

        builder.Property(f => f.Estado).HasColumnName("estado").HasMaxLength(20).HasConversion<string>().IsRequired();
        builder.Property(f => f.TipoFactura).HasColumnName("tipo_factura").HasMaxLength(20).HasConversion<string>().IsRequired();
        builder.Property(f => f.RectificaFacturaId).HasColumnName("rectifica_factura_id");
        builder.Property(f => f.MotivoRectificacion).HasColumnName("motivo_rectificacion").HasMaxLength(300);

        builder.Property(f => f.CreadoEn).HasColumnName("creado_en").IsRequired();

        // Campos VeriFactu/SII reservados (nullable, sin lógica en el MVP).
        builder.Property(f => f.Huella).HasColumnName("huella").HasMaxLength(128);
        builder.Property(f => f.HuellaAnterior).HasColumnName("huella_anterior").HasMaxLength(128);
        builder.Property(f => f.IdRegistro).HasColumnName("id_registro").HasMaxLength(64);
        builder.Property(f => f.TipoOperacion).HasColumnName("tipo_operacion").HasMaxLength(20);
        builder.Property(f => f.EstadoEnvioAeat).HasColumnName("estado_envio_aeat").HasMaxLength(20);
        builder.Property(f => f.FechaHoraGenRegistro).HasColumnName("fecha_hora_gen_registro");
        builder.Property(f => f.HusoGenRegistro).HasColumnName("huso_gen_registro").HasDefaultValue(0).IsRequired();
        builder.Ignore(f => f.GeneracionRegistro);
        builder.Property(f => f.MotivoAnulacion).HasColumnName("motivo_anulacion").HasMaxLength(300);
        builder.Property(f => f.HuellaAnulacion).HasColumnName("huella_anulacion").HasMaxLength(128);
        builder.Property(f => f.HuellaAnteriorAnulacion).HasColumnName("huella_anterior_anulacion").HasMaxLength(128);
        builder.Property(f => f.FechaHoraAnulacion).HasColumnName("fecha_hora_anulacion");
        builder.Property(f => f.HusoAnulacion).HasColumnName("huso_anulacion").HasDefaultValue(0).IsRequired();
        builder.Ignore(f => f.GeneracionAnulacion);

        builder.Ignore(f => f.EventosDominio);
        builder.Ignore(f => f.ImporteComision);
        builder.Property(f => f.ComisionCongelada).HasColumnName("comision_congelada").HasDefaultValue(false).IsRequired();

        builder.OwnsMany(f => f.Lineas, linea =>
        {
            linea.ToTable("linea_factura");
            linea.WithOwner().HasForeignKey("factura_id");
            linea.HasKey(l => l.Id);
            linea.Property(l => l.Id).HasColumnName("id");
            linea.Property(l => l.EmpresaId).HasColumnName("empresa_id").IsRequired();
            linea.Property(l => l.Orden).HasColumnName("orden").IsRequired();
            linea.Property(l => l.ProductoId).HasColumnName("producto_id");
            linea.Property(l => l.Descripcion).HasColumnName("descripcion").HasMaxLength(300).IsRequired();
            linea.Property(l => l.Cantidad).HasColumnName("cantidad").HasColumnType("numeric(14,3)").IsRequired();
            linea.Property(l => l.PrecioUnitario).HasColumnName("precio_unitario").HasColumnType("numeric(18,6)").IsRequired();
            linea.Property(l => l.UnidadPrecio).HasColumnName("unidad_precio").HasMaxLength(20);
            linea.Property(l => l.PrecioEnUnidadPrecio).HasColumnName("precio_en_unidad_precio").HasColumnType("numeric(18,6)");
            linea.Property(l => l.FactorPrecio).HasColumnName("factor_precio").HasColumnType("numeric(18,6)").IsRequired();
            linea.Property(l => l.CosteUnitario).HasColumnName("coste_unitario").HasColumnType("numeric(14,4)").IsRequired();
            linea.Property(l => l.PorcentajeDescuento).HasColumnName("descuento").HasColumnType("numeric(5,2)").IsRequired();
            linea.Property(l => l.CodigoIva).HasColumnName("codigo_iva").HasMaxLength(AlxorCore.Nucleo.Comun.Impuesto.LongitudMaximaCodigo).IsRequired();
            linea.Property(l => l.PorcentajeIva).HasColumnName("porcentaje_iva").HasColumnType("numeric(5,2)").IsRequired();
            linea.Property(l => l.PorcentajeRecargo).HasColumnName("porcentaje_recargo").HasColumnType("numeric(5,2)").IsRequired();
            linea.Property(l => l.Base).HasColumnName("base").HasColumnType("numeric(14,2)").IsRequired();
            linea.Property(l => l.CuotaIva).HasColumnName("cuota_iva").HasColumnType("numeric(14,2)").IsRequired();
            linea.Property(l => l.CuotaRecargo).HasColumnName("cuota_recargo").HasColumnType("numeric(14,2)").IsRequired();
            linea.Property(l => l.CantidadEntregada).HasColumnName("cantidad_entregada").HasColumnType("numeric(14,3)").HasDefaultValue(0m).IsRequired();
            linea.Property(l => l.PorcentajeComision).HasColumnName("porcentaje_comision").HasColumnType("numeric(5,2)");
            linea.Property(l => l.Kit).HasColumnName("kit").HasColumnType("jsonb").HasConversion(AlxorCore.Persistencia.ConversionJson.Objeto<KitDeLinea>());
            linea.Property(l => l.ReferenciaCliente).HasColumnName("referencia_cliente").HasMaxLength(InstantaneaDeLinea.LongitudMaximaReferenciaCliente);
            linea.Property(l => l.AlbaranId).HasColumnName("albaran_id");
            linea.Property(l => l.AlbaranNumero).HasColumnName("albaran_numero").HasMaxLength(CartaPorte.LongitudMaximaAlbaran);
            linea.Property(l => l.AlbaranFecha).HasColumnName("albaran_fecha");
            linea.Property(l => l.PedidoId).HasColumnName("pedido_id");
            linea.Property(l => l.PedidoNumero).HasColumnName("pedido_numero").HasMaxLength(CartaPorte.LongitudMaximaAlbaran);
            linea.Property(l => l.SuReferencia).HasColumnName("su_referencia").HasMaxLength(AlbaranVenta.LongitudMaximaReferencia);
            linea.HasIndex(l => l.AlbaranId).HasDatabaseName("ix_linea_factura_albaran").HasFilter("albaran_id IS NOT NULL");
            linea.HasIndex(l => l.PedidoId).HasDatabaseName("ix_linea_factura_pedido").HasFilter("pedido_id IS NOT NULL");
            linea.Property(l => l.EsImpuestoPlastico).HasColumnName("es_impuesto_plastico").HasDefaultValue(false).IsRequired();
            linea.Property(l => l.Plastico).HasColumnName("plastico").HasColumnType("jsonb").IsRequired().HasDefaultValueSql("'[]'::jsonb")
                .HasConversion(AlxorCore.Persistencia.ConversionJson.Lista<PlasticoDeLinea>(), AlxorCore.Persistencia.ConversionJson.ComparadorLista<PlasticoDeLinea>());
            linea.Ignore(l => l.MercanciaQueMueve);
            linea.Ignore(l => l.ImporteComision);
            linea.Ignore(l => l.CosteTotal);
            linea.Ignore(l => l.Margen);
            linea.Ignore(l => l.CantidadQueMueveStock);
            linea.Ignore(l => l.EsVentaDeMercancia);
        });

        builder.OwnsMany(f => f.Vencimientos, venc =>
        {
            venc.ToTable("vencimiento_factura");
            venc.WithOwner().HasForeignKey("factura_id");
            venc.HasKey(v => v.Id);
            venc.Property(v => v.Id).HasColumnName("id");
            venc.Property(v => v.EmpresaId).HasColumnName("empresa_id").IsRequired();
            venc.Property(v => v.Numero).HasColumnName("numero").IsRequired();
            venc.Property(v => v.Fecha).HasColumnName("fecha").IsRequired();
            venc.Property(v => v.Importe).HasColumnName("importe").HasColumnType("numeric(14,2)").IsRequired();
            venc.HasIndex("factura_id").HasDatabaseName("ix_vencimiento_factura_factura");
        });
    }
}

internal sealed class ConfiguracionFacturaRecurrente : IEntityTypeConfiguration<FacturaRecurrente>
{
    public void Configure(EntityTypeBuilder<FacturaRecurrente> builder)
    {
        builder.ToTable("factura_recurrente");
        builder.HasKey(r => r.Id);
        builder.Property(r => r.Id).HasColumnName("id");
        builder.Property(r => r.EmpresaId).HasColumnName("empresa_id").IsRequired();

        builder.Property(r => r.Nombre).HasColumnName("nombre").HasMaxLength(200).IsRequired();
        builder.Property(r => r.ClienteId).HasColumnName("cliente_id").IsRequired();
        builder.Property(r => r.Periodicidad).HasColumnName("periodicidad").HasMaxLength(20).HasConversion<string>().IsRequired();
        builder.Property(r => r.ProximaEmision).HasColumnName("proxima_emision").IsRequired();
        builder.Property(r => r.FechaFin).HasColumnName("fecha_fin");
        builder.Property(r => r.PorcentajeIrpf).HasColumnName("porcentaje_irpf").HasColumnType("numeric(5,2)").IsRequired();
        builder.Property(r => r.Activa).HasColumnName("activa").IsRequired();
        builder.Property(r => r.FacturasGeneradas).HasColumnName("facturas_generadas").IsRequired();
        builder.Property(r => r.UltimaEmision).HasColumnName("ultima_emision");
        builder.Property(r => r.CreadoEn).HasColumnName("creado_en").IsRequired();

        builder.HasIndex(r => new { r.EmpresaId, r.Activa, r.ProximaEmision }).HasDatabaseName("ix_recurrente_vencidas");

        builder.Ignore(r => r.EventosDominio);

        builder.OwnsMany(r => r.Lineas, linea =>
        {
            linea.ToTable("linea_recurrente");
            linea.WithOwner().HasForeignKey("factura_recurrente_id");
            linea.HasKey(l => l.Id);
            linea.Property(l => l.Id).HasColumnName("id").ValueGeneratedNever();
            linea.Property(l => l.EmpresaId).HasColumnName("empresa_id").IsRequired();
            linea.Property(l => l.Orden).HasColumnName("orden").IsRequired();
            linea.Property(l => l.ProductoId).HasColumnName("producto_id");
            linea.Property(l => l.Descripcion).HasColumnName("descripcion").HasMaxLength(300).IsRequired();
            linea.Property(l => l.Cantidad).HasColumnName("cantidad").HasColumnType("numeric(14,3)").IsRequired();
            linea.Property(l => l.PrecioUnitario).HasColumnName("precio_unitario").HasColumnType("numeric(18,6)").IsRequired();
            linea.Property(l => l.PorcentajeDescuento).HasColumnName("descuento").HasColumnType("numeric(5,2)").IsRequired();
            linea.Property(l => l.CodigoIva).HasColumnName("codigo_iva").HasMaxLength(AlxorCore.Nucleo.Comun.Impuesto.LongitudMaximaCodigo).IsRequired();
            linea.Property(l => l.PorcentajeIva).HasColumnName("porcentaje_iva").HasColumnType("numeric(5,2)").IsRequired();
            linea.Property(l => l.SegunTarifa).HasColumnName("segun_tarifa").HasDefaultValue(false).IsRequired();
            linea.Property(l => l.Base).HasColumnName("base").HasColumnType("numeric(14,2)").IsRequired();
            linea.Property(l => l.CuotaIva).HasColumnName("cuota_iva").HasColumnType("numeric(14,2)").IsRequired();
        });
    }
}

internal sealed class RepositorioFacturasRecurrentes : IRepositorioFacturasRecurrentes, IConsultaFacturasRecurrentes
{
    private readonly FacturacionDbContext _contexto;
    private readonly IConsultaClientes _clientes;

    public RepositorioFacturasRecurrentes(FacturacionDbContext contexto, IConsultaClientes clientes)
    {
        _contexto = contexto;
        _clientes = clientes;
    }

    public void Agregar(FacturaRecurrente recurrente) => _contexto.FacturasRecurrentes.Add(recurrente);

    public Task<FacturaRecurrente?> ObtenerPorIdAsync(Guid id, CancellationToken ct = default) =>
        _contexto.FacturasRecurrentes.SingleOrDefaultAsync(r => r.Id == id, ct);

    public async Task<IReadOnlyList<FacturaRecurrente>> ListarVencidasAsync(DateOnly hoy, CancellationToken ct = default)
    {
        return await _contexto.FacturasRecurrentes
            .Where(r => r.Activa && r.ProximaEmision <= hoy && (r.FechaFin == null || r.ProximaEmision <= r.FechaFin))
            .OrderBy(r => r.ProximaEmision)
            .ToListAsync(ct).ConfigureAwait(false);
    }

    // Recorre TODAS las empresas: ignora el filtro multiempresa a propósito (solo lo usa el proceso
    // automático en segundo plano, que luego opera empresa por empresa con su contexto fijado).
    public async Task<IReadOnlyList<Guid>> EmpresasConVencidasAsync(DateOnly hoy, CancellationToken ct = default)
    {
        using var lectura = LecturaGlobal.Abrir();
        return await _contexto.FacturasRecurrentes
            .IgnoreQueryFilters()
            .Where(r => r.Activa && r.ProximaEmision <= hoy && (r.FechaFin == null || r.ProximaEmision <= r.FechaFin))
            .Select(r => r.EmpresaId)
            .Distinct()
            .ToListAsync(ct).ConfigureAwait(false);
    }

    public async Task<FacturaRecurrenteDto?> ObtenerAsync(Guid id, CancellationToken ct = default)
    {
        var recurrente = await _contexto.FacturasRecurrentes.SingleOrDefaultAsync(r => r.Id == id, ct).ConfigureAwait(false);
        return recurrente is null ? null : FacturaRecurrenteDto.Desde(recurrente);
    }

    public async Task<IReadOnlyList<FacturaRecurrenteResumen>> ListarAsync(Guid empresaId, CancellationToken ct = default)
    {
        var recurrentes = await _contexto.FacturasRecurrentes
            .Where(r => r.EmpresaId == empresaId)
            .OrderByDescending(r => r.Activa).ThenBy(r => r.ProximaEmision)
            .ToListAsync(ct).ConfigureAwait(false);

        var nombresCliente = new Dictionary<Guid, string>();
        var resumenes = new List<FacturaRecurrenteResumen>(recurrentes.Count);
        foreach (var r in recurrentes)
        {
            if (!nombresCliente.TryGetValue(r.ClienteId, out var nombre))
            {
                var cliente = await _clientes.ObtenerAsync(r.ClienteId, ct).ConfigureAwait(false);
                nombre = cliente?.Nombre ?? "—";
                nombresCliente[r.ClienteId] = nombre;
            }

            var dto = FacturaRecurrenteDto.Desde(r);
            resumenes.Add(new FacturaRecurrenteResumen(r.Id, r.Nombre, nombre, r.Periodicidad.ToString(), r.ProximaEmision, r.Activa, dto.Total, r.Lineas.Any(l => l.SegunTarifa)));
        }

        return resumenes;
    }
}

internal sealed class RepositorioFacturas : IRepositorioFacturas, IConsultaFacturas, IConsultaSugerenciasVenta
{
    private readonly FacturacionDbContext _contexto;

    public RepositorioFacturas(FacturacionDbContext contexto) => _contexto = contexto;

    public Task<Factura?> ObtenerPorIdAsync(Guid id, CancellationToken ct = default) =>
        _contexto.Facturas.SingleOrDefaultAsync(f => f.Id == id, ct);

    public void Agregar(Factura factura) => _contexto.Facturas.Add(factura);

    public Task<DateOnly?> UltimaFechaAsync(Guid empresaId, string serie, int ejercicio, CancellationToken ct = default) =>
        _contexto.Facturas.Where(f => f.EmpresaId == empresaId && f.Prefijo == serie && f.Ejercicio == ejercicio).MaxAsync(f => (DateOnly?)f.FechaEmision, ct);

    public async Task<string?> UltimaHuellaAsync(Guid empresaId, CancellationToken ct = default)
    {
        // Cadena sin bifurcaciones: dos emisiones o anulaciones simultáneas de la misma empresa leerían el
        // mismo «último registro» y encadenarían las dos con él. Se toma un bloqueo de transacción por
        // empresa que dura hasta que se guarda el nuevo registro (GuardarCambiosAsync confirma la
        // transacción); la otra petición espera y lee ya el registro nuevo.
        await _contexto.AbrirTransaccionAsync(ct).ConfigureAwait(false);
        var clave = "verifactu:" + empresaId.ToString("N");
        await _contexto.Database
            .ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({clave}, 0))", ct)
            .ConfigureAwait(false);

        // El último registro es el extremo de la cadena: el alta o la anulación cuya huella no es la
        // «anterior» de ningún otro registro. No depende de los relojes (varias instancias de la API pueden
        // ir desfasadas). Solo si hubiera varios extremos (anulaciones previas a guardar su registro
        // anterior, o una bifurcación antigua) decide el instante de generación.
        var facturas = _contexto.Facturas.Where(f => f.EmpresaId == empresaId);
        var altas = facturas
            .Where(f => f.Huella != null
                && !facturas.Any(g => g.HuellaAnterior == f.Huella)
                && !facturas.Any(g => g.HuellaAnteriorAnulacion == f.Huella))
            .Select(f => new { Fecha = f.FechaHoraGenRegistro, Huella = f.Huella });
        var anulaciones = facturas
            .Where(f => f.HuellaAnulacion != null
                && !facturas.Any(g => g.HuellaAnterior == f.HuellaAnulacion)
                && !facturas.Any(g => g.HuellaAnteriorAnulacion == f.HuellaAnulacion))
            .Select(f => new { Fecha = f.FechaHoraAnulacion, Huella = f.HuellaAnulacion });

        var extremos = await altas.Concat(anulaciones).ToListAsync(ct).ConfigureAwait(false);
        return extremos
            .OrderByDescending(x => x.Fecha)
            .Select(x => x.Huella)
            .FirstOrDefault();
    }

    public async Task<FacturaDto?> ObtenerAsync(Guid facturaId, CancellationToken ct = default)
    {
        var factura = await _contexto.Facturas.SingleOrDefaultAsync(f => f.Id == facturaId, ct).ConfigureAwait(false);
        if (factura is null)
        {
            return null;
        }

        var dto = FacturaDto.Desde(factura);
        if (factura.RectificaFacturaId is not { } rectificadaId)
        {
            return dto;
        }

        // La rectificativa identifica en el impreso la factura que rectifica (número y fecha).
        var rectificada = await _contexto.Facturas.AsNoTracking()
            .Where(f => f.Id == rectificadaId)
            .Select(f => new { f.NumeroCompleto, f.FechaEmision })
            .SingleOrDefaultAsync(ct).ConfigureAwait(false);
        return rectificada is null ? dto : dto with { RectificaNumero = rectificada.NumeroCompleto, RectificaFecha = rectificada.FechaEmision };
    }

    private static FacturaResumen Resumen(Factura f)
    {
        var igic = f.Lineas.Where(l => AlxorCore.Nucleo.Comun.Impuesto.EsIgic(l.CodigoIva)).ToList();
        return new FacturaResumen(
            f.Id, f.NumeroCompleto, f.FechaEmision, f.FechaVencimiento, f.ClienteNombre, f.ClienteNif, f.BaseImponible, f.CuotaIva, f.RetencionIrpf, f.Total,
            f.Estado.ToString(), f.TipoFactura.ToString(), f.ClienteId, f.ActividadNegocioId, f.ComercialId, f.ImporteComision, f.ComisionCongelada,
            igic.Sum(l => l.Base), igic.Sum(l => l.CuotaIva), igic.Count > 0 && igic.Count == f.Lineas.Count)
        {
            FechaOperacion = f.FechaOperacion,
            FechaDevengo = f.FechaDevengo,
            Referencia = f.Referencia,
            Pedidos = f.Lineas.Select(l => l.PedidoNumero).OfType<string>().Distinct(StringComparer.Ordinal).ToList(),
            Albaranes = f.Lineas.Select(l => l.AlbaranNumero).OfType<string>().Distinct(StringComparer.Ordinal).ToList(),
        };
    }

    public async Task<IReadOnlyList<FacturaResumen>> ListarAsync(Guid empresaId, CancellationToken ct = default)
    {
        var facturas = await _contexto.Facturas
            .Where(f => f.EmpresaId == empresaId)
            .OrderByDescending(f => f.FechaEmision).ThenByDescending(f => f.Numero)
            .ToListAsync(ct).ConfigureAwait(false);

        return facturas
            .Select(Resumen)
            .ToList();
    }

    public async Task<PaginaResultado<FacturaResumen>> BuscarAsync(Guid empresaId, FiltroFacturas filtro, Paginacion paginacion, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(filtro);
        ArgumentNullException.ThrowIfNull(paginacion);

        var consulta = _contexto.Facturas.Where(f => f.EmpresaId == empresaId);

        if (!string.IsNullOrWhiteSpace(filtro.Texto))
        {
            var patron = $"%{filtro.Texto.Trim()}%";
            consulta = consulta.Where(f =>
                EF.Functions.ILike(f.NumeroCompleto, patron) ||
                EF.Functions.ILike(f.ClienteNombre, patron) ||
                (f.ClienteNif != null && EF.Functions.ILike(f.ClienteNif, patron)) ||
                (f.Referencia != null && EF.Functions.ILike(f.Referencia, patron)) ||
                f.Lineas.Any(l => (l.AlbaranNumero != null && EF.Functions.ILike(l.AlbaranNumero, patron)) || (l.PedidoNumero != null && EF.Functions.ILike(l.PedidoNumero, patron))
                    || (l.SuReferencia != null && EF.Functions.ILike(l.SuReferencia, patron))));
        }

        if (!string.IsNullOrWhiteSpace(filtro.Estado) && Enum.TryParse<EstadoFactura>(filtro.Estado, ignoreCase: true, out var estado))
        {
            consulta = consulta.Where(f => f.Estado == estado);
        }

        if (filtro.Desde is DateOnly desde)
        {
            consulta = consulta.Where(f => f.FechaEmision >= desde);
        }

        if (filtro.Hasta is DateOnly hasta)
        {
            consulta = consulta.Where(f => f.FechaEmision <= hasta);
        }

        if (filtro.ImporteMin is decimal min)
        {
            consulta = consulta.Where(f => f.Total >= min);
        }

        if (filtro.ImporteMax is decimal max)
        {
            consulta = consulta.Where(f => f.Total <= max);
        }

        if (filtro.ClienteId is Guid clienteId)
        {
            consulta = consulta.Where(f => f.ClienteId == clienteId);
        }

        var total = await consulta.CountAsync(ct).ConfigureAwait(false);
        var facturas = await consulta
            .OrderByDescending(f => f.FechaEmision).ThenByDescending(f => f.Numero)
            .Skip(paginacion.Saltar).Take(paginacion.TamanoPagina)
            .ToListAsync(ct).ConfigureAwait(false);

        var elementos = facturas
            .Select(Resumen)
            .ToList();
        return PaginaResultado<FacturaResumen>.Crear(elementos, total, paginacion);
    }

    public async Task<IReadOnlyList<LineaMargenDto>> ListarLineasMargenAsync(Guid empresaId, DateOnly desde, DateOnly hasta, CancellationToken ct = default)
    {
        var facturas = await _contexto.Facturas
            .Where(f => f.EmpresaId == empresaId && f.Estado == EstadoFactura.Emitida && f.FechaEmision >= desde && f.FechaEmision <= hasta)
            .ToListAsync(ct).ConfigureAwait(false);

        return facturas
            .SelectMany(f => f.Lineas.Select(l => new LineaMargenDto(l.ProductoId, l.Descripcion, l.Cantidad, l.Base, l.CosteTotal, f.ClienteId, f.ClienteNombre, f.ComercialId, f.ComercialNombre ?? "")))
            .ToList();
    }

    public async Task<IReadOnlyList<SugerenciaVentaDto>> ArticulosFrecuentesDeClienteAsync(Guid empresaId, Guid clienteId, int limite, CancellationToken ct = default)
    {
        var facturas = await _contexto.Facturas.AsNoTracking()
            .Where(f => f.EmpresaId == empresaId && f.ClienteId == clienteId && f.Estado == EstadoFactura.Emitida)
            .ToListAsync(ct).ConfigureAwait(false);

        var filas = facturas.SelectMany(f => f.Lineas
            .Where(l => l.Cantidad > 0m && !string.IsNullOrWhiteSpace(l.Descripcion))
            .Select(l => new { l.ProductoId, Descripcion = l.Descripcion.Trim(), Precio = AlxorCore.Nucleo.Comun.Redondeo.Dos(l.Base / l.Cantidad), f.FechaEmision }));

        return filas
            .GroupBy(x => x.ProductoId?.ToString() ?? ("txt:" + x.Descripcion.ToLowerInvariant()))
            .Select(g =>
            {
                var ultima = g.OrderByDescending(x => x.FechaEmision).First();
                return new SugerenciaVentaDto(ultima.ProductoId, ultima.Descripcion, g.Count(), ultima.Precio, ultima.FechaEmision);
            })
            .OrderByDescending(s => s.Veces).ThenByDescending(s => s.UltimaFecha)
            .Take(limite).ToList();
    }

    public async Task<IReadOnlyList<TotalCentroFactura>> TotalesPorCentroAsync(Guid empresaId, DateOnly? desde, DateOnly? hasta, CancellationToken ct = default)
    {
        // Una factura va entera a su centro o, si está repartida por artículos, cada parte al suyo.
        var emitida = nameof(EstadoFactura.Emitida);
        return await _contexto.Database.SqlQuery<TotalCentroFactura>($"""
            WITH f AS (
                SELECT centro_coste_id, base_imponible, reparto_centros FROM facturacion.factura
                WHERE empresa_id = {empresaId} AND estado = {emitida}
                  AND ({desde}::date IS NULL OR fecha_emision >= {desde}) AND ({hasta}::date IS NULL OR fecha_emision <= {hasta})
            )
            SELECT x.centro AS "CentroCosteId", SUM(x.importe) AS "Base" FROM (
                SELECT centro_coste_id AS centro, base_imponible AS importe FROM f WHERE reparto_centros = '[]'::jsonb
                UNION ALL
                SELECT (p ->> 'centroCosteId')::uuid, (p ->> 'base')::numeric FROM f CROSS JOIN LATERAL jsonb_array_elements(f.reparto_centros) p
            ) x GROUP BY x.centro
            """).ToListAsync(ct).ConfigureAwait(false);
    }

    public async Task<IReadOnlyDictionary<Guid, IReadOnlyList<VencimientoFacturaDto>>> VencimientosPorFacturaAsync(Guid empresaId, IReadOnlyCollection<Guid> facturaIds, CancellationToken ct = default)
    {
        if (facturaIds.Count == 0)
        {
            return new Dictionary<Guid, IReadOnlyList<VencimientoFacturaDto>>();
        }

        var ids = facturaIds as IReadOnlyList<Guid> ?? facturaIds.ToList();
        var filas = await _contexto.Facturas
            .Where(f => f.EmpresaId == empresaId && ids.Contains(f.Id))
            .Select(f => new
            {
                f.Id,
                Vencs = f.Vencimientos.OrderBy(v => v.Numero).Select(v => new VencimientoFacturaDto(v.Numero, v.Fecha, v.Importe)).ToList(),
            })
            .ToListAsync(ct).ConfigureAwait(false);

        return filas.ToDictionary(x => x.Id, x => (IReadOnlyList<VencimientoFacturaDto>)x.Vencs);
    }
}

internal sealed class ConfiguracionPresupuesto : IEntityTypeConfiguration<Presupuesto>
{
    public void Configure(EntityTypeBuilder<Presupuesto> builder)
    {
        builder.ToTable("presupuesto");
        builder.HasKey(p => p.Id);
        builder.Property(p => p.Id).HasColumnName("id");
        builder.Property(p => p.EmpresaId).HasColumnName("empresa_id").IsRequired();
        builder.Property(p => p.NumeroCompleto).HasColumnName("numero_completo").HasMaxLength(30).IsRequired();
        builder.Property(p => p.ClienteId).HasColumnName("cliente_id").IsRequired();
        builder.Property(p => p.ClienteNombre).HasColumnName("cliente_nombre").HasMaxLength(200).IsRequired();
        builder.Property(p => p.Fecha).HasColumnName("fecha").IsRequired();
        builder.Property(p => p.Validez).HasColumnName("validez").IsRequired();
        builder.Property(p => p.Estado).HasColumnName("estado").HasMaxLength(20).HasConversion<string>().IsRequired();
        builder.Property(p => p.BaseImponible).HasColumnName("base_imponible").HasColumnType("numeric(14,2)").IsRequired();
        builder.Property(p => p.CuotaIva).HasColumnName("cuota_iva").HasColumnType("numeric(14,2)").IsRequired();
        builder.Property(p => p.Total).HasColumnName("total").HasColumnType("numeric(14,2)").IsRequired();
        builder.Property(p => p.FacturaId).HasColumnName("factura_id");
        builder.Property(p => p.PedidoVentaId).HasColumnName("pedido_venta_id");
        builder.Property(p => p.CreadoEn).HasColumnName("creado_en").IsRequired();

        builder.OwnsMany(p => p.Lineas, linea =>
        {
            linea.ToTable("linea_presupuesto");
            linea.WithOwner().HasForeignKey("presupuesto_id");
            linea.HasKey(l => l.Id);
            linea.Property(l => l.Id).HasColumnName("id").ValueGeneratedNever();
            linea.Property(l => l.EmpresaId).HasColumnName("empresa_id").IsRequired();
            linea.Property(l => l.Orden).HasColumnName("orden").IsRequired();
            linea.Property(l => l.ProductoId).HasColumnName("producto_id");
            linea.Property(l => l.Descripcion).HasColumnName("descripcion").HasMaxLength(300).IsRequired();
            linea.Property(l => l.Cantidad).HasColumnName("cantidad").HasColumnType("numeric(14,3)").IsRequired();
            linea.Property(l => l.PrecioUnitario).HasColumnName("precio_unitario").HasColumnType("numeric(18,6)").IsRequired();
            linea.Property(l => l.PorcentajeDescuento).HasColumnName("descuento").HasColumnType("numeric(5,2)").IsRequired();
            linea.Property(l => l.CodigoIva).HasColumnName("codigo_iva").HasMaxLength(AlxorCore.Nucleo.Comun.Impuesto.LongitudMaximaCodigo).IsRequired();
            linea.Property(l => l.PorcentajeIva).HasColumnName("porcentaje_iva").HasColumnType("numeric(5,2)").IsRequired();
            linea.Property(l => l.Base).HasColumnName("base").HasColumnType("numeric(14,2)").IsRequired();
            linea.Property(l => l.CuotaIva).HasColumnName("cuota_iva").HasColumnType("numeric(14,2)").IsRequired();
            linea.Property(l => l.CantidadServida).HasColumnName("cantidad_servida").HasColumnType("numeric(14,3)").HasDefaultValue(0m).IsRequired();
            linea.Property(l => l.Kit).HasColumnName("kit").HasColumnType("jsonb").HasConversion(AlxorCore.Persistencia.ConversionJson.Objeto<KitDeLinea>());
            linea.Property(l => l.ReferenciaCliente).HasColumnName("referencia_cliente").HasMaxLength(InstantaneaDeLinea.LongitudMaximaReferenciaCliente);
        });

        builder.HasIndex(p => new { p.EmpresaId, p.Fecha }).HasDatabaseName("ix_presupuesto_empresa_fecha");
        builder.Ignore(p => p.EventosDominio);
    }
}

internal sealed class RepositorioPresupuestos : IRepositorioPresupuestos, IConsultaPresupuestos
{
    private readonly FacturacionDbContext _contexto;

    public RepositorioPresupuestos(FacturacionDbContext contexto) => _contexto = contexto;

    public Task<Presupuesto?> ObtenerPorIdAsync(Guid id, CancellationToken ct = default) =>
        _contexto.Presupuestos.SingleOrDefaultAsync(p => p.Id == id, ct);

    public async Task<IReadOnlyList<Presupuesto>> ListarPorFacturaAsync(Guid facturaId, CancellationToken ct = default) =>
        await _contexto.Presupuestos.Where(p => p.FacturaId == facturaId).ToListAsync(ct).ConfigureAwait(false);

    public async Task<IReadOnlyList<Presupuesto>> ListarPorPedidoAsync(Guid pedidoId, CancellationToken ct = default) =>
        await _contexto.Presupuestos.Where(p => p.PedidoVentaId == pedidoId).ToListAsync(ct).ConfigureAwait(false);

    public async Task<IReadOnlyList<Presupuesto>> ListarPorIdsAsync(Guid empresaId, IReadOnlyCollection<Guid> ids, CancellationToken ct = default) =>
        ids.Count == 0 ? [] : await _contexto.Presupuestos.Where(p => p.EmpresaId == empresaId && ids.Contains(p.Id)).ToListAsync(ct).ConfigureAwait(false);

    public async Task<IReadOnlyList<Presupuesto>> ListarPorEntregarAsync(Guid empresaId, Guid clienteId, CancellationToken ct = default) =>
        (await _contexto.Presupuestos.AsNoTracking().Where(p => p.EmpresaId == empresaId && p.ClienteId == clienteId
                && (p.Estado == EstadoPresupuesto.Borrador || (p.Estado == EstadoPresupuesto.Aceptado && p.FacturaId == null && p.PedidoVentaId == null)))
            .OrderBy(p => p.Fecha).ThenBy(p => p.NumeroCompleto).ToListAsync(ct).ConfigureAwait(false)).Where(p => p.AdmiteEntregas).ToList();

    public void Agregar(Presupuesto presupuesto) => _contexto.Presupuestos.Add(presupuesto);

    public async Task<long> SiguienteNumeroAsync(Guid empresaId, int ejercicio, CancellationToken ct = default)
    {
        var count = await _contexto.Presupuestos
            .Where(p => p.EmpresaId == empresaId && p.Fecha.Year == ejercicio)
            .CountAsync(ct).ConfigureAwait(false);
        return count + 1;
    }

    public async Task<PresupuestoDto?> ObtenerAsync(Guid id, CancellationToken ct = default)
    {
        var p = await _contexto.Presupuestos.SingleOrDefaultAsync(x => x.Id == id, ct).ConfigureAwait(false);
        return p is null ? null : PresupuestoDto.Desde(p);
    }

    public async Task<IReadOnlyList<PresupuestoResumen>> ListarAsync(Guid empresaId, CancellationToken ct = default)
    {
        var presupuestos = await _contexto.Presupuestos
            .Where(p => p.EmpresaId == empresaId)
            .OrderByDescending(p => p.Fecha).ThenByDescending(p => p.NumeroCompleto)
            .ToListAsync(ct).ConfigureAwait(false);
        return presupuestos
            .Select(p => new PresupuestoResumen(p.Id, p.NumeroCompleto, p.Fecha, p.Validez, p.ClienteNombre, p.Total, p.Estado.ToString(), p.FacturaId, p.PedidoVentaId, p.ClienteId)
            {
                ConEntregas = p.ConEntregas,
                EntregadoDelTodo = p.ConEntregas && p.Lineas.All(l => l.PendienteServir <= 0m),
            })
            .ToList();
    }
}

internal sealed class ConfiguracionCargoAbonoDefecto : IEntityTypeConfiguration<CargoAbonoDefecto>
{
    public void Configure(EntityTypeBuilder<CargoAbonoDefecto> builder)
    {
        builder.ToTable("cargo_abono_defecto");
        builder.HasKey(c => c.Id);
        builder.Property(c => c.Id).HasColumnName("id");
        builder.Property(c => c.EmpresaId).HasColumnName("empresa_id").IsRequired();
        builder.Property(c => c.Concepto).HasColumnName("concepto").HasMaxLength(CargoAbonoDefecto.LongitudConcepto).IsRequired();
        builder.Property(c => c.Valor).HasColumnName("valor").HasColumnType("numeric(14,4)").IsRequired();
        builder.Property(c => c.CodigoIva).HasColumnName("codigo_iva").HasMaxLength(AlxorCore.Nucleo.Comun.Impuesto.LongitudMaximaCodigo).IsRequired();
        builder.Property(c => c.Porcentaje).HasColumnName("porcentaje").IsRequired();
        builder.Property(c => c.EsAbono).HasColumnName("es_abono").IsRequired();
        builder.Property(c => c.Activo).HasColumnName("activo").IsRequired();
        builder.Property(c => c.Orden).HasColumnName("orden").IsRequired();
        builder.Property(c => c.Ambito).HasColumnName("ambito").HasMaxLength(20).HasConversion<string>().IsRequired();
        builder.Property(c => c.TipoClienteDestino).HasColumnName("tipo_cliente_destino").HasMaxLength(CargoAbonoDefecto.LongitudTipoCliente);
        builder.Property(c => c.ClienteDestinoId).HasColumnName("cliente_destino_id");
        builder.Property(c => c.CreadoEn).HasColumnName("creado_en").IsRequired();
        builder.Property(c => c.ActualizadoEn).HasColumnName("actualizado_en").IsRequired();
        builder.HasIndex(c => new { c.EmpresaId, c.Activo, c.Orden }).HasDatabaseName("ix_cargo_abono_defecto_empresa");
        builder.Ignore(c => c.EventosDominio);
    }
}

internal sealed class RepositorioCargosDefecto : IRepositorioCargosDefecto
{
    private readonly FacturacionDbContext _contexto;

    public RepositorioCargosDefecto(FacturacionDbContext contexto) => _contexto = contexto;

    public void Agregar(CargoAbonoDefecto cargo) => _contexto.CargosAbonoDefecto.Add(cargo);

    public void Eliminar(CargoAbonoDefecto cargo) => _contexto.CargosAbonoDefecto.Remove(cargo);

    public Task<CargoAbonoDefecto?> ObtenerAsync(Guid empresaId, Guid id, CancellationToken ct = default) =>
        _contexto.CargosAbonoDefecto.SingleOrDefaultAsync(c => c.Id == id, ct);

    public async Task<IReadOnlyList<CargoAbonoDefecto>> ListarAsync(Guid empresaId, CancellationToken ct = default) =>
        await _contexto.CargosAbonoDefecto.AsNoTracking().OrderBy(c => c.Orden).ThenBy(c => c.Concepto).ToListAsync(ct).ConfigureAwait(false);

    public async Task<IReadOnlyList<CargoAbonoDefecto>> ListarActivosAsync(Guid empresaId, CancellationToken ct = default) =>
        await _contexto.CargosAbonoDefecto.AsNoTracking().Where(c => c.Activo).OrderBy(c => c.Orden).ToListAsync(ct).ConfigureAwait(false);
}

internal sealed class ConfiguracionSolicitudFactura : IEntityTypeConfiguration<SolicitudFacturaPendiente>
{
    public void Configure(EntityTypeBuilder<SolicitudFacturaPendiente> builder)
    {
        builder.ToTable("solicitud_factura_pendiente");
        builder.HasKey(s => s.Id);
        builder.Property(s => s.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(s => s.EmpresaId).HasColumnName("empresa_id").IsRequired();
        builder.Property(s => s.ComandoJson).HasColumnName("comando_json").HasColumnType("text").IsRequired();
        builder.Property(s => s.ClienteNombre).HasColumnName("cliente_nombre").HasMaxLength(SolicitudFacturaPendiente.LongitudMaximaCliente).IsRequired();
        builder.Property(s => s.Importe).HasColumnName("importe").HasColumnType("numeric(14,2)").IsRequired();
        builder.Property(s => s.SolicitanteUsuarioId).HasColumnName("solicitante_usuario_id").IsRequired();
        builder.Property(s => s.Estado).HasColumnName("estado").HasMaxLength(20).HasConversion<string>().IsRequired();
        builder.Property(s => s.FacturaId).HasColumnName("factura_id");
        builder.Property(s => s.CreadoEn).HasColumnName("creado_en").IsRequired();
        builder.HasIndex(s => new { s.EmpresaId, s.Estado }).HasDatabaseName("ix_solicitud_factura_empresa_estado");
        builder.Ignore(s => s.EventosDominio);
    }
}

internal sealed class RepositorioSolicitudFactura : IRepositorioSolicitudFactura
{
    private readonly FacturacionDbContext _contexto;

    public RepositorioSolicitudFactura(FacturacionDbContext contexto) => _contexto = contexto;

    public void Agregar(SolicitudFacturaPendiente solicitud) => _contexto.SolicitudesFactura.Add(solicitud);

    public Task<SolicitudFacturaPendiente?> ObtenerAsync(Guid id, CancellationToken ct = default) =>
        _contexto.SolicitudesFactura.SingleOrDefaultAsync(s => s.Id == id, ct);

    public async Task<IReadOnlyList<SolicitudFacturaPendiente>> ListarPendientesAsync(Guid empresaId, CancellationToken ct = default) =>
        await _contexto.SolicitudesFactura.AsNoTracking()
            .Where(s => s.Estado == Dominio.EstadoSolicitudFactura.Pendiente)
            .OrderByDescending(s => s.CreadoEn).ToListAsync(ct).ConfigureAwait(false);
}

/// <summary>Factoría en tiempo de diseño para migraciones.</summary>
public sealed class FacturacionDbContextFactory : IDesignTimeDbContextFactory<FacturacionDbContext>
{
    public FacturacionDbContext CreateDbContext(string[] args)
    {
        var conexion = Environment.GetEnvironmentVariable("ALXOR_MIGRACIONES_CONEXION")
            ?? "Host=localhost;Port=5432;Database=alxor;Username=postgres;Password=postgres";
        var opciones = new DbContextOptionsBuilder<FacturacionDbContext>().UseNpgsql(conexion).Options;
        return new FacturacionDbContext(opciones, new PublicadorInactivo(), new ContextoVacio());
    }

    private sealed class PublicadorInactivo : IPublicadorEventos
    {
        public Task PublicarAsync(IReadOnlyCollection<IEventoDominio> eventos, CancellationToken ct = default) => Task.CompletedTask;
    }

    private sealed class ContextoVacio : IContextoEmpresa
    {
        public Guid? EmpresaId => null;
    }
}
