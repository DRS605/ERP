using AlxorCore.Nucleo.Dominio;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Organizacion.Dominio;

namespace AlxorCore.Facturacion.Dominio;

/// <summary>Con lo que se identifica una factura ante la AEAT: quién la expide, su número y su día.</summary>
public sealed record IdFactura(string Nif, string Numero, DateOnly Fecha);

/// <summary>A quién va dirigida la factura.</summary>
/// <param name="Nif">El español. Null si se identifica de otra manera.</param>
/// <param name="Pais">El que ha dado el número, si no es un NIF español. Puede faltar en un NIF-IVA, que ya lleva el país delante.</param>
/// <param name="TipoId">Lista L7: 02 (NIF-IVA), 04 (documento de su país)…</param>
/// <param name="Numero">El número, si no es un NIF español.</param>
public sealed record DestinatarioRegistro(string Nombre, string? Nif, string? Pais = null, string? TipoId = null, string? Numero = null);

/// <summary>Una parte del desglose: la base con la misma clave de régimen, la misma calificación y el mismo tipo.</summary>
/// <param name="Impuesto">01 (IVA), 02 (IPSI), 03 (IGIC).</param>
/// <param name="Tipo">Null si la operación no está sujeta o está exenta.</param>
public sealed record DetalleDesglose(
    string Impuesto, string ClaveRegimen, string Calificacion, decimal Base, decimal? Tipo = null, decimal? Cuota = null, decimal? TipoRecargo = null, decimal? CuotaRecargo = null)
{
    public bool Exenta => Calificacion.StartsWith('E');

    public bool NoSujeta => Calificacion.StartsWith('N');
}

/// <summary>Lo que sumaban las facturas a las que sustituye una rectificativa.</summary>
public sealed record ImporteRectificado(decimal Base, decimal Cuota, decimal? Recargo);

/// <summary>El programa con el que se factura, como hay que declararlo en cada registro.</summary>
/// <param name="Nif">El del fabricante. Vacío si no se ha configurado: entonces el registro no se puede remitir.</param>
/// <param name="Instalacion">Distingue esta empresa de cualquier otra que use el programa.</param>
/// <param name="VariasEmpresas">Ahora mismo factura para más de una empresa.</param>
public sealed record SistemaInformatico(string Fabricante, string Nif, string Nombre, string Codigo, string Version, string Instalacion, bool SoloVerifactu, bool AdmiteVariasEmpresas, bool VariasEmpresas);

/// <summary>El contenido de un registro de facturación de alta (Orden HAC/1177/2024, anexo), sin lo que lo encadena a los demás.</summary>
/// <param name="TipoFactura">La clave con la que se declara (lista L2): puede no ser la de la factura si el destinatario no está identificado.</param>
public sealed record AltaRegistro(
    IdFactura Factura, string NombreEmisor, string TipoFactura, string Descripcion, IReadOnlyList<DetalleDesglose> Desglose, decimal CuotaTotal, decimal ImporteTotal)
{
    /// <summary>Con la que se busca este registro en la respuesta de la AEAT.</summary>
    public string? Referencia { get; init; }

    /// <summary>Corrige otro registro de la misma factura.</summary>
    public bool Subsanacion { get; init; }

    /// <summary>De una subsanación: X si la factura no consta en la AEAT, S si lo rechazado fue otra subsanación. Null si el anterior se aceptó.</summary>
    public string? RechazoPrevio { get; init; }

    public const string NoConsta = "X";

    public const string SubsanacionRechazada = "S";

    /// <summary>S (por sustitución), I (por diferencias). Null si no es una rectificativa.</summary>
    public string? TipoRectificativa { get; init; }

    public IReadOnlyList<IdFactura> Rectificadas { get; init; } = [];

    public IReadOnlyList<IdFactura> Sustituidas { get; init; } = [];

    /// <summary>Solo en una rectificativa por sustitución.</summary>
    public ImporteRectificado? Rectificado { get; init; }

    /// <summary>Null si es el día de la expedición.</summary>
    public DateOnly? FechaOperacion { get; init; }

    /// <summary>Factura completa cuyo destinatario no está obligado a identificarse (RD 1619/2012, art. 6.1.d).</summary>
    public bool SinIdentificar { get; init; }

    /// <summary>Null en las que se declaran sin él: tickets, sus rectificativas y las de quien no está identificado.</summary>
    public DestinatarioRegistro? Destinatario { get; init; }
}

/// <summary>El contenido de un registro de facturación de anulación.</summary>
public sealed record AnulacionRegistro(IdFactura Factura)
{
    public string? Referencia { get; init; }

    /// <summary>La factura no consta en la AEAT.</summary>
    public bool SinRegistroPrevio { get; init; }

    /// <summary>Se rechazó otra anulación de la misma factura.</summary>
    public bool RechazoPrevio { get; init; }
}

/// <summary>Lo que cierra un registro: el anterior de la cadena, el programa, el instante en que se genera y su huella.</summary>
/// <param name="Anterior">Null si es el primero.</param>
public sealed record CierreRegistro(IdFactura? Anterior, string? HuellaAnterior, SistemaInformatico Sistema, DateTimeOffset GeneradoEn, string Huella);

/// <summary>Cómo factura la empresa al generar un registro y, si los remite, dónde.</summary>
public readonly record struct DestinoRegistro(ModalidadFacturacion Modalidad, EntornoAeat? Entorno = null)
{
    public bool SeRemite => Modalidad == ModalidadFacturacion.Verifactu && Entorno is not null;
}

/// <summary>De qué es un registro de facturación.</summary>
public enum ClaseRegistro
{
    Alta = 1,
    Anulacion = 2,
}

/// <summary>
/// Un registro de facturación de la empresa (RD 1007/2023): el que se genera al expedir una factura, el que se genera al anularla y los que los corrigen. Van
/// encadenados, cada uno con la huella del anterior, y no se cambian nunca: si uno está mal, se genera otro.
/// </summary>
public sealed class RegistroFacturacion : RaizAgregadoEmpresa<Guid>
{
    private RegistroFacturacion(Guid id, Guid empresaId)
        : base(id, empresaId)
    {
        (NifEmisor, NumeroFactura, Huella) = (null!, null!, null!);
    }

    private RegistroFacturacion(Guid id, Guid empresaId, ClaseRegistro clase, Guid facturaId, IdFactura factura, UltimoRegistro? anterior, DateTimeOffset generadoEn, string huella,
        DestinoRegistro destino)
        : base(id, empresaId)
    {
        (Clase, FacturaId, NifEmisor, NumeroFactura, FechaFactura) = (clase, facturaId, factura.Nif, factura.Numero, factura.Fecha);
        (Orden, HuellaAnterior) = ((anterior?.Orden ?? 0) + 1, anterior?.Huella);
        (NifAnterior, NumeroAnterior, FechaAnterior) = (anterior?.Factura?.Nif, anterior?.Factura?.Numero, anterior?.Factura?.Fecha);
        (GeneradoEn, Huso, Huella, Modalidad) = (generadoEn.ToUniversalTime(), (int)generadoEn.Offset.TotalMinutes, huella, destino.Modalidad);
        (Estado, Entorno) = destino.SeRemite ? (EstadoRemision.Pendiente, destino.Entorno) : (EstadoRemision.NoRemitido, null);
    }

    /// <summary>Su puesto en la cadena de la empresa.</summary>
    public long Orden { get; private set; }

    public ClaseRegistro Clase { get; private set; }

    public Guid FacturaId { get; private set; }

    public string NifEmisor { get; private set; }

    public string NumeroFactura { get; private set; }

    public DateOnly FechaFactura { get; private set; }

    /// <summary>La clave con la que se declara. Null en una anulación.</summary>
    public string? TipoFactura { get; private set; }

    public decimal? CuotaTotal { get; private set; }

    public decimal? ImporteTotal { get; private set; }

    /// <summary>La factura del registro anterior. Null en el primero.</summary>
    public string? NifAnterior { get; private set; }

    public string? NumeroAnterior { get; private set; }

    public DateOnly? FechaAnterior { get; private set; }

    public string? HuellaAnterior { get; private set; }

    public DateTimeOffset GeneradoEn { get; private set; }

    /// <summary>Minutos de diferencia con UTC al generarlo: la huella se calcula con la hora y el huso escritos.</summary>
    public int Huso { get; private set; }

    public string Huella { get; private set; }

    /// <summary>Cómo facturaba la empresa al generarlo.</summary>
    public ModalidadFacturacion Modalidad { get; private set; }

    /// <summary>El registro tal como se remite. Null en los anteriores a que se guardara.</summary>
    public string? Xml { get; private set; }

    /// <summary>Con la que se busca en la respuesta de la AEAT.</summary>
    public string Referencia => Id.ToString("N");

    /// <summary>El registro de la misma factura al que corrige. Null si no corrige ninguno.</summary>
    public Guid? CorrigeId { get; private set; }

    /// <summary>Se declaró que la factura no constaba en la AEAT: porque no se le remitió o porque lo rechazó.</summary>
    public bool SinConstar { get; private set; }

    /// <summary>Dónde se remite. Null si no se remite.</summary>
    public EntornoAeat? Entorno { get; private set; }

    public EstadoRemision Estado { get; private set; }

    /// <summary>El último envío en el que ha ido.</summary>
    public Guid? EnvioId { get; private set; }

    public int Intentos { get; private set; }

    /// <summary>Cuándo ha contestado la AEAT.</summary>
    public DateTimeOffset? ContestadoEn { get; private set; }

    /// <summary>Por qué lo ha rechazado o qué hay que corregir.</summary>
    public int? CodigoError { get; private set; }

    public string? DescripcionError { get; private set; }

    /// <summary>Alguien ha comprobado que los errores con los que se aceptó no requieren otro registro.</summary>
    public DateTimeOffset? RevisadoEn { get; private set; }

    public string? RevisadoPor { get; private set; }

    /// <summary>Consta en la AEAT.</summary>
    public bool Consta => Estado is EstadoRemision.Aceptado or EstadoRemision.AceptadoConErrores;

    /// <summary>Falta que la AEAT conteste.</summary>
    public bool SinRespuesta => Estado is EstadoRemision.Pendiente or EstadoRemision.EnCurso;

    /// <summary>Hay que corregirlo o darlo por revisado.</summary>
    public bool RequiereAtencion => Estado == EstadoRemision.Rechazado || (Estado == EstadoRemision.AceptadoConErrores && RevisadoEn is null);

    /// <summary>El instante en que se generó, con el huso con el que se declara.</summary>
    public DateTimeOffset Generacion => GeneradoEn.ToOffset(TimeSpan.FromMinutes(Huso));

    public IdFactura Factura => new(NifEmisor, NumeroFactura, FechaFactura);

    public IdFactura? Anterior => NumeroAnterior is { } numero ? new(NifAnterior ?? NifEmisor, numero, FechaAnterior ?? FechaFactura) : null;

    /// <summary>¿La huella es la que corresponde a los datos del registro?</summary>
    public bool HuellaCorrecta => Huella == (Clase == ClaseRegistro.Alta
        ? Verifactu.CalcularHuella(NifEmisor, NumeroFactura, FechaFactura, TipoFactura ?? string.Empty, CuotaTotal ?? 0m, ImporteTotal ?? 0m, HuellaAnterior, Generacion)
        : Verifactu.CalcularHuellaAnulacion(NifEmisor, NumeroFactura, FechaFactura, HuellaAnterior, Generacion));

    /// <summary>Genera el registro de alta de una factura y lo encadena detrás del último.</summary>
    public static RegistroFacturacion DeAlta(Guid empresaId, Guid facturaId, AltaRegistro alta, UltimoRegistro? anterior, DateTimeOffset generadoEn, DestinoRegistro destino)
    {
        ArgumentNullException.ThrowIfNull(alta);
        var huella = Verifactu.CalcularHuella(alta.Factura.Nif, alta.Factura.Numero, alta.Factura.Fecha, alta.TipoFactura, alta.CuotaTotal, alta.ImporteTotal, anterior?.Huella, generadoEn);
        return new RegistroFacturacion(Guid.NewGuid(), empresaId, ClaseRegistro.Alta, facturaId, alta.Factura, anterior, generadoEn, huella, destino)
        {
            SinConstar = alta.RechazoPrevio == AltaRegistro.NoConsta,
            TipoFactura = alta.TipoFactura,
            CuotaTotal = alta.CuotaTotal,
            ImporteTotal = alta.ImporteTotal,
        };
    }

    /// <summary>Genera el registro de anulación de una factura y lo encadena detrás del último.</summary>
    public static RegistroFacturacion DeAnulacion(Guid empresaId, Guid facturaId, AnulacionRegistro anulacion, UltimoRegistro? anterior, DateTimeOffset generadoEn, DestinoRegistro destino)
    {
        ArgumentNullException.ThrowIfNull(anulacion);
        var f = anulacion.Factura;
        var huella = Verifactu.CalcularHuellaAnulacion(f.Nif, f.Numero, f.Fecha, anterior?.Huella, generadoEn);
        return new RegistroFacturacion(Guid.NewGuid(), empresaId, ClaseRegistro.Anulacion, facturaId, f, anterior, generadoEn, huella, destino) { SinConstar = anulacion.SinRegistroPrevio };
    }

    /// <summary>Este registro sustituye a otro de la misma factura que la AEAT no ha aceptado o que estaba mal.</summary>
    public RegistroFacturacion Corrigiendo(RegistroFacturacion otro)
    {
        ArgumentNullException.ThrowIfNull(otro);
        CorrigeId = otro.Id;
        return this;
    }

    /// <summary>Guarda el registro como se remite. Una vez puesto no cambia.</summary>
    public void GuardarXml(string xml) => Xml ??= xml;

    /// <summary>Se incluye en un envío.</summary>
    public void Enviar(EnvioVerifactu envio)
    {
        ArgumentNullException.ThrowIfNull(envio);
        (Estado, EnvioId, Intentos) = (EstadoRemision.EnCurso, envio.Id, Intentos + 1);
    }

    /// <summary>El envío no se ha procesado: vuelve a la cola.</summary>
    public void VolverALaCola() => Estado = EstadoRemision.Pendiente;

    /// <summary>La empresa pasa a producción sin que se llegara a remitir en pruebas.</summary>
    public void NoRemitir() => (Estado, Entorno) = (EstadoRemision.NoRemitido, null);

    /// <summary>La AEAT ha contestado.</summary>
    public void Contestar(EstadoRemision estado, int? codigo, string? descripcion, DateTimeOffset ahora)
    {
        (Estado, ContestadoEn, CodigoError) = (estado, ahora.ToUniversalTime(), codigo);
        DescripcionError = descripcion is { Length: > EnvioVerifactu.LongitudMaximaMensaje } ? descripcion[..EnvioVerifactu.LongitudMaximaMensaje] : descripcion;
    }

    public Resultado DarPorRevisado(string? quien, DateTimeOffset ahora)
    {
        if (Estado != EstadoRemision.AceptadoConErrores)
        {
            return Resultado.Fallo(Error.Conflicto("verifactu.no_revisable", "Solo se dan por revisados los registros aceptados con errores. Uno rechazado requiere otro registro."));
        }

        (RevisadoEn, RevisadoPor) = (ahora.ToUniversalTime(), quien);
        return Resultado.Ok();
    }
}

/// <summary>El último de la cadena, detrás del que va el siguiente.</summary>
/// <param name="Factura">Null si es de los anteriores a que se guardara.</param>
public sealed record UltimoRegistro(long Orden, IdFactura? Factura, string Huella, DateTimeOffset GeneradoEn, bool HuellaCorrecta = true)
{
    public static UltimoRegistro? De(RegistroFacturacion? registro) =>
        registro is null ? null : new(registro.Orden, registro.Factura, registro.Huella, registro.GeneradoEn, registro.HuellaCorrecta);
}
