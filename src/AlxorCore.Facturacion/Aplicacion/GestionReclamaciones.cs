using AlxorCore.Catalogo.Aplicacion;
using AlxorCore.Catalogo.Dominio;
using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Organizacion.Aplicacion.CasosDeUso;
using AlxorCore.Organizacion.Aplicacion.Puertos;
using AlxorCore.Organizacion.Dominio;
using AlxorCore.Terceros.Aplicacion;

namespace AlxorCore.Facturacion.Aplicacion;

/// <summary>
/// Apunta, cambia, resuelve y anula las reclamaciones de los clientes, con su seguimiento y sus fotos. No toca ni la mercancía ni las facturas: lo que se le
/// reconoce al cliente se compensa después con sus documentos (<see cref="CompensarReclamacion"/>).
/// </summary>
public sealed class GestionReclamaciones
{
    private const int DiasMaximosDePlazo = 365;
    private const int LongitudEnElAviso = 300;

    private readonly IRepositorioReclamacionesVenta _reclamaciones;
    private readonly IConsultaReclamacionesVenta _consulta;
    private readonly OrigenesDeDevolucion _origenes;
    private readonly GestionMotivosIncidencia _motivos;
    private readonly CabecerasDeVenta _cabeceras;
    private readonly IConsultaClientes _clientes;
    private readonly IConsultaProductos _productos;
    private readonly IConsultaEmpresas _empresas;
    private readonly IAjustes _ajustes;
    private readonly IServicioNumeracion _numeracion;
    private readonly IResolverSerie _series;
    private readonly IUsuariosDeEmpresa _usuarios;
    private readonly GestionAvisos _avisos;
    private readonly IUnidadDeTrabajoFacturacion _unidad;
    private readonly IReloj _reloj;

    public GestionReclamaciones(IRepositorioReclamacionesVenta reclamaciones, IConsultaReclamacionesVenta consulta, OrigenesDeDevolucion origenes, GestionMotivosIncidencia motivos, CabecerasDeVenta cabeceras,
        IConsultaClientes clientes, IConsultaProductos productos, IConsultaEmpresas empresas, IAjustes ajustes, IServicioNumeracion numeracion, IResolverSerie series,
        IUsuariosDeEmpresa usuarios, GestionAvisos avisos, IUnidadDeTrabajoFacturacion unidad, IReloj reloj)
    {
        _reclamaciones = reclamaciones;
        _consulta = consulta;
        _origenes = origenes;
        _motivos = motivos;
        _cabeceras = cabeceras;
        _clientes = clientes;
        _productos = productos;
        _empresas = empresas;
        _ajustes = ajustes;
        _numeracion = numeracion;
        _series = series;
        _usuarios = usuarios;
        _avisos = avisos;
        _unidad = unidad;
        _reloj = reloj;
    }

    internal static readonly Error NoExiste = Error.NoEncontrado("reclamacion.no_encontrada", "La reclamación no existe.");

    private static Resultado<ReclamacionVentaDto> No(Error error) => Resultado.Fallo<ReclamacionVentaDto>(error);

    // ------------------------------------------------------------------------- Consultas

    public async Task<Resultado<ReclamacionVentaDto>> ObtenerAsync(Guid empresaId, Guid id, CancellationToken ct = default)
    {
        if (await _consulta.ObtenerAsync(empresaId, id, _reloj.Hoy, ct).ConfigureAwait(false) is not { } reclamacion)
        {
            return No(NoExiste);
        }

        return Resultado.Ok(reclamacion with { Idioma = reclamacion.ClienteId is { } cliente ? await _cabeceras.IdiomaAsync(cliente, ct).ConfigureAwait(false) : null });
    }

    public Task<ListaReclamacionesVenta> ListarAsync(Guid empresaId, FiltroReclamacionesVenta filtro, CancellationToken ct = default) => _consulta.ListarAsync(empresaId, filtro, _reloj.Hoy, ct);

    public Task<ResumenReclamaciones> ResumirAsync(Guid empresaId, AgrupacionReclamaciones por, DateOnly? desde, DateOnly? hasta, CancellationToken ct = default) =>
        _consulta.ResumirAsync(empresaId, por, desde, hasta, ct);

    /// <summary>Lo que se puede reclamar de un albarán, de una factura o un ticket, o de lo último que se llevó un cliente.</summary>
    public async Task<Resultado<LoReclamable>> ReclamableAsync(Guid empresaId, FiltroDevolvible filtro, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(filtro);
        if ((filtro.AlbaranId ?? filtro.FacturaId ?? filtro.ClienteId) is null)
        {
            return Resultado.Fallo<LoReclamable>(Error.Validacion("reclamacion.sin_origen", "Di qué cliente reclama o por qué documento."));
        }

        var deCliente = filtro.AlbaranId is null && filtro.FacturaId is null;
        var texto = !deCliente || string.IsNullOrWhiteSpace(filtro.Texto) ? null : filtro.Texto.Trim();
        var entregado = await _origenes.BuscarAsync(empresaId, filtro, todo: true, ct).ConfigureAwait(false);
        var servicios = await ServiciosAsync(entregado.EnAlbaranes.Select(x => x.Linea.ProductoId).Concat(entregado.EnFacturas.Select(l => l.Origen.ProductoId)), ct).ConfigureAwait(false);
        var lineas = entregado.EnAlbaranes.Select(x => (Quien: ((Guid?)x.Albaran.ClienteId, x.Albaran.ClienteNombre), Linea: DeAlbaran(entregado.Documentos, x.Albaran, x.Linea, servicios)))
            .Concat(entregado.EnFacturas.Select(l => (Quien: PreparacionDevoluciones.Receptor(l), Linea: DeFactura(l, servicios))))
            .Where(l => !deCliente || (l.Quien.Item1 == filtro.ClienteId && PreparacionDevoluciones.Coincide(texto, l.Linea.Descripcion, l.Linea.Numero, l.Linea.ReferenciaCliente, string.Join(' ', l.Linea.Facturas))))
            .ToList();

        // En su documento, por el orden de sus líneas; de un cliente, lo último primero.
        var ordenadas = deCliente ? lineas.OrderByDescending(l => l.Linea.Fecha).ThenByDescending(l => l.Linea.Numero.Length).ThenByDescending(l => l.Linea.Numero, StringComparer.Ordinal).ToList() : lineas;
        var estas = ordenadas.Take(FiltroDevolvible.Maximo).Select(l => l.Linea).ToList();
        var ya = (await _consulta.DeLineasAsync(empresaId, estas.Select(l => l.LineaAlbaranId ?? l.LineaFacturaId).OfType<Guid>().ToList(), ct).ConfigureAwait(false)).ToLookup(x => x.LineaId, x => x.Reclamacion);
        var (clienteId, nombre) = lineas.Count > 0 ? lineas[0].Quien : (filtro.ClienteId, null);
        nombre ??= clienteId is { } c ? (await _clientes.ObtenerAsync(c, ct).ConfigureAwait(false))?.Nombre : null;
        return Resultado.Ok(new LoReclamable(clienteId, nombre ?? string.Empty, estas.ConvertAll(l => l with { Reclamaciones = ya[(l.LineaAlbaranId ?? l.LineaFacturaId)!.Value].ToList() }),
            ordenadas.Count > FiltroDevolvible.Maximo || entregado.HayMas));
    }

    /// <summary>Cuáles de esos artículos son servicios.</summary>
    private async Task<IReadOnlySet<Guid>> ServiciosAsync(IEnumerable<Guid?> productoIds, CancellationToken ct) =>
        (await _productos.ObtenerVariosAsync(productoIds.OfType<Guid>().Distinct().ToList(), ct).ConfigureAwait(false)).Where(p => p.Value.Tipo == TipoProducto.Servicio).Select(p => p.Key).ToHashSet();

    private static LineaReclamable DeAlbaran(DocumentosDevueltos documentos, AlbaranVenta a, LineaAlbaranVenta l, IReadOnlySet<Guid> servicios) =>
        new(a.Id, l.Id, null, null, a.NumeroCompleto, false, a.Fecha, l.ProductoId, l.Descripcion, l.ReferenciaCliente, l.ProductoId is { } id && !servicios.Contains(id), l.Cantidad, l.PrecioUnitario,
            l.PorcentajeDescuento, l.Base, a.Divisa)
        {
            Facturas = documentos.Facturas.De(a, l).Where(f => f.Linea.Cantidad > 0m).Select(f => f.Factura.Factura.NumeroCompleto).Distinct().ToList(),
            FacturarANombre = a.FacturarANombre,
        };

    private static LineaReclamable DeFactura(LineaFacturada l, IReadOnlySet<Guid> servicios)
    {
        var (receptor, factura) = (PreparacionDevoluciones.Receptor(l), l.Factura.Factura);
        return new LineaReclamable(null, null, l.DeOrigen.Id, l.Origen.Id, factura.NumeroCompleto, factura.TipoFactura == TipoFactura.Simplificada, l.DeOrigen.FechaEmision, l.Origen.ProductoId,
            l.Linea.Linea.Descripcion, l.Origen.ReferenciaCliente, l.Origen.ProductoId is { } id && !servicios.Contains(id), l.Linea.Cantidad, l.Linea.Linea.PrecioDocumento, l.Linea.Linea.PorcentajeDescuento,
            l.Linea.Base, factura.Divisa)
        {
            Facturas = [factura.NumeroCompleto],
            FacturarANombre = receptor.Id == factura.ClienteId ? null : factura.ClienteNombre,
        };
    }

    // ------------------------------------------------------------------------- Alta y cambios

    public async Task<Resultado<ReclamacionVentaDto>> CrearAsync(Guid empresaId, ReclamacionVentaComando d, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(d);
        var motivo = await _motivos.ParaReclamarAsync(d.MotivoId, null, ct).ConfigureAwait(false);
        if (motivo.EsFallo)
        {
            return No(motivo.Error);
        }

        var preparada = await LineasAsync(empresaId, d.ClienteId, d.Lineas ?? [], motivo.Valor, [], ct).ConfigureAwait(false);
        if (preparada.EsFallo)
        {
            return No(preparada.Error);
        }

        var (p, fecha) = (preparada.Valor, d.Fecha ?? _reloj.Hoy);
        if ((fecha > _reloj.Hoy ? Error.Validacion("reclamacion.fecha_futura", "La fecha de la reclamación no puede ser futura.")
            : fecha < p.PrimeraEntrega ? Error.Validacion("reclamacion.fecha", $"No pudo reclamarlo antes de que se le entregara, el {p.PrimeraEntrega:dd/MM/yyyy}.") : null) is { } noVale)
        {
            return No(noVale);
        }

        var quien = await _usuarios.ActualAsync(ct).ConfigureAwait(false);
        var responsable = await ResponsableAsync(empresaId, d.ResponsableId, ct).ConfigureAwait(false);
        if (responsable.EsFallo)
        {
            return No(responsable.Error);
        }

        var plazo = d.SinPlazo ? null : d.ContestarAntesDe ?? await PlazoAsync(empresaId, fecha, ct).ConfigureAwait(false);
        var serie = string.IsNullOrWhiteSpace(d.Serie) ? await _series.ResolverPrefijoAsync(empresaId, TipoDocumento.ReclamacionVenta, p.PagadorId ?? p.ClienteId, ct).ConfigureAwait(false) : d.Serie;
        serie = string.IsNullOrWhiteSpace(serie) ? ReclamacionVenta.SeriePorDefecto : serie.Trim().ToUpperInvariant();

        // Con el número 0, para comprobar que se puede hacer antes de gastar uno y dejar un hueco.
        Resultado<ReclamacionVenta> Hacer(string prefijo, int numero)
        {
            var nueva = ReclamacionVenta.Crear(empresaId, p.ClienteId, p.ClienteNombre, fecha, prefijo, numero, motivo.Valor, d.Descripcion, d.Canal ?? CanalReclamacion.Telefono, quien, _reloj.AhoraUtc);
            if (nueva.EsFallo)
            {
                return nueva;
            }

            var r = nueva.Valor;
            r.EstablecerDatos(d.Contacto, d.Referencia, d.NotasInternas);
            r.Asignar(responsable.Valor, quien, _reloj.AhoraUtc);
            return new[] { r.CambiarLineas(p.Lineas, p.Moneda, p.PagadorId, p.PagadorNombre), r.EstablecerPlazo(plazo) }.FirstOrDefault(x => x.EsFallo) is { } no ? Resultado.Fallo<ReclamacionVenta>(no.Error) : nueva;
        }

        var provisional = Hacer(serie, 0);
        if (provisional.EsFallo)
        {
            return No(provisional.Error);
        }

        var numero = await _numeracion.SiguienteAsync(empresaId, TipoDocumento.ReclamacionVenta, fecha.Year, serie, ct).ConfigureAwait(false);
        if (numero.EsFallo)
        {
            return No(numero.Error);
        }

        var definitiva = Hacer(numero.Valor.Prefijo, (int)numero.Valor.Numero);
        if (definitiva.EsFallo)
        {
            return No(definitiva.Error);
        }

        _reclamaciones.Agregar(definitiva.Valor);
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        await AvisarAsync(definitiva.Valor, quien, ct).ConfigureAwait(false);
        return await ObtenerAsync(empresaId, definitiva.Valor.Id, ct).ConfigureAwait(false);
    }

    /// <summary>Quién la va a llevar, de entre los usuarios de la empresa. Null si nadie.</summary>
    private async Task<Resultado<Autor?>> ResponsableAsync(Guid empresaId, Guid? id, CancellationToken ct) =>
        id is not { } elegido || elegido == Guid.Empty ? Resultado.Ok<Autor?>(null)
        : (await _usuarios.ActivosAsync(empresaId, ct).ConfigureAwait(false)).FirstOrDefault(u => u.Id == elegido) is { } suyo ? Resultado.Ok<Autor?>(suyo)
        : Resultado.Fallo<Autor?>(Error.Validacion("reclamacion.responsable", "Quien la lleva ha de ser un usuario de la empresa."));

    /// <summary>Se lo dice a quien ha pasado a llevarla, si no se la ha quedado quien lo hace.</summary>
    private async Task AvisarAsync(ReclamacionVenta r, Autor quien, CancellationToken ct)
    {
        if (r.ResponsableId is not { } para || quien.Id is not { } de || para == de || await _empresas.ObtenerAsync(r.EmpresaId, ct).ConfigureAwait(false) is not { } empresa)
        {
            return;
        }

        var plazo = r.ContestarAntesDe is { } dia ? $" Hay que contestarle antes del {dia:dd/MM/yyyy}." : string.Empty;
        var cuenta = r.Descripcion.Length > LongitudEnElAviso ? $"{r.Descripcion[..LongitudEnElAviso]}…" : r.Descripcion;
        await _avisos.EnviarAsync(empresa.GrupoId, r.EmpresaId, de, new EnviarAvisoComando(para, $"Reclamación {r.NumeroCompleto} de {r.ClienteNombre}", $"Pasas a llevarla tú. {r.MotivoNombre}: {cuenta}{plazo}",
            PrioridadAviso.Normal, "ReclamacionVenta", r.Id.ToString(), r.NumeroCompleto, $"/reclamaciones/{r.Id}"), ct).ConfigureAwait(false);
    }

    /// <summary>El último día para contestar, según los días que se da la empresa. Null si no se pone ninguno.</summary>
    private async Task<DateOnly?> PlazoAsync(Guid empresaId, DateOnly fecha, CancellationToken ct) =>
        await DiasParaContestarAsync(empresaId, ct).ConfigureAwait(false) is > 0 and var dias ? fecha.AddDays(dias) : null;

    private async Task<int> DiasParaContestarAsync(Guid empresaId, CancellationToken ct)
    {
        var empresa = await _empresas.ObtenerAsync(empresaId, ct).ConfigureAwait(false);
        return Math.Clamp(await _ajustes.ObtenerEnteroAsync(empresa?.GrupoId ?? Guid.Empty, empresaId, CatalogoAjustes.VentasDiasReclamacion, ct).ConfigureAwait(false), 0, DiasMaximosDePlazo);
    }

    public async Task<OpcionesReclamacion> OpcionesAsync(Guid empresaId, CancellationToken ct = default) =>
        new(await DiasParaContestarAsync(empresaId, ct).ConfigureAwait(false), await _usuarios.ActivosAsync(empresaId, ct).ConfigureAwait(false));

    /// <summary>Cambia sus datos y, mientras no se le ha contestado, también lo que reclama. El número y la fecha se quedan.</summary>
    public async Task<Resultado<ReclamacionVentaDto>> ModificarAsync(Guid empresaId, Guid id, ReclamacionVentaComando d, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(d);
        var otra = (ReclamacionVenta?)null;
        var hecho = await CambiarAsync(empresaId, id, async (r, quien) =>
        {
            if (r.Estado is EstadoReclamacionVenta.Anulada)
            {
                return Resultado.Fallo(Error.Conflicto("reclamacion.anulada", $"La reclamación {r.NumeroCompleto} está anulada."));
            }

            var motivo = await _motivos.ParaReclamarAsync(d.MotivoId ?? r.MotivoId, r.MotivoId, ct).ConfigureAwait(false);
            if (motivo.EsFallo)
            {
                return Resultado.Fallo(motivo.Error);
            }

            if (r.Contar(motivo.Valor, d.Descripcion ?? r.Descripcion, d.Canal ?? r.Canal) is { EsFallo: true } no)
            {
                return no;
            }

            if (d.Lineas is { } pedidas)
            {
                var preparada = await LineasAsync(empresaId, r.ClienteId, pedidas, motivo.Valor, r.Lineas.Select(l => l.MotivoId).OfType<Guid>().ToList(), ct).ConfigureAwait(false);
                if (preparada.EsFallo)
                {
                    return Resultado.Fallo(preparada.Error);
                }

                var p = preparada.Valor;
                if (p.ClienteId != r.ClienteId)
                {
                    return Resultado.Fallo(OtroCliente());
                }

                if (r.Fecha < p.PrimeraEntrega)
                {
                    return Resultado.Fallo(Error.Validacion("reclamacion.fecha", $"No pudo reclamarlo antes de que se le entregara, el {p.PrimeraEntrega:dd/MM/yyyy}."));
                }

                if (r.CambiarLineas(p.Lineas, p.Moneda, p.PagadorId, p.PagadorNombre) is { EsFallo: true } noCambian)
                {
                    return noCambian;
                }
            }

            if (r.EstablecerPlazo(d.SinPlazo ? null : d.ContestarAntesDe ?? r.ContestarAntesDe) is { EsFallo: true } sinPlazo)
            {
                return sinPlazo;
            }

            r.EstablecerDatos(d.Contacto, d.Referencia, d.NotasInternas);
            if (d.ResponsableId is { } elegido && elegido != r.ResponsableId)
            {
                var responsable = await ResponsableAsync(empresaId, elegido, ct).ConfigureAwait(false);
                if (responsable.EsFallo)
                {
                    return Resultado.Fallo(responsable.Error);
                }

                otra = r.Asignar(responsable.Valor, quien, _reloj.AhoraUtc) ? r : null;
            }

            return Resultado.Ok();
        }, ct).ConfigureAwait(false);
        if (hecho.EsCorrecto && otra is not null)
        {
            await AvisarAsync(otra, await _usuarios.ActualAsync(ct).ConfigureAwait(false), ct).ConfigureAwait(false);
        }

        return hecho;
    }

    public Task<Resultado<ReclamacionVentaDto>> AnotarAsync(Guid empresaId, Guid id, string? texto, CancellationToken ct = default) =>
        CambiarAsync(empresaId, id, (r, quien) => r.Anotar(texto, quien, _reloj.AhoraUtc), ct);

    public Task<Resultado<ReclamacionVentaDto>> EstudiarAsync(Guid empresaId, Guid id, CancellationToken ct = default) =>
        CambiarAsync(empresaId, id, (r, quien) => r.Estudiar(quien, _reloj.AhoraUtc), ct);

    /// <summary>Deja dicho en el seguimiento que se le ha mandado por correo.</summary>
    public Task<Resultado<ReclamacionVentaDto>> AnotarEnvioAsync(Guid empresaId, Guid id, string para, CancellationToken ct = default) =>
        CambiarAsync(empresaId, id, (r, quien) =>
        {
            r.AnotarEnvio(para, quien, _reloj.AhoraUtc);
            return Resultado.Ok();
        }, ct);

    /// <summary>Se le contesta, y se dice qué se le reconoce.</summary>
    public Task<Resultado<ReclamacionVentaDto>> ResolverAsync(Guid empresaId, Guid id, ResolverReclamacionComando d, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(d);
        return CambiarAsync(empresaId, id, (r, quien) => r.Resolver(d.Acepta, d.Respuesta, d.Lineas ?? [], _reloj.Hoy, quien, _reloj.AhoraUtc), ct);
    }

    /// <summary>Lo que falta por compensar no se le compensa.</summary>
    public Task<Resultado<ReclamacionVentaDto>> CerrarAsync(Guid empresaId, Guid id, string? motivo, CancellationToken ct = default) =>
        CambiarAsync(empresaId, id, (r, quien) => r.CerrarSinCompensar(motivo, quien, _reloj.AhoraUtc), ct);

    public Task<Resultado<ReclamacionVentaDto>> ReabrirAsync(Guid empresaId, Guid id, CancellationToken ct = default) =>
        CambiarAsync(empresaId, id, (r, quien) => r.Reabrir(quien, _reloj.AhoraUtc), ct);

    public Task<Resultado<ReclamacionVentaDto>> AnularAsync(Guid empresaId, Guid id, string? motivo, CancellationToken ct = default) =>
        CambiarAsync(empresaId, id, (r, quien) => r.Anular(motivo, quien, _reloj.AhoraUtc), ct);

    private Task<Resultado<ReclamacionVentaDto>> CambiarAsync(Guid empresaId, Guid id, Func<ReclamacionVenta, Autor, Resultado> cambio, CancellationToken ct) =>
        CambiarAsync(empresaId, id, (r, quien) => Task.FromResult(cambio(r, quien)), ct);

    private async Task<Resultado<ReclamacionVentaDto>> CambiarAsync(Guid empresaId, Guid id, Func<ReclamacionVenta, Autor, Task<Resultado>> cambio, CancellationToken ct)
    {
        await _reclamaciones.BloquearAsync(id, ct).ConfigureAwait(false);
        if (await _reclamaciones.ObtenerAsync(empresaId, id, ct).ConfigureAwait(false) is not { } reclamacion)
        {
            return No(NoExiste);
        }

        if (await cambio(reclamacion, await _usuarios.ActualAsync(ct).ConfigureAwait(false)).ConfigureAwait(false) is { EsFallo: true } no)
        {
            return No(no.Error);
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return await ObtenerAsync(empresaId, id, ct).ConfigureAwait(false);
    }

    // ------------------------------------------------------------------------- Fotos y documentos

    /// <summary>Añade una foto o un PDF.</summary>
    /// <param name="base64">El contenido, con o sin el prefijo <c>data:</c>.</param>
    public Task<Resultado<ReclamacionVentaDto>> AdjuntarAsync(Guid empresaId, Guid id, string? nombre, string? base64, CancellationToken ct = default) =>
        CambiarAsync(empresaId, id, (r, quien) =>
        {
            var contenido = Decodificar(base64);
            if (contenido.EsFallo)
            {
                return Resultado.Fallo(contenido.Error);
            }

            if (r.Estado is EstadoReclamacionVenta.Anulada)
            {
                return Resultado.Fallo(Error.Conflicto("reclamacion.anulada", $"La reclamación {r.NumeroCompleto} está anulada."));
            }

            if (r.EstablecerAdjuntos(r.NumeroAdjuntos + 1) is { EsFallo: true } no)
            {
                return no;
            }

            _reclamaciones.AgregarAdjunto(new AdjuntoReclamacion(empresaId, id, string.IsNullOrWhiteSpace(nombre) ? "Sin nombre" : nombre.Trim(), AdjuntoReclamacion.TipoDe(contenido.Valor)!, contenido.Valor, quien, _reloj.AhoraUtc));
            return Resultado.Ok();
        }, ct);

    public Task<Resultado<ReclamacionVentaDto>> QuitarAdjuntoAsync(Guid empresaId, Guid id, Guid adjuntoId, CancellationToken ct = default) =>
        CambiarAsync(empresaId, id, async (r, _) =>
        {
            if (await _reclamaciones.ObtenerAdjuntoAsync(empresaId, id, adjuntoId, ct).ConfigureAwait(false) is not { } adjunto)
            {
                return Resultado.Fallo(AdjuntoNoExiste);
            }

            _reclamaciones.QuitarAdjunto(adjunto);
            return r.EstablecerAdjuntos(Math.Max(0, r.NumeroAdjuntos - 1));
        }, ct);

    public async Task<Resultado<FicheroAdjunto>> AdjuntoAsync(Guid empresaId, Guid id, Guid adjuntoId, CancellationToken ct = default) =>
        await _consulta.AdjuntoAsync(empresaId, id, adjuntoId, ct).ConfigureAwait(false) is { } adjunto ? Resultado.Ok(adjunto) : Resultado.Fallo<FicheroAdjunto>(AdjuntoNoExiste);

    private static readonly Error AdjuntoNoExiste = Error.NoEncontrado("reclamacion.adjunto_no_encontrado", "Esa foto o documento no existe.");

    /// <summary>El contenido de un fichero que llega en Base64. Reconoce el tipo por lo que lleva, no por lo que diga quien lo envía.</summary>
    internal static Resultado<byte[]> Decodificar(string? base64)
    {
        static Resultado<byte[]> NoVale(string codigo, string mensaje) => Resultado.Fallo<byte[]>(Error.Validacion($"reclamacion.{codigo}", mensaje));
        if (string.IsNullOrWhiteSpace(base64))
        {
            return NoVale("adjunto_vacio", "El fichero está vacío.");
        }

        var limpio = base64.AsSpan().Trim();
        if (limpio.StartsWith("data:", StringComparison.OrdinalIgnoreCase) && limpio.IndexOf(',') is > 0 and var coma)
        {
            limpio = limpio[(coma + 1)..];
        }

        if (limpio.Length > (AdjuntoReclamacion.TamanoMaximo / 3 * 4) + 8)
        {
            return NoVale("adjunto_grande", "El fichero ocupa más de 5 MB: redúcelo antes de subirlo.");
        }

        var buffer = new byte[(limpio.Length * 3 / 4) + 3];
        if (!Convert.TryFromBase64Chars(limpio, buffer, out var escritos) || escritos == 0)
        {
            return NoVale("adjunto_invalido", "El fichero no se ha recibido bien: vuelve a subirlo.");
        }

        return escritos > AdjuntoReclamacion.TamanoMaximo ? NoVale("adjunto_grande", "El fichero ocupa más de 5 MB: redúcelo antes de subirlo.")
            : AdjuntoReclamacion.TipoDe(buffer.AsSpan(0, escritos)) is null ? NoVale("adjunto_formato", "Solo se pueden adjuntar fotos (JPEG, PNG o WebP) y documentos PDF.")
            : Resultado.Ok(buffer[..escritos]);
    }

    // ------------------------------------------------------------------------- Lo que reclama

    /// <param name="PrimeraEntrega">El primer día en que se entregó algo de ello. El primero que hay, si no reclama nada en concreto.</param>
    private sealed record Preparada(Guid? ClienteId, string ClienteNombre, Guid? PagadorId, string? PagadorNombre, MonedaDocumento Moneda, IReadOnlyList<NuevaLineaReclamacion> Lineas, DateOnly PrimeraEntrega);

    private static Error OtroCliente() => Error.Validacion("reclamacion.varios_clientes", "Lo que se reclama es de otro cliente: haz una reclamación de cada uno.");

    private async Task<Resultado<Preparada>> LineasAsync(Guid empresaId, Guid? clienteId, IReadOnlyList<LineaReclamarComando> pedidas, MotivoIncidencia motivo, IReadOnlyCollection<Guid> motivosDeAntes, CancellationToken ct)
    {
        static Resultado<Preparada> No(Error error) => Resultado.Fallo<Preparada>(error);
        var estas = pedidas.Where(l => l.Cantidad != 0m).ToList();
        if (estas.Count == 0)
        {
            return clienteId is not { } id ? No(Error.Validacion("reclamacion.sin_origen", "Di qué cliente reclama o por qué documento."))
                : await _clientes.ObtenerAsync(id, ct).ConfigureAwait(false) is { } cliente ? Resultado.Ok(new Preparada(cliente.Id, cliente.Nombre, null, null, MonedaDocumento.Euro, [], DateOnly.MinValue))
                : No(Error.NoEncontrado("cliente.no_encontrado", "El cliente no existe."));
        }

        var documentos = await _origenes.LeerAsync(empresaId, new OrigenesPedidos(estas.Select(l => l.AlbaranId).OfType<Guid>().Distinct().ToList(), estas.Select(l => l.FacturaId).OfType<Guid>().Distinct().ToList()), ct)
            .ConfigureAwait(false);
        var servicios = await ServiciosAsync(documentos.Albaranes.SelectMany(a => a.Lineas).Select(l => l.ProductoId).Concat(documentos.Facturas.Lineas.Select(l => l.Origen.ProductoId)), ct).ConfigureAwait(false);
        var lineas = new List<(Guid? ClienteId, string ClienteNombre, Guid? PagadorId, string? PagadorNombre, MonedaDocumento Moneda, DateOnly Entrega, NuevaLineaReclamacion Linea)>();
        foreach (var l in estas)
        {
            MotivoIncidencia? propio = null;
            if (l.MotivoId is { } otro && otro != Guid.Empty && otro != motivo.Id)
            {
                var elegido = await _motivos.ParaReclamarAsync(otro, motivosDeAntes.Contains(otro) ? otro : null, ct).ConfigureAwait(false);
                if (elegido.EsFallo)
                {
                    return No(elegido.Error);
                }

                propio = elegido.Valor;
            }

            var cantidad = Math.Round(l.Cantidad, 3, MidpointRounding.AwayFromZero);
            var facturada = l.LineaFacturaId is { } lineaFactura ? documentos.Facturas.Lineas.FirstOrDefault(f => f.Origen.Id == lineaFactura || f.Linea.Id == lineaFactura) : null;
            var lineaAlbaran = l.LineaAlbaranId ?? (facturada is null ? null : documentos.Albaranes.Select(a => FacturasDeHoy.LineaDe(a, facturada.Origen)).FirstOrDefault(id => id is not null));
            if (lineaAlbaran is { } id && documentos.LineaDeAlbaran(id) is var (a, linea))
            {
                lineas.Add((a.ClienteId, a.ClienteNombre, a.PagadorId, a.FacturarANombre, a.Moneda, a.Fecha, new NuevaLineaReclamacion(a.Id, linea.Id, a.NumeroCompleto, a.Fecha, null, null, null, null, linea.ProductoId,
                    linea.Descripcion, linea.ReferenciaCliente, linea.ProductoId is { } articulo && !servicios.Contains(articulo), cantidad, linea.Cantidad, linea.PrecioUnitario, linea.PorcentajeDescuento, linea.CodigoIva,
                    l.Lote, l.Importe, propio?.Id, propio?.Nombre)));
            }
            else if (facturada is { Linea: { Cantidad: > 0m, Linea.PrecioDocumento: >= 0m } } f)
            {
                var (receptor, factura) = (PreparacionDevoluciones.Receptor(f), f.Factura.Factura);
                lineas.Add((receptor.Id, receptor.Nombre, factura.ClienteId, factura.ClienteNombre, factura.Moneda, f.DeOrigen.FechaEmision, new NuevaLineaReclamacion(null, null, null, null, f.DeOrigen.Id, f.Origen.Id,
                    f.DeOrigen.NumeroCompleto, f.DeOrigen.FechaEmision, f.Origen.ProductoId, f.Linea.Linea.Descripcion, f.Origen.ReferenciaCliente, f.Origen.ProductoId is { } articulo && !servicios.Contains(articulo),
                    cantidad, f.Linea.Cantidad, f.Linea.Linea.PrecioDocumento, f.Linea.Linea.PorcentajeDescuento, f.Linea.Linea.CodigoIva, l.Lote, l.Importe, propio?.Id, propio?.Nombre)));
            }
            else
            {
                return No(Error.Validacion("reclamacion.linea_desconocida", "Una de las líneas no es de ningún albarán, factura ni ticket."));
            }
        }

        var primera = lineas[0];
        if ((clienteId is not null && primera.ClienteId != clienteId) || lineas.Exists(l => l.ClienteId != primera.ClienteId || (l.ClienteId is null && l.Linea.FacturaId != primera.Linea.FacturaId)))
        {
            return No(OtroCliente());
        }

        if (lineas.Exists(l => l.PagadorId != primera.PagadorId))
        {
            return No(Error.Validacion("reclamacion.varios_pagadores", "Lo que se reclama no se factura al mismo cliente: haz una reclamación para cada uno."));
        }

        if (lineas.Exists(l => l.Moneda.Divisa != primera.Moneda.Divisa))
        {
            return No(Error.Validacion("reclamacion.varias_monedas", "Lo que se reclama está en monedas distintas: haz una reclamación para cada una."));
        }

        var esOtro = primera.PagadorId != primera.ClienteId;
        return Resultado.Ok(new Preparada(primera.ClienteId, primera.ClienteNombre, esOtro ? primera.PagadorId : null, esOtro ? primera.PagadorNombre : null, primera.Moneda with { Pactado = false },
            lineas.ConvertAll(l => l.Linea), lineas.Min(l => l.Entrega)));
    }
}
