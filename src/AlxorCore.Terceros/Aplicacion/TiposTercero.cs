using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Terceros.Dominio;

namespace AlxorCore.Terceros.Aplicacion;

/// <summary>Vista de un tipo de tercero, con cuántos clientes y proveedores lo llevan.</summary>
public sealed record CategoriaTerceroDto(
    Guid Id, string? Codigo, string Nombre, AmbitoCategoria Ambito, bool Activo, string? Observaciones,
    DateTimeOffset CreadoEn, DateTimeOffset ActualizadoEn, int Clientes = 0, int Proveedores = 0)
{
    public static CategoriaTerceroDto Desde(CategoriaTercero t, int clientes = 0, int proveedores = 0) =>
        new(t.Id, t.Codigo, t.Nombre, t.Ambito, t.Activo, t.Observaciones, t.CreadoEn, t.ActualizadoEn, clientes, proveedores);
}

/// <summary>Datos para crear o editar un tipo de tercero.</summary>
public sealed record DatosCategoriaTercero(
    string Nombre, AmbitoCategoria Ambito, string? Codigo = null, string? Observaciones = null, bool Activo = true);

/// <summary>Un cliente o proveedor que lleva el tipo.</summary>
public sealed record TerceroDeTipoDto(Guid Id, string? Codigo, string Nombre, string? NifFiscal, bool Activo, bool EsAcreedor);

/// <summary>Un sitio de otro módulo que guarda el tipo por su nombre, en una empresa del grupo.</summary>
/// <param name="Origen"><c>regla_venta</c>, <c>regla_compra</c>, <c>cargo_defecto</c>, <c>concepto_compra</c>, <c>precio_especial</c>, <c>referencia_articulo</c>…</param>
public sealed record UsoTipoFuera(string Origen, string Empresa, int Cantidad);

/// <summary>Lo mismo, con la descripción para el usuario.</summary>
public sealed record UsoTipoFueraDto(string Origen, string Descripcion, string Empresa, int Cantidad);

/// <summary>Todo lo que lleva un tipo: clientes y proveedores del grupo y, en cada empresa, reglas y cargos por defecto.</summary>
public sealed record UsoTipoTerceroDto(
    IReadOnlyList<TerceroDeTipoDto> Clientes, IReadOnlyList<TerceroDeTipoDto> Proveedores, IReadOnlyList<UsoTipoFueraDto> Otros)
{
    /// <summary>¿Lo lleva algo del lado de los clientes (clientes, reglas de ventas o cargos por defecto)?</summary>
    public bool UsadoEnClientes => Clientes.Count > 0 || Otros.Any(o => UsoTiposTercero.EsDeClientes(o.Origen));

    /// <summary>¿Lo lleva algo del lado de los proveedores (proveedores o reglas de compras)?</summary>
    public bool UsadoEnProveedores => Proveedores.Count > 0 || Otros.Any(o => !UsoTiposTercero.EsDeClientes(o.Origen));

    public bool EnUso => UsadoEnClientes || UsadoEnProveedores;
}

/// <summary>Resultado de pasar los clientes y proveedores de un tipo a otro (o a ninguno).</summary>
public sealed record TraspasoTipoTerceroDto(int Clientes, int Proveedores, Guid? DestinoId, string? Destino);

/// <summary>Repositorio de tipos de tercero (maestro de clasificación de clientes y proveedores).</summary>
public interface IRepositorioCategoriasTercero
{
    Task<IReadOnlyList<CategoriaTercero>> ListarAsync(Guid grupoId, AmbitoCategoria? ambito, bool soloActivos, CancellationToken ct = default);

    Task<CategoriaTercero?> ObtenerPorIdAsync(Guid id, CancellationToken ct = default);

    /// <summary>El tipo del grupo con ese nombre (sin distinguir mayúsculas), o null.</summary>
    Task<CategoriaTercero?> ObtenerPorNombreAsync(string nombre, CancellationToken ct = default);

    Task<bool> ExisteNombreAsync(Guid grupoId, string nombre, Guid? exceptoId, CancellationToken ct = default);

    Task<bool> ExisteCodigoAsync(Guid grupoId, string codigo, Guid? exceptoId, CancellationToken ct = default);

    /// <summary>
    /// ¿Existe una categoría <b>activa</b> con ese nombre que aplique al lado indicado (<paramref name="lado"/>
    /// = Cliente o Proveedor; las de ámbito <see cref="AmbitoCategoria.Ambos"/> cuentan para los dos)?
    /// </summary>
    Task<bool> ExisteCategoriaActivaAsync(Guid grupoId, string nombre, AmbitoCategoria lado, CancellationToken ct = default);

    /// <summary>Clientes y proveedores del grupo por nombre de tipo (en minúsculas).</summary>
    Task<IReadOnlyDictionary<string, (int Clientes, int Proveedores)>> ContarTercerosPorTipoAsync(CancellationToken ct = default);

    Task<IReadOnlyList<TerceroDeTipoDto>> ClientesConTipoAsync(string nombre, CancellationToken ct = default);

    Task<IReadOnlyList<TerceroDeTipoDto>> ProveedoresConTipoAsync(string nombre, CancellationToken ct = default);

    /// <summary>Reglas de contabilización y cargos por defecto de las empresas del grupo que guardan el tipo.</summary>
    Task<IReadOnlyList<UsoTipoFuera>> UsoFueraAsync(string nombre, CancellationToken ct = default);

    /// <summary>
    /// Lleva el nombre nuevo a los clientes, proveedores, reglas, cargos por defecto y documentos pendientes de
    /// contabilizar que guardan el anterior. Abre una transacción que confirma el siguiente guardado.
    /// </summary>
    Task RenombrarAsync(string anterior, string nuevo, CancellationToken ct = default);

    /// <summary>
    /// Cambia el tipo de los clientes y/o proveedores que llevan <paramref name="nombre"/> por <paramref name="destino"/>
    /// (null = sin tipo). Abre una transacción que confirma el siguiente guardado.
    /// </summary>
    Task<(int Clientes, int Proveedores)> TraspasarAsync(string nombre, string? destino, bool clientes, bool proveedores, CancellationToken ct = default);

    void Agregar(CategoriaTercero tipo);

    void Eliminar(CategoriaTercero tipo);
}

/// <summary>
/// Comprueba que el tipo (categoría) asignado a un cliente o proveedor existe en el maestro
/// <see cref="CategoriaTercero"/> y está activo para ese lado, y lo devuelve escrito como en el maestro. Un tipo
/// vacío es válido (sin clasificar). Si el tercero ya llevaba ese tipo se acepta aunque el tipo esté desactivado:
/// desactivar un tipo impide asignarlo, no editar a quien ya lo tiene.
/// </summary>
internal static class ValidacionTipoTercero
{
    public static async Task<Resultado<string?>> ComprobarAsync(
        IRepositorioCategoriasTercero categorias, Guid grupoId, string? tipo, AmbitoCategoria lado, CancellationToken ct, string? actual = null)
    {
        var limpio = tipo?.Trim();
        if (string.IsNullOrWhiteSpace(limpio))
        {
            return Resultado.Ok<string?>(null);
        }

        var cual = lado == AmbitoCategoria.Cliente ? "cliente" : "proveedor";
        var categoria = await categorias.ObtenerPorNombreAsync(limpio, ct).ConfigureAwait(false);
        var aplica = categoria is not null && (lado == AmbitoCategoria.Cliente ? categoria.AplicaACliente : categoria.AplicaAProveedor);
        if (aplica && (categoria!.Activo || categoria.SeLlama(actual)))
        {
            return Resultado.Ok<string?>(categoria.Nombre);
        }

        if (categoria is null && string.Equals(limpio, actual?.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            // Dato antiguo que no está en el maestro: se conserva tal cual mientras no se cambie.
            return Resultado.Ok<string?>(limpio);
        }

        return Resultado.Fallo<string?>(Error.Validacion(
            $"{cual}.tipo_desconocido",
            categoria is null
                ? $"El tipo «{limpio}» no existe en el maestro de tipos de {cual}. Créalo primero o deja el tipo vacío."
                : !aplica
                    ? $"El tipo «{categoria.Nombre}» no es de {cual}s. Cambia su ámbito en el maestro o selecciona otro."
                    : $"El tipo «{categoria.Nombre}» está desactivado. Actívalo en el maestro o selecciona otro."));
    }
}

/// <summary>Reglas sobre lo que lleva un tipo: qué bloquea eliminarlo o cambiar su ámbito.</summary>
public static class UsoTiposTercero
{
    /// <summary>¿Es del lado de los clientes este sitio de otro módulo?</summary>
    public static bool EsDeClientes(string origen) => origen is "regla_venta" or "cargo_defecto" or "cuenta_venta" or "precio_especial" or "referencia_articulo";

    public static string Describir(string origen, int cantidad) => (origen, cantidad == 1) switch
    {
        ("regla_venta", true) => "regla de contabilización de ventas",
        ("regla_venta", false) => "reglas de contabilización de ventas",
        ("regla_compra", true) => "regla de contabilización de compras",
        ("regla_compra", false) => "reglas de contabilización de compras",
        ("cuenta_venta", true) => "cuenta de ventas de un artículo o familia",
        ("cuenta_venta", false) => "cuentas de ventas de artículos o familias",
        ("cuenta_compra", true) => "cuenta de compras de un artículo o familia",
        ("cuenta_compra", false) => "cuentas de compras de artículos o familias",
        ("precio_especial", true) => "precio especial de ese tipo de cliente",
        ("precio_especial", false) => "precios especiales de ese tipo de cliente",
        ("referencia_articulo", true) => "referencia de un artículo para ese tipo de cliente",
        ("referencia_articulo", false) => "referencias de artículos para ese tipo de cliente",
        ("cargo_defecto", true) => "concepto adicional por defecto de ese tipo de cliente",
        ("cargo_defecto", false) => "conceptos adicionales por defecto de ese tipo de cliente",
        ("concepto_compra", true) => "concepto adicional por defecto de ese tipo de proveedor",
        ("concepto_compra", false) => "conceptos adicionales por defecto de ese tipo de proveedor",
        _ => origen,
    };

    /// <summary>«3 clientes, 1 proveedor y 2 reglas de contabilización de ventas (Empresa A)».</summary>
    public static string Resumen(UsoTipoTerceroDto uso, bool clientes = true, bool proveedores = true)
    {
        ArgumentNullException.ThrowIfNull(uso);
        var partes = new List<string>();
        if (clientes && uso.Clientes.Count > 0)
        {
            partes.Add(uso.Clientes.Count == 1 ? "1 cliente" : $"{uso.Clientes.Count} clientes");
        }

        if (proveedores && uso.Proveedores.Count > 0)
        {
            partes.Add(uso.Proveedores.Count == 1 ? "1 proveedor" : $"{uso.Proveedores.Count} proveedores");
        }

        foreach (var o in uso.Otros.Where(o => EsDeClientes(o.Origen) ? clientes : proveedores))
        {
            partes.Add($"{o.Cantidad} {o.Descripcion} ({o.Empresa})");
        }

        return partes.Count switch
        {
            0 => string.Empty,
            1 => partes[0],
            _ => string.Join(", ", partes.Take(partes.Count - 1)) + " y " + partes[^1],
        };
    }

    /// <summary>Un tipo en uso no se elimina: se desactiva o se pasan antes sus clientes y proveedores a otro.</summary>
    public static Resultado ComprobarEliminacion(CategoriaTercero tipo, UsoTipoTerceroDto uso)
    {
        ArgumentNullException.ThrowIfNull(tipo);
        ArgumentNullException.ThrowIfNull(uso);
        return uso.EnUso
            ? Resultado.Fallo(Error.Conflicto(
                "tipo_tercero.en_uso",
                $"No se puede eliminar «{tipo.Nombre}»: está en uso por {Resumen(uso)}. Desactívalo para que no se asigne de nuevo, " +
                "o asigna antes sus clientes y proveedores a otro tipo y elimina las reglas y los conceptos adicionales que lo usan."))
            : Resultado.Ok();
    }

    /// <summary>El ámbito nuevo no puede dejar fuera a un lado que ya lleva el tipo.</summary>
    public static Resultado ComprobarAmbito(CategoriaTercero tipo, AmbitoCategoria nuevo, UsoTipoTerceroDto uso)
    {
        ArgumentNullException.ThrowIfNull(tipo);
        ArgumentNullException.ThrowIfNull(uso);
        var quitaClientes = tipo.AplicaACliente && nuevo == AmbitoCategoria.Proveedor;
        var quitaProveedores = tipo.AplicaAProveedor && nuevo == AmbitoCategoria.Cliente;
        if (quitaClientes && uso.UsadoEnClientes)
        {
            return Resultado.Fallo(Error.Conflicto(
                "tipo_tercero.ambito_en_uso",
                $"«{tipo.Nombre}» no puede dejar de ser de clientes: está en uso por {Resumen(uso, proveedores: false)}. Pásalos antes a otro tipo."));
        }

        if (quitaProveedores && uso.UsadoEnProveedores)
        {
            return Resultado.Fallo(Error.Conflicto(
                "tipo_tercero.ambito_en_uso",
                $"«{tipo.Nombre}» no puede dejar de ser de proveedores: está en uso por {Resumen(uso, clientes: false)}. Pásalos antes a otro tipo."));
        }

        return Resultado.Ok();
    }
}

/// <summary>Caso de uso: listar los tipos de tercero (opcionalmente de un ámbito y solo activos).</summary>
public sealed class ListarCategoriasTercero
{
    private readonly IRepositorioCategoriasTercero _repositorio;

    public ListarCategoriasTercero(IRepositorioCategoriasTercero repositorio) => _repositorio = repositorio;

    public async Task<IReadOnlyList<CategoriaTerceroDto>> EjecutarAsync(Guid grupoId, AmbitoCategoria? ambito, bool soloActivos, CancellationToken ct = default)
    {
        var tipos = await _repositorio.ListarAsync(grupoId, ambito, soloActivos, ct).ConfigureAwait(false);
        var cuentas = await _repositorio.ContarTercerosPorTipoAsync(ct).ConfigureAwait(false);
        return tipos
            .OrderBy(t => t.Nombre, StringComparer.OrdinalIgnoreCase)
            .Select(t => cuentas.TryGetValue(t.Nombre.ToLowerInvariant(), out var n)
                ? CategoriaTerceroDto.Desde(t, n.Clientes, n.Proveedores)
                : CategoriaTerceroDto.Desde(t))
            .ToList();
    }
}

/// <summary>Caso de uso: un tipo de tercero con cuántos clientes y proveedores lo llevan.</summary>
public sealed class ObtenerCategoriaTercero
{
    private readonly IRepositorioCategoriasTercero _repositorio;

    public ObtenerCategoriaTercero(IRepositorioCategoriasTercero repositorio) => _repositorio = repositorio;

    public static Error NoEncontrado() => Error.NoEncontrado("tipo_tercero.no_encontrado", "No existe ese tipo.");

    public async Task<Resultado<CategoriaTerceroDto>> EjecutarAsync(Guid id, CancellationToken ct = default)
    {
        var tipo = await _repositorio.ObtenerPorIdAsync(id, ct).ConfigureAwait(false);
        if (tipo is null)
        {
            return Resultado.Fallo<CategoriaTerceroDto>(NoEncontrado());
        }

        var cuentas = await _repositorio.ContarTercerosPorTipoAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(cuentas.TryGetValue(tipo.Nombre.ToLowerInvariant(), out var n)
            ? CategoriaTerceroDto.Desde(tipo, n.Clientes, n.Proveedores)
            : CategoriaTerceroDto.Desde(tipo));
    }
}

/// <summary>Caso de uso: crear un tipo de tercero.</summary>
public sealed class CrearCategoriaTercero
{
    private readonly IRepositorioCategoriasTercero _repositorio;
    private readonly IUnidadDeTrabajoTerceros _unidad;
    private readonly IReloj _reloj;

    public CrearCategoriaTercero(IRepositorioCategoriasTercero repositorio, IUnidadDeTrabajoTerceros unidad, IReloj reloj)
    {
        _repositorio = repositorio;
        _unidad = unidad;
        _reloj = reloj;
    }

    public async Task<Resultado<CategoriaTerceroDto>> EjecutarAsync(Guid grupoId, DatosCategoriaTercero datos, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(datos);

        var tipo = CategoriaTercero.Crear(grupoId, datos.Nombre, datos.Ambito, _reloj, datos.Codigo, datos.Observaciones);
        if (tipo.EsFallo)
        {
            return Resultado.Fallo<CategoriaTerceroDto>(tipo.Error);
        }

        var duplicado = await ComprobacionesTipo.DuplicadoAsync(_repositorio, grupoId, tipo.Valor, null, ct).ConfigureAwait(false);
        if (duplicado is not null)
        {
            return Resultado.Fallo<CategoriaTerceroDto>(duplicado);
        }

        _repositorio.Agregar(tipo.Valor);
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(CategoriaTerceroDto.Desde(tipo.Valor));
    }
}

/// <summary>
/// Caso de uso: editar un tipo de tercero. Si cambia el nombre, el nuevo se lleva en la misma transacción a los
/// clientes y proveedores que lo llevan y, en todas las empresas del grupo, a las reglas de contabilización, los
/// cargos y abonos por defecto y los documentos pendientes de contabilizar. El ámbito no puede dejar fuera a un lado
/// que ya lo lleva.
/// </summary>
public sealed class ActualizarCategoriaTercero
{
    private readonly IRepositorioCategoriasTercero _repositorio;
    private readonly IUnidadDeTrabajoTerceros _unidad;
    private readonly IReloj _reloj;

    public ActualizarCategoriaTercero(IRepositorioCategoriasTercero repositorio, IUnidadDeTrabajoTerceros unidad, IReloj reloj)
    {
        _repositorio = repositorio;
        _unidad = unidad;
        _reloj = reloj;
    }

    public async Task<Resultado<CategoriaTerceroDto>> EjecutarAsync(Guid grupoId, Guid id, DatosCategoriaTercero datos, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(datos);

        var tipo = await _repositorio.ObtenerPorIdAsync(id, ct).ConfigureAwait(false);
        if (tipo is null)
        {
            return Resultado.Fallo<CategoriaTerceroDto>(ObtenerCategoriaTercero.NoEncontrado());
        }

        var anterior = tipo.Nombre;
        var ambitoAnterior = tipo.Ambito;
        if (datos.Ambito != ambitoAnterior)
        {
            var uso = await UsoCategoriaTercero.CalcularAsync(_repositorio, anterior, ct).ConfigureAwait(false);
            var ambito = UsoTiposTercero.ComprobarAmbito(tipo, datos.Ambito, uso);
            if (ambito.EsFallo)
            {
                return Resultado.Fallo<CategoriaTerceroDto>(ambito.Error);
            }
        }

        var r = tipo.Actualizar(datos.Nombre, datos.Ambito, datos.Activo, _reloj, datos.Codigo, datos.Observaciones);
        if (r.EsFallo)
        {
            return Resultado.Fallo<CategoriaTerceroDto>(r.Error);
        }

        var duplicado = await ComprobacionesTipo.DuplicadoAsync(_repositorio, grupoId, tipo, id, ct).ConfigureAwait(false);
        if (duplicado is not null)
        {
            return Resultado.Fallo<CategoriaTerceroDto>(duplicado);
        }

        if (!string.Equals(anterior, tipo.Nombre, StringComparison.Ordinal))
        {
            await _repositorio.RenombrarAsync(anterior, tipo.Nombre, ct).ConfigureAwait(false);
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        var cuentas = await _repositorio.ContarTercerosPorTipoAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(cuentas.TryGetValue(tipo.Nombre.ToLowerInvariant(), out var n)
            ? CategoriaTerceroDto.Desde(tipo, n.Clientes, n.Proveedores)
            : CategoriaTerceroDto.Desde(tipo));
    }
}

/// <summary>Caso de uso: eliminar un tipo de tercero que nada lleva.</summary>
public sealed class EliminarCategoriaTercero
{
    private readonly IRepositorioCategoriasTercero _repositorio;
    private readonly IUnidadDeTrabajoTerceros _unidad;

    public EliminarCategoriaTercero(IRepositorioCategoriasTercero repositorio, IUnidadDeTrabajoTerceros unidad)
    {
        _repositorio = repositorio;
        _unidad = unidad;
    }

    public async Task<Resultado> EjecutarAsync(Guid id, CancellationToken ct = default)
    {
        var tipo = await _repositorio.ObtenerPorIdAsync(id, ct).ConfigureAwait(false);
        if (tipo is null)
        {
            return Resultado.Fallo(ObtenerCategoriaTercero.NoEncontrado());
        }

        var uso = await UsoCategoriaTercero.CalcularAsync(_repositorio, tipo.Nombre, ct).ConfigureAwait(false);
        var puede = UsoTiposTercero.ComprobarEliminacion(tipo, uso);
        if (puede.EsFallo)
        {
            return puede;
        }

        _repositorio.Eliminar(tipo);
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok();
    }
}

/// <summary>
/// Caso de uso: qué lleva un tipo (sus clientes y proveedores y, en cada empresa, reglas y cargos por defecto) y
/// pasar sus clientes y proveedores a otro tipo o dejarlos sin tipo. Las reglas y cargos no se pasan: cada empresa
/// decide los suyos.
/// </summary>
public sealed class UsoCategoriaTercero
{
    private readonly IRepositorioCategoriasTercero _repositorio;
    private readonly IUnidadDeTrabajoTerceros _unidad;

    public UsoCategoriaTercero(IRepositorioCategoriasTercero repositorio, IUnidadDeTrabajoTerceros unidad)
    {
        _repositorio = repositorio;
        _unidad = unidad;
    }

    internal static async Task<UsoTipoTerceroDto> CalcularAsync(IRepositorioCategoriasTercero repositorio, string nombre, CancellationToken ct)
    {
        var clientes = await repositorio.ClientesConTipoAsync(nombre, ct).ConfigureAwait(false);
        var proveedores = await repositorio.ProveedoresConTipoAsync(nombre, ct).ConfigureAwait(false);
        var fuera = await repositorio.UsoFueraAsync(nombre, ct).ConfigureAwait(false);
        return new UsoTipoTerceroDto(
            clientes,
            proveedores,
            fuera.Select(f => new UsoTipoFueraDto(f.Origen, UsoTiposTercero.Describir(f.Origen, f.Cantidad), f.Empresa, f.Cantidad)).ToList());
    }

    public async Task<Resultado<UsoTipoTerceroDto>> ListarAsync(Guid id, CancellationToken ct = default)
    {
        var tipo = await _repositorio.ObtenerPorIdAsync(id, ct).ConfigureAwait(false);
        return tipo is null
            ? Resultado.Fallo<UsoTipoTerceroDto>(ObtenerCategoriaTercero.NoEncontrado())
            : Resultado.Ok(await CalcularAsync(_repositorio, tipo.Nombre, ct).ConfigureAwait(false));
    }

    public async Task<Resultado<TraspasoTipoTerceroDto>> TraspasarAsync(Guid id, Guid? destinoId, CancellationToken ct = default)
    {
        var tipo = await _repositorio.ObtenerPorIdAsync(id, ct).ConfigureAwait(false);
        if (tipo is null)
        {
            return Resultado.Fallo<TraspasoTipoTerceroDto>(ObtenerCategoriaTercero.NoEncontrado());
        }

        CategoriaTercero? destino = null;
        if (destinoId is { } d && d != Guid.Empty)
        {
            if (d == id)
            {
                return Resultado.Fallo<TraspasoTipoTerceroDto>(Error.Validacion("tipo_tercero.traspaso_mismo", "Selecciona otro tipo: es el mismo."));
            }

            destino = await _repositorio.ObtenerPorIdAsync(d, ct).ConfigureAwait(false);
            if (destino is null)
            {
                return Resultado.Fallo<TraspasoTipoTerceroDto>(Error.NoEncontrado("tipo_tercero.traspaso_destino", "El tipo de destino no existe."));
            }

            if (!destino.Activo)
            {
                return Resultado.Fallo<TraspasoTipoTerceroDto>(Error.Validacion(
                    "tipo_tercero.traspaso_inactivo", $"«{destino.Nombre}» está desactivado: selecciona uno activo."));
            }
        }

        var clientes = await _repositorio.ClientesConTipoAsync(tipo.Nombre, ct).ConfigureAwait(false);
        var proveedores = await _repositorio.ProveedoresConTipoAsync(tipo.Nombre, ct).ConfigureAwait(false);
        if (destino is not null && clientes.Count > 0 && !destino.AplicaACliente)
        {
            return Resultado.Fallo<TraspasoTipoTerceroDto>(Error.Validacion(
                "tipo_tercero.traspaso_ambito", $"«{destino.Nombre}» no es de clientes y {clientes.Count} cliente(s) tienen «{tipo.Nombre}»."));
        }

        if (destino is not null && proveedores.Count > 0 && !destino.AplicaAProveedor)
        {
            return Resultado.Fallo<TraspasoTipoTerceroDto>(Error.Validacion(
                "tipo_tercero.traspaso_ambito", $"«{destino.Nombre}» no es de proveedores y {proveedores.Count} proveedor(es) tienen «{tipo.Nombre}»."));
        }

        var (c, p) = await _repositorio.TraspasarAsync(tipo.Nombre, destino?.Nombre, clientes: true, proveedores: true, ct).ConfigureAwait(false);
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(new TraspasoTipoTerceroDto(c, p, destino?.Id, destino?.Nombre));
    }
}

/// <summary>Comprobaciones de unicidad de nombre y código.</summary>
internal static class ComprobacionesTipo
{
    public static async Task<Error?> DuplicadoAsync(
        IRepositorioCategoriasTercero repositorio, Guid grupoId, CategoriaTercero tipo, Guid? exceptoId, CancellationToken ct)
    {
        if (await repositorio.ExisteNombreAsync(grupoId, tipo.Nombre, exceptoId, ct).ConfigureAwait(false))
        {
            return Error.Validacion("tipo_tercero.duplicado", $"Ya existe un tipo «{tipo.Nombre}».");
        }

        if (tipo.Codigo is { } codigo && await repositorio.ExisteCodigoAsync(grupoId, codigo, exceptoId, ct).ConfigureAwait(false))
        {
            return Error.Validacion("tipo_tercero.codigo_duplicado", $"Ya hay un tipo con el código «{codigo}».");
        }

        return null;
    }
}

/// <summary>Implementación del puerto <see cref="AlxorCore.Nucleo.Aplicacion.IConsultaTiposTercero"/> sobre el maestro.</summary>
public sealed class ConsultaTiposTercero : AlxorCore.Nucleo.Aplicacion.IConsultaTiposTercero
{
    private readonly IRepositorioCategoriasTercero _repositorio;

    public ConsultaTiposTercero(IRepositorioCategoriasTercero repositorio) => _repositorio = repositorio;

    public async Task<string?> NombreAsync(string nombre, bool deClientes, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(nombre))
        {
            return null;
        }

        var tipo = await _repositorio.ObtenerPorNombreAsync(nombre, ct).ConfigureAwait(false);
        return tipo is not null && (deClientes ? tipo.AplicaACliente : tipo.AplicaAProveedor) ? tipo.Nombre : null;
    }
}
