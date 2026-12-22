using AlxorCore.Catalogo.Dominio;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Catalogo.Aplicacion;

/// <summary>
/// Lee los filtros por característica de la búsqueda de artículos: <c>id</c> (con cualquier valor), <c>id:valor</c> (en un
/// texto, que lo contenga) o <c>id:mínimo..máximo</c> en números y fechas, donde uno de los dos puede faltar.
/// </summary>
public sealed class LeerFiltrosCaracteristicas
{
    private const string Rango = "..";

    private readonly IRepositorioCaracteristicas _caracteristicas;
    private readonly IReloj _reloj;

    public LeerFiltrosCaracteristicas(IRepositorioCaracteristicas caracteristicas, IReloj reloj)
    {
        _caracteristicas = caracteristicas;
        _reloj = reloj;
    }

    public async Task<Resultado<IReadOnlyList<FiltroCaracteristica>>> EjecutarAsync(IReadOnlyList<string>? textos, CancellationToken ct = default)
    {
        var filtros = new List<FiltroCaracteristica>();
        var dia = ReglasCaracteristica.Hoy(_reloj);
        foreach (var texto in (textos ?? []).Where(t => !string.IsNullOrWhiteSpace(t)))
        {
            var separador = texto.IndexOf(':', StringComparison.Ordinal);
            var clave = separador < 0 ? texto : texto[..separador];
            if (!Guid.TryParse(clave.Trim(), out var id) || await _caracteristicas.ObtenerPorIdAsync(id, ct).ConfigureAwait(false) is not { } c)
            {
                return Resultado.Fallo<IReadOnlyList<FiltroCaracteristica>>(ReglasCaracteristica.NoEncontrada);
            }

            var filtro = Leer(c, separador < 0 ? "" : texto[(separador + 1)..].Trim(), dia);
            if (filtro.EsFallo)
            {
                return Resultado.Fallo<IReadOnlyList<FiltroCaracteristica>>(filtro.Error);
            }

            filtros.Add(filtro.Valor);
        }

        return Resultado.Ok<IReadOnlyList<FiltroCaracteristica>>(filtros);
    }

    private static Resultado<FiltroCaracteristica> Leer(Caracteristica c, string valor, DateOnly dia)
    {
        var filtro = new FiltroCaracteristica(c.Id, dia);
        if (valor.Length == 0)
        {
            return Resultado.Ok(filtro);
        }

        if (c.Tipo == TipoCaracteristica.Texto)
        {
            return Resultado.Ok(filtro with { Contiene = valor });
        }

        var corte = c.Tipo is TipoCaracteristica.Numero or TipoCaracteristica.Fecha ? valor.IndexOf(Rango, StringComparison.Ordinal) : -1;
        if (corte < 0)
        {
            var leido = c.LeerParaBuscar(valor);
            return leido.EsFallo ? Resultado.Fallo<FiltroCaracteristica>(leido.Error) : Resultado.Ok(filtro with { Valor = leido.Valor.Valor });
        }

        var minimo = Extremo(c, valor[..corte]);
        var maximo = Extremo(c, valor[(corte + Rango.Length)..]);
        if (minimo.EsFallo || maximo.EsFallo)
        {
            return Resultado.Fallo<FiltroCaracteristica>(minimo.EsFallo ? minimo.Error : maximo.Error);
        }

        return Resultado.Ok(c.Tipo == TipoCaracteristica.Numero
            ? filtro with { Minimo = minimo.Valor.Numero, Maximo = maximo.Valor.Numero }
            : filtro with { ValorMinimo = Vacio(minimo.Valor.Valor), ValorMaximo = Vacio(maximo.Valor.Valor) });
    }

    private static Resultado<ValorCaracteristica> Extremo(Caracteristica c, string texto) =>
        string.IsNullOrWhiteSpace(texto) ? Resultado.Ok(new ValorCaracteristica("")) : c.LeerParaBuscar(texto);

    private static string? Vacio(string valor) => valor.Length == 0 ? null : valor;
}
