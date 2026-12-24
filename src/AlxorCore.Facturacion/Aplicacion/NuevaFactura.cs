using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Terceros.Aplicacion;
using AlxorCore.Terceros.Dominio;

namespace AlxorCore.Facturacion.Aplicacion;

/// <summary>Con qué se empieza una factura de un cliente.</summary>
/// <param name="Propuesta">La cabecera que se le pone si no sale de ningún documento.</param>
/// <param name="Documentos">Los albaranes sin facturar, los pedidos con algo por servir y los presupuestos abiertos que se le facturan, también los de lo que recibe otro cliente; de cada clase,
/// los más antiguos primero.</param>
/// <param name="FacturarA">El cliente al que se factura lo suyo, si es otro: la factura habrá que hacérsela a él.</param>
/// <param name="Facturas">Cómo quiere sus facturas.</param>
public sealed record ParaFacturaDto(PropuestaCabecera Propuesta, IReadOnlyList<DocumentoRecuperable> Documentos, AgrupacionFactura Facturas, Guid? ActividadNegocioId, decimal PorcentajeIrpf,
    decimal DescuentoProntoPago, bool RecargoEquivalencia, ClientePagador? FacturarA = null);

/// <summary>
/// La factura que se escribe a mano: con líneas nuevas y con las que se recuperan de los albaranes, los pedidos y los presupuestos del cliente. Lo entregado
/// se cobra como dice su albarán; lo pedido y lo ofrecido, a su precio o al que se le ponga, y la mercancía sale con la factura.
/// </summary>
public sealed class NuevaFactura
{
    private readonly EmpezarAlbaran _porServir;
    private readonly IConsultaClientes _clientes;
    private readonly IRepositorioAlbaranesVenta _albaranes;
    private readonly IRepositorioPedidosVenta _pedidos;
    private readonly IRepositorioPresupuestos _presupuestos;
    private readonly CalculoPendienteFacturar _pendiente;
    private readonly CabecerasDeVenta _cabeceras;
    private readonly PagadoresDeVenta _pagadores;
    private readonly EmitirFactura _emitir;
    private readonly IReservasStock _reservas;
    private readonly IAvisosPeticion _avisos;
    private readonly IReloj _reloj;

    public NuevaFactura(EmpezarAlbaran porServir, IConsultaClientes clientes, IRepositorioAlbaranesVenta albaranes, IRepositorioPedidosVenta pedidos, IRepositorioPresupuestos presupuestos,
        CalculoPendienteFacturar pendiente, CabecerasDeVenta cabeceras, PagadoresDeVenta pagadores, EmitirFactura emitir, IReservasStock reservas, IAvisosPeticion avisos, IReloj reloj)
    {
        _porServir = porServir;
        _clientes = clientes;
        _albaranes = albaranes;
        _pedidos = pedidos;
        _presupuestos = presupuestos;
        _pendiente = pendiente;
        _cabeceras = cabeceras;
        _pagadores = pagadores;
        _emitir = emitir;
        _reservas = reservas;
        _avisos = avisos;
        _reloj = reloj;
    }

    /// <summary>Lo habitual en el cliente y todo lo que se le puede facturar.</summary>
    public async Task<Resultado<ParaFacturaDto>> EmpezarAsync(Guid empresaId, Guid clienteId, CancellationToken ct = default)
    {
        var porServir = await _porServir.ParaFacturarAsync(empresaId, clienteId, ct).ConfigureAwait(false);
        if (porServir.EsFallo)
        {
            return Resultado.Fallo<ParaFacturaDto>(porServir.Error);
        }

        var cliente = (await _clientes.ObtenerAsync(clienteId, ct).ConfigureAwait(false))!;
        var albaranes = await _albaranes.ListarPendientesAsync(empresaId, clienteId, PapelCliente.Paga, ct).ConfigureAwait(false);
        var pedidos = (await _pedidos.ListarPorIdsAsync(empresaId, albaranes.SelectMany(a => a.PedidoIds).Distinct().ToList(), ct).ConfigureAwait(false)).ToDictionary(p => p.Id);
        return Resultado.Ok(new ParaFacturaDto(porServir.Valor.Propuesta, [.. albaranes.Select(a => Recuperable(a, pedidos)).Where(d => d.Lineas.Count > 0), .. porServir.Valor.Documentos], cliente.AgrupacionFactura,
            cliente.ActividadNegocioId, cliente.PorcentajeIrpfDefecto, cliente.DescuentoProntoPago, cliente.RecargoEquivalencia, porServir.Valor.Propuesta.FacturarA));
    }

    private static DocumentoRecuperable Recuperable(AlbaranVenta a, Dictionary<Guid, PedidoVenta> pedidos)
    {
        var lineas = a.Lineas.Where(l => l.PendienteFacturar > 0m).Select(l =>
        {
            var pedido = l.PedidoId is { } id ? pedidos.GetValueOrDefault(id) : null;
            return new LineaRecuperable(l.Id, l.ProductoId, l.Descripcion, l.Cantidad, l.CantidadFacturada, l.PendienteFacturar, l.PrecioUnitario ?? 0m, l.PorcentajeDescuento, l.CodigoIva, l.ReferenciaCliente, l.Kit is not null)
            {
                PedidoNumero = pedido?.NumeroCompleto,
                SinPrecio = l.PrecioUnitario is null,
                SuReferencia = FacturarAlbaranesVenta.SuReferencia(a, pedido),
            };
        }).ToList();
        return new DocumentoRecuperable(a.Id, "Albarán", a.NumeroCompleto, a.Fecha, null, a.Base, a.ComercialId, a.AlmacenId, a.DireccionEnvio, a.Incoterm, a.TransportistaId, a.Portes, a.CentroCosteId, a.Observaciones, lineas,
            Referencia: a.Referencia, FormaPagoId: a.FormaPagoId)
        {
            NotasInternas = a.NotasInternas,
            Cliente = new ClientePagador(a.ClienteId, a.ClienteNombre),
            FacturarA = DocumentoRecuperable.OtroPagador(a),
            Divisa = a.Divisa,
            Cambio = a.Moneda.PorEuro,
            CambioPactado = a.CambioPactado,
            Impedimento = a.PuedeFacturarse() is { EsFallo: true, Error: var error } ? error.Mensaje : null,
        };
    }

    /// <summary>Cómo quedaría, con las mismas comprobaciones que al emitirla. No guarda nada.</summary>
    /// <param name="solicitanteUsuarioId">Quien la escribe: por su importe puede necesitar que la apruebe otra persona.</param>
    public async Task<Resultado<FacturaNuevaPrevista>> PreverAsync(Guid empresaId, EmitirFacturaComando comando, Guid solicitanteUsuarioId, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(comando);
        var preparada = await PrepararAsync(empresaId, comando, ct).ConfigureAwait(false);
        if (preparada.EsFallo)
        {
            return Resultado.Fallo<FacturaNuevaPrevista>(preparada.Error);
        }

        var (conDatos, documentos, origen) = preparada.Valor;
        var prevista = await _emitir.PreverNuevaAsync(empresaId, conDatos, solicitanteUsuarioId, origen, ct).ConfigureAwait(false);

        // Lo que habría que avisar al emitirla se dice con el resultado: se calcula a cada cambio y no es momento de sacar mensajes.
        var dichos = _avisos.Recoger();
        return prevista.EsFallo ? prevista : Resultado.Ok(prevista.Valor with { Avisos = [.. prevista.Valor.Avisos, .. dichos], CargosFijos = documentos?.CargosFijos() ?? [] });
    }

    /// <param name="solicitanteUsuarioId">Vacío si ya se ha aprobado.</param>
    public async Task<Resultado<FacturaDto>> EmitirAsync(Guid empresaId, EmitirFacturaComando comando, Guid solicitanteUsuarioId, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(comando);
        if (comando.Lineas?.Any(l => l.SaleDeOtroDocumento) != true)
        {
            return await _emitir.EjecutarAsync(empresaId, comando, solicitanteUsuarioId, ct).ConfigureAwait(false);
        }

        await _albaranes.BloquearAsync(empresaId, ct).ConfigureAwait(false);
        var preparada = await PrepararAsync(empresaId, comando, ct).ConfigureAwait(false);
        if (preparada.EsFallo)
        {
            return Resultado.Fallo<FacturaDto>(preparada.Error);
        }

        var (conDatos, documentos, origen) = preparada.Valor;
        var emitida = await _emitir.DeDocumentosAsync(empresaId, conDatos, solicitanteUsuarioId, origen!, ct).ConfigureAwait(false);
        if (emitida.EsFallo)
        {
            return emitida;
        }

        // De un pedido entregado del todo no ha de quedar nada reservado.
        foreach (var pedido in documentos!.Pedidos.Where(p => p.Lineas.All(l => l.PendienteServir <= 0m)))
        {
            await _reservas.LiberarPorOrigenAsync(empresaId, DecidirPedidoVenta.OrigenReserva, pedido.Id, ct).ConfigureAwait(false);
        }

        return emitida;
    }

    private async Task<Resultado<(EmitirFacturaComando Comando, DocumentosEnFactura? Documentos, OrigenFactura? Origen)>> PrepararAsync(Guid empresaId, EmitirFacturaComando comando, CancellationToken ct)
    {
        static Resultado<(EmitirFacturaComando, DocumentosEnFactura?, OrigenFactura?)> No(Error error) => Resultado.Fallo<(EmitirFacturaComando, DocumentosEnFactura?, OrigenFactura?)>(error);

        var pedidas = comando.Lineas ?? [];
        if (!pedidas.Any(l => l.SaleDeOtroDocumento))
        {
            return Resultado.Ok<(EmitirFacturaComando, DocumentosEnFactura?, OrigenFactura?)>((comando, null, null));
        }

        var cargados = await CargarAsync(empresaId, comando, ct).ConfigureAwait(false);
        if (cargados.EsFallo)
        {
            return No(cargados.Error);
        }

        var deQue = cargados.Valor;
        var recuperadas = Recuperar(pedidas, deQue);
        if (recuperadas.EsFallo)
        {
            return No(recuperadas.Error);
        }

        var r = recuperadas.Valor;
        var documentos = new DocumentosEnFactura(r.Entregas, r.Directas, r.Ofrecidas, deQue.Pedidos.Values, deQue.Presupuestos.Values, pedidas.Count, comando.SinCargosFijosDe);
        var conCabecera = await CabeceraAsync(empresaId, comando with { Lineas = r.Lineas }, r, ct).ConfigureAwait(false);
        if (conCabecera.EsFallo)
        {
            return No(conCabecera.Error);
        }

        // Lo que estos documentos ya sumaban en el riesgo del cliente deja de estar pendiente: no se cuenta dos veces.
        var cliente = documentos.Pagadores().Any(id => id != comando.ClienteId) ? await _clientes.ObtenerAsync(comando.ClienteId, ct).ConfigureAwait(false) : null;
        var conOtroIva = cliente is null ? null : await _pagadores.ConOtroIvaAsync(cliente, documentos.Pagadores(), ct).ConfigureAwait(false);
        var origen = new OrigenFactura(await _pendiente.ImporteAsync(empresaId, documentos.YaEntregado(), ct).ConfigureAwait(false), f => documentos.Anotar(f.Id), Cargos: documentos.Cargos(conOtroIva))
        {
            YaPedido = await _pendiente.ImporteAsync(empresaId, documentos.YaPedido(), ct).ConfigureAwait(false),
            Vienen = documentos.DeDonde(),
            Acordados = r.Acordados,
            Suyos = r.Cabeceras.SelectMany(c => new[] { c.ComercialId, c.AlmacenId, c.TransportistaId, c.CentroCosteId, c.FormaPagoId }).OfType<Guid>().ToHashSet(),
        };
        foreach (var caducado in r.Ofrecidas.Select(o => o.Presupuesto).Distinct().Where(p => p.Caducado(_reloj.Hoy)))
        {
            _avisos.Avisar($"El presupuesto {caducado.NumeroCompleto} valía hasta el {caducado.Validez:dd/MM/yyyy}: se factura con sus precios.");
        }

        return Resultado.Ok<(EmitirFacturaComando, DocumentosEnFactura?, OrigenFactura?)>((conCabecera.Valor, documentos, origen));
    }

    // ------------------------------------------------------------------------- Los documentos

    private sealed record DocumentosCargados(Dictionary<Guid, AlbaranVenta> Albaranes, Dictionary<Guid, PedidoVenta> Pedidos, Dictionary<Guid, Presupuesto> Presupuestos);

    /// <summary>Los albaranes, los pedidos y los presupuestos de las líneas, que han de ser del cliente y poderse facturar, y los pedidos y presupuestos de los que salieron esos albaranes.</summary>
    private async Task<Resultado<DocumentosCargados>> CargarAsync(Guid empresaId, EmitirFacturaComando comando, CancellationToken ct)
    {
        static Resultado<DocumentosCargados> No(Error error) => Resultado.Fallo<DocumentosCargados>(error);

        var lineas = comando.Lineas;
        if (lineas.Any(l => (l.LineaAlbaranId is null ? 0 : 1) + (l.LineaPedidoId is null ? 0 : 1) + (l.LineaPresupuestoId is null ? 0 : 1) > 1))
        {
            return No(Error.Validacion("factura.linea_de_varios", "Cada línea procede de un solo documento: un albarán, un pedido o un presupuesto."));
        }

        var deAlbaranes = lineas.Where(l => l.LineaAlbaranId is not null).Select(l => l.AlbaranId ?? Guid.Empty).Distinct().ToList();
        var dePedidos = lineas.Where(l => l.LineaPedidoId is not null).Select(l => l.PedidoId ?? Guid.Empty).Distinct().ToList();
        var dePresupuestos = lineas.Where(l => l.LineaPresupuestoId is not null).Select(l => l.PresupuestoId ?? Guid.Empty).Distinct().ToList();

        var albaranes = (await _albaranes.ListarPorIdsAsync(empresaId, deAlbaranes, ct).ConfigureAwait(false)).ToDictionary(a => a.Id);
        var elegidas = lineas.Select(l => l.LineaAlbaranId).OfType<Guid>().ToHashSet();
        var entregadas = albaranes.Values.SelectMany(a => a.Lineas).Where(l => elegidas.Contains(l.Id)).ToList();
        var pedidos = (await _pedidos.ListarPorIdsAsync(empresaId, dePedidos.Union(entregadas.Select(l => l.PedidoId).OfType<Guid>()).ToList(), ct).ConfigureAwait(false)).ToDictionary(p => p.Id);
        var presupuestos = (await _presupuestos.ListarPorIdsAsync(empresaId, dePresupuestos.Union(entregadas.Where(l => l.PedidoId is null).Select(l => l.PresupuestoId).OfType<Guid>()).ToList(), ct).ConfigureAwait(false))
            .ToDictionary(p => p.Id);

        foreach (var id in deAlbaranes)
        {
            if (!albaranes.TryGetValue(id, out var a))
            {
                return No(ObtenerAlbaranVenta.NoExiste());
            }

            if (a.PagadorId != comando.ClienteId)
            {
                return No(DeOtroCliente("albarán", a.NumeroCompleto, a));
            }

            if (a.PuedeFacturarse() is { EsFallo: true } no)
            {
                return No(no.Error);
            }
        }

        foreach (var id in dePedidos)
        {
            if (!pedidos.TryGetValue(id, out var p))
            {
                return No(Error.NoEncontrado("pedidoventa.no_encontrado", "No se encontró el pedido."));
            }

            if (p.PagadorId != comando.ClienteId)
            {
                return No(DeOtroCliente("pedido", p.NumeroCompleto, p));
            }

            if (p.PuedeFacturarseSinEntregar() is { EsFallo: true } no)
            {
                return No(no.Error);
            }
        }

        foreach (var id in dePresupuestos)
        {
            if (!presupuestos.TryGetValue(id, out var p))
            {
                return No(DecidirPresupuesto.NoExiste());
            }

            if (p.PagadorId != comando.ClienteId)
            {
                return No(DeOtroCliente("presupuesto", p.NumeroCompleto, p));
            }

            if (p.PuedePedirse() is { EsFallo: true } no)
            {
                return No(no.Error);
            }
        }

        var fecha = comando.FechaEmision ?? _reloj.Hoy;
        return albaranes.Values.MaxBy(a => a.Fecha) is { } ultimo && ultimo.Fecha > fecha
            ? No(Error.Validacion("albaranventa.fecha_factura", $"El albarán {ultimo.NumeroCompleto} es del {ultimo.Fecha:dd/MM/yyyy}: la factura no puede tener una fecha anterior."))
            : Resultado.Ok(new DocumentosCargados(albaranes, pedidos, presupuestos));

        static Error DeOtroCliente(string documento, string numero, IDocumentoConPagador deQuien) => Error.Validacion("factura.otro_cliente", deQuien.FacturarAId is null
            ? $"El {documento} {numero} es de {deQuien.ClienteNombre}: cada factura va a un solo cliente."
            : $"El {documento} {numero} es de {deQuien.ClienteNombre} y se factura a {deQuien.PagadorNombre}: crea la factura a ese cliente.");
    }

    /// <summary>Lo que dice la cabecera de un documento que se factura.</summary>
    /// <param name="Cual">«El albarán A2026/3».</param>
    /// <param name="ClienteId">El que lo recibe.</param>
    private sealed record CabeceraDeOrigen(string Cual, Guid ClienteId, Guid? ComercialId, Guid? AlmacenId, string? DireccionEnvio, string? Incoterm, Guid? TransportistaId, PortesFactura Portes, Guid? CentroCosteId,
        string? Observaciones, Guid? FormaPagoId, string? FormaPagoNombre);

    private sealed record Recuperadas(List<LineaComando> Lineas, List<EntregaAFacturar> Entregas, List<PedidoAFacturar> Directas, List<PresupuestoAFacturar> Ofrecidas, List<PrecioAcordado> Acordados,
        List<CabeceraDeOrigen> Cabeceras);

    /// <summary>Cada línea con lo que dice el documento del que sale. Las que no salen de ninguno se quedan como están.</summary>
    private static Resultado<Recuperadas> Recuperar(IReadOnlyList<LineaComando> pedidas, DocumentosCargados deQue)
    {
        static Resultado<Recuperadas> No(Error error) => Resultado.Fallo<Recuperadas>(error);

        var r = new Recuperadas([], [], [], [], [], []);
        foreach (var l in pedidas)
        {
            if (l.SaleDeOtroDocumento && l.Cantidad <= 0m)
            {
                return No(Error.Validacion("factura.cantidad_recuperada", "Indica la cantidad a facturar de cada línea recuperada."));
            }

            if (l.LineaAlbaranId is { } lineaAlbaran)
            {
                var albaran = deQue.Albaranes[l.AlbaranId!.Value];
                if (albaran.Lineas.FirstOrDefault(x => x.Id == lineaAlbaran) is not { } linea)
                {
                    return No(Error.Validacion("albaranventa.linea_desconocida", $"Una de las líneas no es del albarán {albaran.NumeroCompleto}."));
                }

                var entrega = new EntregaAFacturar(albaran, linea, l.Cantidad);
                r.Entregas.Add(entrega);
                r.Lineas.Add(DocumentosEnFactura.Linea(entrega, linea.PedidoId is { } id ? deQue.Pedidos.GetValueOrDefault(id) : null, Texto(l.Descripcion)) with { AlbaranId = albaran.Id, LineaAlbaranId = linea.Id });
                Acordar(linea.ProductoId, linea.PrecioUnitario ?? 0m, linea.PorcentajeDescuento);
            }
            else if (l.LineaPedidoId is { } lineaPedido)
            {
                var pedido = deQue.Pedidos[l.PedidoId!.Value];
                if (pedido.Lineas.FirstOrDefault(x => x.Id == lineaPedido) is not { } linea)
                {
                    return No(Error.Validacion("pedidoventa.linea_desconocida", $"Una de las líneas no es del pedido {pedido.NumeroCompleto}."));
                }

                var suya = ConLoSuyo(l, linea.Descripcion, linea.PrecioUnitario, linea.PorcentajeDescuento, linea.CodigoIva, linea.ProductoId, linea.Instantanea(),
                    new OrigenDeLinea(null, new PedidoDeLinea(pedido.Id, pedido.NumeroCompleto), pedido.Referencia, Entregado: ReceptorDeLinea.De(pedido)));
                var directa = new PedidoAFacturar(pedido, linea, l.Cantidad, linea.ParaCargos(l.Cantidad) with { Precio = suya.PrecioUnitario, Descuento = suya.PorcentajeDescuento ?? 0m });
                r.Directas.Add(directa);
                r.Lineas.Add(suya with { Id = directa.LineaFacturaId });
                Acordar(linea.ProductoId, linea.PrecioUnitario, linea.PorcentajeDescuento);
            }
            else if (l.LineaPresupuestoId is { } lineaPresupuesto)
            {
                var presupuesto = deQue.Presupuestos[l.PresupuestoId!.Value];
                if (presupuesto.Lineas.FirstOrDefault(x => x.Id == lineaPresupuesto) is not { } linea)
                {
                    return No(Error.Validacion("presupuesto.linea_desconocida", $"Una de las líneas no es del presupuesto {presupuesto.NumeroCompleto}."));
                }

                var suya = ConLoSuyo(l, linea.Descripcion, linea.PrecioUnitario, linea.PorcentajeDescuento, linea.CodigoIva, linea.ProductoId, linea.Instantanea(),
                    new OrigenDeLinea(null, null, presupuesto.Cabecera?.Referencia, new PresupuestoDeLinea(presupuesto.Id, presupuesto.NumeroCompleto, linea.Id), ReceptorDeLinea.De(presupuesto)));
                var ofrecida = new PresupuestoAFacturar(presupuesto, linea, l.Cantidad, linea.ParaCargos(l.Cantidad) with { Precio = suya.PrecioUnitario, Descuento = suya.PorcentajeDescuento ?? 0m });
                r.Ofrecidas.Add(ofrecida);
                r.Lineas.Add(suya with { Id = ofrecida.LineaFacturaId });
                Acordar(linea.ProductoId, linea.PrecioUnitario, linea.PorcentajeDescuento);
            }
            else
            {
                r.Lineas.Add(l);
            }
        }

        // De una línea se puede facturar parte en varias: cuenta lo que suman.
        var deMas = r.Entregas.GroupBy(e => e.Linea).Where(g => g.Sum(e => e.Cantidad) > g.Key.PendienteFacturar)
                .Select(g => Quedan("albaranventa.cantidad_factura", g.Key.Descripcion, g.Key.PendienteFacturar, "pendientes de facturar en el albarán", g.First().Albaran.NumeroCompleto))
            .Concat(r.Directas.GroupBy(d => d.Linea).Where(g => g.Sum(d => d.Cantidad) > g.Key.PendienteServir)
                .Select(g => Quedan("pedidoventa.cantidad_factura", g.Key.Descripcion, g.Key.PendienteServir, "por entregar en el pedido", g.First().Pedido.NumeroCompleto)))
            .Concat(r.Ofrecidas.GroupBy(o => o.Linea).Where(g => g.Sum(o => o.Cantidad) > g.Key.Pendiente)
                .Select(g => Quedan("presupuesto.cantidad_factura", g.Key.Descripcion, g.Key.Pendiente, "en el presupuesto", g.First().Presupuesto.NumeroCompleto)))
            .FirstOrDefault();
        if (deMas is not null)
        {
            return No(deMas);
        }

        r.Cabeceras.AddRange(r.Entregas.Select(e => e.Albaran).Distinct().Select(a => new CabeceraDeOrigen($"El albarán {a.NumeroCompleto}", a.ClienteId, a.ComercialId, a.AlmacenId, a.DireccionEnvio, a.Incoterm, a.TransportistaId, a.Portes,
            a.CentroCosteId, a.Observaciones, a.FormaPagoId, a.FormaPagoNombre)));
        r.Cabeceras.AddRange(r.Directas.Select(d => d.Pedido).Distinct().Select(p => new CabeceraDeOrigen($"El pedido {p.NumeroCompleto}", p.ClienteId, p.ComercialId, p.AlmacenId, p.DireccionEnvio, p.Incoterm, p.TransportistaId, p.Portes,
            p.CentroCosteId, p.Observaciones, p.FormaPagoId, p.FormaPagoNombre)));
        r.Cabeceras.AddRange(r.Ofrecidas.Select(o => o.Presupuesto).Distinct().Where(p => p.Cabecera is not null).Select(p => (p, c: p.Cabecera!)).Select(x => new CabeceraDeOrigen($"El presupuesto {x.p.NumeroCompleto}",
            x.p.ClienteId, x.c.ComercialId, x.c.AlmacenId, x.c.DireccionEnvio, x.c.Incoterm, x.c.TransportistaId, x.c.Portes, x.c.CentroCosteId, x.c.Observaciones, x.c.FormaPagoId, x.c.FormaPagoNombre)));
        return Resultado.Ok(r);

        void Acordar(Guid? productoId, decimal precio, decimal descuento)
        {
            if (productoId is { } id)
            {
                r.Acordados.Add(new PrecioAcordado(id, precio, descuento));
            }
        }

        static Error Quedan(string codigo, string descripcion, decimal quedan, string donde, string numero) =>
            Error.Validacion(codigo, $"«{descripcion}»: quedan {quedan.EnEspanol()} {donde} {numero}.");
    }

    /// <summary>Lo que se pide de una línea de un pedido o de un presupuesto, completado con lo que dice. Con otro precio, deja de llevar dentro sus cargos.</summary>
    private static LineaComando ConLoSuyo(LineaComando l, string descripcion, decimal precio, decimal descuento, string codigoIva, Guid? productoId, InstantaneaDeLinea instantanea, OrigenDeLinea origen)
    {
        var (elegido, suDescuento) = l.PrecioUnitario is { } puesto ? (puesto, l.PorcentajeDescuento ?? 0m) : (precio, l.PorcentajeDescuento ?? descuento);
        return l with
        {
            Descripcion = Texto(l.Descripcion) ?? descripcion,
            PrecioUnitario = elegido,
            PorcentajeDescuento = suDescuento,
            CodigoIva = Texto(l.CodigoIva) ?? codigoIva,
            ProductoId = productoId,
            CosteUnitario = null,
            UnidadPrecio = null,
            PrecioEnUnidadPrecio = null,
            FactorPrecio = 1m,
            Servicio = false,
            CantidadEntregada = 0m,
            Instantanea = Redondeo.PrecioLinea(elegido) == Redondeo.PrecioLinea(precio) ? instantanea : instantanea.ConOtroPrecio(),
            Origen = origen,
        };
    }

    private static string? Texto(string? texto) => string.IsNullOrWhiteSpace(texto) ? null : texto.Trim();

    // ------------------------------------------------------------------------- La cabecera

    /// <summary>Lo que no se dice de la cabecera lo ponen los documentos, si coinciden; si no, la ficha del cliente.</summary>
    private async Task<Resultado<EmitirFacturaComando>> CabeceraAsync(Guid empresaId, EmitirFacturaComando comando, Recuperadas r, CancellationToken ct)
    {
        var suyas = r.Cabeceras;
        if (suyas.Count == 0)
        {
            return Resultado.Ok(comando);
        }

        var formaPago = comando.FormaPagoId is { } dicha ? Resultado.Ok<Guid?>(dicha)
            : await _cabeceras.FormaPagoComunAsync(empresaId, comando.ClienteId, suyas.ConvertAll(c => (c.Cual, c.FormaPagoId, c.FormaPagoNombre)), "factura.formas_pago", ct).ConfigureAwait(false);
        if (formaPago.EsFallo)
        {
            return Resultado.Fallo<EmitirFacturaComando>(formaPago.Error);
        }

        var primera = suyas[0];
        bool Igual<T>(Func<CabeceraDeOrigen, T> dato) => suyas.TrueForAll(c => EqualityComparer<T>.Default.Equals(dato(c), dato(primera)));

        // De lo que recibe otro cliente, el comercial y el transportista del que paga no tienen que ver.
        Guid? ninguno = suyas.Exists(c => c.ClienteId != comando.ClienteId) ? Guid.Empty : null;
        var referencias = r.Lineas.Select(l => l.Origen?.SuReferencia).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        return Resultado.Ok(comando with
        {
            // Lo entregado se devengó al entregarlo: si la factura solo lleva eso, su fecha de operación es la de la última entrega.
            FechaOperacion = comando.FechaOperacion ?? (r.Entregas.Count == r.Lineas.Count ? r.Entregas.Max(e => e.Albaran.Fecha) : null),
            FormaPagoId = formaPago.Valor,
            Referencia = comando.Referencia ?? (referencias is [{ } unica] ? unica : null),
            Observaciones = comando.Observaciones ?? string.Join("\n", suyas.Select(c => c.Observaciones).OfType<string>().Distinct(StringComparer.Ordinal)),
            ComercialId = comando.ComercialId ?? (Igual(c => c.ComercialId) ? primera.ComercialId : null) ?? ninguno,
            AlmacenId = comando.AlmacenId ?? (Igual(c => c.AlmacenId) ? primera.AlmacenId : null),
            DireccionEnvio = comando.DireccionEnvio ?? (Igual(c => (c.ClienteId, c.DireccionEnvio)) ? primera.DireccionEnvio : null),
            Incoterm = comando.Incoterm ?? (Igual(c => c.Incoterm) ? primera.Incoterm ?? string.Empty : null),
            TransportistaId = comando.TransportistaId ?? (Igual(c => c.TransportistaId) ? primera.TransportistaId : null) ?? ninguno,
            Portes = comando.Portes ?? (Igual(c => c.Portes) ? primera.Portes : null),
            CentroCosteId = comando.CentroCosteId ?? (Igual(c => c.CentroCosteId) ? primera.CentroCosteId : null),
        });
    }
}
