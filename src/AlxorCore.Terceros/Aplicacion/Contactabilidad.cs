using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Terceros.Dominio;

namespace AlxorCore.Terceros.Aplicacion;

// ---- DTOs ----

public sealed record DireccionSujetoDto(Guid Id, Guid SujetoId, UsoDireccion Uso, string? Nombre,
    string Calle, string CodigoPostal, string Poblacion, string Provincia, string Pais, bool Predeterminada,
    string? Contacto = null, string? Telefono = null, string? Observaciones = null, string Resumen = "", Guid? ZonaRepartoId = null)
{
    public static DireccionSujetoDto Desde(DireccionSujeto d) => new(d.Id, d.SujetoId, d.Uso, d.Nombre,
        d.Direccion.Calle, d.Direccion.CodigoPostal, d.Direccion.Poblacion, d.Direccion.Provincia, d.Direccion.Pais, d.Predeterminada,
        d.Contacto, d.Telefono, d.Observaciones, d.Resumen(), d.ZonaRepartoId);
}

public sealed record ContactoSujetoDto(Guid Id, Guid SujetoId, string Nombre, string? Cargo, string? Telefono, string? Movil, string? Email, bool Principal,
    string? Departamento = null, string? Notas = null)
{
    public static ContactoSujetoDto Desde(ContactoSujeto c) => new(c.Id, c.SujetoId, c.Nombre, c.Cargo, c.Telefono, c.Movil, c.Email, c.Principal, c.Departamento, c.Notas);
}

public sealed record EmailSujetoDto(Guid Id, Guid SujetoId, string Email, UsoCorreo Uso, string? Descripcion)
{
    public static EmailSujetoDto Desde(EmailSujeto e) => new(e.Id, e.SujetoId, e.Email, e.Uso, e.Descripcion);
}

/// <summary>
/// Consentimiento de comunicaciones comerciales (art. 21 LSSI): si las acepta, las rechaza o no consta, desde
/// qué fecha y cómo consta. Al guardar, sin fecha se toma la de hoy si cambia la decisión.
/// </summary>
public sealed record ConsentimientoComunicaciones(ComunicacionesComerciales Estado, DateOnly? Fecha = null, string? Origen = null)
{
    public static ConsentimientoComunicaciones De(Sujeto s)
    {
        ArgumentNullException.ThrowIfNull(s);
        return new(s.Comunicaciones, s.FechaComunicaciones, s.OrigenComunicaciones);
    }

    /// <summary>Cómo se muestra: «Acepta desde el 12/03/2025 (Formulario web)», «No acepta…» o «Sin indicar».</summary>
    public string Describir()
    {
        var que = Estado switch
        {
            ComunicacionesComerciales.Acepta => "Acepta",
            ComunicacionesComerciales.Rechaza => "No acepta",
            _ => "Sin indicar",
        };
        if (Estado == ComunicacionesComerciales.SinIndicar)
        {
            return que;
        }

        var fecha = Fecha is { } f ? $" desde el {f.ToString("dd/MM/yyyy", System.Globalization.CultureInfo.InvariantCulture)}" : string.Empty;
        return string.IsNullOrWhiteSpace(Origen) ? que + fecha : $"{que}{fecha} ({Origen.Trim()})";
    }
}

/// <summary>
/// Todo el contacto de un sujeto, común a sus fichas: teléfonos y web, emails por uso, personas de
/// contacto, direcciones y el consentimiento de comunicaciones comerciales. <see cref="Fichas"/> son las
/// fichas que lo comparten (para avisar al editar).
/// </summary>
public sealed record ContactabilidadDto(
    Guid SujetoId,
    string? Telefono,
    string? Movil,
    string? Fax,
    string? Web,
    IReadOnlyList<EmailSujetoDto> Emails,
    IReadOnlyList<ContactoSujetoDto> Contactos,
    IReadOnlyList<DireccionSujetoDto> Direcciones,
    IReadOnlyList<RolSujetoDto> Fichas,
    ConsentimientoComunicaciones Comunicaciones);

// ---- Datos de entrada ----

/// <summary>
/// Datos de una dirección. <see cref="Id"/> solo cuenta al guardar el bloque completo (identifica la que se
/// modifica). <see cref="ZonaRepartoId"/>, la ruta de reparto, solo en las de envío.
/// </summary>
public sealed record DatosDireccionSujeto(UsoDireccion Uso, string? Nombre, string? Calle, string? CodigoPostal, string? Poblacion, string? Provincia, string? Pais,
    bool Predeterminada = false, string? Contacto = null, string? Telefono = null, string? Observaciones = null, Guid? Id = null, Guid? ZonaRepartoId = null);

/// <summary>Datos de una persona de contacto. <see cref="Id"/> solo cuenta al guardar el bloque completo.</summary>
public sealed record DatosContactoSujeto(string? Nombre, string? Cargo = null, string? Telefono = null, string? Movil = null, string? Email = null, bool Principal = false,
    string? Departamento = null, string? Notas = null, Guid? Id = null);

/// <summary>Datos de un email con su uso. <see cref="Id"/> solo cuenta al guardar el bloque completo.</summary>
public sealed record DatosEmailSujeto(string? Email, UsoCorreo Uso = UsoCorreo.General, string? Descripcion = null, Guid? Id = null);

/// <summary>
/// Bloque completo de contacto de un sujeto para guardarlo de una vez (pestañas Contacto, Personas y
/// Direcciones de la ficha). Teléfonos y web se sustituyen siempre. Cada lista es el estado final: los
/// elementos con <c>Id</c> se modifican, los que no lo traen se crean y los que faltan se eliminan. Una
/// lista nula se deja como está, y también el consentimiento de comunicaciones si llega nulo.
/// </summary>
public sealed record DatosContactabilidad(
    string? Telefono,
    string? Movil,
    string? Fax,
    string? Web,
    IReadOnlyList<DatosEmailSujeto>? Emails = null,
    IReadOnlyList<DatosContactoSujeto>? Contactos = null,
    IReadOnlyList<DatosDireccionSujeto>? Direcciones = null,
    ConsentimientoComunicaciones? Comunicaciones = null);

// ---- Repositorio ----

/// <summary>Repositorio de las colecciones 1:N de un sujeto (direcciones, contactos, emails, cuentas bancarias).</summary>
public interface IRepositorioContactabilidad
{
    Task<IReadOnlyList<DireccionSujeto>> DireccionesAsync(Guid sujetoId, CancellationToken ct = default);
    Task<DireccionSujeto?> DireccionAsync(Guid id, CancellationToken ct = default);
    void AgregarDireccion(DireccionSujeto d);
    void EliminarDireccion(DireccionSujeto d);

    Task<IReadOnlyList<ContactoSujeto>> ContactosAsync(Guid sujetoId, CancellationToken ct = default);
    Task<ContactoSujeto?> ContactoAsync(Guid id, CancellationToken ct = default);
    void AgregarContacto(ContactoSujeto c);
    void EliminarContacto(ContactoSujeto c);

    Task<IReadOnlyList<EmailSujeto>> EmailsAsync(Guid sujetoId, CancellationToken ct = default);
    Task<EmailSujeto?> EmailAsync(Guid id, CancellationToken ct = default);
    void AgregarEmail(EmailSujeto e);
    void EliminarEmail(EmailSujeto e);

    Task<IReadOnlyList<CuentaBancariaSujeto>> CuentasAsync(Guid sujetoId, CancellationToken ct = default);
    Task<CuentaBancariaSujeto?> CuentaAsync(Guid id, CancellationToken ct = default);
    void AgregarCuenta(CuentaBancariaSujeto c);
    void EliminarCuenta(CuentaBancariaSujeto c);
}

/// <summary>
/// Consulta en bloque del contacto de muchos sujetos (teléfonos, web, emails, personas y direcciones): la usan
/// los listados de terceros, su detalle imprimible, las etiquetas y el mailing, sin una consulta por sujeto.
/// </summary>
public interface IConsultaContactabilidad
{
    /// <summary>
    /// El contacto de cada sujeto indicado que exista, con el mismo orden que la ficha (emails por uso,
    /// la persona principal delante, direcciones por uso con la predeterminada primero). <c>Fichas</c> va vacía.
    /// </summary>
    Task<IReadOnlyDictionary<Guid, ContactabilidadDto>> DeSujetosAsync(IReadOnlyCollection<Guid> sujetoIds, CancellationToken ct = default);
}

/// <summary>Nombres para mostrar de los usos de una dirección y de un email.</summary>
public static class UsosContacto
{
    public static string Nombre(UsoDireccion uso) => uso switch
    {
        UsoDireccion.Fiscal => "fiscal",
        UsoDireccion.Envio => "envío",
        UsoDireccion.Facturacion => "facturación",
        _ => "otros usos",
    };

    public static string Nombre(UsoCorreo uso) => uso switch
    {
        UsoCorreo.Facturas => "facturas",
        UsoCorreo.Presupuestos => "presupuestos",
        UsoCorreo.Pedidos => "pedidos",
        UsoCorreo.Albaranes => "albaranes",
        UsoCorreo.Pagos => "pagos",
        _ => "uso general",
    };
}

// ---- Coordinadores ----

/// <summary>Gestiona las direcciones de un sujeto (una predeterminada por uso).</summary>
public sealed class DireccionesSujeto
{
    private readonly IRepositorioContactabilidad _repo;
    private readonly IRepositorioSujetos _sujetos;
    private readonly IRepositorioZonasReparto _zonas;
    private readonly IUnidadDeTrabajoTerceros _uow;
    private readonly IReloj _reloj;

    public DireccionesSujeto(IRepositorioContactabilidad repo, IRepositorioSujetos sujetos, IRepositorioZonasReparto zonas, IUnidadDeTrabajoTerceros uow, IReloj reloj)
    {
        _repo = repo;
        _sujetos = sujetos;
        _zonas = zonas;
        _uow = uow;
        _reloj = reloj;
    }

    public async Task<IReadOnlyList<DireccionSujetoDto>> ListarAsync(Guid sujetoId, CancellationToken ct = default) =>
        (await _repo.DireccionesAsync(sujetoId, ct).ConfigureAwait(false)).Select(DireccionSujetoDto.Desde).ToList();

    public async Task<Resultado<DireccionSujetoDto>> CrearAsync(Guid sujetoId, DatosDireccionSujeto datos, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(datos);
        var sujeto = await _sujetos.ObtenerPorIdAsync(sujetoId, ct).ConfigureAwait(false);
        if (sujeto is null)
        {
            return Resultado.Fallo<DireccionSujetoDto>(Error.NoEncontrado("sujeto.no_encontrado", "El sujeto no existe."));
        }

        var r = DireccionSujeto.Crear(sujeto.GrupoId, sujetoId, datos.Uso, datos.Nombre, DireccionDe(datos), datos.Predeterminada, _reloj, datos.Contacto, datos.Telefono, datos.Observaciones);
        if (r.EsFallo)
        {
            return Resultado.Fallo<DireccionSujetoDto>(r.Error);
        }

        var zona = await AsignarZonaAsync(r.Valor, datos.ZonaRepartoId, _zonas, _reloj, ct).ConfigureAwait(false);
        if (zona.EsFallo)
        {
            return Resultado.Fallo<DireccionSujetoDto>(zona.Error);
        }

        await UnicaPredeterminadaAsync(r.Valor, ct).ConfigureAwait(false);
        _repo.AgregarDireccion(r.Valor);
        await _uow.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(DireccionSujetoDto.Desde(r.Valor));
    }

    public async Task<Resultado<DireccionSujetoDto>> ActualizarAsync(Guid id, DatosDireccionSujeto datos, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(datos);
        var d = await _repo.DireccionAsync(id, ct).ConfigureAwait(false);
        if (d is null)
        {
            return Resultado.Fallo<DireccionSujetoDto>(Error.NoEncontrado("direccion.no_encontrada", "La dirección no existe."));
        }

        var r = d.Actualizar(datos.Uso, datos.Nombre, DireccionDe(datos), datos.Predeterminada, _reloj, datos.Contacto, datos.Telefono, datos.Observaciones);
        if (r.EsCorrecto)
        {
            r = await AsignarZonaAsync(d, datos.ZonaRepartoId, _zonas, _reloj, ct).ConfigureAwait(false);
        }

        if (r.EsFallo)
        {
            return Resultado.Fallo<DireccionSujetoDto>(r.Error);
        }

        await UnicaPredeterminadaAsync(d, ct).ConfigureAwait(false);
        await _uow.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(DireccionSujetoDto.Desde(d));
    }

    public async Task<Resultado> EliminarAsync(Guid id, CancellationToken ct = default)
    {
        var d = await _repo.DireccionAsync(id, ct).ConfigureAwait(false);
        if (d is null)
        {
            return Resultado.Fallo(Error.NoEncontrado("direccion.no_encontrada", "La dirección no existe."));
        }

        _repo.EliminarDireccion(d);
        await _uow.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok();
    }

    internal static Direccion DireccionDe(DatosDireccionSujeto datos) =>
        Direccion.Crear(datos.Calle, datos.CodigoPostal, datos.Poblacion, datos.Provincia, datos.Pais);

    /// <summary>
    /// Pone la dirección en su zona de reparto. La zona debe existir y, si cambia, estar activa (una ya
    /// asignada que se desactivó se conserva).
    /// </summary>
    internal static async Task<Resultado> AsignarZonaAsync(DireccionSujeto d, Guid? zonaRepartoId, IRepositorioZonasReparto zonas, IReloj reloj, CancellationToken ct)
    {
        var id = zonaRepartoId == Guid.Empty ? null : zonaRepartoId;
        if (id is { } z && z != d.ZonaRepartoId)
        {
            var titulo = string.IsNullOrWhiteSpace(d.Nombre) ? "Dirección" : $"Dirección «{d.Nombre}»";
            var zona = await zonas.ObtenerPorIdAsync(z, ct).ConfigureAwait(false);
            if (zona is null)
            {
                return Resultado.Fallo(Error.NoEncontrado("direccion.zona_no_encontrada", $"{titulo}: la zona de reparto no existe."));
            }

            if (!zona.Activa)
            {
                return Resultado.Fallo(Error.Validacion("direccion.zona_inactiva", $"{titulo}: la zona «{zona.Nombre}» está desactivada; selecciona otra."));
            }
        }

        return d.AsignarZona(id, reloj);
    }

    // Al marcar una como predeterminada, las demás del mismo uso dejan de serlo.
    private async Task UnicaPredeterminadaAsync(DireccionSujeto d, CancellationToken ct)
    {
        if (!d.Predeterminada)
        {
            return;
        }

        foreach (var otra in await _repo.DireccionesAsync(d.SujetoId, ct).ConfigureAwait(false))
        {
            if (otra.Id != d.Id && otra.Uso == d.Uso)
            {
                otra.QuitarPredeterminada(_reloj);
            }
        }
    }
}

/// <summary>Gestiona las personas de contacto de un sujeto (una principal).</summary>
public sealed class ContactosSujeto
{
    private readonly IRepositorioContactabilidad _repo;
    private readonly IRepositorioSujetos _sujetos;
    private readonly IUnidadDeTrabajoTerceros _uow;
    private readonly IReloj _reloj;

    public ContactosSujeto(IRepositorioContactabilidad repo, IRepositorioSujetos sujetos, IUnidadDeTrabajoTerceros uow, IReloj reloj)
    {
        _repo = repo;
        _sujetos = sujetos;
        _uow = uow;
        _reloj = reloj;
    }

    public async Task<IReadOnlyList<ContactoSujetoDto>> ListarAsync(Guid sujetoId, CancellationToken ct = default) =>
        (await _repo.ContactosAsync(sujetoId, ct).ConfigureAwait(false)).Select(ContactoSujetoDto.Desde).ToList();

    public async Task<Resultado<ContactoSujetoDto>> CrearAsync(Guid sujetoId, DatosContactoSujeto datos, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(datos);
        var sujeto = await _sujetos.ObtenerPorIdAsync(sujetoId, ct).ConfigureAwait(false);
        if (sujeto is null)
        {
            return Resultado.Fallo<ContactoSujetoDto>(Error.NoEncontrado("sujeto.no_encontrado", "El sujeto no existe."));
        }

        var r = ContactoSujeto.Crear(sujeto.GrupoId, sujetoId, datos.Nombre, datos.Cargo, datos.Telefono, datos.Movil, datos.Email, datos.Principal, _reloj, datos.Departamento, datos.Notas);
        if (r.EsFallo)
        {
            return Resultado.Fallo<ContactoSujetoDto>(r.Error);
        }

        await UnicoPrincipalAsync(r.Valor, ct).ConfigureAwait(false);
        _repo.AgregarContacto(r.Valor);
        await _uow.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(ContactoSujetoDto.Desde(r.Valor));
    }

    public async Task<Resultado<ContactoSujetoDto>> ActualizarAsync(Guid id, DatosContactoSujeto datos, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(datos);
        var c = await _repo.ContactoAsync(id, ct).ConfigureAwait(false);
        if (c is null)
        {
            return Resultado.Fallo<ContactoSujetoDto>(Error.NoEncontrado("contacto.no_encontrado", "El contacto no existe."));
        }

        var r = c.Actualizar(datos.Nombre, datos.Cargo, datos.Telefono, datos.Movil, datos.Email, datos.Principal, _reloj, datos.Departamento, datos.Notas);
        if (r.EsFallo)
        {
            return Resultado.Fallo<ContactoSujetoDto>(r.Error);
        }

        await UnicoPrincipalAsync(c, ct).ConfigureAwait(false);
        await _uow.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(ContactoSujetoDto.Desde(c));
    }

    public async Task<Resultado> EliminarAsync(Guid id, CancellationToken ct = default)
    {
        var c = await _repo.ContactoAsync(id, ct).ConfigureAwait(false);
        if (c is null)
        {
            return Resultado.Fallo(Error.NoEncontrado("contacto.no_encontrado", "El contacto no existe."));
        }

        _repo.EliminarContacto(c);
        await _uow.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok();
    }

    // Al marcar uno como principal, el anterior deja de serlo.
    private async Task UnicoPrincipalAsync(ContactoSujeto c, CancellationToken ct)
    {
        if (!c.Principal)
        {
            return;
        }

        foreach (var otro in await _repo.ContactosAsync(c.SujetoId, ct).ConfigureAwait(false))
        {
            if (otro.Id != c.Id)
            {
                otro.QuitarPrincipal(_reloj);
            }
        }
    }
}

/// <summary>Gestiona los emails por uso de un sujeto (sin repetir el mismo email para el mismo uso).</summary>
public sealed class EmailsSujeto
{
    private readonly IRepositorioContactabilidad _repo;
    private readonly IRepositorioSujetos _sujetos;
    private readonly IUnidadDeTrabajoTerceros _uow;
    private readonly IReloj _reloj;

    public EmailsSujeto(IRepositorioContactabilidad repo, IRepositorioSujetos sujetos, IUnidadDeTrabajoTerceros uow, IReloj reloj)
    {
        _repo = repo;
        _sujetos = sujetos;
        _uow = uow;
        _reloj = reloj;
    }

    public async Task<IReadOnlyList<EmailSujetoDto>> ListarAsync(Guid sujetoId, CancellationToken ct = default) =>
        (await _repo.EmailsAsync(sujetoId, ct).ConfigureAwait(false)).Select(EmailSujetoDto.Desde).ToList();

    public async Task<Resultado<EmailSujetoDto>> CrearAsync(Guid sujetoId, DatosEmailSujeto datos, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(datos);
        var sujeto = await _sujetos.ObtenerPorIdAsync(sujetoId, ct).ConfigureAwait(false);
        if (sujeto is null)
        {
            return Resultado.Fallo<EmailSujetoDto>(Error.NoEncontrado("sujeto.no_encontrado", "El sujeto no existe."));
        }

        var r = EmailSujeto.Crear(sujeto.GrupoId, sujetoId, datos.Email, datos.Uso, datos.Descripcion, _reloj);
        if (r.EsFallo)
        {
            return Resultado.Fallo<EmailSujetoDto>(r.Error);
        }

        var repetido = await RepetidoAsync(r.Valor, ct).ConfigureAwait(false);
        if (repetido is not null)
        {
            return Resultado.Fallo<EmailSujetoDto>(repetido);
        }

        _repo.AgregarEmail(r.Valor);
        await _uow.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(EmailSujetoDto.Desde(r.Valor));
    }

    public async Task<Resultado<EmailSujetoDto>> ActualizarAsync(Guid id, DatosEmailSujeto datos, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(datos);
        var e = await _repo.EmailAsync(id, ct).ConfigureAwait(false);
        if (e is null)
        {
            return Resultado.Fallo<EmailSujetoDto>(Error.NoEncontrado("email.no_encontrado", "El email no existe."));
        }

        var r = e.Actualizar(datos.Email, datos.Uso, datos.Descripcion, _reloj);
        if (r.EsFallo)
        {
            return Resultado.Fallo<EmailSujetoDto>(r.Error);
        }

        var repetido = await RepetidoAsync(e, ct).ConfigureAwait(false);
        if (repetido is not null)
        {
            return Resultado.Fallo<EmailSujetoDto>(repetido);
        }

        await _uow.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(EmailSujetoDto.Desde(e));
    }

    public async Task<Resultado> EliminarAsync(Guid id, CancellationToken ct = default)
    {
        var e = await _repo.EmailAsync(id, ct).ConfigureAwait(false);
        if (e is null)
        {
            return Resultado.Fallo(Error.NoEncontrado("email.no_encontrado", "El email no existe."));
        }

        _repo.EliminarEmail(e);
        await _uow.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok();
    }

    internal static Error EmailRepetido(string email, UsoCorreo uso) =>
        Error.Conflicto("contacto.email_repetido", $"El email «{email}» ya está para {UsosContacto.Nombre(uso)}.");

    private async Task<Error?> RepetidoAsync(EmailSujeto e, CancellationToken ct)
    {
        var otros = await _repo.EmailsAsync(e.SujetoId, ct).ConfigureAwait(false);
        return otros.Any(o => o.Id != e.Id && o.Coincide(e.Email, e.Uso)) ? EmailRepetido(e.Email, e.Uso) : null;
    }
}

/// <summary>
/// Caso de uso del <b>bloque de contacto</b> de un sujeto: lo lee entero y lo guarda de una vez
/// (teléfonos y web, emails por uso, personas y direcciones), todo o nada. Es lo que usa la ficha de
/// cliente o proveedor: lo que se cambia aquí lo ven todas las fichas del mismo NIF.
/// </summary>
public sealed class ContactabilidadSujeto
{
    private readonly IRepositorioContactabilidad _repo;
    private readonly IRepositorioSujetos _sujetos;
    private readonly IRolesSujeto _roles;
    private readonly IRepositorioZonasReparto _zonas;
    private readonly IUnidadDeTrabajoTerceros _uow;
    private readonly IReloj _reloj;

    public ContactabilidadSujeto(IRepositorioContactabilidad repo, IRepositorioSujetos sujetos, IRolesSujeto roles, IRepositorioZonasReparto zonas, IUnidadDeTrabajoTerceros uow, IReloj reloj)
    {
        _repo = repo;
        _sujetos = sujetos;
        _roles = roles;
        _zonas = zonas;
        _uow = uow;
        _reloj = reloj;
    }

    public async Task<Resultado<ContactabilidadDto>> ObtenerAsync(Guid sujetoId, CancellationToken ct = default)
    {
        var sujeto = await _sujetos.ObtenerPorIdAsync(sujetoId, ct).ConfigureAwait(false);
        return sujeto is null
            ? Resultado.Fallo<ContactabilidadDto>(Error.NoEncontrado("sujeto.no_encontrado", "El sujeto no existe."))
            : Resultado.Ok(await VistaAsync(sujeto, ct).ConfigureAwait(false));
    }

    public async Task<Resultado<ContactabilidadDto>> GuardarAsync(Guid sujetoId, DatosContactabilidad datos, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(datos);
        var sujeto = await _sujetos.ObtenerPorIdAsync(sujetoId, ct).ConfigureAwait(false);
        if (sujeto is null)
        {
            return Resultado.Fallo<ContactabilidadDto>(Error.NoEncontrado("sujeto.no_encontrado", "El sujeto no existe."));
        }

        var medios = sujeto.EstablecerMediosContacto(datos.Telefono, datos.Movil, datos.Fax, datos.Web, _reloj);
        var resultado = medios.EsFallo ? medios : Resultado.Ok();
        if (resultado.EsCorrecto && datos.Comunicaciones is { } consentimiento)
        {
            resultado = sujeto.RegistrarComunicaciones(consentimiento.Estado, consentimiento.Fecha, consentimiento.Origen, _reloj);
        }

        if (resultado.EsCorrecto && datos.Emails is not null)
        {
            resultado = await GuardarEmailsAsync(sujeto, datos.Emails, ct).ConfigureAwait(false);
        }

        if (resultado.EsCorrecto && datos.Contactos is not null)
        {
            resultado = await GuardarContactosAsync(sujeto, datos.Contactos, ct).ConfigureAwait(false);
        }

        if (resultado.EsCorrecto && datos.Direcciones is not null)
        {
            resultado = await GuardarDireccionesAsync(sujeto, datos.Direcciones, ct).ConfigureAwait(false);
        }

        if (resultado.EsFallo)
        {
            // Nada se guarda: los cambios aplicados en memoria se descartan con la unidad de trabajo.
            return Resultado.Fallo<ContactabilidadDto>(resultado.Error);
        }

        await _uow.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(await VistaAsync(sujeto, ct).ConfigureAwait(false));
    }

    private async Task<ContactabilidadDto> VistaAsync(Sujeto s, CancellationToken ct)
    {
        var emails = await _repo.EmailsAsync(s.Id, ct).ConfigureAwait(false);
        var contactos = await _repo.ContactosAsync(s.Id, ct).ConfigureAwait(false);
        var direcciones = await _repo.DireccionesAsync(s.Id, ct).ConfigureAwait(false);
        var fichas = await _roles.VistaAsync(s.Id, ct).ConfigureAwait(false);
        return new ContactabilidadDto(
            s.Id, s.Telefono, s.Movil, s.Fax, s.Web,
            emails.Select(EmailSujetoDto.Desde).ToList(),
            contactos.Select(ContactoSujetoDto.Desde).ToList(),
            direcciones.Select(DireccionSujetoDto.Desde).ToList(),
            fichas,
            ConsentimientoComunicaciones.De(s));
    }

    private async Task<Resultado> GuardarEmailsAsync(Sujeto sujeto, IReadOnlyList<DatosEmailSujeto> lista, CancellationToken ct)
    {
        var actuales = (await _repo.EmailsAsync(sujeto.Id, ct).ConfigureAwait(false)).ToDictionary(e => e.Id);
        var vistos = new HashSet<(string, UsoCorreo)>();
        var conservados = new HashSet<Guid>();
        foreach (var d in lista)
        {
            EmailSujeto email;
            if (d.Id is { } id && actuales.TryGetValue(id, out var actual))
            {
                var r = actual.Actualizar(d.Email, d.Uso, d.Descripcion, _reloj);
                if (r.EsFallo)
                {
                    return r;
                }

                email = actual;
                conservados.Add(id);
            }
            else
            {
                var r = EmailSujeto.Crear(sujeto.GrupoId, sujeto.Id, d.Email, d.Uso, d.Descripcion, _reloj);
                if (r.EsFallo)
                {
                    return Resultado.Fallo(r.Error);
                }

                email = r.Valor;
                _repo.AgregarEmail(email);
            }

            if (!vistos.Add((email.Email.ToLowerInvariant(), email.Uso)))
            {
                return Resultado.Fallo(Error.Validacion("contacto.email_repetido", $"El email «{email.Email}» está repetido para {UsosContacto.Nombre(email.Uso)}."));
            }
        }

        foreach (var sobrante in actuales.Values.Where(e => !conservados.Contains(e.Id)))
        {
            _repo.EliminarEmail(sobrante);
        }

        return Resultado.Ok();
    }

    private async Task<Resultado> GuardarContactosAsync(Sujeto sujeto, IReadOnlyList<DatosContactoSujeto> lista, CancellationToken ct)
    {
        if (lista.Count(c => c.Principal) > 1)
        {
            return Resultado.Fallo(Error.Validacion("contacto.principal_repetido", "Persona de contacto: solo una puede ser la principal."));
        }

        var actuales = (await _repo.ContactosAsync(sujeto.Id, ct).ConfigureAwait(false)).ToDictionary(c => c.Id);
        var conservados = new HashSet<Guid>();
        foreach (var d in lista)
        {
            if (d.Id is { } id && actuales.TryGetValue(id, out var actual))
            {
                var r = actual.Actualizar(d.Nombre, d.Cargo, d.Telefono, d.Movil, d.Email, d.Principal, _reloj, d.Departamento, d.Notas);
                if (r.EsFallo)
                {
                    return r;
                }

                conservados.Add(id);
            }
            else
            {
                var r = ContactoSujeto.Crear(sujeto.GrupoId, sujeto.Id, d.Nombre, d.Cargo, d.Telefono, d.Movil, d.Email, d.Principal, _reloj, d.Departamento, d.Notas);
                if (r.EsFallo)
                {
                    return Resultado.Fallo(r.Error);
                }

                _repo.AgregarContacto(r.Valor);
            }
        }

        foreach (var sobrante in actuales.Values.Where(c => !conservados.Contains(c.Id)))
        {
            _repo.EliminarContacto(sobrante);
        }

        return Resultado.Ok();
    }

    private async Task<Resultado> GuardarDireccionesAsync(Sujeto sujeto, IReadOnlyList<DatosDireccionSujeto> lista, CancellationToken ct)
    {
        var doble = lista.Where(d => d.Predeterminada).GroupBy(d => d.Uso).FirstOrDefault(g => g.Count() > 1);
        if (doble is not null)
        {
            return Resultado.Fallo(Error.Validacion("direccion.predeterminada_repetida", $"Dirección: solo una puede ser la predeterminada de {UsosContacto.Nombre(doble.Key)}."));
        }

        var actuales = (await _repo.DireccionesAsync(sujeto.Id, ct).ConfigureAwait(false)).ToDictionary(d => d.Id);
        var conservadas = new HashSet<Guid>();
        foreach (var d in lista)
        {
            if (d.Id is { } id && actuales.TryGetValue(id, out var actual))
            {
                var r = actual.Actualizar(d.Uso, d.Nombre, DireccionesSujeto.DireccionDe(d), d.Predeterminada, _reloj, d.Contacto, d.Telefono, d.Observaciones);
                if (r.EsCorrecto)
                {
                    r = await DireccionesSujeto.AsignarZonaAsync(actual, d.ZonaRepartoId, _zonas, _reloj, ct).ConfigureAwait(false);
                }

                if (r.EsFallo)
                {
                    return r;
                }

                conservadas.Add(id);
            }
            else
            {
                var r = DireccionSujeto.Crear(sujeto.GrupoId, sujeto.Id, d.Uso, d.Nombre, DireccionesSujeto.DireccionDe(d), d.Predeterminada, _reloj, d.Contacto, d.Telefono, d.Observaciones);
                if (r.EsFallo)
                {
                    return Resultado.Fallo(r.Error);
                }

                var zona = await DireccionesSujeto.AsignarZonaAsync(r.Valor, d.ZonaRepartoId, _zonas, _reloj, ct).ConfigureAwait(false);
                if (zona.EsFallo)
                {
                    return zona;
                }

                _repo.AgregarDireccion(r.Valor);
            }
        }

        foreach (var sobrante in actuales.Values.Where(d => !conservadas.Contains(d.Id)))
        {
            _repo.EliminarDireccion(sobrante);
        }

        return Resultado.Ok();
    }
}

/// <summary>
/// A qué emails enviar un documento de un cliente o un proveedor. Primero los emails del tercero para
/// ese uso (y, en facturas, el email de facturación de la propia ficha); si no hay, el email general, el
/// de la ficha y, por último, el de la persona de contacto principal. Los demás emails conocidos se
/// devuelven detrás, sin recomendar, para poder elegirlos.
/// </summary>
public sealed class DestinatariosTercero : IDestinatariosCorreo
{
    private readonly IRepositorioClientes _clientes;
    private readonly IRepositorioProveedores _proveedores;
    private readonly IRepositorioContactabilidad _repo;

    public DestinatariosTercero(IRepositorioClientes clientes, IRepositorioProveedores proveedores, IRepositorioContactabilidad repo)
    {
        _clientes = clientes;
        _proveedores = proveedores;
        _repo = repo;
    }

    public async Task<IReadOnlyList<DestinatarioCorreo>> DeClienteAsync(Guid clienteId, UsoCorreo uso, CancellationToken ct = default)
    {
        var c = await _clientes.ObtenerPorIdAsync(clienteId, ct).ConfigureAwait(false);
        return c is null ? [] : await ResolverAsync(c.SujetoId, c.Email, "Ficha del cliente (email de facturación)", uso, ct).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<DestinatarioCorreo>> DeProveedorAsync(Guid proveedorId, UsoCorreo uso, CancellationToken ct = default)
    {
        var p = await _proveedores.ObtenerPorIdAsync(proveedorId, ct).ConfigureAwait(false);
        return p is null ? [] : await ResolverAsync(p.SujetoId, p.Email, "Ficha del proveedor", uso, ct).ConfigureAwait(false);
    }

    /// <summary>Lista ordenada de candidatos; los recomendados van delante.</summary>
    public static IReadOnlyList<DestinatarioCorreo> Ordenar(string? emailFicha, string origenFicha, IReadOnlyList<EmailSujeto> emails, IReadOnlyList<ContactoSujeto> contactos, UsoCorreo uso)
    {
        ArgumentNullException.ThrowIfNull(emails);
        ArgumentNullException.ThrowIfNull(contactos);

        var deUso = emails.Where(e => e.Uso == uso).Select(e => Candidato(e)).ToList();
        var generales = uso == UsoCorreo.General ? [] : emails.Where(e => e.Uso == UsoCorreo.General).Select(e => Candidato(e)).ToList();
        var ficha = string.IsNullOrWhiteSpace(emailFicha) ? [] : new List<DestinatarioCorreo> { new(emailFicha.Trim(), null, origenFicha, false) };
        var principal = contactos.Where(c => c.Principal && c.Email is not null).Select(c => Candidato(c)).ToList();
        var otrosContactos = contactos.Where(c => !c.Principal && c.Email is not null).Select(c => Candidato(c)).ToList();
        var otrosUsos = emails.Where(e => e.Uso != uso && e.Uso != UsoCorreo.General).Select(e => Candidato(e)).ToList();

        // Grupo recomendado: el primero que tenga algún email, por orden de preferencia.
        var preferencia = uso == UsoCorreo.Facturas
            ? new[] { ficha.Concat(deUso).ToList(), generales, principal }
            : new[] { deUso, generales.Concat(ficha).ToList(), principal };
        var recomendados = preferencia.FirstOrDefault(g => g.Count > 0) ?? [];

        var resultado = new List<DestinatarioCorreo>();
        var vistos = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var d in recomendados)
        {
            if (vistos.Add(d.Email))
            {
                resultado.Add(d with { Recomendado = true });
            }
        }

        foreach (var d in deUso.Concat(ficha).Concat(generales).Concat(principal).Concat(otrosContactos).Concat(otrosUsos))
        {
            if (vistos.Add(d.Email))
            {
                resultado.Add(d);
            }
        }

        return resultado;
    }

    private static DestinatarioCorreo Candidato(EmailSujeto e) =>
        new(e.Email, e.Descripcion, $"Email de {UsosContacto.Nombre(e.Uso)}", false);

    private static DestinatarioCorreo Candidato(ContactoSujeto c) =>
        new(c.Email!, c.Nombre, c.Principal ? "Persona de contacto principal" : "Persona de contacto", false);

    private async Task<IReadOnlyList<DestinatarioCorreo>> ResolverAsync(Guid? sujetoId, string? emailFicha, string origenFicha, UsoCorreo uso, CancellationToken ct)
    {
        IReadOnlyList<EmailSujeto> emails = [];
        IReadOnlyList<ContactoSujeto> contactos = [];
        if (sujetoId is { } s)
        {
            emails = await _repo.EmailsAsync(s, ct).ConfigureAwait(false);
            contactos = await _repo.ContactosAsync(s, ct).ConfigureAwait(false);
        }

        return Ordenar(emailFicha, origenFicha, emails, contactos, uso);
    }
}
