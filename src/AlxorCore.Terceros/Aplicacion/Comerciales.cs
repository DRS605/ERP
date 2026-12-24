using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Terceros.Dominio;

namespace AlxorCore.Terceros.Aplicacion;

/// <summary>Comisión particular de un comercial, con los nombres del cliente y la familia.</summary>
public sealed record ComisionComercialDto(Guid Id, Guid? ClienteId, string? Cliente, Guid? FamiliaId, string? Familia, decimal Porcentaje);

/// <summary>Vista de un comercial (vendedor o agente).</summary>
public sealed record ComercialDto(
    Guid Id,
    string? Codigo,
    string Nombre,
    string? NifFiscal,
    Guid? SujetoId,
    TipoComercial Tipo,
    string? Email,
    string? Calle,
    string? CodigoPostal,
    string? Poblacion,
    string? Provincia,
    string Pais,
    decimal ComisionPorcentaje,
    Guid? ResponsableId,
    string? Responsable,
    Guid? ProveedorId,
    string? Proveedor,
    string? Observaciones,
    bool Activo,
    DateTimeOffset? FechaBaja,
    DateTimeOffset CreadoEn,
    DateTimeOffset ActualizadoEn,
    int NumClientes,
    IReadOnlyList<ComisionComercialDto> Comisiones,
    DevengoComision Devengo = DevengoComision.AlFacturar)
{
    public static ComercialDto Desde(Comercial c, string? responsable = null, string? proveedor = null, int numClientes = 0,
        IReadOnlyList<ComisionComercialDto>? comisiones = null) =>
        new(c.Id, c.Codigo, c.Nombre, c.NifFiscal, c.SujetoId, c.Tipo, c.Email,
            Vacio(c.Direccion.Calle), Vacio(c.Direccion.CodigoPostal), Vacio(c.Direccion.Poblacion), Vacio(c.Direccion.Provincia), c.Direccion.Pais,
            c.ComisionPorcentaje, c.ResponsableId, responsable, c.ProveedorId, proveedor, c.Observaciones, c.Activo, c.FechaBaja, c.CreadoEn, c.ActualizadoEn,
            numClientes,
            comisiones ?? c.Comisiones.Select(x => new ComisionComercialDto(x.Id, x.ClienteId, null, x.FamiliaId, null, x.Porcentaje)).ToList(),
            c.Devengo);

    private static string? Vacio(string valor) => valor.Length == 0 ? null : valor;
}

/// <summary>Comisión particular tal como llega de la ficha.</summary>
public sealed record DatosComision(Guid? ClienteId, Guid? FamiliaId, decimal Porcentaje);

/// <summary>Datos para crear o editar un comercial (en la edición se fusionan sobre la ficha guardada).</summary>
public sealed record DatosComercial(
    string Nombre,
    string? Email = null,
    decimal ComisionPorcentaje = 0m,
    string? Codigo = null,
    string? NifFiscal = null,
    TipoComercial Tipo = TipoComercial.Vendedor,
    string? Calle = null,
    string? CodigoPostal = null,
    string? Poblacion = null,
    string? Provincia = null,
    string? Pais = null,
    Guid? ResponsableId = null,
    Guid? ProveedorId = null,
    string? Observaciones = null,
    IReadOnlyList<DatosComision>? Comisiones = null,
    bool? Activo = null,
    DevengoComision Devengo = DevengoComision.AlFacturar);

/// <summary>Cliente atendido por un comercial.</summary>
public sealed record ClienteDeComercialDto(Guid Id, string? Codigo, string Nombre, string? NombreComercial, string? Poblacion, bool Activo);

/// <summary>Repositorio de comerciales (maestro de vendedores y agentes del grupo).</summary>
public interface IRepositorioComerciales
{
    Task<IReadOnlyList<Comercial>> ListarAsync(Guid grupoId, bool soloActivos, CancellationToken ct = default);

    Task<Comercial?> ObtenerPorIdAsync(Guid id, CancellationToken ct = default);

    Task<bool> ExisteCodigoAsync(Guid grupoId, string codigo, Guid? exceptoId, CancellationToken ct = default);

    Task<string> SiguienteCodigoAsync(Guid grupoId, CancellationToken ct = default);

    /// <summary>El código que se daría ahora, para enseñarlo en una ficha nueva: no espera turno ni lo guarda para nadie.</summary>
    Task<string> CodigoPropuestoAsync(Guid grupoId, CancellationToken ct = default);

    /// <summary>Cuántos clientes atiende cada comercial (los de baja incluidos).</summary>
    Task<IReadOnlyDictionary<Guid, int>> ClientesPorComercialAsync(Guid grupoId, CancellationToken ct = default);

    /// <summary>Clientes que tienen asignado al comercial.</summary>
    Task<IReadOnlyList<ClienteDeComercialDto>> ClientesDeAsync(Guid comercialId, CancellationToken ct = default);

    /// <summary>Pasa a otro comercial (o a ninguno) los clientes indicados del comercial, o todos si no se indican. Devuelve cuántos.</summary>
    Task<int> TraspasarClientesAsync(Guid comercialId, Guid? destinoId, IReadOnlyCollection<Guid>? clienteIds, CancellationToken ct = default);

    /// <summary>Comerciales con alguna comisión particular para el cliente (cargados para modificarse).</summary>
    Task<IReadOnlyList<Comercial>> ConComisionesDeClienteAsync(Guid clienteId, CancellationToken ct = default);

    void Agregar(Comercial comercial);

    void Eliminar(Comercial comercial);
}

/// <summary>Familias de artículos (viven en Catálogo): las comisiones particulares por familia las nombran.</summary>
public interface IFamiliasArticulo
{
    /// <summary>Nombre de cada familia que existe entre las pedidas (las que no existen no aparecen).</summary>
    Task<IReadOnlyDictionary<Guid, string>> NombresAsync(IReadOnlyCollection<Guid> familiaIds, CancellationToken ct = default);
}

/// <summary>Caso de uso: listar los comerciales.</summary>
public sealed class ListarComerciales
{
    private readonly IRepositorioComerciales _repositorio;

    public ListarComerciales(IRepositorioComerciales repositorio) => _repositorio = repositorio;

    public async Task<IReadOnlyList<ComercialDto>> EjecutarAsync(Guid grupoId, bool soloActivos, CancellationToken ct = default)
    {
        var todos = await _repositorio.ListarAsync(grupoId, false, ct).ConfigureAwait(false);
        var nombres = todos.ToDictionary(c => c.Id, c => c.Nombre);
        var clientes = await _repositorio.ClientesPorComercialAsync(grupoId, ct).ConfigureAwait(false);
        return todos
            .Where(c => !soloActivos || c.Activo)
            .OrderBy(c => c.Nombre, StringComparer.OrdinalIgnoreCase)
            .Select(c => ComercialDto.Desde(c,
                c.ResponsableId is { } r && nombres.TryGetValue(r, out var resp) ? resp : null,
                null,
                clientes.TryGetValue(c.Id, out var n) ? n : 0))
            .ToList();
    }
}

/// <summary>Caso de uso: leer la ficha de un comercial con los nombres de su responsable, su acreedor y sus comisiones.</summary>
public sealed class ObtenerComercial
{
    private readonly IRepositorioComerciales _repositorio;
    private readonly IRepositorioClientes _clientes;
    private readonly IRepositorioProveedores _proveedores;
    private readonly IFamiliasArticulo? _familias;

    public ObtenerComercial(IRepositorioComerciales repositorio, IRepositorioClientes clientes, IRepositorioProveedores proveedores, IFamiliasArticulo? familias = null)
    {
        _repositorio = repositorio;
        _clientes = clientes;
        _proveedores = proveedores;
        _familias = familias;
    }

    public async Task<Resultado<ComercialDto>> EjecutarAsync(Guid id, CancellationToken ct = default)
    {
        var comercial = await _repositorio.ObtenerPorIdAsync(id, ct).ConfigureAwait(false);
        return comercial is null
            ? Resultado.Fallo<ComercialDto>(Error.NoEncontrado("comercial.no_encontrado", "No existe ese comercial."))
            : Resultado.Ok(await VistaAsync(comercial, ct).ConfigureAwait(false));
    }

    internal async Task<ComercialDto> VistaAsync(Comercial comercial, CancellationToken ct)
    {
        var responsable = comercial.ResponsableId is { } r ? (await _repositorio.ObtenerPorIdAsync(r, ct).ConfigureAwait(false))?.Nombre : null;
        var proveedor = comercial.ProveedorId is { } p ? await _proveedores.ObtenerPorIdAsync(p, ct).ConfigureAwait(false) : null;
        var numClientes = (await _repositorio.ClientesDeAsync(comercial.Id, ct).ConfigureAwait(false)).Count;

        var familiaIds = comercial.Comisiones.Where(c => c.FamiliaId is not null).Select(c => c.FamiliaId!.Value).Distinct().ToList();
        var familias = await NombresFamiliasAsync(familiaIds, ct).ConfigureAwait(false);
        var clientes = new Dictionary<Guid, string>();
        foreach (var cid in comercial.Comisiones.Where(c => c.ClienteId is not null).Select(c => c.ClienteId!.Value).Distinct())
        {
            if (await _clientes.ObtenerPorIdAsync(cid, ct).ConfigureAwait(false) is { } cli)
            {
                clientes[cid] = cli.NombreComercial ?? cli.Nombre;
            }
        }

        var comisiones = comercial.Comisiones
            .Select(c => new ComisionComercialDto(c.Id, c.ClienteId, c.ClienteId is { } ci && clientes.TryGetValue(ci, out var nc) ? nc : null,
                c.FamiliaId, c.FamiliaId is { } fi && familias.TryGetValue(fi, out var nf) ? nf : null, c.Porcentaje))
            .OrderBy(c => c.Cliente ?? "\uffff", StringComparer.OrdinalIgnoreCase)
            .ThenBy(c => c.Familia ?? string.Empty, StringComparer.OrdinalIgnoreCase)
            .ToList();
        return ComercialDto.Desde(comercial, responsable, proveedor is null ? null : proveedor.NombreComercial ?? proveedor.Nombre, numClientes, comisiones);
    }

    private async Task<IReadOnlyDictionary<Guid, string>> NombresFamiliasAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct) =>
        _familias is null || ids.Count == 0 ? new Dictionary<Guid, string>() : await _familias.NombresAsync(ids, ct).ConfigureAwait(false);
}

/// <summary>Casos de uso de la ficha: alta y modificación (código, identidad, responsable, acreedor y comisiones).</summary>
public sealed class FichaComerciales
{
    private readonly IRepositorioComerciales _repositorio;
    private readonly IRepositorioClientes _clientes;
    private readonly IRepositorioProveedores _proveedores;
    private readonly IdentidadTerceros _identidad;
    private readonly IUnidadDeTrabajoTerceros _unidad;
    private readonly IReloj _reloj;
    private readonly ObtenerComercial _vista;
    private readonly IFamiliasArticulo? _familias;

    public FichaComerciales(IRepositorioComerciales repositorio, IRepositorioClientes clientes, IRepositorioProveedores proveedores, IdentidadTerceros identidad,
        IUnidadDeTrabajoTerceros unidad, IReloj reloj, ObtenerComercial vista, IFamiliasArticulo? familias = null)
    {
        _repositorio = repositorio;
        _clientes = clientes;
        _proveedores = proveedores;
        _identidad = identidad;
        _unidad = unidad;
        _reloj = reloj;
        _vista = vista;
        _familias = familias;
    }

    public async Task<Resultado<ComercialDto>> CrearAsync(Guid grupoId, DatosComercial datos, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(datos);
        var direccion = Domicilio(datos, null);
        if (direccion.EsFallo)
        {
            return Resultado.Fallo<ComercialDto>(direccion.Error);
        }

        var comercial = Comercial.Crear(grupoId, Ficha(datos, direccion.Valor), _reloj);
        if (comercial.EsFallo)
        {
            return Resultado.Fallo<ComercialDto>(comercial.Error);
        }

        var c = comercial.Valor;
        var codigo = Cliente.NormalizarCodigo(datos.Codigo) ?? await _repositorio.SiguienteCodigoAsync(grupoId, ct).ConfigureAwait(false);
        var r = await CompletarAsync(c, grupoId, codigo, datos, esAlta: true, null, ct).ConfigureAwait(false);
        if (r.EsFallo)
        {
            return Resultado.Fallo<ComercialDto>(r.Error);
        }

        _repositorio.Agregar(c);
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(await _vista.VistaAsync(c, ct).ConfigureAwait(false));
    }

    public async Task<Resultado<ComercialDto>> ActualizarAsync(Guid grupoId, Guid id, DatosComercial datos, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(datos);
        var c = await _repositorio.ObtenerPorIdAsync(id, ct).ConfigureAwait(false);
        if (c is null)
        {
            return Resultado.Fallo<ComercialDto>(Error.NoEncontrado("comercial.no_encontrado", "No existe ese comercial."));
        }

        var direccion = Domicilio(datos, c.Direccion);
        if (direccion.EsFallo)
        {
            return Resultado.Fallo<ComercialDto>(direccion.Error);
        }

        var nifAnterior = c.NifFiscal;
        var sinSujeto = c.SujetoId is null;
        var cambio = c.Actualizar(Ficha(datos, direccion.Valor), _reloj);
        if (cambio.EsFallo)
        {
            return Resultado.Fallo<ComercialDto>(cambio.Error);
        }

        // Un comercial antiguo sin código recibe el siguiente; uno con código lo conserva si no se cambia.
        var codigo = Cliente.NormalizarCodigo(datos.Codigo) ?? c.Codigo ?? await _repositorio.SiguienteCodigoAsync(grupoId, ct).ConfigureAwait(false);
        var r = await CompletarAsync(c, grupoId, codigo, datos, esAlta: sinSujeto, nifAnterior, ct).ConfigureAwait(false);
        if (r.EsFallo)
        {
            return Resultado.Fallo<ComercialDto>(r.Error);
        }

        if (datos.Activo is { } activo && activo != c.Activo)
        {
            if (activo)
            {
                c.Reactivar(_reloj);
            }
            else
            {
                c.Desactivar(_reloj);
            }
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(await _vista.VistaAsync(c, ct).ConfigureAwait(false));
    }

    private static DatosFichaComercial Ficha(DatosComercial d, Direccion direccion) =>
        new(d.Nombre, d.NifFiscal, d.Tipo, d.Email, direccion, d.ComisionPorcentaje, d.ResponsableId, d.ProveedorId, d.Observaciones, d.Devengo);

    // El código postal se valida al darlo de alta o al cambiarlo (los datos antiguos sin tocar no se rechazan).
    private static Resultado<Direccion> Domicilio(DatosComercial d, Direccion? anterior)
    {
        var direccion = Direccion.Crear(d.Calle, d.CodigoPostal, d.Poblacion, d.Provincia, d.Pais);
        return direccion.Completar(direccion.CambiaCodigoPostal(anterior));
    }

    private async Task<Resultado> CompletarAsync(Comercial c, Guid grupoId, string codigo, DatosComercial datos, bool esAlta, string? nifAnterior, CancellationToken ct)
    {
        if (codigo.Length > Comercial.LongitudMaximaCodigo)
        {
            return Resultado.Fallo(Error.Validacion("comercial.codigo_largo", $"El código del comercial no puede pasar de {Comercial.LongitudMaximaCodigo} cifras."));
        }

        if (await _repositorio.ExisteCodigoAsync(grupoId, codigo, c.Id, ct).ConfigureAwait(false))
        {
            return Resultado.Fallo(Error.Conflicto("comercial.codigo_repetido", $"Ya hay un comercial con el código «{codigo}»."));
        }

        c.EstablecerCodigo(codigo);

        if (c.ResponsableId is { } resp)
        {
            var r = await RevisarResponsableAsync(c, resp, ct).ConfigureAwait(false);
            if (r.EsFallo)
            {
                return r;
            }
        }

        if (c.ProveedorId is { } prov)
        {
            var acreedor = await _proveedores.ObtenerPorIdAsync(prov, ct).ConfigureAwait(false);
            if (acreedor is null)
            {
                return Resultado.Fallo(Error.Validacion("comercial.acreedor_no_existe", "La ficha de acreedor indicada no existe."));
            }

            if (!acreedor.EsAcreedor)
            {
                return Resultado.Fallo(Error.Validacion("comercial.no_es_acreedor",
                    $"«{acreedor.NombreComercial ?? acreedor.Nombre}» es un proveedor, no un acreedor: las comisiones las factura un acreedor (tipo comisionista)."));
            }
        }

        var comisiones = await RevisarComisionesAsync(datos.Comisiones, ct).ConfigureAwait(false);
        if (comisiones.EsFallo)
        {
            return comisiones;
        }

        var fijadas = c.EstablecerComisiones(datos.Comisiones?.Select(x => new DatosComisionComercial(x.ClienteId, x.FamiliaId, x.Porcentaje)).ToList(), _reloj);
        if (fijadas.EsFallo)
        {
            return fijadas;
        }

        return await _identidad.AsignarAsync(c, esAlta, nifAnterior, null, c.Direccion.Pais, ct).ConfigureAwait(false);
    }

    private async Task<Resultado> RevisarResponsableAsync(Comercial c, Guid responsableId, CancellationToken ct)
    {
        var actual = await _repositorio.ObtenerPorIdAsync(responsableId, ct).ConfigureAwait(false);
        if (actual is null)
        {
            return Resultado.Fallo(Error.Validacion("comercial.responsable_no_existe", "El responsable indicado no es un comercial."));
        }

        // Sube por la cadena de responsables: si se vuelve al comercial, habría un ciclo.
        var vistos = new HashSet<Guid> { c.Id };
        var origen = actual.Nombre;
        while (actual is not null)
        {
            if (!vistos.Add(actual.Id))
            {
                return Resultado.Fallo(Error.Validacion("comercial.responsable_ciclo",
                    $"«{origen}» ya depende de este comercial: no puede ser también su responsable."));
            }

            actual = actual.ResponsableId is { } siguiente ? await _repositorio.ObtenerPorIdAsync(siguiente, ct).ConfigureAwait(false) : null;
        }

        return Resultado.Ok();
    }

    private async Task<Resultado> RevisarComisionesAsync(IReadOnlyList<DatosComision>? comisiones, CancellationToken ct)
    {
        if (comisiones is not { Count: > 0 })
        {
            return Resultado.Ok();
        }

        foreach (var cid in comisiones.Where(x => x.ClienteId is { } g && g != Guid.Empty).Select(x => x.ClienteId!.Value).Distinct())
        {
            if (await _clientes.ObtenerPorIdAsync(cid, ct).ConfigureAwait(false) is null)
            {
                return Resultado.Fallo(Error.Validacion("comercial.comision_cliente", "Una comisión particular corresponde a un cliente que no existe."));
            }
        }

        var familias = comisiones.Where(x => x.FamiliaId is { } g && g != Guid.Empty).Select(x => x.FamiliaId!.Value).Distinct().ToList();
        if (familias.Count > 0 && _familias is not null)
        {
            var existentes = await _familias.NombresAsync(familias, ct).ConfigureAwait(false);
            if (familias.Any(f => !existentes.ContainsKey(f)))
            {
                return Resultado.Fallo(Error.Validacion("comercial.comision_familia", "Una comisión particular corresponde a una familia de artículos que no existe."));
            }
        }

        return Resultado.Ok();
    }
}

/// <summary>Caso de uso: dar de baja, reactivar o eliminar un comercial (solo se elimina si no se ha usado).</summary>
public sealed class BajasComerciales
{
    private readonly IRepositorioComerciales _repositorio;
    private readonly IComprobadorUso _uso;
    private readonly IUnidadDeTrabajoTerceros _unidad;
    private readonly IReloj _reloj;

    public BajasComerciales(IRepositorioComerciales repositorio, IComprobadorUso uso, IUnidadDeTrabajoTerceros unidad, IReloj reloj)
    {
        _repositorio = repositorio;
        _uso = uso;
        _unidad = unidad;
        _reloj = reloj;
    }

    public async Task<Resultado<BajaDto>> CambiarEstadoAsync(Guid id, bool activo, CancellationToken ct = default)
    {
        var comercial = await _repositorio.ObtenerPorIdAsync(id, ct).ConfigureAwait(false);
        if (comercial is null)
        {
            return Resultado.Fallo<BajaDto>(Error.NoEncontrado("comercial.no_encontrado", "No existe ese comercial."));
        }

        if (activo)
        {
            comercial.Reactivar(_reloj);
        }
        else
        {
            comercial.Desactivar(_reloj);
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(new BajaDto(id, false, comercial.Activo));
    }

    public async Task<Resultado<BajaDto>> EliminarAsync(Guid id, CancellationToken ct = default)
    {
        var comercial = await _repositorio.ObtenerPorIdAsync(id, ct).ConfigureAwait(false);
        if (comercial is null)
        {
            return Resultado.Fallo<BajaDto>(Error.NoEncontrado("comercial.no_encontrado", "No existe ese comercial."));
        }

        var uso = await _uso.BuscarUsoAsync(TiposRegistro.Comercial, id, ct).ConfigureAwait(false);
        if (uso is not null)
        {
            return Resultado.Fallo<BajaDto>(Bajas.EnUso("comercial", "el comercial", uso));
        }

        _repositorio.Eliminar(comercial);
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(new BajaDto(id, true, false));
    }
}

/// <summary>Resultado de pasar los clientes de un comercial a otro.</summary>
public sealed record TraspasoClientesDto(int Clientes, Guid? DestinoId, string? Destino);

/// <summary>Caso de uso: clientes de un comercial y traspaso a otro (cambio de zona, baja del comercial).</summary>
public sealed class ClientesComercial
{
    private readonly IRepositorioComerciales _repositorio;
    private readonly IUnidadDeTrabajoTerceros _unidad;

    public ClientesComercial(IRepositorioComerciales repositorio, IUnidadDeTrabajoTerceros unidad)
    {
        _repositorio = repositorio;
        _unidad = unidad;
    }

    public async Task<Resultado<IReadOnlyList<ClienteDeComercialDto>>> ListarAsync(Guid id, CancellationToken ct = default) =>
        await _repositorio.ObtenerPorIdAsync(id, ct).ConfigureAwait(false) is null
            ? Resultado.Fallo<IReadOnlyList<ClienteDeComercialDto>>(Error.NoEncontrado("comercial.no_encontrado", "No existe ese comercial."))
            : Resultado.Ok(await _repositorio.ClientesDeAsync(id, ct).ConfigureAwait(false));

    /// <summary>
    /// Pasa sus clientes (todos o los indicados) a otro comercial activo, o los deja sin comercial. Las facturas ya
    /// emitidas conservan el comercial con el que se emitieron.
    /// </summary>
    public async Task<Resultado<TraspasoClientesDto>> TraspasarAsync(Guid id, Guid? destinoId, IReadOnlyCollection<Guid>? clienteIds, CancellationToken ct = default)
    {
        if (await _repositorio.ObtenerPorIdAsync(id, ct).ConfigureAwait(false) is null)
        {
            return Resultado.Fallo<TraspasoClientesDto>(Error.NoEncontrado("comercial.no_encontrado", "No existe ese comercial."));
        }

        Comercial? destino = null;
        if (destinoId is { } d && d != Guid.Empty)
        {
            if (d == id)
            {
                return Resultado.Fallo<TraspasoClientesDto>(Error.Validacion("comercial.traspaso_mismo", "Selecciona el comercial de destino."));
            }

            destino = await _repositorio.ObtenerPorIdAsync(d, ct).ConfigureAwait(false);
            if (destino is null)
            {
                return Resultado.Fallo<TraspasoClientesDto>(Error.Validacion("comercial.traspaso_destino", "El comercial de destino no existe."));
            }

            if (!destino.Activo)
            {
                return Resultado.Fallo<TraspasoClientesDto>(Error.Validacion("comercial.traspaso_de_baja", $"«{destino.Nombre}» está de baja: no se le pueden asignar clientes."));
            }
        }

        var n = await _repositorio.TraspasarClientesAsync(id, destino?.Id, clienteIds, ct).ConfigureAwait(false);
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(new TraspasoClientesDto(n, destino?.Id, destino?.Nombre));
    }
}

/// <summary>Caso de uso: siguiente código libre de comercial (para proponerlo en el alta).</summary>
public sealed class SiguienteCodigoComercial
{
    private readonly IRepositorioComerciales _repositorio;

    public SiguienteCodigoComercial(IRepositorioComerciales repositorio) => _repositorio = repositorio;

    public Task<string> EjecutarAsync(Guid grupoId, CancellationToken ct = default) => _repositorio.CodigoPropuestoAsync(grupoId, ct);
}
