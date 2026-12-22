using AlxorCore.Catalogo.Aplicacion;
using AlxorCore.Catalogo.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Terceros.Aplicacion;
using static AlxorCore.Informes.Aplicacion.FormatoPrecios;

namespace AlxorCore.Informes.Aplicacion;

// ---------------------------------------------------------------------------
// Lista de precios de venta (A6c2): a cuánto se vende cada artículo un día con una tarifa, a un cliente o a los de un tipo, para
// verla, imprimirla, mandarla por correo o llevarla a una hoja de cálculo.
// ---------------------------------------------------------------------------

/// <summary>De quién son los precios de la lista.</summary>
public enum ListaPreciosDe
{
    /// <summary>De las fichas de los artículos: no hay ninguna tarifa por defecto.</summary>
    Ficha,
    Tarifa,
    Cliente,
    TipoCliente,
}

/// <summary>Cómo se agrupan los precios.</summary>
public enum AgrupacionPreciosVenta
{
    Familia,
    Ninguna,
}

/// <summary>Orden dentro de cada grupo.</summary>
public enum OrdenPreciosVenta
{
    Articulo,
    Codigo,
    Precio,

    /// <summary>Los que más suben, primero.</summary>
    Variacion,
}

/// <summary>Qué precios interesan.</summary>
public enum SituacionPrecioVenta
{
    Todas,

    /// <summary>Los que tienen precio en la tarifa o, si la lista es de un cliente o de un tipo, un precio especial.</summary>
    Propios,

    /// <summary>Los que salen al precio de la ficha del artículo.</summary>
    DeFicha,

    /// <summary>Los que tienen fecha de fin.</summary>
    Ofertas,

    /// <summary>A cero, o en una divisa sin tipo de cambio ese día.</summary>
    SinPrecio,

    /// <summary>Más caros que el día con el que se compara.</summary>
    Suben,
    Bajan,
}

/// <summary>Qué lista se quiere. Sin tarifa, cliente ni tipo: la de la tarifa por defecto.</summary>
/// <param name="Dia">Null = hoy o, si la tarifa empieza más tarde, el primer día en que vale.</param>
/// <param name="Comparar">Otro día con cuyos precios se comparan. Null = no se comparan.</param>
/// <param name="FamiliaId">Con sus subfamilias. <see cref="Guid.Empty"/> = los que no tienen familia.</param>
/// <param name="MarcaId">Solo los de esa marca.</param>
/// <param name="ConIva">Null = como estén puestos los de la tarifa; los de un cliente, sin IVA.</param>
/// <param name="Variantes">Cada variante en su línea aunque todas cuesten lo mismo.</param>
public sealed record FiltroPreciosVenta(Guid? TarifaId = null, Guid? ClienteId = null, Guid? TipoClienteId = null, DateOnly? Dia = null, DateOnly? Comparar = null, Guid? FamiliaId = null,
    string? Texto = null, SituacionPrecioVenta Situacion = SituacionPrecioVenta.Todas, bool? ConIva = null, bool Variantes = false,
    AgrupacionPreciosVenta Agrupar = AgrupacionPreciosVenta.Familia, OrdenPreciosVenta Orden = OrdenPreciosVenta.Articulo, Guid? MarcaId = null);

/// <summary>Lo que cuesta un artículo desde una cantidad, y de dónde sale.</summary>
/// <param name="CantidadDesde">En la unidad del precio. 0 = desde la primera.</param>
/// <param name="Tarifa">Nombre de la tarifa de la que sale. Null = de la ficha o de un precio especial.</param>
/// <param name="Sobre">Si es un precio especial que parte de una tarifa, de cuál.</param>
public sealed record TramoPrecioVentaDto(decimal CantidadDesde, decimal Precio, decimal Descuento, decimal Neto, DateOnly? Hasta, OrigenPrecioVenta Origen, string? Tarifa, AmbitoPrecio? Ambito, string? Sobre);

/// <summary>Un artículo de la lista.</summary>
/// <param name="Variantes">Cuántas variantes van en la línea, todas al mismo precio. 0 = es un artículo o una sola variante.</param>
/// <param name="PrecioPor">Cuántas unidades cuestan el precio.</param>
/// <param name="Tramos">Vacío = no tiene precio que enseñar.</param>
/// <param name="Hasta">Último día del precio, si es una oferta.</param>
/// <param name="Anterior">Lo que costaba el día con el que se compara, con descuento y en la misma unidad.</param>
/// <param name="FaltaCambio">Divisa en la que está puesto un precio que no se ha podido calcular: ese día no hay tipo de cambio.</param>
/// <param name="DelCliente">En la lista de un cliente, cómo llama al artículo.</param>
public sealed record PrecioVentaListaDto(Guid ProductoId, string? Referencia, string Articulo, int Variantes, string? CodigoBarras, Guid? FamiliaId, string? Familia, decimal PorcentajeIva,
    string Unidad, decimal PrecioPor, IReadOnlyList<TramoPrecioVentaDto> Tramos, DateOnly? Hasta, decimal? Anterior, decimal? Variacion, string? FaltaCambio, ReferenciaVendida? DelCliente = null);

public sealed record GrupoPreciosVentaDto(string Clave, string Nombre, IReadOnlyList<PrecioVentaListaDto> Precios);

/// <summary>Cuántos precios hay de cada situación entre los que cumplen los demás filtros.</summary>
public sealed record ResumenPreciosVentaDto(int Precios, int Propios, int DeFicha, int Ofertas, int SinPrecio, int Suben, int Bajan);

/// <param name="Nombre">El de la tarifa, el del cliente o el del tipo de cliente.</param>
/// <param name="ValeHasta">Último día de la tarifa.</param>
public sealed record PreciosVentaDto(DateOnly Dia, ListaPreciosDe De, Guid? DeId, string Nombre, string Divisa, bool ConIva, DateOnly? ValeHasta, DateOnly? Comparar, AgrupacionPreciosVenta Agrupacion,
    OrdenPreciosVenta Orden, IReadOnlyList<string> Filtros, IReadOnlyList<GrupoPreciosVentaDto> Grupos, ResumenPreciosVentaDto Resumen);

/// <summary>Prepara una lista de precios de venta.</summary>
public sealed class ConsultarPreciosVenta
{
    private readonly PreciosDeVenta _precios;
    private readonly ReferenciasParaVender _referencias;
    private readonly IRepositorioTarifas _tarifas;
    private readonly IConsultaProductos _productos;
    private readonly IConsultaFamilias _familias;
    private readonly IConsultaClientes _clientes;
    private readonly IClientesDeVenta _tipos;
    private readonly IConversorDivisa _divisas;
    private readonly IReloj _reloj;

    public ConsultarPreciosVenta(PreciosDeVenta precios, ReferenciasParaVender referencias, IRepositorioTarifas tarifas, IConsultaProductos productos, IConsultaFamilias familias, IConsultaClientes clientes, IClientesDeVenta tipos,
        IConversorDivisa divisas, IReloj reloj)
    {
        _precios = precios;
        _referencias = referencias;
        _tarifas = tarifas;
        _productos = productos;
        _familias = familias;
        _clientes = clientes;
        _tipos = tipos;
        _divisas = divisas;
        _reloj = reloj;
    }

    /// <param name="actividadesArticulos">Actividades de los artículos que puede ver el usuario. Null = todos.</param>
    /// <param name="actividadesClientes">Lo mismo de los clientes.</param>
    public async Task<Resultado<PreciosVentaDto>> EjecutarAsync(Guid empresaId, Guid grupoId, FiltroPreciosVenta f, IReadOnlyCollection<Guid>? actividadesArticulos = null,
        IReadOnlyCollection<Guid>? actividadesClientes = null, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(f);
        var abierta = await AbrirAsync(empresaId, grupoId, f, actividadesClientes, ct).ConfigureAwait(false);
        if (abierta.EsFallo)
        {
            return Resultado.Fallo<PreciosVentaDto>(abierta.Error);
        }

        var lista = abierta.Valor;
        var articulos = (await _productos.ListarAsync(grupoId, false, actividadesArticulos, ct).ConfigureAwait(false)).Where(a => a.SeVende && (f.MarcaId is null || a.MarcaId == f.MarcaId)).ToList();
        var familias = await _familias.ListarAsync(ct).ConfigureAwait(false);
        var rutas = familias.ToDictionary(x => x.Id, x => x.RutaCompleta);
        var subfamilias = f.FamiliaId is { } fam && fam != Guid.Empty ? ConSubfamilias(fam, familias) : null;
        var texto = string.IsNullOrWhiteSpace(f.Texto) ? null : Plano(f.Texto);
        var suyas = await _referencias.DelDiaAsync(empresaId, f.ClienteId, lista.Dia, articulos.Select(a => a.Id).ToList(), ct).ConfigureAwait(false);
        bool Tiene(ProductoDto a) => texto is null || new[] { a.Nombre, a.Referencia, a.CodigoBarras, a.Variante, a.Marca, suyas.GetValueOrDefault(a.Id)?.Codigo, suyas.GetValueOrDefault(a.Id)?.Nombre }.Any(t => t is not null && Plano(t).Contains(texto, StringComparison.Ordinal));

        var precios = new List<PrecioVentaListaDto>();
        var variantes = articulos.Where(a => a.ProductoPadreId is not null).ToLookup(a => a.ProductoPadreId!.Value);
        var plantillas = articulos.Where(a => a.EsPlantilla).ToDictionary(a => a.Id);
        foreach (var a in articulos.Where(a => a.ProductoPadreId is not { } padre || !plantillas.ContainsKey(padre)))
        {
            // De un artículo con variantes se venden las variantes: van juntas si todas cuestan lo mismo.
            var vendidas = a.EsPlantilla ? variantes[a.Id].ToList() : [a];
            var elegidas = Tiene(a) ? vendidas : vendidas.Where(Tiene).ToList();
            var filas = vendidas.Select(s => (Articulo: s, Fila: Fila(s, lista, rutas) with { DelCliente = suyas.GetValueOrDefault(s.Id) })).ToList();
            if (a.EsPlantilla && !f.Variantes && elegidas.Count > 0 && filas.TrueForAll(x => Iguales(x.Fila, filas[0].Fila)))
            {
                precios.Add(filas[0].Fila with { ProductoId = a.Id, Referencia = a.Referencia, Articulo = a.Nombre, CodigoBarras = a.CodigoBarras, Variantes = vendidas.Count, DelCliente = suyas.GetValueOrDefault(a.Id) });
            }
            else
            {
                precios.AddRange(filas.Where(x => elegidas.Contains(x.Articulo)).Select(x => x.Fila));
            }
        }

        var elegidos = precios.Where(p => f.FamiliaId is null || (subfamilias is null ? p.FamiliaId is null : p.FamiliaId is { } id && subfamilias.Contains(id))).ToList();
        bool Es(PrecioVentaListaDto p, SituacionPrecioVenta s) => s switch
        {
            SituacionPrecioVenta.Propios => p.Tramos.Any(t => lista.De is ListaPreciosDe.Cliente or ListaPreciosDe.TipoCliente
                ? t.Origen is OrigenPrecioVenta.Cliente or OrigenPrecioVenta.TipoCliente : t.Origen == OrigenPrecioVenta.Tarifa),
            SituacionPrecioVenta.DeFicha => p.Tramos.Any(t => t.Origen == OrigenPrecioVenta.Catalogo),
            SituacionPrecioVenta.Ofertas => p.Hasta is not null,
            SituacionPrecioVenta.SinPrecio => p.Tramos.Count == 0,
            SituacionPrecioVenta.Suben => p.Variacion > 0m,
            SituacionPrecioVenta.Bajan => p.Variacion < 0m,
            _ => true,
        };
        int Cuantos(SituacionPrecioVenta s) => elegidos.Count(p => Es(p, s));
        var resumen = new ResumenPreciosVentaDto(elegidos.Count, Cuantos(SituacionPrecioVenta.Propios), Cuantos(SituacionPrecioVenta.DeFicha), Cuantos(SituacionPrecioVenta.Ofertas),
            Cuantos(SituacionPrecioVenta.SinPrecio), Cuantos(SituacionPrecioVenta.Suben), Cuantos(SituacionPrecioVenta.Bajan));
        return Resultado.Ok(new PreciosVentaDto(lista.Dia, lista.De, lista.DeId, lista.Nombre, lista.Divisa, lista.ConIva, lista.ValeHasta, f.Comparar, f.Agrupar, f.Orden, Filtros(f, rutas, articulos.FirstOrDefault()?.Marca),
            Agrupar(elegidos.Where(p => Es(p, f.Situacion)), f), resumen));
    }

    /// <summary>Los precios abiertos el día que se pide y el día con el que se comparan.</summary>
    /// <param name="Tasa">Lo que vale en euros la divisa de la lista.</param>
    private sealed record Lista(DateOnly Dia, ListaPreciosDe De, Guid? DeId, string Nombre, string Divisa, decimal Tasa, bool ConIva, DateOnly? ValeHasta, LibroPrecios Libro, LibroPrecios? Antes, decimal? TasaAntes);

    private async Task<Resultado<Lista>> AbrirAsync(Guid empresaId, Guid grupoId, FiltroPreciosVenta f, IReadOnlyCollection<Guid>? actividadesClientes, CancellationToken ct)
    {
        if (new[] { f.TarifaId, f.ClienteId, f.TipoClienteId }.Count(id => id is not null) > 1)
        {
            return Resultado.Fallo<Lista>(Error.Validacion("informe.lista_de_quien", "Elige una tarifa, un cliente o un tipo de cliente."));
        }

        var hoy = _reloj.Hoy;
        if (f.ClienteId is { } clienteId)
        {
            var cliente = await _clientes.ObtenerAsync(clienteId, ct).ConfigureAwait(false);
            if (cliente is null || (actividadesClientes is not null && cliente.ActividadNegocioId is { } suya && !actividadesClientes.Contains(suya)))
            {
                return Resultado.Fallo<Lista>(Error.NoEncontrado("cliente.no_encontrado", "El cliente no existe."));
            }

            var dia = f.Dia ?? hoy;
            return Resultado.Ok(new Lista(dia, ListaPreciosDe.Cliente, clienteId, cliente.Nombre, "EUR", 1m, f.ConIva ?? false, null,
                await _precios.DeClienteAsync(empresaId, clienteId, dia, null, ct).ConfigureAwait(false),
                f.Comparar is { } otro ? await _precios.DeClienteAsync(empresaId, clienteId, otro, null, ct).ConfigureAwait(false) : null, 1m));
        }

        if (f.TipoClienteId is { } tipoId)
        {
            if (!(await _tipos.TiposAsync([tipoId], ct).ConfigureAwait(false)).TryGetValue(tipoId, out var tipo))
            {
                return Resultado.Fallo<Lista>(Error.NoEncontrado("tipo_tercero.no_encontrado", "El tipo de cliente no existe."));
            }

            var dia = f.Dia ?? hoy;
            return Resultado.Ok(new Lista(dia, ListaPreciosDe.TipoCliente, tipoId, tipo, "EUR", 1m, f.ConIva ?? false, null,
                await _precios.DeTipoClienteAsync(empresaId, tipoId, dia, null, ct).ConfigureAwait(false),
                f.Comparar is { } otro ? await _precios.DeTipoClienteAsync(empresaId, tipoId, otro, null, ct).ConfigureAwait(false) : null, 1m));
        }

        var suyas = (await _tarifas.ListarAsync(ct).ConfigureAwait(false)).Where(t => t.GrupoId == grupoId && t.LaUsa(empresaId)).ToList();
        var tarifa = f.TarifaId is { } pedida
            ? suyas.Find(t => t.Id == pedida)
            : suyas.Where(t => t.EsDefecto && t.EstaVigente(f.Dia ?? hoy)).MaxBy(t => t.EmpresaId is not null);
        if (tarifa is null)
        {
            if (f.TarifaId is not null)
            {
                return Resultado.Fallo<Lista>(Error.NoEncontrado("tarifa.no_encontrada", "La tarifa no existe."));
            }

            var dia = f.Dia ?? hoy;
            return Resultado.Ok(new Lista(dia, ListaPreciosDe.Ficha, null, "Precios de la ficha", "EUR", 1m, f.ConIva ?? false, null,
                await _precios.AbrirAsync(empresaId, null, dia, null, ct).ConfigureAwait(false),
                f.Comparar is { } otro ? await _precios.AbrirAsync(empresaId, null, otro, null, ct).ConfigureAwait(false) : null, 1m));
        }

        return await DeTarifaAsync(empresaId, tarifa, f, hoy, ct).ConfigureAwait(false);
    }

    private async Task<Resultado<Lista>> DeTarifaAsync(Guid empresaId, Tarifa tarifa, FiltroPreciosVenta f, DateOnly hoy, CancellationToken ct)
    {
        var dia = f.Dia ?? (tarifa.FechaInicio is { } inicio && inicio > hoy ? inicio : hoy);
        foreach (var d in f.Comparar is { } c ? new[] { dia, c } : [dia])
        {
            if (!tarifa.EstaVigente(d))
            {
                return Resultado.Fallo<Lista>(Error.Validacion("informe.tarifa_no_vale", !tarifa.Activa ? $"La tarifa «{tarifa.Nombre}» está de baja."
                    : $"La tarifa «{tarifa.Nombre}» no vale el {Fecha(d)}: {(tarifa.FechaInicio is { } desde && d < desde ? $"empieza el {Fecha(desde)}" : $"terminó el {Fecha(tarifa.FechaFin)}")}."));
            }
        }

        var tasa = await _divisas.TasaVigenteAsync(empresaId, tarifa.Divisa, dia, ct).ConfigureAwait(false);
        if (tasa is not > 0m)
        {
            return Resultado.Fallo<Lista>(Error.Validacion("informe.falta_cambio", $"Falta el tipo de cambio de {tarifa.Divisa} del {Fecha(dia)}: sin él no se sabe a cuánto salen los artículos sin precio en la tarifa."));
        }

        return Resultado.Ok(new Lista(dia, ListaPreciosDe.Tarifa, tarifa.Id, tarifa.Nombre, tarifa.Divisa, tasa.Value, f.ConIva ?? tarifa.PreciosConIva, tarifa.FechaFin,
            await _precios.AbrirAsync(empresaId, tarifa.Id, dia, null, ct).ConfigureAwait(false),
            f.Comparar is { } otro ? await _precios.AbrirAsync(empresaId, tarifa.Id, otro, null, ct).ConfigureAwait(false) : null,
            f.Comparar is { } antes ? await _divisas.TasaVigenteAsync(empresaId, tarifa.Divisa, antes, ct).ConfigureAwait(false) : null));
    }

    private static PrecioVentaListaDto Fila(ProductoDto a, Lista lista, Dictionary<Guid, string> rutas)
    {
        var escala = lista.Libro.Escala(a);
        // Cada precio, en la unidad en la que está puesto; si no todos están en la misma, en la del artículo.
        var unidades = escala.Select(e => (Unidad: e.Precio.Unidad ?? a.Unidad, e.Precio.PrecioPor)).Distinct().ToList();
        var (unidad, por) = unidades.Count == 1 ? unidades[0] : (a.Unidad, 1m);
        var factor = a.FactorDe(unidad);
        var iva = lista.ConIva ? a.PorcentajeIva : 0m;
        var falta = escala.Select(e => e.Precio.FaltaCambio).FirstOrDefault(x => x is not null);
        var tramos = falta is not null || escala[0].Precio.Precio <= 0m ? [] : escala.Select(e =>
        {
            var (precio, neto) = e.Precio.Por(por * factor, iva, lista.Tasa);
            return new TramoPrecioVentaDto(Redondeo.Precio(e.Desde / factor), precio, e.Precio.Descuento, neto, e.Precio.Hasta, e.Precio.Origen,
                e.Precio.Origen is OrigenPrecioVenta.Tarifa or OrigenPrecioVenta.TarifaDefecto ? e.Precio.TarifaNombre : null, e.Precio.Ambito, e.Precio.Sobre);
        }).ToList();
        decimal? anterior = null;
        if (tramos.Count > 0 && lista.Antes is not null && lista.TasaAntes is > 0m && lista.Antes.Precio(a, escala[0].Desde) is { FaltaCambio: null, Precio: > 0m } antes)
        {
            anterior = antes.Por(por * factor, iva, lista.TasaAntes.Value).Neto;
        }

        return new PrecioVentaListaDto(a.Id, a.Referencia, ConVariante(a), 0, a.CodigoBarras, a.FamiliaId,
            a.FamiliaId is { } fam ? rutas.GetValueOrDefault(fam) ?? a.Familia : null, a.PorcentajeIva, unidad, por, tramos, tramos.Select(t => t.Hasta).Min(), anterior,
            Variacion(tramos.Count == 0 ? null : tramos[0].Neto, anterior), falta);
    }

    private static bool Iguales(PrecioVentaListaDto a, PrecioVentaListaDto b) =>
        a.DelCliente is null && b.DelCliente is null && a.Unidad == b.Unidad && a.PrecioPor == b.PrecioPor && a.PorcentajeIva == b.PorcentajeIva && a.FamiliaId == b.FamiliaId && a.FaltaCambio == b.FaltaCambio && a.Anterior == b.Anterior
        && a.Tramos.SequenceEqual(b.Tramos);

    private static List<GrupoPreciosVentaDto> Agrupar(IEnumerable<PrecioVentaListaDto> precios, FiltroPreciosVenta f)
    {
        var grupos = f.Agrupar == AgrupacionPreciosVenta.Familia
            ? precios.GroupBy(p => (Clave: p.FamiliaId?.ToString() ?? "", Nombre: p.Familia ?? SinFamilia))
            : precios.GroupBy(_ => (Clave: "", Nombre: ""));
        return grupos.OrderBy(g => g.Key.Clave.Length == 0).ThenBy(g => Plano(g.Key.Nombre), StringComparer.Ordinal)
            .Select(g => new GrupoPreciosVentaDto(g.Key.Clave, g.Key.Nombre, Ordenar(g, f.Orden).ToList())).ToList();
    }

    private static IOrderedEnumerable<PrecioVentaListaDto> Ordenar(IEnumerable<PrecioVentaListaDto> precios, OrdenPreciosVenta orden)
    {
        var ordenados = orden switch
        {
            OrdenPreciosVenta.Codigo => precios.OrderBy(p => p.Referencia is null).ThenBy(p => p.Referencia, StringComparer.OrdinalIgnoreCase),
            OrdenPreciosVenta.Precio => precios.OrderBy(p => p.Tramos.Count == 0).ThenBy(p => p.Tramos.Count == 0 ? 0m : p.Tramos[0].Neto),
            OrdenPreciosVenta.Variacion => precios.OrderBy(p => p.Variacion is null).ThenByDescending(p => p.Variacion),
            _ => precios.OrderBy(p => Plano(p.Articulo), StringComparer.Ordinal),
        };
        return ordenados.ThenBy(p => Plano(p.Articulo), StringComparer.Ordinal).ThenBy(p => p.Referencia, StringComparer.OrdinalIgnoreCase);
    }

    // Lo que se dice en el impreso: de dónde sale cada precio es cosa de la casa.
    private static List<string> Filtros(FiltroPreciosVenta f, Dictionary<Guid, string> rutas, string? marca)
    {
        var filtros = new List<string>();
        if (f.FamiliaId is { } fam)
        {
            filtros.Add(fam == Guid.Empty ? SinFamilia : $"Familia: {rutas.GetValueOrDefault(fam) ?? "?"}");
        }

        if (f.MarcaId is not null)
        {
            filtros.Add($"Marca: {marca ?? "?"}");
        }

        if (!string.IsNullOrWhiteSpace(f.Texto))
        {
            filtros.Add($"Contiene: {f.Texto.Trim()}");
        }

        if (f.Situacion switch { SituacionPrecioVenta.Ofertas => "Ofertas", SituacionPrecioVenta.Suben => "Suben", SituacionPrecioVenta.Bajan => "Bajan", _ => null } is { } situacion)
        {
            filtros.Add(situacion);
        }

        return filtros;
    }
}
