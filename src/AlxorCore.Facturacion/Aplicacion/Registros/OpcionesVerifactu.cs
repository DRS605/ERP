using AlxorCore.Facturacion.Dominio;

namespace AlxorCore.Facturacion.Aplicacion;

/// <summary>Quién fabrica el programa, como hay que declararlo en cada registro de facturación (configuración «Verifactu:Fabricante»).</summary>
public sealed class FabricanteSistema
{
    public string NombreRazon { get; set; } = "Map Technology";

    /// <summary>Sin él no se pueden remitir registros a la AEAT.</summary>
    public string Nif { get; set; } = string.Empty;

    /// <summary>La dirección postal completa: la pide la declaración responsable.</summary>
    public string? Direccion { get; set; }

    public string? Telefono { get; set; }

    public string? Correo { get; set; }

    public string? Web { get; set; }

    /// <summary>Cuándo y dónde suscribe el fabricante la declaración responsable de esta versión. Sin ello no se muestra.</summary>
    public DateOnly? Suscrita { get; set; }

    public string? Lugar { get; set; }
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

    /// <summary>Si está activo el proceso que remite los registros a la AEAT.</summary>
    public bool Activo { get; set; } = true;

    /// <summary>Espera inicial antes de la primera pasada tras arrancar.</summary>
    public TimeSpan RetardoInicial { get; set; } = TimeSpan.FromSeconds(20);

    /// <summary>Cada cuánto se mira si hay registros por remitir. El tiempo entre dos envíos de una empresa lo marca la AEAT.</summary>
    public TimeSpan Intervalo { get; set; } = TimeSpan.FromSeconds(15);

    /// <summary>Otra dirección a la que remitir en lugar de la AEAT, para probar contra un simulador. Vacía, las oficiales.</summary>
    public string? Direccion { get; set; }

    /// <summary>La versión del programa que genera los registros.</summary>
    public static string VersionSistema { get; } = typeof(OpcionesVerifactu).Assembly.GetName().Version?.ToString(3) ?? "1.0.0";

    /// <summary>El programa como lo declara una empresa.</summary>
    /// <param name="variasEmpresas">Ahora mismo factura para más de una.</param>
    public SistemaInformatico Sistema(Guid empresaId, bool variasEmpresas) => new(
        Fabricante.NombreRazon, Fabricante.Nif.Trim(), NombreSistema, CodigoSistema, VersionSistema, empresaId.ToString("N"),
        // Solo cumple el Reglamento (RD 1007/2023) remitiendo los registros: no los firma ni lleva el registro de eventos de los que no se remiten.
        SoloVerifactu: true, AdmiteVariasEmpresas: true, variasEmpresas);
}
