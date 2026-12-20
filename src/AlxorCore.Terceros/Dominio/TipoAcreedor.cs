using AlxorCore.Nucleo.Comun;

namespace AlxorCore.Terceros.Dominio;

/// <summary>
/// Tipo de acreedor: qué presta a la empresa quien no es proveedor de su actividad (cuenta 410). Clasifica
/// los acreedores en la lista y en los informes, y al elegirlo se propone su parte fiscal (régimen de IVA,
/// IVA por defecto, retención y su clave) según <see cref="TiposAcreedor"/>.
/// </summary>
public enum TipoAcreedor
{
    /// <summary>Servicios de empresas: mantenimiento, limpieza, reparaciones, publicidad…</summary>
    Servicios = 1,

    /// <summary>Profesional independiente (abogado, asesor, gestor, arquitecto…).</summary>
    Profesional = 2,

    /// <summary>Arrendador de un inmueble urbano (local, oficina, nave).</summary>
    Arrendador = 3,

    /// <summary>Suministros: electricidad, agua, gas, teléfono, internet.</summary>
    Suministros = 4,

    /// <summary>Transporte de mercancías y mensajería.</summary>
    Transportista = 5,

    /// <summary>Comisionista o agente comercial que cobra comisión.</summary>
    Comisionista = 6,

    /// <summary>Compañía de seguros.</summary>
    Aseguradora = 7,

    /// <summary>Banco o entidad financiera.</summary>
    Financiera = 8,

    /// <summary>Administración pública (tasas, licencias y tributos).</summary>
    Administracion = 9,
}

/// <summary>
/// Un tipo de acreedor con lo que se propone para él: la cuenta de gasto del PGC donde suele ir lo que se
/// le paga, el régimen y el IVA, y la retención de IRPF (a persona física o entidad en atribución de rentas,
/// y a sociedad) con su clave.
/// </summary>
public sealed record DescripcionTipoAcreedor(
    TipoAcreedor Tipo,
    string Nombre,
    string Descripcion,
    string CuentaGasto,
    RegimenIvaProveedor RegimenIva,
    string? CodigoIvaDefecto,
    decimal IrpfPersonaFisica,
    decimal IrpfEntidad,
    string? ClaveRetencion);

/// <summary>Parte fiscal que se propone para un acreedor de un tipo y con un NIF concretos.</summary>
public sealed record PropuestaFiscalAcreedor(RegimenIvaProveedor RegimenIva, string? CodigoIvaDefecto, decimal PorcentajeIrpf, string? ClaveRetencion);

/// <summary>
/// Catálogo de tipos de acreedor y su propuesta fiscal. Es una propuesta: la ficha la muestra al elegir el
/// tipo y la importación la aplica a las columnas vacías; lo que se indique expresamente manda.
/// </summary>
public static class TiposAcreedor
{
    /// <summary>Los tipos en el orden en que se ofrecen.</summary>
    public static IReadOnlyList<DescripcionTipoAcreedor> Catalogo { get; } =
    [
        new(TipoAcreedor.Servicios, "Servicios", "Mantenimiento, limpieza, reparaciones, publicidad y otros servicios de empresas.",
            "629", RegimenIvaProveedor.General, null, 0m, 0m, null),
        new(TipoAcreedor.Profesional, "Profesional independiente", "Abogados, asesores, gestores, arquitectos, notarios…: retención del 15 % si es persona física.",
            "623", RegimenIvaProveedor.General, null, 15m, 0m, ClaveRetencion.ProfesionalGeneral.Codigo),
        new(TipoAcreedor.Arrendador, "Arrendador de inmueble", "Alquiler de local, oficina o nave: retención del 19 % al arrendador, que se declara en el modelo 115.",
            "621", RegimenIvaProveedor.General, null, 19m, 19m, ClaveRetencion.Arrendamiento.Codigo),
        new(TipoAcreedor.Suministros, "Suministros", "Electricidad, agua, gas, teléfono e internet.",
            "628", RegimenIvaProveedor.General, null, 0m, 0m, null),
        new(TipoAcreedor.Transportista, "Transportista", "Transporte de mercancías y mensajería. Si es autónomo en módulos se le retiene el 1 % (clave H01).",
            "624", RegimenIvaProveedor.General, null, 0m, 0m, null),
        new(TipoAcreedor.Comisionista, "Comisionista o agente comercial", "Agentes e intermediarios que cobran comisión: retención del 15 % si es persona física.",
            "623", RegimenIvaProveedor.General, null, 15m, 0m, ClaveRetencion.ProfesionalGeneral.Codigo),
        new(TipoAcreedor.Aseguradora, "Aseguradora", "Primas de seguros: exentas de IVA.",
            "625", RegimenIvaProveedor.Exento, null, 0m, 0m, null),
        new(TipoAcreedor.Financiera, "Entidad financiera", "Bancos y financieras: comisiones e intereses, en general exentos de IVA.",
            "626", RegimenIvaProveedor.Exento, null, 0m, 0m, null),
        new(TipoAcreedor.Administracion, "Administración pública", "Tasas, licencias y tributos: sin IVA (no sujeto).",
            "631", RegimenIvaProveedor.General, "NOSUJETO", 0m, 0m, null),
    ];

    /// <summary>Descripción de un tipo de acreedor.</summary>
    public static DescripcionTipoAcreedor Describir(TipoAcreedor tipo) =>
        Catalogo.FirstOrDefault(t => t.Tipo == tipo) ?? throw new ArgumentOutOfRangeException(nameof(tipo), tipo, "Tipo de acreedor desconocido.");

    /// <summary>
    /// Parte fiscal propuesta para un acreedor de ese tipo: la retención de persona física si su NIF es de
    /// persona física o de entidad en atribución de rentas (<see cref="RetieneComoPersonaFisica"/>), y la de
    /// sociedad en otro caso (también sin NIF o con uno extranjero). Sin retención no se propone clave.
    /// </summary>
    public static PropuestaFiscalAcreedor Proponer(TipoAcreedor tipo, string? nif)
    {
        var d = Describir(tipo);
        var irpf = RetieneComoPersonaFisica(nif) ? d.IrpfPersonaFisica : d.IrpfEntidad;
        return new PropuestaFiscalAcreedor(d.RegimenIva, d.CodigoIvaDefecto, irpf, irpf > 0m ? d.ClaveRetencion : null);
    }

    /// <summary>
    /// ¿Se le retiene como a una persona física? Sí con un NIF español de persona física (DNI, NIE o K/L/M) y
    /// con el de una entidad en atribución de rentas (E comunidad de bienes, J sociedad civil), cuyas rentas
    /// se atribuyen a sus socios. No con el de una sociedad, sin NIF o con un NIF extranjero.
    /// </summary>
    public static bool RetieneComoPersonaFisica(string? nif)
    {
        var clase = Nif.Clasificar(nif);
        if (clase is ClaseNif.Dni or ClaseNif.Nie or ClaseNif.Especial)
        {
            return true;
        }

        return clase == ClaseNif.Cif && Nif.Compactar(nif)[0] is 'E' or 'J';
    }
}
