using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Gastos.Aplicacion;
using AlxorCore.Gastos.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Organizacion.Aplicacion.Puertos;
using AlxorCore.Terceros.Aplicacion;

namespace AlxorCore.Informes.Aplicacion;

/// <summary>
/// Resumen del <b>modelo 390</b> (declaración-resumen anual del IVA): es la suma de los cuatro
/// trimestres del modelo 303 del ejercicio. IVA devengado (repercutido en las facturas emitidas del
/// año) menos lo deducible: el IVA soportado en los gastos del año y, aparte, las compensaciones del REAGP.
/// </summary>
/// <param name="IvaDeducibleBase">Base de los gastos del año con IVA (sin las compras con compensación).</param>
/// <param name="IvaDeducibleCuota">IVA soportado de esos gastos.</param>
/// <param name="Resultado">El total devengado menos el total a deducir, más el IVA a la importación diferido.</param>
/// <param name="ComprasReagpBase">Casilla 60: importe de las compras a agricultores del REAGP que originan las compensaciones.</param>
/// <param name="CompensacionesReagp">Casilla 61: compensaciones satisfechas en el año (sin prorrata: la empresa deduce el 100 %).</param>
public sealed record Modelo390Dto(
    int Anio,
    decimal IvaDevengadoBase, decimal IvaDevengadoCuota,
    decimal IvaDeducibleBase, decimal IvaDeducibleCuota,
    decimal Resultado,
    decimal ComprasReagpBase = 0m, decimal CompensacionesReagp = 0m)
{
    /// <summary>Total devengado: el de las ventas más el que autoliquida la empresa en sus compras.</summary>
    public decimal TotalDevengado => IvaDevengadoCuota + IntracomunitariaCuota + InversionCuota + ComprasRectificadasCuota;

    /// <summary>Total a deducir: IVA soportado en operaciones interiores, importaciones e intracomunitarias más compensaciones del REAGP.</summary>
    public decimal TotalADeducir => IvaDeducibleCuota + ImportacionCuota + IntracomunitariaDeducibleCuota + CompensacionesReagp + DeduccionesRectificadasCuota;

    /// <summary>Lo que se deduce del IVA a la importación.</summary>
    public decimal ImportacionBase { get; init; }

    public decimal ImportacionCuota { get; init; }

    /// <summary>IVA a la importación liquidado por la aduana que se ingresa con las autoliquidaciones: se suma al resultado.</summary>
    public decimal ImportacionDiferida { get; init; }

    /// <summary>Lo que ponen o quitan las rectificativas, que está en lo devengado y se declara aparte: casilla 29 (modificación de bases).</summary>
    public decimal RectificativasBase { get; init; }

    /// <summary>La cuota de esas rectificativas: casilla 30.</summary>
    public decimal RectificativasCuota { get; init; }

    /// <summary>Lo que autoliquida la empresa por sus adquisiciones intracomunitarias del año.</summary>
    public decimal IntracomunitariaBase { get; init; }

    public decimal IntracomunitariaCuota { get; init; }

    /// <summary>Lo que autoliquida por otras operaciones con inversión del sujeto pasivo.</summary>
    public decimal InversionBase { get; init; }

    public decimal InversionCuota { get; init; }

    /// <summary>Lo que se deduce de las adquisiciones intracomunitarias.</summary>
    public decimal IntracomunitariaDeducibleBase { get; init; }

    public decimal IntracomunitariaDeducibleCuota { get; init; }

    /// <summary>Lo que las rectificativas de proveedores cambian de la base que autoliquidó la empresa. Suma en la casilla 29 con las de ventas.</summary>
    public decimal ComprasRectificadasBase { get; init; }

    /// <summary>La cuota de esa base. Suma en la casilla 30 con las de ventas.</summary>
    public decimal ComprasRectificadasCuota { get; init; }

    /// <summary>Lo que las rectificativas de proveedores cambian de lo deducido: casilla 639 (rectificación de deducciones).</summary>
    public decimal DeduccionesRectificadasBase { get; init; }

    /// <summary>Casilla 62.</summary>
    public decimal DeduccionesRectificadasCuota { get; init; }
}

/// <summary>
/// Un tercero (cliente o proveedor) con su volumen de operaciones del año para el modelo 347.
/// <paramref name="ClaveOperacion"/> es la clave AEAT (B = ventas/entregas del declarante;
/// A = compras/adquisiciones) y T1–T4 el desglose por trimestre. Los importes son el total de las
/// facturas: base, IVA y recargo de equivalencia. <paramref name="CodigoProvincia"/> es el código de
/// la provincia del domicilio (del código postal o del nombre de la provincia de la ficha); «99» si
/// no se ha podido resolver, y entonces hay que completar la ficha antes de presentar.
/// </summary>
public sealed record Modelo347LineaDto(
    string Clave, string Nombre, string? Nif, string Sentido, string ClaveOperacion,
    decimal ImporteAnual, decimal T1, decimal T2, decimal T3, decimal T4,
    string CodigoProvincia = ProvinciasAeat.NoResidenteODesconocida);

/// <summary>
/// Resumen del <b>modelo 347</b> (declaración anual de operaciones con terceros): relación de
/// clientes y proveedores con los que el volumen de operaciones del año (IVA incluido) ha superado
/// el umbral legal de <b>3.005,06 €</b>.
///
/// <para>Quedan fuera, porque se declaran en otros modelos (art. 33.2 del RD 1065/2007): los
/// documentos con retención de IRPF (190/180) y las operaciones con terceros de fuera de España
/// (349 si son de la UE con NIF-IVA; exportaciones e importaciones en otro caso).
/// <paramref name="DocumentosConRetencion"/> y <paramref name="DocumentosExtranjero"/> cuentan los
/// documentos excluidos por cada motivo.</para>
///
/// <para>También quedan fuera las facturas de los clientes y los gastos de los proveedores marcados en
/// su ficha como «excluir del modelo 347» (p. ej. operaciones que la gestoría declara por otra vía); las
/// cuenta <paramref name="DocumentosExcluidosFicha"/>.</para>
/// </summary>
public sealed record Modelo347Dto(
    int Anio, decimal Umbral,
    IReadOnlyList<Modelo347LineaDto> Clientes,
    IReadOnlyList<Modelo347LineaDto> Proveedores,
    int DocumentosConRetencion = 0,
    int DocumentosExtranjero = 0,
    int DocumentosExcluidosFicha = 0);

/// <summary>
/// Declaraciones anuales de una empresa: modelo 390 (IVA), modelo 347 (operaciones con terceros) y, si ha habido
/// operaciones con IGIC, <paramref name="Igic"/> (resumen anual, modelo 425 de Canarias).
/// </summary>
public sealed record DeclaracionAnualDto(Modelo390Dto Modelo390, Modelo347Dto Modelo347, ResumenIgicDto? Igic = null);

/// <summary>
/// Caso de uso: calcula las declaraciones anuales (390 y 347) a partir de las facturas emitidas, los
/// gastos y los datos de los proveedores. Es una <b>ayuda informativa</b> para preparar la
/// declaración con la gestoría, no un envío oficial a la AEAT.
/// </summary>
public sealed class GenerarDeclaracionAnual
{
    /// <summary>Umbral legal del modelo 347: 3.005,06 € (IVA incluido) de volumen anual con un tercero.</summary>
    public const decimal Umbral347 = 3005.06m;

    private readonly IConsultaFacturas _facturas;
    private readonly IConsultaGastos _gastos;
    private readonly IConsultaClientes _clientes;
    private readonly IConsultaProveedores _proveedores;
    private readonly IConsultaEmpresas _empresas;
    private readonly IConsultaUsoIva? _usoIva;

    public GenerarDeclaracionAnual(
        IConsultaFacturas facturas, IConsultaGastos gastos, IConsultaClientes clientes, IConsultaProveedores proveedores, IConsultaEmpresas empresas,
        IConsultaUsoIva? usoIva = null)
    {
        _facturas = facturas;
        _gastos = gastos;
        _clientes = clientes;
        _proveedores = proveedores;
        _empresas = empresas;
        _usoIva = usoIva;
    }

    /// <summary>
    /// Genera el fichero telemático oficial del modelo 347 del ejercicio (bytes ISO-8859-1). Solo
    /// incluye los terceros con NIF que superan el umbral. Devuelve null si no hay empresa ni nada
    /// que declarar. <paramref name="presentacion"/> lleva el nº de justificante, la declaración que
    /// se sustituye y la persona de contacto (null = justificante por defecto).
    /// </summary>
    public async Task<byte[]?> FicheroModelo347Async(
        Guid empresaId, int anio, PresentacionAeat? presentacion = null, CancellationToken ct = default)
    {
        var empresa = await _empresas.ObtenerAsync(empresaId, ct).ConfigureAwait(false);
        if (empresa is null)
        {
            return null;
        }

        var decl = await EjecutarAsync(empresaId, anio, ct).ConfigureAwait(false);
        var lineas = decl.Modelo347.Clientes.Concat(decl.Modelo347.Proveedores)
            .Where(l => l.Nif is { Length: > 0 })
            .ToList();
        if (lineas.Count == 0)
        {
            return null;
        }

        return FicheroModelo347.Generar(DeclaranteAeat.Desde(empresa.Nif, empresa.RazonSocial, empresa.Telefono), anio, lineas, presentacion);
    }

    public async Task<DeclaracionAnualDto> EjecutarAsync(Guid empresaId, int anio, CancellationToken ct = default)
    {
        var desde = new DateOnly(anio, 1, 1);
        var hasta = new DateOnly(anio, 12, 31);

        var facturas = await _facturas.ListarAsync(empresaId, ct).ConfigureAwait(false);
        var gastos = await _gastos.ListarAsync(empresaId, ct).ConfigureAwait(false);
        var clientes = await _clientes.ListarAsync(empresaId, true, ct: ct).ConfigureAwait(false);
        var proveedores = await _proveedores.ListarAsync(empresaId, true, ct: ct).ConfigureAwait(false);

        // Aquellas cuyo impuesto se devenga en el ejercicio. Una que se rectifica en otro sigue en el suyo, y la rectificativa va en el de ella por la diferencia.
        var emitidas = EfectoDeFacturas.Calcular(facturas)
            .Where(f => f.FechaDevengo >= desde && f.FechaDevengo <= hasta)
            .ToList();
        var gastosAnio = gastos.Where(g => EstadosGasto.Computa(g.Estado) && g.Fecha >= desde && g.Fecha <= hasta).ToList();

        var compensaciones = await CompensacionesReagp.CargarAsync(empresaId, _usoIva, ct).ConfigureAwait(false);

        return new DeclaracionAnualDto(
            Calcular390(anio, emitidas, gastosAnio, compensaciones),
            // Lo que se modifica por el concurso del cliente rebaja lo suyo (Reglamento de aplicación de los tributos, art. 34.4). De lo incobrable no dice nada.
            // Un ticket que se cambió por una factura cuenta con quien la tiene.
            Calcular347(anio, EfectoDeFacturas.ANombreDeSuFactura(emitidas.Where(f => f.CodigoTipo != nameof(Facturacion.Dominio.TipoRectificativa.R3))), gastosAnio, clientes, proveedores),
            ImpuestoIndirecto.Resumir(desde, hasta, emitidas, gastosAnio));
    }

    private static Modelo390Dto Calcular390(int anio, IReadOnlyList<FacturaResumen> facturas, IReadOnlyList<GastoDto> gastos, CompensacionesReagp compensaciones)
    {
        var compras = IvaDeCompras.Sumar(gastos, compensaciones);
        var devBase = Redondeo.Dos(facturas.Sum(f => f.BaseSinIgic));
        var devCuota = Redondeo.Dos(facturas.Sum(f => f.CuotaSinIgic));
        return new Modelo390Dto(anio, devBase, devCuota, compras.InteriorBase, compras.InteriorCuota, Redondeo.Dos(devCuota + compras.Devengado - compras.Deducible + compras.ImportacionDiferida), compras.ReagpBase, compras.ReagpCompensacion)
        {
            RectificativasBase = Redondeo.Dos(facturas.Where(f => f.EsRectificativa).Sum(f => f.BaseSinIgic)),
            RectificativasCuota = Redondeo.Dos(facturas.Where(f => f.EsRectificativa).Sum(f => f.CuotaSinIgic)),
            IntracomunitariaBase = compras.IntracomunitariaBase, IntracomunitariaCuota = compras.IntracomunitariaCuota,
            ImportacionBase = compras.ImportacionBase, ImportacionCuota = compras.ImportacionCuota, ImportacionDiferida = compras.ImportacionDiferida,
            InversionBase = compras.InversionBase, InversionCuota = compras.InversionCuota,
            IntracomunitariaDeducibleBase = compras.IntracomunitariaDeducibleBase, IntracomunitariaDeducibleCuota = compras.IntracomunitariaDeducibleCuota,
            ComprasRectificadasBase = compras.AutoliquidadoRectificadoBase, ComprasRectificadasCuota = compras.AutoliquidadoRectificadoCuota,
            DeduccionesRectificadasBase = compras.RectificadoBase, DeduccionesRectificadasCuota = compras.RectificadoCuota,
        };
    }

    private static Modelo347Dto Calcular347(
        int anio, IReadOnlyList<FacturaResumen> facturas, IReadOnlyList<GastoDto> gastos,
        IReadOnlyList<ClienteDto> clientes, IReadOnlyList<ProveedorDto> proveedores)
    {
        var conRetencion = 0;
        var extranjero = 0;
        var excluidosFicha = 0;

        // Los suplidos no son contraprestación de una venta: no cuentan. Las facturas con retención de IRPF no llegan aquí.
        // Clientes: la factura congela nombre y NIF; el domicilio (provincia, país) y el NIF-IVA se
        // toman de la ficha, buscada por id y, si no, por NIF.
        var clientesPorId = clientes.ToDictionary(c => c.Id);
        var clientesPorNif = clientes
            .SelectMany(c => IdentificadorAeat.Numeros(c).Select(nif => (Nif: nif, Cliente: c)))
            .GroupBy(x => x.Nif)
            .ToDictionary(g => g.Key, g => g.First().Cliente);

        ClienteDto? FichaCliente(FacturaResumen f) =>
            f.ClienteId is { } id && clientesPorId.TryGetValue(id, out var porId) ? porId
            : f.ClienteNif is { Length: > 0 } nif && clientesPorNif.TryGetValue(IdentificadorAeat.Nif(nif), out var porNif) ? porNif
            : null;

        var ventas = new List<(FacturaResumen Factura, ClienteDto? Ficha)>();
        foreach (var f in facturas)
        {
            var ficha = FichaCliente(f);
            var cuenta = f.EsRectificativa ? 0 : 1;
            if (f.ConRetencion)
            {
                conRetencion += cuenta;
            }
            else if (ficha is not null && !EsTerceroNacional(ficha.Pais, ficha.NifIva))
            {
                extranjero += cuenta;
            }
            else if (ficha is { ExcluirModelo347: true })
            {
                excluidosFicha += cuenta;
            }
            else
            {
                ventas.Add((f, ficha));
            }
        }

        var clientesLinea = ventas
            .GroupBy(v => v.Factura.ClienteNif is { Length: > 0 } nif ? "nif:" + IdentificadorAeat.Nif(nif) : "nom:" + v.Factura.ClienteNombre)
            .Select(g =>
            {
                var primera = g.First().Factura;
                var ficha = g.Select(v => v.Ficha).FirstOrDefault(c => c is not null);
                var (t1, t2, t3, t4) = PorTrimestre(g.Select(v => (v.Factura.FechaDevengo, v.Factura.ImporteConImpuestos)));
                return new Modelo347LineaDto(g.Key, primera.ClienteNombre, primera.ClienteNif, "Cliente", "B",
                    Redondeo.Dos(g.Sum(v => v.Factura.ImporteConImpuestos)), t1, t2, t3, t4,
                    ProvinciasAeat.Resolver(ficha?.CodigoPostal, ficha?.Provincia));
            })
            .Where(l => l.ImporteAnual > Umbral347)
            .OrderByDescending(l => l.ImporteAnual)
            .ToList();

        // Proveedores: se agrupan por su id (nombre, NIF y domicilio de la ficha); los gastos sin
        // proveedor dado de alta, por el NIF guardado en el gasto o, si no lo hay, por el texto libre.
        var mapa = proveedores.ToDictionary(p => p.Id);
        // Las adquisiciones intracomunitarias se declaran en el 349 y las importaciones, en la aduana. Lo que el proveedor cobra por cuenta ajena no es de sus operaciones.
        var compras = new List<(GastoDto Gasto, ProveedorDto? Ficha, decimal Importe)>();
        foreach (var g in gastos.Where(g => g.Dua is null))
        {
            var importe = Redondeo.Dos(g.Total + g.RetencionIrpf - g.Suplidos - g.PorImpuesto().Where(d => d.Operacion is OperacionCompra.Intracomunitaria or OperacionCompra.Importacion).Sum(d => d.Base));
            var ficha = g.ProveedorId is { } id && mapa.TryGetValue(id, out var prov) ? prov : null;
            if (g.RetencionIrpf != 0m)
            {
                conRetencion++;
            }
            else if (g.Importacion || (ficha is not null && !EsTerceroNacional(ficha.Pais, ficha.NifIva)))
            {
                extranjero++;
            }
            else if (ficha is { ExcluirModelo347: true })
            {
                excluidosFicha++;
            }
            else
            {
                compras.Add((g, ficha, importe));
            }
        }

        var proveedoresLinea = compras
            .GroupBy(c => c.Ficha is not null ? "id:" + c.Ficha.Id
                : c.Gasto.ProveedorNif is { Length: > 0 } nif ? "nif:" + IdentificadorAeat.Nif(nif)
                : "txt:" + (c.Gasto.ProveedorTexto ?? "Sin proveedor"))
            .Select(g =>
            {
                var primero = g.First();
                var ficha = primero.Ficha;
                var nombre = ficha?.Nombre ?? primero.Gasto.ProveedorTexto ?? "Sin proveedor";
                var nif = ficha is not null ? ficha.NifFiscal : primero.Gasto.ProveedorNif;
                var (t1, t2, t3, t4) = PorTrimestre(g.Select(c => (c.Gasto.Fecha, c.Importe)));
                return new Modelo347LineaDto(g.Key, nombre, string.IsNullOrWhiteSpace(nif) ? null : nif, "Proveedor", "A",
                    Redondeo.Dos(g.Sum(c => c.Importe)), t1, t2, t3, t4,
                    ProvinciasAeat.Resolver(ficha?.CodigoPostal, ficha?.Provincia));
            })
            .Where(l => l.ImporteAnual > Umbral347)
            .OrderByDescending(l => l.ImporteAnual)
            .ToList();

        return new Modelo347Dto(anio, Umbral347, clientesLinea, proveedoresLinea, conRetencion, extranjero, excluidosFicha);
    }

    /// <summary>
    /// ¿El tercero es de España y no es un operador intracomunitario? Los de otros Estados miembros con
    /// NIF-IVA van al 349 y los de fuera de la UE son exportaciones o importaciones: ninguno va al 347.
    /// </summary>
    private static bool EsTerceroNacional(string? pais, string? nifIva) =>
        IdentificadorAeat.EsEspana(pais) && IdentificadorAeat.OperadorIntracomunitario(nifIva, pais) is null;

    /// <summary>Reparte importes por trimestre según su fecha.</summary>
    private static (decimal T1, decimal T2, decimal T3, decimal T4) PorTrimestre(IEnumerable<(DateOnly Fecha, decimal Importe)> ops)
    {
        decimal t1 = 0m, t2 = 0m, t3 = 0m, t4 = 0m;
        foreach (var (fecha, importe) in ops)
        {
            switch ((fecha.Month - 1) / 3)
            {
                case 0: t1 += importe; break;
                case 1: t2 += importe; break;
                case 2: t3 += importe; break;
                default: t4 += importe; break;
            }
        }

        return (Redondeo.Dos(t1), Redondeo.Dos(t2), Redondeo.Dos(t3), Redondeo.Dos(t4));
    }
}
