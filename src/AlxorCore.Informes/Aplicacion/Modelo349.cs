using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Gastos.Aplicacion;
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

/// <summary>
/// Resumen del <b>modelo 349</b> (declaración recapitulativa de operaciones intracomunitarias) de un
/// periodo. Un tercero es operador intracomunitario si tiene <b>NIF-IVA (VIES)</b> de otro Estado
/// miembro: el prefijo del NIF-IVA (o, si no lo lleva, el país de la ficha) no es «ES» y es de la UE.
/// <paramref name="Rectificaciones"/> son los operadores con base negativa en el periodo (abonos que
/// superan las operaciones): no van en el fichero porque se declaran como rectificación del periodo
/// en que se declaró la operación original.
/// </summary>
public sealed record Modelo349Dto(
    int Anio, int Trimestre, string Periodo, decimal BaseTotal, IReadOnlyList<Modelo349OperadorDto> Operadores,
    IReadOnlyList<Modelo349OperadorDto>? Rectificaciones = null);

/// <summary>
/// Caso de uso: calcula el modelo 349 a partir de las facturas emitidas a clientes con NIF-IVA
/// (entregas) y de los gastos de proveedores con NIF-IVA (adquisiciones), y genera su fichero
/// telemático. Ayuda para preparar la declaración con la gestoría.
/// </summary>
public sealed class GenerarModelo349
{
    public const string ClaveEntregas = "E";
    public const string ClaveAdquisiciones = "A";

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
        var todos = await OperadoresAsync(empresaId, desde, hasta, ct).ConfigureAwait(false);
        var operadores = todos.Where(o => o.BaseImponible > 0m).ToList();
        var rectificaciones = todos.Where(o => o.BaseImponible < 0m).ToList();
        var total = Redondeo.Dos(operadores.Sum(o => o.BaseImponible));
        return new Modelo349Dto(anio, trimestre, $"{trimestre}T", total, operadores, rectificaciones);
    }

    /// <summary>
    /// Genera el fichero telemático del 349; null si no hay empresa ni operadores.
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
        if (modelo.Operadores.Count == 0)
        {
            return null;
        }

        return FicheroModelo349.Generar(DeclaranteAeat.Desde(empresa.Nif, empresa.RazonSocial, empresa.Telefono), modelo, presentacion);
    }

    private async Task<List<Modelo349OperadorDto>> OperadoresAsync(Guid empresaId, DateOnly desde, DateOnly hasta, CancellationToken ct)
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

        var entregas = facturas
            .Where(f => f.Estado == "Emitida" && f.FechaDevengo >= desde && f.FechaDevengo <= hasta)
            .Select(f => (Factura: f, Operador: ClienteIntra(f)))
            .Where(x => x.Operador is not null)
            .GroupBy(x => x.Operador!.Value.NifIva!)
            .Select(g => new Modelo349OperadorDto(ClaveEntregas, g.Key, g.First().Operador!.Value.Ficha.Nombre,
                Redondeo.Dos(g.Sum(x => x.Factura.BaseImponible))));

        // Adquisiciones: gastos de proveedores que son operadores intracomunitarios.
        var proveedoresIntra = proveedores
            .Select(p => (Ficha: p, NifIva: IdentificadorAeat.OperadorIntracomunitario(p.NifIva, p.Pais)))
            .Where(x => x.NifIva is not null)
            .ToDictionary(x => x.Ficha.Id);

        var adquisiciones = gastos
            .Where(g => EstadosGasto.Computa(g.Estado) && g.Fecha >= desde && g.Fecha <= hasta
                        && g.ProveedorId is { } id && proveedoresIntra.ContainsKey(id))
            .GroupBy(g => proveedoresIntra[g.ProveedorId!.Value].NifIva!)
            .Select(g => new Modelo349OperadorDto(ClaveAdquisiciones, g.Key, proveedoresIntra[g.First().ProveedorId!.Value].Ficha.Nombre,
                Redondeo.Dos(g.Sum(x => x.BaseImponible))));

        return entregas.Concat(adquisiciones)
            .Where(o => o.BaseImponible != 0m)
            .OrderBy(o => o.Clave).ThenByDescending(o => o.BaseImponible)
            .ToList();
    }

    private static (DateOnly Desde, DateOnly Hasta) RangoTrimestre(int anio, int trimestre)
    {
        var mesInicio = ((trimestre - 1) * 3) + 1;
        var desde = new DateOnly(anio, mesInicio, 1);
        return (desde, desde.AddMonths(3).AddDays(-1));
    }
}
