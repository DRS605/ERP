namespace AlxorCore.Nucleo.Comun;

/// <summary>Quién hace algo. El nombre se guarda como era entonces.</summary>
public sealed record Autor(Guid? Id, string Nombre)
{
    public const int LongitudMaximaNombre = 160;
}
