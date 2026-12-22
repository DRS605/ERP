using System.Security.Cryptography;
using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Organizacion.Aplicacion.Modelos;
using AlxorCore.Organizacion.Aplicacion.Puertos;
using AlxorCore.Organizacion.Dominio;

namespace AlxorCore.Facturacion.Aplicacion;

/// <summary>Escribe el PDF de un DeCA. Lo hace el módulo de documentos.</summary>
public interface IGeneradorDeca
{
    byte[] Generar(CartaPorteDto carta, EmpresaDto emisor);

    /// <summary>El código QR de una dirección, en PNG.</summary>
    byte[] CodigoQr(string url);

    /// <summary>Un PDF sin datos de nadie, para comprobar desde un móvil que se llega a la dirección de descarga.</summary>
    byte[] Prueba();
}

/// <summary>Genera y guarda el fichero del DeCA de una carta tal como está en ese momento.</summary>
public sealed class FicherosDeca
{
    private readonly IRepositorioCartasPorte _cartas;
    private readonly IGeneradorDeca _generador;
    private readonly IReloj _reloj;

    public FicherosDeca(IRepositorioCartasPorte cartas, IGeneradorDeca generador, IReloj reloj)
    {
        _cartas = cartas;
        _generador = generador;
        _reloj = reloj;
    }

    /// <summary>Se guarda al confirmar los cambios de la carta: o quedan los dos o ninguno.</summary>
    public Resultado Generar(CartaPorte carta, EmpresaDto empresa)
    {
        ArgumentNullException.ThrowIfNull(carta);
        var contenido = _generador.Generar(CartaPorteDto.Desde(carta), empresa);
        if (contenido.Length > FicheroDeca.TamanoMaximo)
        {
            return Resultado.Fallo(Error.Validacion("cartaporte.deca_grande", "El PDF del DeCA pasa de los 5 MB que se admiten: usa un logotipo que ocupe menos en los datos de la empresa."));
        }

        _cartas.Agregar(new FicheroDeca(carta.EmpresaId, carta.Id, carta.DecaVersion, contenido, _reloj.AhoraUtc));
        return Resultado.Ok();
    }
}

/// <summary>La dirección pública de un DeCA: la de la instalación, la empresa y una clave que no se puede adivinar.</summary>
public static class DireccionDeca
{
    /// <summary>Por dónde se descargan.</summary>
    public const string Ruta = "/deca";

    public static string NuevaClave() => Compactar(RandomNumberGenerator.GetBytes(16));

    public static string Componer(string direccion, Guid empresaId, string clave)
    {
        ArgumentNullException.ThrowIfNull(direccion);
        return $"{direccion.TrimEnd('/')}{Ruta}/{Compactar(empresaId.ToByteArray())}/{clave}";
    }

    /// <summary>La empresa de una dirección. Null = no es de ninguna.</summary>
    public static Guid? Empresa(string? texto)
    {
        Span<byte> bytes = stackalloc byte[16];
        return texto is { Length: 22 } && Convert.TryFromBase64String(texto.Replace('-', '+').Replace('_', '/') + "==", bytes, out var n) && n == 16 ? new Guid(bytes) : null;
    }

    private static string Compactar(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}

/// <summary>
/// Caso de uso: emitir el documento electrónico de control administrativo (DeCA) de una carta de porte: el PDF con su código QR y la
/// dirección desde la que se descarga (Resolución de 5 de junio de 2026).
/// </summary>
public sealed class EmitirDeca
{
    private readonly IRepositorioCartasPorte _cartas;
    private readonly IConsultaEmpresas _empresas;
    private readonly IAjustes _ajustes;
    private readonly FicherosDeca _ficheros;
    private readonly IUnidadDeTrabajoFacturacion _unidadDeTrabajo;
    private readonly IReloj _reloj;

    public EmitirDeca(IRepositorioCartasPorte cartas, IConsultaEmpresas empresas, IAjustes ajustes, FicherosDeca ficheros, IUnidadDeTrabajoFacturacion unidadDeTrabajo, IReloj reloj)
    {
        _cartas = cartas;
        _empresas = empresas;
        _ajustes = ajustes;
        _ficheros = ficheros;
        _unidadDeTrabajo = unidadDeTrabajo;
        _reloj = reloj;
    }

    public async Task<Resultado<CartaPorteDto>> EjecutarAsync(Guid empresaId, Guid id, CancellationToken ct = default)
    {
        var carta = await _cartas.ObtenerPorIdAsync(id, ct).ConfigureAwait(false);
        if (carta is null || carta.EmpresaId != empresaId)
        {
            return Resultado.Fallo<CartaPorteDto>(ObtenerCartaPorte.NoEncontrada());
        }

        var empresa = await _empresas.ObtenerAsync(empresaId, ct).ConfigureAwait(false);
        if (empresa is null)
        {
            return Resultado.Fallo<CartaPorteDto>(Error.NoEncontrado("empresa.no_encontrada", "La empresa no existe."));
        }

        // El NIF o el domicilio de la empresa se pudieron poner después de hacer la carta.
        carta.CompletarCargador(empresa.Nif, ResolutorCartaPorte.Domicilio(empresa.Calle, empresa.CodigoPostal, empresa.Poblacion, empresa.Provincia, empresa.Pais));
        if (carta.PuedeEmitirDeca(_reloj) is { EsFallo: true } no)
        {
            return Resultado.Fallo<CartaPorteDto>(no.Error);
        }

        var direccion = await _ajustes.ObtenerTextoAsync(empresa.GrupoId, empresaId, CatalogoAjustes.TransporteDireccionDeca, ct).ConfigureAwait(false);
        if (string.IsNullOrWhiteSpace(direccion))
        {
            return Resultado.Fallo<CartaPorteDto>(Error.Validacion("cartaporte.deca_sin_direccion",
                "Falta la dirección de internet desde la que se descargan los DeCA: ponla en Parámetros › Ajustes › Transporte."));
        }

        var clave = DireccionDeca.NuevaClave();
        var r = carta.EmitirDeca(clave, DireccionDeca.Componer(direccion, empresaId, clave), _reloj);
        if (r.EsCorrecto)
        {
            r = _ficheros.Generar(carta, empresa);
        }

        if (r.EsFallo)
        {
            return Resultado.Fallo<CartaPorteDto>(r.Error);
        }

        await _unidadDeTrabajo.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(CartaPorteDto.Desde(carta));
    }
}

/// <summary>Un fichero de DeCA para descargar.</summary>
public sealed record DescargaDeca(string Nombre, byte[] Contenido);

/// <summary>Caso de uso: descargar un DeCA, desde el ERP o con la dirección de su código QR.</summary>
public sealed class DescargarDeca
{
    private readonly IConsultaCartasPorte _consulta;
    private readonly IReloj _reloj;

    public DescargarDeca(IConsultaCartasPorte consulta, IReloj reloj)
    {
        _consulta = consulta;
        _reloj = reloj;
    }

    /// <summary>Lo mismo si la dirección está mal que si ya ha pasado su plazo.</summary>
    public static Error NoSePuede() => Error.NoEncontrado("deca.no_encontrado", "Este documento no existe o ya no se puede descargar.");

    /// <summary>El que está en vigor, sin identificarse: basta con tener su dirección.</summary>
    public async Task<Resultado<DescargaDeca>> PublicaAsync(string clave, CancellationToken ct = default)
    {
        var carta = clave is { Length: > 0 and <= CartaPorte.LongitudMaximaClaveDeca } ? await _consulta.PorClaveDecaAsync(clave, ct).ConfigureAwait(false) : null;
        return carta?.Deca is not { } deca || deca.DescargaHasta < _reloj.Hoy
            ? Resultado.Fallo<DescargaDeca>(NoSePuede())
            : await LeerAsync(carta, null, ct).ConfigureAwait(false);
    }

    /// <summary>Cualquiera de los ficheros de una carta.</summary>
    public async Task<Resultado<DescargaDeca>> VersionAsync(Guid cartaPorteId, int version, CancellationToken ct = default)
    {
        var carta = await _consulta.ObtenerAsync(cartaPorteId, ct).ConfigureAwait(false);
        return carta is null ? Resultado.Fallo<DescargaDeca>(ObtenerCartaPorte.NoEncontrada()) : await LeerAsync(carta, version, ct).ConfigureAwait(false);
    }

    private async Task<Resultado<DescargaDeca>> LeerAsync(CartaPorteDto carta, int? version, CancellationToken ct) =>
        await _consulta.FicheroDecaAsync(carta.Id, version, ct).ConfigureAwait(false) is { } contenido
            ? Resultado.Ok(new DescargaDeca(Nombre(carta, version), contenido))
            : Resultado.Fallo<DescargaDeca>(Error.NoEncontrado("deca.no_encontrado", "Este DeCA no se ha emitido."));

    /// <summary>El nombre del fichero: «DeCA-2026-000012.pdf».</summary>
    public static string Nombre(CartaPorteDto carta, int? version = null)
    {
        ArgumentNullException.ThrowIfNull(carta);
        return $"DeCA-{carta.NumeroCompleto.Replace('/', '-')}{(version is { } v && v < carta.Deca?.Version ? $"-v{v}" : string.Empty)}.pdf";
    }
}
