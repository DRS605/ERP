using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Terceros.Dominio;

namespace AlxorCore.Terceros.Aplicacion;

// ---- DTOs ----

public sealed record DireccionSujetoDto(Guid Id, Guid SujetoId, UsoDireccion Uso, string? Nombre,
    string Calle, string CodigoPostal, string Poblacion, string Provincia, string Pais, bool Predeterminada)
{
    public static DireccionSujetoDto Desde(DireccionSujeto d) => new(d.Id, d.SujetoId, d.Uso, d.Nombre,
        d.Direccion.Calle, d.Direccion.CodigoPostal, d.Direccion.Poblacion, d.Direccion.Provincia, d.Direccion.Pais, d.Predeterminada);
}

public sealed record ContactoSujetoDto(Guid Id, Guid SujetoId, string Nombre, string? Cargo, string? Telefono, string? Movil, string? Email, bool Principal)
{
    public static ContactoSujetoDto Desde(ContactoSujeto c) => new(c.Id, c.SujetoId, c.Nombre, c.Cargo, c.Telefono, c.Movil, c.Email, c.Principal);
}

public sealed record CuentaBancariaSujetoDto(Guid Id, Guid SujetoId, string Iban, string? Bic, string? Titular, bool Predeterminada)
{
    public static CuentaBancariaSujetoDto Desde(CuentaBancariaSujeto c) => new(c.Id, c.SujetoId, c.Iban, c.Bic, c.Titular, c.Predeterminada);
}

// ---- Datos de entrada ----

public sealed record DatosDireccionSujeto(UsoDireccion Uso, string? Nombre, string? Calle, string? CodigoPostal, string? Poblacion, string? Provincia, string? Pais, bool Predeterminada = false);
public sealed record DatosContactoSujeto(string? Nombre, string? Cargo = null, string? Telefono = null, string? Movil = null, string? Email = null, bool Principal = false);
public sealed record DatosCuentaBancariaSujeto(string? Iban, string? Bic = null, string? Titular = null, bool Predeterminada = false);

// ---- Repositorio ----

/// <summary>Repositorio de las colecciones 1:N de un sujeto (direcciones, contactos, cuentas bancarias).</summary>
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

    Task<IReadOnlyList<CuentaBancariaSujeto>> CuentasAsync(Guid sujetoId, CancellationToken ct = default);
    Task<CuentaBancariaSujeto?> CuentaAsync(Guid id, CancellationToken ct = default);
    void AgregarCuenta(CuentaBancariaSujeto c);
    void EliminarCuenta(CuentaBancariaSujeto c);
}

// ---- Coordinadores ----

/// <summary>Gestiona las direcciones de un sujeto.</summary>
public sealed class DireccionesSujeto
{
    private readonly IRepositorioContactabilidad _repo;
    private readonly IRepositorioSujetos _sujetos;
    private readonly IUnidadDeTrabajoTerceros _uow;
    private readonly IReloj _reloj;

    public DireccionesSujeto(IRepositorioContactabilidad repo, IRepositorioSujetos sujetos, IUnidadDeTrabajoTerceros uow, IReloj reloj)
    {
        _repo = repo;
        _sujetos = sujetos;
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

        var dir = Direccion.Crear(datos.Calle, datos.CodigoPostal, datos.Poblacion, datos.Provincia, datos.Pais);
        var r = DireccionSujeto.Crear(sujeto.GrupoId, sujetoId, datos.Uso, datos.Nombre, dir, datos.Predeterminada, _reloj);
        if (r.EsFallo)
        {
            return Resultado.Fallo<DireccionSujetoDto>(r.Error);
        }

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

        d.Actualizar(datos.Uso, datos.Nombre, Direccion.Crear(datos.Calle, datos.CodigoPostal, datos.Poblacion, datos.Provincia, datos.Pais), datos.Predeterminada, _reloj);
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
}

/// <summary>Gestiona los contactos de un sujeto.</summary>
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

        var r = ContactoSujeto.Crear(sujeto.GrupoId, sujetoId, datos.Nombre, datos.Cargo, datos.Telefono, datos.Movil, datos.Email, datos.Principal, _reloj);
        if (r.EsFallo)
        {
            return Resultado.Fallo<ContactoSujetoDto>(r.Error);
        }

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

        var r = c.Actualizar(datos.Nombre, datos.Cargo, datos.Telefono, datos.Movil, datos.Email, datos.Principal, _reloj);
        if (r.EsFallo)
        {
            return Resultado.Fallo<ContactoSujetoDto>(r.Error);
        }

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
}

/// <summary>Gestiona las cuentas bancarias de un sujeto.</summary>
public sealed class CuentasBancariasSujeto
{
    private readonly IRepositorioContactabilidad _repo;
    private readonly IRepositorioSujetos _sujetos;
    private readonly IUnidadDeTrabajoTerceros _uow;
    private readonly IReloj _reloj;

    public CuentasBancariasSujeto(IRepositorioContactabilidad repo, IRepositorioSujetos sujetos, IUnidadDeTrabajoTerceros uow, IReloj reloj)
    {
        _repo = repo;
        _sujetos = sujetos;
        _uow = uow;
        _reloj = reloj;
    }

    public async Task<IReadOnlyList<CuentaBancariaSujetoDto>> ListarAsync(Guid sujetoId, CancellationToken ct = default) =>
        (await _repo.CuentasAsync(sujetoId, ct).ConfigureAwait(false)).Select(CuentaBancariaSujetoDto.Desde).ToList();

    public async Task<Resultado<CuentaBancariaSujetoDto>> CrearAsync(Guid sujetoId, DatosCuentaBancariaSujeto datos, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(datos);
        var sujeto = await _sujetos.ObtenerPorIdAsync(sujetoId, ct).ConfigureAwait(false);
        if (sujeto is null)
        {
            return Resultado.Fallo<CuentaBancariaSujetoDto>(Error.NoEncontrado("sujeto.no_encontrado", "El sujeto no existe."));
        }

        var r = CuentaBancariaSujeto.Crear(sujeto.GrupoId, sujetoId, datos.Iban, datos.Bic, datos.Titular, datos.Predeterminada, _reloj);
        if (r.EsFallo)
        {
            return Resultado.Fallo<CuentaBancariaSujetoDto>(r.Error);
        }

        _repo.AgregarCuenta(r.Valor);
        await _uow.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(CuentaBancariaSujetoDto.Desde(r.Valor));
    }

    public async Task<Resultado<CuentaBancariaSujetoDto>> ActualizarAsync(Guid id, DatosCuentaBancariaSujeto datos, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(datos);
        var c = await _repo.CuentaAsync(id, ct).ConfigureAwait(false);
        if (c is null)
        {
            return Resultado.Fallo<CuentaBancariaSujetoDto>(Error.NoEncontrado("cuenta.no_encontrada", "La cuenta no existe."));
        }

        var r = c.Actualizar(datos.Iban, datos.Bic, datos.Titular, datos.Predeterminada, _reloj);
        if (r.EsFallo)
        {
            return Resultado.Fallo<CuentaBancariaSujetoDto>(r.Error);
        }

        await _uow.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(CuentaBancariaSujetoDto.Desde(c));
    }

    public async Task<Resultado> EliminarAsync(Guid id, CancellationToken ct = default)
    {
        var c = await _repo.CuentaAsync(id, ct).ConfigureAwait(false);
        if (c is null)
        {
            return Resultado.Fallo(Error.NoEncontrado("cuenta.no_encontrada", "La cuenta no existe."));
        }

        _repo.EliminarCuenta(c);
        await _uow.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok();
    }
}
