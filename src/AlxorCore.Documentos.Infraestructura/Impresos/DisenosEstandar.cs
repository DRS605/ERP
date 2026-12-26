using AlxorCore.Documentos.Disenos;
using AlxorCore.Nucleo.Formulas;

namespace AlxorCore.Documentos.Infraestructura.Impresos;

/// <summary>El diseño de cada documento cuando la empresa no ha hecho otro, y del que se parte para hacerlo.</summary>
internal static class DisenosEstandar
{
    private static readonly Lazy<Dictionary<TipoImpreso, Diseno>> PorTipo = new(() => new()
    {
        [TipoImpreso.Presupuesto] = Presupuesto(), [TipoImpreso.PedidoVenta] = Pedido(), [TipoImpreso.AlbaranVenta] = Albaran(), [TipoImpreso.Factura] = Factura(),
        [TipoImpreso.DevolucionVenta] = Devolucion(), [TipoImpreso.PedidoCompra] = PedidoCompra(), [TipoImpreso.AlbaranCompra] = AlbaranCompra(),
        [TipoImpreso.DevolucionCompra] = DevolucionCompra(),
        [TipoImpreso.PeticionOferta] = PeticionOferta(),
    });

    public static Diseno De(TipoImpreso tipo) => PorTipo.Value[tipo];

    private static Diseno Presupuesto() => Con(Cabecera(),
        Franja.De(new Elemento { Id = "cliente", Tipo = TipoElemento.Cliente }),
        Franja.De(Datos(
            ("A la atención de", "{AtencionDe}"), ("Su referencia", "{Referencia}"), ("Plazo de entrega", "{PlazoEntrega}"), ("Forma de pago", "{FormaPago}"), ("Comercial", "{Comercial}"),
            ("Transportista", "{Transportista}"), ("Incoterm", "{Incoterm}"), ("Portes", "{Portes}"), ("Moneda", "{Moneda}"))) with { Junta = true },
        Franja.De(Lineas(72)),
        Cierre(),
        Observaciones(),
        Franja.De(new Elemento { Id = "menciones", Tipo = TipoElemento.Menciones }),
        Franja.De(Aclaracion("aclaracion", "Este documento es un presupuesto (oferta) y no tiene carácter de factura. Los importes son válidos hasta la fecha indicada.") with { Condicion = "VACIO(Sello)" },
            Aclaracion("sustituido", "Presupuesto sustituido por una versión posterior.") with { Condicion = "NO(VACIO(Sello))" }),
        new Franja
        {
            Junta = true, Hueco = 24, Condicion = "Abierto",
            Columnas = [new ColumnaFranja(), ColumnaFranja.Con(Firma("Conforme del cliente (nombre, fecha y firma)"))],
        });

    private static Diseno Pedido() => Con(Cabecera(),
        Franja.De(new Elemento { Id = "cliente", Tipo = TipoElemento.Cliente }),
        Franja.De(Datos(
            ("Entrega", "{FechaEntrega}"), ("Su referencia", "{Referencia}"), ("Pedido por", "{PedidoPor}"), ("Forma de pago", "{FormaPago}"), ("Comercial", "{Comercial}"), ("Almacén", "{Almacen}"),
            ("Transportista", "{Transportista}"), ("Incoterm", "{Incoterm}"), ("Portes", "{Portes}"), ("Moneda", "{Moneda}"))) with { Junta = true },
        Franja.De(Lineas(76)),
        Cierre(),
        Observaciones(),
        Franja.De(new Elemento { Id = "menciones", Tipo = TipoElemento.Menciones }),
        Franja.De(Aclaracion("aclaracion", "Confirmación de pedido. No tiene carácter de factura.") with { Condicion = "NO(EsBorrador)" },
            Aclaracion("borrador", "No tiene carácter de factura.") with { Condicion = "EsBorrador" }));

    private static Diseno Albaran() => Con(Cabecera(),
        Franja.De(new Elemento { Id = "cliente", Tipo = TipoElemento.Cliente }),
        Franja.De(Datos(
            ("Pedido", "{SI(NO(VariosPedidos); Pedidos)}"), ("Pedidos", "{SI(VariosPedidos; Pedidos)}"), ("Su referencia", "{Referencia}"), ("Comercial", "{Comercial}"), ("Almacén de salida", "{Almacen}"),
            ("Transportista", "{Transportista}"), ("Matrícula", "{Matricula}"), ("Conductor", "{Conductor}"), ("Salida", "{FechaSalida}"), ("Llegada", "{FechaLlegada}"), ("Bultos", "{Bultos}"),
            ("Peso", "{Peso} kg"), ("Incoterm", "{Incoterm}"), ("Portes", "{Portes}"), ("Moneda", "{Moneda}"))) with { Junta = true },
        Franja.De(Lineas(72, "Valorado", "{Linea.Precio}{Linea.PrecioPendiente}") with { Grupo = "{Linea.Documento}", ReunirGrupos = true }),
        Cierre() with { Condicion = "Valorado" },
        Observaciones(),
        Franja.De(new Elemento { Id = "menciones", Tipo = TipoElemento.Menciones }),
        Recibi("Albarán de entrega de mercancía. No tiene carácter de factura."));

    private static Diseno Devolucion() => Con(Cabecera(),
        Franja.De(new Elemento { Id = "cliente", Tipo = TipoElemento.Cliente }),
        Franja.De(Datos(
            ("Motivo", "{Motivo}"), ("Albarán", "{SI(NO(VariosAlbaranes); Albaranes)}"), ("Albaranes", "{SI(VariosAlbaranes; Albaranes)}"),
            ("Factura", "{SI(NO(VariasFacturas); Facturas)}"), ("Facturas", "{SI(VariasFacturas; Facturas)}"), ("Su referencia", "{Referencia}"), ("Reclamación", "{Reclamacion}"), ("Recibida el", "{FechaRecepcion}"),
            ("Almacén", "{Almacen}"), ("Transportista", "{Transportista}"), ("Matrícula", "{Matricula}"), ("Bultos", "{Bultos}"), ("Abonada en", "{Abonos}"))) with { Junta = true },
        Franja.De(new Elemento
        {
            Id = "lineas", Tipo = TipoElemento.Tabla, Grupo = "{Linea.Documento}", ReunirGrupos = true,
            Columnas = [Descripcion, new ColumnaDiseno("Cantidad", "{Linea.Cantidad}") { Ancho = 90, Alineacion = Alineacion.Derecha }],
        }),
        Observaciones(),
        Recibi("Justificante de devolución de mercancía. No tiene carácter de factura: si procede abonarla, se hace con una factura rectificativa."));

    private static Diseno PedidoCompra()
    {
        ColumnaDiseno Cifra(string titulo, string valor, decimal ancho, string? si = null) => new(titulo, valor) { Ancho = ancho, Alineacion = Alineacion.Derecha, Condicion = si };
        return Con(Cabecera(),
            Franja.De(new Elemento { Id = "cliente", Tipo = TipoElemento.Cliente }),
            Franja.De(Datos(
                ("Fecha de entrega", "{FechaEntrega}"), ("Su referencia", "{Referencia}"), ("A la atención de", "{AtencionDe}"), ("Forma de pago", "{FormaPago}"), ("Comprador", "{Comprador}"),
                ("Transportista", "{Transportista}"), ("Incoterm", "{Incoterm}"), ("Portes", "{Portes}"), ("Moneda", "{Moneda}"))) with { Junta = true },
            Franja.De(new Elemento
            {
                Id = "lineas", Tipo = TipoElemento.Tabla, Grupo = "{Linea.LugarEntrega}", ReunirGrupos = true,
                Columnas =
                [
                    new("Referencia", "{Linea.Referencia}") { Ancho = 84, Condicion = "HayReferencias" }, Descripcion, Cifra("Cantidad", "{UNIR(\" \"; Linea.Cantidad; Linea.Unidad)}", 62),
                    Cifra("Precio", "{Linea.Precio}", 58), Cifra("Dto.", "{UNIR(\" + \"; Linea.Descuento; Linea.Descuento2)}", 54, "HayDescuentos"), Cifra("{NombreImpuesto}", "{Linea.Impuesto}", 38),
                    Cifra("Base", "{Linea.Base}", 64),
                ],
            }),
            Cierre(),
            Observaciones(),
            Franja.De(Aclaracion("aclaracion", "Rogamos indiquen el número de este pedido en su albarán y en su factura.") with { Condicion = "VACIO(Sello)" }));
    }

    private static Diseno AlbaranCompra()
    {
        ColumnaDiseno Cifra(string titulo, string valor, decimal ancho, string? si = "Valorado") => new(titulo, valor) { Ancho = ancho, Alineacion = Alineacion.Derecha, Condicion = si };
        return Con(Cabecera(),
            Franja.De(new Elemento { Id = "cliente", Tipo = TipoElemento.Cliente }),
            Franja.De(Datos(
                ("Motivo", "{MotivoCierre}"), ("Albarán del proveedor", "{Referencia}"), ("Pedido", "{SI(NO(VariosPedidos); Pedidos)}"), ("Pedidos", "{SI(VariosPedidos; Pedidos)}"), ("Almacén", "{Almacen}"), ("Forma de pago", "{FormaPago}"),
                ("Transportista", "{Transportista}"), ("Matrícula", "{Matricula}"), ("Conductor", "{Conductor}"), ("Salida", "{FechaSalida}"), ("Llegada", "{FechaLlegada}"), ("Bultos", "{Bultos}"),
                ("Peso", "{Peso} kg"), ("Incoterm", "{Incoterm}"), ("Portes", "{Portes}"), ("Transporte", "{ModoTransporte}"), ("Contenedor", "{Contenedor}"), ("Precinto", "{Precinto}"), ("Buque o vuelo", "{MedioTransporte}"),
                ("Conocimiento de embarque", "{ConocimientoEmbarque}"), ("Lugar de carga", "{LugarCarga}"), ("Lugar de descarga", "{LugarDescarga}"), ("País de expedición", "{PaisExpedicion}"), ("Moneda", "{Moneda}"))) with { Junta = true },
            Franja.De(new Elemento
            {
                Id = "lineas", Tipo = TipoElemento.Tabla, Grupo = "{Linea.Documento}", ReunirGrupos = true,
                Columnas =
                [
                    new("Referencia", "{Linea.Referencia}") { Ancho = 84, Condicion = "HayReferencias" }, Descripcion, Cifra("Cantidad", "{UNIR(\" \"; Linea.Cantidad; Linea.Unidad)}", 62, null),
                    Cifra("Precio", "{Linea.Precio}{Linea.PrecioPendiente}", 58), Cifra("Dto.", "{UNIR(\" + \"; Linea.Descuento; Linea.Descuento2)}", 54, "HayDescuentos"), Cifra("{NombreImpuesto}", "{Linea.Impuesto}", 38),
                    Cifra("Base", "{Linea.Base}", 64),
                ],
            }),
            Cierre() with { Condicion = "Valorado" },
            Observaciones(),
            new Franja
            {
                Junta = true, Hueco = 26, Antes = 10,
                Columnas = [ColumnaFranja.Con(Aclaracion("aclaracion", "Documento interno de recepción de mercancía.")) with { Abajo = true }, ColumnaFranja.Con(Firma("Recibido por (nombre y firma)"))],
            });
    }

    private static Diseno DevolucionCompra()
    {
        ColumnaDiseno Cifra(string titulo, string valor, decimal ancho, string? si = "Valorado") => new(titulo, valor) { Ancho = ancho, Alineacion = Alineacion.Derecha, Condicion = si };
        return Con(Cabecera(),
            Franja.De(new Elemento { Id = "cliente", Tipo = TipoElemento.Cliente }),
            Franja.De(Datos(
                ("Motivo", "{Motivo}"), ("Motivo de la anulación", "{SI(VACIO(Sello); \"\"; MotivoCierre)}"), ("Albarán", "{SI(NO(VariosAlbaranes); Albaranes)}"), ("Albaranes", "{SI(VariosAlbaranes; Albaranes)}"),
                ("Autorización", "{Autorizacion}"), ("Su referencia", "{Referencia}"), ("Compensación", "{Compensacion}"), ("Fecha de salida", "{FechaSalida}"), ("Almacén de salida", "{Almacen}"), ("Transportista", "{Transportista}"),
                ("Portes", "{Portes}"), ("Matrícula", "{Matricula}"), ("Bultos", "{Bultos}"), ("Peso", "{Peso} kg"), ("Moneda", "{Moneda}"))) with { Junta = true },
            Franja.De(new Elemento
            {
                Id = "lineas", Tipo = TipoElemento.Tabla, Grupo = "{Linea.Documento}", ReunirGrupos = true,
                Columnas =
                [
                    new("Referencia", "{Linea.Referencia}") { Ancho = 84, Condicion = "HayReferencias" }, Descripcion, Cifra("Cantidad", "{UNIR(\" \"; Linea.Cantidad; Linea.Unidad)}", 62, null),
                    Cifra("Precio", "{Linea.Precio}{Linea.PrecioPendiente}", 58), Cifra("Dto.", "{UNIR(\" + \"; Linea.Descuento; Linea.Descuento2)}", 54, "HayDescuentos"), Cifra("Base", "{Linea.Base}", 64),
                ],
            }),
            new Franja { Junta = true, Hueco = 26, Condicion = "Valorado", Columnas = [new ColumnaFranja { Ancho = 1.1m }, ColumnaFranja.Con(new Elemento { Id = "totales", Tipo = TipoElemento.Totales })] },
            Observaciones(),
            new Franja
            {
                Junta = true, Hueco = 26, Antes = 10,
                Columnas =
                [
                    ColumnaFranja.Con(
                        Aclaracion("aclaracion", "Rogamos nos remitan la factura rectificativa correspondiente, con el número de esta devolución.") with { Condicion = "Y(VACIO(Sello); NO(SeRepone))" },
                        Aclaracion("reposicion", "Rogamos la reposición de la mercancía devuelta, con el número de esta devolución en su albarán.") with { Condicion = "Y(VACIO(Sello); SeRepone)" }) with { Abajo = true },
                    ColumnaFranja.Con(Firma("Recibí conforme (nombre, DNI y firma)")),
                ],
            });
    }

    private static Diseno PeticionOferta()
    {
        // Las columnas en blanco las rellena el proveedor.
        ColumnaDiseno Cifra(string titulo, string valor, decimal ancho) => new(titulo, valor) { Ancho = ancho, Alineacion = Alineacion.Derecha };
        Elemento Hueco(string id, string texto) => Firma(texto) with { Id = id };
        return Con(Cabecera(),
            Franja.De(new Elemento { Id = "cliente", Tipo = TipoElemento.Cliente }),
            Franja.De(Datos(("Asunto", "{Asunto}"), ("Respuesta antes del", "{FechaLimite}"), ("Fecha de entrega", "{FechaEntrega}"), ("Comprador", "{Comprador}"))) with { Junta = true },
            Franja.De(new Elemento
            {
                Id = "lineas", Tipo = TipoElemento.Tabla,
                Columnas =
                [
                    new("Referencia", "{Linea.Referencia}") { Ancho = 84, Condicion = "HayReferencias" }, Descripcion, Cifra("Cantidad", "{UNIR(\" \"; Linea.Cantidad; Linea.Unidad)}", 66), Cifra("Precio", "", 66), Cifra("Dto.", "", 44),
                    Cifra("Plazo de entrega", "", 66),
                ],
            }),
            Observaciones(),
            new Franja
            {
                Junta = true, Hueco = 18, Antes = 10,
                Columnas = [ColumnaFranja.Con(Hueco("validez", "Validez de la oferta")), ColumnaFranja.Con(Hueco("pago", "Forma de pago")), ColumnaFranja.Con(Hueco("portes", "Portes"))],
            },
            new Franja
            {
                Junta = true, Hueco = 26, Antes = 6,
                Columnas =
                [
                    ColumnaFranja.Con(Aclaracion("aclaracion", "Rogamos indiquen los precios sin impuestos y el número de esta petición en su oferta. Este documento no constituye un pedido.") with { Condicion = "VACIO(Sello)" })
                        with { Abajo = true },
                    ColumnaFranja.Con(Firma("Fecha, firma y sello del proveedor")),
                ],
            });
    }

    private static Diseno Factura() => Con(
        [
            new Franja
            {
                EnPaginas = EnPaginas.Primera, Hueco = 8,
                Columnas =
                [
                    ColumnaFranja.Con(new Elemento { Id = "emisor", Tipo = TipoElemento.Emisor }),
                    ColumnaFranja.Con(new Elemento { Id = "qr", Tipo = TipoElemento.QrTributario }) with { AnchoFijo = 38, SeQuitaVacia = true },
                    ColumnaFranja.Con(new Elemento { Id = "titulo", Tipo = TipoElemento.Titulo, Estilo = new EstiloDiseno { Alineacion = Alineacion.Derecha } }),
                ],
            },
            .. Siguientes(),
        ],
        Franja.De(new Elemento { Id = "cliente", Tipo = TipoElemento.Cliente }),
        Franja.De(Datos(
            ("Fecha de la operación", "{FechaOperacion}"), ("Periodo facturado", "{PeriodoFacturado}"), ("Vencimiento", "{Vencimiento}"), ("Forma de pago", "{FormaPago}"), ("Pronto pago", "{ProntoPago}"),
            ("Su referencia", "{Referencia}"), ("Devolución", "{Devolucion}"), ("Comercial", "{Comercial}"), ("Almacén", "{Almacen}"), ("Transportista", "{Transportista}"), ("Incoterm", "{Incoterm}"),
            ("Portes", "{Portes}"), ("Moneda", "{Moneda}"))) with { Junta = true },
        Franja.De(new Elemento { Id = "avisos", Tipo = TipoElemento.Avisos }),
        Franja.De(Lineas(72) with { Grupo = "{Linea.Documento}" }),
        Cierre(),
        Franja.De(new Elemento { Id = "contravalor", Tipo = TipoElemento.Contravalor }) with { Junta = true },
        new Franja
        {
            Junta = true, Hueco = 24,
            Columnas =
            [
                ColumnaFranja.Con(new Elemento { Id = "vencimientos", Tipo = TipoElemento.Vencimientos, Rotulo = "Vencimientos", Estilo = new EstiloDiseno { Letra = 9 } }) with { SeQuitaVacia = true },
                ColumnaFranja.Con(new Elemento { Id = "cuenta", Tipo = TipoElemento.CuentaCobro, Rotulo = "Ingresar en", Estilo = new EstiloDiseno { Letra = 9 } }) with { SeQuitaVacia = true },
            ],
        },
        Observaciones(),
        Franja.De(new Elemento { Id = "menciones", Tipo = TipoElemento.Menciones }));

    // ------------------------------------------------------------------------- Las piezas

    private static Diseno Con(IReadOnlyList<Franja> cabecera, params Franja[] cuerpo) => new() { Cabecera = cabecera, Cuerpo = cuerpo, Pie = [Pie()] };

    private static List<Franja> Cabecera() =>
    [
        new Franja
        {
            EnPaginas = EnPaginas.Primera, Hueco = 18,
            Columnas =
            [
                ColumnaFranja.Con(new Elemento { Id = "emisor", Tipo = TipoElemento.Emisor }) with { Ancho = 1.15m },
                ColumnaFranja.Con(new Elemento { Id = "titulo", Tipo = TipoElemento.Titulo, Estilo = new EstiloDiseno { Alineacion = Alineacion.Derecha } }),
            ],
        },
        .. Siguientes(),
    ];

    /// <summary>De la segunda página en adelante, un renglón con la empresa y el documento.</summary>
    private static List<Franja> Siguientes() =>
    [
        new Franja
        {
            EnPaginas = EnPaginas.Siguientes,
            Columnas =
            [
                ColumnaFranja.Con(new Elemento { Id = "empresa", Tipo = TipoElemento.Texto, Texto = "{Empresa.Nombre}", Estilo = new EstiloDiseno { Letra = 8.5m, Negrita = true } }),
                ColumnaFranja.Con(new Elemento
                {
                    Id = "continua", Tipo = TipoElemento.Texto, Texto = "{UNIR(\" · \"; Documento & \" \" & Numero; Fecha; MAYUSCULAS(Sello))}",
                    Estilo = new EstiloDiseno { Letra = 8.5m, Alineacion = Alineacion.Derecha },
                }),
            ],
        },
        new Franja { EnPaginas = EnPaginas.Siguientes, Antes = 4, Columnas = [ColumnaFranja.Con(new Elemento { Id = "raya", Tipo = TipoElemento.Raya })] },
    ];

    private static Franja Pie() => new()
    {
        Columnas =
        [
            ColumnaFranja.Con(new Elemento { Id = "pie", Tipo = TipoElemento.Texto, Texto = "{Empresa.TextoPie}", Estilo = Pequeno }) with { Ancho = 5 },
            ColumnaFranja.Con(new Elemento { Id = "pagina", Tipo = TipoElemento.Texto, Texto = "Página {Pagina} de {Paginas}", Estilo = Pequeno with { Alineacion = Alineacion.Derecha } }),
        ],
    };

    private static readonly EstiloDiseno Pequeno = new() { Letra = 8, Color = "gris" };

    private static Elemento Datos(params (string Rotulo, string Valor)[] datos) =>
        new() { Id = "datos", Tipo = TipoElemento.Datos, Datos = datos.Select(d => new DatoDiseno(d.Rotulo, d.Valor)).ToList() };

    private static readonly ColumnaDiseno Descripcion = new("Descripción", "{Linea.Descripcion}") { Detalle = "{Linea.Detalle}" };

    /// <param name="condicion">La de las columnas de importes. Null = siempre.</param>
    private static Elemento Lineas(decimal anchoBase, string? condicion = null, string precio = "{Linea.Precio}")
    {
        ColumnaDiseno Cifra(string titulo, string valor, decimal ancho, string? si) => new(titulo, valor) { Ancho = ancho, Alineacion = Alineacion.Derecha, Condicion = si };
        return new Elemento
        {
            Id = "lineas", Tipo = TipoElemento.Tabla,
            Columnas =
            [
                Descripcion, Cifra("Cantidad", "{Linea.Cantidad}", 60, null), Cifra("Precio", precio, 70, condicion), Cifra("Dto.", "{Linea.Descuento}", 44, "HayDescuentos"),
                Cifra("{NombreImpuesto}", "{Linea.Impuesto}", 46, condicion), Cifra("Base", "{Linea.Base}", anchoBase, condicion),
            ],
        };
    }

    private static Franja Cierre() => new()
    {
        Junta = true, Hueco = 26,
        Columnas = [ColumnaFranja.Con(new Elemento { Id = "impuestos", Tipo = TipoElemento.Impuestos }) with { Ancho = 1.1m }, ColumnaFranja.Con(new Elemento { Id = "totales", Tipo = TipoElemento.Totales })],
    };

    private static Franja Observaciones() =>
        Franja.De(new Elemento { Id = "observaciones", Tipo = TipoElemento.Texto, Rotulo = "Observaciones", Texto = "{Observaciones}", Estilo = new EstiloDiseno { Letra = 9 } });

    private static Elemento Aclaracion(string id, string texto) => new() { Id = id, Tipo = TipoElemento.Texto, Texto = texto, Estilo = new EstiloDiseno { Letra = 8.5m, Color = "gris" } };

    private static Elemento Firma(string quien) => new() { Id = "firma", Tipo = TipoElemento.Firma, Texto = quien };

    private static Franja Recibi(string aclaracion) => new()
    {
        Junta = true, Hueco = 26, Antes = 10,
        Columnas = [ColumnaFranja.Con(Aclaracion("aclaracion", aclaracion)) with { Abajo = true }, ColumnaFranja.Con(Firma("Recibí conforme (nombre, DNI y firma)"))],
    };
}
