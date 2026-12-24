using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Consultas;
using AlxorCore.Terceros.Dominio;

namespace AlxorCore.Terceros.Aplicacion;

/// <summary>
/// Filtros de búsqueda de terceros (clientes o proveedores) en servidor. <paramref name="Texto"/>
/// busca en el nombre, el NIF y el correo. <paramref name="ActividadesPermitidas"/> restringe el
/// resultado a las actividades de negocio que el usuario puede ver en la pantalla (más los terceros
/// sin actividad, visibles siempre); <c>null</c> = sin restricción por actividad (ve todas).
/// </summary>
/// <summary>
/// Filtro de búsqueda de terceros. <paramref name="EsAcreedor"/> y <paramref name="TipoAcreedor"/> solo se aplican a
/// proveedores: true = solo acreedores, false = solo proveedores de la actividad; el tipo deja los acreedores de ese tipo.
/// </summary>
public sealed record FiltroTerceros(string? Texto = null, bool IncluirInactivos = false, IReadOnlyCollection<Guid>? ActividadesPermitidas = null,
    bool? EsAcreedor = null, Dominio.TipoAcreedor? TipoAcreedor = null);

/// <summary>Vista de un cliente.</summary>
public sealed record ClienteDto(
    Guid Id,
    string Nombre,
    string? Codigo,
    string? NifFiscal,
    string? Email,
    string Calle,
    string CodigoPostal,
    string Poblacion,
    string Provincia,
    string Pais,
    decimal PorcentajeIrpfDefecto,
    bool Activo,
    bool RecargoEquivalencia,
    string? Iban,
    string? MandatoReferencia,
    DateOnly? MandatoFecha,
    string? NifIva,
    string? Tipo,
    Guid? FormaPagoDefectoId,
    decimal? LimiteRiesgo,
    bool EsAdministracionPublica = false,
    string? Dir3OficinaContable = null,
    string? Dir3OrganoGestor = null,
    string? Dir3UnidadTramitadora = null,
    Guid? ActividadNegocioId = null,
    Guid? ComercialId = null,
    Guid? TarifaId = null,
    Guid? ZonaRepartoId = null,
    Guid? TransportistaHabitualId = null,
    Guid? SujetoId = null,
    string? NombreComercial = null,
    DateTimeOffset? CreadoEn = null,
    DateTimeOffset? ActualizadoEn = null,
    bool EsPotencial = false,
    string? Observaciones = null,
    string? ObservacionesDocumentos = null,
    decimal DescuentoProntoPago = 0m,
    CondicionPortes Portes = CondicionPortes.NoAplica,
    string? Incoterm = null,
    RegimenIvaCliente RegimenIva = RegimenIvaCliente.General,
    bool ExcluirModelo347 = false,
    DateTimeOffset? FechaBaja = null,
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
    ConcursoCliente? Concurso = null)
{
    /// <summary>Cómo se llama el cliente al que se factura lo suyo. Null = a él mismo.</summary>
    public string? FacturarANombre { get; init; }

    /// <summary>El número con el que se le identifica en sus documentos: su NIF o, si está en otro Estado de la Unión, su NIF-IVA.</summary>
    public string? NifEnDocumentos() => IdentificacionDocumento.Elegir(NifFiscal, NifIva, Pais, RegimenIva == RegimenIvaCliente.Intracomunitario);

    /// <summary>¿Tiene los tres centros DIR3 necesarios para enviar la Facturae por FACe?</summary>
    public bool CentrosDir3Completos =>
        EsAdministracionPublica
        && !string.IsNullOrWhiteSpace(Dir3OficinaContable)
        && !string.IsNullOrWhiteSpace(Dir3OrganoGestor)
        && !string.IsNullOrWhiteSpace(Dir3UnidadTramitadora);

    /// <summary>
    /// Vista del cliente; <paramref name="iban"/> es el de su cuenta predeterminada para cobros (está en el
    /// sujeto) y <paramref name="mandato"/>, su mandato SEPA en la empresa activa (están en Bancos).
    /// </summary>
    public static ClienteDto Desde(Cliente c, string? iban = null, MandatoFicha? mandato = null) => new(
        c.Id, c.Nombre, c.Codigo, c.NifFiscal, c.Email,
        c.Direccion.Calle, c.Direccion.CodigoPostal, c.Direccion.Poblacion, c.Direccion.Provincia, c.Direccion.Pais,
        c.PorcentajeIrpfDefecto, c.Activo, c.RecargoEquivalencia, iban, mandato?.Referencia, mandato?.FechaFirma, c.NifIva, c.Tipo, c.FormaPagoDefectoId, c.LimiteRiesgo,
        c.EsAdministracionPublica, c.Dir3OficinaContable, c.Dir3OrganoGestor, c.Dir3UnidadTramitadora, c.ActividadNegocioId, c.ComercialId, c.TarifaId, c.ZonaRepartoId, c.TransportistaHabitualId, c.SujetoId,
        c.NombreComercial, c.CreadoEn, c.ActualizadoEn,
        c.EsPotencial, c.Observaciones, c.ObservacionesDocumentos, c.DescuentoProntoPago, c.Portes, c.Incoterm,
        c.RegimenIva, c.ExcluirModelo347, c.FechaBaja, c.InformarPlastico, c.ExencionPlastico, c.DeclaracionPlastico, c.AlbaranValorado,
        c.AgrupacionFactura, c.PeriodicidadFactura, c.AgrupacionAlbaran, c.FacturarAId, c.Divisa, c.Idioma, c.EsParticular, c.EsVinculado, c.Concurso);
}

/// <summary>Repositorio de clientes (escritura).</summary>
public interface IRepositorioClientes
{
    Task<Cliente?> ObtenerPorIdAsync(Guid id, CancellationToken ct = default);

    void Agregar(Cliente cliente);

    /// <summary>Quita el cliente (solo uno sin uso: ver <see cref="BajasTerceros"/>).</summary>
    void Eliminar(Cliente cliente);

    /// <summary>Siguiente código de cliente libre del grupo (máximo numérico + 1; «1» si no hay ninguno).</summary>
    Task<string> SiguienteCodigoAsync(Guid grupoId, CancellationToken ct = default);

    /// <summary>El código que se daría ahora, para enseñarlo en una ficha nueva: no espera turno ni lo guarda para nadie.</summary>
    Task<string> CodigoPropuestoAsync(Guid grupoId, CancellationToken ct = default);

    /// <summary>¿Ya existe ese código de cliente en el grupo (excluyendo opcionalmente un cliente)?</summary>
    Task<bool> ExisteCodigoAsync(Guid grupoId, string codigo, Guid? exceptoId, CancellationToken ct = default);

    /// <summary>Los clientes cuyas entregas se facturan a este, por su nombre. Espera su turno: nadie más cambia a quién se factura mientras tanto.</summary>
    Task<IReadOnlyList<Cliente>> FacturadosAAsync(Guid grupoId, Guid clienteId, CancellationToken ct = default);

    /// <summary>Los clientes a los que se refiere alguna de esas referencias, por su código o su NIF.</summary>
    Task<IReadOnlyList<Cliente>> PorCodigoONifAsync(Guid grupoId, IReadOnlyCollection<ReferenciaACliente> referencias, CancellationToken ct = default);
}

/// <summary>Un cliente cuyas entregas se facturan a otro.</summary>
public sealed record ClienteFacturadoAOtro(Guid Id, string? Codigo, string Nombre, string? Poblacion, bool Activo);

/// <summary>Consultas de lectura de clientes (las usan la propia API y otros módulos como Facturación).</summary>
public interface IConsultaClientes
{
    Task<ClienteDto?> ObtenerAsync(Guid clienteId, CancellationToken ct = default);

    Task<IReadOnlyList<ClienteDto>> ListarAsync(Guid grupoId, bool incluirInactivos = false, IReadOnlyCollection<Guid>? actividadesPermitidas = null, CancellationToken ct = default);

    /// <summary>El nombre de esos clientes, también si están de baja.</summary>
    async Task<IReadOnlyDictionary<Guid, string>> NombresAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(ids);
        var nombres = new Dictionary<Guid, string>();
        foreach (var id in ids)
        {
            if (await ObtenerAsync(id, ct).ConfigureAwait(false) is { } cliente)
            {
                nombres[id] = cliente.Nombre;
            }
        }

        return nombres;
    }

    /// <summary>Los clientes cuyas entregas se facturan a este, también los que ya están de baja.</summary>
    Task<IReadOnlyList<ClienteFacturadoAOtro>> FacturadosAAsync(Guid clienteId, CancellationToken ct = default);

    /// <summary>Búsqueda paginada y filtrada de clientes (el filtrado ocurre en la base de datos).</summary>
    Task<PaginaResultado<ClienteDto>> BuscarAsync(Guid grupoId, FiltroTerceros filtro, Paginacion paginacion, CancellationToken ct = default);
}

/// <summary>Unidad de trabajo del módulo Terceros.</summary>
public interface IUnidadDeTrabajoTerceros : IUnidadDeTrabajo;
