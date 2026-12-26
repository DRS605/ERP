using AlxorCore.Catalogo.Aplicacion;
using AlxorCore.Compras.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Multiempresa;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Organizacion.Aplicacion.Puertos;
using AlxorCore.Organizacion.Dominio;

namespace AlxorCore.Compras.Aplicacion;

/// <summary>Las peticiones de oferta con sus respuestas.</summary>
public sealed class ConsultarPeticionesOferta
{
    private readonly IRepositorioPeticionesOferta _peticiones;
    private readonly IRepositorioSolicitudes _solicitudes;
    private readonly IConsultaCentrosCoste _centros;
    private readonly PreciosDeCompra _precios;
    private readonly CabecerasDePedido _cabeceras;
    private readonly IReloj _reloj;

    public ConsultarPeticionesOferta(IRepositorioPeticionesOferta peticiones, IRepositorioSolicitudes solicitudes, IConsultaCentrosCoste centros, PreciosDeCompra precios, CabecerasDePedido cabeceras, IReloj reloj)
    {
        _peticiones = peticiones;
        _solicitudes = solicitudes;
        _centros = centros;
        _precios = precios;
        _cabeceras = cabeceras;
        _reloj = reloj;
    }

    public async Task<ListaPeticionesOferta> BuscarAsync(Guid empresaId, FiltroPeticionesOferta filtro, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(filtro);
        var encontradas = await _peticiones.BuscarAsync(empresaId, filtro, ct).ConfigureAwait(false);
        var suyas = encontradas.Take(FiltroPeticionesOferta.Maximo).ToList();
        var pedidos = await PedidosAsync(empresaId, suyas, ct).ConfigureAwait(false);
        return new ListaPeticionesOferta(suyas.Select(p => Resumen(p, pedidos)).ToList(), encontradas.Count > FiltroPeticionesOferta.Maximo);
    }

    public async Task<Resultado<PeticionOfertaDto>> ObtenerAsync(Guid empresaId, Guid id, CancellationToken ct = default) =>
        await _peticiones.ObtenerAsync(empresaId, id, ct).ConfigureAwait(false) is { } peticion ? Resultado.Ok(await DtoAsync(peticion, ct).ConfigureAwait(false)) : Resultado.Fallo<PeticionOfertaDto>(NoExiste());

    /// <summary>A quién se le puede pedir oferta de esos artículos: los que los sirven, los de más artículos primero.</summary>
    public async Task<IReadOnlyList<ProveedorParaOfertaDto>> ProveedoresAsync(IReadOnlyCollection<Guid> productoIds, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(productoIds);
        var suyos = await _precios.QuienesSirvenAsync(productoIds, ct).ConfigureAwait(false);
        var posibles = new List<ProveedorParaOfertaDto>();
        foreach (var (id, articulos, habitual) in suyos)
        {
            if (await _cabeceras.ProveedorAsync(id, ct).ConfigureAwait(false) is { Activo: true } proveedor)
            {
                posibles.Add(new ProveedorParaOfertaDto(id, proveedor.Nombre, articulos, habitual));
            }
        }

        return posibles.OrderByDescending(p => p.Articulos).ThenByDescending(p => p.Habitual).ThenBy(p => p.Nombre, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    internal async Task<PeticionOfertaDto> DtoAsync(PeticionOferta p, CancellationToken ct)
    {
        var lineaIds = p.Lineas.Select(l => l.LineaSolicitudId).OfType<Guid>().ToList();
        var solicitudes = lineaIds.Count == 0 ? [] : (await _solicitudes.DeLineasAsync(p.EmpresaId, lineaIds, ct).ConfigureAwait(false))
            .SelectMany(s => s.Lineas.Select(l => (l.Id, Solicitud: new DocumentoDeFacturaDto(s.Id, s.NumeroCompleto, s.Fecha)))).ToDictionary(x => x.Id, x => x.Solicitud);
        var centro = p.CentroCosteId is { } suyo ? (await _centros.ObtenerAsync(p.EmpresaId, suyo, ct).ConfigureAwait(false))?.Texto : null;
        return PeticionOfertaDto.Desde(p, _reloj.Hoy, await PedidosAsync(p.EmpresaId, [p], ct).ConfigureAwait(false), await _peticiones.AdjuntosAsync(p.EmpresaId, p.Id, ct).ConfigureAwait(false), solicitudes, centro);
    }

    public static Error NoExiste() => Error.NoEncontrado("peticion_oferta.no_encontrada", "No se encontró la petición de oferta.");

    internal async Task<ILookup<Guid, PedidoDePeticion>> PedidosAsync(Guid empresaId, IReadOnlyList<PeticionOferta> peticiones, CancellationToken ct) =>
        (await _peticiones.PedidosDeLineasAsync(empresaId, peticiones.SelectMany(p => p.Lineas).Select(l => l.Id).ToList(), ct).ConfigureAwait(false)).ToLookup(p => p.LineaPeticionId);

    private PeticionOfertaResumen Resumen(PeticionOferta p, ILookup<Guid, PedidoDePeticion> pedidos)
    {
        var (hoy, lineas) = (_reloj.Hoy, p.Lineas);
        var situacion = p.Situacion(lineas.ToDictionary(l => l.Id, l => pedidos[l.Id].Sum(x => x.EnStock)));
        return new(p.Id, p.NumeroCompleto, p.Fecha, situacion, situacion is SituacionPeticion.Enviada && p.FechaLimite < hoy, p.Asunto, p.FechaLimite, p.FechaNecesaria, p.CompradorNombre, lineas.Count,
            string.Join(", ", lineas.Take(3).Select(l => l.Descripcion)) + (lineas.Count > 3 ? "…" : string.Empty), p.Ofertas.Select(o => o.Nombre).ToList(),
            p.Ofertas.Count(o => o.Estado is EstadoOferta.Recibida or EstadoOferta.Declinada), lineas.Sum(l => Redondeo.Dos(l.Cantidad * (p.MejorPrecio(l.Id, hoy) ?? 0m))),
            lineas.SelectMany(l => pedidos[l.Id]).Select(x => x.Numero).Distinct().ToList());
    }
}

/// <summary>Hace y cambia peticiones de oferta.</summary>
public sealed class PrepararPeticionOferta
{
    private static readonly char[] Separadores = [',', ';'];

    private readonly IRepositorioPeticionesOferta _peticiones;
    private readonly IRepositorioSolicitudes _solicitudes;
    private readonly ConsultarPeticionesOferta _consulta;
    private readonly CabecerasDePedido _cabeceras;
    private readonly IConsultaProductos _productos;
    private readonly MaestroUnidades _unidades;
    private readonly PreciosDeCompra _precios;
    private readonly ImputacionCentros _centros;
    private readonly IResolverSerie _series;
    private readonly IContextoEmpresa _contexto;
    private readonly IUnidadDeTrabajoCompras _unidad;
    private readonly IReloj _reloj;

    public PrepararPeticionOferta(IRepositorioPeticionesOferta peticiones, IRepositorioSolicitudes solicitudes, ConsultarPeticionesOferta consulta, CabecerasDePedido cabeceras, IConsultaProductos productos,
        MaestroUnidades unidades, PreciosDeCompra precios, ImputacionCentros centros, IResolverSerie series, IContextoEmpresa contexto, IUnidadDeTrabajoCompras unidad, IReloj reloj)
    {
        _peticiones = peticiones;
        _solicitudes = solicitudes;
        _consulta = consulta;
        _cabeceras = cabeceras;
        _productos = productos;
        _unidades = unidades;
        _precios = precios;
        _centros = centros;
        _series = series;
        _contexto = contexto;
        _unidad = unidad;
        _reloj = reloj;
    }

    public async Task<Resultado<PeticionOfertaDto>> CrearAsync(Guid empresaId, PeticionOfertaComando c, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(c);
        var fecha = c.Fecha ?? _reloj.Hoy;
        if (fecha > _reloj.Hoy)
        {
            return No(Error.Validacion("peticion_oferta.fecha", "La fecha de la petición no puede ser futura."));
        }

        var preparada = await PrepararAsync(empresaId, c, fecha, null, ct).ConfigureAwait(false);
        if (preparada.EsFallo)
        {
            return No(preparada.Error);
        }

        var serie = await _series.ParaAsync(empresaId, TipoDocumento.PeticionOferta, fecha.Year, c.Serie, null, c.CentroCosteId, ct).ConfigureAwait(false);
        if (serie.EsFallo)
        {
            return No(serie.Error);
        }

        var numero = await _peticiones.SiguienteNumeroAsync(empresaId, serie.Valor, ct).ConfigureAwait(false);
        var creada = PeticionOferta.Crear(empresaId, fecha, serie.Valor.PrefijoONulo, numero, preparada.Valor.Cabecera, preparada.Valor.Lineas, preparada.Valor.Proveedores, _reloj);
        if (creada.EsFallo)
        {
            return No(creada.Error);
        }

        _peticiones.Agregar(creada.Valor);
        return await GuardarAsync(creada.Valor, ct).ConfigureAwait(false);
    }

    public async Task<Resultado<PeticionOfertaDto>> CambiarAsync(Guid empresaId, Guid id, PeticionOfertaComando c, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(c);
        await _unidad.BloquearAsync(Turnos.Compras(empresaId), ct).ConfigureAwait(false);
        if (await _peticiones.ObtenerAsync(empresaId, id, ct).ConfigureAwait(false) is not { } peticion)
        {
            return No(ConsultarPeticionesOferta.NoExiste());
        }

        var preparada = await PrepararAsync(empresaId, c, peticion.Fecha, peticion, ct).ConfigureAwait(false);
        if (preparada.EsFallo)
        {
            return No(preparada.Error);
        }

        var conPedidos = (await _consulta.PedidosAsync(empresaId, [peticion], ct).ConfigureAwait(false)).Count > 0;
        if (peticion.Cambiar(preparada.Valor.Cabecera, preparada.Valor.Lineas, preparada.Valor.Proveedores, conPedidos, _reloj) is { EsFallo: true } no)
        {
            return No(no.Error);
        }

        // Los documentos de un proveedor que ya no está se van con él.
        foreach (var suelto in (await _peticiones.AdjuntosAsync(empresaId, id, ct).ConfigureAwait(false)).Where(a => peticion.Oferta(a.OfertaId) is null))
        {
            _peticiones.Quitar((await _peticiones.AdjuntoAsync(empresaId, id, suelto.Id, ct).ConfigureAwait(false))!);
        }

        return await GuardarAsync(peticion, ct).ConfigureAwait(false);
    }

    private async Task<Resultado<PeticionOfertaDto>> GuardarAsync(PeticionOferta peticion, CancellationToken ct)
    {
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(await _consulta.DtoAsync(peticion, ct).ConfigureAwait(false));
    }

    private async Task<Resultado<Preparada>> PrepararAsync(Guid empresaId, PeticionOfertaComando c, DateOnly fecha, PeticionOferta? actual, CancellationToken ct)
    {
        if (await _centros.ComprobarAsync(empresaId, c.CentroCosteId, actual?.CentroCosteId, ct).ConfigureAwait(false) is { } centro)
        {
            return Resultado.Fallo<Preparada>(centro);
        }

        var almacen = await _cabeceras.AlmacenAsync(c.AlmacenId, new DeMaestro(actual?.AlmacenId, actual?.AlmacenNombre), ct).ConfigureAwait(false);
        var comprador = almacen.EsFallo ? almacen : await _cabeceras.CompradorDeAsync(empresaId, c.CompradorId, new DeMaestro(actual?.CompradorId, actual?.CompradorNombre), actual is null, ct).ConfigureAwait(false);
        if (comprador.EsFallo)
        {
            return Resultado.Fallo<Preparada>(comprador.Error);
        }

        var proveedores = await ProveedoresAsync(c.Proveedores ?? [], actual, ct).ConfigureAwait(false);
        if (proveedores.EsFallo)
        {
            return Resultado.Fallo<Preparada>(proveedores.Error);
        }

        var lineas = await LineasAsync(empresaId, c.Lineas ?? [], fecha, actual, ct).ConfigureAwait(false);
        return lineas.EsFallo ? Resultado.Fallo<Preparada>(lineas.Error)
            : Resultado.Ok(new Preparada(new DatosPeticion(c.Asunto, c.FechaLimite, c.FechaNecesaria, almacen.Valor.Id, almacen.Valor.Nombre, c.DireccionEntrega, c.CentroCosteId, comprador.Valor.Id, comprador.Valor.Nombre,
                c.Observaciones, c.NotasInternas), lineas.Valor, proveedores.Valor));
    }

    private async Task<Resultado<IReadOnlyList<DatosInvitado>>> ProveedoresAsync(IReadOnlyList<InvitadoComando> pedidos, PeticionOferta? actual, CancellationToken ct)
    {
        var invitados = new List<DatosInvitado>(pedidos.Count);
        foreach (var p in pedidos)
        {
            var ficha = await _cabeceras.ProveedorAsync(p.ProveedorId, ct).ConfigureAwait(false);
            if (p.ProveedorId is not null && ficha is null)
            {
                return Resultado.Fallo<IReadOnlyList<DatosInvitado>>(Error.Validacion("proveedor.no_encontrado", "El proveedor no existe."));
            }

            // Uno de baja no se añade; el que ya estaba se queda.
            if (ficha is { Activo: false } && actual?.Ofertas.Any(o => o.Id == p.Id && o.ProveedorId == ficha.Id) is not true)
            {
                return Resultado.Fallo<IReadOnlyList<DatosInvitado>>(Terceros.Aplicacion.TerceroDeBaja.Proveedor(ficha.Nombre));
            }

            var emails = (p.Email ?? string.Empty).Split(Separadores, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (Array.Find(emails, e => !CorreoElectronico.EsValido(e)) is { } malo)
            {
                return Resultado.Fallo<IReadOnlyList<DatosInvitado>>(Error.Validacion("peticion_oferta.proveedor_invalido", $"«{malo}» no es un email válido."));
            }

            invitados.Add(new DatosInvitado(ficha?.Id, ficha?.Nombre ?? p.Nombre ?? string.Empty, emails.Length == 0 ? null : string.Join(", ", emails.Select(e => CorreoElectronico.Normalizar(e)))) { OfertaId = p.Id });
        }

        return Resultado.Ok<IReadOnlyList<DatosInvitado>>(invitados);
    }

    // Completa las líneas con lo que dejan sin decir: lo de su solicitud, la descripción, la unidad y el precio de ahora.
    private async Task<Resultado<IReadOnlyList<DatosLineaPeticion>>> LineasAsync(Guid empresaId, IReadOnlyList<LineaPeticionComando> lineas, DateOnly fecha, PeticionOferta? actual, CancellationToken ct)
    {
        var suyas = actual?.Lineas.ToDictionary(l => l.Id) ?? [];
        var solicitadas = lineas.Where(l => l.LineaSolicitudId is { } id && !suyas.Values.Any(s => s.LineaSolicitudId == id)).Select(l => l.LineaSolicitudId!.Value).Distinct().ToList();
        var solicitudes = (await _solicitudes.DeLineasAsync(empresaId, solicitadas, ct).ConfigureAwait(false)).SelectMany(s => s.Lineas.Select(l => (Solicitud: s, Linea: l))).ToDictionary(x => x.Linea.Id);
        lineas = lineas.Select(l => l.LineaSolicitudId is { } id && solicitudes.TryGetValue(id, out var x) ? ConLoSolicitado(l, x.Solicitud, x.Linea) : l).ToList();
        var nuevos = lineas.Where(l => l.ProductoId is not null && !(l.Id is { } id && suyas.GetValueOrDefault(id)?.ProductoId == l.ProductoId)).Select(l => l.ProductoId);
        if (await ArticuloEnDocumento.ComprobarCompraAsync(_productos, nuevos, ct).ConfigureAwait(false) is { } articulo)
        {
            return No(articulo);
        }

        foreach (var id in solicitadas)
        {
            if (!solicitudes.TryGetValue(id, out var pedida))
            {
                return No(Error.NoEncontrado("solicitud.linea_desconocida", "Una de las líneas solicitadas no existe."));
            }

            if (pedida.Solicitud.NoSePuedePedir(id) is { } noSePide)
            {
                return No(noSePide);
            }
        }

        var preparadas = new List<DatosLineaPeticion>(lineas.Count);
        foreach (var l in lineas)
        {
            var suya = l.Id is { } id ? suyas.GetValueOrDefault(id) : null;
            var producto = l.ProductoId is { } p ? await _productos.ObtenerAsync(p, ct).ConfigureAwait(false) : null;
            var datos = new DatosLineaPeticion(l.ProductoId, l.Descripcion ?? producto?.Nombre ?? string.Empty, l.Cantidad, l.Unidad, 1m, l.PrecioReferencia, l.FechaNecesaria, l.Especificaciones, l.LineaSolicitudId) { LineaId = l.Id };
            if (producto is not null)
            {
                var unidad = await UnidadesDePedido.ResolverAsync(_unidades, _contexto.GrupoId, producto, l.Unidad, ct).ConfigureAwait(false);
                if (unidad.EsFallo)
                {
                    return No(unidad.Error);
                }

                var propuesta = await _precios.ProponerAsync(empresaId, producto, producto.ProveedorHabitualId, unidad.Valor, l.Cantidad, fecha, null, ct).ConfigureAwait(false);
                var igual = suya is not null && suya.ProductoId == producto.Id && suya.Unidad == propuesta.Unidad;
                datos = datos with
                {
                    Unidad = propuesta.Unidad, Factor = igual ? suya!.FactorUnidad : producto.FactorDe(propuesta.Unidad),
                    PrecioReferencia = l.PrecioReferencia ?? (igual ? suya!.PrecioReferencia : null) ?? (propuesta.PrecioNeto > 0m ? propuesta.PrecioNeto : null),
                };
            }

            preparadas.Add(datos);
        }

        return Resultado.Ok<IReadOnlyList<DatosLineaPeticion>>(preparadas);

        static Resultado<IReadOnlyList<DatosLineaPeticion>> No(Error error) => Resultado.Fallo<IReadOnlyList<DatosLineaPeticion>>(error);
    }

    // Lo que no se dice de una línea solicitada es lo que se solicitó. Con otra unidad, el precio estimado no vale.
    private static LineaPeticionComando ConLoSolicitado(LineaPeticionComando l, SolicitudCompra solicitud, LineaSolicitud pedida)
    {
        var mismoArticulo = l.ProductoId is null || l.ProductoId == pedida.ProductoId;
        var unidad = l.Unidad ?? (mismoArticulo ? pedida.Unidad : null);
        return l with
        {
            ProductoId = l.ProductoId ?? pedida.ProductoId, Descripcion = l.Descripcion ?? pedida.Descripcion, Unidad = unidad, FechaNecesaria = l.FechaNecesaria ?? pedida.FechaNecesaria ?? solicitud.FechaNecesaria,
            PrecioReferencia = l.PrecioReferencia ?? (mismoArticulo && string.Equals(unidad, pedida.Unidad, StringComparison.OrdinalIgnoreCase) ? pedida.PrecioEstimado : null),
        };
    }

    private static Resultado<PeticionOfertaDto> No(Error error) => Resultado.Fallo<PeticionOfertaDto>(error);

    private sealed record Preparada(DatosPeticion Cabecera, IReadOnlyList<DatosLineaPeticion> Lineas, IReadOnlyList<DatosInvitado> Proveedores);
}

/// <summary>Lo que pasa con una petición de oferta después de hacerla: se manda, se apuntan las respuestas y se cierra.</summary>
public sealed class SeguirPeticionOferta
{
    private static readonly Error AdjuntoNoExiste = Error.NoEncontrado("peticion_oferta.adjunto_no_encontrado", "El documento adjunto no existe.");

    private readonly IRepositorioPeticionesOferta _peticiones;
    private readonly ConsultarPeticionesOferta _consulta;
    private readonly CabecerasDePedido _cabeceras;
    private readonly MonedasDeDocumento _monedas;
    private readonly IUsuariosDeEmpresa _usuarios;
    private readonly IUnidadDeTrabajoCompras _unidad;
    private readonly IReloj _reloj;

    public SeguirPeticionOferta(IRepositorioPeticionesOferta peticiones, ConsultarPeticionesOferta consulta, CabecerasDePedido cabeceras, MonedasDeDocumento monedas, IUsuariosDeEmpresa usuarios, IUnidadDeTrabajoCompras unidad,
        IReloj reloj)
    {
        _peticiones = peticiones;
        _consulta = consulta;
        _cabeceras = cabeceras;
        _monedas = monedas;
        _usuarios = usuarios;
        _unidad = unidad;
        _reloj = reloj;
    }

    /// <summary>Anota que se ha mandado fuera de la aplicación.</summary>
    /// <param name="ofertaIds">A qué proveedores. Null = a todos los que no se les haya mandado.</param>
    public Task<Resultado<PeticionOfertaDto>> MarcarEnviadaAsync(Guid empresaId, Guid id, IReadOnlyCollection<Guid>? ofertaIds, ViaEnvioPedido via, CancellationToken ct = default) =>
        ConEllaAsync(empresaId, id, (p, _) => Task.FromResult(p.MarcarEnviada(ofertaIds is { Count: > 0 } ? ofertaIds : p.Ofertas.Where(o => o.EnviadaEn is null).Select(o => o.Id).ToList(), via, null, _reloj.AhoraUtc)), ct);

    /// <param name="cuando">El momento en el que se leyó lo que se ha mandado.</param>
    public Task<Resultado<PeticionOfertaDto>> EnviadaPorCorreoAsync(Guid empresaId, Guid id, Guid ofertaId, string destinatarios, DateTimeOffset cuando, CancellationToken ct = default) =>
        ConEllaAsync(empresaId, id, (p, _) => Task.FromResult(p.MarcarEnviada([ofertaId], ViaEnvioPedido.Email, destinatarios, cuando)), ct);

    public Task<Resultado<PeticionOfertaDto>> RegistrarOfertaAsync(Guid empresaId, Guid id, Guid ofertaId, OfertaComando c, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(c);
        return ConEllaAsync(empresaId, id, async (p, pedidos) =>
        {
            var suya = p.Oferta(ofertaId);
            var ficha = await _cabeceras.ProveedorAsync(suya?.ProveedorId, ct).ConfigureAwait(false);
            var fecha = c.Fecha ?? _reloj.Hoy;
            if (fecha > _reloj.Hoy)
            {
                return Resultado.Fallo(Error.Validacion("peticion_oferta.fecha", "La fecha de la oferta no puede ser posterior a hoy."));
            }

            var moneda = await _monedas.ResolverAsync(new DocumentoEnMoneda("peticion_oferta", "una oferta"), empresaId, new MonedaPedida(c.Divisa, c.Cambio), ficha?.Divisa, fecha,
                suya is { Estado: EstadoOferta.Recibida } ? (suya.Moneda, suya.Fecha!.Value) : null, [], ct).ConfigureAwait(false);
            if (moneda.EsFallo)
            {
                return Resultado.Fallo(moneda.Error);
            }

            var habitual = c.FormaPagoId is null && ficha is not null ? await _cabeceras.FormaPagoHabitualAsync(empresaId, ficha, ct).ConfigureAwait(false) : null;
            var formaPago = habitual is not null ? Resultado.Ok(habitual) : await _cabeceras.FormaPagoAsync(c.FormaPagoId, new DeMaestro(suya?.FormaPagoId, suya?.FormaPagoNombre), ct).ConfigureAwait(false);
            if (formaPago.EsFallo)
            {
                return Resultado.Fallo(formaPago.Error);
            }

            var precios = (c.Precios ?? []).Where(x => x.Precio is not null).Select(x => new DatosPrecioOferta(x.LineaId, x.Precio!.Value, x.Descuento, x.Descuento2, x.PlazoDias, x.CantidadMinima, x.Observaciones)).ToList();
            return p.RegistrarOferta(ofertaId, new DatosOferta(fecha, moneda.Valor, precios, c.Referencia, c.ValidaHasta, c.PlazoDias, formaPago.Valor.Id, formaPago.Valor.Nombre, c.Incoterm, c.Portes, c.Observaciones),
                Pedida(pedidos, ofertaId));
        }, ct);
    }

    public Task<Resultado<PeticionOfertaDto>> DeclinarAsync(Guid empresaId, Guid id, Guid ofertaId, string? motivo, CancellationToken ct = default) =>
        ConEllaAsync(empresaId, id, (p, pedidos) => Task.FromResult(p.Declinar(ofertaId, motivo, Pedida(pedidos, ofertaId))), ct);

    public Task<Resultado<PeticionOfertaDto>> QuitarRespuestaAsync(Guid empresaId, Guid id, Guid ofertaId, CancellationToken ct = default) =>
        ConEllaAsync(empresaId, id, (p, pedidos) => Task.FromResult(p.QuitarRespuesta(ofertaId, Pedida(pedidos, ofertaId))), ct);

    public Task<Resultado<PeticionOfertaDto>> CerrarAsync(Guid empresaId, Guid id, string? motivo, CancellationToken ct = default) =>
        ConEllaAsync(empresaId, id, (p, _) => Task.FromResult(p.Cerrar(motivo)), ct);

    public Task<Resultado<PeticionOfertaDto>> ReabrirAsync(Guid empresaId, Guid id, CancellationToken ct = default) => ConEllaAsync(empresaId, id, (p, _) => Task.FromResult(p.Reabrir()), ct);

    public Task<Resultado<PeticionOfertaDto>> AnularAsync(Guid empresaId, Guid id, string? motivo, CancellationToken ct = default) =>
        ConEllaAsync(empresaId, id, (p, pedidos) => Task.FromResult(p.Anular(motivo, pedidos.Count > 0)), ct);

    /// <param name="base64">El contenido, con o sin el prefijo <c>data:</c>.</param>
    public Task<Resultado<PeticionOfertaDto>> AdjuntarAsync(Guid empresaId, Guid id, Guid ofertaId, string? nombre, string? base64, CancellationToken ct = default) =>
        ConEllaAsync(empresaId, id, async (p, _) =>
        {
            var fichero = FicheroRecibido.Leer(base64, "peticion_oferta", AdjuntoDeOferta.TamanoMaximo);
            if (fichero.EsFallo)
            {
                return Resultado.Fallo(fichero.Error);
            }

            if (p.Oferta(ofertaId) is null)
            {
                return Resultado.Fallo(Error.Validacion("peticion_oferta.proveedor_desconocido", "El proveedor no está en esta petición de oferta."));
            }

            if ((await _peticiones.AdjuntosAsync(empresaId, id, ct).ConfigureAwait(false)).Count >= AdjuntoDeOferta.Maximo)
            {
                return Resultado.Fallo(Error.Validacion("peticion_oferta.adjuntos", $"Una petición de oferta admite {AdjuntoDeOferta.Maximo} documentos adjuntos como máximo."));
            }

            _peticiones.Agregar(new AdjuntoDeOferta(empresaId, id, ofertaId, nombre, fichero.Valor, (await _usuarios.ActualAsync(ct).ConfigureAwait(false)).Nombre, _reloj.AhoraUtc));
            return Resultado.Ok();
        }, ct);

    public Task<Resultado<PeticionOfertaDto>> QuitarAdjuntoAsync(Guid empresaId, Guid id, Guid adjuntoId, CancellationToken ct = default) =>
        ConEllaAsync(empresaId, id, async (_, _) =>
        {
            if (await _peticiones.AdjuntoAsync(empresaId, id, adjuntoId, ct).ConfigureAwait(false) is not { } adjunto)
            {
                return Resultado.Fallo(AdjuntoNoExiste);
            }

            _peticiones.Quitar(adjunto);
            return Resultado.Ok();
        }, ct);

    public async Task<Resultado<FicheroDeOferta>> LeerAdjuntoAsync(Guid empresaId, Guid id, Guid adjuntoId, CancellationToken ct = default) =>
        await _peticiones.AdjuntoAsync(empresaId, id, adjuntoId, ct).ConfigureAwait(false) is { } a ? Resultado.Ok(new FicheroDeOferta(a.Nombre, a.Tipo, a.Contenido)) : Resultado.Fallo<FicheroDeOferta>(AdjuntoNoExiste);

    private static bool Pedida(ILookup<Guid, PedidoDePeticion> pedidos, Guid ofertaId) => pedidos.SelectMany(g => g).Any(p => p.OfertaId == ofertaId);

    private async Task<Resultado<PeticionOfertaDto>> ConEllaAsync(Guid empresaId, Guid id, Func<PeticionOferta, ILookup<Guid, PedidoDePeticion>, Task<Resultado>> hacer, CancellationToken ct)
    {
        await _unidad.BloquearAsync(Turnos.Compras(empresaId), ct).ConfigureAwait(false);
        if (await _peticiones.ObtenerAsync(empresaId, id, ct).ConfigureAwait(false) is not { } peticion)
        {
            return Resultado.Fallo<PeticionOfertaDto>(ConsultarPeticionesOferta.NoExiste());
        }

        var hecho = await hacer(peticion, await _consulta.PedidosAsync(empresaId, [peticion], ct).ConfigureAwait(false)).ConfigureAwait(false);
        if (hecho.EsFallo)
        {
            return Resultado.Fallo<PeticionOfertaDto>(hecho.Error);
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(await _consulta.DtoAsync(peticion, ct).ConfigureAwait(false));
    }
}
