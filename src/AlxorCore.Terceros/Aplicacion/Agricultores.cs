using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Consultas;
using AlxorCore.Nucleo.Multiempresa;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Terceros.Dominio;

namespace AlxorCore.Terceros.Aplicacion;

/// <summary>Ficha de proveedor con la que se compra a un agricultor, tal como la enseña su ficha.</summary>
public sealed record ProveedorDeAgricultorDto(Guid Id, string? Codigo, string Nombre, bool Activo);

/// <summary>Vista de un agricultor/socio.</summary>
public sealed record AgricultorDto(
    Guid Id, string Nombre, string? Codigo, string? NifFiscal, string? Email,
    string Calle, string CodigoPostal, string Poblacion, string Provincia, string Pais,
    decimal PorcentajeIrpfDefecto, string? Iban, bool EsSocio, string? NumeroSocio, DateOnly? FechaAlta,
    Guid? ActividadNegocioId, bool Activo, Guid? SujetoId = null, string? NombreComercial = null,
    DateTimeOffset? CreadoEn = null, DateTimeOffset? ActualizadoEn = null,
    RegimenAgricultor Regimen = RegimenAgricultor.Reagp, string? CodigoImpuesto = null, string? ClaveRetencion = null,
    DateOnly? AutofacturacionDesde = null, Guid? ProveedorId = null, string? ProveedorCodigo = null, string? ProveedorNombre = null,
    bool? ProveedorActivo = null, DateOnly? FechaBajaSocio = null, string? Observaciones = null, DateTimeOffset? FechaBaja = null)
{
    /// <summary>
    /// Vista del agricultor; <paramref name="iban"/> es el de su cuenta predeterminada para pagos (está en el sujeto) y
    /// <paramref name="proveedor"/>, la ficha de proveedor con la que se le compra.
    /// </summary>
    public static AgricultorDto Desde(Agricultor a, string? iban = null, ProveedorDeAgricultorDto? proveedor = null) => new(
        a.Id, a.Nombre, a.Codigo, a.NifFiscal, a.Email,
        a.Direccion.Calle, a.Direccion.CodigoPostal, a.Direccion.Poblacion, a.Direccion.Provincia, a.Direccion.Pais,
        a.PorcentajeIrpfDefecto, iban, a.EsSocio, a.NumeroSocio, a.FechaAlta, a.ActividadNegocioId, a.Activo,
        a.SujetoId, a.NombreComercial, a.CreadoEn, a.ActualizadoEn,
        a.Regimen, a.CodigoImpuesto, a.ClaveRetencion, a.AutofacturacionDesde,
        a.ProveedorId, proveedor?.Codigo, proveedor?.Nombre, proveedor?.Activo,
        a.FechaBajaSocio, a.Observaciones, a.FechaBaja);
}

/// <summary>Repositorio de agricultores (escritura).</summary>
public interface IRepositorioAgricultores
{
    Task<Agricultor?> ObtenerPorIdAsync(Guid id, CancellationToken ct = default);

    void Agregar(Agricultor agricultor);

    void Eliminar(Agricultor agricultor);

    /// <summary>Siguiente código de agricultor libre del grupo (máximo numérico + 1; «1» si no hay ninguno).</summary>
    Task<string> SiguienteCodigoAsync(Guid grupoId, CancellationToken ct = default);

    /// <summary>El código que se daría ahora, para enseñarlo en una ficha nueva: no espera turno ni lo guarda para nadie.</summary>
    Task<string> CodigoPropuestoAsync(Guid grupoId, CancellationToken ct = default);

    /// <summary>¿Ya existe ese código de agricultor en el grupo (excluyendo opcionalmente uno)?</summary>
    Task<bool> ExisteCodigoAsync(Guid grupoId, string codigo, Guid? exceptoId, CancellationToken ct = default);

    /// <summary>Agricultor al que se compra con esa ficha de proveedor (null si ninguno).</summary>
    Task<Agricultor?> DeProveedorAsync(Guid proveedorId, CancellationToken ct = default);
}

/// <summary>Consultas de lectura de agricultores (las usan la API y, más adelante, Recepción/Liquidaciones).</summary>
public interface IConsultaAgricultores
{
    Task<AgricultorDto?> ObtenerAsync(Guid agricultorId, CancellationToken ct = default);

    Task<IReadOnlyList<AgricultorDto>> ListarAsync(Guid grupoId, bool incluirInactivos = false, IReadOnlyCollection<Guid>? actividadesPermitidas = null, CancellationToken ct = default);

    /// <summary>Búsqueda paginada y filtrada de agricultores (el filtrado ocurre en la base de datos).</summary>
    Task<PaginaResultado<AgricultorDto>> BuscarAsync(Guid grupoId, FiltroTerceros filtro, Paginacion paginacion, CancellationToken ct = default);
}

/// <summary>
/// Datos de un agricultor para crear o actualizar. Sin <paramref name="Regimen"/> en el alta se le pone en el REAGP
/// (o en el general si su NIF es de una sociedad, cooperativa o SAT); en la edición conserva el que tiene. Sin
/// <paramref name="CodigoImpuesto"/> se propone el de su régimen.
/// </summary>
public sealed record DatosAgricultor(
    string Nombre,
    string? NifFiscal = null,
    string? Email = null,
    string? Calle = null,
    string? CodigoPostal = null,
    string? Poblacion = null,
    string? Provincia = null,
    string? Pais = null,
    decimal PorcentajeIrpfDefecto = 0m,
    string? Iban = null,
    bool EsSocio = false,
    string? NumeroSocio = null,
    DateOnly? FechaAlta = null,
    Guid? ActividadNegocioId = null,
    string? Codigo = null,
    bool Activo = true,
    string? NombreComercial = null,
    RegimenAgricultor? Regimen = null,
    string? CodigoImpuesto = null,
    string? ClaveRetencion = null,
    DateOnly? AutofacturacionDesde = null,
    DateOnly? FechaBajaSocio = null,
    string? Observaciones = null);

/// <summary>
/// Datos de socio, notas y parte fiscal del agricultor, comunes al alta y a la edición. El impuesto, si cambia (o en
/// el alta), tiene que estar activo en el catálogo de la empresa y ser de su régimen: una compensación del REAGP en el
/// REAGP y un IVA ordinario en el general.
/// </summary>
internal static class FichaAgricultor
{
    public static async Task<Resultado> AplicarAsync(Agricultor agricultor, DatosAgricultor datos, bool alta, IContextoEmpresa? contexto, IConsultaUsoIva? usoIva, CancellationToken ct)
    {
        agricultor.EstablecerSocio(datos.EsSocio, datos.NumeroSocio);
        agricultor.EstablecerFechaAlta(datos.FechaAlta);
        var bajaSocio = agricultor.EstablecerBajaSocio(datos.FechaBajaSocio);
        if (bajaSocio.EsFallo)
        {
            return bajaSocio;
        }

        agricultor.EstablecerActividad(datos.ActividadNegocioId);
        agricultor.EstablecerNombreComercial(datos.NombreComercial);
        var notas = agricultor.EstablecerObservaciones(datos.Observaciones);
        if (notas.EsFallo)
        {
            return notas;
        }

        var regimenAnterior = agricultor.Regimen;
        var impuestoAnterior = agricultor.CodigoImpuesto;
        var regimen = datos.Regimen ?? (alta ? RegimenPropuesto(agricultor.NifFiscal) : agricultor.Regimen);
        var fiscal = agricultor.EstablecerFiscal(regimen, datos.CodigoImpuesto, datos.ClaveRetencion, datos.AutofacturacionDesde);
        if (fiscal.EsFallo)
        {
            return fiscal;
        }

        var cambia = alta || agricultor.Regimen != regimenAnterior || agricultor.CodigoImpuesto != impuestoAnterior;
        if (!cambia || usoIva is null || contexto?.EmpresaId is not Guid empresaId)
        {
            return Resultado.Ok();
        }

        var uso = await usoIva.UsoAsync(empresaId, agricultor.CodigoImpuesto, ct).ConfigureAwait(false);
        if (uso is null)
        {
            return Resultado.Fallo(Error.Validacion("agricultor.impuesto_desconocido",
                $"El tipo de IVA «{agricultor.CodigoImpuesto}» no existe en la empresa o está inactivo: elige uno de Tipos de IVA."));
        }

        if (agricultor.Regimen == RegimenAgricultor.Reagp && uso != UsoCodigoIva.CompensacionAgraria)
        {
            return Resultado.Fallo(Error.Validacion("agricultor.impuesto_regimen",
                $"«{agricultor.CodigoImpuesto}» no es una compensación del REAGP: en el REAGP se le aplica REAGP12 (agrícola o forestal) o REAGP105 (ganadera o pesquera)."));
        }

        if (agricultor.Regimen == RegimenAgricultor.General && uso != UsoCodigoIva.Ordinario)
        {
            return Resultado.Fallo(Error.Validacion("agricultor.impuesto_regimen",
                $"«{agricultor.CodigoImpuesto}» no es un IVA ordinario: en régimen general el agricultor repercute IVA (4 % frutas y hortalizas, 10 % otros productos agrarios)."));
        }

        return Resultado.Ok();
    }

    /// <summary>Régimen de un agricultor nuevo: el REAGP, salvo que su NIF sea de una entidad excluida.</summary>
    public static RegimenAgricultor RegimenPropuesto(string? nif) =>
        FiscalAgricultor.ExcluidoDelReagp(nif) ? RegimenAgricultor.General : RegimenAgricultor.Reagp;

    /// <summary>
    /// Lleva la parte fiscal del agricultor a su ficha de proveedor (régimen, impuesto, retención y clave) y, si la ficha
    /// no tiene domicilio, el suyo (lo piden el recibo de compensación y la autofactura). Si esa ficha ya no existe, el
    /// agricultor deja de apuntar a ella.
    /// </summary>
    public static async Task<Resultado<ProveedorDeAgricultorDto?>> SincronizarProveedorAsync(Agricultor agricultor, IRepositorioProveedores proveedores, IReloj reloj, CancellationToken ct)
    {
        if (agricultor.ProveedorId is not { } id)
        {
            return Resultado.Ok<ProveedorDeAgricultorDto?>(null);
        }

        var proveedor = await proveedores.ObtenerPorIdAsync(id, ct).ConfigureAwait(false);
        if (proveedor is null)
        {
            agricultor.VincularProveedor(null);
            return Resultado.Ok<ProveedorDeAgricultorDto?>(null);
        }

        var r = proveedor.AplicarFiscalDeAgricultor(agricultor.RegimenDeCompra, agricultor.CodigoImpuesto, agricultor.PorcentajeIrpfDefecto, agricultor.ClaveRetencion, reloj);
        if (r.EsCorrecto)
        {
            proveedor.CompletarDomicilioDeAgricultor(agricultor.Direccion, reloj);
        }

        return r.EsFallo
            ? Resultado.Fallo<ProveedorDeAgricultorDto?>(r.Error)
            : Resultado.Ok<ProveedorDeAgricultorDto?>(new ProveedorDeAgricultorDto(proveedor.Id, proveedor.Codigo, proveedor.NombreComercial ?? proveedor.Nombre, proveedor.Activo));
    }
}

/// <summary>Caso de uso: crear un agricultor.</summary>
public sealed class CrearAgricultor
{
    private readonly IRepositorioAgricultores _agricultores;
    private readonly IdentidadTerceros _identidad;
    private readonly CuentasBancariasSujeto _cuentas;
    private readonly IUnidadDeTrabajoTerceros _unidadDeTrabajo;
    private readonly IReloj _reloj;
    private readonly IContextoEmpresa? _contexto;
    private readonly IConsultaUsoIva? _usoIva;

    public CrearAgricultor(IRepositorioAgricultores agricultores, IdentidadTerceros identidad, CuentasBancariasSujeto cuentas, IUnidadDeTrabajoTerceros unidadDeTrabajo, IReloj reloj,
        IContextoEmpresa? contexto = null, IConsultaUsoIva? usoIva = null)
    {
        _agricultores = agricultores;
        _identidad = identidad;
        _cuentas = cuentas;
        _unidadDeTrabajo = unidadDeTrabajo;
        _reloj = reloj;
        _contexto = contexto;
        _usoIva = usoIva;
    }

    public async Task<Resultado<AgricultorDto>> EjecutarAsync(Guid grupoId, DatosAgricultor datos, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(datos);

        var direccion = Direccion.Crear(datos.Calle, datos.CodigoPostal, datos.Poblacion, datos.Provincia, datos.Pais);
        var agricultor = Agricultor.Crear(grupoId, datos.Nombre, datos.NifFiscal, datos.Email, direccion, datos.PorcentajeIrpfDefecto, _reloj);
        if (agricultor.EsFallo)
        {
            return Resultado.Fallo<AgricultorDto>(agricultor.Error);
        }

        var ficha = await FichaAgricultor.AplicarAsync(agricultor.Valor, datos, alta: true, _contexto, _usoIva, ct).ConfigureAwait(false);
        if (ficha.EsFallo)
        {
            return Resultado.Fallo<AgricultorDto>(ficha.Error);
        }

        var identidad = await _identidad.AsignarAsync(agricultor.Valor, esAlta: true, null, null, agricultor.Valor.Direccion.Pais, ct).ConfigureAwait(false);
        if (identidad.EsFallo)
        {
            return Resultado.Fallo<AgricultorDto>(identidad.Error);
        }

        var iban = await _cuentas.AplicarIbanDeFichaAsync(grupoId, agricultor.Valor.SujetoId ?? Guid.Empty, datos.Iban, UsoCuentaBancaria.Pagos, ct).ConfigureAwait(false);
        if (iban.EsFallo)
        {
            return Resultado.Fallo<AgricultorDto>(iban.Error);
        }

        var codigo = Cliente.NormalizarCodigo(datos.Codigo) ?? await _agricultores.SiguienteCodigoAsync(grupoId, ct).ConfigureAwait(false);
        if (await _agricultores.ExisteCodigoAsync(grupoId, codigo, null, ct).ConfigureAwait(false))
        {
            return Resultado.Fallo<AgricultorDto>(Error.Validacion("agricultor.codigo_duplicado", $"Ya existe un agricultor con el código «{codigo}»."));
        }

        agricultor.Valor.EstablecerCodigoExacto(codigo);
        if (!datos.Activo)
        {
            agricultor.Valor.Desactivar(_reloj);
        }

        _agricultores.Agregar(agricultor.Valor);
        await _unidadDeTrabajo.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(AgricultorDto.Desde(agricultor.Valor, iban.Valor));
    }
}

/// <summary>
/// Caso de uso: actualizar un agricultor. Si se le compra con una ficha de proveedor, su parte fiscal pasa a esa ficha
/// en la misma operación.
/// </summary>
public sealed class ActualizarAgricultor
{
    private readonly IRepositorioAgricultores _agricultores;
    private readonly IRepositorioProveedores _proveedores;
    private readonly IdentidadTerceros _identidad;
    private readonly CuentasBancariasSujeto _cuentas;
    private readonly IUnidadDeTrabajoTerceros _unidadDeTrabajo;
    private readonly IReloj _reloj;
    private readonly IContextoEmpresa? _contexto;
    private readonly IConsultaUsoIva? _usoIva;

    public ActualizarAgricultor(IRepositorioAgricultores agricultores, IRepositorioProveedores proveedores, IdentidadTerceros identidad, CuentasBancariasSujeto cuentas,
        IUnidadDeTrabajoTerceros unidadDeTrabajo, IReloj reloj, IContextoEmpresa? contexto = null, IConsultaUsoIva? usoIva = null)
    {
        _agricultores = agricultores;
        _proveedores = proveedores;
        _identidad = identidad;
        _cuentas = cuentas;
        _unidadDeTrabajo = unidadDeTrabajo;
        _reloj = reloj;
        _contexto = contexto;
        _usoIva = usoIva;
    }

    public async Task<Resultado<AgricultorDto>> EjecutarAsync(Guid agricultorId, DatosAgricultor datos, bool activo, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(datos);

        var agricultor = await _agricultores.ObtenerPorIdAsync(agricultorId, ct).ConfigureAwait(false);
        if (agricultor is null)
        {
            return Resultado.Fallo<AgricultorDto>(Error.NoEncontrado("agricultor.no_encontrado", "El agricultor no existe."));
        }

        var nifAnterior = agricultor.NifFiscal;
        var direccion = Direccion.Crear(datos.Calle, datos.CodigoPostal, datos.Poblacion, datos.Provincia, datos.Pais);
        var r = agricultor.Actualizar(datos.Nombre, datos.NifFiscal, datos.Email, direccion, datos.PorcentajeIrpfDefecto, _reloj);
        if (r.EsFallo)
        {
            return Resultado.Fallo<AgricultorDto>(r.Error);
        }

        var ficha = await FichaAgricultor.AplicarAsync(agricultor, datos, alta: false, _contexto, _usoIva, ct).ConfigureAwait(false);
        if (ficha.EsFallo)
        {
            return Resultado.Fallo<AgricultorDto>(ficha.Error);
        }

        var identidad = await _identidad.AsignarAsync(agricultor, esAlta: false, nifAnterior, null, agricultor.Direccion.Pais, ct).ConfigureAwait(false);
        if (identidad.EsFallo)
        {
            return Resultado.Fallo<AgricultorDto>(identidad.Error);
        }

        var iban = await _cuentas.AplicarIbanDeFichaAsync(agricultor.GrupoId, agricultor.SujetoId ?? Guid.Empty, datos.Iban, UsoCuentaBancaria.Pagos, ct).ConfigureAwait(false);
        if (iban.EsFallo)
        {
            return Resultado.Fallo<AgricultorDto>(iban.Error);
        }

        if (activo)
        {
            agricultor.Reactivar(_reloj);
        }
        else
        {
            agricultor.Desactivar(_reloj);
        }

        var codigo = Cliente.NormalizarCodigo(datos.Codigo) ?? agricultor.Codigo ?? await _agricultores.SiguienteCodigoAsync(agricultor.GrupoId, ct).ConfigureAwait(false);
        if (codigo != agricultor.Codigo && await _agricultores.ExisteCodigoAsync(agricultor.GrupoId, codigo, agricultorId, ct).ConfigureAwait(false))
        {
            return Resultado.Fallo<AgricultorDto>(Error.Validacion("agricultor.codigo_duplicado", $"Ya existe un agricultor con el código «{codigo}»."));
        }

        agricultor.EstablecerCodigoExacto(codigo);
        var proveedor = await FichaAgricultor.SincronizarProveedorAsync(agricultor, _proveedores, _reloj, ct).ConfigureAwait(false);
        if (proveedor.EsFallo)
        {
            return Resultado.Fallo<AgricultorDto>(proveedor.Error);
        }

        await _unidadDeTrabajo.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(AgricultorDto.Desde(agricultor, iban.Valor, proveedor.Valor));
    }
}

/// <summary>
/// Caso de uso: la ficha de proveedor con la que se compra a un agricultor (sus gastos, pedidos y facturas de compra).
/// Tiene que ser de su mismo NIF; sin indicar cuál, se toma la única que tenga o se le crea una. Desde entonces su
/// parte fiscal (régimen, impuesto, retención) se lleva desde el agricultor.
/// </summary>
public sealed class ProveedorAgricultor
{
    private readonly IRepositorioAgricultores _agricultores;
    private readonly IRepositorioProveedores _proveedores;
    private readonly IRolesSujeto _roles;
    private readonly CrearProveedor _crear;
    private readonly IConsultaAgricultores _consulta;
    private readonly IUnidadDeTrabajoTerceros _unidad;
    private readonly IReloj _reloj;

    public ProveedorAgricultor(IRepositorioAgricultores agricultores, IRepositorioProveedores proveedores, IRolesSujeto roles, CrearProveedor crear,
        IConsultaAgricultores consulta, IUnidadDeTrabajoTerceros unidad, IReloj reloj)
    {
        _agricultores = agricultores;
        _proveedores = proveedores;
        _roles = roles;
        _crear = crear;
        _consulta = consulta;
        _unidad = unidad;
        _reloj = reloj;
    }

    /// <summary>Le asigna la ficha <paramref name="proveedorId"/>; sin ella, la única de su NIF o una nueva.</summary>
    public async Task<Resultado<AgricultorDto>> VincularAsync(Guid agricultorId, Guid? proveedorId, CancellationToken ct = default)
    {
        var agricultor = await _agricultores.ObtenerPorIdAsync(agricultorId, ct).ConfigureAwait(false);
        if (agricultor is null)
        {
            return Resultado.Fallo<AgricultorDto>(Error.NoEncontrado("agricultor.no_encontrado", "El agricultor no existe."));
        }

        var elegido = proveedorId is { } id && id != Guid.Empty
            ? await ElegidoAsync(agricultor, id, ct).ConfigureAwait(false)
            : await DeSuNifAsync(agricultor, ct).ConfigureAwait(false);
        if (elegido.EsFallo)
        {
            return Resultado.Fallo<AgricultorDto>(elegido.Error);
        }

        var otro = await _agricultores.DeProveedorAsync(elegido.Valor.Id, ct).ConfigureAwait(false);
        if (otro is not null && otro.Id != agricultor.Id)
        {
            return Resultado.Fallo<AgricultorDto>(Error.Conflicto("agricultor.proveedor_de_otro",
                $"Con esa ficha de proveedor ya se compra a «{otro.Nombre}»."));
        }

        agricultor.VincularProveedor(elegido.Valor.Id);
        var sincronizado = await FichaAgricultor.SincronizarProveedorAsync(agricultor, _proveedores, _reloj, ct).ConfigureAwait(false);
        if (sincronizado.EsFallo)
        {
            return Resultado.Fallo<AgricultorDto>(sincronizado.Error);
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return await VistaAsync(agricultor.Id, ct).ConfigureAwait(false);
    }

    /// <summary>Deja de comprarle con su ficha de proveedor: la ficha sigue existiendo y su parte fiscal vuelve a editarse en ella.</summary>
    public async Task<Resultado<AgricultorDto>> DesvincularAsync(Guid agricultorId, CancellationToken ct = default)
    {
        var agricultor = await _agricultores.ObtenerPorIdAsync(agricultorId, ct).ConfigureAwait(false);
        if (agricultor is null)
        {
            return Resultado.Fallo<AgricultorDto>(Error.NoEncontrado("agricultor.no_encontrado", "El agricultor no existe."));
        }

        agricultor.VincularProveedor(null);
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return await VistaAsync(agricultor.Id, ct).ConfigureAwait(false);
    }

    private async Task<Resultado<Proveedor>> ElegidoAsync(Agricultor agricultor, Guid proveedorId, CancellationToken ct)
    {
        var proveedor = await _proveedores.ObtenerPorIdAsync(proveedorId, ct).ConfigureAwait(false);
        if (proveedor is null)
        {
            return Resultado.Fallo<Proveedor>(Error.NoEncontrado("proveedor.no_encontrado", "El proveedor no existe."));
        }

        if (agricultor.SujetoId is null || proveedor.SujetoId != agricultor.SujetoId)
        {
            return Resultado.Fallo<Proveedor>(Error.Validacion("agricultor.proveedor_otro_nif",
                $"«{proveedor.Nombre}» es otra persona u otra empresa: al agricultor solo se le compra con una ficha de proveedor de su mismo NIF."));
        }

        if (proveedor.EsAcreedor)
        {
            return Resultado.Fallo<Proveedor>(Error.Validacion("agricultor.proveedor_acreedor",
                $"«{proveedor.Nombre}» es una ficha de acreedor: al agricultor se le compra con una ficha de proveedor."));
        }

        return Resultado.Ok(proveedor);
    }

    private async Task<Resultado<Proveedor>> DeSuNifAsync(Agricultor agricultor, CancellationToken ct)
    {
        var fichas = new List<Guid>();
        if (agricultor.SujetoId is { } sujetoId)
        {
            foreach (var rol in await _roles.VistaAsync(sujetoId, ct).ConfigureAwait(false))
            {
                if (rol.Rol != "proveedor")
                {
                    continue;
                }

                var otro = await _agricultores.DeProveedorAsync(rol.Id, ct).ConfigureAwait(false);
                if (otro is null || otro.Id == agricultor.Id)
                {
                    fichas.Add(rol.Id);
                }
            }
        }

        if (fichas.Count > 1)
        {
            return Resultado.Fallo<Proveedor>(Error.Conflicto("agricultor.proveedor_elegir",
                $"Su NIF tiene {fichas.Count} fichas de proveedor: elige con cuál se le compra."));
        }

        if (fichas.Count == 1 && await _proveedores.ObtenerPorIdAsync(fichas[0], ct).ConfigureAwait(false) is { } existente)
        {
            return Resultado.Ok(existente);
        }

        if (string.IsNullOrWhiteSpace(agricultor.NifFiscal))
        {
            return Resultado.Fallo<Proveedor>(Error.Validacion("agricultor.proveedor_sin_nif",
                "Para crearle la ficha de proveedor hace falta su NIF: escríbelo en la pestaña Datos."));
        }

        var datos = new DatosProveedor(
            agricultor.Nombre, agricultor.NifFiscal, agricultor.Email,
            agricultor.Direccion.Calle, agricultor.Direccion.CodigoPostal, agricultor.Direccion.Poblacion, agricultor.Direccion.Provincia, agricultor.Direccion.Pais,
            agricultor.PorcentajeIrpfDefecto,
            ActividadNegocioId: agricultor.ActividadNegocioId,
            ClaveRetencion: agricultor.ClaveRetencion,
            NombreComercial: agricultor.NombreComercial,
            RegimenIva: agricultor.RegimenDeCompra,
            CodigoIvaDefecto: agricultor.CodigoImpuesto);
        var creado = await _crear.EjecutarAsync(agricultor.GrupoId, datos, ct).ConfigureAwait(false);
        if (creado.EsFallo)
        {
            return Resultado.Fallo<Proveedor>(creado.Error);
        }

        var proveedor = await _proveedores.ObtenerPorIdAsync(creado.Valor.Id, ct).ConfigureAwait(false);
        return proveedor is null
            ? Resultado.Fallo<Proveedor>(Error.NoEncontrado("proveedor.no_encontrado", "El proveedor no existe."))
            : Resultado.Ok(proveedor);
    }

    private async Task<Resultado<AgricultorDto>> VistaAsync(Guid agricultorId, CancellationToken ct)
    {
        var vista = await _consulta.ObtenerAsync(agricultorId, ct).ConfigureAwait(false);
        return vista is null
            ? Resultado.Fallo<AgricultorDto>(Error.NoEncontrado("agricultor.no_encontrado", "El agricultor no existe."))
            : Resultado.Ok(vista);
    }
}

/// <summary>Caso de uso: listar los agricultores del grupo.</summary>
public sealed class ListarAgricultores
{
    private readonly IConsultaAgricultores _consulta;

    public ListarAgricultores(IConsultaAgricultores consulta) => _consulta = consulta;

    public Task<IReadOnlyList<AgricultorDto>> EjecutarAsync(Guid grupoId, IReadOnlyCollection<Guid>? actividadesPermitidas = null, bool incluirInactivos = false, CancellationToken ct = default) =>
        _consulta.ListarAsync(grupoId, incluirInactivos, actividadesPermitidas, ct);
}

/// <summary>Caso de uso: buscar agricultores con filtros y paginación (en servidor).</summary>
public sealed class BuscarAgricultores
{
    private readonly IConsultaAgricultores _consulta;

    public BuscarAgricultores(IConsultaAgricultores consulta) => _consulta = consulta;

    public Task<PaginaResultado<AgricultorDto>> EjecutarAsync(Guid grupoId, FiltroTerceros filtro, Paginacion paginacion, CancellationToken ct = default) =>
        _consulta.BuscarAsync(grupoId, filtro, paginacion, ct);
}

/// <summary>Caso de uso: obtener un agricultor por su identificador.</summary>
public sealed class ObtenerAgricultor
{
    private readonly IConsultaAgricultores _consulta;

    public ObtenerAgricultor(IConsultaAgricultores consulta) => _consulta = consulta;

    public async Task<Resultado<AgricultorDto>> EjecutarAsync(Guid agricultorId, CancellationToken ct = default)
    {
        var agricultor = await _consulta.ObtenerAsync(agricultorId, ct).ConfigureAwait(false);
        return agricultor is null
            ? Resultado.Fallo<AgricultorDto>(Error.NoEncontrado("agricultor.no_encontrado", "El agricultor no existe."))
            : Resultado.Ok(agricultor);
    }
}

/// <summary>
/// Caso de uso: dar de baja, reactivar o eliminar un agricultor. Solo se elimina uno que no se ha usado; uno usado se
/// da de baja (deja de ofrecerse en los documentos nuevos) y conserva su histórico. Su ficha de proveedor no se toca.
/// </summary>
public sealed class BajasAgricultores
{
    private readonly IRepositorioAgricultores _agricultores;
    private readonly IComprobadorUso _uso;
    private readonly IUnidadDeTrabajoTerceros _unidad;
    private readonly IReloj _reloj;

    public BajasAgricultores(IRepositorioAgricultores agricultores, IComprobadorUso uso, IUnidadDeTrabajoTerceros unidad, IReloj reloj)
    {
        _agricultores = agricultores;
        _uso = uso;
        _unidad = unidad;
        _reloj = reloj;
    }

    public async Task<Resultado<BajaDto>> CambiarEstadoAsync(Guid id, bool activo, CancellationToken ct = default)
    {
        var agricultor = await _agricultores.ObtenerPorIdAsync(id, ct).ConfigureAwait(false);
        if (agricultor is null)
        {
            return Resultado.Fallo<BajaDto>(Error.NoEncontrado("agricultor.no_encontrado", "El agricultor no existe."));
        }

        if (activo)
        {
            agricultor.Reactivar(_reloj);
        }
        else
        {
            agricultor.Desactivar(_reloj);
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(new BajaDto(id, false, agricultor.Activo));
    }

    public async Task<Resultado<BajaDto>> EliminarAsync(Guid id, CancellationToken ct = default)
    {
        var agricultor = await _agricultores.ObtenerPorIdAsync(id, ct).ConfigureAwait(false);
        if (agricultor is null)
        {
            return Resultado.Fallo<BajaDto>(Error.NoEncontrado("agricultor.no_encontrado", "El agricultor no existe."));
        }

        var uso = await _uso.BuscarUsoAsync(TiposRegistro.Agricultor, id, ct).ConfigureAwait(false);
        if (uso is not null)
        {
            return Resultado.Fallo<BajaDto>(Bajas.EnUso("agricultor", "el agricultor", uso));
        }

        _agricultores.Eliminar(agricultor);
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        await _uso.SoltarTerceroAsync(id, ct).ConfigureAwait(false);
        return Resultado.Ok(new BajaDto(id, true, false));
    }
}
