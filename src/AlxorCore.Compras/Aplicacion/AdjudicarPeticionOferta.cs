using AlxorCore.Catalogo.Aplicacion;
using AlxorCore.Compras.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Compras.Aplicacion;

/// <summary>Las líneas de un pedido que salen de una petición de oferta: comprueba que se puedan pedir y que nadie las haya pedido ya.</summary>
public sealed class LineasAdjudicadas
{
    private readonly IRepositorioPeticionesOferta _peticiones;
    private readonly IUnidadDeTrabajoCompras _unidad;

    public LineasAdjudicadas(IRepositorioPeticionesOferta peticiones, IUnidadDeTrabajoCompras unidad)
    {
        _peticiones = peticiones;
        _unidad = unidad;
    }

    internal async Task<Error?> NoSePidenAsync(Guid empresaId, IReadOnlyList<LineaPedidoComando> lineas, CancellationToken ct)
    {
        var suyas = lineas.Where(l => l.Adjudicada is not null).Select(l => l.Adjudicada!).ToList();
        if (suyas.Count == 0)
        {
            return null;
        }

        await _unidad.BloquearAsync(Turnos.Compras(empresaId), ct).ConfigureAwait(false);
        var ids = suyas.Select(a => a.LineaPeticionId).Distinct().ToList();
        var peticiones = await _peticiones.DeLineasAsync(empresaId, ids, ct).ConfigureAwait(false);
        var pedidas = (await _peticiones.PedidosDeLineasAsync(empresaId, ids, ct).ConfigureAwait(false)).ToLookup(p => p.LineaPeticionId, p => p.EnStock);
        foreach (var (lineaId, ofertaId) in suyas)
        {
            if (peticiones.FirstOrDefault(p => p.Lineas.Any(l => l.Id == lineaId)) is not { } peticion)
            {
                return ConsultarPeticionesOferta.NoExiste();
            }

            var linea = peticion.Lineas.Single(l => l.Id == lineaId);
            if ((peticion.NoSeAdjudica(lineaId, ofertaId) ?? (linea.Pendiente(pedidas[lineaId].Sum()) > 0m ? null : YaAdjudicada(peticion, linea))) is { } error)
            {
                return error;
            }
        }

        return null;
    }

    internal static Error YaAdjudicada(PeticionOferta peticion, LineaPeticion linea) =>
        Error.Conflicto("peticion_oferta.ya_adjudicada", $"«{linea.Descripcion}» ya está adjudicada en la petición de oferta {peticion.NumeroCompleto}.");
}

/// <summary>Compra cada línea de una petición de oferta a quien se decida: un pedido por proveedor, con los precios y las condiciones de su oferta.</summary>
public sealed class AdjudicarPeticionOferta
{
    private readonly IRepositorioPeticionesOferta _peticiones;
    private readonly ConsultarPeticionesOferta _consulta;
    private readonly ConceptosDeLaEmpresa _conceptos;
    private readonly CabecerasDePedido _cabeceras;
    private readonly PreciosDeCompra _precios;
    private readonly IEjecutorAislado _aislado;
    private readonly IAvisosPeticion _avisos;
    private readonly IReloj _reloj;

    public AdjudicarPeticionOferta(IRepositorioPeticionesOferta peticiones, ConsultarPeticionesOferta consulta, ConceptosDeLaEmpresa conceptos, CabecerasDePedido cabeceras, PreciosDeCompra precios, IEjecutorAislado aislado,
        IAvisosPeticion avisos, IReloj reloj)
    {
        _peticiones = peticiones;
        _consulta = consulta;
        _conceptos = conceptos;
        _cabeceras = cabeceras;
        _precios = precios;
        _aislado = aislado;
        _avisos = avisos;
        _reloj = reloj;
    }

    /// <summary>Un proveedor al que no se le puede pedir no impide los pedidos a los demás. Si no se puede hacer ninguno, falla.</summary>
    public async Task<Resultado<IReadOnlyList<PedidoDeSolicitudesDto>>> EjecutarAsync(Guid empresaId, Guid id, AdjudicarComando comando, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(comando);
        if (await _peticiones.ObtenerAsync(empresaId, id, ct).ConfigureAwait(false) is not { } peticion)
        {
            return No(ConsultarPeticionesOferta.NoExiste());
        }

        var elegidas = comando.Lineas ?? [];
        if (elegidas.Count == 0)
        {
            return No(Error.Validacion("peticion_oferta.sin_lineas", "Selecciona las líneas que se adjudican."));
        }

        if (elegidas.GroupBy(a => (a.LineaId, a.OfertaId)).Any(g => g.Count() > 1))
        {
            return No(Error.Validacion("peticion_oferta.linea_repetida", "Una de las líneas está dos veces para el mismo proveedor."));
        }

        var pedidos = await _consulta.PedidosAsync(empresaId, [peticion], ct).ConfigureAwait(false);
        var adjudicadas = new List<Adjudicada>(elegidas.Count);
        foreach (var a in elegidas)
        {
            if (peticion.NoSeAdjudica(a.LineaId, a.OfertaId) is { } noSePuede)
            {
                return No(noSePuede);
            }

            var linea = peticion.Lineas.Single(l => l.Id == a.LineaId);
            var pendiente = linea.Pendiente(pedidos[linea.Id].Sum(p => p.EnStock));
            if (a.Cantidad <= 0m)
            {
                return No(Error.Validacion("peticion_oferta.cantidad_invalida", $"La cantidad de «{linea.Descripcion}» debe ser mayor que cero."));
            }

            if (pendiente == 0m)
            {
                return No(LineasAdjudicadas.YaAdjudicada(peticion, linea));
            }

            // Repartida entre varios, hay que decir cuánto a cada uno.
            if (a.Cantidad is null && elegidas.Count(x => x.LineaId == a.LineaId) > 1)
            {
                return No(Error.Validacion("peticion_oferta.cantidad_invalida", $"Indica la cantidad de «{linea.Descripcion}» para cada proveedor."));
            }

            adjudicadas.Add(new Adjudicada(linea, peticion.Oferta(a.OfertaId)!, a.Cantidad ?? pendiente));
        }

        var hechos = new List<PedidoDeSolicitudesDto>();
        Error? primero = null;
        foreach (var grupo in adjudicadas.GroupBy(a => a.Oferta))
        {
            var (oferta, suyas) = (grupo.Key, grupo.ToList());
            Avisar(oferta, suyas);
            var pedido = await PedidoAsync(peticion, oferta, suyas, pedidos.SelectMany(g => g).Any(p => p.OfertaId == oferta.Id), comando.Confirmar, ct).ConfigureAwait(false);
            var hecho = await _aislado.EjecutarAsync<CrearPedido, PedidoDto>(empresaId, caso => caso.EjecutarAsync(empresaId, pedido, ct)).ConfigureAwait(false);
            primero ??= hecho.EsFallo ? hecho.Error : null;
            hechos.Add(hecho.EsFallo ? new(oferta.Nombre, null, null, null, null, null, hecho.Error.Mensaje)
                : new(oferta.Nombre, hecho.Valor.Id, hecho.Valor.NumeroCompleto, hecho.Valor.Situacion, hecho.Valor.Total, hecho.Valor.Divisa, null));
            if (hecho.EsCorrecto && comando.GuardarPrecios)
            {
                await GuardarPreciosAsync(peticion, oferta, suyas, ct).ConfigureAwait(false);
            }
        }

        return hechos.TrueForAll(h => h.PedidoId is null) ? No(primero!) : Resultado.Ok<IReadOnlyList<PedidoDeSolicitudesDto>>(hechos);
    }

    private void Avisar(OfertaDeProveedor oferta, IReadOnlyList<Adjudicada> suyas)
    {
        if (oferta.Caducada(_reloj.Hoy))
        {
            _avisos.Avisar($"La oferta de {oferta.Nombre} caducó el {oferta.ValidaHasta:dd/MM/yyyy}.");
        }

        foreach (var a in suyas.Where(a => a.Cantidad < a.Precio.CantidadMinima))
        {
            _avisos.Avisar($"{oferta.Nombre} sirve «{a.Linea.Descripcion}» a ese precio a partir de {CantidadEscrita.Con(a.Precio.CantidadMinima!.Value, a.Linea.Unidad)}.");
        }
    }

    /// <param name="yaConPedido">Ya se le ha pedido algo con esta oferta: los portes van en aquel pedido.</param>
    private async Task<CrearPedidoComando> PedidoAsync(PeticionOferta peticion, OfertaDeProveedor oferta, IReadOnlyList<Adjudicada> suyas, bool yaConPedido, bool confirmar, CancellationToken ct)
    {
        var hoy = _reloj.Hoy;
        DateOnly? Entrega(Adjudicada a) => (a.Precio.PlazoDias ?? oferta.PlazoDias) is { } dias ? hoy.AddDays(dias)
            : (a.Linea.FechaNecesaria ?? peticion.FechaNecesaria) is { } fecha && fecha >= hoy ? fecha : null;
        var fechas = suyas.Select(Entrega).Distinct().ToList();

        // Los portes ofertados, además de los conceptos que la empresa añade siempre a ese proveedor.
        IReadOnlyList<ConceptoCompraComando>? conceptos = null;
        if (oferta.Portes > 0m && !yaConPedido)
        {
            var ficha = await _cabeceras.ProveedorAsync(oferta.ProveedorId, ct).ConfigureAwait(false);
            conceptos = [.. await _conceptos.DeSiempreAsync(peticion.EmpresaId, ficha, oferta.Moneda, suyas.Select(a => a.Linea.ProductoId).ToList(), ct).ConfigureAwait(false), new ConceptoCompraComando("Portes", oferta.Portes, EnCoste: true)];
        }

        return new CrearPedidoComando(oferta.ProveedorId is null ? oferta.Nombre : null, suyas.Select(a => new LineaPedidoComando(a.Linea.Descripcion, a.Cantidad, a.Precio.Precio, a.Linea.ProductoId, a.Linea.Unidad,
            a.Precio.Descuento, a.Precio.Descuento2)
        {
            LineaSolicitudId = a.Linea.LineaSolicitudId,
            Adjudicada = new LineaDeOferta(a.Linea.Id, oferta.Id),
            FechaPrevista = fechas.Count > 1 ? Entrega(a) : null,
        }).ToList(), oferta.ProveedorId, hoy, AlmacenId: peticion.AlmacenId, Incoterm: oferta.Incoterm, CentroCosteId: peticion.CentroCosteId)
        {
            FechaPrevista = fechas.Count == 1 ? fechas[0] : null,
            DireccionEntrega = peticion.DireccionEntrega,
            CompradorId = peticion.CompradorId,
            Referencia = oferta.Referencia,
            FormaPagoId = oferta.FormaPagoId,
            Divisa = oferta.Divisa,
            Cambio = oferta.CambioPactado ? oferta.Moneda.PorEuro : null,
            Conceptos = conceptos,
            Confirmar = confirmar,
        };
    }

    private async Task GuardarPreciosAsync(PeticionOferta peticion, OfertaDeProveedor oferta, IReadOnlyList<Adjudicada> suyas, CancellationToken ct)
    {
        var deArticulo = suyas.Where(a => a.Linea.ProductoId is not null).ToList();
        if (oferta.ProveedorId is not { } proveedorId || deArticulo.Count == 0)
        {
            return;
        }

        var lineas = deArticulo.Select(a => new LineaComprada(a.Linea.Id, a.Linea.ProductoId!.Value, a.Linea.Unidad, a.Linea.FactorUnidad, a.Cantidad, 0m, a.Precio.Precio, a.Precio.Descuento, a.Precio.Descuento2, null)).ToList();
        var noGuardados = await _precios.RegistrarOfertaAsync(proveedorId, _reloj.Hoy, oferta.ValidaHasta, $"Oferta {peticion.NumeroCompleto}", lineas, oferta.Moneda, ct).ConfigureAwait(false);
        foreach (var motivo in noGuardados)
        {
            _avisos.Avisar(motivo);
        }
    }

    private static Resultado<IReadOnlyList<PedidoDeSolicitudesDto>> No(Error error) => Resultado.Fallo<IReadOnlyList<PedidoDeSolicitudesDto>>(error);

    private sealed record Adjudicada(LineaPeticion Linea, OfertaDeProveedor Oferta, decimal Cantidad)
    {
        public PrecioDeOferta Precio => Oferta.De(Linea.Id)!;
    }
}
