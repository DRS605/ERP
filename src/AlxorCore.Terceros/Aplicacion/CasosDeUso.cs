using AlxorCore.Nucleo.Autorizacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Terceros.Dominio;

namespace AlxorCore.Terceros.Aplicacion;

/// <summary>Datos de un cliente para crear o actualizar.</summary>
public sealed record DatosCliente(
    string Nombre,
    string? NifFiscal = null,
    string? Email = null,
    string? Calle = null,
    string? CodigoPostal = null,
    string? Poblacion = null,
    string? Provincia = null,
    string? Pais = null,
    decimal PorcentajeIrpfDefecto = 0m,
    bool RecargoEquivalencia = false,
    string? Iban = null,
    string? MandatoReferencia = null,
    DateOnly? MandatoFecha = null,
    string? NifIva = null,
    string? Tipo = null,
    Guid? FormaPagoDefectoId = null,
    decimal? LimiteRiesgo = null,
    bool EsAdministracionPublica = false,
    string? Dir3OficinaContable = null,
    string? Dir3OrganoGestor = null,
    string? Dir3UnidadTramitadora = null,
    Guid? ActividadNegocioId = null,
    string? Codigo = null,
    Guid? ComercialId = null,
    Guid? TarifaId = null,
    Guid? ZonaRepartoId = null,
    Guid? TransportistaHabitualId = null,
    string? NombreComercial = null,
    bool EsPotencial = false,
    string? Observaciones = null,
    string? ObservacionesDocumentos = null,
    decimal DescuentoProntoPago = 0m,
    CondicionPortes Portes = CondicionPortes.NoAplica,
    string? Incoterm = null,
    RegimenIvaCliente RegimenIva = RegimenIvaCliente.General,
    bool ExcluirModelo347 = false,
    string? MotivoCambioLimite = null,
    bool InformarPlastico = false,
    RegimenPlastico? ExencionPlastico = null,
    DateOnly? DeclaracionPlastico = null,
    bool AlbaranValorado = false,
    AgrupacionFactura AgrupacionFactura = AgrupacionFactura.TodoJunto,
    PeriodicidadFactura PeriodicidadFactura = PeriodicidadFactura.Mensual,
    AgrupacionAlbaran AgrupacionAlbaran = AgrupacionAlbaran.Indiferente,
    Guid? FacturarAId = null,
    string? Divisa = null,
    string? Idioma = null,
    bool EsParticular = false,
    bool EsVinculado = false,
    ConcursoCliente? Concurso = null);

/// <summary>Caso de uso: crear un cliente en la empresa activa.</summary>
public sealed class CrearCliente
{
    private readonly IRepositorioClientes _clientes;
    private readonly IRepositorioCategoriasTercero _categorias;
    private readonly IdentidadTerceros _identidad;
    private readonly CuentasBancariasSujeto _cuentas;
    private readonly IUnidadDeTrabajoTerceros _unidadDeTrabajo;
    private readonly IReloj _reloj;

    private readonly IPermisosUsuario? _permisos;
    private readonly MandatosSepa? _mandatos;

    public CrearCliente(IRepositorioClientes clientes, IRepositorioCategoriasTercero categorias, IdentidadTerceros identidad, CuentasBancariasSujeto cuentas,
        IUnidadDeTrabajoTerceros unidadDeTrabajo, IReloj reloj, IPermisosUsuario? permisos = null, MandatosSepa? mandatos = null)
    {
        _clientes = clientes;
        _categorias = categorias;
        _identidad = identidad;
        _cuentas = cuentas;
        _unidadDeTrabajo = unidadDeTrabajo;
        _reloj = reloj;
        _permisos = permisos;
        _mandatos = mandatos;
    }

    public async Task<Resultado<ClienteDto>> EjecutarAsync(Guid grupoId, DatosCliente datos, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(datos);

        var tipoValido = await ValidacionTipoTercero.ComprobarAsync(_categorias, grupoId, datos.Tipo, AmbitoCategoria.Cliente, ct).ConfigureAwait(false);
        if (tipoValido.EsFallo)
        {
            return Resultado.Fallo<ClienteDto>(tipoValido.Error);
        }

        var direccion = Direccion.Crear(datos.Calle, datos.CodigoPostal, datos.Poblacion, datos.Provincia, datos.Pais);
        var cliente = Cliente.Crear(grupoId, datos.Nombre, datos.NifFiscal, datos.Email, direccion, datos.PorcentajeIrpfDefecto, _reloj, datos.RecargoEquivalencia, datos.NifIva);
        if (cliente.EsFallo)
        {
            return Resultado.Fallo<ClienteDto>(cliente.Error);
        }

        var limite = PermisoRiesgo.CambiarLimite(cliente.Valor, datos.LimiteRiesgo, datos.MotivoCambioLimite ?? "Alta del cliente", _permisos, _reloj);
        if (limite.EsFallo)
        {
            return Resultado.Fallo<ClienteDto>(limite.Error);
        }

        cliente.Valor.EstablecerTipo(tipoValido.Valor);
        cliente.Valor.EstablecerFormaPagoDefecto(datos.FormaPagoDefectoId);
        cliente.Valor.EstablecerActividad(datos.ActividadNegocioId);
        cliente.Valor.EstablecerComercial(datos.ComercialId);
        cliente.Valor.EstablecerTarifa(datos.TarifaId);
        cliente.Valor.EstablecerZonaReparto(datos.ZonaRepartoId);
        cliente.Valor.EstablecerTransportistaHabitual(datos.TransportistaHabitualId);
        cliente.Valor.EstablecerNombreComercial(datos.NombreComercial);
        if (await AQuienSeFactura.EstablecerAsync(_clientes, cliente.Valor, datos.FacturarAId, ct).ConfigureAwait(false) is { } noSeLeFactura)
        {
            return Resultado.Fallo<ClienteDto>(noSeLeFactura);
        }

        var notas = AplicarComercialYFiscal(cliente.Valor, datos);
        if (notas.EsFallo)
        {
            return Resultado.Fallo<ClienteDto>(notas.Error);
        }

        var identidad = await _identidad.AsignarAsync(cliente.Valor, esAlta: true, null, cliente.Valor.NifIva, cliente.Valor.Direccion.Pais, ct).ConfigureAwait(false);
        if (identidad.EsFallo)
        {
            return Resultado.Fallo<ClienteDto>(identidad.Error);
        }

        var iban = await _cuentas.AplicarCuentaDeFichaAsync(grupoId, cliente.Valor.SujetoId ?? Guid.Empty, datos.Iban, UsoCuentaBancaria.Cobros, ct).ConfigureAwait(false);
        if (iban.EsFallo)
        {
            return Resultado.Fallo<ClienteDto>(iban.Error);
        }

        var mandato = await AplicarMandatoAsync(_mandatos, cliente.Valor.SujetoId, datos, iban.Valor, ct).ConfigureAwait(false);
        if (mandato.EsFallo)
        {
            return Resultado.Fallo<ClienteDto>(mandato.Error);
        }

        var codigo = Cliente.NormalizarCodigo(datos.Codigo) ?? await _clientes.SiguienteCodigoAsync(grupoId, ct).ConfigureAwait(false);
        if (await _clientes.ExisteCodigoAsync(grupoId, codigo, null, ct).ConfigureAwait(false))
        {
            return Resultado.Fallo<ClienteDto>(Error.Validacion("cliente.codigo_duplicado", $"Ya existe un cliente con el código «{codigo}»."));
        }

        cliente.Valor.EstablecerCodigoExacto(codigo);
        _clientes.Agregar(cliente.Valor);
        await _unidadDeTrabajo.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(ClienteDto.Desde(cliente.Valor, iban.Valor.Iban, mandato.Valor));
    }

    /// <summary>Aplica el mandato de domiciliación escrito en la ficha (referencia y fecha de firma) en la empresa activa.</summary>
    internal static async Task<Resultado<MandatoFicha?>> AplicarMandatoAsync(MandatosSepa? mandatos, Guid? sujetoId, DatosCliente datos, CuentaDeFicha cuenta, CancellationToken ct) =>
        mandatos is null || sujetoId is null
            ? Resultado.Ok<MandatoFicha?>(null)
            : await mandatos.AplicarDeFichaAsync(sujetoId.Value, datos.MandatoReferencia, datos.MandatoFecha, cuenta.Cuenta, cuenta.Cambiada, ct).ConfigureAwait(false);

    /// <summary>
    /// Aplica la parte de la ficha que se valida: condiciones de venta por defecto, observaciones, si es
    /// potencial, régimen de IVA, exclusión del 347 y centros DIR3. Se llama con el domicilio y el NIF-IVA
    /// ya puestos (el régimen depende de ellos). Compartido por el alta, la modificación y la importación.
    /// </summary>
    internal static Resultado AplicarComercialYFiscal(Cliente cliente, DatosCliente datos)
    {
        var condiciones = cliente.EstablecerCondicionesVenta(datos.DescuentoProntoPago, datos.Portes, datos.Incoterm, datos.ObservacionesDocumentos);
        if (condiciones.EsFallo)
        {
            return condiciones;
        }

        var observaciones = cliente.EstablecerObservaciones(datos.Observaciones);
        if (observaciones.EsFallo)
        {
            return observaciones;
        }

        cliente.MarcarPotencial(datos.EsPotencial);
        cliente.EstablecerAlbaranValorado(datos.AlbaranValorado);
        if (cliente.EstablecerFacturacion(datos.AgrupacionFactura, datos.PeriodicidadFactura) is { EsFallo: true } facturacion)
        {
            return facturacion;
        }

        if (cliente.EstablecerAgrupacionAlbaran(datos.AgrupacionAlbaran) is { EsFallo: true } albaranes)
        {
            return albaranes;
        }

        if (cliente.EstablecerDivisa(datos.Divisa) is { EsFallo: true } divisa)
        {
            return divisa;
        }

        if (cliente.EstablecerIdioma(datos.Idioma) is { EsFallo: true } idioma)
        {
            return idioma;
        }

        var dir3 = cliente.EstablecerCentrosDir3(datos.EsAdministracionPublica, datos.Dir3OficinaContable, datos.Dir3OrganoGestor, datos.Dir3UnidadTramitadora);
        if (dir3.EsFallo)
        {
            return dir3;
        }

        if (cliente.EstablecerImpago(datos.EsParticular, datos.EsVinculado, datos.Concurso) is { EsFallo: true } impago)
        {
            return impago;
        }

        var plastico = cliente.EstablecerImpuestoPlastico(datos.InformarPlastico, datos.ExencionPlastico, datos.DeclaracionPlastico);
        return plastico.EsFallo ? plastico : cliente.EstablecerFiscal(datos.RegimenIva, datos.ExcluirModelo347);
    }
}

/// <summary>Caso de uso: actualizar un cliente existente.</summary>
public sealed class ActualizarCliente
{
    private readonly IRepositorioClientes _clientes;
    private readonly IRepositorioCategoriasTercero _categorias;
    private readonly IdentidadTerceros _identidad;
    private readonly CuentasBancariasSujeto _cuentas;
    private readonly IUnidadDeTrabajoTerceros _unidadDeTrabajo;
    private readonly IReloj _reloj;

    private readonly IPermisosUsuario? _permisos;
    private readonly MandatosSepa? _mandatos;

    public ActualizarCliente(IRepositorioClientes clientes, IRepositorioCategoriasTercero categorias, IdentidadTerceros identidad, CuentasBancariasSujeto cuentas,
        IUnidadDeTrabajoTerceros unidadDeTrabajo, IReloj reloj, IPermisosUsuario? permisos = null, MandatosSepa? mandatos = null)
    {
        _clientes = clientes;
        _categorias = categorias;
        _identidad = identidad;
        _cuentas = cuentas;
        _unidadDeTrabajo = unidadDeTrabajo;
        _reloj = reloj;
        _permisos = permisos;
        _mandatos = mandatos;
    }

    public async Task<Resultado<ClienteDto>> EjecutarAsync(Guid clienteId, DatosCliente datos, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(datos);

        var cliente = await _clientes.ObtenerPorIdAsync(clienteId, ct).ConfigureAwait(false);
        if (cliente is null)
        {
            return Resultado.Fallo<ClienteDto>(Error.NoEncontrado("cliente.no_encontrado", "El cliente no existe."));
        }

        var tipoValido = await ValidacionTipoTercero.ComprobarAsync(_categorias, cliente.GrupoId, datos.Tipo, AmbitoCategoria.Cliente, ct, cliente.Tipo).ConfigureAwait(false);
        if (tipoValido.EsFallo)
        {
            return Resultado.Fallo<ClienteDto>(tipoValido.Error);
        }

        var nifAnterior = cliente.NifFiscal;
        var direccion = Direccion.Crear(datos.Calle, datos.CodigoPostal, datos.Poblacion, datos.Provincia, datos.Pais);
        var actualizado = cliente.Actualizar(datos.Nombre, datos.NifFiscal, datos.Email, direccion, datos.PorcentajeIrpfDefecto, _reloj, datos.RecargoEquivalencia, datos.NifIva);
        if (actualizado.EsFallo)
        {
            return Resultado.Fallo<ClienteDto>(actualizado.Error);
        }

        var limite = PermisoRiesgo.CambiarLimite(cliente, datos.LimiteRiesgo, datos.MotivoCambioLimite, _permisos, _reloj);
        if (limite.EsFallo)
        {
            return Resultado.Fallo<ClienteDto>(limite.Error);
        }

        cliente.EstablecerTipo(tipoValido.Valor);
        cliente.EstablecerFormaPagoDefecto(datos.FormaPagoDefectoId);
        cliente.EstablecerActividad(datos.ActividadNegocioId);
        cliente.EstablecerComercial(datos.ComercialId);
        cliente.EstablecerTarifa(datos.TarifaId);
        cliente.EstablecerZonaReparto(datos.ZonaRepartoId);
        cliente.EstablecerTransportistaHabitual(datos.TransportistaHabitualId);
        cliente.EstablecerNombreComercial(datos.NombreComercial);
        if (await AQuienSeFactura.EstablecerAsync(_clientes, cliente, datos.FacturarAId, ct).ConfigureAwait(false) is { } noSeLeFactura)
        {
            return Resultado.Fallo<ClienteDto>(noSeLeFactura);
        }

        var notas = CrearCliente.AplicarComercialYFiscal(cliente, datos);
        if (notas.EsFallo)
        {
            return Resultado.Fallo<ClienteDto>(notas.Error);
        }

        var identidad = await _identidad.AsignarAsync(cliente, esAlta: false, nifAnterior, cliente.NifIva, cliente.Direccion.Pais, ct).ConfigureAwait(false);
        if (identidad.EsFallo)
        {
            return Resultado.Fallo<ClienteDto>(identidad.Error);
        }

        var iban = await _cuentas.AplicarCuentaDeFichaAsync(cliente.GrupoId, cliente.SujetoId ?? Guid.Empty, datos.Iban, UsoCuentaBancaria.Cobros, ct).ConfigureAwait(false);
        if (iban.EsFallo)
        {
            return Resultado.Fallo<ClienteDto>(iban.Error);
        }

        var mandato = await CrearCliente.AplicarMandatoAsync(_mandatos, cliente.SujetoId, datos, iban.Valor, ct).ConfigureAwait(false);
        if (mandato.EsFallo)
        {
            return Resultado.Fallo<ClienteDto>(mandato.Error);
        }

        var codigo = Cliente.NormalizarCodigo(datos.Codigo) ?? cliente.Codigo ?? await _clientes.SiguienteCodigoAsync(cliente.GrupoId, ct).ConfigureAwait(false);
        if (codigo != cliente.Codigo && await _clientes.ExisteCodigoAsync(cliente.GrupoId, codigo, clienteId, ct).ConfigureAwait(false))
        {
            return Resultado.Fallo<ClienteDto>(Error.Validacion("cliente.codigo_duplicado", $"Ya existe un cliente con el código «{codigo}»."));
        }

        cliente.EstablecerCodigoExacto(codigo);
        await _unidadDeTrabajo.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(ClienteDto.Desde(cliente, iban.Valor.Iban, mandato.Valor));
    }
}

/// <summary>
/// A qué cliente se factura lo que se entrega a otro: una central de compras a la que pertenece, la matriz de sus tiendas... Ha de ser un cliente al que
/// se le pueda vender y que se facture a sí mismo: con una cadena no se sabría a quién mirar el riesgo ni el IVA.
/// </summary>
internal static class AQuienSeFactura
{
    public static async Task<Error?> EstablecerAsync(IRepositorioClientes clientes, Cliente cliente, Guid? facturarAId, CancellationToken ct)
    {
        if (facturarAId is not { } id || id == Guid.Empty || id == cliente.Id)
        {
            cliente.EstablecerFacturarA(null);
            return null;
        }

        if (id == cliente.FacturarAId)
        {
            return null; // el que ya tenía se respeta, aunque ahora esté de baja
        }

        var suyos = await clientes.FacturadosAAsync(cliente.GrupoId, cliente.Id, ct).ConfigureAwait(false);
        var otro = await clientes.ObtenerPorIdAsync(id, ct).ConfigureAwait(false);
        var error = otro switch
        {
            null => Error.Validacion("cliente.facturar_a", "No existe el cliente al que se le quiere facturar."),
            { Activo: false } => Error.Validacion("cliente.facturar_a_de_baja", $"«{otro.Nombre}» está dado de baja: no se le puede facturar lo de otro cliente."),
            { EsPotencial: true } => Error.Validacion("cliente.facturar_a_potencial", $"«{otro.Nombre}» es un cliente potencial: no se le puede facturar lo de otro cliente."),
            { FacturarAId: not null } => Error.Validacion("cliente.facturar_a_en_cadena", $"Lo de «{otro.Nombre}» se factura a su vez a otro cliente: elige aquel al que se factura."),
            _ when suyos.Count > 0 => Error.Validacion("cliente.facturar_a_en_cadena",
                $"A este cliente se le factura lo de {(suyos.Count == 1 ? $"«{suyos[0].Nombre}»" : $"{suyos.Count} clientes")}: no puede facturarse lo suyo a otro."),
            _ => null,
        };
        if (error is null)
        {
            cliente.EstablecerFacturarA(id);
        }

        return error;
    }
}

/// <summary>Caso de uso: los clientes cuyas entregas se facturan a uno.</summary>
public sealed class ListarFacturadosACliente
{
    private readonly IConsultaClientes _consulta;

    public ListarFacturadosACliente(IConsultaClientes consulta) => _consulta = consulta;

    public Task<IReadOnlyList<ClienteFacturadoAOtro>> EjecutarAsync(Guid clienteId, CancellationToken ct = default) => _consulta.FacturadosAAsync(clienteId, ct);
}

/// <summary>Caso de uso: listar los clientes de la empresa activa.</summary>
public sealed class ListarClientes
{
    private readonly IConsultaClientes _consulta;

    public ListarClientes(IConsultaClientes consulta) => _consulta = consulta;

    /// <param name="incluirInactivos">También los dados de baja (por defecto solo los de alta).</param>
    public Task<IReadOnlyList<ClienteDto>> EjecutarAsync(Guid grupoId, IReadOnlyCollection<Guid>? actividadesPermitidas = null, bool incluirInactivos = false, CancellationToken ct = default) =>
        _consulta.ListarAsync(grupoId, incluirInactivos, actividadesPermitidas, ct);
}

/// <summary>Caso de uso: buscar clientes con filtros y paginación (en servidor).</summary>
public sealed class BuscarClientes
{
    private readonly IConsultaClientes _consulta;

    public BuscarClientes(IConsultaClientes consulta) => _consulta = consulta;

    public Task<Nucleo.Consultas.PaginaResultado<ClienteDto>> EjecutarAsync(Guid grupoId, FiltroTerceros filtro, Nucleo.Consultas.Paginacion paginacion, CancellationToken ct = default) =>
        _consulta.BuscarAsync(grupoId, filtro, paginacion, ct);
}

/// <summary>Caso de uso: obtener un cliente por su identificador.</summary>
public sealed class ObtenerCliente
{
    private readonly IConsultaClientes _consulta;

    public ObtenerCliente(IConsultaClientes consulta) => _consulta = consulta;

    public async Task<Resultado<ClienteDto>> EjecutarAsync(Guid clienteId, CancellationToken ct = default)
    {
        var cliente = await _consulta.ObtenerAsync(clienteId, ct).ConfigureAwait(false);
        return cliente is null
            ? Resultado.Fallo<ClienteDto>(Error.NoEncontrado("cliente.no_encontrado", "El cliente no existe."))
            : Resultado.Ok(cliente);
    }
}
