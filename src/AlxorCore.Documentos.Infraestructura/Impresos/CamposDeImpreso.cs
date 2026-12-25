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

    // Clave | nombre | formato | documentos: P presupuesto, V pedido, A albarán, F factura, D devolución.
    private const string Tabla = """
        # Documento
        Documento | Clase de documento | Texto | PVAFD
        Numero | Número | Texto | PVAFD
        Fecha | Fecha | Fecha | PVAFD
        Sello | Sello (anulada, cancelado, sustituido) | Texto | PVAFD
        Referencia | Referencia del cliente | Texto | PVAFD
        Observaciones | Observaciones | Texto | PVAFD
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
        AtencionDe | A la atención de | Texto | P
        PlazoEntrega | Plazo de entrega | Texto | P
        Version | Versión | Entero | P
        Abierto | Pendiente de respuesta | Logico | P
        FechaEntrega | Fecha de entrega | Fecha | V
        PedidoPor | Solicitado por | Texto | V
        EsBorrador | Borrador | Logico | V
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
        Almacen | Almacén | Texto | PVAFD
        Transportista | Transportista | Texto | PVAFD
        Incoterm | Incoterm | Texto | PVAF
        Portes | Portes | Texto | PVAF
        Matricula | Matrícula | Texto | AD
        Conductor | Conductor | Texto | A
        FechaSalida | Fecha de salida | Fecha | A
        FechaLlegada | Fecha de llegada | Fecha | A
        Bultos | Bultos | Entero | AD
        Peso | Peso en kg | Cantidad | A
        # Pago
        FormaPago | Forma de pago | Texto | PVAF
        ProntoPago | Descuento por pronto pago | Porcentaje | F
        Cuenta.Iban | IBAN para el ingreso | Texto | F
        Cuenta.Banco | Banco | Texto | F
        Cuenta.Bic | BIC (SWIFT) | Texto | F
        # Importes
        NombreImpuesto | Nombre del impuesto (IVA, IGIC) | Texto | PVAF
        HayDescuentos | Alguna línea lleva descuento | Logico | PVAF
        SumaLineas | Suma de las líneas | Importe | PVAF
        BaseImponible | Base imponible | Importe | PVAF
        CuotaImpuesto | Cuota del impuesto | Importe | PVAF
        CuotaRecargo | Recargo de equivalencia | Importe | PVAF
        PorcentajeRetencion | Porcentaje de retención | Porcentaje | F
        Retencion | Retención | Importe | F
        Suplidos | Suplidos | Importe | PVAF
        Total | Total | Importe | PVAF
        Divisa | Código de la moneda | Texto | PVAFD
        Moneda | Moneda, si no es el euro | Texto | PVAF
        Cambio | Cambio por euro | Precio | PVAF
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
        # Empresa
        Empresa.Nombre | Razón social | Texto | PVAFD
        Empresa.Nif | NIF | Texto | PVAFD
        Empresa.Domicilio | Domicilio completo | Texto | PVAFD
        Empresa.Calle | Calle | Texto | PVAFD
        Empresa.CodigoPostal | Código postal | Texto | PVAFD
        Empresa.Poblacion | Población | Texto | PVAFD
        Empresa.Provincia | Provincia | Texto | PVAFD
        Empresa.Telefono | Teléfono | Texto | PVAFD
        Empresa.Web | Web | Texto | PVAFD
        Empresa.Email | Correo electrónico | Texto | PVAFD
        Empresa.Iban | IBAN de la empresa | Texto | PVAFD
        Empresa.TextoPie | Texto de pie | Texto | PVAFD
        # Página
        Pagina | Número de página | Texto | PVAFD
        Paginas | Total de páginas | Texto | PVAFD
        Idioma | Idioma del documento | Texto | PVAFD
        # Líneas
        Linea.Numero | Número de línea | Entero | PVAFD
        Linea.Descripcion | Descripción | Texto | PVAFD
        Linea.Detalle | Detalle estándar (referencia del cliente, componentes, lotes) | Texto | PVAFD
        Linea.Cantidad | Cantidad | Cantidad | PVAFD
        Linea.Precio | Precio | Precio | PVAF
        Linea.PrecioPendiente | Aviso de precio por fijar | Texto | A
        Linea.Descuento | Descuento | Porcentaje | PVAF
        Linea.PrecioNeto | Precio con descuento | Precio | PVAF
        Linea.Impuesto | Tipo de impuesto | Porcentaje | PVAF
        Linea.CodigoImpuesto | Código de impuesto | Texto | PVAF
        Linea.Base | Importe sin impuestos | Decimales | PVAF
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
        Linea.CantidadPedida | Cantidad pedida | Cantidad | V
        Linea.CantidadCancelada | Cantidad cancelada | Cantidad | V
        Linea.CantidadServida | Cantidad servida | Cantidad | V
        Linea.Motivo | Motivo de la devolución | Texto | D
        # Artículo de la línea
        Linea.Articulo.Codigo | Código | Texto | PVAFD
        Linea.Articulo.Nombre | Nombre | Texto | PVAFD
        Linea.Articulo.Descripcion | Descripción ampliada | Texto | PVAFD
        Linea.Articulo.CodigoBarras | Código de barras | Texto | PVAFD
        Linea.Articulo.Marca | Marca | Texto | PVAFD
        Linea.Articulo.Fabricante | Fabricante | Texto | PVAFD
        Linea.Articulo.Familia | Familia | Texto | PVAFD
        Linea.Articulo.Variante | Variante | Texto | PVAFD
        Linea.Articulo.Unidad | Unidad de medida | Texto | PVAFD
        Linea.Articulo.PesoNeto | Peso neto por unidad | Cantidad | PVAFD
        Linea.Articulo.PesoBruto | Peso bruto por unidad | Cantidad | PVAFD
        Linea.Articulo.Origen | País de origen | Texto | PVAFD
        Linea.Articulo.CodigoIntrastat | Nomenclatura combinada | Texto | PVAFD
        # Vencimientos
        Vencimiento.Numero | Número de plazo | Entero | F
        Vencimiento.Fecha | Fecha | Fecha | F
        Vencimiento.Importe | Importe | Importe | F
        # Cuadro de impuestos
        Impuesto.Nombre | Impuesto | Texto | PVAF
        Impuesto.Base | Base | Decimales | PVAF
        Impuesto.Tipo | Tipo | Porcentaje | PVAF
        Impuesto.Cuota | Cuota | Decimales | PVAF
        Impuesto.TipoRecargo | Tipo de recargo | Porcentaje | PVAF
        Impuesto.CuotaRecargo | Cuota de recargo | Decimales | PVAF
        """;

    private static readonly Dictionary<TipoImpreso, List<CampoImpreso>> PorTipo = Leer();

    /// <summary>Las tablas del documento, con el campo que dice de quién es cada una.</summary>
    public static IReadOnlyList<string> TablasDe(TipoImpreso tipo) => PorTipo[tipo].Select(c => c.Campo.Fila).OfType<string>().Distinct().ToList();

    public static IReadOnlyList<CampoImpreso> De(TipoImpreso tipo, IReadOnlyList<CampoPropio> propios) =>
        [.. PorTipo[tipo], .. propios.Where(p => p.Entidad != "factura" || tipo == TipoImpreso.Factura).Select(p => new CampoImpreso(
            new CampoFormula(p.EnFormula, p.Nombre, p.Formato, p.Entidad == "articulo" ? Linea : null),
            p.Entidad switch { "cliente" => "Cliente", "articulo" => "Artículo de la línea", _ => "Documento" }))];

    /// <summary>Para leer las fórmulas de un diseño de ese documento.</summary>
    public static IDiccionarioFormula Diccionario(TipoImpreso tipo, IReadOnlyList<CampoPropio> propios) => new Campos(De(tipo, propios).Select(c => c.Campo));

    private static Dictionary<TipoImpreso, List<CampoImpreso>> Leer()
    {
        const string Letras = "PVAFD";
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
