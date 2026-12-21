using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Dominio;
using AlxorCore.Nucleo.Resultados;

namespace AlxorCore.Catalogo.Dominio;

/// <summary>
/// Cuenta contable de un artículo o de una familia en <b>una empresa</b> para un uso (ventas, compras y sus devoluciones) y,
/// si se quiere, para un tipo de cliente o proveedor. Los artículos y las familias son del grupo; su contabilización es de
/// cada empresa porque cada una lleva su plan.
/// </summary>
public sealed class CuentaArticulo : RaizAgregadoEmpresa<Guid>
{
    public const int LongitudMinimaCuenta = 3;
    public const int LongitudMaximaCuenta = 12;
    public const int LongitudMaximaTipo = 80;

    private CuentaArticulo(Guid id)
        : base(id, Guid.Empty)
    {
        TipoTercero = null!;
        Cuenta = null!;
    }

    private CuentaArticulo(Guid empresaId, Guid? productoId, Guid? familiaId, UsoCuentaArticulo uso, string tipoTercero, string cuenta)
        : base(Guid.NewGuid(), empresaId)
    {
        ProductoId = productoId;
        FamiliaId = familiaId;
        Uso = uso;
        TipoTercero = tipoTercero;
        Cuenta = cuenta;
    }

    /// <summary>Artículo del que es la cuenta. Null si es de una familia.</summary>
    public Guid? ProductoId { get; private set; }

    /// <summary>Familia de la que es la cuenta. Null si es de un artículo.</summary>
    public Guid? FamiliaId { get; private set; }

    public UsoCuentaArticulo Uso { get; private set; }

    /// <summary>Tipo de cliente (ventas) o de proveedor (compras) para el que vale. Vacío = para todos.</summary>
    public string TipoTercero { get; private set; }

    /// <summary>Código de la cuenta (3 a 12 dígitos).</summary>
    public string Cuenta { get; private set; }

    public static Resultado<CuentaArticulo> DeArticulo(Guid empresaId, Guid productoId, UsoCuentaArticulo uso, string? tipoTercero, string? cuenta) =>
        Crear(empresaId, productoId, null, uso, tipoTercero, cuenta);

    public static Resultado<CuentaArticulo> DeFamilia(Guid empresaId, Guid familiaId, UsoCuentaArticulo uso, string? tipoTercero, string? cuenta) =>
        Crear(empresaId, null, familiaId, uso, tipoTercero, cuenta);

    /// <summary>Toma la cuenta (y cómo está escrito el tipo) de otra del mismo uso y tipo.</summary>
    public void Tomar(CuentaArticulo otra)
    {
        ArgumentNullException.ThrowIfNull(otra);
        TipoTercero = otra.TipoTercero;
        Cuenta = otra.Cuenta;
    }

    /// <summary>¿Es del lado de las ventas? Decide si el tipo es de clientes o de proveedores.</summary>
    public static bool EsDeVentas(UsoCuentaArticulo uso) => uso is UsoCuentaArticulo.Ventas or UsoCuentaArticulo.DevolucionVentas;

    /// <summary>Nombre del uso para los mensajes.</summary>
    public static string Nombre(UsoCuentaArticulo uso) => uso switch
    {
        UsoCuentaArticulo.Ventas => "ventas",
        UsoCuentaArticulo.DevolucionVentas => "devoluciones de ventas",
        UsoCuentaArticulo.Compras => "compras",
        UsoCuentaArticulo.DevolucionCompras => "devoluciones de compras",
        _ => uso.ToString(),
    };

    /// <summary>
    /// Que la cuenta sea de un grupo del plan que tenga sentido para el uso: las ventas no van a gastos, existencias ni
    /// inmovilizado, y las compras no van a ingresos. Lo demás se admite (p. ej. una venta por cuenta de otro, a una 4).
    /// </summary>
    public static Error? Comprobar(UsoCuentaArticulo uso, string? cuenta)
    {
        var codigo = cuenta?.Trim() ?? string.Empty;
        if (!Enum.IsDefined(uso))
        {
            return Error.Validacion("cuenta_articulo.uso_no_valido", "Indica para qué es la cuenta: ventas, compras o sus devoluciones.");
        }

        if (codigo.Length is < LongitudMinimaCuenta or > LongitudMaximaCuenta || !codigo.All(char.IsAsciiDigit))
        {
            return Error.Validacion("cuenta_articulo.cuenta_invalida",
                codigo.Length == 0
                    ? $"Falta la cuenta de {Nombre(uso)}."
                    : $"La cuenta de {Nombre(uso)} «{codigo}» no es válida: han de ser de {LongitudMinimaCuenta} a {LongitudMaximaCuenta} dígitos.");
        }

        if (EsDeVentas(uso) && codigo[0] is '6' or '2' or '3')
        {
            return Error.Validacion("cuenta_articulo.grupo_no_valido",
                $"La cuenta {codigo} no puede ser de {Nombre(uso)}: es de {(codigo[0] == '6' ? "gastos" : codigo[0] == '2' ? "inmovilizado" : "existencias")}. Elige una de ingresos (grupo 7).");
        }

        return !EsDeVentas(uso) && codigo[0] == '7'
            ? Error.Validacion("cuenta_articulo.grupo_no_valido",
                $"La cuenta {codigo} no puede ser de {Nombre(uso)}: es de ingresos. Elige una de compras y gastos (grupo 6) o de inmovilizado (grupo 2).")
            : null;
    }

    private static Resultado<CuentaArticulo> Crear(Guid empresaId, Guid? productoId, Guid? familiaId, UsoCuentaArticulo uso, string? tipoTercero, string? cuenta)
    {
        if (Comprobar(uso, cuenta) is { } error)
        {
            return Resultado.Fallo<CuentaArticulo>(error);
        }

        var tipo = tipoTercero?.Trim() ?? string.Empty;
        return tipo.Length > LongitudMaximaTipo
            ? Resultado.Fallo<CuentaArticulo>(Error.Validacion("cuenta_articulo.tipo_largo", $"El tipo de cliente o proveedor no puede superar {LongitudMaximaTipo} caracteres."))
            : Resultado.Ok(new CuentaArticulo(empresaId, productoId, familiaId, uso, tipo, cuenta!.Trim()));
    }
}
