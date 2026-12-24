using System.Text;
using AlxorCore.Catalogo.Aplicacion;
using AlxorCore.Catalogo.Dominio;
using AlxorCore.Documentos.Aplicacion;
using AlxorCore.Nucleo.Tiempo;
using static AlxorCore.Informes.Aplicacion.FormatoPrecios;

namespace AlxorCore.Informes.Aplicacion;

// ---------------------------------------------------------------------------
// Informe de códigos de barras (A8c): los de cada artículo y de cada caja, los que faltan y los que hay que revisar.
// ---------------------------------------------------------------------------

/// <summary>Qué códigos interesan.</summary>
public enum SituacionCodigoBarras
{
    Todos,

    /// <summary>Artículos cuya unidad no tiene ninguno.</summary>
    SinCodigo,

    /// <summary>Los de una caja, un palé u otra unidad que no es la del artículo.</summary>
    Cajas,

    /// <summary>Otras unidades del artículo sin código.</summary>
    CajasSinCodigo,

    /// <summary>Los que ha puesto la empresa: no son un EAN, un UPC ni un DUN-14.</summary>
    Propios,

    /// <summary>Tienen las cifras de un EAN, un UPC o un DUN-14 pero su dígito de control no cuadra.</summary>
    Revisar,
}

/// <param name="FamiliaId">Con sus subfamilias. <see cref="Guid.Empty"/> = los que no tienen familia.</param>
public sealed record FiltroCodigosBarras(string? Texto = null, Guid? FamiliaId = null, Guid? MarcaId = null, SituacionCodigoBarras Situacion = SituacionCodigoBarras.Todos, bool IncluirInactivos = false);

/// <summary>Un código de barras de un artículo, o la falta de él.</summary>
/// <param name="Unidad">La que lo lleva.</param>
/// <param name="Factor">Cuántas unidades del artículo lleva.</param>
/// <param name="Codigo">Null = no tiene.</param>
/// <param name="Revisar">Parece un EAN, un UPC o un DUN-14 y su dígito de control no cuadra.</param>
public sealed record CodigoBarrasListaDto(Guid ProductoId, string? Referencia, string Articulo, bool Activo, string? Familia, string? Marca, string Unidad, string UnidadBase, decimal Factor, string? Codigo,
    TipoCodigoBarras? Tipo, bool Principal, bool Revisar);

/// <summary>Cuántos hay de cada situación entre los que cumplen los demás filtros.</summary>
/// <param name="Articulos">Artículos que se venden o se compran; de uno con variantes, sus variantes.</param>
public sealed record ResumenCodigosBarrasDto(int Articulos, int Codigos, int SinCodigo, int Cajas, int CajasSinCodigo, int Propios, int Revisar);

public sealed record CodigosBarrasDto(DateOnly Dia, SituacionCodigoBarras Situacion, IReadOnlyList<string> Filtros, IReadOnlyList<CodigoBarrasListaDto> Codigos, ResumenCodigosBarrasDto Resumen);

/// <summary>Prepara el informe de códigos de barras.</summary>
public sealed class ConsultarCodigosBarras(IConsultaProductos productos, IConsultaFamilias familias, IReloj reloj)
{
    /// <param name="actividades">Las de los artículos que puede ver el usuario. Null = todos.</param>
    public async Task<CodigosBarrasDto> EjecutarAsync(Guid grupoId, FiltroCodigosBarras f, IReadOnlyCollection<Guid>? actividades = null, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(f);
        var todas = await familias.ListarAsync(ct).ConfigureAwait(false);
        var rutas = todas.ToDictionary(x => x.Id, x => x.RutaCompleta);
        var subfamilias = f.FamiliaId is { } fam && fam != Guid.Empty ? ConSubfamilias(fam, todas) : null;
        var texto = string.IsNullOrWhiteSpace(f.Texto) ? null : Plano(f.Texto);
        // Un código se busca igual lo hayan escrito con espacios o sin ellos.
        var cifras = texto is null ? null : CodigosBarras.Limpiar(texto);
        bool Tiene(ProductoDto a) => texto is null || new[] { a.Nombre, a.Referencia, a.Variante, a.Marca }.Any(t => t is not null && Plano(t).Contains(texto, StringComparison.Ordinal))
            || (a.CodigosBarras ?? []).Any(c => Plano(c.Codigo).Contains(cifras!, StringComparison.Ordinal));
        var articulos = (await productos.ListarAsync(grupoId, f.IncluirInactivos, actividades, ct).ConfigureAwait(false))
            .Where(a => (f.MarcaId is null || a.MarcaId == f.MarcaId) && (f.FamiliaId is null || (subfamilias is null ? a.FamiliaId is null : a.FamiliaId is { } id && subfamilias.Contains(id))) && Tiene(a))
            // De un artículo con variantes se etiquetan las variantes, y a un servicio no le hace falta: solo cuentan si lo tienen.
            .Where(a => (!a.EsPlantilla && a.Clase != ClaseArticulo.Servicio) || a.CodigosBarras is { Count: > 0 }).ToList();
        var filas = articulos.OrderBy(a => Plano(a.Nombre), StringComparer.Ordinal).ThenBy(a => a.Referencia, StringComparer.OrdinalIgnoreCase)
            .SelectMany(a => Filas(a, a.FamiliaId is { } suya ? rutas.GetValueOrDefault(suya) ?? a.Familia : null)).ToList();

        static bool EsBase(CodigoBarrasListaDto c) => string.Equals(c.Unidad, c.UnidadBase, StringComparison.OrdinalIgnoreCase);
        static bool Es(CodigoBarrasListaDto c, SituacionCodigoBarras s) => s switch
        {
            SituacionCodigoBarras.SinCodigo => c.Codigo is null && EsBase(c),
            SituacionCodigoBarras.Cajas => c.Codigo is not null && !EsBase(c),
            SituacionCodigoBarras.CajasSinCodigo => c.Codigo is null && !EsBase(c),
            SituacionCodigoBarras.Propios => c.Tipo == TipoCodigoBarras.Interno,
            SituacionCodigoBarras.Revisar => c.Revisar,
            _ => c.Codigo is not null || EsBase(c),
        };
        int Cuantos(SituacionCodigoBarras s) => filas.Count(c => Es(c, s));
        List<string> filtros = [];
        if (f.FamiliaId is { } de)
        {
            filtros.Add(de == Guid.Empty ? SinFamilia : $"Familia: {rutas.GetValueOrDefault(de) ?? "?"}");
        }

        if (f.MarcaId is not null)
        {
            filtros.Add($"Marca: {articulos.FirstOrDefault()?.Marca ?? "?"}");
        }

        if (texto is not null)
        {
            filtros.Add($"Contiene: {f.Texto!.Trim()}");
        }

        return new CodigosBarrasDto(reloj.Hoy, f.Situacion, filtros, filas.Where(c => Es(c, f.Situacion)).ToList(),
            new ResumenCodigosBarrasDto(articulos.Count, filas.Count(c => c.Codigo is not null), Cuantos(SituacionCodigoBarras.SinCodigo), Cuantos(SituacionCodigoBarras.Cajas),
                Cuantos(SituacionCodigoBarras.CajasSinCodigo), Cuantos(SituacionCodigoBarras.Propios), Cuantos(SituacionCodigoBarras.Revisar)));
    }

    private static IEnumerable<CodigoBarrasListaDto> Filas(ProductoDto a, string? familia)
    {
        var nombre = ConVariante(a);
        CodigoBarrasListaDto Fila(string unidad, decimal factor, CodigoBarrasDto? c) => new(a.Id, a.Referencia, nombre, a.Activo, familia, a.Marca, unidad, a.Unidad, factor, c?.Codigo, c?.Tipo, c?.Principal ?? false,
            c is { Tipo: TipoCodigoBarras.Interno } && c.Codigo.Length is 8 or 12 or 13 or 14 && c.Codigo.All(char.IsAsciiDigit) && !CodigosBarras.EsGtin(c.Codigo));
        var codigos = a.CodigosBarras ?? [];
        foreach (var (unidad, factor) in (a.Unidades ?? []).Select(u => (u.Unidad, u.Factor)).Prepend((a.Unidad, 1m)))
        {
            var suyos = codigos.Where(c => string.Equals(c.Unidad ?? a.Unidad, unidad, StringComparison.OrdinalIgnoreCase)).ToList();
            if (suyos.Count == 0)
            {
                if (!a.EsPlantilla)
                {
                    yield return Fila(unidad, factor, null);
                }

                continue;
            }

            foreach (var c in suyos)
            {
                yield return Fila(unidad, factor, c);
            }
        }
    }
}

/// <summary>El informe de códigos de barras en papel y en hoja de cálculo.</summary>
public static class ImpresoCodigosBarras
{
    public static InformePdf Pdf(CodigosBarrasDto datos)
    {
        ArgumentNullException.ThrowIfNull(datos);
        // Quien pide los que no tienen código no necesita una columna vacía.
        var conCodigo = datos.Situacion is not (SituacionCodigoBarras.SinCodigo or SituacionCodigoBarras.CajasSinCodigo);
        List<InformePdfColumna> columnas = [new("Código", false, 1f), new("Artículo", false, 3f), new("Familia", false, 1.8f), new("Unidad", false, 1.2f)];
        if (conCodigo)
        {
            columnas.AddRange([new("Código de barras", false, 1.6f), new("Tipo", false, 1.2f)]);
        }

        var filas = datos.Codigos.Select(c =>
        {
            List<string> fila = [c.Referencia ?? "", c.Articulo, c.Familia ?? "", EnUnidad(c)];
            if (conCodigo)
            {
                fila.AddRange([c.Codigo ?? "Sin código", Tipo(c) + (c.Revisar ? " · revisar" : "")]);
            }

            return (IReadOnlyList<string>)fila;
        }).ToList();
        var titulo = datos.Situacion switch
        {
            SituacionCodigoBarras.SinCodigo => "ARTÍCULOS SIN CÓDIGO DE BARRAS",
            SituacionCodigoBarras.CajasSinCodigo => "CAJAS SIN CÓDIGO DE BARRAS",
            SituacionCodigoBarras.Cajas => "CÓDIGOS DE BARRAS DE LAS CAJAS",
            SituacionCodigoBarras.Propios => "CÓDIGOS DE BARRAS PROPIOS",
            SituacionCodigoBarras.Revisar => "CÓDIGOS DE BARRAS POR REVISAR",
            _ => "CÓDIGOS DE BARRAS",
        };
        return new InformePdf(titulo, string.Join(" · ", new[] { $"El {Fecha(datos.Dia)}" }.Concat(datos.Filtros)), columnas, filas, null, null, Vertical: true);
    }

    public static string Csv(CodigosBarrasDto datos)
    {
        ArgumentNullException.ThrowIfNull(datos);
        var sb = new StringBuilder(Fila(["Código", "Artículo", "Familia", "Marca", "Unidad", "Unidades de contenido", "Código de barras", "Tipo", "Principal", "Revisar"])).Append('\n');
        foreach (var c in datos.Codigos)
        {
            sb.Append(Fila([c.Referencia, c.Articulo, c.Familia, c.Marca, c.Unidad, Num(c.Factor), c.Codigo, Tipo(c), c.Principal ? "Sí" : "", c.Revisar ? "Sí" : ""])).Append('\n');
        }

        return sb.ToString();
    }

    private static string EnUnidad(CodigoBarrasListaDto c) => c.Unidad == c.UnidadBase ? c.Unidad : $"{c.Unidad} de {Cantidad(c.Factor)} {c.UnidadBase}";

    private static string Tipo(CodigoBarrasListaDto c) => c.Tipo switch { null => "", TipoCodigoBarras.Interno => "Propio", { } t => CodigosBarras.Nombre(t) };
}
