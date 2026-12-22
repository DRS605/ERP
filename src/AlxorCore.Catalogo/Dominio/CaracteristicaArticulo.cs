using AlxorCore.Nucleo.Dominio;

namespace AlxorCore.Catalogo.Dominio;

/// <summary>Una característica que llevan los artículos de una familia, en el orden de su lista.</summary>
/// <param name="Obligatoria">La ficha de sus artículos no se guarda sin ella.</param>
public sealed record CaracteristicaDeFamilia(Guid CaracteristicaId, bool Obligatoria = false);

/// <summary>
/// El valor de una característica en un artículo <b>desde una fecha</b>: el vigente es el último que ha empezado. Los
/// anteriores se conservan (el calibre medio de cada campaña, el certificado que ha ido cambiando).
/// </summary>
public sealed class CaracteristicaArticulo : RaizAgregadoGrupo<Guid>
{
    private CaracteristicaArticulo(Guid id)
        : base(id, Guid.Empty)
    {
    }

    public CaracteristicaArticulo(Guid grupoId, Guid productoId, Guid caracteristicaId, DateOnly desde, ValorCaracteristica? valor, DateTimeOffset ahora)
        : base(Guid.NewGuid(), grupoId)
    {
        ProductoId = productoId;
        CaracteristicaId = caracteristicaId;
        Desde = desde;
        CreadoEn = ahora;
        Cambiar(valor);
    }

    public Guid ProductoId { get; private set; }

    public Guid CaracteristicaId { get; private set; }

    /// <summary>Primer día en que vale.</summary>
    public DateOnly Desde { get; private set; }

    /// <summary>Como lo da <see cref="Caracteristica.Leer"/>. Null = desde esa fecha no tiene valor.</summary>
    public string? Valor { get; private set; }

    /// <summary>El valor de un número, para buscar por rango.</summary>
    public decimal? Numero { get; private set; }

    public DateTimeOffset CreadoEn { get; private set; }

    /// <summary>Corrige el valor de esa misma fecha.</summary>
    public void Cambiar(ValorCaracteristica? valor)
    {
        Valor = valor?.Valor;
        Numero = valor?.Numero;
    }
}
