using AlxorCore.Documentos.Aplicacion;
using AlxorCore.Inventario.Aplicacion;
using AlxorCore.Inventario.Dominio;
using AlxorCore.Nucleo.Comun;
using static AlxorCore.Informes.Aplicacion.FormatoPrecios;

namespace AlxorCore.Informes.Aplicacion;

/// <summary>El kardex, la valoración, las entradas y salidas y la rotación, en papel y en hoja de cálculo.</summary>
public static class ImpresosInformesAlmacen
{
    // ------------------------------------------------------------------------------ Kardex

    public static InformePdf Kardex(KardexDto k)
    {
        ArgumentNullException.ThrowIfNull(k);
        var (conAlmacen, conLote) = (k.AlmacenId is null, k.Lineas.Any(l => l.Lote is not null));
        string[] Celdas(string fecha, string que, string donde, string lote, string entra, string sale, string queda, string coste, string importe, string valor) =>
            [fecha, que, .. conAlmacen ? [donde] : Array.Empty<string>(), .. conLote ? [lote] : Array.Empty<string>(), entra, sale, queda, coste, importe, valor];
        var filas = new List<IReadOnlyList<string>> { Celdas(Fecha(k.Desde), "Inicial", "", "", "", "", k.SaldoInicial.EnEspanol(), "", "", Redondeo.Formatear(k.ValorInicial)) };
        filas.AddRange(k.Lineas.Select(l => Celdas(Fecha(l.Fecha), Concepto(l), string.Join(" · ", new[] { l.Almacen, l.Ubicacion }.OfType<string>()), l.Lote ?? "", l.Cantidad > 0m ? l.Cantidad.EnEspanol() : "",
            l.Cantidad < 0m ? (-l.Cantidad).EnEspanol() : "", l.Saldo.EnEspanol(), Redondeo.FormatearPrecio(l.Coste), Redondeo.Formatear(l.Importe), Redondeo.Formatear(l.Valor))));
        return new InformePdf("Kardex", string.Join(" · ", new[]
            {
                k.Codigo is null ? k.Articulo : $"{k.Codigo} · {k.Articulo}", k.Almacen, k.Lote is null ? null : $"Lote {k.Lote}", Periodo(k.Desde, k.Hasta), $"En {Unidad(k.Unidad)}", $"Valorado {Metodo(k.Metodo)}",
            }.OfType<string>()),
            [Col("Fecha", 1.2f), Col("Movimiento", 3f), .. conAlmacen ? [Col("Almacén", 1.8f)] : Array.Empty<InformePdfColumna>(), .. conLote ? [Col("Lote", 1.3f)] : Array.Empty<InformePdfColumna>(), Cifra("Entrada"), Cifra("Salida"),
                Cifra("Saldo"), Cifra("Coste"), Cifra("Importe"), Cifra("Valor")],
            filas, Celdas("Total", "", "", "", k.Entradas.Cantidad.EnEspanol(), (-k.Salidas.Cantidad).EnEspanol(), k.SaldoFinal.EnEspanol(), "", Redondeo.Formatear(k.Entradas.Importe + k.Salidas.Importe), Redondeo.Formatear(k.ValorFinal)));
    }

    public static string CsvKardex(KardexDto k)
    {
        ArgumentNullException.ThrowIfNull(k);
        string?[] Saldo(DateOnly? dia, string que, decimal cantidad, decimal valor) => [Fecha(dia), que, "", "", "", "", "", "", "", Num(cantidad), "", "", Num(valor), "", ""];
        return Tabla(["Fecha", "Clase", "Motivo", "Documento", "Almacén", "Ubicación", "Lote", "Entrada", "Salida", "Saldo", "Coste", "Importe", "Valor", "Unidad", "Usuario"],
            k.Lineas.Select(l => new string?[]
                {
                    Fecha(l.Fecha), Clase(l.Clase), l.Motivo, l.Referencia, l.Almacen, l.Ubicacion, l.Lote, l.Cantidad > 0m ? Num(l.Cantidad) : "", l.Cantidad < 0m ? Num(-l.Cantidad) : "", Num(l.Saldo), Num(l.Coste), Num(l.Importe),
                    Num(l.Valor), k.Unidad, l.Usuario,
                })
                .Prepend(Saldo(k.Desde, "Inicial", k.SaldoInicial, k.ValorInicial)).Append(Saldo(k.Hasta, "Final", k.SaldoFinal, k.ValorFinal)));
    }

    // ------------------------------------------------------------------------------ Valoración

    public static InformePdf Valoracion(ValoracionAlmacenDto v)
    {
        ArgumentNullException.ThrowIfNull(v);
        var subtitulo = Subtitulo([$"A {Fecha(v.Fecha)}", .. v.Filtros, $"Valorado {Metodo(v.Metodo)}"]);
        if (v.Detalle is DetalleValoracion.Familia or DetalleValoracion.Almacen)
        {
            return new InformePdf("Valoración de existencias", subtitulo, [Col(v.Detalle == DetalleValoracion.Familia ? "Familia" : "Almacén", 4f), Cifra("Artículos"), Cifra("Valor"), Cifra("% del total")],
                v.Filas.Select(f => Celdas(f.Nombre, f.Articulos.ToString(System.Globalization.CultureInfo.InvariantCulture), Redondeo.Formatear(f.Valor), Redondeo.Formatear(f.Porcentaje))).ToList(),
                Celdas("Total", v.Articulos.ToString(System.Globalization.CultureInfo.InvariantCulture), Redondeo.Formatear(v.Valor), ""), Vertical: true);
        }

        var (sitio, almacen) = (v.Detalle == DetalleValoracion.Sitio, v.Detalle != DetalleValoracion.Articulo);
        IReadOnlyList<InformePdfColumna> columnas = [Col("Código", 1.4f), Col("Artículo", 3f), .. sitio ? [] : new[] { Col("Familia", 2f) }, .. almacen ? [Col("Almacén", 1.5f)] : Array.Empty<InformePdfColumna>(),
            .. sitio ? [Col("Ubicación", 1.4f), Col("Lote", 1.3f), Col("Caduca", 1.2f)] : Array.Empty<InformePdfColumna>(), Cifra("Cantidad"), Cifra("Coste"), Cifra("Valor"), .. sitio ? [Cifra("Coste del lote")] : new[] { Cifra("% del total") }];
        var filas = v.Filas.Select(f => (string[])[f.Codigo ?? "", f.Nombre, .. sitio ? [] : new[] { f.Familia ?? "" }, .. almacen ? [f.Almacen ?? ""] : Array.Empty<string>(),
            .. sitio ? [f.Ubicacion ?? "", f.Lote ?? "", Fecha(f.Caducidad)] : Array.Empty<string>(), CantidadEscrita.Con(f.Cantidad ?? 0m, f.Unidad), Redondeo.FormatearPrecio(f.Coste ?? 0m), Redondeo.Formatear(f.Valor),
            sitio ? f.CosteLote is { } c ? Redondeo.FormatearPrecio(c) : "" : Redondeo.Formatear(f.Porcentaje)]).ToList();
        return new InformePdf("Valoración de existencias", subtitulo, columnas, filas, [.. Enumerable.Repeat("", columnas.Count - 3).Prepend("Total"), Redondeo.Formatear(v.Valor), ""]);
    }

    public static string CsvValoracion(ValoracionAlmacenDto v)
    {
        ArgumentNullException.ThrowIfNull(v);
        return v.Detalle is DetalleValoracion.Familia or DetalleValoracion.Almacen
            ? Tabla([v.Detalle == DetalleValoracion.Familia ? "Familia" : "Almacén", "Artículos", "Valor", "% del total"], v.Filas.Select(f => new string?[] { f.Nombre, Num(f.Articulos), Num(f.Valor), Num(f.Porcentaje) }))
            : Tabla(["Código", "Artículo", "Familia", "Almacén", "Ubicación", "Lote", "Caduca", "Cantidad", "Unidad", "Coste", "Valor", "% del total", "Coste del lote"],
                v.Filas.Select(f => new string?[] { f.Codigo, f.Nombre, f.Familia, f.Almacen, f.Ubicacion, f.Lote, Fecha(f.Caducidad), Num(f.Cantidad), f.Unidad, Num(f.Coste), Num(f.Valor), Num(f.Porcentaje), Num(f.CosteLote) }));
    }

    // ------------------------------------------------------------------------------ Entradas y salidas

    private static readonly (string Titulo, Func<RenglonMovimientosDto, Movido> De)[] Movidos =
    [
        ("Inicial", r => r.Inicial), ("Compras", r => r.Compras), ("Fabricado", r => r.Fabricado), ("Otras entradas", r => r.OtrasEntradas), ("Ventas", r => r.Ventas), ("Componentes", r => r.Componentes), ("Consumos", r => r.Consumos),
        ("Bajas", r => r.Bajas), ("Regulariz.", r => r.Regularizaciones), ("Traspasos", r => r.Traspasos), ("Cambio de valor", r => new Movido(0m, r.CambioDeValor)), ("Saldo", r => r.Final),
    ];

    /// <param name="enEuros">Lo que vale lo que se movió, y no cuánto.</param>
    public static InformePdf Movimientos(MovimientosDePeriodoDto m, bool enEuros)
    {
        ArgumentNullException.ThrowIfNull(m);
        var porFamilia = m.Filas.Count > 0 && m.Filas[0].ProductoId is null;
        enEuros |= porFamilia;
        decimal Lo(Movido x) => enEuros ? x.Importe : x.Cantidad;
        string Escribir(decimal n) => n == 0m ? "" : enEuros ? Redondeo.Formatear(n) : n.EnEspanol();
        // Las columnas en las que no hay nada sobran.
        var columnas = Movidos.Where(c => c.Titulo is "Inicial" or "Saldo" || m.Filas.Any(f => Lo(c.De(f)) != 0m)).ToList();
        return new InformePdf("Entradas y salidas de almacén", Subtitulo([Periodo(m.Desde, m.Hasta)!, .. m.Filtros, enEuros ? $"En euros, valorado {Metodo(m.Metodo)}" : "En unidades de cada artículo"]),
            [.. porFamilia ? [Col("Familia", 3f)] : new[] { Col("Código", 1.4f), Col("Artículo", 3f) }, .. columnas.Select(c => Cifra(c.Titulo == "Componentes" ? "Compon." : c.Titulo))],
            m.Filas.Select(f => (string[])[.. porFamilia ? [f.Nombre] : new[] { f.Codigo ?? "", enEuros ? f.Nombre : $"{f.Nombre} ({f.Unidad})" }, .. columnas.Select(c => Escribir(Lo(c.De(f))))]).ToList(),
            enEuros ? [.. porFamilia ? ["Total"] : new[] { "Total", "" }, .. columnas.Select(c => Escribir(Lo(c.De(m.Total))))] : null);
    }

    public static string CsvMovimientos(MovimientosDePeriodoDto m)
    {
        ArgumentNullException.ThrowIfNull(m);
        return Tabla([.. (string[])["Código", "Artículo", "Familia", "Unidad"], .. Movidos.SelectMany(c => c.Titulo == "Cambio de valor" ? ["Cambio de valor (€)"] : new[] { c.Titulo, $"{c.Titulo} (€)" })],
            m.Filas.Select(f => (string?[])[f.Codigo, f.Nombre, f.ProductoId is null ? f.Nombre : f.Familia, f.Unidad,
                .. Movidos.SelectMany(c => c.Titulo == "Cambio de valor" ? [Num(f.CambioDeValor)] : new[] { f.ProductoId is null ? "" : Num(c.De(f).Cantidad), Num(c.De(f).Importe) })]));
    }

    // ------------------------------------------------------------------------------ Rotación

    public static InformePdf Rotacion(RotacionAlmacenDto r)
    {
        ArgumentNullException.ThrowIfNull(r);
        return new InformePdf("Rotación de existencias", Subtitulo([Periodo(r.Desde, r.Hasta)!, .. r.Filtros, $"Valorado {Metodo(r.Metodo)}"]),
            [Col("Código", 1.4f), Col("Artículo", 3f), Cifra("Existencias"), Cifra("Valor"), Cifra("Stock medio"), Cifra("Salidas"), Cifra("Rotación anual"), Cifra("Días de cobertura"), Cifra("Última entrada"), Cifra("Última salida"), Cifra("Días sin movimiento")],
            r.Filas.Select(f => Celdas(f.Codigo ?? "", f.Articulo, CantidadEscrita.Con(f.Hay, f.Unidad), Redondeo.Formatear(f.Valor), Redondeo.Dos(f.Medio).EnEspanol(), f.Salidas == 0m ? "" : f.Salidas.EnEspanol(),
                f.Rotacion is { } n ? Redondeo.Formatear(n) : "", f.Cobertura is { } c ? c.EnEspanol() : "", Fecha(f.UltimaEntrada), Fecha(f.UltimaSalida), f is { DiasParado: { } d and > 0, Hay: > 0m } ? ((decimal)d).EnEspanol() : "")).ToList(),
            Celdas("Total", "", "", Redondeo.Formatear(r.Valor), "", "", r.Rotacion is { } total ? Redondeo.Formatear(total) : "", "", "", "", ""));
    }

    public static string CsvRotacion(RotacionAlmacenDto r)
    {
        ArgumentNullException.ThrowIfNull(r);
        return Tabla(["Código", "Artículo", "Familia", "Unidad", "Existencias", "Valor", "Stock medio", "Valor medio", "Salidas", "Coste de las salidas", "Rotación anual", "Días de cobertura", "Última entrada", "Última salida", "Días sin movimiento"],
            r.Filas.Select(f => new string?[] { f.Codigo, f.Articulo, f.Familia, f.Unidad, Num(f.Hay), Num(f.Valor), Num(f.Medio), Num(f.ValorMedio), Num(f.Salidas), Num(f.CosteSalidas), Num(f.Rotacion), Num(f.Cobertura),
                Fecha(f.UltimaEntrada), Fecha(f.UltimaSalida), Num(f.DiasParado) }));
    }

    // ------------------------------------------------------------------------------ Apoyo

    public static string Clase(ClaseMovimiento clase) => clase switch
    {
        ClaseMovimiento.Compra => "Compra",
        ClaseMovimiento.Fabricado => "Fabricado",
        ClaseMovimiento.OtraEntrada => "Entrada",
        ClaseMovimiento.Venta => "Venta",
        ClaseMovimiento.Componente => "Componente",
        ClaseMovimiento.Consumo => "Consumo",
        ClaseMovimiento.Baja => "Baja",
        ClaseMovimiento.Regularizacion => "Regularización",
        _ => "Traspaso",
    };

    private static string Concepto(KardexLineaDto l)
    {
        // «Venta · Venta» no dice más que «Venta».
        var clase = Clase(l.Clase);
        return string.Join(" · ", new[] { clase, string.Equals(l.Motivo, clase, StringComparison.OrdinalIgnoreCase) ? null : l.Motivo, l.Referencia }.Where(x => !string.IsNullOrWhiteSpace(x)));
    }

    private static string Metodo(MetodoValoracion metodo) => metodo switch
    {
        MetodoValoracion.Pmp => "al precio medio (PMP)",
        MetodoValoracion.Fifo => "por FIFO",
        MetodoValoracion.UltimaCompra => "a la última compra",
        _ => "al coste de la ficha",
    };

    private static string Unidad(string? unidad) => unidad is null ? "unidades" : CantidadEscrita.Unidad(2m, unidad);

    private static string? Periodo(DateOnly? desde, DateOnly? hasta) => (desde, hasta) switch
    {
        ({ } d, { } h) => $"Del {Fecha(d)} al {Fecha(h)}",
        ({ } d, null) => $"Desde el {Fecha(d)}",
        (null, { } h) => $"Hasta el {Fecha(h)}",
        _ => null,
    };

    private static string Subtitulo(IEnumerable<string> partes) => string.Join(" · ", partes);

    private static string Tabla(string[] cabecera, IEnumerable<string?[]> filas) => string.Join("\r\n", filas.Select(Fila).Prepend(Fila(cabecera))) + "\r\n";

    private static string[] Celdas(params string[] celdas) => celdas;

    private static InformePdfColumna Col(string titulo, float peso) => new(titulo, false, peso);

    private static InformePdfColumna Cifra(string titulo) => new(titulo, true);
}
