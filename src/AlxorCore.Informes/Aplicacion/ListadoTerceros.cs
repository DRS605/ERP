using System.Globalization;
using System.Text;
using AlxorCore.Catalogo.Aplicacion;
using AlxorCore.Documentos.Aplicacion;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Organizacion.Aplicacion.Puertos;
using AlxorCore.Terceros.Aplicacion;
using AlxorCore.Terceros.Dominio;

namespace AlxorCore.Informes.Aplicacion;

// ---------------------------------------------------------------------------
// Listado de terceros (T7e3a): clientes, proveedores o acreedores con sus datos de identificación y contacto,
// filtrados (texto, comercial, zona, tipo, provincia, país, códigos postales, fecha de alta, estado,
// potenciales, tipo de acreedor, bloqueos y email), agrupados y ordenados a elección; en pantalla, en un
// listado imprimible, en el detalle de datos (la ficha completa de cada uno) y en CSV.
// ---------------------------------------------------------------------------

/// <summary>Qué terceros se listan.</summary>
public enum ClaseListadoTerceros
{
    Clientes,
    Proveedores,
    Acreedores,
    ProveedoresYAcreedores,
}

/// <summary>Cómo se agrupa el listado (con el número de terceros de cada grupo).</summary>
public enum AgrupacionListadoTerceros
{
    Ninguna,

    /// <summary>Solo clientes.</summary>
    Comercial,

    /// <summary>Solo clientes.</summary>
    Zona,
    Tipo,
    Provincia,
    Pais,
}

/// <summary>Orden de los terceros dentro de cada grupo.</summary>
public enum OrdenListadoTerceros
{
    Nombre,
    Codigo,
    CodigoPostal,
    Poblacion,
}

/// <summary>De alta, de baja o todos.</summary>
public enum EstadoListadoTerceros
{
    Alta,
    Baja,
    Todos,
}

/// <summary>Qué hacer con los clientes potenciales (aún sin compras).</summary>
public enum PotencialesListado
{
    Incluir,
    Solo,
    Excluir,
}

/// <summary>Filtro por el consentimiento de comunicaciones comerciales: aceptan, sin indicar, rechazan o no las rechazan.</summary>
public enum ComunicacionesListado
{
    Acepta,
    SinIndicar,
    Rechaza,
    NoRechaza,
}

/// <summary>
/// Filtros del listado de terceros. En comercial y zona, <see cref="Guid.Empty"/> pide los que no lo tienen; en
/// tipo, <see cref="SinAsignar"/>. Comercial, zona, sus agrupaciones y los potenciales son solo de clientes; el tipo
/// de acreedor, de los acreedores. <see cref="ConEmail"/>: null = todos, true = con email, false = sin email.
/// <see cref="Comunicaciones"/> filtra por el consentimiento de comunicaciones comerciales.
/// </summary>
public sealed record FiltroListadoTerceros(
    ClaseListadoTerceros Clase = ClaseListadoTerceros.Clientes,
    string? Texto = null,
    Guid? ComercialId = null,
    Guid? ZonaId = null,
    string? Tipo = null,
    string? Provincia = null,
    string? Pais = null,
    string? CodigoPostalDesde = null,
    string? CodigoPostalHasta = null,
    EstadoListadoTerceros Estado = EstadoListadoTerceros.Alta,
    PotencialesListado Potenciales = PotencialesListado.Incluir,
    TipoAcreedor? TipoAcreedor = null,
    DateOnly? AltaDesde = null,
    DateOnly? AltaHasta = null,
    bool SoloBloqueados = false,
    bool? ConEmail = null,
    AgrupacionListadoTerceros Agrupar = AgrupacionListadoTerceros.Ninguna,
    OrdenListadoTerceros Orden = OrdenListadoTerceros.Nombre,
    ComunicacionesListado? Comunicaciones = null)
{
    /// <summary>Valor de tipo que pide los terceros sin tipo.</summary>
    public const string SinAsignar = "sin";

    public bool EsDeClientes => Clase == ClaseListadoTerceros.Clientes;

    /// <summary>Comprueba que los filtros casan con la clase de terceros y que los rangos están en orden.</summary>
    public Resultado Validar()
    {
        if (!EsDeClientes && (ComercialId is not null || ZonaId is not null || Potenciales != PotencialesListado.Incluir
            || Agrupar is AgrupacionListadoTerceros.Comercial or AgrupacionListadoTerceros.Zona))
        {
            return Resultado.Fallo(Error.Validacion("informe.filtro_solo_clientes",
                "El comercial, la zona de reparto y los potenciales solo se aplican a los clientes."));
        }

        if (TipoAcreedor is not null && Clase is not (ClaseListadoTerceros.Acreedores or ClaseListadoTerceros.ProveedoresYAcreedores))
        {
            return Resultado.Fallo(Error.Validacion("informe.filtro_solo_acreedores", "El tipo de acreedor solo se aplica a los acreedores."));
        }

        if (!string.IsNullOrWhiteSpace(CodigoPostalDesde) && !string.IsNullOrWhiteSpace(CodigoPostalHasta)
            && string.CompareOrdinal(CodigoPostalDesde.Trim(), CodigoPostalHasta.Trim()) > 0)
        {
            return Resultado.Fallo(Error.Validacion("informe.rango_invalido", "El código postal inicial es posterior al final."));
        }

        if (AltaDesde is { } desde && AltaHasta is { } hasta && desde > hasta)
        {
            return Resultado.Fallo(Error.Validacion("informe.rango_invalido", "La fecha de alta inicial es posterior a la final."));
        }

        return Resultado.Ok();
    }
}

/// <summary>
/// Un tercero del listado: identificación, domicilio de la ficha, contacto (teléfonos del sujeto, el email
/// que se usa para escribirle y la persona de contacto principal), clasificación, situación y si acepta
/// comunicaciones comerciales (con la fecha en que lo dijo).
/// </summary>
public sealed record LineaListadoTercerosDto(
    Guid Id, Guid? SujetoId, string? Codigo, string Nombre, string? NombreComercial, string? Nif,
    string? Calle, string? CodigoPostal, string? Poblacion, string? Provincia, string? Pais,
    string? Telefono, string? Movil, string? Email, string? Web, string? Contacto,
    Guid? ComercialId, string? Comercial, Guid? ZonaId, string? Zona, string? Tipo, string? FormaPago,
    bool Activo, DateOnly? FechaAlta, DateOnly? FechaBaja, bool Potencial, bool EsAcreedor, TipoAcreedor? TipoAcreedor,
    NivelBloqueo? Bloqueo, string? MotivoBloqueo,
    ComunicacionesComerciales Comunicaciones = ComunicacionesComerciales.SinIndicar, DateOnly? FechaComunicaciones = null)
{
    /// <summary>Domicilio en una línea («Calle, CP Población (Provincia)», y el país si no es España).</summary>
    public string? Domicilio => ConsultarSituacionTerceros.Domicilio(Calle, CodigoPostal, Poblacion, Provincia, Pais);
}

/// <summary>Un grupo del listado, con sus terceros.</summary>
public sealed record GrupoListadoTercerosDto(string Clave, string Nombre, IReadOnlyList<LineaListadoTercerosDto> Terceros);

/// <summary>Cifras del listado: cuántos hay y cuántos tienen email, teléfono, bloqueo, están de baja o son potenciales.</summary>
public sealed record ResumenListadoTercerosDto(int Total, int ConEmail, int ConTelefono, int ConBloqueo, int DeBaja, int Potenciales);

/// <summary>El listado de terceros ya filtrado, ordenado y agrupado.</summary>
public sealed record ListadoTercerosDto(
    ClaseListadoTerceros Clase, string Titulo, DateOnly Fecha, AgrupacionListadoTerceros Agrupacion, OrdenListadoTerceros Orden,
    IReadOnlyList<string> Filtros, IReadOnlyList<GrupoListadoTercerosDto> Grupos, ResumenListadoTercerosDto Resumen);

/// <summary>
/// Lo que el detalle de datos imprime de un tercero además de su línea: la ficha completa (cliente o proveedor),
/// todo su contacto, los nombres de tarifa y transportista, la cuenta bancaria que se usa en la empresa, los días
/// de pago de sus condiciones en ella y los bloqueos y avisos vigentes de su lado.
/// </summary>
public sealed record DetalleTerceroDto(
    LineaListadoTercerosDto Linea, ClienteDto? Cliente, ProveedorDto? Proveedor, ContactabilidadDto? Contacto,
    string? Tarifa, string? Transportista, string? Iban, IReadOnlyList<int> DiasPago, IReadOnlyList<BloqueoTerceroDto> Bloqueos,
    IReadOnlyDictionary<Guid, string> Zonas);

/// <summary>Consulta el listado de terceros de la empresa activa y el detalle de datos de los que salen en él.</summary>
public sealed partial class ConsultarListadoTerceros
{
    private readonly IConsultaClientes _clientes;
    private readonly IConsultaProveedores _proveedores;
    private readonly IConsultaContactabilidad _contacto;
    private readonly IRepositorioComerciales _comerciales;
    private readonly IRepositorioZonasReparto _zonas;
    private readonly IConsultaFormasPago _formasPago;
    private readonly IBloqueosTercero _bloqueos;
    private readonly IRepositorioTransportistas _transportistas;
    private readonly IRepositorioTarifas _tarifas;
    private readonly IConsultaCuentasTerceros _cuentas;
    private readonly IReloj _reloj;
    private readonly ICondicionesTerceros? _condiciones;

    public ConsultarListadoTerceros(
        IConsultaClientes clientes, IConsultaProveedores proveedores, IConsultaContactabilidad contacto,
        IRepositorioComerciales comerciales, IRepositorioZonasReparto zonas, IConsultaFormasPago formasPago, IBloqueosTercero bloqueos,
        IRepositorioTransportistas transportistas, IRepositorioTarifas tarifas, IConsultaCuentasTerceros cuentas, IReloj reloj,
        ICondicionesTerceros? condiciones = null)
    {
        _clientes = clientes;
        _proveedores = proveedores;
        _contacto = contacto;
        _comerciales = comerciales;
        _zonas = zonas;
        _formasPago = formasPago;
        _bloqueos = bloqueos;
        _transportistas = transportistas;
        _tarifas = tarifas;
        _cuentas = cuentas;
        _reloj = reloj;
        _condiciones = condiciones;
    }

    private DateOnly Hoy => DateOnly.FromDateTime(_reloj.AhoraUtc.UtcDateTime);

    /// <summary>
    /// El listado con los filtros indicados. <paramref name="actividadesPermitidas"/> limita los terceros a las
    /// actividades que el usuario puede ver (null = todas), como en las listas de clientes y proveedores.
    /// </summary>
    public async Task<Resultado<ListadoTercerosDto>> EjecutarAsync(Guid empresaId, Guid grupoId, FiltroListadoTerceros filtro,
        IReadOnlyCollection<Guid>? actividadesPermitidas = null, CancellationToken ct = default)
    {
        var datos = await CargarAsync(empresaId, grupoId, filtro, actividadesPermitidas, ct).ConfigureAwait(false);
        return datos.EsFallo ? Resultado.Fallo<ListadoTercerosDto>(datos.Error) : Resultado.Ok(datos.Valor.Listado);
    }

    /// <summary>El listado y, para cada tercero que sale en él, todo lo que imprime su detalle de datos.</summary>
    public async Task<Resultado<(ListadoTercerosDto Listado, IReadOnlyList<DetalleTerceroDto> Detalles)>> DetalleAsync(
        Guid empresaId, Guid grupoId, FiltroListadoTerceros filtro, IReadOnlyCollection<Guid>? actividadesPermitidas = null, CancellationToken ct = default)
    {
        var datos = await CargarAsync(empresaId, grupoId, filtro, actividadesPermitidas, ct).ConfigureAwait(false);
        if (datos.EsFallo)
        {
            return Resultado.Fallo<(ListadoTercerosDto, IReadOnlyList<DetalleTerceroDto>)>(datos.Error);
        }

        var (listado, clientes, proveedores, contactos, condiciones, bloqueos, zonas) = datos.Valor;
        var lineas = listado.Grupos.SelectMany(g => g.Terceros).ToList();
        if (lineas.Count > GenerarPdfFicha.MaximoFichas)
        {
            return Resultado.Fallo<(ListadoTercerosDto, IReadOnlyList<DetalleTerceroDto>)>(Error.Validacion("informe.demasiadas_fichas",
                $"El detalle no puede pasar de {GenerarPdfFicha.MaximoFichas} fichas y el filtro deja {lineas.Count}; acótalo."));
        }

        var tarifas = (await _tarifas.ListarAsync(grupoId, false, ct).ConfigureAwait(false)).ToDictionary(t => t.Id, t => t.Nombre);
        var transportistas = (await _transportistas.ListarAsync(grupoId, false, ct).ConfigureAwait(false)).ToDictionary(t => t.Id, t => t.Nombre);
        var cuentasElegidas = condiciones.Values.Where(c => c.CuentaBancariaSujetoId is not null).Select(c => c.CuentaBancariaSujetoId!.Value).Distinct().ToList();
        var cuentas = await _cuentas.ActivasAsync(cuentasElegidas, ct).ConfigureAwait(false);
        var lado = filtro.EsDeClientes ? AmbitoBloqueo.Venta : AmbitoBloqueo.Compra;

        var detalles = new List<DetalleTerceroDto>();
        foreach (var l in lineas)
        {
            clientes.TryGetValue(l.Id, out var c);
            proveedores.TryGetValue(l.Id, out var p);
            var contacto = l.SujetoId is { } s && contactos.TryGetValue(s, out var ct2) ? ct2 : null;
            condiciones.TryGetValue(l.Id, out var cond);
            var iban = cond?.CuentaBancariaSujetoId is { } cuentaId && cuentas.TryGetValue(cuentaId, out var cuenta) ? cuenta.Iban : c?.Iban ?? p?.Iban;
            var tarifa = c?.TarifaId is { } tarifaId && tarifas.TryGetValue(tarifaId, out var nt) ? nt : null;
            var transportistaId = c?.TransportistaHabitualId ?? p?.TransportistaHabitualId;
            var transportista = transportistaId is { } tid && transportistas.TryGetValue(tid, out var ntr) ? ntr : null;
            var vigentes = l.SujetoId is { } sujeto
                ? bloqueos.Where(b => b.SujetoId == sujeto && (b.Ambito == lado || b.Ambito == AmbitoBloqueo.Todo))
                    .OrderBy(b => b.Nivel).ThenBy(b => b.Proceso).ToList()
                : [];
            detalles.Add(new DetalleTerceroDto(l, c, p, contacto, tarifa, transportista, iban, cond?.DiasPago ?? [], vigentes, zonas));
        }

        return Resultado.Ok<(ListadoTercerosDto, IReadOnlyList<DetalleTerceroDto>)>((listado, detalles));
    }

    private sealed record DatosListado(
        ListadoTercerosDto Listado,
        Dictionary<Guid, ClienteDto> Clientes,
        Dictionary<Guid, ProveedorDto> Proveedores,
        IReadOnlyDictionary<Guid, ContactabilidadDto> Contactos,
        IReadOnlyDictionary<Guid, CondicionesTerceroEnEmpresa> Condiciones,
        IReadOnlyList<BloqueoTerceroDto> Bloqueos,
        Dictionary<Guid, string> Zonas);

    private async Task<Resultado<DatosListado>> CargarAsync(Guid empresaId, Guid grupoId, FiltroListadoTerceros filtro,
        IReadOnlyCollection<Guid>? actividadesPermitidas, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(filtro);
        var valido = filtro.Validar();
        if (valido.EsFallo)
        {
            return Resultado.Fallo<DatosListado>(valido.Error);
        }

        var hoy = Hoy;
        var clientes = new Dictionary<Guid, ClienteDto>();
        var proveedores = new Dictionary<Guid, ProveedorDto>();
        if (filtro.EsDeClientes)
        {
            clientes = (await _clientes.ListarAsync(grupoId, incluirInactivos: true, actividadesPermitidas, ct).ConfigureAwait(false)).ToDictionary(c => c.Id);
        }
        else
        {
            proveedores = (await _proveedores.ListarAsync(grupoId, incluirInactivos: true, actividadesPermitidas, ct).ConfigureAwait(false))
                .Where(p => filtro.Clase switch
                {
                    ClaseListadoTerceros.Proveedores => !p.EsAcreedor,
                    ClaseListadoTerceros.Acreedores => p.EsAcreedor,
                    _ => true,
                })
                .ToDictionary(p => p.Id);
        }

        var comerciales = filtro.EsDeClientes
            ? (await _comerciales.ListarAsync(grupoId, false, ct).ConfigureAwait(false)).ToDictionary(c => c.Id, c => c.Nombre)
            : new Dictionary<Guid, string>();
        var zonas = (await _zonas.ListarAsync(grupoId, false, ct).ConfigureAwait(false)).ToDictionary(z => z.Id, z => z.Nombre);
        var formasPago = (await _formasPago.ListarAsync(empresaId, incluirInactivas: true, ct).ConfigureAwait(false)).ToDictionary(f => f.Id, f => f.Nombre);
        IReadOnlyDictionary<Guid, CondicionesTerceroEnEmpresa> condiciones = _condiciones is null
            ? new Dictionary<Guid, CondicionesTerceroEnEmpresa>()
            : filtro.EsDeClientes
                ? await _condiciones.ClientesAsync(empresaId, clientes.Keys.ToList(), ct).ConfigureAwait(false)
                : await _condiciones.ProveedoresAsync(empresaId, proveedores.Keys.ToList(), ct).ConfigureAwait(false);

        var sujetos = clientes.Values.Select(c => c.SujetoId).Concat(proveedores.Values.Select(p => p.SujetoId))
            .Where(s => s is not null).Select(s => s!.Value).Distinct().ToList();
        var contactos = await _contacto.DeSujetosAsync(sujetos, ct).ConfigureAwait(false);
        IReadOnlyList<BloqueoTerceroDto> bloqueos = sujetos.Count == 0 ? [] : await _bloqueos.VigentesAsync(sujetos, hoy, ct).ConfigureAwait(false);
        var lado = filtro.EsDeClientes ? AmbitoBloqueo.Venta : AmbitoBloqueo.Compra;
        var bloqueoDe = bloqueos
            .Where(b => b.Ambito == lado || b.Ambito == AmbitoBloqueo.Todo)
            .GroupBy(b => b.SujetoId)
            // Si tiene bloqueo y aviso, manda el bloqueo.
            .ToDictionary(g => g.Key, g => g.OrderByDescending(b => b.Nivel == NivelBloqueo.Bloqueo).ThenBy(b => b.Proceso).First());

        var lineas = new List<LineaListadoTercerosDto>();
        foreach (var c in clientes.Values)
        {
            var contacto = c.SujetoId is { } s && contactos.TryGetValue(s, out var cc) ? cc : null;
            var bloqueo = c.SujetoId is { } s2 && bloqueoDe.TryGetValue(s2, out var b) ? b : null;
            lineas.Add(new LineaListadoTercerosDto(
                c.Id, c.SujetoId, Vacio(c.Codigo), c.Nombre, Vacio(c.NombreComercial), Vacio(c.NifFiscal),
                Vacio(c.Calle), Vacio(c.CodigoPostal), Vacio(c.Poblacion), Vacio(c.Provincia), Vacio(c.Pais),
                Vacio(contacto?.Telefono), Vacio(contacto?.Movil), EmailPrincipal(c.Email, contacto), Vacio(contacto?.Web), ContactoPrincipal(contacto),
                c.ComercialId, c.ComercialId is { } comercialId && comerciales.TryGetValue(comercialId, out var nc) ? nc : null,
                c.ZonaRepartoId, c.ZonaRepartoId is { } zonaId && zonas.TryGetValue(zonaId, out var nz) ? nz : null,
                Vacio(c.Tipo), NombreFormaPago(condiciones, formasPago, c.Id, c.FormaPagoDefectoId),
                c.Activo, Fecha(c.CreadoEn), Fecha(c.FechaBaja), c.EsPotencial, false, null,
                bloqueo?.Nivel, bloqueo?.Motivo,
                contacto?.Comunicaciones.Estado ?? ComunicacionesComerciales.SinIndicar, contacto?.Comunicaciones.Fecha));
        }

        foreach (var p in proveedores.Values)
        {
            var contacto = p.SujetoId is { } s && contactos.TryGetValue(s, out var cc) ? cc : null;
            var bloqueo = p.SujetoId is { } s2 && bloqueoDe.TryGetValue(s2, out var b) ? b : null;
            lineas.Add(new LineaListadoTercerosDto(
                p.Id, p.SujetoId, Vacio(p.Codigo), p.Nombre, Vacio(p.NombreComercial), Vacio(p.NifFiscal),
                Vacio(p.Calle), Vacio(p.CodigoPostal), Vacio(p.Poblacion), Vacio(p.Provincia), Vacio(p.Pais),
                Vacio(contacto?.Telefono), Vacio(contacto?.Movil), EmailPrincipal(p.Email, contacto), Vacio(contacto?.Web), ContactoPrincipal(contacto),
                null, null, null, null, Vacio(p.Tipo), NombreFormaPago(condiciones, formasPago, p.Id, p.FormaPagoDefectoId),
                p.Activo, Fecha(p.CreadoEn), Fecha(p.FechaBaja), false, p.EsAcreedor, p.TipoAcreedor,
                bloqueo?.Nivel, bloqueo?.Motivo,
                contacto?.Comunicaciones.Estado ?? ComunicacionesComerciales.SinIndicar, contacto?.Comunicaciones.Fecha));
        }

        var listado = Componer(lineas, filtro, hoy, DescribirFiltros(filtro, comerciales, zonas));
        return Resultado.Ok(new DatosListado(listado, clientes, proveedores, contactos, condiciones, bloqueos, zonas));
    }

    /// <summary>Filtra, ordena y agrupa los terceros, con las cifras de lo que queda.</summary>
    public static ListadoTercerosDto Componer(IEnumerable<LineaListadoTercerosDto> lineas, FiltroListadoTerceros filtro, DateOnly fecha, IReadOnlyList<string>? filtros = null)
    {
        ArgumentNullException.ThrowIfNull(lineas);
        ArgumentNullException.ThrowIfNull(filtro);
        var filtradas = Ordenar(lineas.Where(l => Cumple(l, filtro)), filtro.Orden).ToList();
        return new ListadoTercerosDto(filtro.Clase, Titulo(filtro.Clase), fecha, filtro.Agrupar, filtro.Orden, filtros ?? [],
            Agrupar(filtradas, filtro.Agrupar, filtro.Clase), Resumir(filtradas));
    }

    /// <summary>¿Entra el tercero con estos filtros?</summary>
    public static bool Cumple(LineaListadoTercerosDto l, FiltroListadoTerceros f)
    {
        ArgumentNullException.ThrowIfNull(l);
        ArgumentNullException.ThrowIfNull(f);
        return f.Estado switch
        {
            EstadoListadoTerceros.Alta => l.Activo,
            EstadoListadoTerceros.Baja => !l.Activo,
            _ => true,
        }
            && CumpleTexto(l, f.Texto)
            && (f.ComercialId is not { } comercial || (comercial == Guid.Empty ? l.ComercialId is null : l.ComercialId == comercial))
            && (f.ZonaId is not { } zona || (zona == Guid.Empty ? l.ZonaId is null : l.ZonaId == zona))
            && (string.IsNullOrWhiteSpace(f.Tipo)
                || (string.Equals(f.Tipo.Trim(), FiltroListadoTerceros.SinAsignar, StringComparison.OrdinalIgnoreCase)
                    ? l.Tipo is null : string.Equals(l.Tipo, f.Tipo.Trim(), StringComparison.OrdinalIgnoreCase)))
            && (string.IsNullOrWhiteSpace(f.Provincia) || MismaProvincia(l.Provincia, f.Provincia))
            && (string.IsNullOrWhiteSpace(f.Pais) || string.Equals(l.Pais ?? "ES", f.Pais.Trim(), StringComparison.OrdinalIgnoreCase))
            && (string.IsNullOrWhiteSpace(f.CodigoPostalDesde) || (l.CodigoPostal is { } cpd && string.CompareOrdinal(cpd, f.CodigoPostalDesde.Trim()) >= 0))
            && (string.IsNullOrWhiteSpace(f.CodigoPostalHasta) || (l.CodigoPostal is { } cph && string.CompareOrdinal(cph, f.CodigoPostalHasta.Trim()) <= 0))
            && f.Potenciales switch
            {
                PotencialesListado.Solo => l.Potencial,
                PotencialesListado.Excluir => !l.Potencial,
                _ => true,
            }
            && (f.TipoAcreedor is not { } tipoAcreedor || l.TipoAcreedor == tipoAcreedor)
            && (f.AltaDesde is not { } desde || l.FechaAlta >= desde)
            && (f.AltaHasta is not { } hasta || l.FechaAlta <= hasta)
            && (!f.SoloBloqueados || l.Bloqueo is not null)
            && (f.ConEmail is not { } conEmail || (l.Email is not null) == conEmail)
            && (f.Comunicaciones is not { } comunicaciones || comunicaciones switch
            {
                ComunicacionesListado.Acepta => l.Comunicaciones == ComunicacionesComerciales.Acepta,
                ComunicacionesListado.SinIndicar => l.Comunicaciones == ComunicacionesComerciales.SinIndicar,
                ComunicacionesListado.Rechaza => l.Comunicaciones == ComunicacionesComerciales.Rechaza,
                _ => l.Comunicaciones != ComunicacionesComerciales.Rechaza,
            });
    }

    /// <summary>
    /// ¿Es la misma provincia? Sin distinguir mayúsculas y con el nombre en cualquiera de sus lenguas:
    /// «Valencia» es «Valencia/València» y «Alicante» es «Alicante/Alacant».
    /// </summary>
    public static bool MismaProvincia(string? provincia, string? buscada)
    {
        if (string.IsNullOrWhiteSpace(provincia) || string.IsNullOrWhiteSpace(buscada))
        {
            return false;
        }

        static string[] Nombres(string p) => p.Split('/', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var buscadas = Nombres(buscada);
        return Nombres(provincia).Any(n => buscadas.Contains(n, StringComparer.OrdinalIgnoreCase));
    }

    private static bool CumpleTexto(LineaListadoTercerosDto l, string? texto)
    {
        if (string.IsNullOrWhiteSpace(texto))
        {
            return true;
        }

        var t = texto.Trim();
        return new[] { l.Nombre, l.NombreComercial, l.Codigo, l.Nif, l.Poblacion, l.Email }
            .Any(v => v is not null && v.Contains(t, StringComparison.OrdinalIgnoreCase));
    }

    private static IEnumerable<LineaListadoTercerosDto> Ordenar(IEnumerable<LineaListadoTercerosDto> lineas, OrdenListadoTerceros orden) => orden switch
    {
        OrdenListadoTerceros.Codigo => lineas.OrderBy(l => CodigoOrdenable(l.Codigo), StringComparer.Ordinal).ThenBy(l => l.Nombre, StringComparer.OrdinalIgnoreCase),
        OrdenListadoTerceros.CodigoPostal => lineas.OrderBy(l => l.CodigoPostal is null).ThenBy(l => l.CodigoPostal, StringComparer.Ordinal)
            .ThenBy(l => l.Nombre, StringComparer.OrdinalIgnoreCase),
        OrdenListadoTerceros.Poblacion => lineas.OrderBy(l => l.Poblacion is null).ThenBy(l => l.Poblacion, StringComparer.OrdinalIgnoreCase)
            .ThenBy(l => l.Nombre, StringComparer.OrdinalIgnoreCase),
        _ => lineas.OrderBy(l => l.Nombre, StringComparer.OrdinalIgnoreCase).ThenBy(l => CodigoOrdenable(l.Codigo), StringComparer.Ordinal),
    };

    /// <summary>Los códigos numéricos ordenan como números («2» antes que «10»); los demás, como texto, detrás.</summary>
    private static string CodigoOrdenable(string? codigo) =>
        string.IsNullOrWhiteSpace(codigo) ? "~"
        : long.TryParse(codigo, NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n.ToString("D20", CultureInfo.InvariantCulture)
        : "~" + codigo.ToUpperInvariant();

    private static List<GrupoListadoTercerosDto> Agrupar(List<LineaListadoTercerosDto> lineas, AgrupacionListadoTerceros agrupar, ClaseListadoTerceros clase)
    {
        if (agrupar == AgrupacionListadoTerceros.Ninguna)
        {
            return [new GrupoListadoTercerosDto("todos", $"Todos los {Plural(clase)}", lineas)];
        }

        (string Clave, string Nombre, int Orden) Grupo(LineaListadoTercerosDto l) => agrupar switch
        {
            AgrupacionListadoTerceros.Comercial => l.ComercialId is { } id ? (id.ToString(), l.Comercial ?? "Comercial sin nombre", 0) : ("sin", "Sin comercial", 1),
            AgrupacionListadoTerceros.Zona => l.ZonaId is { } id ? (id.ToString(), l.Zona ?? "Zona sin nombre", 0) : ("sin", "Sin zona", 1),
            AgrupacionListadoTerceros.Tipo => l.Tipo is { } t ? (t.ToUpperInvariant(), t, 0) : ("sin", "Sin tipo", 1),
            // Por su nombre oficial: «Valencia» y «Valencia/València» son el mismo grupo.
            AgrupacionListadoTerceros.Provincia => CodigosPostales.NombreOficial(l.Provincia) is { } p ? (p.ToUpperInvariant(), p, 0) : ("sin", "Sin provincia", 1),
            _ => (Pais(l.Pais), CuentaIban.NombrePais(Pais(l.Pais)), Pais(l.Pais) == "ES" ? 0 : 1),
        };

        return lineas
            .GroupBy(l => Grupo(l).Clave)
            .Select(g => (Info: Grupo(g.First()), Lineas: g.ToList()))
            .OrderBy(g => g.Info.Orden)
            .ThenBy(g => g.Info.Nombre, StringComparer.OrdinalIgnoreCase)
            .Select(g => new GrupoListadoTercerosDto(g.Info.Clave, g.Info.Nombre, g.Lineas))
            .ToList();
    }

    private static string Pais(string? pais) => string.IsNullOrWhiteSpace(pais) ? "ES" : pais.Trim().ToUpperInvariant();

    /// <summary>Cifras de un conjunto de terceros.</summary>
    public static ResumenListadoTercerosDto Resumir(IReadOnlyCollection<LineaListadoTercerosDto> l)
    {
        ArgumentNullException.ThrowIfNull(l);
        return new ResumenListadoTercerosDto(
            l.Count, l.Count(x => x.Email is not null), l.Count(x => x.Telefono is not null || x.Movil is not null),
            l.Count(x => x.Bloqueo is not null), l.Count(x => !x.Activo), l.Count(x => x.Potencial));
    }

    /// <summary>Título del listado según la clase: «Listado de clientes», «Listado de proveedores y acreedores»…</summary>
    public static string Titulo(ClaseListadoTerceros clase) => $"Listado de {Plural(clase)}";

    /// <summary>Los terceros de la clase en plural y en minúsculas.</summary>
    public static string Plural(ClaseListadoTerceros clase) => clase switch
    {
        ClaseListadoTerceros.Proveedores => "proveedores",
        ClaseListadoTerceros.Acreedores => "acreedores",
        ClaseListadoTerceros.ProveedoresYAcreedores => "proveedores y acreedores",
        _ => "clientes",
    };

    /// <summary>
    /// El email al que se escribe al tercero: el primero de uso general; si no hay, el de su ficha; si no, el
    /// primero de cualquier otro uso y, por último, el de la persona de contacto principal.
    /// </summary>
    public static string? EmailPrincipal(string? emailFicha, ContactabilidadDto? contacto)
    {
        var general = contacto?.Emails.FirstOrDefault(e => e.Uso == UsoCorreo.General)?.Email;
        var otro = contacto is { Emails.Count: > 0 } ? contacto.Emails[0].Email : null;
        var persona = contacto?.Contactos.FirstOrDefault(c => c.Principal && !string.IsNullOrWhiteSpace(c.Email))?.Email;
        return Vacio(general) ?? Vacio(emailFicha) ?? Vacio(otro) ?? Vacio(persona);
    }

    /// <summary>La persona de contacto principal (o la primera), con su cargo si lo tiene.</summary>
    public static string? ContactoPrincipal(ContactabilidadDto? contacto)
    {
        var c = contacto?.Contactos.FirstOrDefault(x => x.Principal) ?? (contacto is { Contactos.Count: > 0 } ? contacto.Contactos[0] : null);
        return c is null ? null : string.IsNullOrWhiteSpace(c.Cargo) ? c.Nombre : $"{c.Nombre} ({c.Cargo.Trim()})";
    }

    private static string? NombreFormaPago(IReadOnlyDictionary<Guid, CondicionesTerceroEnEmpresa> condiciones, Dictionary<Guid, string> formasPago, Guid id, Guid? habitual)
    {
        // La de sus condiciones en la empresa manda sobre la habitual de la ficha.
        var elegida = (condiciones.TryGetValue(id, out var c) ? c.FormaPagoId : null) ?? habitual;
        return elegida is { } fp && formasPago.TryGetValue(fp, out var nombre) ? nombre : null;
    }

    private static DateOnly? Fecha(DateTimeOffset? momento) => momento is { } m ? DateOnly.FromDateTime(m.UtcDateTime) : null;

    private static List<string> DescribirFiltros(FiltroListadoTerceros f, Dictionary<Guid, string> comerciales, Dictionary<Guid, string> zonas)
    {
        var d = new List<string>();
        if (!string.IsNullOrWhiteSpace(f.Texto))
        {
            d.Add($"Con «{f.Texto.Trim()}»");
        }

        if (f.ComercialId is { } comercial)
        {
            d.Add(comercial == Guid.Empty ? "Sin comercial" : $"Comercial: {(comerciales.TryGetValue(comercial, out var n) ? n : "desconocido")}");
        }

        if (f.ZonaId is { } zona)
        {
            d.Add(zona == Guid.Empty ? "Sin zona" : $"Zona: {(zonas.TryGetValue(zona, out var n) ? n : "desconocida")}");
        }

        if (!string.IsNullOrWhiteSpace(f.Tipo))
        {
            d.Add(string.Equals(f.Tipo.Trim(), FiltroListadoTerceros.SinAsignar, StringComparison.OrdinalIgnoreCase) ? "Sin tipo" : $"Tipo: {f.Tipo.Trim()}");
        }

        if (f.TipoAcreedor is { } tipoAcreedor)
        {
            d.Add($"Acreedores de {TiposAcreedor.Describir(tipoAcreedor).Nombre.ToLowerInvariant()}");
        }

        if (!string.IsNullOrWhiteSpace(f.Provincia))
        {
            d.Add($"Provincia: {f.Provincia.Trim()}");
        }

        if (!string.IsNullOrWhiteSpace(f.Pais))
        {
            d.Add($"País: {CuentaIban.NombrePais(f.Pais.Trim().ToUpperInvariant())}");
        }

        var desde = Vacio(f.CodigoPostalDesde);
        var hasta = Vacio(f.CodigoPostalHasta);
        if (desde is not null || hasta is not null)
        {
            d.Add(desde is not null && hasta is not null ? $"C. P. {desde} a {hasta}" : desde is not null ? $"C. P. desde {desde}" : $"C. P. hasta {hasta}");
        }

        if (f.AltaDesde is not null || f.AltaHasta is not null)
        {
            d.Add(f.AltaDesde is { } ad && f.AltaHasta is { } ah ? $"Alta del {ad:dd/MM/yyyy} al {ah:dd/MM/yyyy}"
                : f.AltaDesde is { } ad2 ? $"Alta desde el {ad2:dd/MM/yyyy}" : $"Alta hasta el {f.AltaHasta:dd/MM/yyyy}");
        }

        if (f.Estado == EstadoListadoTerceros.Baja)
        {
            d.Add("De baja");
        }
        else if (f.Estado == EstadoListadoTerceros.Todos)
        {
            d.Add("Incluye bajas");
        }

        if (f.Potenciales == PotencialesListado.Solo)
        {
            d.Add("Solo potenciales");
        }
        else if (f.Potenciales == PotencialesListado.Excluir)
        {
            d.Add("Sin potenciales");
        }

        if (f.SoloBloqueados)
        {
            d.Add(f.EsDeClientes ? "Con bloqueo o aviso de ventas" : "Con bloqueo o aviso de compras");
        }

        if (f.ConEmail is { } conEmail)
        {
            d.Add(conEmail ? "Con email" : "Sin email");
        }

        if (f.Comunicaciones is { } comunicaciones)
        {
            d.Add(DescribirComunicaciones(comunicaciones));
        }

        return d;
    }

    /// <summary>Cómo se lee el filtro de comunicaciones comerciales en el impreso.</summary>
    public static string DescribirComunicaciones(ComunicacionesListado filtro) => filtro switch
    {
        ComunicacionesListado.Acepta => "Aceptan comunicaciones comerciales",
        ComunicacionesListado.SinIndicar => "Comunicaciones comerciales sin indicar",
        ComunicacionesListado.Rechaza => "No aceptan comunicaciones comerciales",
        _ => "Sin los que no aceptan comunicaciones comerciales",
    };

    /// <summary>El consentimiento en pocas palabras: «Acepta», «No acepta» o «Sin indicar».</summary>
    public static string NombreComunicaciones(ComunicacionesComerciales estado) => estado switch
    {
        ComunicacionesComerciales.Acepta => "Acepta",
        ComunicacionesComerciales.Rechaza => "No acepta",
        _ => "Sin indicar",
    };

    private static string? Vacio(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}
