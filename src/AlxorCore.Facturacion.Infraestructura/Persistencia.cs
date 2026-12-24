using AlxorCore.Organizacion.Dominio;
using System.Globalization;
using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Consultas;
using AlxorCore.Nucleo.Dominio;
using AlxorCore.Nucleo.Multiempresa;
using AlxorCore.Nucleo.Tiempo;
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

    public DbSet<DevolucionVenta> DevolucionesVenta => Set<DevolucionVenta>();

    public DbSet<MotivoIncidencia> MotivosIncidencia => Set<MotivoIncidencia>();

    public DbSet<ReclamacionVenta> ReclamacionesVenta => Set<ReclamacionVenta>();

    public DbSet<AdjuntoReclamacion> AdjuntosReclamacion => Set<AdjuntoReclamacion>();

    public DbSet<TicketAparcado> TicketsAparcados => Set<TicketAparcado>();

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
        builder.Property(f => f.PeriodoDesde).HasColumnName("periodo_desde");
        builder.Property(f => f.PeriodoHasta).HasColumnName("periodo_hasta");
        builder.Property(f => f.FacturaRecurrenteId).HasColumnName("factura_recurrente_id");
        builder.Property(f => f.PreciosConIvaIncluido).HasColumnName("precios_con_iva").IsRequired();
        builder.Property(f => f.Mostrador).HasColumnName("mostrador").HasColumnType("jsonb").HasConversion(AlxorCore.Persistencia.ConversionJson.Objeto<VentaMostrador>());
        builder.Property(f => f.TurnoCajaId).HasColumnName("turno_caja_id");
        builder.HasIndex(f => f.TurnoCajaId).HasDatabaseName("ix_factura_turno_caja").HasFilter("turno_caja_id IS NOT NULL");
        builder.HasIndex(f => f.FacturaRecurrenteId).HasDatabaseName("ix_factura_recurrente").HasFilter("factura_recurrente_id IS NOT NULL");
        builder.Property(f => f.PresupuestoId).HasColumnName("presupuesto_id");
        builder.HasIndex(f => f.PresupuestoId).HasDatabaseName("ix_factura_presupuesto").HasFilter("presupuesto_id IS NOT NULL");
        builder.Property(f => f.Referencia).HasColumnName("referencia").HasMaxLength(Factura.LongitudMaximaReferencia);
        builder.Property(f => f.Observaciones).HasColumnName("observaciones").HasMaxLength(Factura.LongitudMaximaObservaciones);
        builder.Property(f => f.NotasInternas).HasColumnName("notas_internas").HasMaxLength(Factura.LongitudMaximaObservaciones);
        builder.Property(f => f.EnviadaEn).HasColumnName("enviada_en");
        builder.Property(f => f.EnviadaA).HasColumnName("enviada_a").HasMaxLength(Presupuesto.LongitudMaximaDestinatarios);
        builder.OwnsOne(f => f.CuentaCobro, c =>
        {
            c.Property(x => x.CuentaId).HasColumnName("cuenta_cobro_id");
            c.Property(x => x.Iban).HasColumnName("cuenta_cobro_iban").HasMaxLength(AlxorCore.Nucleo.Comun.CuentaIban.LongitudMaxima).IsRequired();
            c.Property(x => x.Banco).HasColumnName("cuenta_cobro_banco").HasMaxLength(CuentaDeCobro.LongitudMaximaBanco);
        });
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
        builder.Property(f => f.Idioma).HasColumnName("idioma").HasMaxLength(2);
        builder.Property(f => f.Glosario).HasColumnName("glosario").HasColumnType("jsonb").HasConversion(AlxorCore.Persistencia.ConversionJson.Objeto<GlosarioDocumento>());
        builder.Property(f => f.BaseDivisa).HasColumnName("base_divisa").HasColumnType("numeric(14,2)");
        builder.Property(f => f.CuotaIvaDivisa).HasColumnName("cuota_iva_divisa").HasColumnType("numeric(14,2)");
        builder.Property(f => f.RecargoDivisa).HasColumnName("recargo_divisa").HasColumnType("numeric(14,2)");
        builder.Property(f => f.RetencionDivisa).HasColumnName("retencion_divisa").HasColumnType("numeric(14,2)");
        builder.Property(f => f.TotalSuplidos).HasColumnName("total_suplidos").HasColumnType("numeric(14,2)").HasDefaultValue(0m).IsRequired();
        builder.Property(f => f.SuplidosDivisa).HasColumnName("suplidos_divisa").HasColumnType("numeric(14,2)");
        builder.Property(f => f.TotalDivisa).HasColumnName("total_divisa").HasColumnType("numeric(14,2)");
        builder.Ignore(f => f.TotalDocumento);
        builder.EnSuMoneda();

        builder.Property(f => f.Estado).HasColumnName("estado").HasMaxLength(20).HasConversion<string>().IsRequired();
        builder.Property(f => f.TipoFactura).HasColumnName("tipo_factura").HasMaxLength(20).HasConversion<string>().IsRequired();
        builder.Property(f => f.RectificaFacturaId).HasColumnName("rectifica_factura_id");
        builder.Property(f => f.MotivoRectificacion).HasColumnName("motivo_rectificacion").HasMaxLength(Factura.LongitudMaximaMotivoRectificacion);
        builder.Property(f => f.CausaRectificacion).HasColumnName("causa_rectificacion").HasMaxLength(30).HasConversion<string>();
        builder.Property(f => f.TipoRectificativa).HasColumnName("tipo_rectificativa").HasMaxLength(2).HasConversion<string>();
        builder.Property(f => f.MetodoRectificacion).HasColumnName("metodo_rectificacion").HasMaxLength(20).HasConversion<string>();
        builder.Property(f => f.Rectificadas).HasColumnName("rectificadas").HasColumnType("jsonb").IsRequired().HasDefaultValueSql("'[]'::jsonb")
            .HasConversion(AlxorCore.Persistencia.ConversionJson.Lista<FacturaRectificada>(), AlxorCore.Persistencia.ConversionJson.ComparadorLista<FacturaRectificada>());
        builder.HasIndex(f => f.Rectificadas).HasMethod("gin").HasOperators("jsonb_path_ops").HasDatabaseName("ix_factura_rectificadas").HasFilter("metodo_rectificacion IS NOT NULL");
        builder.Property(f => f.VuelveMercancia).HasColumnName("vuelve_mercancia");
        builder.Property(f => f.DevolucionVentaId).HasColumnName("devolucion_venta_id");
        builder.Property(f => f.DevolucionVentaNumero).HasColumnName("devolucion_venta_numero").HasMaxLength(30);
        builder.HasIndex(f => f.DevolucionVentaId).HasDatabaseName("ix_factura_devolucion_venta").HasFilter("devolucion_venta_id IS NOT NULL");
        builder.Property(f => f.VuelveARepercutirId).HasColumnName("vuelve_a_repercutir_id");
        builder.Property(f => f.Impago).HasColumnName("impago").HasColumnType("jsonb").HasConversion(AlxorCore.Persistencia.ConversionJson.Objeto<SeguimientoImpago>());
        builder.Property(f => f.ComunicacionAeat).HasColumnName("comunicacion_aeat").HasColumnType("jsonb").HasConversion(AlxorCore.Persistencia.ConversionJson.Objeto<ComunicacionAeat>());
        builder.Ignore(f => f.EsDeImpago);
        builder.Ignore(f => f.SustituyeA);
        builder.Ignore(f => f.CodigoTipo);
        builder.Property(f => f.EsCanje).HasColumnName("es_canje").HasDefaultValue(false).IsRequired();
        builder.Property(f => f.Canjeados).HasColumnName("canjeados").HasColumnType("jsonb").IsRequired().HasDefaultValueSql("'[]'::jsonb")
            .HasConversion(AlxorCore.Persistencia.ConversionJson.Lista<TicketCanjeado>(), AlxorCore.Persistencia.ConversionJson.ComparadorLista<TicketCanjeado>());
        builder.Property(f => f.CanjeadaEnId).HasColumnName("canjeada_en_id");
        builder.Property(f => f.CanjeadaEnNumero).HasColumnName("canjeada_en_numero").HasMaxLength(30);
        builder.HasIndex(f => f.CanjeadaEnId).HasDatabaseName("ix_factura_canjeada_en").HasFilter("canjeada_en_id IS NOT NULL");
        builder.Ignore(f => f.Importes);
        builder.Ignore(f => f.ImportesDivisa);

        builder.Property(f => f.CreadoEn).HasColumnName("creado_en").IsRequired();

        // Campos VeriFactu/SII reservados (nullable, sin lógica en el MVP).
        builder.Property(f => f.Huella).HasColumnName("huella").HasMaxLength(128);
        builder.Property(f => f.HuellaAnterior).HasColumnName("huella_anterior").HasMaxLength(128);
        builder.Property(f => f.ImporteRegistrado).HasColumnName("importe_registrado").HasColumnType("numeric(14,2)");
        builder.Property(f => f.CuotaRegistrada).HasColumnName("cuota_registrada").HasColumnType("numeric(14,2)");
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
            linea.Property(l => l.CosteUnitario).HasColumnName("coste_unitario").HasColumnType("numeric(18,6)").IsRequired();
            linea.Property(l => l.PorcentajeDescuento).HasColumnName("descuento").HasColumnType("numeric(5,2)").IsRequired();
            linea.Property(l => l.CodigoIva).HasColumnName("codigo_iva").HasMaxLength(AlxorCore.Nucleo.Comun.Impuesto.LongitudMaximaCodigo).IsRequired();
            linea.Property(l => l.PorcentajeIva).HasColumnName("porcentaje_iva").HasColumnType("numeric(5,2)").IsRequired();
            linea.Property(l => l.PorcentajeRecargo).HasColumnName("porcentaje_recargo").HasColumnType("numeric(5,2)").IsRequired();
            linea.Property(l => l.Base).HasColumnName("base").HasColumnType("numeric(14,2)").IsRequired();
            linea.Property(l => l.CuotaIva).HasColumnName("cuota_iva").HasColumnType("numeric(14,2)").IsRequired();
            linea.Property(l => l.CuotaRecargo).HasColumnName("cuota_recargo").HasColumnType("numeric(14,2)").IsRequired();
            linea.Property(l => l.PrecioDivisa).HasColumnName("precio_divisa").HasColumnType("numeric(18,6)");
            linea.Property(l => l.BaseDivisa).HasColumnName("base_divisa").HasColumnType("numeric(14,2)");
            linea.Property(l => l.CuotaIvaDivisa).HasColumnName("cuota_iva_divisa").HasColumnType("numeric(14,2)");
            linea.Property(l => l.CuotaRecargoDivisa).HasColumnName("cuota_recargo_divisa").HasColumnType("numeric(14,2)");
            linea.Ignore(l => l.PrecioDocumento);
            linea.Ignore(l => l.BaseDocumento);
            linea.Ignore(l => l.CuotaIvaDocumento);
            linea.Ignore(l => l.CuotaRecargoDocumento);
            linea.Property(l => l.CantidadEntregada).HasColumnName("cantidad_entregada").HasColumnType("numeric(14,3)").HasDefaultValue(0m).IsRequired();
            linea.Property(l => l.PorcentajeComision).HasColumnName("porcentaje_comision").HasColumnType("numeric(5,2)");
            linea.Property(l => l.Kit).HasColumnName("kit").HasColumnType("jsonb").HasConversion(AlxorCore.Persistencia.ConversionJson.Objeto<KitDeLinea>());
            linea.Property(l => l.ReferenciaCliente).HasColumnName("referencia_cliente").HasMaxLength(InstantaneaDeLinea.LongitudMaximaReferenciaCliente);
            linea.MedidasYCargos();
            linea.DetalleDelCargo();
            linea.Property(l => l.AlbaranId).HasColumnName("albaran_id");
            linea.Property(l => l.LineaAlbaranId).HasColumnName("linea_albaran_id");
            linea.Property(l => l.AlbaranNumero).HasColumnName("albaran_numero").HasMaxLength(CartaPorte.LongitudMaximaAlbaran);
            linea.Property(l => l.AlbaranFecha).HasColumnName("albaran_fecha");
            linea.Property(l => l.PedidoId).HasColumnName("pedido_id");
            linea.Property(l => l.PedidoNumero).HasColumnName("pedido_numero").HasMaxLength(CartaPorte.LongitudMaximaAlbaran);
            linea.Property(l => l.PresupuestoId).HasColumnName("presupuesto_id");
            linea.Property(l => l.PresupuestoNumero).HasColumnName("presupuesto_numero").HasMaxLength(CartaPorte.LongitudMaximaAlbaran);
            linea.Property(l => l.LineaPresupuestoId).HasColumnName("linea_presupuesto_id");
            linea.Property(l => l.SuReferencia).HasColumnName("su_referencia").HasMaxLength(AlbaranVenta.LongitudMaximaReferencia);
            linea.Property(l => l.RectificaFacturaId).HasColumnName("rectifica_factura_id");
            linea.Property(l => l.RectificaLineaId).HasColumnName("rectifica_linea_id");
            linea.Property(l => l.CanjeaTicketId).HasColumnName("canjea_ticket_id");
            linea.Property(l => l.EntregadoAId).HasColumnName("entregado_a_id");
            linea.Property(l => l.EntregadoANombre).HasColumnName("entregado_a_nombre").HasMaxLength(200);
            linea.HasIndex(l => l.EntregadoAId).HasDatabaseName("ix_linea_factura_entregado_a").HasFilter("entregado_a_id IS NOT NULL");
            linea.HasIndex(l => l.AlbaranId).HasDatabaseName("ix_linea_factura_albaran").HasFilter("albaran_id IS NOT NULL");
            linea.HasIndex(l => l.PedidoId).HasDatabaseName("ix_linea_factura_pedido").HasFilter("pedido_id IS NOT NULL");
            linea.HasIndex(l => l.PresupuestoId).HasDatabaseName("ix_linea_factura_presupuesto").HasFilter("presupuesto_id IS NOT NULL");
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

        builder.OwnsMany(f => f.Suplidos, suplido =>
        {
            suplido.ToTable("suplido_factura");
            suplido.WithOwner().HasForeignKey("factura_id");
            suplido.HasKey(s => s.Id);
            suplido.Property(s => s.Id).HasColumnName("id").ValueGeneratedNever();
            suplido.Property(s => s.EmpresaId).HasColumnName("empresa_id").IsRequired();
            suplido.Property(s => s.Orden).HasColumnName("orden").IsRequired();
            suplido.Property(s => s.Concepto).HasColumnName("concepto").HasMaxLength(DatosCargo.LongitudConcepto).IsRequired();
            suplido.Property(s => s.Justificante).HasColumnName("justificante").HasMaxLength(Dominio.DetalleCargo.LongitudMaximaJustificante);
            suplido.Property(s => s.Importe).HasColumnName("importe").HasColumnType("numeric(14,2)").IsRequired();
            suplido.Property(s => s.ImporteDivisa).HasColumnName("importe_divisa").HasColumnType("numeric(14,2)");
            suplido.Ignore(s => s.ImporteDocumento);
            suplido.Property(s => s.CuentaContable).HasColumnName("cuenta_contable").HasMaxLength(Dominio.DetalleCargo.LongitudMaximaCuenta);
            suplido.Property(s => s.AcreedorId).HasColumnName("acreedor_id");
            suplido.Property(s => s.AcreedorNombre).HasColumnName("acreedor_nombre").HasMaxLength(AcreedorCargo.LongitudMaximaNombre);
            suplido.Property(s => s.RectificaFacturaId).HasColumnName("rectifica_factura_id");
            suplido.Property(s => s.RectificaSuplidoId).HasColumnName("rectifica_suplido_id");
            suplido.Ignore(s => s.Detalle);
            suplido.HasIndex("factura_id").HasDatabaseName("ix_suplido_factura_factura");
        });

        builder.OwnsMany(f => f.Vencimientos, venc =>
        {
            venc.ToTable("vencimiento_factura");
            venc.WithOwner().HasForeignKey("factura_id");
            venc.HasKey(v => v.Id);
            venc.Property(v => v.Id).HasColumnName("id").ValueGeneratedNever();
            venc.Property(v => v.EmpresaId).HasColumnName("empresa_id").IsRequired();
            venc.Property(v => v.Numero).HasColumnName("numero").IsRequired();
            venc.Property(v => v.Fecha).HasColumnName("fecha").IsRequired();
            venc.Property(v => v.Importe).HasColumnName("importe").HasColumnType("numeric(14,2)").IsRequired();
            venc.Property(v => v.ImporteDivisa).HasColumnName("importe_divisa").HasColumnType("numeric(14,2)");
            venc.Ignore(v => v.ImporteDocumento);
            venc.HasIndex("factura_id").HasDatabaseName("ix_vencimiento_factura_factura");
        });
    }
}

/// <summary>Las rectificativas que corrigen unas facturas: las que ocupan su lugar y las que solo llevan lo que cambia.</summary>
internal static class CorreccionesDe
{
    public static async Task<IReadOnlyList<Guid>> IdsAsync(FacturacionDbContext contexto, Guid empresaId, IReadOnlyCollection<Guid> facturaIds, CancellationToken ct)
    {
        if (facturaIds.Count == 0)
        {
            return [];
        }

        // Una columna jsonb no se compara desde LINQ. Así, además, usa su índice.
        var buscadas = facturaIds.Select(id => $"[{{\"id\":\"{id}\"}}]").ToArray();
        return await contexto.Database.SqlQuery<Guid>(
            $"SELECT DISTINCT f.id AS \"Value\" FROM unnest({buscadas}) b JOIN facturacion.factura f ON f.rectificadas @> b::jsonb WHERE f.empresa_id = {empresaId} AND f.metodo_rectificacion IS NOT NULL")
            .ToListAsync(ct).ConfigureAwait(false);
    }
}

internal sealed class RepositorioFacturas : IRepositorioFacturas, IConsultaFacturas, IConsultaSugerenciasVenta
{
    private readonly FacturacionDbContext _contexto;

    public RepositorioFacturas(FacturacionDbContext contexto) => _contexto = contexto;

    public Task<Factura?> ObtenerPorIdAsync(Guid id, CancellationToken ct = default) =>
        _contexto.Facturas.SingleOrDefaultAsync(f => f.Id == id, ct);

    public void Agregar(Factura factura) => _contexto.Facturas.Add(factura);

    public async Task<IReadOnlyList<Factura>> ListarPorIdsAsync(Guid empresaId, IReadOnlyCollection<Guid> facturaIds, CancellationToken ct = default) =>
        facturaIds is not { Count: > 0 } ? [] : await _contexto.Facturas.Where(f => f.EmpresaId == empresaId && facturaIds.Contains(f.Id)).ToListAsync(ct).ConfigureAwait(false);

    public async Task<IReadOnlyList<Factura>> ListarDiferenciasAsync(Guid empresaId, IReadOnlyCollection<Guid> facturaIds, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(facturaIds);
        var ids = await CorreccionesDe.IdsAsync(_contexto, empresaId, facturaIds, ct).ConfigureAwait(false);
        return ids.Count == 0 ? [] : await _contexto.Facturas.Where(f => ids.Contains(f.Id) && f.MetodoRectificacion == MetodoRectificacion.Diferencias)
            .OrderBy(f => f.CreadoEn).ToListAsync(ct).ConfigureAwait(false);
    }

    public Task<long> SiguienteNumeroAsync(Guid empresaId, NumeracionSerie serie, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(serie);
        return _contexto.SiguienteNumeroAsync<Factura>("factura", empresaId, serie, f => f.EmpresaId == empresaId && f.Prefijo == serie.Prefijo, f => f.Ejercicio, f => f.Numero, ct);
    }

    public Task<DateOnly?> UltimaFechaAsync(Guid empresaId, string serie, int ejercicio, CancellationToken ct = default) =>
        _contexto.Facturas.Where(f => f.EmpresaId == empresaId && f.Prefijo == serie && f.Ejercicio == ejercicio).MaxAsync(f => (DateOnly?)f.FechaEmision, ct);

    public async Task<string?> UltimaHuellaAsync(Guid empresaId, CancellationToken ct = default)
    {
        // Cadena sin bifurcaciones: dos emisiones o anulaciones simultáneas de la misma empresa leerían el
        // mismo «último registro» y encadenarían las dos con él. Se toma un bloqueo de transacción por
        // empresa que dura hasta que se guarda el nuevo registro (GuardarCambiosAsync confirma la
        // transacción); la otra petición espera y lee ya el registro nuevo.
        await _contexto.BloquearAsync(Turnos.De("verifactu", empresaId), ct).ConfigureAwait(false);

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

        var ids = await CorreccionesDe.IdsAsync(_contexto, factura.EmpresaId, [facturaId], ct).ConfigureAwait(false);
        var correcciones = ids.Count == 0 ? [] : await _contexto.Facturas.AsNoTracking().Where(f => ids.Contains(f.Id)).OrderBy(f => f.CreadoEn).ToListAsync(ct).ConfigureAwait(false);
        return FacturaDto.Desde(factura) with { Correcciones = correcciones.ConvertAll(c => CorreccionDeFactura.De(c, facturaId)) };
    }

    private static FacturaResumen Resumen(Factura f)
    {
        var igic = f.Lineas.Where(l => AlxorCore.Nucleo.Comun.Impuesto.EsIgic(l.CodigoIva)).ToList();
        return new FacturaResumen(
            f.Id, f.NumeroCompleto, f.FechaEmision, f.FechaVencimiento, f.ClienteNombre, f.ClienteNif, f.BaseImponible, f.CuotaIva, f.RetencionIrpf, f.Total,
            f.Estado.ToString(), f.TipoFactura.ToString(), f.ClienteId, f.ActividadNegocioId, f.ComercialId, f.ImporteComision, f.ComisionCongelada,
            igic.Sum(l => l.Base), igic.Sum(l => l.CuotaIva), igic.Count > 0 && igic.Count == f.Lineas.Count)
        {
            ClientePais = f.Pais,
            ConRetencion = f.RetencionIrpf != 0m || f.Rectificadas.Any(r => r.Importes.Retencion != 0m),
            Suplidos = f.TotalSuplidos,
            FechaOperacion = f.FechaOperacion,
            FechaDevengo = f.FechaDevengo,
            Referencia = f.Referencia,
            Divisa = f.Divisa,
            TotalDivisa = f.TotalDivisa,
            RectificaFacturaId = f.RectificaFacturaId,
            SustituyeA = f.SustituyeA,
            CodigoTipo = f.CodigoTipo,
            Rectificadas = f.Rectificadas,
            Canjeados = f.Canjeados,
            VuelveARepercutirId = f.VuelveARepercutirId,
            Impago = f.Impago,
            ComunicacionAeat = f.ComunicacionAeat,
            EnviadaEn = f.EnviadaEn,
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

        var canjes = CanjesDeTickets.PorTicket(
            facturas.Where(f => f is { EsCanje: true, Estado: not EstadoFactura.Anulada }).Select(f => (f.Canjeados, DeCanje(f))),
            facturas.Where(f => f.SustituyeA is not null).Select(f => (f.Id, f.SustituyeA!.Value)));
        return facturas.Where(f => !f.EsCanje)
            .Select(f => canjes.Count == 0 ? Resumen(f) : Resumen(f) with { CanjeadaPor = canjes.GetValueOrDefault(f.Id) })
            .ToList();

        static FacturaDeCanje DeCanje(Factura f) => new(f.Id, f.NumeroCompleto, f.ClienteId, f.ClienteNombre, f.ClienteNif, f.Pais);
    }

    public async Task<IReadOnlyList<FacturaResumen>> ListarCanjesAsync(Guid empresaId, CancellationToken ct = default) =>
        (await _contexto.Facturas.AsNoTracking().Where(f => f.EmpresaId == empresaId && f.EsCanje).OrderByDescending(f => f.FechaEmision).ThenByDescending(f => f.Numero).ToListAsync(ct).ConfigureAwait(false))
            .ConvertAll(Resumen);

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
                    || (l.PresupuestoNumero != null && EF.Functions.ILike(l.PresupuestoNumero, patron))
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
            .Where(f => f.EmpresaId == empresaId && f.Estado != EstadoFactura.Anulada && !f.EsCanje && f.FechaEmision >= desde && f.FechaEmision <= hasta
                && f.CausaRectificacion != CausaRectificacion.Concurso && f.CausaRectificacion != CausaRectificacion.Impago)
            .ToListAsync(ct).ConfigureAwait(false);

        // Una rectificativa que ocupa el lugar de otra cuenta por la diferencia (EfectoDeFacturas): sus líneas menos las de aquella, que puede ser de otra fecha y
        // de otro cliente, si lo equivocado era a quién se facturó.
        var ids = facturas.Select(f => f.SustituyeA).OfType<Guid>().ToList();
        var sustituidas = ids.Count == 0 ? [] : await _contexto.Facturas.Where(f => f.EmpresaId == empresaId && ids.Contains(f.Id)).ToDictionaryAsync(f => f.Id, ct).ConfigureAwait(false);
        // Los tickets que se han cambiado por una factura son de quien la tiene.
        var canjes = await CanjesDeTickets.PorTicketAsync(_contexto, empresaId, ct).ConfigureAwait(false);
        return facturas
            .SelectMany(f => Lineas(f, 1).Concat(f.SustituyeA is { } id && sustituidas.TryGetValue(id, out var antes) ? Lineas(antes, -1) : []))
            .ToList();

        IEnumerable<LineaMargenDto> Lineas(Factura f, int signo)
        {
            var (clienteId, cliente) = canjes.GetValueOrDefault(f.Id) is { } canje ? (canje.ClienteId, canje.ClienteNombre) : (f.ClienteId, f.ClienteNombre);
            return f.Lineas.Select(l =>
            {
                // Un concepto adicional no son unidades, y si es de una línea va con su artículo.
                var articulo = l.CargoDeLineaId is { } suya ? f.Lineas.FirstOrDefault(m => m.Id == suya) ?? l : l;
                var unidades = l.CalculoCargo is null && !l.EsImpuestoPlastico ? signo * l.Cantidad : 0m;
                return new LineaMargenDto(articulo.ProductoId, articulo.Descripcion, unidades, signo * l.Base, signo * l.CosteTotal, clienteId, cliente, f.ComercialId, f.ComercialNombre ?? "");
            });
        }
    }

    public async Task<IReadOnlyList<SugerenciaVentaDto>> ArticulosFrecuentesDeClienteAsync(Guid empresaId, Guid clienteId, int limite, CancellationToken ct = default)
    {
        var facturas = await _contexto.Facturas.AsNoTracking()
            .Where(f => f.EmpresaId == empresaId && (f.ClienteId == clienteId || f.Lineas.Any(l => l.EntregadoAId == clienteId)) && f.Estado == EstadoFactura.Emitida && f.CanjeadaEnId == null
                && f.CausaRectificacion != CausaRectificacion.Concurso && f.CausaRectificacion != CausaRectificacion.Impago)
            .ToListAsync(ct).ConfigureAwait(false);

        // Lo que recibe él, se le facture a él o a otro.
        var filas = facturas.SelectMany(f => f.Lineas
            .Where(l => (l.EntregadoAId ?? f.ClienteId) == clienteId && l.Cantidad > 0m && !string.IsNullOrWhiteSpace(l.Descripcion))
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
        // Una factura va entera a su centro o, si está repartida por artículos, cada parte al suyo. De lo que pone una rectificativa se quita lo de la que sustituye.
        // La que recupera el IVA de un impago no es una venta de menos.
        var (anulada, sustitucion) = (nameof(EstadoFactura.Anulada), nameof(MetodoRectificacion.Sustitucion));
        var (concurso, impago) = (nameof(CausaRectificacion.Concurso), nameof(CausaRectificacion.Impago));
        return await _contexto.Database.SqlQuery<TotalCentroFactura>($"""
            WITH f AS (
                SELECT id, rectifica_factura_id, metodo_rectificacion, centro_coste_id, base_imponible, reparto_centros FROM facturacion.factura
                WHERE empresa_id = {empresaId} AND estado <> {anulada} AND NOT es_canje AND (causa_rectificacion IS NULL OR causa_rectificacion NOT IN ({concurso}, {impago}))
                  AND ({desde}::date IS NULL OR fecha_emision >= {desde}) AND ({hasta}::date IS NULL OR fecha_emision <= {hasta})
            ), suman AS (
                SELECT centro_coste_id, base_imponible, reparto_centros, 1 AS signo FROM f
                UNION ALL
                SELECT o.centro_coste_id, o.base_imponible, o.reparto_centros, -1 FROM f JOIN facturacion.factura o ON o.id = f.rectifica_factura_id
                WHERE f.metodo_rectificacion = {sustitucion}
            )
            SELECT x.centro AS "CentroCosteId", SUM(x.importe) AS "Base" FROM (
                SELECT centro_coste_id AS centro, signo * base_imponible AS importe FROM suman WHERE reparto_centros = '[]'::jsonb
                UNION ALL
                SELECT (p ->> 'centroCosteId')::uuid, signo * (p ->> 'base')::numeric FROM suman CROSS JOIN LATERAL jsonb_array_elements(suman.reparto_centros) p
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
                Vencs = f.Vencimientos.OrderBy(v => v.Numero).Select(v => new VencimientoFacturaDto(v.Numero, v.Fecha, v.Importe, v.ImporteDivisa)).ToList(),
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
        builder.Property(p => p.Serie).HasColumnName("serie").HasMaxLength(SerieNumeracion.LongitudMaximaPrefijo).IsRequired();
        builder.Property(p => p.Ejercicio).HasColumnName("ejercicio").IsRequired();
        builder.Property(p => p.Numero).HasColumnName("numero").IsRequired();
        builder.HasIndex(p => new { p.EmpresaId, p.Serie, p.Ejercicio, p.Numero, p.Version }).IsUnique().HasDatabaseName("ux_presupuesto_empresa_serie_ejercicio_numero");
        builder.Property(p => p.ClienteId).HasColumnName("cliente_id").IsRequired();
        builder.Property(p => p.ClienteNombre).HasColumnName("cliente_nombre").HasMaxLength(200).IsRequired();
        builder.Property(p => p.FacturarAId).HasColumnName("facturar_a_id");
        builder.Property(p => p.FacturarANombre).HasColumnName("facturar_a_nombre").HasMaxLength(200);
        builder.Ignore(p => p.PagadorId);
        builder.Ignore(p => p.PagadorNombre);
        builder.HasIndex(p => p.FacturarAId).HasDatabaseName("ix_presupuesto_facturar_a").HasFilter("facturar_a_id IS NOT NULL");
        builder.Property(p => p.Fecha).HasColumnName("fecha").IsRequired();
        builder.Property(p => p.Validez).HasColumnName("validez").IsRequired();
        builder.Property(p => p.Estado).HasColumnName("estado").HasMaxLength(20).HasConversion<string>().IsRequired();
        builder.Property(p => p.BaseImponible).HasColumnName("base_imponible").HasColumnType("numeric(14,2)").IsRequired();
        builder.Property(p => p.CuotaIva).HasColumnName("cuota_iva").HasColumnType("numeric(14,2)").IsRequired();
        builder.Property(p => p.CuotaRecargo).HasColumnName("cuota_recargo").HasColumnType("numeric(14,2)").HasDefaultValue(0m).IsRequired();
        builder.Property(p => p.Total).HasColumnName("total").HasColumnType("numeric(14,2)").IsRequired();
        builder.EnSuMoneda();
        builder.Property(p => p.Impuestos).HasColumnName("impuestos").HasColumnType("jsonb").IsRequired().HasDefaultValueSql("'[]'::jsonb")
            .HasConversion(AlxorCore.Persistencia.ConversionJson.Lista<IvaDeTotal>(), AlxorCore.Persistencia.ConversionJson.ComparadorLista<IvaDeTotal>());
        builder.Property(p => p.FacturaId).HasColumnName("factura_id");
        builder.Property(p => p.CreadoEn).HasColumnName("creado_en").IsRequired();
        builder.Property(p => p.Version).HasColumnName("version").HasDefaultValue(1).IsRequired();
        builder.Property(p => p.OriginalId).HasColumnName("original_id");
        builder.Property(p => p.EnviadoEn).HasColumnName("enviado_en");
        builder.Property(p => p.EnviadoA).HasColumnName("enviado_a").HasMaxLength(Presupuesto.LongitudMaximaDestinatarios);
        builder.Property(p => p.RechazadoEn).HasColumnName("rechazado_en");
        builder.Property(p => p.MotivoRechazo).HasColumnName("motivo_rechazo").HasMaxLength(Presupuesto.LongitudMaximaMotivo);
        builder.Ignore(p => p.Abierto);

        // Los anteriores a que la llevara no tienen: sin condición de portes no hay cabecera.
        builder.OwnsOne(p => p.Cabecera, c =>
        {
            c.Property(x => x.Referencia).HasColumnName("referencia").HasMaxLength(PedidoVenta.LongitudMaximaReferencia);
            c.Property(x => x.AtencionDe).HasColumnName("atencion_de").HasMaxLength(PedidoVenta.LongitudMaximaSolicitante);
            c.Property(x => x.PlazoEntrega).HasColumnName("plazo_entrega").HasMaxLength(CabeceraPresupuesto.LongitudMaximaPlazoEntrega);
            c.Property(x => x.ComercialId).HasColumnName("comercial_id");
            c.Property(x => x.ComercialNombre).HasColumnName("comercial_nombre").HasMaxLength(PedidoVenta.LongitudMaximaTexto);
            c.Property(x => x.AlmacenId).HasColumnName("almacen_id");
            c.Property(x => x.AlmacenNombre).HasColumnName("almacen_nombre").HasMaxLength(PedidoVenta.LongitudMaximaTexto);
            c.Property(x => x.DireccionEnvio).HasColumnName("direccion_envio").HasMaxLength(PedidoVenta.LongitudMaximaDireccionEnvio);
            c.Property(x => x.Incoterm).HasColumnName("incoterm").HasMaxLength(3);
            c.Property(x => x.TransportistaId).HasColumnName("transportista_id");
            c.Property(x => x.TransportistaNombre).HasColumnName("transportista_nombre").HasMaxLength(PedidoVenta.LongitudMaximaTexto);
            c.Property(x => x.Portes).HasColumnName("portes").HasConversion<string>().HasMaxLength(20).IsRequired();
            c.Property(x => x.CentroCosteId).HasColumnName("centro_coste_id");
            c.Property(x => x.FormaPagoId).HasColumnName("forma_pago_id");
            c.Property(x => x.FormaPagoNombre).HasColumnName("forma_pago_nombre").HasMaxLength(PedidoVenta.LongitudMaximaTexto);
            c.Property(x => x.Observaciones).HasColumnName("observaciones").HasMaxLength(PedidoVenta.LongitudMaximaObservaciones);
            c.Property(x => x.NotasInternas).HasColumnName("notas_internas").HasMaxLength(PedidoVenta.LongitudMaximaObservaciones);
        });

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
            linea.Property(l => l.CantidadPedida).HasColumnName("cantidad_pedida").HasColumnType("numeric(14,3)").HasDefaultValue(0m).IsRequired();
            linea.Property(l => l.CantidadCerrada).HasColumnName("cantidad_cerrada").HasColumnType("numeric(14,3)").HasDefaultValue(0m).IsRequired();
            linea.Property(l => l.MotivoCerrada).HasColumnName("motivo_cerrada").HasMaxLength(Presupuesto.LongitudMaximaMotivo);
            linea.Property(l => l.Kit).HasColumnName("kit").HasColumnType("jsonb").HasConversion(AlxorCore.Persistencia.ConversionJson.Objeto<KitDeLinea>());
            linea.Property(l => l.ReferenciaCliente).HasColumnName("referencia_cliente").HasMaxLength(InstantaneaDeLinea.LongitudMaximaReferenciaCliente);
            linea.MedidasYCargos();
        });

        builder.OwnsMany(p => p.Cargos, cargo => cargo.Cargos("linea_cargo_presupuesto", "presupuesto_id"));
        builder.Property(p => p.FacturaCargosId).HasColumnName("factura_cargos_id");
        builder.Property(p => p.PedidoCargosId).HasColumnName("pedido_cargos_id");
        builder.Ignore(p => p.CargosAparte);

        builder.HasIndex(p => new { p.EmpresaId, p.Fecha }).HasDatabaseName("ix_presupuesto_empresa_fecha");
        builder.HasIndex(p => p.OriginalId).HasDatabaseName("ix_presupuesto_original").HasFilter("original_id IS NOT NULL");
        builder.Ignore(p => p.EventosDominio);
    }
}

internal sealed class RepositorioPresupuestos : IRepositorioPresupuestos, IConsultaPresupuestos
{
    private readonly FacturacionDbContext _contexto;
    private readonly IReloj _reloj;

    public RepositorioPresupuestos(FacturacionDbContext contexto, IReloj reloj)
    {
        _contexto = contexto;
        _reloj = reloj;
    }

    public Task<Presupuesto?> ObtenerPorIdAsync(Guid id, CancellationToken ct = default) =>
        _contexto.Presupuestos.SingleOrDefaultAsync(p => p.Id == id, ct);

    public async Task<IReadOnlyList<Presupuesto>> ListarPorFacturaAsync(Guid facturaId, CancellationToken ct = default) =>
        await _contexto.Presupuestos.Where(p => p.FacturaId == facturaId || p.FacturaCargosId == facturaId || p.Cargos.Any(c => c.CobradoEnId == facturaId)).AsSplitQuery().ToListAsync(ct).ConfigureAwait(false);

    public async Task<IReadOnlyList<Presupuesto>> ListarPorIdsAsync(Guid empresaId, IReadOnlyCollection<Guid> ids, CancellationToken ct = default) =>
        ids.Count == 0 ? [] : await _contexto.Presupuestos.Where(p => p.EmpresaId == empresaId && ids.Contains(p.Id)).AsSplitQuery().ToListAsync(ct).ConfigureAwait(false);

    public async Task<IReadOnlyList<Presupuesto>> ListarRecuperablesAsync(Guid empresaId, Guid clienteId, PapelCliente papel, CancellationToken ct = default)
    {
        var (recibe, paga) = (papel != PapelCliente.Paga, papel != PapelCliente.Recibe);
        return await ConAlgoPendiente(_contexto.Presupuestos.AsNoTracking().Where(p => p.EmpresaId == empresaId
                && ((recibe && p.ClienteId == clienteId) || (paga && (p.FacturarAId == clienteId || (p.FacturarAId == null && p.ClienteId == clienteId))))
                && (p.Estado == EstadoPresupuesto.Borrador || p.Estado == EstadoPresupuesto.Enviado || p.Estado == EstadoPresupuesto.Aceptado)))
            .OrderBy(p => p.Fecha).ThenBy(p => p.NumeroCompleto).AsSplitQuery().ToListAsync(ct).ConfigureAwait(false);
    }

    /// <summary>Los que tienen algo que ni se ha pedido, ni se ha entregado, ni se ha dado por cerrado.</summary>
    internal static IQueryable<Presupuesto> ConAlgoPendiente(IQueryable<Presupuesto> consulta) =>
        consulta.Where(p => p.FacturaId == null && p.Lineas.Any(l => l.Cantidad > l.CantidadServida + l.CantidadPedida + l.CantidadCerrada));

    public void Agregar(Presupuesto presupuesto) => _contexto.Presupuestos.Add(presupuesto);

    public void Eliminar(Presupuesto presupuesto) => _contexto.Presupuestos.Remove(presupuesto);

    public async Task<IReadOnlyList<Presupuesto>> ListarVersionesAsync(Guid empresaId, Guid originalId, CancellationToken ct = default) =>
        await _contexto.Presupuestos.Where(p => p.EmpresaId == empresaId && (p.Id == originalId || p.OriginalId == originalId)).OrderBy(p => p.Version).AsSplitQuery().ToListAsync(ct).ConfigureAwait(false);

    public async Task<bool> TieneDocumentosAsync(Guid id, CancellationToken ct = default) =>
        await _contexto.PedidosVenta.AnyAsync(p => p.Lineas.Any(l => l.PresupuestoId == id), ct).ConfigureAwait(false)
        || await _contexto.AlbaranesVenta.AnyAsync(a => a.Lineas.Any(l => l.PresupuestoId == id), ct).ConfigureAwait(false)
        || await _contexto.Facturas.AnyAsync(f => f.PresupuestoId == id, ct).ConfigureAwait(false);

    public async Task<int> SiguienteNumeroAsync(Guid empresaId, NumeracionSerie serie, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(serie);
        var prefijo = serie.Prefijo;
        return NumeracionDocumentos.EnEntero(await _contexto.SiguienteNumeroAsync<Presupuesto>("presupuesto", empresaId, serie, p => p.EmpresaId == empresaId && p.Serie == prefijo, p => p.Ejercicio, p => p.Numero, ct)
            .ConfigureAwait(false));
    }

    public async Task<PresupuestoDto?> ObtenerAsync(Guid id, CancellationToken ct = default)
    {
        var p = await _contexto.Presupuestos.SingleOrDefaultAsync(x => x.Id == id, ct).ConfigureAwait(false);
        return p is null ? null : PresupuestoDto.Desde(p, _reloj.Hoy);
    }

    public async Task<IReadOnlyList<VersionPresupuesto>> VersionesAsync(Guid id, CancellationToken ct = default)
    {
        var este = await _contexto.Presupuestos.AsNoTracking().Where(p => p.Id == id).Select(p => new { p.EmpresaId, Original = p.OriginalId ?? p.Id }).SingleOrDefaultAsync(ct).ConfigureAwait(false);
        if (este is null)
        {
            return [];
        }

        var hoy = _reloj.Hoy;
        var todas = await _contexto.Presupuestos.AsNoTracking().Where(p => p.EmpresaId == este.EmpresaId && (p.Id == este.Original || p.OriginalId == este.Original))
            .OrderByDescending(p => p.Version).AsSplitQuery().ToListAsync(ct).ConfigureAwait(false);
        return todas.Count < 2 ? [] : todas.ConvertAll(p => new VersionPresupuesto(p.Id, p.NumeroCompleto, p.Version, p.Fecha, p.Situacion(hoy), p.Total, p.Divisa));
    }

    public async Task<ListaPresupuestos> BuscarAsync(Guid empresaId, FiltroPresupuestos filtro, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(filtro);
        var hoy = _reloj.Hoy;
        var consulta = _contexto.Presupuestos.AsNoTracking().Where(p => p.EmpresaId == empresaId
            && (filtro.Desde == null || p.Fecha >= filtro.Desde)
            && (filtro.Hasta == null || p.Fecha <= filtro.Hasta)
            && (filtro.ClienteId == null || p.ClienteId == filtro.ClienteId || p.FacturarAId == filtro.ClienteId)
            && (filtro.ComercialId == null || p.Cabecera!.ComercialId == filtro.ComercialId));
        consulta = filtro.Situacion switch
        {
            PresupuestosBuscados.Abiertos => Abiertos(consulta),
            PresupuestosBuscados.Borradores => consulta.Where(p => p.Estado == EstadoPresupuesto.Borrador && p.Validez >= hoy),
            PresupuestosBuscados.Enviados => consulta.Where(p => p.Estado == EstadoPresupuesto.Enviado && p.Validez >= hoy),
            PresupuestosBuscados.Caducados => Abiertos(consulta).Where(p => p.Validez < hoy),
            PresupuestosBuscados.Aceptados => consulta.Where(p => p.Estado == EstadoPresupuesto.Aceptado),
            PresupuestosBuscados.Rechazados => consulta.Where(p => p.Estado == EstadoPresupuesto.Rechazado),
            PresupuestosBuscados.Sustituidos => consulta.Where(p => p.Estado == EstadoPresupuesto.Sustituido),
            PresupuestosBuscados.AceptadosEnParte => RepositorioPresupuestos.ConAlgoPendiente(consulta.Where(p => p.Estado == EstadoPresupuesto.Aceptado)),
            _ => consulta.Where(p => p.Estado != EstadoPresupuesto.Sustituido),
        };
        if (filtro.CaducaHasta is { } caduca)
        {
            consulta = Abiertos(consulta).Where(p => p.Validez <= caduca);
        }

        if (!string.IsNullOrWhiteSpace(filtro.Texto))
        {
            var patron = $"%{RepositorioPedidosVenta.Literal(filtro.Texto.Trim())}%";
            consulta = consulta.Where(p => EF.Functions.ILike(p.ClienteNombre, patron, "\\")
                || (p.FacturarANombre != null && EF.Functions.ILike(p.FacturarANombre, patron, "\\"))
                || EF.Functions.ILike(p.NumeroCompleto, patron, "\\")
                || (p.Cabecera!.Referencia != null && EF.Functions.ILike(p.Cabecera.Referencia, patron, "\\"))
                || (p.Cabecera!.AtencionDe != null && EF.Functions.ILike(p.Cabecera.AtencionDe, patron, "\\"))
                || p.Lineas.Any(l => EF.Functions.ILike(l.Descripcion, patron, "\\")));
        }

        var hallados = await consulta.OrderByDescending(p => p.Fecha).ThenByDescending(p => p.NumeroCompleto).Take(filtro.Limite + 1).AsSplitQuery().ToListAsync(ct).ConfigureAwait(false);
        var lista = hallados.Take(filtro.Limite).ToList();
        var acabaron = await AcabaronEnAsync(lista, ct).ConfigureAwait(false);
        return new ListaPresupuestos(lista.ConvertAll(p => PresupuestoResumen.De(p, hoy) with { AcaboEn = acabaron.GetValueOrDefault(p.Id) }),
            hallados.Count > filtro.Limite);
    }

    private static IQueryable<Presupuesto> Abiertos(IQueryable<Presupuesto> consulta) => consulta.Where(p => p.Estado == EstadoPresupuesto.Borrador || p.Estado == EstadoPresupuesto.Enviado);

    /// <summary>De cada presupuesto aceptado, los números de los pedidos que han tomado algo de él o de la factura en que acabó entero.</summary>
    private async Task<Dictionary<Guid, string>> AcabaronEnAsync(List<Presupuesto> presupuestos, CancellationToken ct)
    {
        var aceptados = presupuestos.Where(p => p is { Estado: EstadoPresupuesto.Aceptado, FacturaId: null }).Select(p => p.Id).ToList();
        var pedidos = aceptados.Count == 0 ? [] : await _contexto.PedidosVenta.AsNoTracking()
            .SelectMany(p => p.Lineas.Where(l => l.PresupuestoId != null && aceptados.Contains(l.PresupuestoId.Value) && (l.CantidadPresupuesto > 0 || p.Estado != EstadoPedidoVenta.Cancelado)),
                (p, l) => new { l.PresupuestoId, p.Serie, p.Ejercicio, p.Numero }).Distinct().ToListAsync(ct).ConfigureAwait(false);
        var acabaron = pedidos.GroupBy(p => p.PresupuestoId!.Value).ToDictionary(g => g.Key, g =>
            $"{(g.Count() == 1 ? "Pedido" : "Pedidos")} {string.Join(", ", g.OrderBy(p => p.Ejercicio).ThenBy(p => p.Numero).Select(p => PedidoVenta.NumeroDe(p.Serie, p.Ejercicio, p.Numero)))}");
        var facturados = presupuestos.Where(p => p.FacturaId is not null).ToDictionary(p => p.Id, p => p.FacturaId!.Value);
        var facturas = facturados.Values.ToList();
        var numeros = facturas.Count == 0 ? [] : await _contexto.Facturas.AsNoTracking().Where(f => facturas.Contains(f.Id)).ToDictionaryAsync(f => f.Id, f => f.NumeroCompleto, ct).ConfigureAwait(false);
        foreach (var (presupuesto, factura) in facturados.Where(f => numeros.ContainsKey(f.Value)))
        {
            acabaron[presupuesto] = $"Factura {numeros[factura]}";
        }

        return acabaron;
    }

    public async Task<IReadOnlyList<PresupuestoResumen>> ListarAsync(Guid empresaId, CancellationToken ct = default)
    {
        var presupuestos = await _contexto.Presupuestos
            .Where(p => p.EmpresaId == empresaId)
            .OrderByDescending(p => p.Fecha).ThenByDescending(p => p.NumeroCompleto)
            .AsSplitQuery().ToListAsync(ct).ConfigureAwait(false);
        var hoy = _reloj.Hoy;
        return presupuestos.ConvertAll(p => PresupuestoResumen.De(p, hoy));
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
        builder.Cargo();
        builder.Property(c => c.ConceptoEnIdiomas).HasColumnName("concepto_idiomas").HasColumnType("jsonb").IsRequired().HasDefaultValueSql("'{}'::jsonb")
            .HasConversion(AlxorCore.Persistencia.ConversionJson.Textos(), AlxorCore.Persistencia.ConversionJson.ComparadorTextos());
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
