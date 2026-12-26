using AlxorCore.Documentos.Disenos;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Formulas;

namespace AlxorCore.Documentos.Infraestructura.Impresos;

/// <summary>Los datos que tiene cada documento, con el nombre con el que se ponen en un diseño.</summary>
internal static class CamposDeImpreso
{
    public const string Linea = "Linea";
    public const string Vencimiento = "Vencimiento";
    public const string Impuesto = "Impuesto";

    // El número de página no se sabe hasta que se dibuja: su sitio lo guarda un signo que no se usa para nada más.
    public const char MarcaPagina = '\uE000';
    public const char MarcaPaginas = '\uE001';

    // Clave | nombre | formato | documentos: P presupuesto, V pedido, A albarán, F factura, D devolución, C pedido de compra, R albarán de compra, E devolución a proveedor, O petición de oferta.
    private const string Tabla = """
        # Documento
        Documento | Clase de documento | Texto | PVAFDCREO
        Numero | Número | Texto | PVAFDCREO
        Fecha | Fecha | Fecha | PVAFDCREO
        Sello | Sello (anulada, cancelado, sustituido) | Texto | PVAFDCREO
        Referencia | Referencia del cliente | Texto | PVAFD
        Referencia | Referencia del proveedor | Texto | C
        Referencia | Número de albarán del proveedor | Texto | R
        Referencia | Referencia del proveedor para la devolución | Texto | E
        Autorizacion | Autorización del proveedor (RMA) | Texto | E
        Observaciones | Observaciones | Texto | PVAFDCREO
        FechaOperacion | Fecha de la operación, si es otra | Fecha | F
        PeriodoFacturado | Periodo facturado | Texto | F
        Vencimiento | Vencimiento único | Fecha | F
        EsRectificativa | Es rectificativa | Logico | F
        EsCanje | Sustituye a facturas simplificadas | Logico | F
        Rectifica | Facturas que rectifica | Texto | F
        MotivoRectificacion | Motivo de la rectificación | Texto | F
        MotivoAnulacion | Motivo de la anulación | Texto | F
        MotivoCierre | Motivo de la anulación o del cierre sin factura | Texto | R
        MotivoCierre | Motivo de la anulación o del cierre | Texto | E
        Devolucion | Devolución que abona | Texto | F
        Validez | Válido hasta | Fecha | P
        AtencionDe | A la atención de | Texto | PC
        PlazoEntrega | Plazo de entrega | Texto | P
        Version | Versión | Entero | P
        Abierto | Pendiente de respuesta | Logico | P
        FechaEntrega | Fecha de entrega | Fecha | VCO
        Asunto | Asunto | Texto | O
        FechaLimite | Fecha límite de respuesta | Fecha | O
        PedidoPor | Solicitado por | Texto | V
        EsBorrador | Borrador | Logico | VC
        PendienteAprobacion | Pendiente de aprobación | Logico | C
        Comprador | Comprador | Texto | CO
        SustituyeAlDel | Fecha del envío al que sustituye | Fecha | CO
        VariasEntregas | Se entrega en varios lugares | Logico | C
        HayReferencias | Alguna línea tiene referencia del proveedor | Logico | CREO
        Pedidos | Pedidos | Texto | AR
        VariosPedidos | Es de varios pedidos | Logico | AR
        Valorado | Albarán valorado | Logico | AR
        Valorado | Devolución valorada | Logico | E
        PorSalir | Pendiente de salida | Logico | E
        Compensacion | Compensación solicitada | Texto | E
        SeRepone | Se repone con otra mercancía | Logico | E
        Motivo | Motivo de la devolución | Texto | DE
        Albaranes | Albaranes de origen | Texto | DE
        VariosAlbaranes | Es de varios albaranes | Logico | DE
        Facturas | Facturas de origen | Texto | D
        VariasFacturas | Es de varias facturas | Logico | D
        Reclamacion | Reclamación | Texto | D
        PorRecibir | Pendiente de recibir | Logico | D
        FechaRecepcion | Fecha de recepción | Fecha | D
        Abonos | Facturas de abono | Texto | DE
        # Comercial y transporte
        Comercial | Comercial | Texto | PVAF
        Almacen | Almacén | Texto | PVAFDCREO
        Transportista | Transportista | Texto | PVAFDCRE
        Incoterm | Incoterm | Texto | PVAFCR
        Portes | Portes | Texto | PVAFCRE
        Matricula | Matrícula | Texto | ADRE
        Conductor | Conductor | Texto | AR
        FechaSalida | Fecha de salida | Fecha | ARE
        FechaLlegada | Fecha de llegada | Fecha | AR
        Bultos | Bultos | Entero | ADRE
        Peso | Peso en kg | Cantidad | ARE
        ModoTransporte | Modalidad de transporte | Texto | R
        Contenedor | Contenedor | Texto | R
        Precinto | Precinto | Texto | R
        MedioTransporte | Buque, vuelo o tren | Texto | R
        ConocimientoEmbarque | Conocimiento de embarque, AWB o CMR | Texto | R
        LugarCarga | Puerto o aeropuerto de carga | Texto | R
        LugarDescarga | Puerto o aeropuerto de descarga | Texto | R
        PaisExpedicion | País de expedición | Texto | R
        # Pago
        FormaPago | Forma de pago | Texto | PVAFCR
        ProntoPago | Descuento por pronto pago | Porcentaje | F
        Cuenta.Iban | IBAN para el ingreso | Texto | F
        Cuenta.Banco | Banco | Texto | F
        Cuenta.Bic | BIC (SWIFT) | Texto | F
        # Importes
        NombreImpuesto | Nombre del impuesto (IVA, IGIC) | Texto | PVAFCR
        HayDescuentos | Alguna línea lleva descuento | Logico | PVAFCRE
        SumaLineas | Suma de las líneas | Importe | PVAFCR
        BaseImponible | Base imponible | Importe | PVAFCR
        CuotaImpuesto | Cuota del impuesto | Importe | PVAFCR
        CuotaRecargo | Recargo de equivalencia | Importe | PVAFCR
        PorcentajeRetencion | Porcentaje de retención | Porcentaje | F
        Retencion | Retención | Importe | F
        Suplidos | Suplidos | Importe | PVAF
        Total | Total | Importe | PVAFCRE
        Divisa | Código de la moneda | Texto | PVAFDCRE
        Moneda | Moneda, si no es el euro | Texto | PVAFCRE
        Cambio | Cambio por euro | Precio | PVAFCRE
        # Cliente
        Cliente.Nombre | Nombre | Texto | PVAFD
        Cliente.Nif | NIF | Texto | PVAFD
        Cliente.Domicilio | Domicilio completo | Texto | PVAFD
        Cliente.Codigo | Código | Texto | PVAFD
        Cliente.NombreComercial | Nombre comercial | Texto | PVAFD
        Cliente.Calle | Calle | Texto | PVAFD
        Cliente.CodigoPostal | Código postal | Texto | PVAFD
        Cliente.Poblacion | Población | Texto | PVAFD
        Cliente.Provincia | Provincia | Texto | PVAFD
        Cliente.Pais | País | Texto | PVAFD
        Cliente.Email | Correo electrónico | Texto | PVAFD
        Cliente.Tipo | Tipo de cliente | Texto | PVAFD
        Cliente.Observaciones | Observaciones para documentos | Texto | PVAFD
        FacturarA.Nombre | Nombre de quien recibe la factura | Texto | PVAD
        FacturarA.Nif | NIF de quien recibe la factura | Texto | PVAD
        FacturarA.Domicilio | Domicilio de quien recibe la factura | Texto | PVAD
        Entrega.Nombre | Destinatario de la entrega | Texto | F
        Entrega.Domicilio | Dirección de envío | Texto | PVAF
        # Proveedor
        Proveedor.Nombre | Nombre | Texto | CREO
        Proveedor.Nif | NIF | Texto | CREO
        Proveedor.Domicilio | Domicilio completo | Texto | CREO
        Proveedor.Codigo | Código | Texto | CREO
        Proveedor.NombreComercial | Nombre comercial | Texto | CREO
        Proveedor.Calle | Calle | Texto | CREO
        Proveedor.CodigoPostal | Código postal | Texto | CREO
        Proveedor.Poblacion | Población | Texto | CREO
        Proveedor.Provincia | Provincia | Texto | CREO
        Proveedor.Pais | País | Texto | CREO
        Proveedor.Email | Correo electrónico | Texto | CREO
        Proveedor.Tipo | Tipo de proveedor | Texto | CREO
        # Entrega
        Entrega.Nombre | Lugar de entrega | Texto | CO
        Entrega.Domicilio | Dirección de entrega | Texto | CO
        # Empresa
        Empresa.Nombre | Razón social | Texto | PVAFDCREO
        Empresa.Nif | NIF | Texto | PVAFDCREO
        Empresa.Domicilio | Domicilio completo | Texto | PVAFDCREO
        Empresa.Calle | Calle | Texto | PVAFDCREO
        Empresa.CodigoPostal | Código postal | Texto | PVAFDCREO
        Empresa.Poblacion | Población | Texto | PVAFDCREO
        Empresa.Provincia | Provincia | Texto | PVAFDCREO
        Empresa.Telefono | Teléfono | Texto | PVAFDCREO
        Empresa.Web | Web | Texto | PVAFDCREO
        Empresa.Email | Correo electrónico | Texto | PVAFDCREO
        Empresa.Iban | IBAN de la empresa | Texto | PVAFDCREO
        Empresa.TextoPie | Texto de pie | Texto | PVAFDCREO
        # Página
        Pagina | Número de página | Texto | PVAFDCREO
        Paginas | Total de páginas | Texto | PVAFDCREO
        Idioma | Idioma del documento | Texto | PVAFDCREO
        # Líneas
        Linea.Numero | Número de línea | Entero | PVAFDCREO
        Linea.Descripcion | Descripción | Texto | PVAFDCREO
        Linea.Detalle | Detalle estándar (referencia del cliente, componentes, lotes) | Texto | PVAFD
        Linea.Detalle | Detalle estándar (fecha de entrega, cantidad cancelada) | Texto | C
        Linea.Detalle | Detalle estándar (lotes, almacén) | Texto | R
        Linea.Detalle | Detalle estándar (lotes, motivo) | Texto | E
        Linea.Detalle | Detalle estándar (especificaciones, fecha de entrega) | Texto | O
        Linea.Especificaciones | Especificaciones | Texto | O
        Linea.Cantidad | Cantidad | Cantidad | PVAFDCREO
        Linea.Precio | Precio | Precio | PVAFCRE
        Linea.PrecioPendiente | Aviso de precio por fijar | Texto | ARE
        Linea.Descuento | Descuento | Porcentaje | PVAF
        Linea.Descuento | Primer descuento | Porcentaje | CRE
        Linea.Descuento2 | Segundo descuento | Porcentaje | CRE
        Linea.CantidadDevuelta | Cantidad devuelta al proveedor | Cantidad | R
        Linea.PrecioNeto | Precio con descuento | Precio | PVAFCRE
        Linea.Impuesto | Tipo de impuesto | Porcentaje | PVAFCR
        Linea.CodigoImpuesto | Código de impuesto | Texto | PVAFCRE
        Linea.Base | Importe sin impuestos | Decimales | PVAFCRE
        Linea.EsConcepto | Es un concepto adicional | Logico | PVAF
        Linea.ReferenciaCliente | Referencia del cliente para el artículo | Texto | PVAFD
        Linea.Componentes | Componentes del kit | Texto | PVAFD
        Linea.Lotes | Lotes | Texto | ADRE
        Linea.Caducidad | Caducidad más próxima | Fecha | R
        Linea.Documento | Documento de origen | Texto | AFDRE
        Linea.Albaran | Número de albarán | Texto | FDE
        Linea.AlbaranProveedor | Número de albarán del proveedor | Texto | E
        Linea.FechaAlbaran | Fecha del albarán | Fecha | FDE
        Linea.Pedido | Número de pedido | Texto | AFR
        Linea.Presupuesto | Número de presupuesto | Texto | F
        Linea.SuReferencia | Referencia del cliente para el pedido | Texto | AF
        Linea.EntregadoA | Cliente que recibe la mercancía | Texto | F
        Linea.CantidadPedida | Cantidad pedida | Cantidad | VC
        Linea.CantidadCancelada | Cantidad cancelada | Cantidad | VC
        Linea.CantidadServida | Cantidad servida | Cantidad | V
        Linea.Motivo | Motivo de la devolución | Texto | DE
        Linea.Referencia | Referencia del proveedor para el artículo | Texto | CREO
        Linea.Unidad | Unidad en la que se pide | Texto | CO
        Linea.Contenido | Unidades del artículo en cada unidad pedida | Cantidad | CO
        Linea.Unidad | Unidad de compra | Texto | RE
        Linea.Contenido | Unidades del artículo en cada unidad de compra | Cantidad | RE
        Linea.CosteEntrada | Coste de entrada por unidad | Precio | R
        Linea.CantidadRecibida | Cantidad recibida | Cantidad | C
        Linea.FechaEntrega | Fecha de entrega de la línea | Fecha | CO
        Linea.Almacen | Almacén de entrega de la línea | Texto | C
        Linea.Almacen | Almacén de la línea | Texto | RE
        Linea.LugarEntrega | Lugar de entrega, si hay varios | Texto | C
        # Artículo de la línea
        Linea.Articulo.Codigo | Código | Texto | PVAFDCREO
        Linea.Articulo.Nombre | Nombre | Texto | PVAFDCREO
        Linea.Articulo.Descripcion | Descripción ampliada | Texto | PVAFDCREO
        Linea.Articulo.CodigoBarras | Código de barras | Texto | PVAFDCREO
        Linea.Articulo.Marca | Marca | Texto | PVAFDCREO
        Linea.Articulo.Fabricante | Fabricante | Texto | PVAFDCREO
        Linea.Articulo.Familia | Familia | Texto | PVAFDCREO
        Linea.Articulo.Variante | Variante | Texto | PVAFDCREO
        Linea.Articulo.Unidad | Unidad de medida | Texto | PVAFDCREO
        Linea.Articulo.PesoNeto | Peso neto por unidad | Cantidad | PVAFDCREO
        Linea.Articulo.PesoBruto | Peso bruto por unidad | Cantidad | PVAFDCREO
        Linea.Articulo.Origen | País de origen | Texto | PVAFDCREO
        Linea.Articulo.CodigoIntrastat | Nomenclatura combinada | Texto | PVAFDCREO
        # Vencimientos
        Vencimiento.Numero | Número de plazo | Entero | F
        Vencimiento.Fecha | Fecha | Fecha | F
        Vencimiento.Importe | Importe | Importe | F
        # Cuadro de impuestos
        Impuesto.Nombre | Impuesto | Texto | PVAFCR
        Impuesto.Base | Base | Decimales | PVAFCR
        Impuesto.Tipo | Tipo | Porcentaje | PVAFCR
        Impuesto.Cuota | Cuota | Decimales | PVAFCR
        Impuesto.TipoRecargo | Tipo de recargo | Porcentaje | PVAFCR
        Impuesto.CuotaRecargo | Cuota de recargo | Decimales | PVAFCR
        """;

    private static readonly Dictionary<TipoImpreso, List<CampoImpreso>> PorTipo = Leer();

    /// <summary>Las tablas del documento, con el campo que dice de quién es cada una.</summary>
    public static IReadOnlyList<string> TablasDe(TipoImpreso tipo) => PorTipo[tipo].Select(c => c.Campo.Fila).OfType<string>().Distinct().ToList();

    public static IReadOnlyList<CampoImpreso> De(TipoImpreso tipo, IReadOnlyList<CampoPropio> propios) =>
        [.. PorTipo[tipo], .. propios.Where(p => EsDe(tipo, p.Entidad)).Select(p => new CampoImpreso(
            new CampoFormula(p.EnFormula, p.Nombre, p.Formato, p.Entidad == "articulo" ? Linea : null),
            p.Entidad switch { "cliente" => "Cliente", "proveedor" => "Proveedor", "articulo" => "Artículo de la línea", _ => "Documento" }))];

    /// <summary>Si ese documento es de una ficha de esa clase: un documento de compra no tiene cliente.</summary>
    private static bool EsDe(TipoImpreso tipo, string entidad) => entidad switch
    {
        "factura" => tipo == TipoImpreso.Factura,
        "cliente" => !EsDeCompra(tipo),
        "proveedor" => EsDeCompra(tipo),
        _ => true,
    };

    private static bool EsDeCompra(TipoImpreso tipo) => tipo is TipoImpreso.PedidoCompra or TipoImpreso.AlbaranCompra or TipoImpreso.DevolucionCompra or TipoImpreso.PeticionOferta;

    /// <summary>Para leer las fórmulas de un diseño de ese documento.</summary>
    public static IDiccionarioFormula Diccionario(TipoImpreso tipo, IReadOnlyList<CampoPropio> propios) => new Campos(De(tipo, propios).Select(c => c.Campo));

    private static Dictionary<TipoImpreso, List<CampoImpreso>> Leer()
    {
        const string Letras = "PVAFDCREO";
        var leidos = Enum.GetValues<TipoImpreso>().ToDictionary(t => t, _ => new List<CampoImpreso>());
        var grupo = string.Empty;
        foreach (var renglon in Tabla.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            if (renglon.StartsWith('#'))
            {
                grupo = renglon[1..].Trim();
                continue;
            }

            var partes = renglon.Split(" | ");
            var punto = partes[0].IndexOf('.', StringComparison.Ordinal);
            var fila = punto > 0 && partes[0][..punto] is Linea or Vencimiento or Impuesto ? partes[0][..punto] : null;
            var campo = new CampoImpreso(new CampoFormula(partes[0], partes[1], Enum.Parse<FormatoValor>(partes[2]), fila), grupo);
            foreach (var letra in partes[3])
            {
                leidos[(TipoImpreso)(Letras.IndexOf(letra, StringComparison.Ordinal) + 1)].Add(campo);
            }
        }

        return leidos;
    }

    private sealed class Campos(IEnumerable<CampoFormula> campos) : IDiccionarioFormula
    {
        private readonly Dictionary<string, CampoFormula> _porClave = campos.GroupBy(c => Clave(c.Clave)).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);

        public CampoFormula? Buscar(string clave) => _porClave.GetValueOrDefault(Clave(clave));

        private static string Clave(string clave) => TextoPlano.SinAcentos(clave).ToUpperInvariant();
    }
}
