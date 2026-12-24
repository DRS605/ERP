using System.Globalization;
using System.Text;
using AlxorCore.Documentos.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Terceros.Aplicacion;
using AlxorCore.Terceros.Dominio;

namespace AlxorCore.Informes.Aplicacion;

// ---------------------------------------------------------------------------
// Correspondencia con los terceros del listado (T7e3b): etiquetas postales sobre hojas A4 adhesivas y la lista
// de destinatarios de un mailing, que respeta el consentimiento de comunicaciones comerciales (art. 21 LSSI).
// Los dos parten de los mismos filtros que el listado de terceros.
// ---------------------------------------------------------------------------

/// <summary>A qué dirección van las etiquetas: la fiscal de la ficha o la de envío predeterminada (si no tiene, la fiscal).</summary>
public enum DireccionEtiqueta
{
    Fiscal,
    Envio,
}

/// <summary>
/// Cómo se imprimen las etiquetas: formato de la hoja (<see cref="FormatosEtiquetas"/>), dirección, si llevan
/// «A/A» la persona de contacto, si encabezan con el nombre comercial, la posición de la primera etiqueta en la
/// primera hoja (para aprovechar una hoja empezada) y las copias de cada una.
/// </summary>
public sealed record OpcionesEtiquetasTerceros(
    string? Formato = null,
    DireccionEtiqueta Direccion = DireccionEtiqueta.Fiscal,
    bool ConContacto = true,
    bool NombreComercial = false,
    int Posicion = 1,
    int Copias = 1)
{
    /// <summary>Comprueba las opciones y devuelve el formato de hoja elegido.</summary>
    public Resultado<FormatoEtiquetas> Validar()
    {
        var formato = string.IsNullOrWhiteSpace(Formato) ? FormatosEtiquetas.Buscar(FormatosEtiquetas.Defecto) : FormatosEtiquetas.Buscar(Formato);
        if (formato is null)
        {
            return Resultado.Fallo<FormatoEtiquetas>(Error.Validacion("etiquetas.formato_invalido",
                $"El formato de etiquetas no existe; selecciona uno de estos: {string.Join(", ", FormatosEtiquetas.Todos.Select(f => f.Codigo))}."));
        }

        if (Posicion < 1 || Posicion > formato.PorHoja)
        {
            return Resultado.Fallo<FormatoEtiquetas>(Error.Validacion("etiquetas.posicion_invalida",
                $"La primera etiqueta va entre la posición 1 y la {formato.PorHoja} de la hoja."));
        }

        if (Copias < 1 || Copias > GenerarPdfEtiquetas.MaximoCopias)
        {
            return Resultado.Fallo<FormatoEtiquetas>(Error.Validacion("etiquetas.copias_invalidas",
                $"Las copias de cada etiqueta van de 1 a {GenerarPdfEtiquetas.MaximoCopias}."));
        }

        return Resultado.Ok(formato);
    }
}

/// <summary>La etiqueta de un tercero, línea a línea; <see cref="DeEnvio"/> si lleva su dirección de envío.</summary>
public sealed record EtiquetaTerceroDto(Guid Id, string? Codigo, string Nombre, IReadOnlyList<string> Lineas, bool DeEnvio);

/// <summary>
/// Las etiquetas de los terceros del listado, en su orden, y los que no salen por no tener dirección. Cada
/// etiqueta se imprime <see cref="Copias"/> veces seguidas, desde la <see cref="Posicion"/> de la primera hoja.
/// </summary>
public sealed record EtiquetasTercerosDto(
    ClaseListadoTerceros Clase,
    string Titulo,
    FormatoEtiquetas Formato,
    DireccionEtiqueta Direccion,
    int Posicion,
    int Copias,
    IReadOnlyList<string> Filtros,
    IReadOnlyList<EtiquetaTerceroDto> Etiquetas,
    IReadOnlyList<string> SinDireccion)
{
    /// <summary>Etiquetas que se imprimen, con las copias.</summary>
    public int TotalEtiquetas => Etiquetas.Count * Copias;

    /// <summary>Hojas que ocupan desde la posición inicial.</summary>
    public int Hojas => TotalEtiquetas == 0 ? 0 : (int)Math.Ceiling((Posicion - 1 + TotalEtiquetas) / (double)Formato.PorHoja);
}

/// <summary>
/// Opciones del mailing. <see cref="IncluirSinIndicar"/> añade a los clientes con relación previa que no se han
/// opuesto (art. 21.2 LSSI: productos o servicios similares a los contratados); nunca a potenciales ni a proveedores.
/// </summary>
public sealed record OpcionesMailingTerceros(bool IncluirSinIndicar = false);

/// <summary>Un destinatario del mailing: el email al que se le escribe y con qué nombre se le saluda.</summary>
public sealed record DestinatarioMailingDto(
    Guid Id, string? Codigo, string Nombre, string Email, string? Contacto, string? Poblacion, string? Provincia,
    ComunicacionesComerciales Comunicaciones, DateOnly? FechaComunicaciones);

/// <summary>Terceros del listado que se quedan fuera del mailing y por qué (cada uno cuenta una sola vez).</summary>
public sealed record ExcluidosMailingDto(int Rechazan, int SinConsentimiento, int SinEmail, int Repetidos)
{
    public int Total => Rechazan + SinConsentimiento + SinEmail + Repetidos;
}

/// <summary>
/// Destinatarios de un mailing a los terceros del listado: solo los que aceptan comunicaciones comerciales (y, si se
/// pide, los clientes sin indicar), con email y sin repetir el mismo email. <see cref="Total"/> son los del listado.
/// </summary>
public sealed record MailingTercerosDto(
    ClaseListadoTerceros Clase,
    string Titulo,
    DateOnly Fecha,
    bool IncluyeSinIndicar,
    IReadOnlyList<string> Filtros,
    int Total,
    IReadOnlyList<DestinatarioMailingDto> Destinatarios,
    ExcluidosMailingDto Excluidos);

public sealed partial class ConsultarListadoTerceros
{
    /// <summary>Las etiquetas de los terceros del listado con estos filtros.</summary>
    public async Task<Resultado<EtiquetasTercerosDto>> EtiquetasAsync(Guid empresaId, Guid grupoId, FiltroListadoTerceros filtro,
        OpcionesEtiquetasTerceros opciones, IReadOnlyCollection<Guid>? actividadesPermitidas = null, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(opciones);
        var formato = opciones.Validar();
        if (formato.EsFallo)
        {
            return Resultado.Fallo<EtiquetasTercerosDto>(formato.Error);
        }

        var datos = await CargarAsync(empresaId, grupoId, filtro, actividadesPermitidas, ct).ConfigureAwait(false);
        return datos.EsFallo
            ? Resultado.Fallo<EtiquetasTercerosDto>(datos.Error)
            : ComponerEtiquetas(datos.Valor.Listado, datos.Valor.Contactos, opciones, formato.Valor);
    }

    /// <summary>Los destinatarios del mailing a los terceros del listado con estos filtros.</summary>
    public async Task<Resultado<MailingTercerosDto>> MailingAsync(Guid empresaId, Guid grupoId, FiltroListadoTerceros filtro,
        OpcionesMailingTerceros opciones, IReadOnlyCollection<Guid>? actividadesPermitidas = null, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(filtro);
        ArgumentNullException.ThrowIfNull(opciones);
        if (opciones.IncluirSinIndicar && !filtro.EsDeClientes)
        {
            return Resultado.Fallo<MailingTercerosDto>(Error.Validacion("informe.mailing_sin_indicar_solo_clientes",
                "Sin consentimiento solo se puede escribir a clientes con relación previa; a proveedores y acreedores, solo si aceptan."));
        }

        var datos = await CargarAsync(empresaId, grupoId, filtro, actividadesPermitidas, ct).ConfigureAwait(false);
        return datos.EsFallo
            ? Resultado.Fallo<MailingTercerosDto>(datos.Error)
            : Resultado.Ok(ComponerMailing(datos.Valor.Listado, datos.Valor.Contactos, opciones));
    }

    /// <summary>Compone las etiquetas del listado: una por tercero con dirección, en el orden del listado.</summary>
    public static Resultado<EtiquetasTercerosDto> ComponerEtiquetas(ListadoTercerosDto listado, IReadOnlyDictionary<Guid, ContactabilidadDto> contactos,
        OpcionesEtiquetasTerceros opciones, FormatoEtiquetas formato)
    {
        ArgumentNullException.ThrowIfNull(listado);
        ArgumentNullException.ThrowIfNull(contactos);
        ArgumentNullException.ThrowIfNull(opciones);
        ArgumentNullException.ThrowIfNull(formato);

        var etiquetas = new List<EtiquetaTerceroDto>();
        var sinDireccion = new List<string>();
        foreach (var l in listado.Grupos.SelectMany(g => g.Terceros))
        {
            var contacto = l.SujetoId is { } s && contactos.TryGetValue(s, out var c) ? c : null;
            var etiqueta = Etiqueta(l, contacto, opciones);
            if (etiqueta is null)
            {
                sinDireccion.Add(string.IsNullOrWhiteSpace(l.Codigo) ? l.Nombre : $"{l.Codigo} · {l.Nombre}");
            }
            else
            {
                etiquetas.Add(etiqueta);
            }
        }

        var total = etiquetas.Count * opciones.Copias;
        if (total > GenerarPdfEtiquetas.MaximoEtiquetas)
        {
            return Resultado.Fallo<EtiquetasTercerosDto>(Error.Validacion("etiquetas.demasiadas",
                $"No se pueden imprimir más de {GenerarPdfEtiquetas.MaximoEtiquetas} etiquetas a la vez y la selección contiene {total}: reduce el filtro o las copias."));
        }

        return Resultado.Ok(new EtiquetasTercerosDto(listado.Clase, $"Etiquetas de {Plural(listado.Clase)}", formato, opciones.Direccion,
            opciones.Posicion, opciones.Copias, listado.Filtros, etiquetas, sinDireccion));
    }

    /// <summary>
    /// La etiqueta de un tercero: nombre (o el comercial), el nombre de la dirección de envío, «A/A» la persona de
    /// contacto (la de la dirección de envío o la principal), calle, código postal y población, la provincia si no
    /// es la misma población y el país si no es España. Null si no tiene dirección.
    /// </summary>
    public static EtiquetaTerceroDto? Etiqueta(LineaListadoTercerosDto l, ContactabilidadDto? contacto, OpcionesEtiquetasTerceros opciones)
    {
        ArgumentNullException.ThrowIfNull(l);
        ArgumentNullException.ThrowIfNull(opciones);

        // La dirección de envío predeterminada; si no hay, la primera de envío.
        var envio = opciones.Direccion == DireccionEtiqueta.Envio
            ? contacto?.Direcciones.Where(d => d.Uso == UsoDireccion.Envio).OrderByDescending(d => d.Predeterminada).FirstOrDefault()
            : null;
        var (calle, cp, poblacion, provincia, pais) = envio is not null
            ? (Texto(envio.Calle), Texto(envio.CodigoPostal), Texto(envio.Poblacion), Texto(envio.Provincia), Texto(envio.Pais))
            : (l.Calle, l.CodigoPostal, l.Poblacion, l.Provincia, l.Pais);
        if (calle is null && cp is null && poblacion is null)
        {
            return null;
        }

        var nombre = opciones.NombreComercial && l.NombreComercial is { } comercial ? comercial : l.Nombre;
        var lineas = new List<string> { nombre };
        if (Texto(envio?.Nombre) is { } lugar && !string.Equals(lugar, nombre, StringComparison.OrdinalIgnoreCase))
        {
            lineas.Add(lugar);
        }

        if (opciones.ConContacto && (Texto(envio?.Contacto) ?? NombreContactoPrincipal(contacto)) is { } persona)
        {
            lineas.Add($"A/A {persona}");
        }

        if (calle is not null)
        {
            lineas.Add(calle);
        }

        var localidad = string.Join(' ', new[] { cp, poblacion }.Where(x => x is not null));
        if (localidad.Length > 0)
        {
            lineas.Add(localidad);
        }

        if (provincia is not null && !MismaProvincia(provincia, poblacion))
        {
            lineas.Add(provincia);
        }

        var codigoPais = pais is null ? "ES" : pais.ToUpperInvariant();
        if (codigoPais != "ES")
        {
            lineas.Add(CuentaIban.NombrePais(codigoPais).ToUpperInvariant());
        }

        return new EtiquetaTerceroDto(l.Id, l.Codigo, l.Nombre, lineas, envio is not null);
    }

    /// <summary>
    /// Los destinatarios del mailing en el orden del listado. Fuera quedan, por este orden: los que no aceptan
    /// comunicaciones comerciales; los que no lo indican (salvo los clientes no potenciales, si se pide); los que
    /// no tienen email; y los que repiten un email que ya va.
    /// </summary>
    public static MailingTercerosDto ComponerMailing(ListadoTercerosDto listado, IReadOnlyDictionary<Guid, ContactabilidadDto> contactos, OpcionesMailingTerceros opciones)
    {
        ArgumentNullException.ThrowIfNull(listado);
        ArgumentNullException.ThrowIfNull(contactos);
        ArgumentNullException.ThrowIfNull(opciones);

        var sinIndicarValen = opciones.IncluirSinIndicar && listado.Clase == ClaseListadoTerceros.Clientes;
        var destinatarios = new List<DestinatarioMailingDto>();
        var vistos = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        int rechazan = 0, sinConsentimiento = 0, sinEmail = 0, repetidos = 0, total = 0;
        foreach (var l in listado.Grupos.SelectMany(g => g.Terceros))
        {
            total++;
            if (l.Comunicaciones == ComunicacionesComerciales.Rechaza)
            {
                rechazan++;
            }
            else if (l.Comunicaciones == ComunicacionesComerciales.SinIndicar && !(sinIndicarValen && !l.Potencial))
            {
                sinConsentimiento++;
            }
            else if (l.Email is null)
            {
                sinEmail++;
            }
            else if (!vistos.Add(l.Email.Trim()))
            {
                repetidos++;
            }
            else
            {
                var contacto = l.SujetoId is { } s && contactos.TryGetValue(s, out var c) ? c : null;
                destinatarios.Add(new DestinatarioMailingDto(l.Id, l.Codigo, l.Nombre, l.Email.Trim(), NombreContactoPrincipal(contacto),
                    l.Poblacion, l.Provincia, l.Comunicaciones, l.FechaComunicaciones));
            }
        }

        return new MailingTercerosDto(listado.Clase, $"Mailing a {Plural(listado.Clase)}", listado.Fecha, sinIndicarValen, listado.Filtros, total,
            destinatarios, new ExcluidosMailingDto(rechazan, sinConsentimiento, sinEmail, repetidos));
    }

    /// <summary>El nombre de la persona de contacto principal (o de la primera), sin el cargo.</summary>
    public static string? NombreContactoPrincipal(ContactabilidadDto? contacto)
    {
        var c = contacto?.Contactos.FirstOrDefault(x => x.Principal) ?? (contacto is { Contactos.Count: > 0 } ? contacto.Contactos[0] : null);
        return Texto(c?.Nombre);
    }

    private static string? Texto(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}

/// <summary>Impresos de correspondencia: las hojas de etiquetas y el CSV del mailing para combinar correspondencia.</summary>
public static class ImpresoCorrespondenciaTerceros
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    /// <summary>Las hojas de etiquetas, con las copias de cada una seguidas.</summary>
    public static HojasEtiquetasPdf Hojas(EtiquetasTercerosDto etiquetas, DateOnly fecha)
    {
        ArgumentNullException.ThrowIfNull(etiquetas);
        var lineas = etiquetas.Etiquetas.SelectMany(e => Enumerable.Repeat(e.Lineas, etiquetas.Copias)).ToList();
        return new HojasEtiquetasPdf(etiquetas.Titulo, etiquetas.Formato, lineas, etiquetas.Posicion,
            NombreArchivo(etiquetas.Clase, fecha, "etiquetas", "pdf"));
    }

    /// <summary>CSV para combinar correspondencia: separador «;», un destinatario por fila y el email delante.</summary>
    public static string Csv(MailingTercerosDto mailing)
    {
        ArgumentNullException.ThrowIfNull(mailing);
        var sb = new StringBuilder("Email;Nombre;Contacto;Código;Población;Provincia;Comunicaciones comerciales;Fecha comunicaciones\n");
        foreach (var d in mailing.Destinatarios)
        {
            var celdas = new[]
            {
                d.Email, d.Nombre, d.Contacto ?? "", d.Codigo ?? "", d.Poblacion ?? "", d.Provincia ?? "",
                ConsultarListadoTerceros.NombreComunicaciones(d.Comunicaciones), d.FechaComunicaciones is { } f ? f.ToString("dd/MM/yyyy", Inv) : "",
            };
            sb.Append(string.Join(';', celdas.Select(Escapar))).Append('\n');
        }

        return sb.ToString();
    }

    /// <summary>«etiquetas-clientes-20261221.pdf», «mailing-proveedores-20261221.csv»…</summary>
    public static string NombreArchivo(ClaseListadoTerceros clase, DateOnly fecha, string que, string extension) =>
        $"{que}-{GenerarPdfFicha.Slug(ConsultarListadoTerceros.Plural(clase))}-{fecha.ToString("yyyyMMdd", Inv)}.{extension}";

    private static string Escapar(string valor) =>
        valor.Contains(';', StringComparison.Ordinal) || valor.Contains('"', StringComparison.Ordinal) || valor.Contains('\n', StringComparison.Ordinal)
            ? "\"" + valor.Replace("\"", "\"\"", StringComparison.Ordinal) + "\""
            : valor;
}
