using AlxorCore.Catalogo.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Catalogo.Aplicacion;

/// <summary>Repositorio de las referencias que dan los clientes a los artículos.</summary>
public interface IRepositorioReferenciasCliente
{
    /// <summary>Las de un cliente o las de un tipo de cliente, para cambiarlas.</summary>
    Task<IReadOnlyList<ReferenciaCliente>> DeDuenoAsync(DuenoPrecios dueno, CancellationToken ct = default);

    Task<IReadOnlyList<ReferenciaCliente>> DeArticuloAsync(Guid productoId, CancellationToken ct = default);

    /// <summary>Las del cliente y las de su tipo que tienen esos artículos.</summary>
    Task<IReadOnlyList<ReferenciaCliente>> ParaVenderAsync(Guid clienteId, Guid? tipoClienteId, IReadOnlyCollection<Guid> productos, CancellationToken ct = default);

    /// <summary>Los artículos a los que el cliente, o los de su tipo, dan ese código o un código de barras con alguna de esas claves.</summary>
    Task<IReadOnlyList<Guid>> ArticulosPorCodigoAsync(Guid clienteId, Guid? tipoClienteId, string clave, IReadOnlyList<string> clavesBarras, CancellationToken ct = default);

    /// <summary>Los artículos cuyo código, nombre o código de barras del cliente, o de los de su tipo, lleva ese texto.</summary>
    Task<IReadOnlyList<Guid>> ArticulosConTextoAsync(Guid clienteId, Guid? tipoClienteId, string texto, CancellationToken ct = default);

    Task<ReferenciaCliente?> ObtenerAsync(Guid id, CancellationToken ct = default);

    void Agregar(ReferenciaCliente referencia);

    void Eliminar(ReferenciaCliente referencia);
}

/// <summary>Cómo llama a un artículo el cliente al que se le vende.</summary>
/// <param name="Nombre">Null = usa el nuestro.</param>
public sealed record ReferenciaVendida(string Codigo, string? Nombre);

/// <summary>Una referencia, con el cliente o el tipo de cliente que la usa y el artículo al que se la da.</summary>
/// <param name="Dueno">El nombre del cliente o el del tipo.</param>
/// <param name="CodigoCliente">El código del cliente en su ficha. Null si es de un tipo.</param>
/// <param name="Referencia">El código del artículo: nuestro.</param>
/// <param name="Vigente">Es la que se usa hoy.</param>
/// <param name="Repetida">Otro artículo al que el mismo cliente le da hoy el mismo código.</param>
public sealed record ReferenciaClienteDto(Guid Id, Guid? ClienteId, Guid? TipoClienteId, string Dueno, string? CodigoCliente, Guid ProductoId, string? Referencia, string Articulo, bool ArticuloActivo,
    string Codigo, string? Nombre, string? CodigoBarras, DateOnly? Desde, DateOnly? Hasta, string? Notas, bool Vigente, string? Repetida);

/// <summary>Las referencias de un cliente o de un tipo de cliente.</summary>
/// <param name="Tipo">El tipo del cliente, si lo tiene: los artículos sin referencia suya llevan la de su tipo.</param>
/// <param name="DeSuTipo">Cuántas tiene su tipo.</param>
public sealed record ReferenciasDeDuenoDto(string Nombre, Guid? TipoId, string? Tipo, int DeSuTipo, IReadOnlyList<ReferenciaClienteDto> Referencias);

/// <summary>Los datos de una referencia. Se rellena el cliente o el tipo de cliente.</summary>
public sealed record DatosReferenciaCliente(Guid ProductoId, string? Codigo, Guid? ClienteId = null, Guid? TipoClienteId = null, string? Nombre = null, string? CodigoBarras = null, DateOnly? Desde = null,
    DateOnly? Hasta = null, string? Notas = null)
{
    internal FichaReferenciaCliente Ficha => new(Codigo, Nombre, CodigoBarras, Desde, Hasta, Notas);
}

/// <summary>Copiar a un cliente o a un tipo de cliente las referencias de otro.</summary>
public sealed record CopiarReferencias(Guid? ClienteId = null, Guid? TipoClienteId = null, Guid? DeClienteId = null, Guid? DeTipoClienteId = null);

/// <summary>Las que se han copiado y los artículos que se han quedado como estaban porque ya la tenían.</summary>
public sealed record CopiaReferenciasDto(int Copiadas, int YaTenia);

/// <summary>Una fila de un fichero de referencias.</summary>
/// <param name="Articulo">El código del artículo: nuestro.</param>
/// <param name="CodigoBarrasArticulo">El código de barras del artículo.</param>
/// <param name="Codigo">El que le da el cliente.</param>
public sealed record FilaReferencia(int Numero, string? Articulo, string? CodigoBarrasArticulo, string? Codigo, string? Nombre = null, string? CodigoBarras = null);

/// <summary>Qué pasa con una fila del fichero.</summary>
public enum EstadoFilaReferencia
{
    Nueva = 1,
    Cambia = 2,
    Igual = 3,

    /// <summary>Ningún artículo tiene esos códigos.</summary>
    SinArticulo = 4,
    Error = 5,
}

/// <summary>Una fila del fichero y lo que hace.</summary>
/// <param name="Antes">El código que tenía, si cambia.</param>
public sealed record FilaReferenciaDto(int Fila, string? CodigoArticulo, Guid? ProductoId, string? Articulo, string? Codigo, string? Nombre, string? CodigoBarras, EstadoFilaReferencia Estado, string? Antes, string? Motivo);

/// <summary>Lo leído de un fichero de referencias.</summary>
/// <param name="Aplicadas">Falso = solo se ha mirado qué cambiaría.</param>
public sealed record ReferenciasImportadasDto(IReadOnlyList<FilaReferenciaDto> Filas, bool Aplicadas)
{
    public int Cambian => Filas.Count(f => f.Estado is EstadoFilaReferencia.Nueva or EstadoFilaReferencia.Cambia);
}

/// <summary>Las referencias que los clientes y los tipos de cliente dan a nuestros artículos.</summary>
public sealed class ReferenciasDeCliente
{
    private readonly IRepositorioReferenciasCliente _referencias;
    private readonly IRepositorioProductos _productos;
    private readonly IClientesDeVenta _clientes;
    private readonly IUnidadDeTrabajoCatalogo _unidad;
    private readonly IReloj _reloj;

    public ReferenciasDeCliente(IRepositorioReferenciasCliente referencias, IRepositorioProductos productos, IClientesDeVenta clientes, IUnidadDeTrabajoCatalogo unidad, IReloj reloj)
    {
        _referencias = referencias;
        _productos = productos;
        _clientes = clientes;
        _unidad = unidad;
        _reloj = reloj;
    }

    public async Task<Resultado<ReferenciasDeDuenoDto>> ListarAsync(Guid empresaId, DuenoPrecios dueno, CancellationToken ct = default)
    {
        var leido = await DuenoAsync(empresaId, dueno, ct).ConfigureAwait(false);
        if (leido.EsFallo)
        {
            return Resultado.Fallo<ReferenciasDeDuenoDto>(leido.Error);
        }

        var (nombre, cliente) = leido.Valor;
        var deSuTipo = cliente?.TipoId is { } tipo ? (await _referencias.DeDuenoAsync(DuenoPrecios.Tipo(tipo), ct).ConfigureAwait(false)).Select(r => r.ProductoId).Distinct().Count() : 0;
        var suyas = await ConDatosAsync(await _referencias.DeDuenoAsync(dueno, ct).ConfigureAwait(false), ct).ConfigureAwait(false);
        return Resultado.Ok(new ReferenciasDeDuenoDto(nombre, cliente?.TipoId, cliente?.Tipo, deSuTipo,
            suyas.OrderBy(r => r.Articulo, StringComparer.OrdinalIgnoreCase).ThenBy(r => r.ProductoId).ThenByDescending(r => r.Desde ?? DateOnly.MinValue).ToList()));
    }

    /// <summary>Cómo llaman los clientes a un artículo.</summary>
    public async Task<Resultado<IReadOnlyList<ReferenciaClienteDto>>> DeArticuloAsync(Guid productoId, CancellationToken ct = default)
    {
        if (await _productos.ObtenerPorIdAsync(productoId, ct).ConfigureAwait(false) is null)
        {
            return Resultado.Fallo<IReadOnlyList<ReferenciaClienteDto>>(ArticuloNoExiste());
        }

        var suyas = await ConDatosAsync(await _referencias.DeArticuloAsync(productoId, ct).ConfigureAwait(false), ct).ConfigureAwait(false);
        return Resultado.Ok<IReadOnlyList<ReferenciaClienteDto>>(suyas.Where(r => r.Dueno.Length > 0)
            .OrderBy(r => r.ClienteId is null).ThenBy(r => r.Dueno, StringComparer.OrdinalIgnoreCase).ThenBy(r => r.ClienteId ?? r.TipoClienteId).ThenByDescending(r => r.Desde ?? DateOnly.MinValue).ToList());
    }

    /// <summary>Añade una referencia o cambia la que ya hay (<paramref name="id"/>), que sigue siendo del mismo cliente y artículo.</summary>
    public async Task<Resultado<ReferenciaClienteDto>> GuardarAsync(Guid grupoId, Guid empresaId, Guid? id, DatosReferenciaCliente datos, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(datos);
        ReferenciaCliente referencia;
        if (id is { } existente)
        {
            if (await _referencias.ObtenerAsync(existente, ct).ConfigureAwait(false) is not { } hay)
            {
                return Resultado.Fallo<ReferenciaClienteDto>(NoExiste());
            }

            var cambio = hay.Actualizar(datos.Ficha, _reloj);
            if (cambio.EsFallo)
            {
                return Resultado.Fallo<ReferenciaClienteDto>(cambio.Error);
            }

            referencia = hay;
        }
        else
        {
            var dueno = new DuenoPrecios(datos.ClienteId, datos.TipoClienteId);
            var leido = await DuenoAsync(empresaId, dueno, ct).ConfigureAwait(false);
            if (leido.EsFallo)
            {
                return Resultado.Fallo<ReferenciaClienteDto>(leido.Error);
            }

            if (await _productos.ObtenerPorIdAsync(datos.ProductoId, ct).ConfigureAwait(false) is null)
            {
                return Resultado.Fallo<ReferenciaClienteDto>(ArticuloNoExiste());
            }

            var nueva = ReferenciaCliente.Crear(grupoId, dueno, datos.ProductoId, datos.Ficha, _reloj);
            if (nueva.EsFallo)
            {
                return Resultado.Fallo<ReferenciaClienteDto>(nueva.Error);
            }

            referencia = nueva.Valor;
        }

        var suyas = await _referencias.DeDuenoAsync(referencia.Dueno, ct).ConfigureAwait(false);
        if (suyas.Any(r => r.Id != referencia.Id && r.ProductoId == referencia.ProductoId && r.Desde == referencia.Desde))
        {
            return Resultado.Fallo<ReferenciaClienteDto>(Error.Conflicto("referencia_cliente.misma_fecha", referencia.Desde is { } dia
                ? $"Ya hay otra referencia de este artículo que empieza el {dia:dd/MM/yyyy}: cámbiala o pon otra fecha."
                : "Este artículo ya tiene referencia: cámbiala o, si tiene otra nueva, pon desde qué día."));
        }

        if (id is null)
        {
            _referencias.Agregar(referencia);
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        var todas = suyas.Where(r => r.Id != referencia.Id).Append(referencia).ToList();
        return Resultado.Ok((await ConDatosAsync(todas, ct).ConfigureAwait(false)).First(r => r.Id == referencia.Id));
    }

    public async Task<Resultado> EliminarAsync(Guid id, CancellationToken ct = default)
    {
        if (await _referencias.ObtenerAsync(id, ct).ConfigureAwait(false) is not { } referencia)
        {
            return Resultado.Fallo(NoExiste());
        }

        _referencias.Eliminar(referencia);
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok();
    }

    /// <summary>Copia las referencias de otro que valen hoy o más adelante. Los artículos que ya tengan una se quedan como están.</summary>
    public async Task<Resultado<CopiaReferenciasDto>> CopiarAsync(Guid grupoId, Guid empresaId, CopiarReferencias comando, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(comando);
        var destino = new DuenoPrecios(comando.ClienteId, comando.TipoClienteId);
        var origen = new DuenoPrecios(comando.DeClienteId, comando.DeTipoClienteId);
        foreach (var dueno in new[] { destino, origen })
        {
            if (await DuenoAsync(empresaId, dueno, ct).ConfigureAwait(false) is { EsFallo: true } no)
            {
                return Resultado.Fallo<CopiaReferenciasDto>(no.Error);
            }
        }

        if (origen == destino)
        {
            return Resultado.Fallo<CopiaReferenciasDto>(Error.Validacion("referencia_cliente.mismo_origen", "Elige otro cliente u otro tipo del que copiar las referencias."));
        }

        var tiene = (await _referencias.DeDuenoAsync(destino, ct).ConfigureAwait(false)).Select(r => r.ProductoId).ToHashSet();
        var yaTenia = new HashSet<Guid>();
        var copiadas = 0;
        foreach (var r in (await _referencias.DeDuenoAsync(origen, ct).ConfigureAwait(false)).Where(r => r.Hasta is null || r.Hasta >= _reloj.Hoy))
        {
            if (tiene.Contains(r.ProductoId))
            {
                yaTenia.Add(r.ProductoId);
                continue;
            }

            _referencias.Agregar(ReferenciaCliente.Crear(grupoId, destino, r.ProductoId, new FichaReferenciaCliente(r.Codigo, r.Nombre, r.CodigoBarras, r.Desde, r.Hasta, r.Notas), _reloj).Valor);
            copiadas++;
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(new CopiaReferenciasDto(copiadas, yaTenia.Count));
    }

    /// <summary>
    /// Pone las referencias de un fichero. Sin <paramref name="desde"/>, corrige la que usa hoy cada artículo; con ese día, la deja hasta
    /// entonces y añade la nueva. Lo que el fichero no trae (el nombre o el código de barras del cliente) se queda como está.
    /// </summary>
    public async Task<Resultado<ReferenciasImportadasDto>> ImportarAsync(Guid grupoId, Guid empresaId, DuenoPrecios dueno, IReadOnlyList<FilaReferencia> filas, DateOnly? desde, bool previsualizar,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(filas);
        var leido = await DuenoAsync(empresaId, dueno, ct).ConfigureAwait(false);
        if (leido.EsFallo)
        {
            return Resultado.Fallo<ReferenciasImportadasDto>(leido.Error);
        }

        if (filas.Count == 0)
        {
            return Resultado.Fallo<ReferenciasImportadasDto>(Error.Validacion("referencia_cliente.sin_filas", "El fichero no tiene ninguna fila con referencias."));
        }

        var suyas = (await _referencias.DeDuenoAsync(dueno, ct).ConfigureAwait(false)).ToLookup(r => r.ProductoId);
        var comoTarifa = filas.Select(f => new FilaTarifa(f.Numero, Codigo: f.Articulo, CodigoBarras: f.CodigoBarrasArticulo)).ToList();
        var buscador = await BuscadorArticulos.AbrirAsync(_productos, comoTarifa, [], [], ct).ConfigureAwait(false);
        var puestos = new Dictionary<Guid, int>();
        var resultado = new List<FilaReferenciaDto>(filas.Count);
        foreach (var (f, fila) in filas.Zip(comoTarifa))
        {
            var (articulo, _, motivo) = buscador.Buscar(fila);
            FilaReferenciaDto Fila(EstadoFilaReferencia estado, string? porque = null, string? antes = null) =>
                new(f.Numero, BuscadorArticulos.CodigoDe(fila), articulo?.Id, articulo?.Nombre, f.Codigo, f.Nombre, f.CodigoBarras, estado, antes, porque);
            if (articulo is null)
            {
                resultado.Add(Fila(motivo is null ? EstadoFilaReferencia.SinArticulo : EstadoFilaReferencia.Error, motivo));
                continue;
            }

            if (puestos.TryGetValue(articulo.Id, out var otra))
            {
                resultado.Add(Fila(EstadoFilaReferencia.Error, $"El artículo ya viene en la fila {otra}."));
                continue;
            }

            var hoy = ReferenciaCliente.DelDia(suyas[articulo.Id], desde ?? _reloj.Hoy);
            var cambia = desde is null ? hoy : suyas[articulo.Id].FirstOrDefault(r => r.Desde == desde);
            var ficha = new FichaReferenciaCliente(f.Codigo, f.Nombre ?? hoy?.Nombre, f.CodigoBarras ?? hoy?.CodigoBarras, cambia is null ? desde : cambia.Desde, cambia?.Hasta, cambia?.Notas);
            if (hoy is not null && hoy.EsIgual(ficha with { Desde = hoy.Desde, Hasta = hoy.Hasta, Notas = hoy.Notas }))
            {
                puestos[articulo.Id] = f.Numero;
                resultado.Add(Fila(EstadoFilaReferencia.Igual));
                continue;
            }

            // Se comprueba en una nueva aunque solo se cambie la que hay: así la previsualización no toca nada.
            var nueva = ReferenciaCliente.Crear(grupoId, dueno, articulo.Id, ficha, _reloj);
            if (nueva.EsFallo)
            {
                resultado.Add(Fila(EstadoFilaReferencia.Error, nueva.Error.Mensaje));
                continue;
            }

            puestos[articulo.Id] = f.Numero;
            if (!previsualizar)
            {
                if (cambia is null)
                {
                    _referencias.Agregar(nueva.Valor);
                }
                else
                {
                    cambia.Actualizar(ficha, _reloj);
                }
            }

            resultado.Add(Fila(hoy is null ? EstadoFilaReferencia.Nueva : EstadoFilaReferencia.Cambia, antes: hoy?.Codigo));
        }

        if (!previsualizar)
        {
            await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        }

        return Resultado.Ok(new ReferenciasImportadasDto(resultado, !previsualizar));
    }

    // Con el nombre de quien la usa, su artículo, si es la de hoy y si el mismo código es también de otro artículo. Las de un artículo
    // vienen de varios clientes: ahí no se ven las demás de cada uno y no se dice nada de las repetidas.
    private async Task<List<ReferenciaClienteDto>> ConDatosAsync(IReadOnlyList<ReferenciaCliente> referencias, CancellationToken ct)
    {
        var hoy = _reloj.Hoy;
        var vigentes = referencias.GroupBy(r => (r.Dueno, r.ProductoId)).Select(g => ReferenciaCliente.DelDia(g, hoy)).OfType<ReferenciaCliente>().ToList();
        var deHoy = vigentes.Select(r => r.Id).ToHashSet();
        var porClave = vigentes.ToLookup(r => (r.Dueno, r.Clave));
        var articulos = (await _productos.PorVariosIdsAsync(referencias.Select(r => r.ProductoId).Distinct().ToList(), ct).ConfigureAwait(false)).ToDictionary(p => p.Id);
        var clientes = await _clientes.ClientesAsync(referencias.Select(r => r.ClienteId).OfType<Guid>().Distinct().ToList(), ct).ConfigureAwait(false);
        var tipos = await _clientes.TiposAsync(referencias.Select(r => r.TipoClienteId).OfType<Guid>().Distinct().ToList(), ct).ConfigureAwait(false);
        return referencias.Where(r => articulos.ContainsKey(r.ProductoId)).Select(r =>
        {
            var (codigo, nombre) = r.ClienteId is { } c ? clientes.GetValueOrDefault(c) : (null, tipos.GetValueOrDefault(r.TipoClienteId!.Value)!);
            var articulo = articulos[r.ProductoId];
            var otra = deHoy.Contains(r.Id) ? porClave[(r.Dueno, r.Clave)].FirstOrDefault(x => x.ProductoId != r.ProductoId) : null;
            return new ReferenciaClienteDto(r.Id, r.ClienteId, r.TipoClienteId, nombre ?? "", codigo, r.ProductoId, articulo.Referencia, articulo.Nombre, articulo.Activo, r.Codigo, r.Nombre, r.CodigoBarras,
                r.Desde, r.Hasta, r.Notas, deHoy.Contains(r.Id), otra is null ? null : articulos.GetValueOrDefault(otra.ProductoId)?.Nombre);
        }).ToList();
    }

    private async Task<Resultado<(string Nombre, ClienteDeVenta? Cliente)>> DuenoAsync(Guid empresaId, DuenoPrecios dueno, CancellationToken ct)
    {
        if (!dueno.EsValido)
        {
            return Resultado.Fallo<(string, ClienteDeVenta?)>(Error.Validacion("referencia_cliente.sin_dueno", "La referencia es de un cliente o de un tipo de cliente."));
        }

        if (dueno.ClienteId is { } clienteId)
        {
            return await _clientes.ObtenerAsync(empresaId, clienteId, ct).ConfigureAwait(false) is { } cliente
                ? Resultado.Ok<(string, ClienteDeVenta?)>((cliente.Nombre, cliente))
                : Resultado.Fallo<(string, ClienteDeVenta?)>(Error.NoEncontrado("cliente.no_encontrado", "El cliente no existe."));
        }

        var tipo = dueno.TipoClienteId!.Value;
        return (await _clientes.TiposAsync([tipo], ct).ConfigureAwait(false)).TryGetValue(tipo, out var nombre)
            ? Resultado.Ok<(string, ClienteDeVenta?)>((nombre, null))
            : Resultado.Fallo<(string, ClienteDeVenta?)>(Error.NoEncontrado("tipo_tercero.no_encontrado", "El tipo de cliente no existe."));
    }

    private static Error NoExiste() => Error.NoEncontrado("referencia_cliente.no_encontrada", "La referencia no existe.");

    private static Error ArticuloNoExiste() => Error.NoEncontrado("producto.no_encontrado", "El producto no existe.");
}

/// <summary>Cómo llama cada cliente a los artículos que se le venden: la referencia suya o, si no tiene, la de su tipo.</summary>
public sealed class ReferenciasParaVender
{
    private readonly IRepositorioReferenciasCliente _referencias;
    private readonly IClientesDeVenta _clientes;
    private readonly IReloj _reloj;

    public ReferenciasParaVender(IRepositorioReferenciasCliente referencias, IClientesDeVenta clientes, IReloj reloj)
    {
        _referencias = referencias;
        _clientes = clientes;
        _reloj = reloj;
    }

    /// <summary>Las que usa el cliente ese día (sin él, hoy) para esos artículos. Los que no tienen no salen.</summary>
    public async Task<IReadOnlyDictionary<Guid, ReferenciaVendida>> DelDiaAsync(Guid empresaId, Guid? clienteId, DateOnly? dia, IReadOnlyCollection<Guid> productos, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(productos);
        if (clienteId is not { } id || productos.Count == 0 || await _clientes.ObtenerAsync(empresaId, id, ct).ConfigureAwait(false) is not { } cliente)
        {
            return new Dictionary<Guid, ReferenciaVendida>();
        }

        return (await ElegidasAsync(cliente, dia ?? _reloj.Hoy, productos, ct).ConfigureAwait(false)).ToDictionary(r => r.ProductoId, r => new ReferenciaVendida(r.Codigo, r.Nombre));
    }

    /// <summary>Los artículos a los que el cliente llama hoy con ese código, o con ese código de barras.</summary>
    public async Task<IReadOnlyList<Guid>> PorCodigoAsync(Guid empresaId, Guid clienteId, string codigo, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(codigo);
        if (await _clientes.ObtenerAsync(empresaId, clienteId, ct).ConfigureAwait(false) is not { } cliente)
        {
            return [];
        }

        var (clave, barras) = (codigo.Trim().ToUpperInvariant(), CodigosBarras.Claves(codigo));
        // Vale la que usa hoy cada artículo: la de su tipo no cuenta si el cliente le da otra, ni una que ya ha cambiado.
        var candidatos = await _referencias.ArticulosPorCodigoAsync(clienteId, cliente.TipoId, clave, barras, ct).ConfigureAwait(false);
        return (await ElegidasAsync(cliente, _reloj.Hoy, candidatos, ct).ConfigureAwait(false))
            .Where(r => r.Clave == clave || (r.ClaveBarras is { } b && barras.Contains(b))).Select(r => r.ProductoId).ToList();
    }

    /// <summary>Los artículos a los que el cliente llama hoy con ese texto en el código, el nombre o el código de barras.</summary>
    public async Task<IReadOnlyList<Guid>> ConTextoAsync(Guid empresaId, Guid clienteId, string texto, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(texto);
        if (await _clientes.ObtenerAsync(empresaId, clienteId, ct).ConfigureAwait(false) is not { } cliente)
        {
            return [];
        }

        var buscado = texto.Trim();
        var candidatos = await _referencias.ArticulosConTextoAsync(clienteId, cliente.TipoId, buscado, ct).ConfigureAwait(false);
        return (await ElegidasAsync(cliente, _reloj.Hoy, candidatos, ct).ConfigureAwait(false))
            .Where(r => new[] { r.Codigo, r.Nombre, r.CodigoBarras }.Any(x => x?.Contains(buscado, StringComparison.OrdinalIgnoreCase) == true)).Select(r => r.ProductoId).ToList();
    }

    private async Task<List<ReferenciaCliente>> ElegidasAsync(ClienteDeVenta cliente, DateOnly dia, IReadOnlyCollection<Guid> productos, CancellationToken ct) =>
        (await _referencias.ParaVenderAsync(cliente.Id, cliente.TipoId, productos, ct).ConfigureAwait(false)).GroupBy(r => r.ProductoId)
            .Select(g => ReferenciaCliente.DelDia(g.Where(r => r.ClienteId is not null), dia) ?? ReferenciaCliente.DelDia(g.Where(r => r.ClienteId is null), dia))
            .OfType<ReferenciaCliente>().ToList();
}
