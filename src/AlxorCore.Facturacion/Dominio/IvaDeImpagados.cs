using System.Text.Json.Serialization;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Terceros.Dominio;

namespace AlxorCore.Facturacion.Dominio;

/// <summary>Cómo se le ha reclamado al cliente lo que debe. Sin una de estas no se puede recuperar el IVA (LIVA art. 80.Cuatro.A).</summary>
public enum MedioReclamacion
{
    /// <summary>Demanda, monitorio...</summary>
    Judicial = 1,

    /// <summary>Requerimiento notarial.</summary>
    Notarial = 2,

    /// <summary>Un burofax u otro medio que acredite fehacientemente que se le ha reclamado.</summary>
    Fehaciente = 3,

    /// <summary>De un ente público: el certificado de su interventor o tesorero que reconoce la deuda.</summary>
    Certificado = 4,
}

/// <param name="Referencia">El número de autos, de protocolo, de burofax...</param>
public sealed record ReclamacionCobro(
    Guid Id, DateOnly Fecha, [property: JsonConverter(typeof(JsonStringEnumConverter))] MedioReclamacion Medio, string? Referencia = null, string? Notas = null)
{
    public const int LongitudMaximaReferencia = 100;
    public const int LongitudMaximaNotas = 500;
}

/// <summary>Lo que se ha hecho para cobrar una factura.</summary>
/// <param name="Garantizado">La parte de lo que debe que está avalada, afianzada o asegurada, en la moneda de la factura: su IVA no se recupera.</param>
public sealed record SeguimientoImpago(IReadOnlyList<ReclamacionCobro> Reclamaciones, decimal Garantizado = 0m);

/// <summary>Una rectificativa por impago se le comunica a Hacienda en el mes siguiente a hacerla (Reglamento del IVA art. 24.2).</summary>
/// <param name="Justificante">El número del registro.</param>
public sealed record ComunicacionAeat(DateOnly Fecha, string? Justificante = null)
{
    public const int LongitudMaximaJustificante = 60;
}

/// <summary>Si se puede recuperar ya el IVA de lo que falta por cobrar.</summary>
public enum EstadoIvaImpagado
{
    SePuede = 1,

    /// <summary>Se puede en cuanto se le reclame.</summary>
    FaltaReclamar = 2,

    /// <summary>Tiene que pasar más tiempo.</summary>
    AunNo = 3,

    FueraDePlazo = 4,

    /// <summary>La ley no deja recuperarlo.</summary>
    NoProcede = 5,
}

/// <summary>Quién debe, con lo que la ley mira de él.</summary>
public sealed record DeudorIva(string Pais, bool EsParticular, bool EsVinculado, bool EsAdministracion, ConcursoCliente? Concurso);

/// <summary>Una factura sin cobrar del todo. Los importes, en su moneda.</summary>
/// <param name="Base">Lo que suma hoy, sin impuestos.</param>
/// <param name="Cuota">El IVA y el recargo de equivalencia.</param>
/// <param name="Total">Lo que tenía que pagar.</param>
/// <param name="Plazos">Cuándo tenía que pagarla.</param>
/// <param name="Debe">Lo que falta por cobrar cuyo IVA no se ha recuperado, sin lo que va en una remesa.</param>
public sealed record FacturaImpagada(
    bool EsTicket, DateOnly Devengo, decimal Base, decimal Cuota, decimal Total, IReadOnlyList<PlazoImpagado> Plazos, decimal Debe, SeguimientoImpago? Seguimiento, DeudorIva? Deudor)
{
    /// <summary>Su IVA ya se recuperó una vez y se le volvió a repercutir al cliente.</summary>
    public bool VueltaARepercutir { get; init; }

    /// <summary>Una parte, o todo, va en una remesa que el banco aún puede cobrar.</summary>
    public bool EnRemesa { get; init; }
}

public sealed record PlazoImpagado(DateOnly Vence, decimal Importe);

/// <summary>Una parte de lo que se debe, con el plazo en el que se puede recuperar su IVA.</summary>
/// <param name="Desde">Null si no hay que esperar.</param>
public sealed record TramoImpagado(DateOnly Vence, decimal Importe, DateOnly? Desde, DateOnly Hasta, EstadoIvaImpagado Estado);

/// <summary>Qué se puede hacer con el IVA de una factura sin cobrar.</summary>
/// <param name="PorConcurso">Por el concurso del cliente (R2). Si no, por ser incobrable (R3).</param>
/// <param name="Motivo">Qué falta o por qué no se puede.</param>
/// <param name="Desde">Desde cuándo se puede, si hay que esperar.</param>
/// <param name="Hasta">El último día.</param>
/// <param name="Importe">De lo que se debe, lo que está en ese caso.</param>
/// <param name="Base">Su base.</param>
/// <param name="Cuota">El IVA, y el recargo, que se recuperan con ella.</param>
public sealed record SituacionIvaImpagado(
    EstadoIvaImpagado Estado, bool PorConcurso, string? Motivo, DateOnly? Desde, DateOnly? Hasta, decimal Importe, decimal Base, decimal Cuota, IReadOnlyList<TramoImpagado> Tramos);

/// <summary>Las condiciones y los plazos para recuperar el IVA que se ingresó y el cliente no ha pagado (LIVA art. 80, apartados Tres, Cuatro y Cinco).</summary>
public static class ReglasIvaImpagado
{
    /// <summary>Quien vendió más el año anterior ha de esperar un año en vez de seis meses.</summary>
    public const decimal VolumenGranEmpresa = 6_010_121.04m;

    /// <summary>De un particular, solo si la base pasa de esto.</summary>
    public const decimal BaseMinimaParticular = 50m;

    /// <summary>Meses que dura en total la espera más larga y el plazo que se abre después.</summary>
    private const int MesesHastaElFinal = 18;

    /// <summary>Meses para comunicárselo a Hacienda desde la rectificativa.</summary>
    public const int MesesParaComunicar = 1;

    public static SituacionIvaImpagado Evaluar(FacturaImpagada factura, bool granEmpresa, DateOnly hoy)
    {
        ArgumentNullException.ThrowIfNull(factura);
        var debe = Math.Max(0m, factura.Debe - (factura.Seguimiento?.Garantizado ?? 0m));
        SituacionIvaImpagado No(string motivo) => new(EstadoIvaImpagado.NoProcede, false, motivo, null, null, 0m, 0m, 0m, []);

        if (factura.EsTicket)
        {
            return No("Es una factura simplificada: no dice quién es el cliente.");
        }

        if (factura.Cuota <= 0m || factura.Total <= 0m)
        {
            return No("No lleva IVA que recuperar.");
        }

        if (factura.Debe <= 0m)
        {
            return No(factura.EnRemesa ? "Lo que debe va en una remesa que el banco aún puede cobrar." : "El IVA de lo que debe ya se ha recuperado.");
        }

        if (factura.VueltaARepercutir)
        {
            return No("Su IVA ya se recuperó y se volvió a repercutir al cliente.");
        }

        if (debe <= 0m)
        {
            return No("Todo lo que debe está avalado o asegurado.");
        }

        if (factura.Deudor is not { } deudor)
        {
            return No("La factura no es de un cliente con ficha.");
        }

        if (deudor.EsVinculado)
        {
            return No("El cliente es una persona o entidad vinculada a la empresa.");
        }

        var pais = PaisesUe.Normalizar(deudor.Pais);
        var fuera = pais is not ("" or "ES");
        if (fuera && (deudor.Concurso is null || !PaisesUe.Contiene(pais)))
        {
            return No("El cliente no está establecido en España.");
        }

        if (deudor.Concurso is { } concurso && factura.Devengo < concurso.FechaAuto)
        {
            if (concurso.ObligaAVolverARepercutir)
            {
                return No("El concurso del cliente se concluyó por una causa que no deja recuperarlo.");
            }

            var estado = hoy <= concurso.LimiteIva ? EstadoIvaImpagado.SePuede : EstadoIvaImpagado.FueraDePlazo;
            return Con(factura, estado, true, estado == EstadoIvaImpagado.SePuede ? null : "Se ha pasado el plazo desde que se publicó el concurso.",
                [new TramoImpagado(factura.Plazos.Count > 0 ? factura.Plazos[0].Vence : factura.Devengo, debe, null, concurso.LimiteIva, estado)]);
        }

        if (fuera)
        {
            return No("El cliente no está establecido en España.");
        }

        if (deudor.EsParticular && factura.Base <= BaseMinimaParticular)
        {
            return No($"Es un particular y la base no pasa de {BaseMinimaParticular.EnEspanol()} €.");
        }

        var reclamada = factura.Seguimiento?.Reclamaciones.Any(r => r.Fecha <= hoy && Vale(r.Medio, deudor)) == true;
        var tramos = Tramos(factura, debe, granEmpresa, reclamada, hoy);
        var mejor = tramos.Min(t => t.Estado);
        return Con(factura, mejor, false, mejor switch
        {
            EstadoIvaImpagado.FaltaReclamar when deudor.EsAdministracion => "Falta el certificado de su interventor o tesorero que reconoce la deuda.",
            EstadoIvaImpagado.FaltaReclamar => "Falta reclamarle el cobro por vía judicial, notarial u otra que deje constancia.",
            EstadoIvaImpagado.FueraDePlazo => "Se ha pasado el plazo.",
            _ => null,
        }, tramos);
    }

    /// <summary>A un ente público no se le reclama: hace falta su certificado.</summary>
    private static bool Vale(MedioReclamacion medio, DeudorIva deudor) => deudor.EsAdministracion == (medio == MedioReclamacion.Certificado);

    private static SituacionIvaImpagado Con(FacturaImpagada factura, EstadoIvaImpagado estado, bool porConcurso, string? motivo, IReadOnlyList<TramoImpagado> tramos)
    {
        var suyos = tramos.Where(t => t.Estado == estado).ToList();
        var importe = suyos.Sum(t => t.Importe);
        var parte = Math.Min(1m, importe / factura.Total);
        return new SituacionIvaImpagado(estado, porConcurso, motivo, suyos.Min(t => t.Desde), suyos.Min(t => t.Hasta), importe,
            Redondeo.Dos(factura.Base * parte), Redondeo.Dos(factura.Cuota * parte), tramos);
    }

    /// <summary>
    /// Lo que se debe, plazo a plazo: lo cobrado salda antes los más antiguos y lo garantizado son los últimos. El tiempo cuenta desde que se devengó el
    /// impuesto o, si se vendió a pagar en más de un año, desde el vencimiento de cada plazo.
    /// </summary>
    private static List<TramoImpagado> Tramos(FacturaImpagada factura, decimal debe, bool granEmpresa, bool reclamada, DateOnly hoy)
    {
        var plazos = factura.Plazos.Where(p => p.Importe > 0m).OrderBy(p => p.Vence).ToList();
        if (plazos.Count == 0)
        {
            plazos.Add(new PlazoImpagado(factura.Devengo, factura.Total));
        }

        var aLargoPlazo = plazos[^1].Vence > factura.Devengo.AddYears(1);
        var cubierto = plazos.Sum(p => p.Importe) - factura.Debe;
        var tramos = new List<TramoImpagado>();
        foreach (var plazo in plazos)
        {
            var pagado = Math.Clamp(cubierto, 0m, plazo.Importe);
            cubierto -= pagado;
            var falta = Math.Min(debe, plazo.Importe - pagado);
            if (falta <= 0m)
            {
                continue;
            }

            debe -= falta;
            var inicio = aLargoPlazo ? plazo.Vence : factura.Devengo;
            var pasado = inicio.AddMonths(granEmpresa ? 12 : 6).AddDays(1);
            var desde = pasado > plazo.Vence ? pasado : plazo.Vence.AddDays(1);
            var hasta = inicio.AddMonths(MesesHastaElFinal);
            tramos.Add(new TramoImpagado(plazo.Vence, falta, desde, hasta,
                hoy > hasta ? EstadoIvaImpagado.FueraDePlazo : hoy < desde ? EstadoIvaImpagado.AunNo : reclamada ? EstadoIvaImpagado.SePuede : EstadoIvaImpagado.FaltaReclamar));
        }

        return tramos;
    }

    /// <summary>Null si lo anotado para una reclamación vale.</summary>
    internal static Error? Comprobar(ReclamacionCobro reclamacion, DateOnly hoy) => reclamacion switch
    {
        _ when !Enum.IsDefined(reclamacion.Medio) => Error.Validacion("impago.medio", "Di cómo se le ha reclamado: por vía judicial, notarial, con otro medio que deje constancia o con el certificado de un ente público."),
        _ when reclamacion.Fecha == default || reclamacion.Fecha > hoy => Error.Validacion("impago.fecha_reclamacion", "La fecha de la reclamación no puede ser posterior a hoy."),
        { Referencia.Length: > ReclamacionCobro.LongitudMaximaReferencia } => Error.Validacion("impago.referencia", $"La referencia admite hasta {ReclamacionCobro.LongitudMaximaReferencia} caracteres."),
        { Notas.Length: > ReclamacionCobro.LongitudMaximaNotas } => Error.Validacion("impago.notas", $"Las notas admiten hasta {ReclamacionCobro.LongitudMaximaNotas} caracteres."),
        _ => null,
    };
}

/// <summary>De una factura, lo que el cliente debe cuyo IVA se recupera.</summary>
/// <param name="Credito">Con sus impuestos, en la moneda de la factura.</param>
public sealed record CreditoImpagado(FacturaVigente Factura, decimal Credito)
{
    /// <summary>Una línea por cada tipo de IVA, con la parte de su base que no se ha cobrado, en negativo.</summary>
    internal IReadOnlyList<NuevaLinea> Lineas()
    {
        var total = Factura.ImportesDocumento.Total;
        var parte = total <= 0m ? 0m : Math.Min(1m, Credito / total);
        return Factura.Bases().Where(b => b.ConIva).Select(b => Linea(Factura.Factura, b, -Redondeo.Dos(b.Base * parte))).Where(l => l.Cantidad != 0m).ToList();
    }

    internal static NuevaLinea Linea(Factura factura, BaseDeIva iva, decimal importe) =>
        new($"Base {(importe < 0m ? "no cobrada" : "repercutida de nuevo")} de la factura {factura.NumeroCompleto}", Math.Sign(importe), Math.Abs(importe), iva.CodigoIva, iva.PorcentajeIva)
        {
            PorcentajeRecargo = iva.PorcentajeRecargo,
            Rectifica = new LineaRectificada(factura.Id, null),
        };
}

/// <summary>De una factura, lo que sigue recuperado de su IVA.</summary>
internal sealed record RecuperadoDeFactura(Factura Factura, decimal Credito, IReadOnlyList<BaseDeIva> Bases);
