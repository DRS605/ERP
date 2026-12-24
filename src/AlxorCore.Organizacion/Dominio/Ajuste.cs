using System.Globalization;
using AlxorCore.Nucleo.Dominio;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Organizacion.Dominio;

/// <summary>Tipo de dato de un ajuste del catálogo. Determina cómo se valida y se interpreta el valor (texto).</summary>
public enum TipoAjuste
{
    Texto,
    Entero,
    Numero,
    Booleano,

    /// <summary>Una dirección https:// a la que se llega desde internet.</summary>
    DireccionWeb,
}

/// <summary>
/// Definición de un ajuste del <b>catálogo</b> (no un valor): clave estable, sección para agrupar en la UI,
/// tipo de dato, valor por defecto y descripción. El catálogo es fijo en código (no editable en runtime),
/// como en la mayoría de ERP la lista de parámetros la define el fabricante; lo configurable es el valor.
/// </summary>
public sealed record DefinicionAjuste(string Clave, string Seccion, TipoAjuste Tipo, string ValorPorDefecto, string Descripcion);

/// <summary>
/// Catálogo de <b>ajustes</b> de la instalación: la lista de parámetros tipados que Core reconoce. Cada
/// ajuste se resuelve en cascada (valor de empresa → valor de grupo → valor por defecto del catálogo),
/// evitando crear una columna o un agregado por cada opción simple.
/// </summary>
public static class CatalogoAjustes
{
    // Claves estables (contrato consumido por otros módulos vía IAjustes). No cambiar una vez publicadas.
    public const string DecimalesPrecios = "decimales.precios";
    public const string DecimalesCantidades = "decimales.cantidades";
    public const string DivisaFuncional = "divisa.funcional";
    public const string VentasPreciosIvaIncluido = "ventas.precios_iva_incluido";
    public const string VentasIvaDefecto = "ventas.iva_defecto";
    public const string VentasDiasValidezPresupuesto = "ventas.dias_validez_presupuesto";
    public const string VentasDiasReclamacion = "ventas.dias_respuesta_reclamacion";
    public const string VentasImpuestoPlasticoAparte = "ventas.impuesto_plastico_aparte";
    public const string IvaGranEmpresa = "iva.gran_empresa";
    public const string ComprasPrecioProveedorAlRecibir = "compras.precio_proveedor_al_recibir";
    public const string ComprasCosteFichaAlRecibir = "compras.coste_ficha_al_recibir";
    public const string TransporteDireccionDeca = "transporte.direccion_deca";
    public const string UnidadMedidaGeneral = "general.unidad_medida";
    public const string CorreoRemitenteNombre = "correo.remitente_nombre";
    public const string CorreoResponderA = "correo.responder_a";
    public const string CorreoFirma = "correo.firma";

    /// <summary>Definiciones reconocidas, en orden de presentación.</summary>
    public static readonly IReadOnlyList<DefinicionAjuste> Definiciones = new[]
    {
        new DefinicionAjuste(DecimalesPrecios, "General", TipoAjuste.Entero, "2", "Número de decimales por defecto en los precios."),
        new DefinicionAjuste(DecimalesCantidades, "General", TipoAjuste.Entero, "2", "Número de decimales por defecto en las cantidades."),
        new DefinicionAjuste(DivisaFuncional, "General", TipoAjuste.Texto, "EUR", "Divisa funcional por defecto (código ISO)."),
        new DefinicionAjuste(UnidadMedidaGeneral, "General", TipoAjuste.Texto, "UD", "Unidad de medida general por defecto."),
        new DefinicionAjuste(VentasPreciosIvaIncluido, "Ventas", TipoAjuste.Booleano, "false", "Los precios de las líneas de venta se tratan con IVA incluido."),
        new DefinicionAjuste(VentasIvaDefecto, "Ventas", TipoAjuste.Texto, "IVA21", "Código de IVA por defecto en las líneas de venta sin IVA ni artículo (p. ej. IVA21, IVA10, IVA4)."),
        new DefinicionAjuste(VentasDiasValidezPresupuesto, "Ventas", TipoAjuste.Entero, "30", "Días que vale un presupuesto nuevo si no se dice otra cosa."),
        new DefinicionAjuste(VentasDiasReclamacion, "Ventas", TipoAjuste.Entero, "15", "Días para contestar a la reclamación de un cliente. Con 0 no se le pone plazo."),
        new DefinicionAjuste(VentasImpuestoPlasticoAparte, "Ventas", TipoAjuste.Booleano, "true", "El impuesto de los envases de plástico que fabrica la empresa se añade en una línea aparte de la factura. Si no, se entiende incluido en el precio y la factura solo dice cuánto es."),
        new DefinicionAjuste(IvaGranEmpresa, "Impuestos", TipoAjuste.Booleano, "false", "La empresa vendió más de 6.010.121,04 € el año anterior: para recuperar el IVA de una factura que no se cobra hay que esperar un año en vez de seis meses. Si lo que se facturó con el ERP ya pasa de esa cifra se tiene en cuenta aunque no se marque."),
        new DefinicionAjuste(ComprasPrecioProveedorAlRecibir, "Compras", TipoAjuste.Booleano, "true", "Al recibir mercancía, un precio distinto al del proveedor en el pedido pasa a ser su precio en la ficha del artículo (se puede cambiar en cada recepción)."),
        new DefinicionAjuste(ComprasCosteFichaAlRecibir, "Compras", TipoAjuste.Booleano, "false", "Al recibir mercancía del proveedor habitual, lo que ha costado pasa a ser el precio de compra de la ficha del artículo."),
        new DefinicionAjuste(TransporteDireccionDeca, "Transporte", TipoAjuste.DireccionWeb, "", "Dirección de internet de este ERP (https://…) desde la que un agente o el conductor descarga el DeCA al leer su código QR. Los ya emitidos se quedan con la que tenían."),
        new DefinicionAjuste(CorreoRemitenteNombre, "Correo", TipoAjuste.Texto, "", "Nombre mostrado como remitente en los correos (si se deja vacío, el del servidor)."),
        new DefinicionAjuste(CorreoResponderA, "Correo", TipoAjuste.Texto, "", "Dirección de «responder a» en los correos enviados."),
        new DefinicionAjuste(CorreoFirma, "Correo", TipoAjuste.Texto, "", "Firma que se añade al pie del cuerpo de los correos."),
    };

    /// <summary>Con la ruta del documento detrás ha de caber en un código QR que se lea bien.</summary>
    private const int LongitudMaximaDireccion = 150;

    private static readonly Dictionary<string, DefinicionAjuste> PorClave =
        Definiciones.ToDictionary(d => d.Clave, StringComparer.Ordinal);

    /// <summary>Devuelve la definición de una clave, o <c>null</c> si no está en el catálogo.</summary>
    public static DefinicionAjuste? Buscar(string? clave) =>
        clave is not null && PorClave.TryGetValue(clave, out var def) ? def : null;

    /// <summary>Normaliza un valor según el tipo (recorta, pasa booleanos a <c>true/false</c>); <c>null</c> si no es válido.</summary>
    public static string? Normalizar(DefinicionAjuste definicion, string? valor)
    {
        ArgumentNullException.ThrowIfNull(definicion);
        var v = (valor ?? string.Empty).Trim();
        switch (definicion.Tipo)
        {
            case TipoAjuste.Texto:
                return v;
            case TipoAjuste.Entero:
                return int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n)
                    ? n.ToString(CultureInfo.InvariantCulture) : null;
            case TipoAjuste.Numero:
                return decimal.TryParse(v, NumberStyles.Number, CultureInfo.InvariantCulture, out var d)
                    ? d.ToString(CultureInfo.InvariantCulture) : null;
            case TipoAjuste.DireccionWeb:
                return v.Length == 0 ? v : DireccionPublica(v);
            case TipoAjuste.Booleano:
                if (bool.TryParse(v, out var b))
                {
                    return b ? "true" : "false";
                }

                return v is "1" ? "true" : v is "0" ? "false" : null;
            default:
                return null;
        }
    }

    /// <summary>Por qué no vale un valor.</summary>
    public static string MotivoNoValido(DefinicionAjuste definicion)
    {
        ArgumentNullException.ThrowIfNull(definicion);
        return definicion.Tipo == TipoAjuste.DireccionWeb
            ? "La dirección ha de ser de internet y empezar por https://, como https://erp.miempresa.es (no vale localhost ni una dirección de la red local)."
            : $"El valor no es válido para un ajuste de tipo {definicion.Tipo}.";
    }

    // Sin barra final. Null si no se llega a ella desde fuera: sin cifrar, de este equipo, de la red local o con algo más que la dirección.
    private static string? DireccionPublica(string texto)
    {
        if (texto.Length > LongitudMaximaDireccion || !Uri.TryCreate(texto, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps
            || uri.UserInfo.Length > 0 || uri.Query.Length > 0 || uri.Fragment.Length > 0 || uri.IsLoopback)
        {
            return null;
        }

        var valida = uri.HostNameType switch
        {
            UriHostNameType.Dns => uri.Host.Contains('.', StringComparison.Ordinal) && !uri.Host.EndsWith(".local", StringComparison.OrdinalIgnoreCase),
            UriHostNameType.IPv4 => System.Net.IPAddress.Parse(uri.Host).GetAddressBytes() is var b
                && !(b[0] is 0 or 10 or 127 || (b[0] == 172 && b[1] is >= 16 and <= 31) || (b[0] == 192 && b[1] == 168) || (b[0] == 169 && b[1] == 254)),
            _ => false,
        };
        return valida ? uri.GetLeftPart(UriPartial.Path).TrimEnd('/') : null;
    }
}

/// <summary>
/// <b>Ajuste</b>: valor almacenado de un parámetro del catálogo para un grupo, con posible <b>override por
/// empresa</b>. Una fila con <see cref="EmpresaId"/> nulo es el valor de grupo; con empresa, el override de
/// esa empresa. Pertenece al grupo (holding). El valor se guarda como texto y se valida contra el tipo del
/// catálogo (<see cref="CatalogoAjustes"/>).
/// </summary>
public sealed class Ajuste : RaizAgregadoGrupo<Guid>
{
    private Ajuste(Guid id)
        : base(id, Guid.Empty)
    {
        Clave = null!;
        Valor = null!;
    }

    private Ajuste(Guid id, Guid grupoId, Guid? empresaId, string clave, string valor, DateTimeOffset ahora)
        : base(id, grupoId)
    {
        EmpresaId = empresaId;
        Clave = clave;
        Valor = valor;
        CreadoEn = ahora;
        ActualizadoEn = ahora;
    }

    /// <summary>Empresa del override; <c>null</c> para el valor de grupo.</summary>
    public Guid? EmpresaId { get; private set; }

    /// <summary>Clave del ajuste (debe existir en <see cref="CatalogoAjustes"/>).</summary>
    public string Clave { get; private set; }

    /// <summary>Valor como texto, interpretado según el tipo del catálogo.</summary>
    public string Valor { get; private set; }

    public DateTimeOffset CreadoEn { get; private set; }

    public DateTimeOffset ActualizadoEn { get; private set; }

    public static Resultado<Ajuste> Crear(Guid grupoId, Guid? empresaId, string? clave, string? valor, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);

        var definicion = CatalogoAjustes.Buscar(clave);
        if (definicion is null)
        {
            return Resultado.Fallo<Ajuste>(Error.Validacion("ajuste.clave_desconocida", "El ajuste indicado no existe en el catálogo."));
        }

        var normalizado = CatalogoAjustes.Normalizar(definicion, valor);
        if (normalizado is null)
        {
            return Resultado.Fallo<Ajuste>(Error.Validacion("ajuste.valor_invalido", CatalogoAjustes.MotivoNoValido(definicion)));
        }

        return Resultado.Ok(new Ajuste(Guid.NewGuid(), grupoId, empresaId, definicion.Clave, normalizado, reloj.AhoraUtc));
    }

    /// <summary>Cambia el valor, validándolo contra el tipo del catálogo.</summary>
    public Resultado EstablecerValor(string? valor, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);

        var definicion = CatalogoAjustes.Buscar(Clave);
        if (definicion is null)
        {
            return Resultado.Fallo(Error.Validacion("ajuste.clave_desconocida", "El ajuste indicado no existe en el catálogo."));
        }

        var normalizado = CatalogoAjustes.Normalizar(definicion, valor);
        if (normalizado is null)
        {
            return Resultado.Fallo(Error.Validacion("ajuste.valor_invalido", CatalogoAjustes.MotivoNoValido(definicion)));
        }

        Valor = normalizado;
        ActualizadoEn = reloj.AhoraUtc;
        return Resultado.Ok();
    }
}
