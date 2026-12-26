using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Facturacion.Dominio;
using AlxorCore.Gastos.Aplicacion;
using AlxorCore.Gastos.Dominio;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Organizacion.Aplicacion.Puertos;
using AlxorCore.Terceros.Aplicacion;

namespace AlxorCore.Informes.Aplicacion;

/// <summary>
/// Un operador intracomunitario con el importe (base imponible) de las operaciones del periodo y su
/// clave: <b>E</b> entregas intracomunitarias de bienes (ventas del declarante) · <b>A</b>
/// adquisiciones intracomunitarias (compras del declarante).
/// </summary>
public sealed record Modelo349OperadorDto(string Clave, string NifIva, string Nombre, decimal BaseImponible);

/// <summary>Lo que se corrige en este periodo de lo que se declaró de un operador en uno anterior.</summary>
/// <param name="Ejercicio">El de la declaración que se corrige.</param>
/// <param name="Periodo">El de la declaración que se corrige: de «1T» a «4T».</param>
/// <param name="BaseRectificada">Todo lo de ese operador en aquel periodo, ya corregido.</param>
/// <param name="BaseAnterior">Lo que se había declarado de él.</param>
public sealed record Modelo349RectificacionDto(string Clave, string NifIva, string Nombre, int Ejercicio, string Periodo, decimal BaseRectificada, decimal BaseAnterior);

/// <summary>
/// Resumen del <b>modelo 349</b> (declaración recapitulativa de operaciones intracomunitarias) de un
/// periodo. Un tercero es operador intracomunitario si tiene <b>NIF-IVA (VIES)</b> de otro Estado
/// miembro: el prefijo del NIF-IVA (o, si no lo lleva, el país de la ficha) no es «ES» y es de la UE.
/// </summary>
/// <param name="Rectificaciones">Las rectificativas de facturas que se declararon en otro periodo. Van en el fichero en sus propios registros.</param>
/// <param name="Negativos">
/// Los operadores con base negativa en el periodo por abonos que no dicen qué factura corrigen: no van en el fichero, porque hay que
/// declararlos como rectificación del periodo en que se declaró la operación.
/// </param>
public sealed record Modelo349Dto(
    int Anio, int Trimestre, string Periodo, decimal BaseTotal, IReadOnlyList<Modelo349OperadorDto> Operadores,
    IReadOnlyList<Modelo349RectificacionDto>? Rectificaciones = null, IReadOnlyList<Modelo349OperadorDto>? Negativos = null);

/// <summary>
/// Caso de uso: calcula el modelo 349 a partir de las facturas emitidas a clientes con NIF-IVA
/// (entregas) y de los gastos de proveedores con NIF-IVA (adquisiciones), y genera su fichero
/// telemático. Ayuda para preparar la declaración con la gestoría.
/// </summary>
public sealed class GenerarModelo349
{
    public const string ClaveEntregas = "E";
    public const string ClaveAdquisiciones = "A";
    public const string ClaveServiciosAdquiridos = "I";

    private readonly IConsultaFacturas _facturas;
    private readonly IConsultaGastos _gastos;
    private readonly IConsultaClientes _clientes;
    private readonly IConsultaProveedores _proveedores;
    private readonly IConsultaEmpresas _empresas;

    public GenerarModelo349(IConsultaFacturas facturas, IConsultaGastos gastos, IConsultaClientes clientes,
        IConsultaProveedores proveedores, IConsultaEmpresas empresas)
    {
        _facturas = facturas;
        _gastos = gastos;
        _clientes = clientes;
        _proveedores = proveedores;
        _empresas = empresas;
    }

    public async Task<Modelo349Dto> EjecutarAsync(Guid empresaId, int anio, int trimestre, CancellationToken ct = default)
    {
        var (desde, hasta) = RangoTrimestre(anio, trimestre);
        var (todos, rectificaciones) = await OperadoresAsync(empresaId, desde, hasta, ct).ConfigureAwait(false);
        var operadores = todos.Where(o => o.BaseImponible > 0m).ToList();
        var total = Redondeo.Dos(operadores.Sum(o => o.BaseImponible));
        return new Modelo349Dto(anio, trimestre, $"{trimestre}T", total, operadores, rectificaciones, todos.Where(o => o.BaseImponible < 0m).ToList());
    }

    /// <summary>
    /// Genera el fichero telemático del 349; null si no hay empresa o no hay nada que declarar.
    /// <paramref name="presentacion"/> lleva el nº de justificante, la declaración que se sustituye y
    /// la persona de contacto (null = justificante por defecto).
    /// </summary>
    public async Task<byte[]?> FicheroAsync(
        Guid empresaId, int anio, int trimestre, PresentacionAeat? presentacion = null, CancellationToken ct = default)
    {
        var empresa = await _empresas.ObtenerAsync(empresaId, ct).ConfigureAwait(false);
        if (empresa is null)
        {
            return null;
        }

        var modelo = await EjecutarAsync(empresaId, anio, trimestre, ct).ConfigureAwait(false);
        if (modelo is { Operadores.Count: 0, Rectificaciones: null or { Count: 0 } })
        {
            return null;
        }

        return FicheroModelo349.Generar(DeclaranteAeat.Desde(empresa.Nif, empresa.RazonSocial, empresa.Telefono), modelo, presentacion);
    }

    private async Task<(List<Modelo349OperadorDto> Operadores, List<Modelo349RectificacionDto> Rectificaciones)> OperadoresAsync(Guid empresaId, DateOnly desde, DateOnly hasta, CancellationToken ct)
    {
        var facturas = await _facturas.ListarAsync(empresaId, ct).ConfigureAwait(false);
        var gastos = await _gastos.ListarAsync(empresaId, ct).ConfigureAwait(false);
        var clientes = await _clientes.ListarAsync(empresaId, true, ct: ct).ConfigureAwait(false);
        var proveedores = await _proveedores.ListarAsync(empresaId, true, ct: ct).ConfigureAwait(false);

        // Entregas: facturas emitidas a clientes que son operadores intracomunitarios. La ficha se
        // busca por id y, si no, por el NIF congelado en la factura.
        var clientesIntra = clientes
            .Select(c => (Ficha: c, NifIva: IdentificadorAeat.OperadorIntracomunitario(c.NifIva, c.Pais)))
            .Where(x => x.NifIva is not null)
            .ToList();
        var intraPorId = clientesIntra.ToDictionary(x => x.Ficha.Id);
        var intraPorNif = clientesIntra
            .SelectMany(x => IdentificadorAeat.Numeros(x.Ficha).Select(nif => (Nif: nif, Cliente: x)))
            .GroupBy(x => x.Nif)
            .ToDictionary(g => g.Key, g => g.First().Cliente);

        (ClienteDto Ficha, string? NifIva)? ClienteIntra(FacturaResumen f) =>
            f.ClienteId is { } id && intraPorId.TryGetValue(id, out var porId) ? porId
            : f.ClienteNif is { Length: > 0 } nif && intraPorNif.TryGetValue(IdentificadorAeat.Nif(nif), out var porNif) ? porNif
            : null;

        // Lo de cada factura, con el trimestre en que se declaró la operación: el de la primera, si es una rectificativa.
        Dictionary<Guid, FacturaResumen> porId = facturas.ToDictionary(f => f.Id);
        DateOnly DeLaOperacion(FacturaResumen f)
        {
            var vistas = new HashSet<Guid>();
            while (f.SustituyeA is { } id && vistas.Add(f.Id) && porId.GetValueOrDefault(id) is { } anterior)
            {
                f = anterior;
            }

            return f.FechaDevengo;
        }

        // Una rectificativa que solo lleva lo que cambia puede corregir facturas de varios trimestres: a cada uno, lo suyo.
        IEnumerable<((int Anio, int Trimestre) DeQue, decimal Base)> PorTrimestre(FacturaResumen f) => f.SustituyeA is null && f.Rectificadas.Count > 0
            ? f.Rectificadas.Select(r => (Trimestre(porId.GetValueOrDefault(r.Id) is { } original ? DeLaOperacion(original) : r.FechaDevengo), r.Cambia?.Base ?? 0m))
            : [(Trimestre(DeLaOperacion(f)), f.BaseImponible)];

        var ventas = EfectoDeFacturas.DeVentas(facturas)
            .Where(f => f.FechaDevengo <= hasta)
            .Select(f => (Factura: f, Operador: ClienteIntra(f)))
            .Where(x => x.Operador is not null)
            .SelectMany(x => PorTrimestre(x.Factura).Select(p => (x.Factura.FechaDevengo, p.Base, NifIva: x.Operador!.Value.NifIva!, x.Operador!.Value.Ficha.Nombre, p.DeQue)))
            .ToList();
        var (entregas, rectificadas) = Declarar(ClaveEntregas, ventas.ConvertAll(v => new Operacion(v.FechaDevengo, v.Base, v.NifIva, v.Nombre, v.DeQue)), desde);

        // Adquisiciones a proveedores que son operadores intracomunitarios. Si el proveedor cobra IVA español, no lo es.
        var proveedoresIntra = proveedores
            .Select(p => (Ficha: p, NifIva: IdentificadorAeat.OperadorIntracomunitario(p.NifIva, p.Pais)))
            .Where(x => x.NifIva is not null)
            .ToDictionary(x => x.Ficha.Id);

        // Las rectificativas del proveedor corrigen el trimestre en que se declaró su factura: a cada una, lo suyo. Si no se sabe cuál es, cuenta en este.
        Dictionary<Guid, GastoDto> compras = gastos.Where(g => EstadosGasto.Computa(g.Estado)).ToDictionary(g => g.Id);
        DateOnly DeLaCompra(GastoDto g)
        {
            var vistas = new HashSet<Guid>();
            while (vistas.Add(g.Id) && g.Rectificacion?.Facturas is [{ FacturaId: { } id }, ..] && compras.GetValueOrDefault(id) is { } anterior)
            {
                g = anterior;
            }

            return g.Fecha;
        }

        IEnumerable<((int Anio, int Trimestre) DeQue, decimal Base)> CompraPorTrimestre(GastoDto g, decimal suma)
        {
            if (g.Rectificacion is not { Facturas.Count: > 0 } r)
            {
                return [(Trimestre(g.Fecha), suma)];
            }

            var cambian = r.Facturas.Select(f => f.Cambia).ToList();
            return r.Facturas.Select((f, i) => (
                Trimestre(f.FacturaId is { } id && compras.GetValueOrDefault(id) is { } original ? DeLaCompra(original) : f.FechaRegistro ?? f.Fecha), Redondeo.Parte(suma, cambian, i)));
        }

        List<Operacion> DeCompra(bool servicios) => compras.Values
            .Where(g => g.Fecha <= hasta && g.ProveedorId is { } id && proveedoresIntra.ContainsKey(id))
            .Select(g => (Gasto: g, Suyo: g.PorImpuesto().Where(d => d.Operacion is OperacionCompra.Intracomunitaria or OperacionCompra.Exenta && d.Servicio == servicios).Sum(d => d.Base)))
            .Where(x => x.Suyo != 0m)
            .SelectMany(x => CompraPorTrimestre(x.Gasto, x.Suyo)
                .Select(p => new Operacion(x.Gasto.Fecha, p.Base, proveedoresIntra[x.Gasto.ProveedorId!.Value].NifIva!, proveedoresIntra[x.Gasto.ProveedorId!.Value].Ficha.Nombre, p.DeQue)))
            .ToList();
        var (compradas, comprasRectificadas) = Declarar(ClaveAdquisiciones, DeCompra(servicios: false), desde);
        var (servicios, serviciosRectificados) = Declarar(ClaveServiciosAdquiridos, DeCompra(servicios: true), desde);

        var operadores = entregas.Concat(compradas).Concat(servicios)
            .Where(o => o.BaseImponible != 0m)
            .OrderBy(o => o.Clave).ThenByDescending(o => o.BaseImponible)
            .ToList();
        return (operadores, [.. rectificadas, .. comprasRectificadas, .. serviciosRectificados]);
    }

    /// <summary>Lo de una factura que corresponde a un trimestre.</summary>
    /// <param name="Fecha">Cuándo se declara.</param>
    /// <param name="DeQue">El trimestre de la operación, que en una rectificativa puede ser otro.</param>
    private sealed record Operacion(DateOnly Fecha, decimal Base, string NifIva, string Nombre, (int Anio, int Trimestre) DeQue);

    /// <summary>
    /// Lo de cada operador en el periodo que empieza en <paramref name="desde"/>. Lo que corrige otro se declara diciendo cuánto era todo lo del operador en él y cuánto es
    /// ahora, contando lo que ya se hubiera corregido.
    /// </summary>
    private static (List<Modelo349OperadorDto> Operadores, List<Modelo349RectificacionDto> Rectificaciones) Declarar(string clave, List<Operacion> operaciones, DateOnly desde)
    {
        var este = Trimestre(desde);
        var delPeriodo = operaciones.Where(v => v.Fecha >= desde).ToLookup(v => v.DeQue == este);
        var suyas = delPeriodo[true].GroupBy(v => v.NifIva)
            .Select(g => new Modelo349OperadorDto(clave, g.Key, g.First().Nombre, Redondeo.Dos(g.Sum(v => v.Base)))).ToList();
        var corregidas = delPeriodo[false].GroupBy(v => (v.NifIva, v.DeQue))
            .Select(g =>
            {
                var antes = Redondeo.Dos(operaciones.Where(v => v.NifIva == g.Key.NifIva && v.DeQue == g.Key.DeQue && v.Fecha < desde).Sum(v => v.Base));
                return new Modelo349RectificacionDto(clave, g.Key.NifIva, g.First().Nombre, g.Key.DeQue.Anio, $"{g.Key.DeQue.Trimestre}T", Redondeo.Dos(antes + g.Sum(v => v.Base)), antes);
            })
            .Where(r => r.BaseRectificada != r.BaseAnterior)
            .OrderBy(r => r.Ejercicio).ThenBy(r => r.Periodo, StringComparer.Ordinal).ThenBy(r => r.NifIva, StringComparer.Ordinal)
            .ToList();
        return (suyas, corregidas);
    }

    private static (int Anio, int Trimestre) Trimestre(DateOnly fecha) => (fecha.Year, DevengoIva.Trimestre(fecha));

    private static (DateOnly Desde, DateOnly Hasta) RangoTrimestre(int anio, int trimestre)
    {
        var mesInicio = ((trimestre - 1) * 3) + 1;
        var desde = new DateOnly(anio, mesInicio, 1);
        return (desde, desde.AddMonths(3).AddDays(-1));
    }
}
