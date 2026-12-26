using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Organizacion.Aplicacion.Puertos;
using AlxorCore.Recepcion.Aplicacion.Lectura;
using AlxorCore.Recepcion.Dominio;
using AlxorCore.Terceros.Aplicacion;

namespace AlxorCore.Recepcion.Aplicacion;

public sealed record FicheroEntrante(string Nombre, byte[] Contenido);

/// <summary>Los ficheros que llegan juntos, en un correo o subidos por un usuario.</summary>
/// <param name="Quien">Quien los sube. Null si llegan por correo.</param>
public sealed record Remesa(OrigenRecepcion Origen, string? Remitente, string? Asunto, string? Quien, IReadOnlyList<FicheroEntrante> Ficheros);

/// <param name="Repetida">Una que ya se había recibido antes.</param>
/// <param name="Repetidas">Cuántas de las que llegan ya se habían recibido.</param>
/// <param name="NoAdmitidos">Los ficheros que no se han podido recoger, con su motivo.</param>
/// <param name="Motivo">Por qué no se ha recogido el último de ellos.</param>
public sealed record ResultadoEntrada(IReadOnlyList<FacturaRecibida> Nuevas, FacturaRecibidaDto? Repetida, int Repetidas, IReadOnlyList<string> NoAdmitidos, Error? Motivo);

/// <summary>
/// Da entrada a las facturas de proveedor: lee sus datos, reconoce al proveedor y descarta las que ya se recibieron. Un correo puede traer varias facturas; la electrónica y su PDF son la misma.
/// No guarda: lo hace quien la llama.
/// </summary>
public sealed class EntradaDeFacturas
{
    public const string FormatosAdmitidos = "El documento debe ser un PDF, una imagen (JPG, PNG o WebP) o una factura electrónica (Facturae, UBL o CII).";

    /// <summary>Las imágenes de un correo que ocupan menos son su firma o su logotipo.</summary>
    private const int ImagenMinima = 60 * 1024;

    private readonly IRepositorioFacturasRecibidas _facturas;
    private readonly IUnidadDeTrabajoRecepcion _unidad;
    private readonly ILectorPdf _pdf;
    private readonly IConsultaProveedores _proveedores;
    private readonly IConsultaEmpresas _empresas;
    private readonly IReloj _reloj;

    public EntradaDeFacturas(IRepositorioFacturasRecibidas facturas, IUnidadDeTrabajoRecepcion unidad, ILectorPdf pdf, IConsultaProveedores proveedores, IConsultaEmpresas empresas, IReloj reloj) =>
        (_facturas, _unidad, _pdf, _proveedores, _empresas, _reloj) = (facturas, unidad, pdf, proveedores, empresas, reloj);

    /// <summary>Un fichero ya leído.</summary>
    private sealed record Leido(FicheroEntrante Fichero, string Tipo, IReadOnlyList<FacturaLeida> Facturas, string? Texto)
    {
        public bool Electronica => Facturas.Count > 0 && Facturas[0].Electronica;

        /// <summary>Un PDF del que se ha leído algo que solo tiene una factura.</summary>
        public bool PareceFactura => Electronica || Facturas.Any(f => f is { Total: not null, Numero: not null });
    }

    public async Task<ResultadoEntrada> RecibirAsync(Guid empresaId, Remesa remesa, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(remesa);
        var propio = (await _empresas.ObtenerAsync(empresaId, ct).ConfigureAwait(false))?.Nif;
        var leidos = new List<Leido>();
        var noAdmitidos = new List<string>();
        Error? motivo = null;
        foreach (var fichero in remesa.Ficheros)
        {
            var (leido, error) = Abrir(fichero, propio);
            if (leido is not null)
            {
                leidos.Add(leido);
            }
            else if (error is not null)
            {
                noAdmitidos.Add($"{fichero.Nombre}: {error.Mensaje}");
                motivo = error;
            }
        }

        // Dos lecturas del buzón a la vez no deben dar entrada dos veces al mismo documento.
        await _unidad.BloquearAsync(Turnos.De("recepcion", empresaId), ct).ConfigureAwait(false);
        var nuevas = new List<FacturaRecibida>();
        FacturaRecibidaDto? repetida = null;
        var repetidas = 0;
        foreach (var (principal, acompanan) in Agrupar(leidos, remesa.Origen))
        {
            for (var orden = 0; orden < Math.Max(1, principal.Facturas.Count); orden++)
            {
                var huella = ArchivoRecibido.HuellaDe(principal.Fichero.Contenido, orden);
                if (await _facturas.ConHuellaAsync(empresaId, [huella], ct).ConfigureAwait(false) is { } ya)
                {
                    repetida = ya;
                    repetidas++;
                    continue;
                }

                if (nuevas.Exists(n => n.Huella == huella))
                {
                    continue;
                }

                var creada = FacturaRecibida.Recibir(empresaId, remesa.Origen, remesa.Remitente, remesa.Asunto, FicheroRecibido.Nombre(principal.Fichero.Nombre, FacturaRecibida.LongitudMaximaArchivo), principal.Tipo,
                    principal.Fichero.Contenido, _reloj, remesa.Quien, orden);
                if (creada.EsFallo)
                {
                    motivo = creada.Error;
                    noAdmitidos.Add($"{principal.Fichero.Nombre}: {creada.Error.Mensaje}");
                    break;
                }

                foreach (var otro in acompanan)
                {
                    creada.Valor.Acompanar(otro.Fichero.Nombre, otro.Tipo, otro.Fichero.Contenido);
                }

                var leida = orden < principal.Facturas.Count ? principal.Facturas[orden] : new FacturaLeida();
                creada.Valor.Leer(leida, principal.Texto ?? acompanan.Select(a => a.Texto).FirstOrDefault(t => t is not null));
                await ReconocerAsync(creada.Valor, propio, ct).ConfigureAwait(false);
                _facturas.Agregar(creada.Valor);
                nuevas.Add(creada.Valor);
            }
        }

        return new ResultadoEntrada(nuevas, repetida, repetidas, noAdmitidos, motivo);
    }

    /// <summary>Lee la que se recibió cuando el programa todavía no leía los documentos.</summary>
    /// <returns>Si se ha leído ahora.</returns>
    public async Task<bool> LeerAsync(FacturaRecibida factura, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(factura);
        if (factura.Leida is not null)
        {
            return false;
        }

        var propio = (await _empresas.ObtenerAsync(factura.EmpresaId, ct).ConfigureAwait(false))?.Nif;
        var (leido, _) = Abrir(new FicheroEntrante(factura.NombreArchivo, factura.Contenido), propio);
        factura.Leer(leido?.Facturas.Count > 0 ? leido.Facturas[0] : new FacturaLeida(), leido?.Texto);
        await ReconocerAsync(factura, propio, ct).ConfigureAwait(false);
        return true;
    }

    /// <summary>
    /// De quién es. Por su NIF; si el documento no lo dice, por el correo que la envía, si es de un solo proveedor o si todo lo que ha enviado hasta ahora se ha registrado al mismo.
    /// </summary>
    private async Task ReconocerAsync(FacturaRecibida factura, string? propio, CancellationToken ct)
    {
        var leida = factura.Leida;
        List<string> nifs = leida?.Nif is { } suyo ? [Nif.Compactar(suyo)] : [];
        if (leida is { Electronica: false } && factura.Texto is { } texto)
        {
            nifs.AddRange(LectorFacturaPdf.Nifs(texto).Where(n => n != propio));
        }

        var remitente = factura.Origen == OrigenRecepcion.Correo ? factura.RemitenteCorreo : null;
        if (nifs.Count == 0 && remitente is null)
        {
            return;
        }

        var candidatos = await _proveedores.IdentificarAsync(nifs.Distinct(StringComparer.Ordinal).ToList(), remitente, ct).ConfigureAwait(false);
        var porNif = candidatos.Where(c => c.Nif is not null).ToList();
        // Uno solo; o, si el documento cita varios, el del primero que aparece. Los de baja, los últimos.
        var elegido = porNif.OrderByDescending(c => c.Activo).ThenBy(c => nifs.FindIndex(n => MismoNif(n, c.Nif!))).FirstOrDefault();
        if (elegido is null && remitente is not null)
        {
            // Con un NIF en el documento que no es de nadie, el correo solo vale para una ficha a la que le falta el NIF.
            var porCorreo = candidatos.Where(c => c.Activo && (nifs.Count == 0 || !c.ConNif)).ToList();
            elegido = porCorreo.Count == 1 ? porCorreo[0] : null;
            if (elegido is null && nifs.Count == 0 && await _facturas.ProveedorDeRemitenteAsync(factura.EmpresaId, remitente, ct).ConfigureAwait(false) is { } anterior
                && await _proveedores.ObtenerAsync(anterior, ct).ConfigureAwait(false) is { } p)
            {
                factura.Reconocer(p.Id, p.Nombre);
                return;
            }
        }

        if (elegido is not null)
        {
            factura.Reconocer(elegido.Id, elegido.Nombre);
        }
    }

    private static bool MismoNif(string a, string b) => a == b || $"ES{a}" == b || $"ES{b}" == a;

    private (Leido? Leido, Error? Error) Abrir(FicheroEntrante fichero, string? nifPropio)
    {
        var contenido = fichero.Contenido;
        if (contenido.Length == 0)
        {
            return (null, Error.Validacion("recepcion.contenido_vacio", "El documento está vacío."));
        }

        if (contenido.Length > FacturaRecibida.TamanoMaximo)
        {
            return (null, Error.Validacion("recepcion.contenido_grande", $"El documento supera los {FacturaRecibida.TamanoMaximo / 1024 / 1024} MB."));
        }

        var tipo = FicheroRecibido.TipoDe(contenido);
        if (tipo == "application/pdf")
        {
            if (_pdf.Leer(contenido) is not { } documento)
            {
                return (new Leido(fichero, tipo, [new FacturaLeida()], null), null);
            }

            // Un PDF Factur-X lleva dentro la factura electrónica: sus datos son los buenos.
            var dentro = documento.Xml.Select(LectorFacturaElectronica.Leer).FirstOrDefault(f => f.Count > 0);
            return (new Leido(fichero, tipo, dentro ?? [LectorFacturaPdf.Leer(documento, nifPropio)], documento.Texto), null);
        }

        if (tipo is not null && tipo.StartsWith("image/", StringComparison.Ordinal))
        {
            return (new Leido(fichero, tipo, [new FacturaLeida()], null), null);
        }

        var electronica = LectorFacturaElectronica.Leer(contenido);
        return electronica.Count > 0 ? (new Leido(fichero, "application/xml", electronica, null), null) : (null, Error.Validacion("recepcion.formato", FormatosAdmitidos));
    }

    /// <summary>Qué ficheros son la misma factura.</summary>
    private static List<(Leido Principal, List<Leido> Acompanan)> Agrupar(List<Leido> leidos, OrigenRecepcion origen)
    {
        var electronicas = leidos.Where(l => l.Tipo == "application/xml").ToList();
        var pdfs = leidos.Where(l => l.Tipo == "application/pdf").ToList();
        var imagenes = leidos.Where(l => l.Tipo.StartsWith("image/", StringComparison.Ordinal)).ToList();
        var grupos = electronicas.ConvertAll(e => (Principal: e, Acompanan: new List<Leido>()));
        foreach (var pdf in pdfs)
        {
            var suya = grupos.Where(g => g.Principal.Facturas.Count == 1 && EsLaMisma(g.Principal, pdf)).Select(g => g.Acompanan).FirstOrDefault()
                ?? (electronicas.Count == 1 && pdfs.Count == 1 && electronicas[0].Facturas.Count == 1 ? grupos[0].Acompanan : null);
            if (suya is not null)
            {
                suya.Add(pdf);
            }
            else
            {
                grupos.Add((pdf, []));
            }
        }

        if (origen == OrigenRecepcion.Manual)
        {
            grupos.AddRange(imagenes.Select(i => (i, new List<Leido>())));
            return grupos;
        }

        // De un correo, una imagen solo es la factura si no hay otra cosa.
        if (grupos.Count == 0)
        {
            return imagenes.Where(i => i.Fichero.Contenido.Length >= ImagenMinima).Select(i => (i, new List<Leido>())).ToList();
        }

        // Los PDF de un correo con una sola factura que no tienen los datos de otra (el albarán, las condiciones) la acompañan. Uno escaneado podría ser otra factura.
        var facturas = grupos.Where(g => g.Principal.PareceFactura).ToList();
        if (facturas.Count == 1)
        {
            var anexos = grupos.Where(g => !g.Principal.PareceFactura && g.Acompanan.Count == 0 && !string.IsNullOrWhiteSpace(g.Principal.Texto)).ToList();
            facturas[0].Acompanan.AddRange(anexos.Select(g => g.Principal));
            grupos.RemoveAll(anexos.Contains);
        }

        return grupos;
    }

    private static bool EsLaMisma(Leido electronica, Leido pdf) =>
        electronica.Facturas[0].Numero is { } numero && (string.Equals(pdf.Facturas.Select(f => f.Numero).FirstOrDefault(), numero, StringComparison.OrdinalIgnoreCase) || pdf.Texto?.Contains(numero, StringComparison.OrdinalIgnoreCase) == true)
        || string.Equals(Path.GetFileNameWithoutExtension(electronica.Fichero.Nombre), Path.GetFileNameWithoutExtension(pdf.Fichero.Nombre), StringComparison.OrdinalIgnoreCase);
}
