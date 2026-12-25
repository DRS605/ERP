using AlxorCore.Documentos.Aplicacion;
using AlxorCore.Documentos.Disenos;
using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Organizacion.Aplicacion.Modelos;

namespace AlxorCore.Documentos.Infraestructura.Impresos;

/// <summary>Pasa cada documento a lo que se dibuja: sus bloques, y el valor de cada campo con el que se diseña.</summary>
internal static partial class VistasDeDocumentos
{
    /// <summary>Lo que tiene toda línea.</summary>
    private sealed record LineaVista(string Descripcion, decimal? Cantidad, Guid? ProductoId = null)
    {
        public decimal? Precio { get; init; }

        public decimal Descuento { get; init; }

        public string? CodigoIva { get; init; }

        public decimal? PorcentajeIva { get; init; }

        public decimal? Base { get; init; }

        public bool EsConcepto { get; init; }

        public string? ReferenciaCliente { get; init; }

        public KitDeLinea? Kit { get; init; }

        /// <summary>Debajo de la descripción, además de la referencia del cliente y de los componentes.</summary>
        public IReadOnlyList<string> Detalles { get; init; } = [];

        public string? Origen { get; init; }

        /// <summary>Los campos que solo tiene ese documento.</summary>
        public IEnumerable<(string Campo, object? Valor)> Otros { get; init; } = [];
    }

    // ------------------------------------------------------------------------- Presupuesto

    public static DocumentoVisto De(PresupuestoImpreso impreso, EmpresaDto emisor)
    {
        var p = impreso.Presupuesto;
        var (t, apoyo, cabecera) = (TextosImpreso.De(impreso.Idioma), Apoyo(impreso.Ajuste), p.Cabecera);
        var aparte = PlantillaImpreso.Aparte(p.Cargos);
        var impuesto = t[Impuesto.NombreDe(p.Lineas.Select(l => l.CodigoIva).Concat(aparte.Select(c => c.CodigoIva)))];
        var sustituido = p.Estado == nameof(EstadoPresupuesto.Sustituido);
        var titulo = new TituloImpreso(t["Presupuesto"], p.NumeroCompleto, t.Dia(p.Fecha))
        {
            Anulado = sustituido ? t["Sustituido"] : null,
            Notas = sustituido ? [] : [t.Con("Válido hasta el {0}", t.Dia(p.Validez))],
        };
        var valores = Comunes(t, emisor, titulo, p.Fecha, impreso.Cliente, impreso.FacturarA, apoyo);
        Importes(valores, t, p.Totales, p.NetoLineas, p.Cargos, p.Divisa, p.Cambio, impuesto, p.Lineas.Any(l => l.PorcentajeDescuento != 0m));
        Poner(valores,
            ("Referencia", cabecera?.Referencia), ("Observaciones", cabecera?.Observaciones), ("Validez", p.Validez), ("AtencionDe", cabecera?.AtencionDe), ("PlazoEntrega", cabecera?.PlazoEntrega),
            ("Version", (decimal)p.Version), ("Abierto", p.Abierto), ("Comercial", cabecera?.ComercialNombre), ("Almacen", cabecera?.AlmacenNombre), ("Transportista", cabecera?.TransportistaNombre),
            ("Incoterm", cabecera?.Incoterm), ("Portes", PlantillaImpreso.EscribirPortes(t, cabecera?.Portes ?? PortesFactura.NoAplica)), ("FormaPago", cabecera?.FormaPagoNombre ?? p.FormaPagoCliente),
            ("Entrega.Domicilio", Domicilio(t, cabecera?.DireccionEnvio)));

        var visto = new DocumentoVisto(TipoImpreso.Presupuesto, t, emisor, titulo, impreso.Cliente, valores)
        {
            FacturarA = impreso.FacturarA, Envio = cabecera?.DireccionEnvio, Impuesto = impuesto, Divisa = p.Divisa, Cuadro = Cuadro(p.Totales), Total = p.Totales.Total, EtiquetaTotal = t["Total"],
            Sumas = Sumas(t, p.Totales, p.NetoLineas, p.Cargos, impuesto), Menciones = Menciones(p.MencionPlastico),
        };
        visto.Poner(CamposDeImpreso.Linea, p.Lineas.SelectMany(l => ConConceptos(t, apoyo, new LineaVista(l.Descripcion, l.Cantidad, l.ProductoId)
        {
            Precio = l.PrecioUnitario, Descuento = l.PorcentajeDescuento, CodigoIva = l.CodigoIva, PorcentajeIva = l.PorcentajeIva, Base = l.Base, ReferenciaCliente = l.ReferenciaCliente, Kit = l.Kit,
        }, l.Id, p.Cargos, Porcentajes(p.Totales))));
        visto.Poner(CamposDeImpreso.Impuesto, FilasDeImpuestos(t, visto.Cuadro));
        return visto;
    }

    // ------------------------------------------------------------------------- Pedido

    public static DocumentoVisto De(PedidoImpreso impreso, EmpresaDto emisor)
    {
        var p = impreso.Pedido;
        var (t, apoyo, borrador) = (TextosImpreso.De(impreso.Idioma), Apoyo(impreso.Ajuste), p.Estado == nameof(EstadoPedidoVenta.Borrador));
        var impuesto = t[p.Lineas.Any(l => Impuesto.EsIgic(l.CodigoIva)) ? "IGIC" : "IVA"];
        var titulo = new TituloImpreso(t["Pedido"], p.NumeroCompleto, t.Dia(p.Fecha))
        {
            Anulado = p.Estado == nameof(EstadoPedidoVenta.Cancelado) ? t["Cancelado"] : null, Notas = borrador ? [t["Borrador, sin confirmar"]] : [],
        };
        var totales = p.Totales;
        var porcentajes = Porcentajes(totales);
        var lineas = p.Total - p.TotalCargos;
        var valores = Comunes(t, emisor, titulo, p.Fecha, impreso.Cliente, impreso.FacturarA, apoyo);
        Importes(valores, t, totales, lineas, p.Cargos, p.Divisa, p.Cambio, impuesto, p.Lineas.Any(l => l.PorcentajeDescuento != 0m));
        Poner(valores,
            ("Referencia", p.Referencia), ("Observaciones", p.Observaciones), ("FechaEntrega", p.FechaEntrega), ("PedidoPor", p.SolicitadoPor), ("EsBorrador", borrador), ("Comercial", p.ComercialNombre),
            ("Almacen", p.AlmacenNombre), ("Transportista", p.TransportistaNombre), ("Incoterm", p.Incoterm), ("Portes", PlantillaImpreso.EscribirPortes(t, p.Portes)),
            ("FormaPago", p.FormaPagoNombre ?? p.FormaPagoCliente), ("Entrega.Domicilio", Domicilio(t, p.DireccionEnvio)));

        var visto = new DocumentoVisto(TipoImpreso.PedidoVenta, t, emisor, titulo, impreso.Cliente, valores)
        {
            FacturarA = impreso.FacturarA, Envio = p.DireccionEnvio, Impuesto = impuesto, Divisa = p.Divisa, Cuadro = Cuadro(totales), Total = totales?.Total ?? p.Total,
            EtiquetaTotal = t[totales is null ? "Total sin IVA" : "Total"],
            Sumas = totales is null ? PlantillaImpreso.SumaConCargos(t, lineas, p.Cargos) : Sumas(t, totales, lineas, p.Cargos, impuesto), Menciones = Menciones(p.MencionPlastico),
        };
        visto.Poner(CamposDeImpreso.Linea, p.Lineas.SelectMany(l => ConConceptos(t, apoyo, new LineaVista(l.Descripcion, l.Cantidad - l.CantidadAnulada, l.ProductoId)
        {
            Precio = l.PrecioUnitario, Descuento = l.PorcentajeDescuento, CodigoIva = l.CodigoIva, PorcentajeIva = porcentajes.TryGetValue(l.CodigoIva, out var iva) ? iva : null, Base = l.Base,
            ReferenciaCliente = l.ReferenciaCliente, Kit = l.Kit,
            Detalles = l.CantidadAnulada > 0m ? [t.Con("Cantidad pedida: {0}. Cantidad cancelada: {1}.", t.Cantidad(l.Cantidad), t.Cantidad(l.CantidadAnulada))] : [],
            Otros = [("Linea.CantidadPedida", l.Cantidad), ("Linea.CantidadCancelada", l.CantidadAnulada), ("Linea.CantidadServida", l.CantidadServida)],
        }, l.Id, p.Cargos, porcentajes)));
        visto.Poner(CamposDeImpreso.Impuesto, FilasDeImpuestos(t, visto.Cuadro));
        return visto;
    }

    // ------------------------------------------------------------------------- Albarán

    public static DocumentoVisto De(AlbaranImpreso impreso, EmpresaDto emisor)
    {
        var a = impreso.Albaran;
        var (t, apoyo, valorado) = (TextosImpreso.De(impreso.Idioma), Apoyo(impreso.Ajuste), impreso.Valorado);
        // Sin valorar no lleva ningún importe, los pida el diseño o no.
        var totales = valorado ? a.Totales : null;
        IReadOnlyList<CargoVentaDto> cargos = valorado ? a.Cargos : [];
        var porcentajes = Porcentajes(totales);
        var impuesto = t[a.Lineas.Any(l => Impuesto.EsIgic(l.CodigoIva)) ? "IGIC" : "IVA"];
        var titulo = new TituloImpreso(t["Albarán"], a.NumeroCompleto, t.Dia(a.Fecha)) { Anulado = a.Estado == nameof(EstadoAlbaranVenta.Anulado) ? t["Anulado"] : null };
        var valores = Comunes(t, emisor, titulo, a.Fecha, impreso.Cliente, impreso.FacturarA, apoyo);
        var netoLineas = a.Lineas.Sum(l => l.Base);
        Importes(valores, t, totales, totales is null ? null : netoLineas, cargos, a.Divisa, a.Cambio, impuesto, valorado && a.Lineas.Any(l => l.PorcentajeDescuento != 0m));
        Poner(valores,
            ("Referencia", a.Referencia), ("Observaciones", a.Observaciones), ("Pedidos", Numeros(a.Pedidos)), ("VariosPedidos", a.Pedidos.Count > 1), ("Valorado", valorado), ("Comercial", a.ComercialNombre), ("Almacen", a.AlmacenNombre),
            ("Transportista", a.TransportistaNombre), ("Incoterm", a.Incoterm), ("Portes", PlantillaImpreso.EscribirPortes(t, a.Portes)), ("Matricula", a.Matricula), ("Conductor", a.Conductor),
            ("FechaSalida", a.FechaSalida), ("FechaLlegada", a.FechaLlegada), ("Bultos", (decimal?)a.Bultos), ("Peso", a.PesoKg), ("FormaPago", a.FormaPagoNombre ?? a.FormaPagoCliente),
            ("Moneda", valorado ? t.Moneda(a.Divisa) : null), ("Entrega.Domicilio", Domicilio(t, a.DireccionEnvio)));

        var visto = new DocumentoVisto(TipoImpreso.AlbaranVenta, t, emisor, titulo, impreso.Cliente, valores)
        {
            FacturarA = impreso.FacturarA, Envio = a.DireccionEnvio, Impuesto = impuesto, Divisa = a.Divisa, Cuadro = Cuadro(totales), Total = totales?.Total, EtiquetaTotal = t["Total"],
            Sumas = totales is null ? [] : Sumas(t, totales, netoLineas, cargos, impuesto), Menciones = Menciones(a.MencionPlastico),
        };

        // Con lo de varios pedidos, lo de cada uno debajo de su número.
        var pedidos = a.Pedidos.ToDictionary(p => p.Id);
        visto.Poner(CamposDeImpreso.Linea, a.Lineas.SelectMany(l =>
        {
            var pedido = l.PedidoId is { } suyo ? pedidos.GetValueOrDefault(suyo) : null;
            var conPrecio = valorado && l.PrecioUnitario is not null;
            return ConConceptos(t, apoyo, new LineaVista(l.Descripcion, l.Cantidad, l.ProductoId)
            {
                Precio = conPrecio ? l.PrecioUnitario : null, Descuento = valorado ? l.PorcentajeDescuento : 0m, CodigoIva = l.CodigoIva,
                PorcentajeIva = conPrecio && porcentajes.TryGetValue(l.CodigoIva, out var iva) ? iva : null, Base = conPrecio ? l.Base : null, ReferenciaCliente = l.ReferenciaCliente, Kit = l.Kit,
                Detalles = l.Lotes.Select(x => t.Con("Lote {0}: {1}", x.Lote, t.Cantidad(x.Cantidad))).ToList(),
                Origen = pedido is null || pedidos.Count < 2 ? null
                    : string.Join(" · ", new[] { t.Con("Pedido {0}", pedido.Numero), PlantillaImpreso.SuReferencia(t, pedido.Referencia) }.OfType<string>()),
                Otros =
                [
                    ("Linea.PrecioPendiente", valorado && l.PrecioUnitario is null ? t["Por fijar"] : null), ("Linea.Lotes", string.Join(", ", l.Lotes.Select(x => x.Lote).Distinct())),
                    ("Linea.Pedido", pedido?.Numero), ("Linea.SuReferencia", pedido?.Referencia),
                ],
            }, l.Id, cargos, porcentajes);
        }));
        visto.Poner(CamposDeImpreso.Impuesto, FilasDeImpuestos(t, visto.Cuadro));
        return visto;
    }

    // ------------------------------------------------------------------------- Factura

    public static DocumentoVisto De(FacturaDto enEuros, EmpresaDto emisor, AjusteImpreso? ajuste)
    {
        // El cliente la ve en su moneda; el QR y el registro que comprueba la AEAT van en euros.
        var f = enEuros.EnSuMoneda();
        var (t, apoyo) = (TextosImpreso.De(f.Idioma), Apoyo(ajuste));
        var impuesto = t[ContenidoLegalFactura.NombreImpuesto(f)];
        var quienVende = ContenidoLegalFactura.EsDeLaUnionSinIva(f) && IdentificacionDocumento.De(emisor.Nif) is { Tipo: TipoIdentificacion.Nif } nif ? emisor with { Nif = "ES" + nif.Numero } : emisor;
        var anulada = ContenidoLegalFactura.EsAnulada(f);
        var titulo = new TituloImpreso(t[ContenidoLegalFactura.Titulo(f)], f.NumeroCompleto, t.Dia(f.FechaEmision)) { Anulado = anulada ? t["Anulada"] : null };
        var cliente = new DestinatarioImpreso(f.ClienteNombre, f.ClienteNif, ContenidoLegalFactura.DomicilioDestinatario(f));

        // Un abono no se paga, y la que sustituye a unos tickets ya está pagada con ellos.
        var plazos = f.Total < 0m || f.EsCanje ? []
            : f.Vencimientos is { Count: > 0 } varios ? varios.OrderBy(v => v.Fecha).ThenBy(v => v.Numero).ToList() : [new VencimientoFacturaDto(1, f.FechaVencimiento, f.Total)];
        var cuenta = anulada ? null : f.CuentaCobro;
        var periodo = f is { PeriodoDesde: { } desde, PeriodoHasta: { } hasta } ? TextoPeriodico.EnPalabras(new Periodo(desde, hasta), f.Idioma) : null;
        var valores = Comunes(t, quienVende, titulo, f.FechaEmision, cliente, null, apoyo);
        var cuadro = ContenidoLegalFactura.CuadroImpuestos(f);
        Poner(valores,
            ("Referencia", f.Referencia), ("Observaciones", f.Observaciones), ("FechaOperacion", ContenidoLegalFactura.FechaOperacionDistinta(f) ? f.FechaOperacion : null), ("PeriodoFacturado", periodo),
            ("Vencimiento", plazos is [var solo] ? solo.Fecha : null), ("EsRectificativa", ContenidoLegalFactura.EsRectificativa(f)), ("EsCanje", f.EsCanje),
            ("Rectifica", f.Rectificacion is { } r ? string.Join(", ", r.Facturas.Select(x => x.Numero)) : f.RectificaNumero),
            ("MotivoRectificacion", ContenidoLegalFactura.EsRectificativa(f) ? ContenidoLegalFactura.MotivoRectificacion(f, causa => t[causa]) : null), ("MotivoAnulacion", anulada ? f.MotivoAnulacion : null),
            ("Devolucion", f.DevolucionVentaNumero), ("Comercial", f.ComercialNombre), ("Almacen", f.AlmacenNombre), ("Transportista", f.TransportistaNombre), ("Incoterm", f.Incoterm),
            ("Portes", PlantillaImpreso.EscribirPortes(t, f.Portes)), ("FormaPago", f.Total < 0m ? null : f.FormaPagoNombre), ("ProntoPago", f.DescuentoProntoPago > 0m ? f.DescuentoProntoPago : null),
            ("Cuenta.Iban", cuenta?.IbanFormateado), ("Cuenta.Banco", cuenta?.Banco), ("Cuenta.Bic", cuenta?.Bic),
            ("NombreImpuesto", impuesto), ("HayDescuentos", ContenidoLegalFactura.HayDescuentos(f)), ("SumaLineas", f.Lineas.Sum(l => l.Base)), ("BaseImponible", f.BaseImponible), ("CuotaImpuesto", f.CuotaIva),
            ("CuotaRecargo", f.RecargoTotal), ("PorcentajeRetencion", f.RetencionIrpf != 0m ? f.PorcentajeIrpf : null), ("Retencion", f.RetencionIrpf), ("Suplidos", f.TotalSuplidos), ("Total", f.Total),
            ("Divisa", f.Divisa), ("Moneda", t.Moneda(f.Divisa)), ("Cambio", f.Cambio),
            ("Cliente.Calle", f.ClienteCalle), ("Cliente.CodigoPostal", f.ClienteCodigoPostal), ("Cliente.Poblacion", f.ClientePoblacion), ("Cliente.Provincia", f.ClienteProvincia),
            ("Cliente.Pais", Pais(t, f.ClientePais)), ("Entrega.Nombre", f.EntregadoA), ("Entrega.Domicilio", Domicilio(t, f.DireccionEnvio)));
        foreach (var propio in apoyo.CamposPropios.Where(c => c.Entidad == "factura"))
        {
            valores[propio.EnFormula] = Propio(apoyo, f.Id, propio.Clave);
        }

        var visto = new DocumentoVisto(TipoImpreso.Factura, t, quienVende, titulo, cliente, valores)
        {
            Envio = f.DireccionEnvio, Recibe = f.EntregadoA, Qr = GeneradorPdfFacturaQuestPdf.QrDeCotejo(enEuros, emisor), Impuesto = impuesto, Divisa = f.Divisa, Cuadro = cuadro, Total = f.Total,
            EtiquetaTotal = t["Total"], Avisos = Avisos(t, f, impuesto), EnEuros = f.EnDivisa is null ? null : enEuros, Plazos = plazos, Cuenta = cuenta,
            Sumas =
            [
                (t["Base imponible"], f.BaseImponible),
                (impuesto, f.CuotaIva),
                .. f.RecargoTotal != 0m ? [(t["Recargo de equivalencia"], f.RecargoTotal)] : Array.Empty<(string, decimal)>(),
                .. f.RetencionIrpf != 0m ? [(t.Con("Retención IRPF ({0})", t.Porcentaje(f.PorcentajeIrpf)), -f.RetencionIrpf)] : Array.Empty<(string, decimal)>(),
                .. f.Suplidos.Select(s => (PlantillaImpreso.Suplido(t, s.Concepto, s.Justificante), s.Importe)),
            ],
            // La exención, la inversión del sujeto pasivo…, y lo que manda decir la ley del impuesto sobre los envases de plástico (art. 82.9).
            Menciones = Menciones(t.MencionFiscal(f.MencionFiscal), f.MencionPlastico),
        };

        // Los conceptos de una línea van con ella; los de toda la factura y el impuesto de los envases, que no son de ninguna, aparte.
        var suyas = f.Lineas.Select(l => l.Id).ToHashSet();
        var conceptos = f.Lineas.ToLookup(l => l.CargoDeLineaId is { } linea && suyas.Contains(linea) ? linea : (Guid?)null);
        FilaVista Fila(LineaFacturaDto l, string? origen, bool deLaDeEncima) => De(t, apoyo, new LineaVista(l.Descripcion, l.Cantidad, l.ProductoId)
        {
            Precio = l.PrecioUnitario, Descuento = l.PorcentajeDescuento, CodigoIva = l.CodigoIva, PorcentajeIva = l.PorcentajeIva, Base = l.Base, EsConcepto = l.CalculoCargo is not null,
            ReferenciaCliente = l.ReferenciaCliente, Kit = l.Kit, Origen = origen,
            Otros =
            [
                ("Linea.Albaran", l.AlbaranNumero), ("Linea.FechaAlbaran", l.AlbaranFecha), ("Linea.Pedido", l.PedidoNumero), ("Linea.Presupuesto", l.PresupuestoNumero), ("Linea.SuReferencia", l.SuReferencia),
                ("Linea.EntregadoA", l.EntregadoANombre),
            ],
        }, deLaDeEncima);
        visto.Poner(CamposDeImpreso.Linea, conceptos[null].SelectMany(l =>
        {
            var origen = PlantillaImpreso.Origen(t, l, f.EntregadoA is null);
            return conceptos[l.Id].Select(c => Fila(c, origen, true)).Prepend(Fila(l, origen, false));
        }));
        visto.Poner(CamposDeImpreso.Impuesto, FilasDeImpuestos(t, cuadro));
        visto.Poner(CamposDeImpreso.Vencimiento, plazos.Select(v => new FilaVista(new()
        {
            ["Vencimiento.Numero"] = (decimal)v.Numero, ["Vencimiento.Fecha"] = v.Fecha, ["Vencimiento.Importe"] = v.Importe,
        })));
        return visto;
    }

    /// <summary>Lo que tiene que decir una rectificativa (art. 15 del RD 1619/2012), una anulada o la que se hace a cambio de tickets.</summary>
    private static List<AvisoVisto> Avisos(TextosImpreso t, FacturaDto f, string impuesto)
    {
        var avisos = new List<AvisoVisto>();
        if (ContenidoLegalFactura.TicketsSustituidos(f, t.Dia) is { } tickets)
        {
            avisos.Add(new(PlantillaImpreso.Tinta,
                [new(t.Con(f.Canjeados.Count == 1 ? "Emitida en sustitución de la factura simplificada {0}" : "Emitida en sustitución de las facturas simplificadas {0}", tickets))]));
        }

        if (ContenidoLegalFactura.EsRectificativa(f))
        {
            var renglones = new List<RenglonAviso>();
            if (f.Rectificacion is { Facturas.Count: > 1 } varias)
            {
                // Hay que decir cuáles son todas (art. 15.4), y así se sabe cuánto le toca a cada una.
                renglones.Add(new(t["Rectifica a las facturas:"], Destacado: true));
                renglones.AddRange(varias.Facturas.Select(x =>
                    new RenglonAviso(t.Con("Factura {0} de {1}: {2}", x.Numero, t.Dia(x.Fecha), t.Importe((x.CambiaEnDivisa ?? x.Cambia ?? ImportesFactura.Cero).Total, f.Divisa)))));
            }
            else
            {
                renglones.Add(new(string.IsNullOrWhiteSpace(f.RectificaNumero) ? t["Rectifica a una factura anterior"]
                    : f.RectificaFecha is { } dia ? t.Con("Rectifica a la factura {0} de {1}", f.RectificaNumero, t.Dia(dia))
                    : t.Con("Rectifica a la factura {0}", f.RectificaNumero), Destacado: true));
            }

            if (ContenidoLegalFactura.MotivoRectificacion(f, causa => t[causa]) is { } motivo)
            {
                renglones.Add(new(t.Con("Motivo: {0}", motivo)));
            }

            // Por diferencias, el importe de la rectificación es el de la propia factura.
            if (f.Rectificacion is { Metodo: not MetodoRectificacion.Diferencias } r)
            {
                renglones.Add(new(t.Con("Importe de la rectificación: {0}", ImporteRectificacion(t, impuesto, r.Importe, f))));
            }

            // El total resta la base entera, pero lo único que cambia de lo que debe es el impuesto.
            if (ContenidoLegalFactura.ImpuestoDeImpago(f) is { } suyo)
            {
                renglones.Add(new(t.Con(suyo < 0m ? "El importe pendiente se reduce solo en el impuesto: {0}" : "A pagar con esta factura: {0}", t.Importe(Math.Abs(suyo), f.Divisa)), Destacado: true));
            }

            renglones.Add(new(t[ContenidoLegalFactura.ModalidadRectificacion(f)!], Pequeno: true));
            avisos.Add(new(PlantillaImpreso.Tinta, renglones));
        }

        if (ContenidoLegalFactura.EsAnulada(f) && !string.IsNullOrWhiteSpace(f.MotivoAnulacion))
        {
            avisos.Add(new(PlantillaImpreso.Rojo, [new(t.Con("Motivo de la anulación: {0}", f.MotivoAnulacion))]));
        }

        return avisos;
    }

    /// <summary>Lo que cambian la base, el impuesto y el total con la rectificativa.</summary>
    private static string ImporteRectificacion(TextosImpreso t, string impuesto, ImportesFactura importe, FacturaDto factura)
    {
        List<string> trozos = [$"{t["Base imponible"]} {t.Numero(importe.Base)}", $"{impuesto} {t.Numero(importe.Iva)}"];
        if (importe.Recargo != 0m)
        {
            trozos.Add($"{t["Recargo de equivalencia"]} {t.Numero(importe.Recargo)}");
        }

        if (importe.Retencion != 0m)
        {
            trozos.Add($"{t.Con("Retención IRPF ({0})", t.Porcentaje(factura.PorcentajeIrpf))} {t.Numero(-importe.Retencion)}");
        }

        if (importe.Suplidos != 0m)
        {
            trozos.Add($"{t["Suplidos"]} {t.Numero(importe.Suplidos)}");
        }

        trozos.Add($"{t["Total"]} {t.Importe(importe.Total, factura.Divisa)}");
        return string.Join(" · ", trozos);
    }

    // ------------------------------------------------------------------------- Devolución

    public static DocumentoVisto De(DevolucionImpresa impresa, EmpresaDto emisor)
    {
        var d = impresa.Devolucion;
        var (t, apoyo) = (TextosImpreso.De(impresa.Idioma), Apoyo(impresa.Ajuste));
        var porRecibir = d.Estado == EstadoDevolucionVenta.PorRecibir;
        var titulo = new TituloImpreso(t["Devolución"], d.NumeroCompleto, t.Dia(d.Fecha))
        {
            Anulado = d.Estado == EstadoDevolucionVenta.Anulada ? t["Anulada"] : null, Notas = porRecibir ? [t["Pendiente de recibir"]] : [],
        };
        var valores = Comunes(t, emisor, titulo, d.Fecha, impresa.Cliente, impresa.FacturarA, apoyo);
        Poner(valores,
            ("Referencia", d.Referencia), ("Observaciones", d.Observaciones), ("Motivo", d.Explicacion is { Length: > 0 } explicacion ? $"{d.MotivoNombre}: {explicacion}" : d.MotivoNombre),
            ("Albaranes", Numeros(d.Albaranes)), ("VariosAlbaranes", d.Albaranes.Count > 1), ("Facturas", Numeros(d.Facturas)), ("VariasFacturas", d.Facturas.Count > 1), ("Reclamacion", d.Reclamacion?.Numero), ("FechaRecepcion", d.FechaRecepcion), ("PorRecibir", porRecibir),
            ("Abonos", string.Join(", ", d.Abonos.Select(a => a.Numero))), ("Almacen", d.AlmacenNombre), ("Transportista", d.TransportistaNombre), ("Matricula", d.Matricula), ("Bultos", (decimal?)d.Bultos),
            ("Divisa", d.Divisa));

        var visto = new DocumentoVisto(TipoImpreso.DevolucionVenta, t, emisor, titulo, impresa.Cliente, valores) { FacturarA = impresa.FacturarA, Divisa = d.Divisa };
        var varios = d.Lineas.Select(DeDonde).Distinct().Skip(1).Any();
        visto.Poner(CamposDeImpreso.Linea, d.Lineas.Select(l =>
        {
            var otroMotivo = l.MotivoNombre is { } motivo && motivo != d.MotivoNombre ? motivo : null;
            return De(t, apoyo, new LineaVista(l.Descripcion, l.Cantidad, l.ProductoId)
            {
                ReferenciaCliente = l.ReferenciaCliente, Kit = l.Kit, Origen = varios ? Origen(t, l) : null,
                Detalles = new[] { l.Lote is { } lote ? t.Con("Lote {0}", lote) : null, otroMotivo is null ? null : t.Con("Motivo: {0}", otroMotivo) }.OfType<string>().ToList(),
                Otros = [("Linea.Lotes", l.Lote), ("Linea.Albaran", l.AlbaranNumero), ("Linea.FechaAlbaran", l.AlbaranFecha), ("Linea.Motivo", l.MotivoNombre ?? d.MotivoNombre)],
            }, false);
        }));
        return visto;
    }

    private static (Guid?, Guid?) DeDonde(LineaDevolucionVentaDto l) => l.AlbaranId is null ? (null, l.FacturaId) : (l.AlbaranId, null);

    /// <summary>El documento con el que salió.</summary>
    private static string Origen(TextosImpreso t, LineaDevolucionVentaDto l) =>
        l.AlbaranNumero is { } albaran ? t.Con("Albarán {0} del {1}", albaran, l.AlbaranFecha is { } dia ? t.Dia(dia) : string.Empty)
        : t.Con("Factura {0} del {1}", l.FacturaNumero ?? string.Empty, l.FacturaFecha is { } emitida ? t.Dia(emitida) : string.Empty);

    // ------------------------------------------------------------------------- Lo común

    private static DatosDeApoyo Apoyo(AjusteImpreso? ajuste) => ajuste?.Apoyo ?? DatosDeApoyo.Ninguno;

    private static void Poner(Dictionary<string, object?> valores, params (string Campo, object? Valor)[] datos)
    {
        foreach (var (campo, valor) in datos)
        {
            valores[campo] = valor;
        }
    }

    private static Dictionary<string, object?> Comunes(TextosImpreso t, EmpresaDto e, TituloImpreso titulo, DateOnly fecha, DestinatarioImpreso cliente, DestinatarioImpreso? facturarA, DatosDeApoyo apoyo)
    {
        var ficha = apoyo.Cliente;
        var valores = DeTodos(t, e, titulo, fecha);
        Poner(valores,
            ("Cliente.Nombre", cliente.Nombre), ("Cliente.Nif", cliente.Nif), ("Cliente.Domicilio", string.Join('\n', cliente.Domicilio)), ("Cliente.Codigo", ficha?.Codigo),
            ("Cliente.NombreComercial", ficha?.NombreComercial), ("Cliente.Calle", ficha?.Calle), ("Cliente.CodigoPostal", ficha?.CodigoPostal), ("Cliente.Poblacion", ficha?.Poblacion),
            ("Cliente.Provincia", ficha?.Provincia), ("Cliente.Pais", Pais(t, ficha?.Pais)), ("Cliente.Email", ficha?.Email), ("Cliente.Tipo", ficha?.Tipo), ("Cliente.Observaciones", ficha?.ObservacionesDocumentos),
            ("FacturarA.Nombre", facturarA?.Nombre), ("FacturarA.Nif", facturarA?.Nif), ("FacturarA.Domicilio", facturarA is null ? null : string.Join('\n', facturarA.Domicilio)));
        DelTercero(valores, apoyo, "cliente", ficha?.Id);
        return valores;
    }

    /// <summary>Los campos personalizados de la ficha del cliente o del proveedor.</summary>
    private static void DelTercero(Dictionary<string, object?> valores, DatosDeApoyo apoyo, string entidad, Guid? ficha)
    {
        foreach (var propio in apoyo.CamposPropios.Where(c => c.Entidad == entidad))
        {
            valores[propio.EnFormula] = ficha is { } id ? Propio(apoyo, id, propio.Clave) : null;
        }
    }

    /// <summary>Lo que tiene cualquier documento, sea de quien sea.</summary>
    private static Dictionary<string, object?> DeTodos(TextosImpreso t, EmpresaDto e, TituloImpreso titulo, DateOnly fecha)
    {
        var valores = new Dictionary<string, object?>(StringComparer.Ordinal);
        Poner(valores,
            ("Documento", titulo.Documento), ("Numero", titulo.Numero), ("Fecha", fecha), ("Sello", titulo.Anulado), ("Idioma", t.Codigo),
            ("Pagina", CamposDeImpreso.MarcaPagina.ToString()), ("Paginas", CamposDeImpreso.MarcaPaginas.ToString()),
            ("Empresa.Nombre", e.RazonSocial), ("Empresa.Nif", e.Nif), ("Empresa.Domicilio", PlantillaImpreso.LineaDireccion(e)), ("Empresa.Calle", e.Calle), ("Empresa.CodigoPostal", e.CodigoPostal),
            ("Empresa.Poblacion", e.Poblacion), ("Empresa.Provincia", e.Provincia), ("Empresa.Telefono", e.Telefono), ("Empresa.Web", e.Web), ("Empresa.Email", e.EmailContacto),
            ("Empresa.Iban", string.IsNullOrWhiteSpace(e.Iban) ? null : CuentaIban.Formatear(e.Iban)), ("Empresa.TextoPie", string.IsNullOrWhiteSpace(e.TextoPie) ? $"Core Evolution · {e.RazonSocial}" : e.TextoPie));
        return valores;
    }

    private static void Importes(Dictionary<string, object?> valores, TextosImpreso t, TotalesVenta? totales, decimal? lineas, IReadOnlyList<CargoVentaDto> cargos, string divisa, decimal cambio, string impuesto,
        bool hayDescuentos) => Poner(valores,
        ("NombreImpuesto", impuesto), ("HayDescuentos", hayDescuentos), ("SumaLineas", lineas + PlantillaImpreso.Aparte(cargos).Where(c => c.LineaId is not null).Sum(c => c.Importe)),
        ("BaseImponible", totales?.Base), ("CuotaImpuesto", totales?.Iva), ("CuotaRecargo", totales?.Recargo), ("Suplidos", totales?.Suplidos), ("Total", totales?.Total), ("Divisa", divisa),
        ("Moneda", t.Moneda(divisa)), ("Cambio", cambio));

    private static IReadOnlyList<(string Etiqueta, decimal Importe)> Sumas(TextosImpreso t, TotalesVenta totales, decimal lineas, IReadOnlyList<CargoVentaDto> cargos, string impuesto) =>
    [
        .. PlantillaImpreso.SumaConCargos(t, lineas, cargos),
        (t["Base imponible"], totales.Base),
        (impuesto, totales.Iva),
        .. totales.Recargo != 0m ? [(t["Recargo de equivalencia"], totales.Recargo)] : Array.Empty<(string, decimal)>(),
        .. PlantillaImpreso.Suplidos(t, cargos),
    ];

    private static List<LineaCuadroImpuestos> Cuadro(TotalesVenta? totales) => (totales?.Desglose ?? [])
        .GroupBy(d => (Igic: Impuesto.EsIgic(d.CodigoIva), d.Porcentaje, d.PorcentajeRecargo))
        .Select(g => new LineaCuadroImpuestos(g.Key.Porcentaje, g.Sum(d => d.Base), g.Sum(d => d.Cuota), g.Key.PorcentajeRecargo, g.Sum(d => d.Recargo), g.Key.Igic))
        .OrderBy(c => c.EsIgic).ThenByDescending(c => c.PorcentajeIva).ToList();

    private static Dictionary<string, decimal> Porcentajes(TotalesVenta? totales) => (totales?.Desglose ?? [])
        .GroupBy(d => d.CodigoIva, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First().Porcentaje, StringComparer.OrdinalIgnoreCase);

    private static IEnumerable<FilaVista> FilasDeImpuestos(TextosImpreso t, IEnumerable<LineaCuadroImpuestos> cuadro) => cuadro.Select(c => new FilaVista(new()
    {
        ["Impuesto.Nombre"] = t[c.EsIgic ? "IGIC" : "IVA"], ["Impuesto.Base"] = c.Base, ["Impuesto.Tipo"] = c.PorcentajeIva, ["Impuesto.Cuota"] = c.CuotaIva,
        ["Impuesto.TipoRecargo"] = c.CuotaRecargo != 0m ? c.PorcentajeRecargo : null, ["Impuesto.CuotaRecargo"] = c.CuotaRecargo != 0m ? c.CuotaRecargo : null,
    }));

    private static List<string> Menciones(params string?[] textos) => textos.Where(m => !string.IsNullOrWhiteSpace(m)).Select(m => m!).ToList();

    private static string Numeros(IEnumerable<DocumentoVinculado> documentos) => string.Join(", ", documentos.Select(d => d.Numero));

    private static string Domicilio(TextosImpreso t, string? escrito) => string.Join('\n', t.Domicilio(escrito));

    private static string? Pais(TextosImpreso t, string? pais) => string.IsNullOrWhiteSpace(pais) ? null : NombresDePais.En(t.Codigo, pais);

    private static object? Propio(DatosDeApoyo apoyo, Guid ficha, string clave) => apoyo.Valores.TryGetValue(ficha, out var suyos) ? suyos.GetValueOrDefault(clave) : null;

    /// <summary>Por lo que se reúnen las líneas de un pedido de compra: sus conceptos adicionales van con ellas.</summary>
    private const string LugarDeEntrega = "Linea.LugarEntrega";

    /// <summary>La línea y, detrás, sus conceptos adicionales: cada uno con su impuesto y su importe.</summary>
    private static IEnumerable<FilaVista> ConConceptos(TextosImpreso t, DatosDeApoyo apoyo, LineaVista linea, Guid lineaId, IReadOnlyList<CargoVentaDto> cargos, Dictionary<string, decimal> porcentajes) =>
        PlantillaImpreso.Aparte(cargos).Where(c => c.LineaId == lineaId).Select(c => De(t, apoyo, new LineaVista(PlantillaImpreso.Cargo(t, c), null)
        {
            CodigoIva = c.CodigoIva, PorcentajeIva = c.PorcentajeIva ?? (porcentajes.TryGetValue(c.CodigoIva, out var iva) ? iva : null), Base = c.Importe, EsConcepto = true, Origen = linea.Origen,
            Otros = linea.Otros.Select(o => (o.Campo, o.Campo == LugarDeEntrega ? o.Valor : null)),
        }, true)).Prepend(De(t, apoyo, linea, false));

    private static FilaVista De(TextosImpreso t, DatosDeApoyo apoyo, LineaVista l, bool deLaDeEncima)
    {
        var articulo = l.ProductoId is { } id ? apoyo.Articulos.GetValueOrDefault(id) : null;
        var componentes = PlantillaImpreso.Desglose(t, l.Kit, l.Cantidad ?? 0m).ToList();
        var valores = new Dictionary<string, object?>(StringComparer.Ordinal);
        Poner(valores,
            ("Linea.Numero", 0m), ("Linea.Descripcion", t.DeLinea(l.Descripcion)), ("Linea.Cantidad", l.Cantidad), ("Linea.Precio", l.Precio), ("Linea.Descuento", l.Descuento != 0m ? l.Descuento : null),
            ("Linea.PrecioNeto", l.Precio * (1m - (l.Descuento / 100m))), ("Linea.Impuesto", l.PorcentajeIva), ("Linea.CodigoImpuesto", l.CodigoIva), ("Linea.Base", l.Base), ("Linea.EsConcepto", l.EsConcepto),
            ("Linea.ReferenciaCliente", l.ReferenciaCliente), ("Linea.Componentes", string.Join('\n', componentes)), ("Linea.Documento", l.Origen),
            ("Linea.Detalle", string.Join('\n', new[] { PlantillaImpreso.SuReferencia(t, l.ReferenciaCliente) }.OfType<string>().Concat(componentes.Select(c => "\u2003" + c)).Concat(l.Detalles))),
            ("Linea.Articulo.Codigo", articulo?.Referencia), ("Linea.Articulo.Nombre", articulo?.Nombre), ("Linea.Articulo.Descripcion", articulo?.Descripcion ?? articulo?.DescripcionCorta),
            ("Linea.Articulo.CodigoBarras", articulo?.CodigoBarras), ("Linea.Articulo.Marca", articulo?.Marca), ("Linea.Articulo.Fabricante", articulo?.Fabricante), ("Linea.Articulo.Familia", articulo?.Familia),
            ("Linea.Articulo.Variante", articulo?.Variante), ("Linea.Articulo.Unidad", articulo?.Unidad), ("Linea.Articulo.PesoNeto", articulo?.PesoNeto), ("Linea.Articulo.PesoBruto", articulo?.PesoBruto),
            ("Linea.Articulo.Origen", Pais(t, articulo?.PaisOrigen)), ("Linea.Articulo.CodigoIntrastat", articulo?.CodigoIntrastat));
        Poner(valores, l.Otros.ToArray());
        foreach (var propio in apoyo.CamposPropios.Where(c => c.Entidad == "articulo"))
        {
            valores[propio.EnFormula] = articulo is null ? null : Propio(apoyo, articulo.Id, propio.Clave);
        }

        return new FilaVista(valores) { DeLaDeEncima = deLaDeEncima };
    }
}
