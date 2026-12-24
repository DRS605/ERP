using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;

namespace AlxorCore.Catalogo.Dominio;

/// <summary>El plástico de una unidad base de un artículo, para el impuesto sobre los envases de plástico no reutilizables.</summary>
/// <param name="Kg">Kilos de plástico: los del envase, no los de lo que lleva dentro.</param>
/// <param name="KgReciclado">De ellos, los de plástico reciclado, que no tributan.</param>
/// <param name="Certificado">Quién certifica el plástico reciclado y con qué número (UNE-EN 15343). Sin él no se puede restar.</param>
/// <param name="Fabricado">El envase lo fabrica la empresa: paga ella el impuesto y lo repercute en la factura. Si lo compra, ya va en el precio.</param>
public sealed record DatosPlastico(ClavePlastico Clave, decimal Kg, decimal KgReciclado = 0m, RegimenPlastico Regimen = RegimenPlastico.Sujeto, string? Certificado = null,
    bool Fabricado = false)
{
    public decimal KgNoReciclado => Kg - KgReciclado;
}

public sealed partial class Producto
{
    public const int LongitudMaximaCertificadoPlastico = 120;
    public const decimal KgPlasticoMaximo = 10_000m;

    /// <summary>Null = no lleva plástico que declarar.</summary>
    public ClavePlastico? PlasticoClave { get; private set; }

    public decimal? PlasticoKg { get; private set; }

    public decimal? PlasticoKgReciclado { get; private set; }

    public RegimenPlastico? PlasticoRegimen { get; private set; }

    public string? PlasticoCertificado { get; private set; }

    public bool PlasticoFabricado { get; private set; }

    /// <summary>El plástico de una unidad base. Null = no lleva, o no hace falta declararlo.</summary>
    public DatosPlastico? Plastico => PlasticoClave is { } clave
        ? new DatosPlastico(clave, PlasticoKg ?? 0m, PlasticoKgReciclado ?? 0m, PlasticoRegimen ?? RegimenPlastico.Sujeto, PlasticoCertificado, PlasticoFabricado)
        : null;

    /// <summary>Fija el plástico que lleva una unidad base (null = nada).</summary>
    public Resultado EstablecerPlastico(DatosPlastico? plastico)
    {
        if (plastico is null || Tipo == TipoProducto.Servicio)
        {
            (PlasticoClave, PlasticoKg, PlasticoKgReciclado, PlasticoRegimen, PlasticoCertificado, PlasticoFabricado) = (null, null, null, null, null, false);
            return Resultado.Ok();
        }

        if (!Enum.IsDefined(plastico.Clave))
        {
            return Fallo("producto.plastico_clave", "Indica la clase de producto de plástico del artículo: envase, semielaborado o cierre.");
        }

        if (!ImpuestoPlastico.ValeParaFicha(plastico.Regimen, plastico.Clave))
        {
            return Fallo("producto.plastico_regimen", plastico.Regimen == RegimenPlastico.OtroDestino
                ? "Un envase no puede quedar exento por destinarse a otro uso: esa exención es para semielaborados y cierres (art. 75.g)."
                : "El régimen del impuesto del plástico no es válido.");
        }

        var (kg, reciclado) = (Seis(plastico.Kg), Seis(plastico.KgReciclado));
        if (kg is <= 0m or > KgPlasticoMaximo)
        {
            return Fallo("producto.plastico_kg", "Indica los kilos de plástico por unidad del artículo.");
        }

        if (reciclado < 0m || reciclado > kg)
        {
            return Fallo("producto.plastico_reciclado", "Los kilos de plástico reciclado no pueden pasar de los kilos de plástico de la unidad.");
        }

        var certificado = TextoCorto(plastico.Certificado, int.MaxValue);
        if (certificado is { Length: > LongitudMaximaCertificadoPlastico })
        {
            return Fallo("producto.plastico_certificado_largo", $"El certificado del plástico reciclado admite {LongitudMaximaCertificadoPlastico} caracteres como máximo.");
        }

        if (reciclado > 0m && certificado is null)
        {
            return Fallo("producto.plastico_sin_certificado",
                "El plástico reciclado solo se descuenta del impuesto si está certificado (art. 77.3 de la Ley 7/2022): indica la entidad y el número del certificado.");
        }

        (PlasticoClave, PlasticoKg, PlasticoKgReciclado, PlasticoRegimen, PlasticoCertificado, PlasticoFabricado) =
            (plastico.Clave, kg, reciclado, plastico.Regimen, certificado, plastico.Fabricado);
        return Resultado.Ok();
    }

    private static decimal Seis(decimal v) => Math.Round(v, 6, MidpointRounding.AwayFromZero);
}
