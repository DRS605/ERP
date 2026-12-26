namespace AlxorCore.Tesoreria.Dominio;

/// <summary>Los motivos de devolución o rechazo de un adeudo SEPA (códigos de razón de la ISO 20022).</summary>
public static class MotivosDevolucionSepa
{
    public static IReadOnlyDictionary<string, string> Todos { get; } = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["AC01"] = "Número de cuenta incorrecto",
        ["AC04"] = "Cuenta cancelada",
        ["AC06"] = "Cuenta bloqueada",
        ["AC13"] = "El deudor es un consumidor y el esquema es B2B",
        ["AG01"] = "La cuenta no admite adeudos",
        ["AG02"] = "Código de operación incorrecto",
        ["AM04"] = "Saldo insuficiente",
        ["AM05"] = "Operación duplicada",
        ["BE05"] = "Identificador del acreedor incorrecto",
        ["CNOR"] = "La entidad del acreedor no está adherida",
        ["DNOR"] = "La entidad del deudor no está adherida",
        ["FF01"] = "Formato de fichero no válido",
        ["MD01"] = "Sin mandato válido",
        ["MD02"] = "Datos del mandato incompletos o incorrectos",
        ["MD06"] = "Devolución solicitada por el deudor",
        ["MD07"] = "Deudor fallecido",
        ["MS02"] = "Rechazado por el deudor sin indicar el motivo",
        ["MS03"] = "Rechazado por la entidad sin indicar el motivo",
        ["RC01"] = "Entidad del deudor incorrecta",
        ["RR01"] = "Falta la cuenta o la identificación del deudor",
        ["RR02"] = "Falta el nombre o el domicilio del deudor",
        ["RR03"] = "Falta el nombre o el domicilio del acreedor",
        ["RR04"] = "Razones regulatorias",
        ["SL01"] = "Limitado por los servicios de la entidad del deudor",
    };

    /// <summary>Los que piden revisar la cuenta o el mandato del cliente antes de volver a domiciliar.</summary>
    public static bool RevisarMandato(string? codigo) => codigo is "AC01" or "AC04" or "AC06" or "AC13" or "AG01" or "MD01" or "MD02" or "MD07" or "RC01" or "RR01" or "SL01";

    public static string? Describir(string? codigo) => codigo is null ? null : Todos.GetValueOrDefault(codigo);
}
