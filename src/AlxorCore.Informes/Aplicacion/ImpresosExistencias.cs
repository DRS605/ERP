using AlxorCore.Documentos.Aplicacion;
using AlxorCore.Inventario.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Tiempo;
using static AlxorCore.Informes.Aplicacion.FormatoPrecios;

namespace AlxorCore.Informes.Aplicacion;

/// <summary>Las existencias y las reservas, en papel y en hoja de cálculo.</summary>
public static class ImpresosExistencias
{
    public static InformePdf Existencias(ExistenciasDto e)
    {
        ArgumentNullException.ThrowIfNull(e);
        var sitio = e.Detalle == DetalleExistencias.Sitio;
        var almacen = sitio || e.Filas.Any(f => f.AlmacenId is not null);
        IReadOnlyList<InformePdfColumna> columnas = sitio
            ? [Col("Código", 1.4f), Col("Artículo", 2.8f), Col("Almacén", 1.4f), Col("Ubicación", 1.1f), Col("Lote", 1.3f), Col("Caduca", 1.1f), Cifra("Hay"), Cifra("Apartado"), Cifra("Disponible"), Cifra("Valor")]
            : [Col("Código", 1.4f), Col("Artículo", 2.8f), .. almacen ? [Col("Almacén", 1.4f)] : Array.Empty<InformePdfColumna>(), Cifra("Hay"), Cifra("Reservado"), Cifra("No servible"), Cifra("Disponible"), Cifra("Por entrar"),
                Cifra("Por salir"), Cifra("Previsto"), Cifra("Valor")];
        var filas = e.Filas.Select(f => sitio
            ? Celdas(f.Codigo ?? "", f.Articulo, f.Almacen ?? "", f.Ubicacion ?? "", f.Lote ?? "", Fecha(f.Caducidad), Con(f.Fisico, f), Cero(f.Reservado), f.Disponible.EnEspanol(), Euros(f.Valor))
            : (string[])[f.Codigo ?? "", f.Articulo, .. almacen ? [f.Almacen ?? ""] : Array.Empty<string>(), Con(f.Fisico, f), Cero(f.Reservado), Cero(f.NoServible), f.Disponible.EnEspanol(),
                Cero(f.PorRecibir + f.EnFabricacion + f.EnTraspaso), Cero(f.PorServir + f.ParaFabricar), f.Previsto.EnEspanol(), Euros(f.Valor)]).ToList();
        return new InformePdf("Existencias", Subtitulo(e), columnas, filas, Enumerable.Repeat("", columnas.Count - 2).Prepend("Total").Append(Redondeo.Formatear(e.Valor)).ToArray());
    }

    public static string Csv(ExistenciasDto e)
    {
        ArgumentNullException.ThrowIfNull(e);
        return e.Detalle == DetalleExistencias.Sitio
            ? Tabla(["Código", "Artículo", "Familia", "Almacén", "Ubicación", "Lote", "Caduca", "Hay", "Unidad", "Apartado", "Disponible", "Estado", "Coste", "Valor"],
                e.Filas.Select(f => new string?[] { f.Codigo, f.Articulo, f.Familia, f.Almacen, f.Ubicacion, f.Lote, Fecha(f.Caducidad), Num(f.Fisico), f.Unidad, Num(f.Reservado), Num(f.Disponible), Estado(f), Num(f.Coste), Num(f.Valor) }))
            : Tabla(["Código", "Artículo", "Familia", "Almacén", "Hay", "Unidad", "Reservado", "No servible", "Disponible", "Por recibir", "En fabricación", "En traspaso", "Por servir", "Para fabricar", "Previsto", "Mínimo", "Coste", "Valor"],
                e.Filas.Select(f => new string?[] { f.Codigo, f.Articulo, f.Familia, f.Almacen, Num(f.Fisico), f.Unidad, Num(f.Reservado), Num(f.NoServible), Num(f.Disponible), Num(f.PorRecibir), Num(f.EnFabricacion),
                    Num(f.EnTraspaso), Num(f.PorServir), Num(f.ParaFabricar), Num(f.Previsto), Num(f.Minimo), Num(f.Coste), Num(f.Valor) }));
    }

    public static InformePdf Reservas(ListaReservasDto lista, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(lista);
        ArgumentNullException.ThrowIfNull(reloj);
        return new InformePdf("Reservas de existencias", $"A {Fecha(reloj.Hoy)}",
            [Col("Reservada", 1.2f), Col("Artículo", 2.8f), Col("Almacén", 1.6f), Col("Lote", 1.2f), Cifra("Queda"), Cifra("Servido"), Col("Para", 2f), Col("Vence", 1.2f), Col("Estado", 1.2f)],
            lista.Reservas.Select(r => Celdas(Fecha(reloj.Zona.Dia(r.CreadoEn)), r.Codigo is null ? r.Articulo ?? "" : $"{r.Codigo} · {r.Articulo}", r.Ubicacion is null ? r.AlmacenNombre : $"{r.AlmacenNombre} · {r.Ubicacion}",
                r.Lote ?? "", CantidadEscrita.Con(r.Cantidad, r.Unidad), Cero(r.Servido), Para(r), Fecha(r.VenceEl), Estado(r))).ToList(), null);
    }

    public static string CsvReservas(ListaReservasDto lista, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(lista);
        ArgumentNullException.ThrowIfNull(reloj);
        return Tabla(["Reservada", "Código", "Artículo", "Almacén", "Ubicación", "Lote", "Caduca", "Queda", "Unidad", "Servido", "Sin mercancía", "De un pedido", "Referencia", "Cliente", "Vence", "Estado", "Observaciones", "Hecha por",
                "Terminada", "Terminada por"],
            lista.Reservas.Select(r => new string?[] { Fecha(reloj.Zona.Dia(r.CreadoEn)), r.Codigo, r.Articulo, r.AlmacenNombre, r.Ubicacion, r.Lote, Fecha(r.Caducidad), Num(r.Cantidad), r.Unidad, Num(r.Servido), Num(r.SinCubrir),
                r.OrigenTipo == Inventario.Dominio.ReservaStock.DePedidoVenta ? "Sí" : "No", r.Referencia, r.Cliente, Fecha(r.VenceEl), Estado(r), r.Observaciones, r.Usuario,
                r.ResueltaEn is { } fin ? Fecha(reloj.Zona.Dia(fin)) : null, r.ResueltaPorNombre }));
    }

    private static string Para(ReservaStockDto r) =>
        string.Join("\n", new[] { r.OrigenTipo == Inventario.Dominio.ReservaStock.DePedidoVenta ? $"Pedido {r.Referencia}" : r.Referencia, r.Cliente }.Where(x => !string.IsNullOrWhiteSpace(x)).Distinct());

    private static string Estado(ReservaStockDto r) => r.SinCubrir > 0m ? $"Faltan {r.SinCubrir.EnEspanol()}" : r.Estado;

    private static string Estado(RenglonExistenciasDto f) => f.Retenido ?? f.Estado switch
    {
        nameof(MotivoFuera.Caducado) => "Caducado",
        nameof(MotivoFuera.PocaVida) => "Con poca vida",
        nameof(MotivoFuera.FueraDeVentas) => "No sirve ventas",
        nameof(MotivoFuera.Retenido) => "Bloqueado",
        _ => "Servible",
    };

    private static string? Subtitulo(ExistenciasDto e) =>
        string.Join(" · ", e.Filtros.Prepend($"A {Fecha(e.Fecha)}").Concat(e.HayMas ? [$"Solo los {ConsultarExistencias.Maximo} primeros renglones; el total es de todos"] : []));

    private static string Con(decimal n, RenglonExistenciasDto f) => CantidadEscrita.Con(n, f.Unidad);

    private static string Cero(decimal n) => n == 0m ? "" : n.EnEspanol();

    private static string Euros(decimal? n) => n is { } v ? Redondeo.Formatear(v) : "";

    private static string Tabla(string[] cabecera, IEnumerable<string?[]> filas) => string.Join("\r\n", filas.Select(Fila).Prepend(Fila(cabecera))) + "\r\n";

    private static string[] Celdas(params string[] celdas) => celdas;

    private static InformePdfColumna Col(string titulo, float peso) => new(titulo, false, peso);

    private static InformePdfColumna Cifra(string titulo) => new(titulo, true);
}
