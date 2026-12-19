using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Terceros.Dominio;

namespace AlxorCore.Terceros.Aplicacion;

/// <summary>Una ficha (rol) de un sujeto: cliente, proveedor o agricultor.</summary>
public sealed record RolSujetoDto(string Rol, Guid Id, string? Codigo, string Nombre, string? NombreComercial, bool Activo);

/// <summary>
/// Resultado de identificar un NIF antes de guardar una ficha: si es válido, cómo se clasifica y, si ya
/// existe, de quién es y en qué fichas se usa (para avisar de que la razón social es común).
/// </summary>
public sealed record IdentificacionTerceroDto(
    bool Valido,
    string? Mensaje,
    TipoSujeto? TipoPersona,
    TipoIdentificadorFiscal? TipoIdentificador,
    string? Identificador,
    string? PaisEmisor,
    SujetoDto? Sujeto,
    IReadOnlyList<RolSujetoDto> Roles);

/// <summary>Acceso a los roles de un sujeto: las entidades (para propagar la identidad) y su vista.</summary>
public interface IRolesSujeto
{
    /// <summary>Clientes, proveedores y agricultores del sujeto, cargados para modificarse en la misma unidad de trabajo.</summary>
    Task<IReadOnlyList<IRolDeSujeto>> ListarAsync(Guid sujetoId, CancellationToken ct = default);

    /// <summary>Vista de las fichas del sujeto (rol, código, nombre…).</summary>
    Task<IReadOnlyList<RolSujetoDto>> VistaAsync(Guid sujetoId, CancellationToken ct = default);
}

/// <summary>
/// Identidad de los terceros (decisión D4: «alta de tercero = sujeto + rol»). Cada cliente, proveedor
/// o agricultor apunta a un <see cref="Sujeto"/>, que es único por NIF dentro del grupo. La razón social
/// y el NIF son del sujeto: al cambiarlos en una ficha se copian al sujeto y a las demás fichas del
/// mismo NIF. Varias fichas del mismo rol pueden compartir NIF (p. ej. plataformas de un mismo
/// cliente); se distinguen por su nombre comercial.
/// </summary>
public sealed class IdentidadTerceros
{
    private readonly IRepositorioSujetos _sujetos;
    private readonly IRolesSujeto _roles;
    private readonly IReloj _reloj;

    public IdentidadTerceros(IRepositorioSujetos sujetos, IRolesSujeto roles, IReloj reloj)
    {
        _sujetos = sujetos;
        _roles = roles;
        _reloj = reloj;
    }

    /// <summary>
    /// Asigna a la ficha su sujeto según su NIF (o su NIF-IVA, o ninguno) y copia la razón social y el
    /// NIF al sujeto y a las demás fichas del mismo sujeto. El NIF se valida al dar de alta o al
    /// cambiarlo (<paramref name="nifAnterior"/> distinto); las fichas antiguas con un NIF incorrecto se
    /// pueden seguir editando sin tocarlo. No guarda: lo hace la unidad de trabajo del caso de uso.
    /// </summary>
    public async Task<Resultado> AsignarAsync(IRolDeSujeto rol, bool esAlta, string? nifAnterior, string? nifIva, string? pais, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(rol);

        var validar = esAlta || !string.Equals(Nif.Compactar(nifAnterior), Nif.Compactar(rol.NifFiscal), StringComparison.Ordinal);
        var identificacion = IdentificacionFiscal.Clasificar(rol.NifFiscal, nifIva, pais, validar);
        if (identificacion.EsFallo)
        {
            return Resultado.Fallo(identificacion.Error);
        }

        var ident = identificacion.Valor;
        var actual = rol.SujetoId is { } id ? await _sujetos.ObtenerPorIdAsync(id, ct).ConfigureAwait(false) : null;

        Sujeto? destino = null;
        if (ident.Identificador is { } clave)
        {
            destino = await _sujetos.ObtenerPorIdentificadorAsync(rol.GrupoId, clave, ct).ConfigureAwait(false);
        }

        if (destino is null && actual is not null
            && (actual.Identificador is null || !await TieneOtrasFichasAsync(actual.Id, rol.Id, ct).ConfigureAwait(false)))
        {
            // El sujeto actual es solo de esta ficha (o aún no tenía NIF): se corrige en él.
            destino = actual;
        }

        if (destino is null)
        {
            var nuevo = Sujeto.CrearDesde(rol.GrupoId, ident, rol.Nombre, _reloj);
            if (nuevo.EsFallo)
            {
                return Resultado.Fallo(nuevo.Error);
            }

            _sujetos.Agregar(nuevo.Valor);
            rol.VincularSujeto(nuevo.Valor.Id);
            return Resultado.Ok();
        }

        var identificado = destino.Identificar(ident, rol.Nombre, _reloj);
        if (identificado.EsFallo)
        {
            return identificado;
        }

        rol.VincularSujeto(destino.Id);
        await PropagarAsync(destino.Id, rol.Id, rol.Nombre, rol.NifFiscal, ct).ConfigureAwait(false);
        return Resultado.Ok();
    }

    /// <summary>Copia la razón social y el NIF del sujeto (editado en su pantalla) a todas sus fichas.</summary>
    public Task PropagarDesdeSujetoAsync(Sujeto sujeto, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(sujeto);

        // Un NIF-IVA extranjero no es el NIF de la ficha (va en su propio campo): no se copia.
        var nif = sujeto.TipoIdentificador == TipoIdentificadorFiscal.NifIva ? null : sujeto.Identificador;
        return PropagarAsync(sujeto.Id, null, sujeto.NombreCompleto, nif, ct);
    }

    /// <summary>Clasifica un NIF y dice a quién pertenece ya (para avisar en la ficha antes de guardar).</summary>
    public async Task<IdentificacionTerceroDto> IdentificarAsync(Guid grupoId, string? nif, string? nifIva, string? pais, CancellationToken ct = default)
    {
        var identificacion = IdentificacionFiscal.Clasificar(nif, nifIva, pais);
        if (identificacion.EsFallo)
        {
            return new IdentificacionTerceroDto(false, identificacion.Error.Mensaje, null, null, Nif.Compactar(nif), null, null, []);
        }

        var ident = identificacion.Valor;
        var sujeto = ident.Identificador is { } clave
            ? await _sujetos.ObtenerPorIdentificadorAsync(grupoId, clave, ct).ConfigureAwait(false)
            : null;
        var roles = sujeto is null ? [] : await _roles.VistaAsync(sujeto.Id, ct).ConfigureAwait(false);
        return new IdentificacionTerceroDto(
            true, null, ident.Concluyente ? ident.Tipo : null, ident.TipoIdentificador, ident.Identificador, ident.PaisEmisor,
            sujeto is null ? null : SujetoDto.Desde(sujeto, roles.Any(r => r.Rol == "cliente"), roles.Any(r => r.Rol is "proveedor" or "acreedor")),
            roles);
    }

    private async Task<bool> TieneOtrasFichasAsync(Guid sujetoId, Guid rolId, CancellationToken ct)
    {
        var fichas = await _roles.ListarAsync(sujetoId, ct).ConfigureAwait(false);
        return fichas.Any(f => f.Id != rolId);
    }

    private async Task PropagarAsync(Guid sujetoId, Guid? excepto, string nombre, string? nif, CancellationToken ct)
    {
        foreach (var otra in await _roles.ListarAsync(sujetoId, ct).ConfigureAwait(false))
        {
            if (otra.Id == excepto)
            {
                continue;
            }

            // Sin NIF de origen (la identidad viene del NIF-IVA o no hay) se respeta el NIF de cada ficha.
            var nifDestino = string.IsNullOrWhiteSpace(nif) ? otra.NifFiscal : nif;
            if (!string.Equals(otra.Nombre, nombre, StringComparison.Ordinal)
                || !string.Equals(Nif.Compactar(otra.NifFiscal), Nif.Compactar(nifDestino), StringComparison.Ordinal))
            {
                otra.CambiarIdentidad(nombre, nifDestino, _reloj);
            }
        }
    }
}
