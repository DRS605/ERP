using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Persistencia;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AlxorCore.Facturacion.Infraestructura;

/// <summary>Mapeo de los cargos y abonos de los documentos de venta y de lo que dejan en cada línea: igual en presupuestos, pedidos, albaranes y facturas.</summary>
internal static class MapeoCargos
{
    private const int LongitudEnumerado = 20;

    /// <summary>Los cargos y abonos de un documento, en su tabla.</summary>
    public static void Cargos<TDocumento>(this OwnedNavigationBuilder<TDocumento, LineaCargoVenta> cargo, string tabla, string clave)
        where TDocumento : class
    {
        cargo.ToTable(tabla);
        cargo.WithOwner().HasForeignKey(clave);
        cargo.HasKey(c => c.Id);
        cargo.Property(c => c.Id).HasColumnName("id").ValueGeneratedNever();
        cargo.Property(c => c.Orden).HasColumnName("orden").IsRequired();
        cargo.Property(c => c.Concepto).HasColumnName("concepto").HasMaxLength(DatosCargo.LongitudConcepto).IsRequired();
        cargo.Property(c => c.Valor).HasColumnName("valor").HasColumnType("numeric(14,4)").IsRequired();
        cargo.Property(c => c.CodigoIva).HasColumnName("codigo_iva").HasMaxLength(AlxorCore.Nucleo.Comun.Impuesto.LongitudMaximaCodigo).IsRequired();
        cargo.Property(c => c.PorcentajeIva).HasColumnName("porcentaje_iva").HasColumnType("numeric(5,2)");
        cargo.Property(c => c.Calculo).HasColumnName("calculo").HasConversion<string>().HasMaxLength(LongitudEnumerado).IsRequired();
        cargo.Property(c => c.EsAbono).HasColumnName("es_abono").IsRequired();
        cargo.Property(c => c.Destino).HasColumnName("destino").HasConversion<string>().HasMaxLength(LongitudEnumerado).IsRequired();
        cargo.Property(c => c.Reparto).HasColumnName("reparto").HasConversion<string>().HasMaxLength(LongitudEnumerado).IsRequired();
        cargo.Property(c => c.Base).HasColumnName("base").HasConversion<string>().HasMaxLength(LongitudEnumerado).IsRequired();
        cargo.Property(c => c.PorDefecto).HasColumnName("por_defecto").HasDefaultValue(false).IsRequired();
        cargo.Property(c => c.CuentaContable).HasColumnName("cuenta_contable").HasMaxLength(DetalleCargo.LongitudMaximaCuenta);
        cargo.Property(c => c.AcreedorId).HasColumnName("acreedor_id");
        cargo.Property(c => c.AcreedorNombre).HasColumnName("acreedor_nombre").HasMaxLength(AcreedorCargo.LongitudMaximaNombre);
        cargo.Property(c => c.SinComision).HasColumnName("sin_comision").HasDefaultValue(false).IsRequired();
        cargo.Property(c => c.Justificante).HasColumnName("justificante").HasMaxLength(DetalleCargo.LongitudMaximaJustificante);
        cargo.Property(c => c.LineaId).HasColumnName("linea_id");
        cargo.Property(c => c.CobradoEnId).HasColumnName("cobrado_en_id");
    }

    /// <summary>Lo mismo en un cargo o abono por defecto de la empresa.</summary>
    public static void Cargo(this EntityTypeBuilder<CargoAbonoDefecto> cargo)
    {
        cargo.Property(c => c.Concepto).HasColumnName("concepto").HasMaxLength(DatosCargo.LongitudConcepto).IsRequired();
        cargo.Property(c => c.Valor).HasColumnName("valor").HasColumnType("numeric(14,4)").IsRequired();
        cargo.Property(c => c.CodigoIva).HasColumnName("codigo_iva").HasMaxLength(AlxorCore.Nucleo.Comun.Impuesto.LongitudMaximaCodigo).IsRequired();
        cargo.Property(c => c.Calculo).HasColumnName("calculo").HasConversion<string>().HasMaxLength(LongitudEnumerado).IsRequired();
        cargo.Property(c => c.EsAbono).HasColumnName("es_abono").IsRequired();
        cargo.Property(c => c.Destino).HasColumnName("destino").HasConversion<string>().HasMaxLength(LongitudEnumerado).IsRequired();
        cargo.Property(c => c.Reparto).HasColumnName("reparto").HasConversion<string>().HasMaxLength(LongitudEnumerado).IsRequired();
        cargo.Property(c => c.Base).HasColumnName("base").HasConversion<string>().HasMaxLength(LongitudEnumerado).IsRequired();
        cargo.Property(c => c.CuentaContable).HasColumnName("cuenta_contable").HasMaxLength(DetalleCargo.LongitudMaximaCuenta);
        cargo.Property(c => c.AcreedorId).HasColumnName("acreedor_id");
        cargo.Property(c => c.AcreedorNombre).HasColumnName("acreedor_nombre").HasMaxLength(AcreedorCargo.LongitudMaximaNombre);
        cargo.Property(c => c.SinComision).HasColumnName("sin_comision").HasDefaultValue(false).IsRequired();
    }

    /// <summary>Lo que se le puso al cargo o abono del que es una línea de una factura.</summary>
    public static void DetalleDelCargo(this OwnedNavigationBuilder<Factura, LineaFactura> linea)
    {
        linea.Property(l => l.CuentaContable).HasColumnName("cuenta_contable").HasMaxLength(DetalleCargo.LongitudMaximaCuenta);
        linea.Property(l => l.AcreedorId).HasColumnName("acreedor_id");
        linea.Property(l => l.AcreedorNombre).HasColumnName("acreedor_nombre").HasMaxLength(AcreedorCargo.LongitudMaximaNombre);
        linea.Property(l => l.SinComision).HasColumnName("sin_comision").HasDefaultValue(false).IsRequired();
        linea.Property(l => l.CalculoCargo).HasColumnName("calculo_cargo").HasConversion<string>().HasMaxLength(LongitudEnumerado);
        linea.Property(l => l.CargoDeLineaId).HasColumnName("cargo_de_linea_id");
        linea.Ignore(l => l.BaseComision);
    }

    /// <summary>Lo que pesa y abulta cada unidad de una línea y los cargos que lleva en su precio o en su coste.</summary>
    public static void MedidasYCargos<TDocumento, TLinea>(this OwnedNavigationBuilder<TDocumento, TLinea> linea)
        where TDocumento : class
        where TLinea : class
    {
        linea.Medidas();
        linea.Property<IReadOnlyList<CargoDeLinea>>("Cargos").HasColumnName("cargos").HasColumnType("jsonb").IsRequired().HasDefaultValueSql("'[]'::jsonb")
            .HasConversion(ConversionJson.Lista<CargoDeLinea>(), ConversionJson.ComparadorLista<CargoDeLinea>());
    }

    /// <summary>Lo que pesa y abulta cada unidad de una línea.</summary>
    public static void Medidas<TDocumento, TLinea>(this OwnedNavigationBuilder<TDocumento, TLinea> linea)
        where TDocumento : class
        where TLinea : class =>
        linea.OwnsOne<MedidasDeLinea>("Medidas", m =>
        {
            m.Property(x => x.KilosPorUnidad).HasColumnName("kilos_por_unidad").HasColumnType("numeric(18,6)");
            m.Property(x => x.UnidadesPorBulto).HasColumnName("unidades_por_bulto").HasColumnType("numeric(18,6)");
            m.Property(x => x.UnidadesPorPale).HasColumnName("unidades_por_pale").HasColumnType("numeric(18,6)");
        });
}
