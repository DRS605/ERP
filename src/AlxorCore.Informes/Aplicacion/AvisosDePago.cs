using System.Net.Mail;
using AlxorCore.Documentos.Aplicacion;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Terceros.Aplicacion;
using AlxorCore.Tesoreria.Aplicacion;
using AlxorCore.Tesoreria.Dominio;

namespace AlxorCore.Informes.Aplicacion;

/// <summary>El aviso de una transferencia a un proveedor.</summary>
/// <param name="Correos">Las direcciones de su ficha para los avisos de pago.</param>
/// <param name="AvisadoEn">Cuándo se le envió.</param>
/// <param name="Motivo">Por qué no se puede enviar. Null si se puede.</param>
public sealed record AvisoDePagoDto(string Transferencia, string Proveedor, int Documentos, decimal Importe, IReadOnlyList<string> Correos, DateTimeOffset? AvisadoEn, string? Motivo);

/// <param name="Email">Null = las direcciones de la ficha del proveedor.</param>
public sealed record AvisoPorEnviar(string Transferencia, string? Email = null);

public sealed record EnviarAvisosPagoComando(IReadOnlyList<AvisoPorEnviar>? Avisos = null);

/// <summary>El resultado del envío de los avisos, con los que no han salido y su motivo.</summary>
public sealed record AvisosDePagoEnviadosDto(int Enviados, IReadOnlyList<string> Problemas, RemesaDePagoDto Remesa);

/// <summary>El aviso de pago a los proveedores: qué facturas se les pagan con cada transferencia de una remesa, en su idioma, en PDF y por correo.</summary>
public sealed class AvisosDePago
{
    private readonly GestionRemesasPago _remesas;
    private readonly IConsultaProveedores _proveedores;
    private readonly IDestinatariosCorreo _destinatarios;
    private readonly GenerarPdfFicha _pdf;
    private readonly CompositorCorreo _correo;

    public AvisosDePago(GestionRemesasPago remesas, IConsultaProveedores proveedores, IDestinatariosCorreo destinatarios, GenerarPdfFicha pdf, CompositorCorreo correo) =>
        (_remesas, _proveedores, _destinatarios, _pdf, _correo) = (remesas, proveedores, destinatarios, pdf, correo);

    /// <summary>Los avisos de una remesa, uno por transferencia.</summary>
    public async Task<Resultado<IReadOnlyList<AvisoDePagoDto>>> ListarAsync(Guid empresaId, Guid remesaId, CancellationToken ct = default)
    {
        var remesa = await _remesas.ObtenerAsync(empresaId, remesaId, ct).ConfigureAwait(false);
        if (remesa.EsFallo)
        {
            return Resultado.Fallo<IReadOnlyList<AvisoDePagoDto>>(remesa.Error);
        }

        var avisos = new List<AvisoDePagoDto>();
        foreach (var t in Transferencias(remesa.Valor))
        {
            var correos = t[0].ProveedorId is { } proveedor ? await CorreosAsync(proveedor, ct).ConfigureAwait(false) : [];
            avisos.Add(new AvisoDePagoDto(t[0].Transferencia, t[0].ProveedorNombre, t.Count, Total(t), correos, t[0].AvisadoEn, NoSeAvisa(remesa.Valor, t[0]) is { } motivo ? char.ToUpperInvariant(motivo[0]) + motivo[1..] : null));
        }

        return Resultado.Ok<IReadOnlyList<AvisoDePagoDto>>(avisos);
    }

    /// <param name="idioma">Null = el de la ficha del proveedor.</param>
    public async Task<Resultado<DocumentoPdf>> PdfAsync(Guid empresaId, Guid remesaId, string? transferencia, string? idioma = null, CancellationToken ct = default)
    {
        var remesa = await _remesas.ObtenerAsync(empresaId, remesaId, ct).ConfigureAwait(false);
        return remesa.EsFallo ? Resultado.Fallo<DocumentoPdf>(remesa.Error)
            : Transferencias(remesa.Valor).Find(t => t[0].Transferencia == transferencia) is not { } suya ? Resultado.Fallo<DocumentoPdf>(NoEsta)
            : await PdfAsync(empresaId, remesa.Valor, suya, idioma, ct).ConfigureAwait(false);
    }

    /// <summary>Envía los avisos por correo y anota a quién se ha avisado. Los que no se pueden enviar no impiden los demás.</summary>
    public async Task<Resultado<AvisosDePagoEnviadosDto>> EnviarAsync(Guid empresaId, Guid remesaId, EnviarAvisosPagoComando comando, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(comando);
        var pedidos = (comando.Avisos ?? []).DistinctBy(a => a.Transferencia).ToList();
        if (pedidos.Count == 0)
        {
            return Resultado.Fallo<AvisosDePagoEnviadosDto>(Error.Validacion("aviso_pago.sin_seleccion", "Selecciona los avisos que se van a enviar."));
        }

        var remesa = await _remesas.ObtenerAsync(empresaId, remesaId, ct).ConfigureAwait(false);
        if (remesa.EsFallo)
        {
            return Resultado.Fallo<AvisosDePagoEnviadosDto>(remesa.Error);
        }

        var suyas = Transferencias(remesa.Valor).ToDictionary(t => t[0].Transferencia);
        if (pedidos.Any(p => !suyas.ContainsKey(p.Transferencia)))
        {
            return Resultado.Fallo<AvisosDePagoEnviadosDto>(NoEsta);
        }

        var (enviados, problemas) = (new List<string>(), new List<string>());
        foreach (var pedido in pedidos)
        {
            var transferencia = suyas[pedido.Transferencia];
            if (await UnoAsync(empresaId, remesa.Valor, transferencia, pedido.Email, ct).ConfigureAwait(false) is { } problema)
            {
                problemas.Add($"{transferencia[0].ProveedorNombre}: {problema}");
            }
            else
            {
                enviados.Add(pedido.Transferencia);
            }
        }

        if (enviados.Count == 0)
        {
            return Resultado.Ok(new AvisosDePagoEnviadosDto(0, problemas, remesa.Valor));
        }

        // Los correos ya han salido: aunque quien lo pidió se haya ido, queda anotado.
        var anotada = await _remesas.AvisadoAsync(empresaId, remesaId, enviados, CancellationToken.None).ConfigureAwait(false);
        return anotada.EsFallo ? Resultado.Fallo<AvisosDePagoEnviadosDto>(anotada.Error) : Resultado.Ok(new AvisosDePagoEnviadosDto(enviados.Count, problemas, anotada.Valor));
    }

    /// <summary>Por qué no ha salido. Null si se ha enviado.</summary>
    private async Task<string?> UnoAsync(Guid empresaId, RemesaDePagoDto remesa, List<LineaRemesaPagoDto> transferencia, string? email, CancellationToken ct)
    {
        if (NoSeAvisa(remesa, transferencia[0]) is { } motivo)
        {
            return motivo;
        }

        var escritos = (email ?? string.Empty).Split(Separadores, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (escritos.FirstOrDefault(e => !CorreoElectronico.EsValido(e)) is { } mala)
        {
            return $"el email «{mala}» no es válido.";
        }

        var para = escritos.Length > 0 ? escritos.Select(e => CorreoElectronico.Normalizar(e)!).ToList() : transferencia[0].ProveedorId is { } proveedor ? await CorreosAsync(proveedor, ct).ConfigureAwait(false) : [];
        if (para.Count == 0)
        {
            return "no tiene email para los avisos de pago.";
        }

        var pdf = await PdfAsync(empresaId, remesa, transferencia, null, ct).ConfigureAwait(false);
        if (pdf.EsFallo)
        {
            return pdf.Error.Mensaje;
        }

        try
        {
            await _correo.EnviarAsync(empresaId, string.Join(", ", para), pdf.Valor.Titulo!, TextosImpreso.De(pdf.Valor.Idioma)["Hemos ordenado el pago de los documentos que se relacionan en el aviso adjunto."],
                pdf.Valor.Contenido, pdf.Valor.NombreArchivo, ct).ConfigureAwait(false);
            return null;
        }
        catch (SmtpException)
        {
            return CompositorCorreo.NoEnviado.Mensaje;
        }
    }

    private async Task<Resultado<DocumentoPdf>> PdfAsync(Guid empresaId, RemesaDePagoDto remesa, List<LineaRemesaPagoDto> transferencia, string? idioma, CancellationToken ct)
    {
        var suyo = transferencia[0].ProveedorId is { } id ? (await _proveedores.ObtenerAsync(id, ct).ConfigureAwait(false))?.Idioma : null;
        var elegido = Idiomas.Elegir(idioma, suyo);
        if (elegido.EsFallo)
        {
            return Resultado.Fallo<DocumentoPdf>(elegido.Error);
        }

        var t = TextosImpreso.De(elegido.Valor);
        var pdf = await _pdf.EjecutarAsync(empresaId, Ficha(remesa, transferencia, t), ct).ConfigureAwait(false);
        return pdf.EsFallo ? pdf : Resultado.Ok(pdf.Valor with { Titulo = t.Con("Aviso de pago: {0}", t.Importe(Total(transferencia))), Idioma = elegido.Valor });
    }

    internal static FichaPdf Ficha(RemesaDePagoDto remesa, IReadOnlyList<LineaRemesaPagoDto> transferencia, TextosImpreso t)
    {
        var primera = transferencia[0];
        List<FichaPdfDato> datos =
        [
            new(t["Proveedor"], primera.Titular ?? primera.ProveedorNombre), new(t["Fecha de pago"], t.Dia(remesa.FechaPago is not null && remesa.Formato == FormatoRemesaPago.Transferencia ? remesa.FechaPago.Value : primera.FechaCargo)),
            new(t["Medio de pago"], t[ImpresoRemesaPago.NombreDe(remesa.Formato)]), new(t["Referencia del pago"], primera.Transferencia),
        ];
        if (primera.Iban is { } iban)
        {
            datos.Add(new(t["Cuenta de abono"], iban));
        }

        return new FichaPdf(t["Aviso de pago"], null, datos, [new FichaPdfCifra(t["Importe"], t.Importe(Total(transferencia)))],
        [
            new FichaPdfSeccion(t["Documentos"],
                [new(t["Documento"], false, 2f), new(t["Fecha"], false, 1.3f), new(t["Vencimiento"], false, 1.3f), new(t["Nuestro registro"], false, 1.6f), new($"{t["Importe"]} (€)", true, 1.4f)],
                transferencia.Select(l => (IReadOnlyList<string>)[l.Descripcion, t.Dia(l.FechaDocumento), t.Dia(l.FechaVencimiento), l.Registro ?? "", t.Numero(l.Importe)]).ToList(),
                [t["Total"], "", "", "", t.Numero(Total(transferencia))]),
        ], null, t.Fichero("Aviso de pago", primera.Transferencia.ToLowerInvariant())) { Idioma = t.Codigo };
    }

    private async Task<IReadOnlyList<string>> CorreosAsync(Guid proveedorId, CancellationToken ct) =>
        (await _destinatarios.DeProveedorAsync(proveedorId, UsoCorreo.Pagos, ct).ConfigureAwait(false)).Where(d => d.Recomendado).Select(d => d.Email).ToList();

    private static List<List<LineaRemesaPagoDto>> Transferencias(RemesaDePagoDto remesa) => (remesa.Lineas ?? []).GroupBy(l => l.Transferencia).Select(g => g.ToList()).ToList();

    private static decimal Total(IReadOnlyList<LineaRemesaPagoDto> lineas) => Redondeo.Dos(lineas.Sum(l => l.Importe));

    /// <summary>Solo se avisa de lo que ya está en manos del banco.</summary>
    private static string? NoSeAvisa(RemesaDePagoDto remesa, LineaRemesaPagoDto linea) =>
        remesa.Situacion == SituacionRemesaPago.Anulada ? "la remesa está anulada."
        : linea.Estado == nameof(EstadoLineaPago.Rechazada) ? "el banco ha rechazado el pago."
        : remesa.FechaPresentacion is null && linea.MovimientoId is null ? "la remesa no se ha presentado al banco."
        : null;

    private static readonly char[] Separadores = [',', ';'];

    private static readonly Error NoEsta = Error.NoEncontrado("remesa.linea_no_encontrada", "El pago no pertenece a la remesa.");
}
