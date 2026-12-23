using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;

namespace AlxorCore.Contabilidad.Dominio.Plastico;

/// <summary>
/// En calidad de qué declara la empresa. Son declaraciones distintas, cada una con su CIP: quien fabrica envases y además los trae de otro país
/// de la UE presenta dos modelos 592 (art. 6.3 de la Orden HFP/1314/2022).
/// </summary>
public enum ActividadPlastico
{
    /// <summary>Fabrica envases: modelo 592 y contabilidad de los productos.</summary>
    Fabricante = 1,

    /// <summary>Compra envases, o mercancía envasada, en otro país de la UE: modelo 592 y libro registro de existencias.</summary>
    Adquirente = 2,

    /// <summary>Pide la devolución de lo que pagó al comprar en España o al importar: modelo A22 (art. 81).</summary>
    Devolucion = 3,
}

/// <summary>Qué le pasa al plástico en un asiento del libro.</summary>
public enum ConceptoPlastico
{
    /// <summary>Fabricante: lo que había al empezar el periodo.</summary>
    ExistenciaInicial = 1,

    /// <summary>Fabricante: lo que se ha fabricado.</summary>
    Fabricacion = 2,

    /// <summary>Vuelve de un cliente, o se devuelve al proveedor, para destruirlo o volver a fabricar con él, y se devuelve su precio: deduce.</summary>
    Devolucion = 3,

    /// <summary>Fabricante: lo entregado. Es lo que tributa.</summary>
    Entrega = 4,

    /// <summary>Fabricante: lo que sale sin entregarse, como mermas y roturas.</summary>
    Baja = 5,

    /// <summary>Adquirente: lo comprado en otro país de la UE. Es lo que tributa.</summary>
    Adquisicion = 6,

    /// <summary>Adquirente: lo ya declarado que se envía fuera de España: deduce.</summary>
    EnvioFuera = 7,

    /// <summary>Adquirente: lo ya declarado que se estropea o se destruye sin haberlo entregado: deduce.</summary>
    Destruccion = 8,

    /// <summary>Lo que se pide en el modelo A22.</summary>
    Solicitud = 9,

    /// <summary>Fabricante: lo que una rectificativa quita porque no se llegó a entregar. Resta de las entregas.</summary>
    EntregaNoHecha = 10,

    /// <summary>Fabricante: lo que devuelve un cliente y vuelve al almacén para venderlo. No deduce ni va al libro oficial.</summary>
    VueltaAlAlmacen = 11,
}

/// <summary>Las reglas de cada concepto: en qué declaración va y con qué número o letra se escribe.</summary>
public static class ReglasLibroPlastico
{
    /// <summary>Los conceptos que se pueden apuntar a mano en cada declaración.</summary>
    public static IReadOnlyList<ConceptoPlastico> Conceptos(ActividadPlastico actividad) => actividad switch
    {
        ActividadPlastico.Fabricante => [ConceptoPlastico.ExistenciaInicial, ConceptoPlastico.Fabricacion, ConceptoPlastico.Devolucion, ConceptoPlastico.Entrega, ConceptoPlastico.Baja],
        ActividadPlastico.Adquirente => [ConceptoPlastico.Adquisicion, ConceptoPlastico.EnvioFuera, ConceptoPlastico.Destruccion, ConceptoPlastico.Devolucion],
        _ => [ConceptoPlastico.Solicitud],
    };

    /// <summary>El número del concepto en el anexo V de la Orden HFP/1314/2022. Null si no va al libro oficial.</summary>
    public static int? Numero(ActividadPlastico actividad, ConceptoPlastico concepto) => (actividad, concepto) switch
    {
        (ActividadPlastico.Fabricante, ConceptoPlastico.ExistenciaInicial) => 1,
        (ActividadPlastico.Fabricante, ConceptoPlastico.Fabricacion) => 2,
        (ActividadPlastico.Fabricante, ConceptoPlastico.Devolucion) => 3,
        (ActividadPlastico.Fabricante, ConceptoPlastico.Entrega or ConceptoPlastico.EntregaNoHecha) => 4,
        (ActividadPlastico.Fabricante, ConceptoPlastico.Baja) => 5,
        (ActividadPlastico.Adquirente, ConceptoPlastico.Adquisicion) => 1,
        (ActividadPlastico.Adquirente, ConceptoPlastico.EnvioFuera) => 2,
        (ActividadPlastico.Adquirente, ConceptoPlastico.Destruccion) => 3,
        (ActividadPlastico.Adquirente, ConceptoPlastico.Devolucion) => 4,
        _ => null,
    };

    /// <summary>La letra del régimen fiscal en los anexos VII (fabricantes) y VIII (adquirentes) de la Orden. Null si ese régimen no es de esa declaración.</summary>
    public static string? Letra(ActividadPlastico actividad, RegimenPlastico regimen, ClavePlastico clave)
    {
        return (actividad, regimen) switch
        {
            (ActividadPlastico.Devolucion, _) => null,
            (_, RegimenPlastico.Sujeto) => "a",
            (ActividadPlastico.Fabricante, RegimenPlastico.PerdidoAntesDeEntregar) => "b",
            (ActividadPlastico.Fabricante, RegimenPlastico.EnviadoFuera) => "c",
            (ActividadPlastico.Fabricante, RegimenPlastico.PinturasYAdhesivos) => "d",
            (ActividadPlastico.Fabricante, RegimenPlastico.NoSeEntregaConMercancia) => "e",
            (ActividadPlastico.Fabricante, RegimenPlastico.Sanitario) => PorClave("f", "g", "h"),
            (ActividadPlastico.Fabricante, RegimenPlastico.Ensilado) => "i",
            (ActividadPlastico.Fabricante, RegimenPlastico.OtroDestino) => PorClave(null, "j", "k"),
            (ActividadPlastico.Adquirente, RegimenPlastico.PinturasYAdhesivos) => "b",
            (ActividadPlastico.Adquirente, RegimenPlastico.NoSeEntregaConMercancia) => "c",
            (ActividadPlastico.Adquirente, RegimenPlastico.Sanitario) => PorClave("d", "e", "f"),
            (ActividadPlastico.Adquirente, RegimenPlastico.TraidoConSanitarios) => "g",
            (ActividadPlastico.Adquirente, RegimenPlastico.Ensilado) => "h",
            (ActividadPlastico.Adquirente, RegimenPlastico.ReenviadoFuera) => "i",
            (ActividadPlastico.Adquirente, RegimenPlastico.DestruidoEnPlazo) => "j",
            (ActividadPlastico.Adquirente, RegimenPlastico.HastaCincoKilos) => "k",
            (ActividadPlastico.Adquirente, RegimenPlastico.OtroDestino) => PorClave(null, "l", "m"),
            _ => null,
        };

        string? PorClave(string? envase, string semielaborado, string cierre) =>
            clave == ClavePlastico.Envase ? envase : clave == ClavePlastico.Semielaborado ? semielaborado : cierre;
    }

    /// <summary>¿Se puede apuntar a mano ese concepto con ese régimen?</summary>
    public static bool Admite(ActividadPlastico actividad, ConceptoPlastico concepto, RegimenPlastico regimen, ClavePlastico clave) => concepto switch
    {
        ConceptoPlastico.Baja => regimen == RegimenPlastico.PerdidoAntesDeEntregar,
        ConceptoPlastico.Entrega => regimen != RegimenPlastico.PerdidoAntesDeEntregar && Letra(actividad, regimen, clave) is not null,
        // Lo reenviado y lo destruido en plazo lo pone el cálculo con sus asientos, y los 5 kg, con lo de todo el mes.
        ConceptoPlastico.Adquisicion => regimen is not (RegimenPlastico.ReenviadoFuera or RegimenPlastico.DestruidoEnPlazo or RegimenPlastico.HastaCincoKilos) && Letra(actividad, regimen, clave) is not null,
        ConceptoPlastico.ExistenciaInicial or ConceptoPlastico.Fabricacion => ImpuestoPlastico.ValeParaFicha(regimen, clave),
        _ => regimen == RegimenPlastico.Sujeto,
    };

    /// <summary>Por qué se puede pedir la devolución: las letras del artículo 81.1 de la Ley 7/2022.</summary>
    public static readonly IReadOnlyDictionary<string, string> MotivosDevolucion = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["a"] = "Importado y enviado fuera de España",
        ["b"] = "Importado y estropeado o destruido",
        ["c"] = "Importado y devuelto para destruirlo o volver a fabricar con él",
        ["d"] = "Comprado en España y enviado fuera",
        ["e"] = "Comprado en España y destinado a medicamentos o productos sanitarios",
        ["f"] = "Comprado en España y modificado para que se pueda reutilizar",
        ["g"] = "Semielaborado o cierre comprado en España que no se usa en envases",
    };
}

/// <summary>Un asiento del libro de un periodo: lo que pide el anexo V de la Orden, y de dónde sale.</summary>
/// <param name="Numero">Correlativo en el periodo; cero en lo que no va al libro oficial.</param>
/// <param name="Kg">Con todos sus decimales: se redondea al escribirlo. Negativo en una entrega que no se llegó a hacer.</param>
/// <param name="KgNoReciclado">De <paramref name="Kg"/>, los que no son reciclados.</param>
/// <param name="Deduce">Resta de la cuota: es plástico por el que ya se pagó.</param>
/// <param name="Motivo">En el A22, la letra del artículo 81.1.</param>
/// <param name="ApunteId">Si es un apunte hecho a mano, cuál.</param>
public sealed record AsientoPlastico(int Numero, ConceptoPlastico Concepto, ClavePlastico Clave, Guid? ProductoId, string Articulo, DateOnly Fecha, string Justificante,
    decimal Kg, decimal KgNoReciclado, RegimenPlastico Regimen, string? Tercero = null, string? Nif = null, bool Deduce = false, string? Motivo = null,
    DocumentoPlastico Origen = DocumentoPlastico.Apunte, Guid? DocumentoId = null, Guid? ApunteId = null)
{
    /// <summary>Entra en la base del impuesto.</summary>
    public bool Tributa => Regimen == RegimenPlastico.Sujeto && Concepto is (ConceptoPlastico.Entrega or ConceptoPlastico.EntregaNoHecha or ConceptoPlastico.Adquisicion);
}

/// <summary>Las casillas del modelo 592 (anexo I de la Orden HFP/1314/2022).</summary>
/// <param name="Kg">(2) Kilos de plástico de lo que tributa en el periodo.</param>
/// <param name="KgNoReciclado">(3) De ellos, los no reciclados: la base.</param>
/// <param name="Tipo">(4) Euros por kilo.</param>
/// <param name="Cuota">(5) Cuota íntegra.</param>
/// <param name="Deduccion">(6) Lo pagado antes por lo que ahora se envía fuera, se destruye o se devuelve.</param>
/// <param name="Compensacion">(7) Lo que quedó a favor en periodos anteriores.</param>
public sealed record CasillasPlastico(decimal Kg, decimal KgNoReciclado, decimal Tipo, decimal Cuota, decimal Deduccion, decimal Compensacion)
{
    /// <summary>(8) A ingresar si es positivo; a compensar o a devolver si es negativo.</summary>
    public decimal Resultado => Cuota - Deduccion - Compensacion;

    /// <summary>Las de un libro, sin lo que se compense de antes.</summary>
    public static CasillasPlastico De(IReadOnlyCollection<AsientoPlastico> libro)
    {
        ArgumentNullException.ThrowIfNull(libro);
        var sujeto = libro.Where(a => a.Tributa).ToList();
        var kg = Math.Max(0m, ImpuestoPlastico.Kg(sujeto.Sum(a => a.Kg)));
        var noReciclado = Math.Max(0m, ImpuestoPlastico.Kg(sujeto.Sum(a => a.KgNoReciclado)));
        return new CasillasPlastico(kg, noReciclado, ImpuestoPlastico.EurosPorKg, ImpuestoPlastico.Cuota(noReciclado),
            ImpuestoPlastico.Cuota(libro.Where(a => a.Deduce).Sum(a => a.KgNoReciclado)), 0m);
    }
}
