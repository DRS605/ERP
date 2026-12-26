using AlxorCore.Compras.Aplicacion;
using AlxorCore.Compras.Dominio;
using AlxorCore.Documentos.Aplicacion;
using AlxorCore.Documentos.Disenos;
using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Organizacion.Aplicacion.Modelos;
using AlxorCore.Terceros.Aplicacion;

namespace AlxorCore.Documentos.Infraestructura.Impresos;

internal static partial class VistasDeDocumentos
{
    /// <summary>El pedido que se le hace a un proveedor.</summary>
    public static DocumentoVisto De(PedidoCompraImpreso impreso, EmpresaDto emisor)
    {
        var p = impreso.Pedido;
        var (t, apoyo, entrega) = (TextosImpreso.De(impreso.Idioma), Apoyo(impreso.Ajuste), impreso.Entrega);
        var impuesto = t[Impuesto.NombreDe((p.Totales?.Desglose.Select(d => (string?)d.CodigoIva) ?? []).Concat(p.Lineas.Select(l => l.CodigoIva)))];
        var (borrador, pendiente) = (p.Estado == nameof(EstadoPedido.Borrador), p.Estado == nameof(EstadoPedido.PendienteAprobacion));
        var cancelado = p.Estado == nameof(EstadoPedido.Cancelado);
        var titulo = new TituloImpreso(t["Pedido de compra"], p.NumeroCompleto, t.Dia(p.Fecha))
        {
            Anulado = cancelado ? t["Cancelado"] : null,
            Notas = borrador ? [t["Borrador, sin confirmar"]] : pendiente ? [t["Pendiente de aprobación"]]
                : !cancelado && impreso.SustituyeAlDel is { } antes ? [t.Con("Sustituye al enviado el {0}", t.Dia(antes))] : [],
        };
        var (totales, conceptos) = (Totales(p.Totales), Conceptos(p.Conceptos));
        var (porcentajes, ficha, varias) = (Porcentajes(totales), apoyo.Proveedor, impreso.OtrasEntregas.Count > 0);
        var valores = DeTodos(t, emisor, titulo, p.Fecha);
        Importes(valores, t, totales, p.NetoLineas, conceptos, p.Divisa, p.Cambio, impuesto, p.Lineas.Any(l => l.Descuento != 0m || l.Descuento2 != 0m));
        valores.Remove("Suplidos");
        DelProveedor(valores, t, impreso.Proveedor, ficha);
        Poner(valores,
            ("Referencia", p.Referencia), ("Observaciones", p.Observaciones), ("AtencionDe", p.AtencionDe), ("FechaEntrega", p.FechaPrevista), ("Comprador", p.CompradorNombre),
            ("EsBorrador", borrador), ("PendienteAprobacion", pendiente), ("SustituyeAlDel", impreso.SustituyeAlDel), ("VariasEntregas", varias),
            ("HayReferencias", p.Lineas.Any(l => !string.IsNullOrWhiteSpace(l.ReferenciaProveedor))),
            ("Almacen", p.AlmacenNombre), ("Transportista", p.TransportistaNombre), ("Incoterm", p.Incoterm), ("Portes", PlantillaImpreso.EscribirPortes(t, (PortesFactura)(int)p.Portes)),
            ("FormaPago", p.FormaPagoNombre ?? p.FormaPagoProveedor), ("Entrega.Nombre", entrega.Nombre), ("Entrega.Domicilio", Domicilio(t, entrega.Domicilio)));
        DelTercero(valores, apoyo, "proveedor", ficha?.Id);

        var visto = new DocumentoVisto(TipoImpreso.PedidoCompra, t, emisor, titulo, impreso.Proveedor, valores)
        {
            EtiquetaCliente = t["Proveedor"], EtiquetaEnvio = t["Entregar en"], Recibe = entrega.Nombre, Envio = entrega.Domicilio, Impuesto = impuesto, Divisa = p.Divisa, Cuadro = Cuadro(totales),
            Total = totales?.Total ?? p.Total, EtiquetaTotal = t[totales is null ? "Total sin IVA" : "Total"], Sumas = totales is null ? PlantillaImpreso.SumaConCargos(t, p.NetoLineas, conceptos) : Sumas(t, totales, p.NetoLineas, conceptos, impuesto),
        };
        visto.Poner(CamposDeImpreso.Linea, p.Lineas.SelectMany(l =>
        {
            var suya = varias ? l.AlmacenId is { } otro && impreso.OtrasEntregas.TryGetValue(otro, out var distinta) ? distinta : entrega : null;
            return ConConceptos(t, apoyo, new LineaVista(l.Descripcion, l.Cantidad - l.CantidadAnulada, l.ProductoId)
            {
                Precio = l.PrecioUnitario, Descuento = l.Descuento, CodigoIva = l.CodigoIva, PorcentajeIva = l.CodigoIva is { } codigo && porcentajes.TryGetValue(codigo, out var iva) ? iva : null, Base = l.Importe,
                Detalles = new[]
                {
                    l.FechaPrevista is { } dia && dia != p.FechaPrevista ? t.Con("Entregar el {0}", t.Dia(dia)) : null,
                    l.CantidadAnulada > 0m ? t.Con("Cantidad pedida: {0}. Cantidad cancelada: {1}.", t.Cantidad(l.Cantidad), t.Cantidad(l.CantidadAnulada)) : null,
                }.OfType<string>().ToList(),
                Otros =
                [
                    ("Linea.Descuento2", l.Descuento2 != 0m ? l.Descuento2 : null), ("Linea.PrecioNeto", l.PrecioUnitario * (1m - (l.Descuento / 100m)) * (1m - (l.Descuento2 / 100m))),
                    ("Linea.Referencia", l.ReferenciaProveedor), ("Linea.Unidad", l.Unidad), ("Linea.Contenido", l.FactorUnidad != 1m ? l.FactorUnidad : null), ("Linea.FechaEntrega", l.FechaPrevista ?? p.FechaPrevista),
                    ("Linea.Almacen", l.AlmacenNombre ?? p.AlmacenNombre), ("Linea.CantidadPedida", l.Cantidad), ("Linea.CantidadCancelada", l.CantidadAnulada), ("Linea.CantidadRecibida", l.CantidadRecibida),
                    (LugarDeEntrega, suya is null ? null : t.Con("Entregar en: {0}", string.Join(" · ", new[] { suya.Nombre }.Concat(t.Domicilio(suya.Domicilio)).Where(x => !string.IsNullOrWhiteSpace(x))))),
                ],
            }, l.Id, conceptos, porcentajes);
        }));
        visto.Poner(CamposDeImpreso.Impuesto, FilasDeImpuestos(t, visto.Cuadro));
        return visto;
    }

    /// <summary>Lo que se ha recibido de un proveedor.</summary>
    public static DocumentoVisto De(AlbaranCompraImpreso impreso, EmpresaDto emisor)
    {
        var a = impreso.Albaran;
        var (t, apoyo, valorado) = (TextosImpreso.De(impreso.Idioma), Apoyo(impreso.Ajuste), impreso.Valorado);
        // Sin valorar no lleva ningún importe, los pida el diseño o no.
        var (totales, conceptos) = (Totales(valorado ? a.Totales : null), Conceptos(valorado ? a.Conceptos : []));
        var impuesto = t[Impuesto.NombreDe((a.Totales?.Desglose.Select(d => (string?)d.CodigoIva) ?? []).Concat(a.Lineas.Select(l => l.CodigoIva)))];
        var titulo = new TituloImpreso(t["Albarán de compra"], a.NumeroCompleto, t.Dia(a.Fecha)) 
        {
            Anulado = a.Estado == EstadoAlbaranCompra.Anulado ? t["Anulado"] : null, Notas = a.Estado == EstadoAlbaranCompra.Devuelto ? [t["Devuelto al proveedor"]] : [],
        };
        var (porcentajes, ficha, numeros) = (Porcentajes(totales), apoyo.Proveedor, a.Pedidos.ToDictionary(p => p.Id, p => p.NumeroCompleto));
        var valores = DeTodos(t, emisor, titulo, a.Fecha);
        Importes(valores, t, totales, valorado ? a.NetoLineas : null, conceptos, a.Divisa, a.Cambio, impuesto, valorado && a.Lineas.Any(l => l.Descuento != 0m || l.Descuento2 != 0m));
        valores.Remove("Suplidos");
        DelProveedor(valores, t, impreso.Proveedor, ficha);
        Poner(valores,
            ("Referencia", a.Referencia), ("Observaciones", a.Observaciones), ("Pedidos", string.Join(", ", a.Pedidos.Select(p => p.NumeroCompleto))), ("VariosPedidos", a.Pedidos.Count > 1), ("Valorado", valorado),
            ("MotivoCierre", a.MotivoCierre), ("HayReferencias", a.Lineas.Any(l => !string.IsNullOrWhiteSpace(l.ReferenciaProveedor))), ("Moneda", valorado ? t.Moneda(a.Divisa) : null),
            ("Almacen", a.AlmacenNombre), ("Transportista", a.TransportistaNombre), ("Incoterm", a.Incoterm), ("Portes", PlantillaImpreso.EscribirPortes(t, (PortesFactura)(int)a.Portes)),
            ("Matricula", a.Matricula), ("Conductor", a.Conductor), ("FechaSalida", a.FechaSalida), ("FechaLlegada", a.FechaLlegada), ("Bultos", (decimal?)a.Bultos), ("Peso", a.PesoKg),
            ("FormaPago", a.FormaPagoNombre ?? a.FormaPagoProveedor));
        DelTercero(valores, apoyo, "proveedor", ficha?.Id);
        Poner(valores,
            ("ModoTransporte", a.Internacional?.Modo is { } modo && ModosTransporte.Todos.TryGetValue(modo, out var modalidad) ? t[modalidad] : null), ("Contenedor", a.Internacional?.Contenedor), ("Precinto", a.Internacional?.Precinto),
            ("MedioTransporte", a.Internacional?.Medio), ("ConocimientoEmbarque", a.Internacional?.Conocimiento), ("LugarCarga", a.Internacional?.LugarCarga), ("LugarDescarga", a.Internacional?.LugarDescarga),
            ("PaisExpedicion", Pais(t, a.Internacional?.PaisExpedicion)));

        var visto = new DocumentoVisto(TipoImpreso.AlbaranCompra, t, emisor, titulo, impreso.Proveedor, valores)
        {
            EtiquetaCliente = t["Proveedor"], Impuesto = impuesto, Divisa = a.Divisa, Cuadro = Cuadro(totales), Total = valorado ? totales?.Total ?? a.Total : null, EtiquetaTotal = t[totales is null ? "Total sin IVA" : "Total"],
            Sumas = !valorado ? [] : totales is null ? PlantillaImpreso.SumaConCargos(t, a.NetoLineas, conceptos) : Sumas(t, totales, a.NetoLineas, conceptos, impuesto),
        };

        // Con lo de varios pedidos, lo de cada uno debajo de su número.
        visto.Poner(CamposDeImpreso.Linea, a.Lineas.SelectMany(l =>
        {
            var pedido = l.PedidoId is { } suyo ? numeros.GetValueOrDefault(suyo) : null;
            var conPrecio = valorado && !l.SinPrecio;
            return ConConceptos(t, apoyo, new LineaVista(l.Descripcion, l.Cantidad, l.ProductoId)
            {
                Precio = conPrecio ? l.PrecioUnitario : null, Descuento = valorado ? l.Descuento : 0m, CodigoIva = l.CodigoIva, Base = conPrecio ? l.Importe : null,
                PorcentajeIva = conPrecio && l.CodigoIva is { } codigo && porcentajes.TryGetValue(codigo, out var iva) ? iva : null, Origen = pedido is null || numeros.Count < 2 ? null : t.Con("Pedido {0}", pedido),
                Detalles = l.Lotes.Where(x => !string.IsNullOrWhiteSpace(x.Codigo)).Select(x => x.Caducidad is { } dia ? t.Con("Lote {0}: {1}. Caducidad: {2}", x.Codigo, t.Cantidad(x.Cantidad), t.Dia(dia)) : t.Con("Lote {0}: {1}", x.Codigo, t.Cantidad(x.Cantidad)))
                    .Concat(l.AlmacenNombre is { } otro && l.AlmacenId != a.AlmacenId ? [t.Con("Almacén: {0}", otro)] : []).Concat(l.PaisOrigen is { } pais ? [t.Con("País de origen: {0}", Pais(t, pais)!)] : [])
                    .Concat(l.CantidadDevuelta > 0m ? [t.Con("Cantidad devuelta: {0}", t.Cantidad(l.CantidadDevuelta))] : []).ToList(),
                Otros =
                [
                    ("Linea.Descuento2", valorado && l.Descuento2 != 0m ? l.Descuento2 : null), ("Linea.PrecioNeto", conPrecio ? l.PrecioUnitario * (1m - (l.Descuento / 100m)) * (1m - (l.Descuento2 / 100m)) : null),
                    ("Linea.PrecioPendiente", valorado && l.SinPrecio ? t["Por fijar"] : null), ("Linea.CosteEntrada", conPrecio ? (l.CosteEntrada * a.Cambio) ?? l.CosteUnitario : null), ("Linea.Referencia", l.ReferenciaProveedor), ("Linea.Unidad", l.Unidad),
                    ("Linea.Contenido", l.FactorUnidad != 1m ? l.FactorUnidad : null), ("Linea.Almacen", l.AlmacenNombre ?? a.AlmacenNombre), ("Linea.Pedido", pedido), ("Linea.CantidadDevuelta", l.CantidadDevuelta != 0m ? l.CantidadDevuelta : null),
                    ("Linea.Lotes", string.Join(", ", l.Lotes.Select(x => x.Codigo).Where(x => !string.IsNullOrWhiteSpace(x)).Distinct())), ("Linea.Caducidad", l.Lotes.Min(x => x.Caducidad)),
                    .. l.PaisOrigen is { } deOrigen ? [("Linea.Articulo.Origen", (object?)Pais(t, deOrigen))] : Array.Empty<(string, object?)>(),
                ],
            }, l.Id, conceptos, porcentajes);
        }));
        visto.Poner(CamposDeImpreso.Impuesto, FilasDeImpuestos(t, visto.Cuadro));
        return visto;
    }

    /// <summary>La mercancía que se devuelve a un proveedor.</summary>
    public static DocumentoVisto De(DevolucionCompraImpresa impresa, EmpresaDto emisor)
    {
        var d = impresa.Devolucion;
        var (t, apoyo, valorada, repone) = (TextosImpreso.De(impresa.Idioma), Apoyo(impresa.Ajuste), impresa.Valorada, d.Compensacion == CompensacionDevolucion.Reposicion);
        var preparada = d.Estado == EstadoDevolucionCompra.Preparada;
        var titulo = new TituloImpreso(t["Devolución a proveedor"], d.NumeroCompleto, t.Dia(d.Fecha))
        {
            Anulado = d.Estado == EstadoDevolucionCompra.Anulada ? t["Anulada"] : null, Notas = preparada ? [t["Pendiente de salida"]] : [],
        };
        string Motivo(CausaDevolucionCompra causa) => t[GenerarPdfDevolucionCompra.NombreDe(causa)];

        // El proveedor conoce sus albaranes por el número que les dio él.
        static string Suyo(string numero, string? referencia) => string.IsNullOrWhiteSpace(referencia) ? numero : referencia;
        var (ficha, albaranes) = (apoyo.Proveedor, d.Lineas.Where(l => l.AlbaranId is not null).Select(l => Suyo(l.AlbaranNumero ?? string.Empty, l.AlbaranReferencia)).Distinct().ToList());
        var valores = DeTodos(t, emisor, titulo, d.Fecha);
        DelProveedor(valores, t, impresa.Proveedor, ficha);
        Poner(valores,
            ("Motivo", d.Explicacion is { Length: > 0 } explicacion ? $"{Motivo(d.Causa)}: {explicacion}" : Motivo(d.Causa)), ("MotivoCierre", d.MotivoCierre), ("Referencia", d.Referencia), ("Autorizacion", d.Autorizacion),
            ("Observaciones", d.Observaciones), ("Albaranes", string.Join(", ", albaranes)), ("VariosAlbaranes", albaranes.Count > 1), ("Abonos", string.Join(", ", d.Abonos.Select(a => Suyo(a.NumeroCompleto, a.Referencia)))),
            ("Compensacion", t[repone ? "Reposición" : "Abono"]), ("SeRepone", repone), ("Valorado", valorada), ("PorSalir", preparada), ("FechaSalida", d.FechaSalida),
            ("Almacen", d.Almacen.Nombre), ("Transportista", d.Transportista.Nombre), ("Portes", PlantillaImpreso.EscribirPortes(t, (PortesFactura)(int)d.Portes)), ("Matricula", d.Matricula), ("Bultos", (decimal?)d.Bultos),
            ("Peso", d.PesoKg), ("HayReferencias", d.Lineas.Any(l => !string.IsNullOrWhiteSpace(l.ReferenciaProveedor))), ("HayDescuentos", valorada && d.Lineas.Any(l => l.Descuento != 0m || l.Descuento2 != 0m)),
            ("Total", valorada ? d.Total : null), ("Divisa", d.Divisa), ("Moneda", valorada ? t.Moneda(d.Divisa) : null), ("Cambio", d.Cambio));
        DelTercero(valores, apoyo, "proveedor", ficha?.Id);

        var visto = new DocumentoVisto(TipoImpreso.DevolucionCompra, t, emisor, titulo, impresa.Proveedor, valores)
        {
            EtiquetaCliente = t["Proveedor"], Divisa = d.Divisa, Total = valorada ? d.Total : null, EtiquetaTotal = t["Total sin IVA"],
        };
        var varios = d.Lineas.Select(l => l.AlbaranId).Distinct().Skip(1).Any();
        visto.Poner(CamposDeImpreso.Linea, d.Lineas.Select(l =>
        {
            var conPrecio = valorada && !l.SinPrecio;
            var albaran = l.AlbaranNumero is { } numero ? Suyo(numero, l.AlbaranReferencia) : null;
            return De(t, apoyo, new LineaVista(l.Descripcion, l.Cantidad, l.ProductoId)
            {
                Precio = conPrecio ? l.PrecioUnitario : null, Descuento = valorada ? l.Descuento : 0m, CodigoIva = l.CodigoIva, Base = conPrecio ? l.Importe : null,
                Origen = !varios || albaran is null ? null : t.Con("Albarán {0} del {1}", albaran, l.AlbaranFecha is { } dia ? t.Dia(dia) : string.Empty),
                Detalles = l.Lotes.Select(x => t.Con("Lote {0}: {1}", x.Codigo, t.Cantidad(x.Cantidad)))
                    .Concat(l.Causa is { } causa && causa != d.Causa ? [t.Con("Motivo: {0}", Motivo(causa))] : []).ToList(),
                Otros =
                [
                    ("Linea.Descuento2", valorada && l.Descuento2 != 0m ? l.Descuento2 : null), ("Linea.PrecioNeto", conPrecio ? l.PrecioUnitario * (1m - (l.Descuento / 100m)) * (1m - (l.Descuento2 / 100m)) : null),
                    ("Linea.PrecioPendiente", valorada && l.SinPrecio ? t["Por fijar"] : null), ("Linea.Referencia", l.ReferenciaProveedor), ("Linea.Unidad", l.Unidad), ("Linea.Contenido", l.FactorUnidad != 1m ? l.FactorUnidad : null),
                    ("Linea.Almacen", l.AlmacenNombre ?? d.Almacen.Nombre), ("Linea.Lotes", string.Join(", ", l.Lotes.Select(x => x.Codigo).Distinct())), ("Linea.Albaran", l.AlbaranNumero),
                    ("Linea.AlbaranProveedor", l.AlbaranReferencia), ("Linea.FechaAlbaran", l.AlbaranFecha), ("Linea.Motivo", Motivo(l.Causa ?? d.Causa)),
                ],
            }, false);
        }));
        return visto;
    }

    /// <summary>La oferta que se le pide a un proveedor.</summary>
    public static DocumentoVisto De(PeticionOfertaImpresa impresa, EmpresaDto emisor)
    {
        var p = impresa.Peticion;
        var (t, apoyo, entrega) = (TextosImpreso.De(impresa.Idioma), Apoyo(impresa.Ajuste), impresa.Entrega);
        var anulada = p.Situacion == SituacionPeticion.Anulada;
        var titulo = new TituloImpreso(t["Petición de oferta"], p.Numero, t.Dia(p.Fecha))
        {
            Anulado = anulada ? t["Anulada"] : null, Notas = !anulada && impresa.SustituyeALaDel is { } antes ? [t.Con("Sustituye a la enviada el {0}", t.Dia(antes))] : [],
        };
        var (valores, ficha) = (DeTodos(t, emisor, titulo, p.Fecha), apoyo.Proveedor);
        DelProveedor(valores, t, impresa.Proveedor, ficha);
        Poner(valores,
            ("Asunto", p.Asunto), ("FechaLimite", p.FechaLimite), ("FechaEntrega", p.FechaNecesaria), ("Comprador", p.Comprador), ("Observaciones", p.Observaciones), ("SustituyeAlDel", impresa.SustituyeALaDel),
            ("Almacen", p.Almacen), ("HayReferencias", p.Lineas.Any(l => l.ProductoId is { } articulo && impresa.Referencias.ContainsKey(articulo))), ("Entrega.Nombre", entrega.Nombre),
            ("Entrega.Domicilio", Domicilio(t, entrega.Domicilio)));
        DelTercero(valores, apoyo, "proveedor", ficha?.Id);

        var visto = new DocumentoVisto(TipoImpreso.PeticionOferta, t, emisor, titulo, impresa.Proveedor, valores)
        {
            EtiquetaCliente = t["Proveedor"], EtiquetaEnvio = t["Entregar en"], Recibe = entrega.Nombre, Envio = entrega.Domicilio,
        };
        visto.Poner(CamposDeImpreso.Linea, p.Lineas.Select(l => De(t, apoyo, new LineaVista(l.Descripcion, l.Cantidad, l.ProductoId)
        {
            Detalles = new[] { l.Especificaciones, l.FechaNecesaria is { } dia && dia != p.FechaNecesaria ? t.Con("Entregar el {0}", t.Dia(dia)) : null }.OfType<string>().ToList(),
            Otros =
            [
                ("Linea.Especificaciones", l.Especificaciones), ("Linea.Referencia", l.ProductoId is { } articulo ? impresa.Referencias.GetValueOrDefault(articulo) : null), ("Linea.Unidad", l.Unidad),
                ("Linea.Contenido", l.FactorUnidad != 1m ? l.FactorUnidad : null), ("Linea.FechaEntrega", l.FechaNecesaria ?? p.FechaNecesaria),
            ],
        }, false)));
        return visto;
    }

    /// <summary>Los totales de una compra, como los de una venta.</summary>
    private static TotalesVenta? Totales(TotalesPedidoDto? suma) => suma is null ? null
        : new TotalesVenta(suma.Base, suma.Iva, suma.Recargo, suma.Total, suma.Desglose.Select(d => new IvaDeTotal(d.CodigoIva, d.Porcentaje, d.Base, d.Cuota, d.PorcentajeRecargo, d.Recargo)).ToList());

    private static List<CargoVentaDto> Conceptos(IReadOnlyList<ConceptoPedidoDto> conceptos) =>
        conceptos.Select(c => new CargoVentaDto(c.Id, c.Concepto, c.Valor, c.CodigoIva, c.Calculo == CalculoCargo.Porcentaje, c.EsAbono, c.Calculo, c.Destino, c.Reparto, c.Base, c.PorDefecto)
        {
            Cantidad = c.Cantidad, Importe = c.Importe, LineaId = c.LineaId,
        }).ToList();

    private static void DelProveedor(Dictionary<string, object?> valores, TextosImpreso t, DestinatarioImpreso proveedor, ProveedorDto? ficha) => Poner(valores,
        ("Proveedor.Nombre", proveedor.Nombre), ("Proveedor.Nif", proveedor.Nif), ("Proveedor.Domicilio", string.Join('\n', proveedor.Domicilio)), ("Proveedor.Codigo", ficha?.Codigo),
        ("Proveedor.NombreComercial", ficha?.NombreComercial), ("Proveedor.Calle", ficha?.Calle), ("Proveedor.CodigoPostal", ficha?.CodigoPostal), ("Proveedor.Poblacion", ficha?.Poblacion),
        ("Proveedor.Provincia", ficha?.Provincia), ("Proveedor.Pais", Pais(t, ficha?.Pais)), ("Proveedor.Email", ficha?.Email), ("Proveedor.Tipo", ficha?.Tipo));
}
