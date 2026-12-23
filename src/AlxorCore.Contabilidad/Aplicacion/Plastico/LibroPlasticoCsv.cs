using System.Globalization;
using System.Text;
using AlxorCore.Contabilidad.Dominio.Plastico;
using AlxorCore.Nucleo.Comun;

namespace AlxorCore.Contabilidad.Aplicacion.Plastico;

/// <summary>
/// El libro del impuesto con las columnas del anexo V de la Orden HFP/1314/2022, en su orden: la contabilidad del fabricante o el libro de
/// existencias del adquirente. Separado por punto y coma, para Excel en español.
/// </summary>
public static class LibroPlasticoCsv
{
    private static readonly string[] DeFabricante =
        ["Nº asiento", "Concepto", "Clave producto", "Descripción producto", "Fecha", "Justificante", "Kilogramos", "Kilogramos no reciclados", "Régimen fiscal",
            "Destinatario o proveedor", "NIF"];

    private static readonly string[] DeAdquirente = DeFabricante.Where(c => c != "Descripción producto").ToArray();

    private static readonly string[] DeDevolucion = ["Nº", "Motivo", "Clave producto", "Descripción producto", "Fecha", "Justificante", "Kilogramos", "Kilogramos no reciclados",
        "Destinatario o proveedor", "NIF", "Importe"];

    public static string Generar(ActividadPlastico actividad, IReadOnlyList<AsientoPlastico> libro)
    {
        ArgumentNullException.ThrowIfNull(libro);
        var texto = new StringBuilder();
        Fila(actividad switch
        {
            ActividadPlastico.Fabricante => DeFabricante,
            ActividadPlastico.Adquirente => DeAdquirente,
            _ => DeDevolucion,
        });
        foreach (var a in libro)
        {
            var tercero = new[] { a.Tercero ?? string.Empty, a.Nif ?? string.Empty };
            string[] comunes = [a.Fecha.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture), a.Justificante, Kg(a.Kg), Kg(a.KgNoReciclado)];
            var numero = a.Numero.ToString(CultureInfo.InvariantCulture);
            var clave = ImpuestoPlastico.Letra(a.Clave);
            var concepto = ReglasLibroPlastico.Numero(actividad, a.Concepto)?.ToString(CultureInfo.InvariantCulture) ?? string.Empty;
            var regimen = ReglasLibroPlastico.Letra(actividad, a.Regimen, a.Clave) ?? string.Empty;
            Fila(actividad switch
            {
                ActividadPlastico.Fabricante => [numero, concepto, clave, a.Articulo, .. comunes, regimen, .. tercero],
                ActividadPlastico.Adquirente => [numero, concepto, clave, .. comunes, regimen, .. tercero],
                _ => [numero, a.Motivo ?? string.Empty, clave, a.Articulo, .. comunes, .. tercero, Cifra(ImpuestoPlastico.Cuota(a.KgNoReciclado), "0.00")],
            });
        }

        return texto.ToString();

        void Fila(string[] campos) => texto.AppendJoin(';', campos.Select(Escapar)).Append("\r\n");
    }

    private static string Kg(decimal kg) => Cifra(ImpuestoPlastico.Kg(kg), "0.000");

    private static string Cifra(decimal valor, string formato) => valor.ToString(formato, CultureInfo.InvariantCulture).Replace('.', ',');

    private static string Escapar(string valor)
    {
        // Un texto que empieza por = o @ lo leería Excel como una fórmula. El menos de una cifra negativa, no.
        var seguro = valor.Length > 0 && ("=+@\t".Contains(valor[0], StringComparison.Ordinal) || (valor[0] == '-' && !(valor.Length > 1 && char.IsAsciiDigit(valor[1])))) ? "'" + valor : valor;
        return seguro.IndexOfAny([';', '"', '\n', '\r']) >= 0 ? $"\"{seguro.Replace("\"", "\"\"", StringComparison.Ordinal)}\"" : seguro;
    }
}
