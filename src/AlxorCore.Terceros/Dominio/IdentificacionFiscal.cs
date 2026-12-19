using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Terceros.Dominio;

/// <summary>
/// Cómo se identifica fiscalmente un tercero, deducido de su NIF, su NIF-IVA y el país de su ficha. Es
/// lo que decide a qué <see cref="Sujeto"/> pertenece: un identificador ⇒ un sujeto por grupo.
/// </summary>
/// <param name="Tipo">Persona física o jurídica. Solo es concluyente con un NIF español (<see cref="Concluyente"/>).</param>
/// <param name="TipoIdentificador">Clase de identificador.</param>
/// <param name="Identificador">Identificador normalizado (sin separadores, en mayúsculas); null si no tiene.</param>
/// <param name="PaisEmisor">País que emite el identificador (código del IVA: GR → EL).</param>
public sealed record IdentificacionFiscal(TipoSujeto Tipo, TipoIdentificadorFiscal TipoIdentificador, string? Identificador, string PaisEmisor)
{
    /// <summary>¿El tipo de persona sale del propio NIF (DNI/NIE/K-L-M = física, CIF = jurídica)?</summary>
    public bool Concluyente => TipoIdentificador is TipoIdentificadorFiscal.Nif or TipoIdentificadorFiscal.Nie;

    /// <summary>
    /// Clasifica la identificación de un tercero.
    /// <list type="bullet">
    /// <item>NIF español válido (también con el prefijo ES): NIF o NIE, persona física o jurídica según su forma.</item>
    /// <item>Con prefijo de otro Estado de la UE (DE123…, FR…): NIF-IVA de ese país.</item>
    /// <item>Ficha de España con un NIF que no cuadra: error <c>tercero.nif_invalido</c> si
    ///   <paramref name="validar"/> (al darlo de alta o cambiarlo); si no, se guarda como «otro» para no
    ///   bloquear la edición de fichas antiguas.</item>
    /// <item>Ficha de otro país: NIF-IVA si es de la UE; «otro» identificador si no.</item>
    /// <item>Sin NIF ni NIF-IVA: sin identificar (cada ficha tendrá su propio sujeto).</item>
    /// </list>
    /// </summary>
    public static Resultado<IdentificacionFiscal> Clasificar(string? nif, string? nifIva, string? pais, bool validar = true)
    {
        var paisFicha = PaisesUe.Normalizar(pais);
        if (paisFicha.Length == 0)
        {
            paisFicha = "ES";
        }

        var valor = Nif.Compactar(nif);
        if (valor.Length == 0)
        {
            valor = Nif.Compactar(nifIva);
        }

        if (valor.Length == 0)
        {
            return Resultado.Ok(new IdentificacionFiscal(TipoSujeto.Juridica, TipoIdentificadorFiscal.SinIdentificar, null, paisFicha));
        }

        if (valor.Length == 11 && valor.StartsWith("ES", StringComparison.Ordinal) && Nif.Clasificar(valor[2..]) is not null)
        {
            valor = valor[2..];
        }

        if (Nif.Clasificar(valor) is { } clase)
        {
            return Resultado.Ok(new IdentificacionFiscal(
                clase == ClaseNif.Cif ? TipoSujeto.Juridica : TipoSujeto.Fisica,
                clase == ClaseNif.Nie ? TipoIdentificadorFiscal.Nie : TipoIdentificadorFiscal.Nif,
                valor,
                "ES"));
        }

        if (valor.Length > 2 && char.IsAsciiLetter(valor[0]) && char.IsAsciiLetter(valor[1]))
        {
            var prefijo = PaisesUe.Normalizar(valor[..2]);
            if (prefijo != "ES" && PaisesUe.Contiene(prefijo))
            {
                return Resultado.Ok(new IdentificacionFiscal(TipoSujeto.Juridica, TipoIdentificadorFiscal.NifIva, prefijo + valor[2..], prefijo));
            }
        }

        if (paisFicha == "ES")
        {
            if (validar)
            {
                return Resultado.Fallo<IdentificacionFiscal>(Error.Validacion(
                    "tercero.nif_invalido",
                    $"El NIF «{valor}» no es válido: revisa la letra o el dígito de control. Si es un identificador de otro país, indica el país en la dirección."));
            }

            return Resultado.Ok(new IdentificacionFiscal(TipoSujeto.Juridica, TipoIdentificadorFiscal.Otro, valor, "ES"));
        }

        return Resultado.Ok(PaisesUe.Contiene(paisFicha)
            ? new IdentificacionFiscal(TipoSujeto.Juridica, TipoIdentificadorFiscal.NifIva, valor, paisFicha)
            : new IdentificacionFiscal(TipoSujeto.Juridica, TipoIdentificadorFiscal.Otro, valor, paisFicha));
    }
}

/// <summary>
/// Un <i>rol</i> de un <see cref="Sujeto"/> (cliente, proveedor, agricultor). El nombre (razón social) y
/// el NIF son de la identidad y se comparten entre todos los roles del mismo sujeto; el nombre
/// comercial es propio de cada rol.
/// </summary>
public interface IRolDeSujeto
{
    Guid Id { get; }

    Guid GrupoId { get; }

    Guid? SujetoId { get; }

    string Nombre { get; }

    string? NifFiscal { get; }

    /// <summary>Copia en el rol la razón social y el NIF de su identidad (cuando cambian desde otro rol o desde el sujeto).</summary>
    void CambiarIdentidad(string nombre, string? nifFiscal, IReloj reloj);

    /// <summary>Vincula el rol a su sujeto.</summary>
    void VincularSujeto(Guid? sujetoId);
}
