using System.Text.RegularExpressions;
using AlxorCore.Catalogo.Aplicacion;
using AlxorCore.Documentos.Aplicacion;
using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Formulas;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Organizacion.Aplicacion.Puertos;
using AlxorCore.Organizacion.Dominio;
using AlxorCore.Terceros.Aplicacion;

namespace AlxorCore.Documentos.Disenos;

/// <summary>Con qué diseño se pide imprimir. Sin decir nada, con el que le corresponda al documento.</summary>
public readonly record struct DisenoPedido
{
    private const string TextoEstandar = "estandar";

    /// <summary>Con el estándar del programa, tenga lo que tenga asignado.</summary>
    public static DisenoPedido Estandar { get; } = new() { EsEstandar = true };

    public bool EsEstandar { get; private init; }

    /// <summary>Con uno en concreto.</summary>
    public Guid? Id { get; private init; }

    public static DisenoPedido De(Guid id) => new() { Id = id };

    /// <summary>De lo que llega en la dirección: vacío, «estandar» o el identificador de un diseño.</summary>
    public static Resultado<DisenoPedido> Leer(string? texto) => texto?.Trim() switch
    {
        null or "" => Resultado.Ok(default(DisenoPedido)),
        { } t when t.Equals(TextoEstandar, StringComparison.OrdinalIgnoreCase) => Resultado.Ok(Estandar),
        { } t when Guid.TryParse(t, out var id) => Resultado.Ok(De(id)),
        _ => Resultado.Fallo<DisenoPedido>(Error.Validacion("diseno.pedido", "El diseño indicado no existe.")),
    };
}

/// <summary>Lo que hace falta saber de un documento para darle su diseño y los datos que ese diseño use.</summary>
/// <param name="ClienteId">El de la cabecera del documento: en una factura, el que la paga; en lo demás, el que recibe.</param>
/// <param name="Articulos">Los de sus líneas.</param>
public sealed record DocumentoAImprimir(TipoImpreso Tipo, Guid Id, string NumeroCompleto, Guid? ClienteId, IEnumerable<Guid?> Articulos)
{
    /// <summary>El de un documento de compra.</summary>
    public Guid? ProveedorId { get; init; }
}

/// <summary>De cada documento, lo que hace falta para darle su diseño.</summary>
public static class DocumentosAImprimir
{
    public static DocumentoAImprimir AImprimir(this PresupuestoImpreso p) => new(TipoImpreso.Presupuesto, p.Presupuesto.Id, p.Presupuesto.NumeroCompleto, p.Presupuesto.ClienteId,
        p.Presupuesto.Lineas.Select(l => l.ProductoId));

    public static DocumentoAImprimir AImprimir(this PedidoImpreso p) => new(TipoImpreso.PedidoVenta, p.Pedido.Id, p.Pedido.NumeroCompleto, p.Pedido.ClienteId, p.Pedido.Lineas.Select(l => l.ProductoId));

    public static DocumentoAImprimir AImprimir(this AlbaranImpreso a) => new(TipoImpreso.AlbaranVenta, a.Albaran.Id, a.Albaran.NumeroCompleto, a.Albaran.ClienteId,
        a.Albaran.Lineas.Select(l => l.ProductoId));

    public static DocumentoAImprimir AImprimir(this FacturaDto f) => new(TipoImpreso.Factura, f.Id, f.NumeroCompleto, f.ClienteId, f.Lineas.Select(l => l.ProductoId));

    public static DocumentoAImprimir AImprimir(this DevolucionImpresa d) => new(TipoImpreso.DevolucionVenta, d.Devolucion.Id, d.Devolucion.NumeroCompleto, d.Devolucion.ClienteId,
        d.Devolucion.Lineas.Select(l => l.ProductoId));

    public static DocumentoAImprimir AImprimir(this PedidoCompraImpreso p) => new(TipoImpreso.PedidoCompra, p.Pedido.Id, p.Pedido.NumeroCompleto, null, p.Pedido.Lineas.Select(l => l.ProductoId))
    {
        ProveedorId = p.Pedido.ProveedorId,
    };

    public static DocumentoAImprimir AImprimir(this AlbaranCompraImpreso a) => new(TipoImpreso.AlbaranCompra, a.Albaran.Id, a.Albaran.NumeroCompleto, null, a.Albaran.Lineas.Select(l => l.ProductoId))
    {
        ProveedorId = a.Albaran.ProveedorId,
    };

    public static DocumentoAImprimir AImprimir(this DevolucionCompraImpresa d) => new(TipoImpreso.DevolucionCompra, d.Devolucion.Id, d.Devolucion.NumeroCompleto, null, d.Devolucion.Lineas.Select(l => l.ProductoId))
    {
        ProveedorId = d.Devolucion.ProveedorId,
    };

    public static DocumentoAImprimir AImprimir(this PeticionOfertaImpresa p) => new(TipoImpreso.PeticionOferta, p.Peticion.Id, p.Peticion.Numero, null, p.Peticion.Lineas.Select(l => l.ProductoId)) { ProveedorId = p.ProveedorId };
}

/// <summary>
/// Da a cada documento el diseño con el que se imprime: el del cliente o el del proveedor; si no tiene, el de su serie; si tampoco, el de la empresa, y si no hay ninguno, el estándar. Lo que lee lo
/// guarda mientras dura la petición, para imprimir muchos de una vez sin repetir consultas.
/// </summary>
public sealed partial class SelectorDeDisenos(IRepositorioDisenos disenos, IRepositorioSeries series, IConsultaClientes clientes, IConsultaProveedores proveedores, IConsultaProductos articulos,
    ICamposPropios campos)
{
    private readonly Dictionary<Guid, Preparado?> _preparados = [];
    private readonly Dictionary<Guid, ClienteDto?> _clientes = [];
    private readonly Dictionary<Guid, ProveedorDto?> _proveedores = [];
    private readonly Dictionary<Guid, ProductoDto> _articulos = [];
    private readonly Dictionary<Guid, IReadOnlyDictionary<string, object?>> _valores = [];
    private readonly HashSet<Guid> _valoresLeidos = [];
    private Guid? _empresa;
    private IReadOnlyList<AsignacionDiseno>? _asignaciones;
    private IReadOnlyList<SerieNumeracion>? _series;
    private IReadOnlyList<CampoPropio>? _campos;

    /// <summary>Un diseño listo para usarse, con lo que necesita de otras fichas.</summary>
    private sealed record Preparado(TipoImpreso Tipo, string Nombre, bool Correcto, Diseno Diseno, IReadOnlyDictionary<Guid, byte[]> Imagenes, Necesita Necesita);

    /// <summary>De qué fichas saca datos un diseño, para no leer las que no usa.</summary>
    private sealed record Necesita(bool Tercero, bool Articulos, bool Campos, IReadOnlyList<CampoPropio> CamposPropios);

    /// <summary>Con qué se imprime el documento. Null dentro del resultado = con el diseño estándar.</summary>
    public async Task<Resultado<AjusteImpreso?>> ParaAsync(Guid empresaId, DocumentoAImprimir documento, DisenoPedido pedido = default, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(documento);
        Empezar(empresaId);
        if (pedido.EsEstandar || (pedido.Id ?? await AsignadoAsync(empresaId, documento, ct).ConfigureAwait(false)) is not { } id)
        {
            return Resultado.Ok<AjusteImpreso?>(null);
        }

        if (!_preparados.TryGetValue(id, out var preparado))
        {
            _preparados[id] = preparado = await PrepararAsync(empresaId, id, ct).ConfigureAwait(false);
        }

        if (preparado is null || preparado.Tipo != documento.Tipo || !preparado.Correcto)
        {
            // Los asignados se comprueban al asignarlos. Uno elegido a la hora de imprimir puede ser de otro documento o estar a medias.
            return pedido.Id is null ? Resultado.Ok<AjusteImpreso?>(null) : Resultado.Fallo<AjusteImpreso?>(preparado switch
            {
                null => Error.NoEncontrado("diseno.no_encontrado", "El diseño no existe."),
                _ when preparado.Tipo != documento.Tipo => Error.Validacion("diseno.documento", $"El diseño «{preparado.Nombre}» es de otro tipo de documento."),
                _ => Error.Conflicto("diseno.con_errores", $"El diseño «{preparado.Nombre}» tiene errores pendientes de corregir."),
            });
        }

        return Resultado.Ok<AjusteImpreso?>(new AjusteImpreso(preparado.Nombre, preparado.Diseno, preparado.Imagenes, await ApoyoAsync(empresaId, preparado.Necesita, documento, ct).ConfigureAwait(false)));
    }

    /// <summary>Con un diseño que todavía no está guardado, para verlo antes con ese documento.</summary>
    public async Task<AjusteImpreso> ProvisionalAsync(Guid empresaId, Diseno diseno, DocumentoAImprimir documento, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(diseno);
        ArgumentNullException.ThrowIfNull(documento);
        Empezar(empresaId);
        var necesita = await NecesitaAsync(empresaId, diseno, ct).ConfigureAwait(false);
        return new AjusteImpreso(string.Empty, diseno, await ImagenesAsync(empresaId, diseno, ct).ConfigureAwait(false), await ApoyoAsync(empresaId, necesita, documento, ct).ConfigureAwait(false));
    }

    /// <summary>Las imágenes que usa un diseño.</summary>
    public Task<IReadOnlyDictionary<Guid, byte[]>> ImagenesAsync(Guid empresaId, Diseno diseno, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(diseno);
        return disenos.ContenidosAsync(empresaId, diseno.Elementos.Select(e => e.ImagenId).OfType<Guid>().Distinct().ToList(), ct);
    }

    private void Empezar(Guid empresaId)
    {
        if (_empresa == empresaId)
        {
            return;
        }

        _empresa = empresaId;
        _preparados.Clear();
        _clientes.Clear();
        _proveedores.Clear();
        _articulos.Clear();
        _valores.Clear();
        _valoresLeidos.Clear();
        (_asignaciones, _series, _campos) = (null, null, null);
    }

    private async Task<Guid?> AsignadoAsync(Guid empresaId, DocumentoAImprimir documento, CancellationToken ct)
    {
        _asignaciones ??= await disenos.AsignacionesAsync(empresaId, ct: ct).ConfigureAwait(false);
        var suyas = _asignaciones.Where(a => a.Documento == documento.Tipo.EnSeries()).ToList();
        if (suyas.Count == 0)
        {
            return null;
        }

        if (documento.ClienteId is { } cliente && suyas.Find(a => a.ClienteId == cliente) is { } delCliente)
        {
            return delCliente.DisenoId;
        }

        if (documento.ProveedorId is { } proveedor && suyas.Find(a => a.ProveedorId == proveedor) is { } delProveedor)
        {
            return delProveedor.DisenoId;
        }

        if (suyas.Exists(a => a.Ambito == AmbitoDiseno.Serie))
        {
            _series ??= await series.ListarAsync(empresaId, ct).ConfigureAwait(false);
            var prefijo = DocumentosDeSerie.PrefijoDeNumero(documento.NumeroCompleto);
            var serie = _series.FirstOrDefault(s => DocumentosDeSerie.De(s.TipoDocumento).Contador == documento.Tipo.EnSeries() && s.Prefijo == prefijo);
            if (serie is not null && suyas.Find(a => a.SerieId == serie.Id) is { } deLaSerie)
            {
                return deLaSerie.DisenoId;
            }
        }

        return suyas.Find(a => a.Ambito == AmbitoDiseno.Empresa)?.DisenoId;
    }

    private async Task<Preparado?> PrepararAsync(Guid empresaId, Guid id, CancellationToken ct)
    {
        if (await disenos.ObtenerAsync(id, ct).ConfigureAwait(false) is not { } guardado || guardado.EmpresaId != empresaId || Diseno.DeJson(guardado.Contenido) is not { } diseno)
        {
            return null;
        }

        return new Preparado(guardado.Documento.EnImpresos(), guardado.Nombre, guardado.Correcto, diseno, await ImagenesAsync(empresaId, diseno, ct).ConfigureAwait(false),
            await NecesitaAsync(empresaId, diseno, ct).ConfigureAwait(false));
    }

    private async Task<Necesita> NecesitaAsync(Guid empresaId, Diseno diseno, CancellationToken ct)
    {
        // Se mira en el texto del diseño: que un rótulo se llame igual que un campo solo cuesta una lectura de más.
        var texto = diseno.EnJson();
        var (conTercero, conArticulos, conCampos) = (Nombra("Cliente.") || Nombra("Proveedor."), Nombra("Articulo.") || Nombra("Artículo."), Nombra("Campo."));
        if (!conCampos)
        {
            return new Necesita(conTercero, conArticulos, false, []);
        }

        _campos ??= await campos.ListarAsync(empresaId, ct).ConfigureAwait(false);
        return new Necesita(conTercero, conArticulos, true, ConLosRetirados(texto, _campos));

        bool Nombra(string campo) => texto.Contains(campo, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Un campo personalizado que se ha dado de baja o se ha borrado después de hacer el diseño sale vacío. Si no estuviera entre los que hay, la fórmula no se entendería y en el
    /// documento que recibe el cliente saldría escrita tal cual.
    /// </summary>
    internal static IReadOnlyList<CampoPropio> ConLosRetirados(string texto, IReadOnlyList<CampoPropio> vigentes)
    {
        var todos = new List<CampoPropio>(vigentes);
        foreach (Match usado in CampoUsado().Matches(texto))
        {
            var (de, clave) = (usado.Groups["de"].Value, usado.Groups["clave"].Value);
            var entidad = de.Length == 0 ? "factura" : TextoPlano.SinAcentos(de).TrimEnd('.').ToLowerInvariant();
            if (!todos.Exists(c => c.Entidad == entidad && c.Clave.Equals(clave, StringComparison.OrdinalIgnoreCase)))
            {
                todos.Add(new CampoPropio(entidad, clave, clave, FormatoValor.Texto));
            }
        }

        return todos;
    }

    [GeneratedRegex(@"(?<de>Cliente\.|Proveedor\.|Art[ií]culo\.)?Campo\.(?<clave>[\p{L}\p{N}_]+)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex CampoUsado();

    private async Task<DatosDeApoyo> ApoyoAsync(Guid empresaId, Necesita necesita, DocumentoAImprimir documento, CancellationToken ct)
    {
        ClienteDto? cliente = null;
        if (necesita.Tercero && documento.ClienteId is { } clienteId && !_clientes.TryGetValue(clienteId, out cliente))
        {
            _clientes[clienteId] = cliente = await clientes.ObtenerAsync(clienteId, ct).ConfigureAwait(false);
        }

        ProveedorDto? proveedor = null;
        if (necesita.Tercero && documento.ProveedorId is { } proveedorId && !_proveedores.TryGetValue(proveedorId, out proveedor))
        {
            _proveedores[proveedorId] = proveedor = await proveedores.ObtenerAsync(proveedorId, ct).ConfigureAwait(false);
        }

        var suyos = necesita.Articulos ? documento.Articulos.OfType<Guid>().Distinct().ToList() : [];
        if (suyos.Where(a => !_articulos.ContainsKey(a)).ToList() is { Count: > 0 } sinLeer)
        {
            foreach (var (id, articulo) in await articulos.ObtenerVariosAsync(sinLeer, ct).ConfigureAwait(false))
            {
                _articulos[id] = articulo;
            }
        }

        if (necesita.Campos)
        {
            var porLeer = suyos.Append(documento.Id).Concat(new[] { cliente?.Id, proveedor?.Id }.OfType<Guid>()).Where(_valoresLeidos.Add).ToList();
            foreach (var (id, valores) in porLeer.Count == 0 ? new Dictionary<Guid, IReadOnlyDictionary<string, object?>>() : await campos.ValoresAsync(empresaId, porLeer, ct).ConfigureAwait(false))
            {
                _valores[id] = valores;
            }
        }

        return new DatosDeApoyo
        {
            Cliente = cliente,
            Proveedor = proveedor,
            Articulos = suyos.Where(_articulos.ContainsKey).ToDictionary(a => a, a => _articulos[a]),
            CamposPropios = necesita.CamposPropios,
            Valores = _valores,
        };
    }
}

/// <summary>Los impresos que se diseñan, como los conocen las series y al revés.</summary>
public static class TiposImpreso
{
    public static TipoDocumento EnSeries(this TipoImpreso tipo) => tipo switch
    {
        TipoImpreso.Presupuesto => TipoDocumento.Presupuesto,
        TipoImpreso.PedidoVenta => TipoDocumento.PedidoVenta,
        TipoImpreso.AlbaranVenta => TipoDocumento.AlbaranVenta,
        TipoImpreso.Factura => TipoDocumento.Factura,
        TipoImpreso.DevolucionVenta => TipoDocumento.DevolucionVenta,
        TipoImpreso.PedidoCompra => TipoDocumento.PedidoCompra,
        TipoImpreso.AlbaranCompra => TipoDocumento.AlbaranCompra,
        TipoImpreso.DevolucionCompra => TipoDocumento.DevolucionCompra,
        TipoImpreso.PeticionOferta => TipoDocumento.PeticionOferta,
        _ => throw new ArgumentOutOfRangeException(nameof(tipo), tipo, null),
    };

    public static TipoImpreso EnImpresos(this TipoDocumento tipo) => tipo switch
    {
        TipoDocumento.Presupuesto => TipoImpreso.Presupuesto,
        TipoDocumento.PedidoVenta => TipoImpreso.PedidoVenta,
        TipoDocumento.AlbaranVenta => TipoImpreso.AlbaranVenta,
        TipoDocumento.Factura => TipoImpreso.Factura,
        TipoDocumento.DevolucionVenta => TipoImpreso.DevolucionVenta,
        TipoDocumento.PedidoCompra => TipoImpreso.PedidoCompra,
        TipoDocumento.AlbaranCompra => TipoImpreso.AlbaranCompra,
        TipoDocumento.DevolucionCompra => TipoImpreso.DevolucionCompra,
        TipoDocumento.PeticionOferta => TipoImpreso.PeticionOferta,
        _ => throw new ArgumentOutOfRangeException(nameof(tipo), tipo, null),
    };
}
