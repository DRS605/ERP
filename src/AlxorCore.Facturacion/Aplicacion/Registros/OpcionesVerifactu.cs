using AlxorCore.Facturacion.Dominio;

namespace AlxorCore.Facturacion.Aplicacion;

/// <summary>Quién fabrica el programa, como hay que declararlo en cada registro de facturación (configuración «Verifactu:Fabricante»).</summary>
public sealed class FabricanteSistema
{
    public string NombreRazon { get; set; } = "Map Technology";

    /// <summary>Sin él no se pueden remitir registros a la AEAT.</summary>
    public string Nif { get; set; } = string.Empty;
}

/// <summary>La configuración de VERI*FACTU de la instalación (sección «Verifactu»).</summary>
public sealed class OpcionesVerifactu
{
    public const string Seccion = "Verifactu";

    /// <summary>El nombre comercial del programa: es el que consta en su declaración responsable.</summary>
    public const string NombreSistema = "Core Evolution";

    /// <summary>Lo distingue de los demás programas del mismo fabricante: dos letras o cifras.</summary>
    public const string CodigoSistema = "CE";

    public FabricanteSistema Fabricante { get; set; } = new();

    /// <summary>La versión del programa que genera los registros.</summary>
    public static string VersionSistema { get; } = typeof(OpcionesVerifactu).Assembly.GetName().Version?.ToString(3) ?? "1.0.0";

    /// <summary>El programa como lo declara una empresa.</summary>
    /// <param name="variasEmpresas">Ahora mismo factura para más de una.</param>
    public SistemaInformatico Sistema(Guid empresaId, bool variasEmpresas) => new(
        Fabricante.NombreRazon, Fabricante.Nif.Trim(), NombreSistema, CodigoSistema, VersionSistema, empresaId.ToString("N"),
        // Solo cumple el Reglamento (RD 1007/2023) remitiendo los registros: no los firma ni lleva el registro de eventos de los que no se remiten.
        SoloVerifactu: true, AdmiteVariasEmpresas: true, variasEmpresas);
}
