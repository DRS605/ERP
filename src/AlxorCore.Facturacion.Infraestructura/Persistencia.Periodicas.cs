using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Persistencia;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AlxorCore.Facturacion.Infraestructura;

internal sealed class ConfiguracionFacturaRecurrente : IEntityTypeConfiguration<FacturaRecurrente>
{
    public void Configure(EntityTypeBuilder<FacturaRecurrente> builder)
    {
        builder.ToTable("factura_recurrente");
        builder.HasKey(r => r.Id);
        builder.Property(r => r.Id).HasColumnName("id");
        builder.Property(r => r.EmpresaId).HasColumnName("empresa_id").IsRequired();

        builder.Property(r => r.Nombre).HasColumnName("nombre").HasMaxLength(FacturaRecurrente.LongitudMaximaNombre).IsRequired();
        builder.Property(r => r.ClienteId).HasColumnName("cliente_id").IsRequired();
        builder.Property(r => r.CreadoEn).HasColumnName("creado_en").IsRequired();

        builder.Property(r => r.Periodicidad).HasColumnName("periodicidad").HasMaxLength(20).HasConversion<string>().IsRequired();
        builder.Property(r => r.DiaDelMes).HasColumnName("dia_del_mes");
        builder.Property(r => r.ProximaEmision).HasColumnName("proxima_emision").IsRequired();
        builder.Property(r => r.FechaFin).HasColumnName("fecha_fin");
        builder.Property(r => r.MaximoFacturas).HasColumnName("maximo_facturas");
        builder.Property(r => r.Periodo).HasColumnName("periodo").HasMaxLength(20).HasConversion<string>().IsRequired();
        builder.Property(r => r.Activa).HasColumnName("activa").IsRequired();

        builder.Property(r => r.EmisionAutomatica).HasColumnName("emision_automatica").IsRequired();
        builder.Property(r => r.EnviarPorCorreo).HasColumnName("enviar_por_correo").IsRequired();
        builder.Property(r => r.ResponsableId).HasColumnName("responsable_id");
        builder.Property(r => r.ResponsableNombre).HasColumnName("responsable_nombre").HasMaxLength(Autor.LongitudMaximaNombre);

        builder.Property(r => r.PorcentajeIrpf).HasColumnName("porcentaje_irpf").HasColumnType("numeric(5,2)").IsRequired();
        builder.Property(r => r.Divisa).HasColumnName("divisa").HasMaxLength(3).IsRequired();
        builder.Property(r => r.CambioAcordado).HasColumnName("cambio_acordado").HasColumnType("numeric(18,6)");
        builder.Property(r => r.Cargos).HasColumnName("cargos").HasColumnType("jsonb").HasConversion(ConversionJson.Objeto<IReadOnlyList<DatosCargo>>(), ConversionJson.ComparadorLista<DatosCargo>());
        builder.Property(r => r.Importes).HasColumnName("importes").HasColumnType("jsonb").HasConversion(ConversionJson.Objeto<ImportesFactura>());

        builder.Property(r => r.Revision).HasColumnName("revision").HasMaxLength(20).HasConversion<string>().IsRequired();
        builder.Property(r => r.RevisionPorcentaje).HasColumnName("revision_porcentaje").HasColumnType("numeric(7,4)");
        builder.Property(r => r.ProximaRevision).HasColumnName("proxima_revision");

        builder.Property(r => r.FacturasGeneradas).HasColumnName("facturas_generadas").IsRequired();
        builder.Property(r => r.UltimaCuota).HasColumnName("ultima_cuota").IsRequired();
        builder.Property(r => r.FechaUltimaCuota).HasColumnName("fecha_ultima_cuota");
        builder.Property(r => r.UltimaEmision).HasColumnName("ultima_emision");
        builder.Property(r => r.SinFacturar).HasColumnName("sin_facturar").HasColumnType("jsonb").IsRequired().HasDefaultValueSql("'[]'::jsonb")
            .HasConversion(ConversionJson.Lista<CuotaPeriodica>(), ConversionJson.ComparadorLista<CuotaPeriodica>());
        builder.Property(r => r.UltimoFallo).HasColumnName("ultimo_fallo").HasMaxLength(FacturaRecurrente.LongitudMaximaFallo);
        builder.Property(r => r.UltimoFalloEn).HasColumnName("ultimo_fallo_en");
        builder.Property(r => r.EmisionAvisada).HasColumnName("emision_avisada");
        builder.Property(r => r.RevisionAvisada).HasColumnName("revision_avisada");
        builder.Property(r => r.Sucesos).HasColumnName("sucesos").HasColumnType("jsonb").IsRequired().HasDefaultValueSql("'[]'::jsonb")
            .HasConversion(ConversionJson.Lista<SucesoPeriodica>(), ConversionJson.ComparadorLista<SucesoPeriodica>());

        builder.OwnsOne(r => r.Cabecera, c =>
        {
            c.Property(x => x.Serie).HasColumnName("serie").HasMaxLength(CabeceraPeriodica.SerieMaxima);
            c.Property(x => x.FormaPagoId).HasColumnName("forma_pago_id");
            c.Property(x => x.FormaPagoNombre).HasColumnName("forma_pago_nombre").HasMaxLength(PedidoVenta.LongitudMaximaTexto);
            c.Property(x => x.ComercialId).HasColumnName("comercial_id");
            c.Property(x => x.ComercialNombre).HasColumnName("comercial_nombre").HasMaxLength(PedidoVenta.LongitudMaximaTexto);
            c.Property(x => x.ActividadNegocioId).HasColumnName("actividad_negocio_id");
            c.Property(x => x.CentroCosteId).HasColumnName("centro_coste_id");
            c.Property(x => x.AlmacenId).HasColumnName("almacen_id");
            c.Property(x => x.AlmacenNombre).HasColumnName("almacen_nombre").HasMaxLength(PedidoVenta.LongitudMaximaTexto);
            c.Property(x => x.TransportistaId).HasColumnName("transportista_id");
            c.Property(x => x.TransportistaNombre).HasColumnName("transportista_nombre").HasMaxLength(PedidoVenta.LongitudMaximaTexto);
            c.Property(x => x.Portes).HasColumnName("portes").HasMaxLength(20).HasConversion<string>();
            c.Property(x => x.Incoterm).HasColumnName("incoterm").HasMaxLength(3);
            c.Property(x => x.DireccionEnvio).HasColumnName("direccion_envio").HasMaxLength(PedidoVenta.LongitudMaximaDireccionEnvio);
            c.Property(x => x.DescuentoProntoPago).HasColumnName("descuento_pronto_pago").HasColumnType("numeric(5,2)");
            c.Property(x => x.Referencia).HasColumnName("referencia").HasMaxLength(Factura.LongitudMaximaReferencia);
            c.Property(x => x.Observaciones).HasColumnName("observaciones").HasMaxLength(Factura.LongitudMaximaObservaciones);
            c.Property(x => x.NotasInternas).HasColumnName("notas_internas").HasMaxLength(Factura.LongitudMaximaObservaciones);
        });

        // La tiene siempre, aunque no diga nada: sin esto, una con todo vacío se leería como que no la hay.
        builder.Navigation(r => r.Cabecera).IsRequired();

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
            linea.Property(l => l.Descripcion).HasColumnName("descripcion").HasMaxLength(LineaAlbaranVenta.LongitudMaximaDescripcion).IsRequired();
            linea.Property(l => l.Cantidad).HasColumnName("cantidad").HasColumnType("numeric(14,3)").IsRequired();
            linea.Property(l => l.PrecioUnitario).HasColumnName("precio_unitario").HasColumnType("numeric(18,6)").IsRequired();
            linea.Property(l => l.PorcentajeDescuento).HasColumnName("descuento").HasColumnType("numeric(5,2)").IsRequired();
            linea.Property(l => l.CodigoIva).HasColumnName("codigo_iva").HasMaxLength(AlxorCore.Nucleo.Comun.Impuesto.LongitudMaximaCodigo).IsRequired();
            linea.Property(l => l.PorcentajeIva).HasColumnName("porcentaje_iva").HasColumnType("numeric(5,2)").IsRequired();
            linea.Property(l => l.SegunTarifa).HasColumnName("segun_tarifa").HasDefaultValue(false).IsRequired();
            linea.Property(l => l.Servicio).HasColumnName("servicio").HasDefaultValue(false).IsRequired();
            linea.Property(l => l.Base).HasColumnName("base").HasColumnType("numeric(14,2)").IsRequired();
            linea.Property(l => l.CuotaIva).HasColumnName("cuota_iva").HasColumnType("numeric(14,2)").IsRequired();
        });
    }
}

internal sealed class RepositorioFacturasRecurrentes : IRepositorioFacturasRecurrentes
{
    private readonly FacturacionDbContext _contexto;

    public RepositorioFacturasRecurrentes(FacturacionDbContext contexto) => _contexto = contexto;

    public void Agregar(FacturaRecurrente recurrente) => _contexto.FacturasRecurrentes.Add(recurrente);

    public void Eliminar(FacturaRecurrente recurrente) => _contexto.FacturasRecurrentes.Remove(recurrente);

    public Task<FacturaRecurrente?> ObtenerPorIdAsync(Guid id, CancellationToken ct = default) =>
        _contexto.FacturasRecurrentes.SingleOrDefaultAsync(r => r.Id == id, ct);

    public async Task<IReadOnlyList<FacturaRecurrente>> ListarAsync(Guid empresaId, CancellationToken ct = default) =>
        await _contexto.FacturasRecurrentes.AsNoTracking().Where(r => r.EmpresaId == empresaId)
            .OrderByDescending(r => r.Activa).ThenBy(r => r.ProximaEmision).ThenBy(r => r.Nombre).ThenBy(r => r.Id)
            .ToListAsync(ct).ConfigureAwait(false);

    public async Task<IReadOnlyList<FacturaRecurrente>> ListarVencidasAsync(DateOnly hoy, CancellationToken ct = default) =>
        (await _contexto.FacturasRecurrentes.AsNoTracking().Where(r => r.Activa && r.ProximaEmision <= hoy)
            .OrderBy(r => r.ProximaEmision).ThenBy(r => r.CreadoEn).ToListAsync(ct).ConfigureAwait(false)).Where(r => r.EstaVencida(hoy)).ToList();

    public async Task<IReadOnlyList<Guid>> PorAvisarAsync(DateOnly hoy, CancellationToken ct = default) =>
        (await ConTarea(_contexto.FacturasRecurrentes.AsNoTracking(), hoy).ToListAsync(ct).ConfigureAwait(false))
            .Where(r => r.PorAvisar(hoy) is not null || r.RevisionPorAvisar(hoy)).Select(r => r.Id).ToList();

    // Recorre TODAS las empresas: ignora el filtro multiempresa a propósito (solo lo usa el proceso
    // automático en segundo plano, que luego opera empresa por empresa con su contexto fijado).
    public async Task<IReadOnlyList<Guid>> EmpresasConTareaAsync(DateOnly hoy, CancellationToken ct = default)
    {
        using var lectura = LecturaGlobal.Abrir();
        return await ConTarea(_contexto.FacturasRecurrentes.IgnoreQueryFilters(), hoy).Select(r => r.EmpresaId).Distinct().ToListAsync(ct).ConfigureAwait(false);
    }

    private static IQueryable<FacturaRecurrente> ConTarea(IQueryable<FacturaRecurrente> todas, DateOnly hoy)
    {
        var hasta = hoy.AddDays(FacturaRecurrente.DiasDeAvisoRevision);
        return todas.Where(r => r.Activa && (r.ProximaEmision <= hoy
            || (r.Revision == RevisionPrecios.Avisar && r.ProximaRevision <= hasta && (r.RevisionAvisada == null || r.RevisionAvisada != r.ProximaRevision))));
    }
}
