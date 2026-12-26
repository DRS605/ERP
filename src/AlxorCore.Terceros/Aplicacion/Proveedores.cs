using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Consultas;
using AlxorCore.Nucleo.Multiempresa;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Terceros.Dominio;

namespace AlxorCore.Terceros.Aplicacion;

/// <summary>Vista de un proveedor.</summary>
public sealed record ProveedorDto(
    Guid Id, string Nombre, string? Codigo, string? NifFiscal, string? Email,
    string Calle, string CodigoPostal, string Poblacion, string Provincia, string Pais,
    decimal PorcentajeIrpfDefecto, bool Activo, FormaPago FormaPago, string? NifIva, string? Tipo, Guid? FormaPagoDefectoId, decimal? LimiteRiesgo, string? Iban, Guid? ActividadNegocioId = null, bool EsAcreedor = false, Guid? SujetoId = null,
    string? ClaveRetencion = null, string? NombreComercial = null, DateTimeOffset? CreadoEn = null, DateTimeOffset? ActualizadoEn = null,
    decimal DescuentoProntoPago = 0m, CondicionPortes Portes = CondicionPortes.NoAplica, string? Incoterm = null, Guid? TransportistaHabitualId = null,
    int? PlazoEntregaDias = null, decimal? PedidoMinimo = null, string? ObservacionesDocumentos = null, string? Observaciones = null,
    RegimenIvaProveedor RegimenIva = RegimenIvaProveedor.General, string? CodigoIvaDefecto = null, bool CriterioCaja = false, bool ExcluirModelo347 = false,
    TipoAcreedor? TipoAcreedor = null, DateTimeOffset? FechaBaja = null, Guid? AgricultorId = null, string? AgricultorNombre = null,
    DateOnly? AutofacturacionDesde = null, string? Divisa = null, string? Idioma = null)
{
    /// <summary>
    /// Vista del proveedor; <paramref name="iban"/> es el de su cuenta predeterminada para pagos (está en el sujeto) y
    /// <paramref name="agricultor"/>, el agricultor al que se le compra con esta ficha (lleva su parte fiscal y, si está en
    /// régimen general con acuerdo de autofacturación, la fecha desde la que la empresa le expide las facturas).
    /// </summary>
    public static ProveedorDto Desde(Proveedor p, string? iban = null, Agricultor? agricultor = null) => new(
        p.Id, p.Nombre, p.Codigo, p.NifFiscal, p.Email,
        p.Direccion.Calle, p.Direccion.CodigoPostal, p.Direccion.Poblacion, p.Direccion.Provincia, p.Direccion.Pais,
        p.PorcentajeIrpfDefecto, p.Activo, p.FormaPago, p.NifIva, p.Tipo, p.FormaPagoDefectoId, p.LimiteRiesgo, iban, p.ActividadNegocioId, p.EsAcreedor, p.SujetoId,
        p.ClaveRetencion, p.NombreComercial, p.CreadoEn, p.ActualizadoEn,
        p.DescuentoProntoPago, p.Portes, p.Incoterm, p.TransportistaHabitualId, p.PlazoEntregaDias, p.PedidoMinimo, p.ObservacionesDocumentos, p.Observaciones,
        p.RegimenIva, p.CodigoIvaDefecto, p.CriterioCaja, p.ExcluirModelo347, p.TipoAcreedor, p.FechaBaja, agricultor?.Id, agricultor?.Nombre,
        agricultor is { Regimen: RegimenAgricultor.General } ? agricultor.AutofacturacionDesde : null, p.Divisa, p.Idioma);
}

/// <summary>Repositorio de proveedores (escritura).</summary>
public interface IRepositorioProveedores
{
    Task<Proveedor?> ObtenerPorIdAsync(Guid id, CancellationToken ct = default);

    void Agregar(Proveedor proveedor);

    /// <summary>Quita el proveedor (solo uno sin uso: ver <see cref="BajasTerceros"/>).</summary>
    void Eliminar(Proveedor proveedor);

    /// <summary>Siguiente código de proveedor libre del grupo (máximo numérico + 1; «1» si no hay ninguno).</summary>
    Task<string> SiguienteCodigoAsync(Guid grupoId, CancellationToken ct = default);

    /// <summary>El código que se daría ahora, para enseñarlo en una ficha nueva: no espera turno ni lo guarda para nadie.</summary>
    Task<string> CodigoPropuestoAsync(Guid grupoId, CancellationToken ct = default);

    /// <summary>¿Ya existe ese código de proveedor en el grupo (excluyendo opcionalmente uno)?</summary>
    Task<bool> ExisteCodigoAsync(Guid grupoId, string codigo, Guid? exceptoId, CancellationToken ct = default);
}

/// <summary>Consultas de lectura de proveedores (las usan la API y el módulo Gastos).</summary>
public interface IConsultaProveedores
{
    Task<ProveedorDto?> ObtenerAsync(Guid proveedorId, CancellationToken ct = default);

    Task<IReadOnlyList<ProveedorDto>> ListarAsync(Guid grupoId, bool incluirInactivos = false, IReadOnlyCollection<Guid>? actividadesPermitidas = null, CancellationToken ct = default);

    /// <summary>El nombre de esos proveedores, también si están de baja.</summary>
    async Task<IReadOnlyDictionary<Guid, string>> NombresAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(ids);
        var nombres = new Dictionary<Guid, string>();
        foreach (var id in ids)
        {
            if (await ObtenerAsync(id, ct).ConfigureAwait(false) is { } proveedor)
            {
                nombres[id] = proveedor.Nombre;
            }
        }

        return nombres;
    }

    /// <summary>Búsqueda paginada y filtrada de proveedores (el filtrado ocurre en la base de datos).</summary>
    Task<PaginaResultado<ProveedorDto>> BuscarAsync(Guid grupoId, FiltroTerceros filtro, Paginacion paginacion, CancellationToken ct = default);

    /// <summary>Los que tienen alguno de esos NIF o ese correo electrónico, para saber de quién es un documento.</summary>
    /// <param name="nifs">NIF o NIF-IVA, sin espacios ni guiones.</param>
    Task<IReadOnlyList<ProveedorIdentificado>> IdentificarAsync(IReadOnlyCollection<string> nifs, string? correo, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<ProveedorIdentificado>>([]);
}

/// <param name="Nif">El que coincide. Null = solo coincide el correo.</param>
/// <param name="ConNif">Tiene NIF en su ficha.</param>
public sealed record ProveedorIdentificado(Guid Id, string Nombre, string? Nif, bool ConNif, bool Activo);

/// <summary>Datos de un proveedor para crear o actualizar.</summary>
public sealed record DatosProveedor(
    string Nombre,
    string? NifFiscal = null,
    string? Email = null,
    string? Calle = null,
    string? CodigoPostal = null,
    string? Poblacion = null,
    string? Provincia = null,
    string? Pais = null,
    decimal PorcentajeIrpfDefecto = 0m,
    FormaPago FormaPago = FormaPago.NoIndicada,
    string? NifIva = null,
    string? Tipo = null,
    Guid? FormaPagoDefectoId = null,
    decimal? LimiteRiesgo = null,
    string? Iban = null,
    Guid? ActividadNegocioId = null,
    string? Codigo = null,
    bool EsAcreedor = false,
    string? ClaveRetencion = null,
    string? NombreComercial = null,
    decimal DescuentoProntoPago = 0m,
    CondicionPortes Portes = CondicionPortes.NoAplica,
    string? Incoterm = null,
    Guid? TransportistaHabitualId = null,
    int? PlazoEntregaDias = null,
    decimal? PedidoMinimo = null,
    string? ObservacionesDocumentos = null,
    string? Observaciones = null,
    RegimenIvaProveedor RegimenIva = RegimenIvaProveedor.General,
    string? CodigoIvaDefecto = null,
    bool CriterioCaja = false,
    bool ExcluirModelo347 = false,
    TipoAcreedor? TipoAcreedor = null,
    string? Divisa = null,
    string? Idioma = null);

/// <summary>
/// Condiciones de compra, notas y datos fiscales de la ficha (T5a), comunes al alta y a la edición. El IVA por
/// defecto, si cambia, tiene que existir en el catálogo de la empresa activa.
/// </summary>
internal static class CondicionesProveedor
{
    public static async Task<Resultado> AplicarAsync(Proveedor proveedor, DatosProveedor datos, IContextoEmpresa? contexto, IResolverIvaBasico? resolverIva, CancellationToken ct)
    {
        var compra = proveedor.EstablecerCondicionesCompra(datos.DescuentoProntoPago, datos.Portes, datos.Incoterm, datos.PlazoEntregaDias, datos.PedidoMinimo, datos.ObservacionesDocumentos);
        if (compra.EsFallo)
        {
            return compra;
        }

        if (proveedor.EstablecerDivisaEIdioma(datos.Divisa, datos.Idioma) is { EsFallo: true } moneda)
        {
            return moneda;
        }

        proveedor.EstablecerTransportistaHabitual(datos.TransportistaHabitualId);
        var notas = proveedor.EstablecerObservaciones(datos.Observaciones);
        if (notas.EsFallo)
        {
            return notas;
        }

        var codigoIva = Proveedor.NormalizarCodigoIva(datos.CodigoIvaDefecto);
        if (codigoIva is not null && codigoIva != proveedor.CodigoIvaDefecto && contexto?.EmpresaId is Guid empresaId)
        {
            var iva = await ResolucionIva.ResolverAsync(resolverIva, empresaId, codigoIva, ct: ct).ConfigureAwait(false);
            if (iva.EsFallo)
            {
                return Resultado.Fallo(Error.Validacion("proveedor.iva_desconocido",
                    $"El tipo de IVA «{codigoIva}» no existe en la empresa: selecciona uno de Tipos de IVA."));
            }
        }

        return proveedor.EstablecerFiscal(datos.RegimenIva, codigoIva, datos.CriterioCaja, datos.ExcluirModelo347);
    }
}

/// <summary>Caso de uso: crear un proveedor.</summary>
public sealed class CrearProveedor
{
    private readonly IRepositorioProveedores _proveedores;
    private readonly IRepositorioCategoriasTercero _categorias;
    private readonly IdentidadTerceros _identidad;
    private readonly CuentasBancariasSujeto _cuentas;
    private readonly IUnidadDeTrabajoTerceros _unidadDeTrabajo;
    private readonly IReloj _reloj;
    private readonly IContextoEmpresa? _contexto;
    private readonly IResolverIvaBasico? _resolverIva;

    public CrearProveedor(IRepositorioProveedores proveedores, IRepositorioCategoriasTercero categorias, IdentidadTerceros identidad, CuentasBancariasSujeto cuentas,
        IUnidadDeTrabajoTerceros unidadDeTrabajo, IReloj reloj, IContextoEmpresa? contexto = null, IResolverIvaBasico? resolverIva = null)
    {
        _proveedores = proveedores;
        _categorias = categorias;
        _identidad = identidad;
        _cuentas = cuentas;
        _unidadDeTrabajo = unidadDeTrabajo;
        _reloj = reloj;
        _contexto = contexto;
        _resolverIva = resolverIva;
    }

    public async Task<Resultado<ProveedorDto>> EjecutarAsync(Guid grupoId, DatosProveedor datos, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(datos);

        var tipoValido = await ValidacionTipoTercero.ComprobarAsync(_categorias, grupoId, datos.Tipo, AmbitoCategoria.Proveedor, ct).ConfigureAwait(false);
        if (tipoValido.EsFallo)
        {
            return Resultado.Fallo<ProveedorDto>(tipoValido.Error);
        }

        var direccion = Direccion.Crear(datos.Calle, datos.CodigoPostal, datos.Poblacion, datos.Provincia, datos.Pais);
        var proveedor = Proveedor.Crear(grupoId, datos.Nombre, datos.NifFiscal, datos.Email, direccion, datos.PorcentajeIrpfDefecto, datos.FormaPago, _reloj, datos.NifIva);
        if (proveedor.EsFallo)
        {
            return Resultado.Fallo<ProveedorDto>(proveedor.Error);
        }

        proveedor.Valor.EstablecerTipo(tipoValido.Valor);
        proveedor.Valor.EstablecerFormaPagoDefecto(datos.FormaPagoDefectoId);
        proveedor.Valor.EstablecerLimiteRiesgo(datos.LimiteRiesgo);
        proveedor.Valor.EstablecerActividad(datos.ActividadNegocioId);
        var acreedor = proveedor.Valor.EstablecerAcreedor(datos.EsAcreedor, datos.TipoAcreedor);
        if (acreedor.EsFallo)
        {
            return Resultado.Fallo<ProveedorDto>(acreedor.Error);
        }

        var clave = proveedor.Valor.EstablecerClaveRetencion(datos.ClaveRetencion);
        if (clave.EsFallo)
        {
            return Resultado.Fallo<ProveedorDto>(clave.Error);
        }

        proveedor.Valor.EstablecerNombreComercial(datos.NombreComercial);
        var condiciones = await CondicionesProveedor.AplicarAsync(proveedor.Valor, datos, _contexto, _resolverIva, ct).ConfigureAwait(false);
        if (condiciones.EsFallo)
        {
            return Resultado.Fallo<ProveedorDto>(condiciones.Error);
        }

        var identidad = await _identidad.AsignarAsync(proveedor.Valor, esAlta: true, null, proveedor.Valor.NifIva, proveedor.Valor.Direccion.Pais, ct).ConfigureAwait(false);
        if (identidad.EsFallo)
        {
            return Resultado.Fallo<ProveedorDto>(identidad.Error);
        }

        var iban = await _cuentas.AplicarIbanDeFichaAsync(grupoId, proveedor.Valor.SujetoId ?? Guid.Empty, datos.Iban, UsoCuentaBancaria.Pagos, ct).ConfigureAwait(false);
        if (iban.EsFallo)
        {
            return Resultado.Fallo<ProveedorDto>(iban.Error);
        }

        var codigo = Cliente.NormalizarCodigo(datos.Codigo) ?? await _proveedores.SiguienteCodigoAsync(grupoId, ct).ConfigureAwait(false);
        if (await _proveedores.ExisteCodigoAsync(grupoId, codigo, null, ct).ConfigureAwait(false))
        {
            return Resultado.Fallo<ProveedorDto>(Error.Validacion("proveedor.codigo_duplicado", $"Ya existe un proveedor con el código «{codigo}»."));
        }

        proveedor.Valor.EstablecerCodigoExacto(codigo);
        _proveedores.Agregar(proveedor.Valor);
        await _unidadDeTrabajo.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(ProveedorDto.Desde(proveedor.Valor, iban.Valor));
    }
}

/// <summary>Caso de uso: actualizar un proveedor.</summary>
public sealed class ActualizarProveedor
{
    private readonly IRepositorioProveedores _proveedores;
    private readonly IRepositorioCategoriasTercero _categorias;
    private readonly IdentidadTerceros _identidad;
    private readonly CuentasBancariasSujeto _cuentas;
    private readonly IUnidadDeTrabajoTerceros _unidadDeTrabajo;
    private readonly IReloj _reloj;
    private readonly IContextoEmpresa? _contexto;
    private readonly IResolverIvaBasico? _resolverIva;
    private readonly IRepositorioAgricultores? _agricultores;

    public ActualizarProveedor(IRepositorioProveedores proveedores, IRepositorioCategoriasTercero categorias, IdentidadTerceros identidad, CuentasBancariasSujeto cuentas,
        IUnidadDeTrabajoTerceros unidadDeTrabajo, IReloj reloj, IContextoEmpresa? contexto = null, IResolverIvaBasico? resolverIva = null,
        IRepositorioAgricultores? agricultores = null)
    {
        _proveedores = proveedores;
        _categorias = categorias;
        _identidad = identidad;
        _cuentas = cuentas;
        _unidadDeTrabajo = unidadDeTrabajo;
        _reloj = reloj;
        _contexto = contexto;
        _resolverIva = resolverIva;
        _agricultores = agricultores;
    }

    public async Task<Resultado<ProveedorDto>> EjecutarAsync(Guid proveedorId, DatosProveedor datos, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(datos);

        var proveedor = await _proveedores.ObtenerPorIdAsync(proveedorId, ct).ConfigureAwait(false);
        if (proveedor is null)
        {
            return Resultado.Fallo<ProveedorDto>(Error.NoEncontrado("proveedor.no_encontrado", "El proveedor no existe."));
        }

        // Con la ficha de un agricultor, su parte fiscal se lleva desde el agricultor: aquí no se puede cambiar.
        var agricultor = _agricultores is null ? null : await _agricultores.DeProveedorAsync(proveedorId, ct).ConfigureAwait(false);
        if (agricultor is not null && CambiaFiscal(proveedor, datos))
        {
            return Resultado.Fallo<ProveedorDto>(Error.Conflicto("proveedor.fiscal_de_agricultor",
                $"El régimen, el IVA y la retención de este proveedor se gestionan en la ficha del agricultor «{agricultor.Nombre}»: modifícalos allí."));
        }

        var tipoValido = await ValidacionTipoTercero.ComprobarAsync(_categorias, proveedor.GrupoId, datos.Tipo, AmbitoCategoria.Proveedor, ct, proveedor.Tipo).ConfigureAwait(false);
        if (tipoValido.EsFallo)
        {
            return Resultado.Fallo<ProveedorDto>(tipoValido.Error);
        }

        var nifAnterior = proveedor.NifFiscal;
        var direccion = Direccion.Crear(datos.Calle, datos.CodigoPostal, datos.Poblacion, datos.Provincia, datos.Pais);
        var r = proveedor.Actualizar(datos.Nombre, datos.NifFiscal, datos.Email, direccion, datos.PorcentajeIrpfDefecto, datos.FormaPago, _reloj, datos.NifIva);
        if (r.EsFallo)
        {
            return Resultado.Fallo<ProveedorDto>(r.Error);
        }

        proveedor.EstablecerTipo(tipoValido.Valor);
        proveedor.EstablecerFormaPagoDefecto(datos.FormaPagoDefectoId);
        proveedor.EstablecerLimiteRiesgo(datos.LimiteRiesgo);
        proveedor.EstablecerActividad(datos.ActividadNegocioId);
        var acreedor = proveedor.EstablecerAcreedor(datos.EsAcreedor, datos.TipoAcreedor);
        if (acreedor.EsFallo)
        {
            return Resultado.Fallo<ProveedorDto>(acreedor.Error);
        }

        var clave = proveedor.EstablecerClaveRetencion(datos.ClaveRetencion);
        if (clave.EsFallo)
        {
            return Resultado.Fallo<ProveedorDto>(clave.Error);
        }

        proveedor.EstablecerNombreComercial(datos.NombreComercial);
        var condiciones = await CondicionesProveedor.AplicarAsync(proveedor, datos, _contexto, _resolverIva, ct).ConfigureAwait(false);
        if (condiciones.EsFallo)
        {
            return Resultado.Fallo<ProveedorDto>(condiciones.Error);
        }

        var identidad = await _identidad.AsignarAsync(proveedor, esAlta: false, nifAnterior, proveedor.NifIva, proveedor.Direccion.Pais, ct).ConfigureAwait(false);
        if (identidad.EsFallo)
        {
            return Resultado.Fallo<ProveedorDto>(identidad.Error);
        }

        var iban = await _cuentas.AplicarIbanDeFichaAsync(proveedor.GrupoId, proveedor.SujetoId ?? Guid.Empty, datos.Iban, UsoCuentaBancaria.Pagos, ct).ConfigureAwait(false);
        if (iban.EsFallo)
        {
            return Resultado.Fallo<ProveedorDto>(iban.Error);
        }

        var codigo = Cliente.NormalizarCodigo(datos.Codigo) ?? proveedor.Codigo ?? await _proveedores.SiguienteCodigoAsync(proveedor.GrupoId, ct).ConfigureAwait(false);
        if (codigo != proveedor.Codigo && await _proveedores.ExisteCodigoAsync(proveedor.GrupoId, codigo, proveedorId, ct).ConfigureAwait(false))
        {
            return Resultado.Fallo<ProveedorDto>(Error.Validacion("proveedor.codigo_duplicado", $"Ya existe un proveedor con el código «{codigo}»."));
        }

        proveedor.EstablecerCodigoExacto(codigo);
        await _unidadDeTrabajo.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(ProveedorDto.Desde(proveedor, iban.Valor, agricultor));
    }

    /// <summary>¿Los datos cambian el régimen, el IVA por defecto, la retención o su clave?</summary>
    private static bool CambiaFiscal(Proveedor proveedor, DatosProveedor datos)
    {
        var clave = Nucleo.Comun.ClaveRetencion.Normalizar(datos.ClaveRetencion);
        return datos.RegimenIva != proveedor.RegimenIva
            || Proveedor.NormalizarCodigoIva(datos.CodigoIvaDefecto) != proveedor.CodigoIvaDefecto
            || datos.PorcentajeIrpfDefecto != proveedor.PorcentajeIrpfDefecto
            || clave.EsFallo || clave.Valor != proveedor.ClaveRetencion;
    }
}

/// <summary>Caso de uso: listar los proveedores de la empresa activa.</summary>
public sealed class ListarProveedores
{
    private readonly IConsultaProveedores _consulta;

    public ListarProveedores(IConsultaProveedores consulta) => _consulta = consulta;

    /// <param name="incluirInactivos">También los dados de baja (por defecto solo los de alta).</param>
    public Task<IReadOnlyList<ProveedorDto>> EjecutarAsync(Guid grupoId, IReadOnlyCollection<Guid>? actividadesPermitidas = null, bool incluirInactivos = false, CancellationToken ct = default) =>
        _consulta.ListarAsync(grupoId, incluirInactivos, actividadesPermitidas, ct);
}

/// <summary>Caso de uso: buscar proveedores con filtros y paginación (en servidor).</summary>
public sealed class BuscarProveedores
{
    private readonly IConsultaProveedores _consulta;

    public BuscarProveedores(IConsultaProveedores consulta) => _consulta = consulta;

    public Task<PaginaResultado<ProveedorDto>> EjecutarAsync(Guid grupoId, FiltroTerceros filtro, Paginacion paginacion, CancellationToken ct = default) =>
        _consulta.BuscarAsync(grupoId, filtro, paginacion, ct);
}

/// <summary>Caso de uso: obtener un proveedor por su identificador.</summary>
public sealed class ObtenerProveedor
{
    private readonly IConsultaProveedores _consulta;

    public ObtenerProveedor(IConsultaProveedores consulta) => _consulta = consulta;

    public async Task<Resultado<ProveedorDto>> EjecutarAsync(Guid proveedorId, CancellationToken ct = default)
    {
        var proveedor = await _consulta.ObtenerAsync(proveedorId, ct).ConfigureAwait(false);
        return proveedor is null
            ? Resultado.Fallo<ProveedorDto>(Error.NoEncontrado("proveedor.no_encontrado", "El proveedor no existe."))
            : Resultado.Ok(proveedor);
    }
}
