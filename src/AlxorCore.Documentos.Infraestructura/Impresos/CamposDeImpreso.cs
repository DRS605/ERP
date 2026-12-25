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

    // Clave | nombre | formato | documentos: P presupuesto, V pedido, A albarán, F factura, D devolución, C pedido de compra.
    private const string Tabla = """
        # Documento
        Documento | Clase de documento | Texto | PVAFDC
        Numero | Número | Texto | PVAFDC
        Fecha | Fecha | Fecha | PVAFDC
        Sello | Sello (anulada, cancelado, sustituido) | Texto | PVAFDC
        Referencia | Referencia del cliente | Texto | PVAFD
        Referencia | Referencia del proveedor | Texto | C
        Observaciones | Observaciones | Texto | PVAFDC
        FechaOperacion | Fecha de la operación, si es otra | Fecha | F
        PeriodoFacturado | Periodo facturado | Texto | F
        Vencimiento | Vencimiento único | Fecha | F
        EsRectificativa | Es rectificativa | Logico | F
        EsCanje | Sustituye a facturas simplificadas | Logico | F
        Rectifica | Facturas que rectifica | Texto | F
        MotivoRectificacion | Motivo de la rectificación | Texto | F
        MotivoAnulacion | Motivo de la anulación | Texto | F
        Devolucion | Devolución que abona | Texto | F
        Validez | Válido hasta | Fecha | P
        AtencionDe | A la atención de | Texto | PC
        PlazoEntrega | Plazo de entrega | Texto | P
        Version | Versión | Entero | P
        Abierto | Pendiente de respuesta | Logico | P
        FechaEntrega | Fecha de entrega | Fecha | VC
        PedidoPor | Solicitado por | Texto | V
        EsBorrador | Borrador | Logico | VC
        PendienteAprobacion | Pendiente de aprobación | Logico | C
        Comprador | Comprador | Texto | C
        SustituyeAlDel | Fecha del envío al que sustituye | Fecha | C
        VariasEntregas | Se entrega en varios lugares | Logico | C
        HayReferencias | Alguna línea tiene referencia del proveedor | Logico | C
        Pedidos | Pedidos | Texto | A
        VariosPedidos | Es de varios pedidos | Logico | A
        Valorado | Albarán valorado | Logico | A
        Motivo | Motivo de la devolución | Texto | D
        Albaranes | Albaranes de origen | Texto | D
        VariosAlbaranes | Es de varios albaranes | Logico | D
        Facturas | Facturas de origen | Texto | D
        VariasFacturas | Es de varias facturas | Logico | D
        Reclamacion | Reclamación | Texto | D
        PorRecibir | Pendiente de recibir | Logico | D
        FechaRecepcion | Fecha de recepción | Fecha | D
        Abonos | Facturas de abono | Texto | D
        # Comercial y transporte
        Comercial | Comercial | Texto | PVAF
        Almacen | Almacén | Texto | PVAFDC
        Transportista | Transportista | Texto | PVAFDC
        Incoterm | Incoterm | Texto | PVAFC
        Portes | Portes | Texto | PVAFC
        Matricula | Matrícula | Texto | AD
        Conductor | Conductor | Texto | A
        FechaSalida | Fecha de salida | Fecha | A
        FechaLlegada | Fecha de llegada | Fecha | A
        Bultos | Bultos | Entero | AD
        Peso | Peso en kg | Cantidad | A
        # Pago
        FormaPago | Forma de pago | Texto | PVAFC
        ProntoPago | Descuento por pronto pago | Porcentaje | F
        Cuenta.Iban | IBAN para el ingreso | Texto | F
        Cuenta.Banco | Banco | Texto | F
        Cuenta.Bic | BIC (SWIFT) | Texto | F
        # Importes
        NombreImpuesto | Nombre del impuesto (IVA, IGIC) | Texto | PVAFC
        HayDescuentos | Alguna línea lleva descuento | Logico | PVAFC
        SumaLineas | Suma de las líneas | Importe | PVAFC
        BaseImponible | Base imponible | Importe | PVAFC
        CuotaImpuesto | Cuota del impuesto | Importe | PVAFC
        CuotaRecargo | Recargo de equivalencia | Importe | PVAFC
        PorcentajeRetencion | Porcentaje de retención | Porcentaje | F
        Retencion | Retención | Importe | F
        Suplidos | Suplidos | Importe | PVAF
        Total | Total | Importe | PVAFC
        Divisa | Código de la moneda | Texto | PVAFDC
        Moneda | Moneda, si no es el euro | Texto | PVAFC
        Cambio | Cambio por euro | Precio | PVAFC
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
        Proveedor.Nombre | Nombre | Texto | C
        Proveedor.Nif | NIF | Texto | C
        Proveedor.Domicilio | Domicilio completo | Texto | C
        Proveedor.Codigo | Código | Texto | C
        Proveedor.NombreComercial | Nombre comercial | Texto | C
        Proveedor.Calle | Calle | Texto | C
        Proveedor.CodigoPostal | Código postal | Texto | C
        Proveedor.Poblacion | Población | Texto | C
        Proveedor.Provincia | Provincia | Texto | C
        Proveedor.Pais | País | Texto | C
        Proveedor.Email | Correo electrónico | Texto | C
        Proveedor.Tipo | Tipo de proveedor | Texto | C
        # Entrega
        Entrega.Nombre | Lugar de entrega | Texto | C
        Entrega.Domicilio | Dirección de entrega | Texto | C
        # Empresa
        Empresa.Nombre | Razón social | Texto | PVAFDC
        Empresa.Nif | NIF | Texto | PVAFDC
        Empresa.Domicilio | Domicilio completo | Texto | PVAFDC
        Empresa.Calle | Calle | Texto | PVAFDC
        Empresa.CodigoPostal | Código postal | Texto | PVAFDC
        Empresa.Poblacion | Población | Texto | PVAFDC
        Empresa.Provincia | Provincia | Texto | PVAFDC
        Empresa.Telefono | Teléfono | Texto | PVAFDC
        Empresa.Web | Web | Texto | PVAFDC
        Empresa.Email | Correo electrónico | Texto | PVAFDC
        Empresa.Iban | IBAN de la empresa | Texto | PVAFDC
        Empresa.TextoPie | Texto de pie | Texto | PVAFDC
        # Página
        Pagina | Número de página | Texto | PVAFDC
        Paginas | Total de páginas | Texto | PVAFDC
        Idioma | Idioma del documento | Texto | PVAFDC
        # Líneas
        Linea.Numero | Número de línea | Entero | PVAFDC
        Linea.Descripcion | Descripción | Texto | PVAFDC
        Linea.Detalle | Detalle estándar (referencia del cliente, componentes, lotes) | Texto | PVAFD
        Linea.Detalle | Detalle estándar (fecha de entrega, cantidad cancelada) | Texto | C
        Linea.Cantidad | Cantidad | Cantidad | PVAFDC
        Linea.Precio | Precio | Precio | PVAFC
        Linea.PrecioPendiente | Aviso de precio por fijar | Texto | A
        Linea.Descuento | Descuento | Porcentaje | PVAF
        Linea.Descuento | Primer descuento | Porcentaje | C
        Linea.Descuento2 | Segundo descuento | Porcentaje | C
        Linea.PrecioNeto | Precio con descuento | Precio | PVAFC
        Linea.Impuesto | Tipo de impuesto | Porcentaje | PVAFC
        Linea.CodigoImpuesto | Código de impuesto | Texto | PVAFC
        Linea.Base | Importe sin impuestos | Decimales | PVAFC
        Linea.EsConcepto | Es un concepto adicional | Logico | PVAF
        Linea.ReferenciaCliente | Referencia del cliente para el artículo | Texto | PVAFD
        Linea.Componentes | Componentes del kit | Texto | PVAFD
        Linea.Lotes | Lotes | Texto | AD
        Linea.Documento | Documento de origen | Texto | AFD
        Linea.Albaran | Número de albarán | Texto | FD
        Linea.FechaAlbaran | Fecha del albarán | Fecha | FD
        Linea.Pedido | Número de pedido | Texto | AF
        Linea.Presupuesto | Número de presupuesto | Texto | F
        Linea.SuReferencia | Referencia del cliente para el pedido | Texto | AF
        Linea.EntregadoA | Cliente que recibe la mercancía | Texto | F
        Linea.CantidadPedida | Cantidad pedida | Cantidad | VC
        Linea.CantidadCancelada | Cantidad cancelada | Cantidad | VC
        Linea.CantidadServida | Cantidad servida | Cantidad | V
        Linea.Motivo | Motivo de la devolución | Texto | D
        Linea.Referencia | Referencia del proveedor para el artículo | Texto | C
        Linea.Unidad | Unidad en la que se pide | Texto | C
        Linea.Contenido | Unidades del artículo en cada unidad pedida | Cantidad | C
        Linea.CantidadRecibida | Cantidad recibida | Cantidad | C
        Linea.FechaEntrega | Fecha de entrega de la línea | Fecha | C
        Linea.Almacen | Almacén de entrega de la línea | Texto | C
        Linea.LugarEntrega | Lugar de entrega, si hay varios | Texto | C
        # Artículo de la línea
        Linea.Articulo.Codigo | Código | Texto | PVAFDC
        Linea.Articulo.Nombre | Nombre | Texto | PVAFDC
        Linea.Articulo.Descripcion | Descripción ampliada | Texto | PVAFDC
        Linea.Articulo.CodigoBarras | Código de barras | Texto | PVAFDC
        Linea.Articulo.Marca | Marca | Texto | PVAFDC
        Linea.Articulo.Fabricante | Fabricante | Texto | PVAFDC
        Linea.Articulo.Familia | Familia | Texto | PVAFDC
        Linea.Articulo.Variante | Variante | Texto | PVAFDC
        Linea.Articulo.Unidad | Unidad de medida | Texto | PVAFDC
        Linea.Articulo.PesoNeto | Peso neto por unidad | Cantidad | PVAFDC
        Linea.Articulo.PesoBruto | Peso bruto por unidad | Cantidad | PVAFDC
        Linea.Articulo.Origen | País de origen | Texto | PVAFDC
        Linea.Articulo.CodigoIntrastat | Nomenclatura combinada | Texto | PVAFDC
        # Vencimientos
        Vencimiento.Numero | Número de plazo | Entero | F
        Vencimiento.Fecha | Fecha | Fecha | F
        Vencimiento.Importe | Importe | Importe | F
        # Cuadro de impuestos
        Impuesto.Nombre | Impuesto | Texto | PVAFC
        Impuesto.Base | Base | Decimales | PVAFC
        Impuesto.Tipo | Tipo | Porcentaje | PVAFC
        Impuesto.Cuota | Cuota | Decimales | PVAFC
        Impuesto.TipoRecargo | Tipo de recargo | Porcentaje | PVAFC
        Impuesto.CuotaRecargo | Cuota de recargo | Decimales | PVAFC
        """;

    private static readonly Dictionary<TipoImpreso, List<CampoImpreso>> PorTipo = Leer();

    /// <summary>Las tablas del documento, con el campo que dice de quién es cada una.</summary>
    public static IReadOnlyList<string> TablasDe(TipoImpreso tipo) => PorTipo[tipo].Select(c => c.Campo.Fila).OfType<string>().Distinct().ToList();

    public static IReadOnlyList<CampoImpreso> De(TipoImpreso tipo, IReadOnlyList<CampoPropio> propios) =>
        [.. PorTipo[tipo], .. propios.Where(p => EsDe(tipo, p.Entidad)).Select(p => new CampoImpreso(
            new CampoFormula(p.EnFormula, p.Nombre, p.Formato, p.Entidad == "articulo" ? Linea : null),
            p.Entidad switch { "cliente" => "Cliente", "proveedor" => "Proveedor", "articulo" => "Artículo de la línea", _ => "Documento" }))];

    /// <summary>Si ese documento es de una ficha de esa clase: un pedido de compra no tiene cliente.</summary>
    private static bool EsDe(TipoImpreso tipo, string entidad) => entidad switch
    {
        "factura" => tipo == TipoImpreso.Factura,
        "cliente" => tipo != TipoImpreso.PedidoCompra,
        "proveedor" => tipo == TipoImpreso.PedidoCompra,
        _ => true,
    };

    /// <summary>Para leer las fórmulas de un diseño de ese documento.</summary>
    public static IDiccionarioFormula Diccionario(TipoImpreso tipo, IReadOnlyList<CampoPropio> propios) => new Campos(De(tipo, propios).Select(c => c.Campo));

    private static Dictionary<TipoImpreso, List<CampoImpreso>> Leer()
    {
        const string Letras = "PVAFDC";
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
