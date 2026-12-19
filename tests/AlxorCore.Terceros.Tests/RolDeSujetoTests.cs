using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Terceros.Dominio;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Terceros.Tests;

/// <summary>Lo común a los roles de un sujeto: nombre comercial propio y razón social + NIF compartidos.</summary>
public class RolDeSujetoTests
{
    private static readonly IReloj Reloj = new RelojFijo();
    private static readonly Guid Grupo = Guid.NewGuid();

    public static TheoryData<string> Roles => new() { "cliente", "proveedor", "agricultor" };

    private static IRolDeSujeto Crear(string rol) => rol switch
    {
        "cliente" => Cliente.Crear(Grupo, "Frutas Turia SL", "B12345674", null, Direccion.Vacia, 0m, Reloj).Valor,
        "proveedor" => Proveedor.Crear(Grupo, "Frutas Turia SL", "B12345674", null, Direccion.Vacia, 0m, FormaPago.Transferencia, Reloj).Valor,
        _ => Agricultor.Crear(Grupo, "Frutas Turia SL", "B12345674", null, Direccion.Vacia, 0m, Reloj).Valor,
    };

    private static string? NombreComercial(IRolDeSujeto rol) => rol switch
    {
        Cliente c => c.NombreComercial,
        Proveedor p => p.NombreComercial,
        Agricultor a => a.NombreComercial,
        _ => throw new InvalidOperationException(),
    };

    private static void EstablecerNombreComercial(IRolDeSujeto rol, string? valor)
    {
        switch (rol)
        {
            case Cliente c: c.EstablecerNombreComercial(valor); break;
            case Proveedor p: p.EstablecerNombreComercial(valor); break;
            case Agricultor a: a.EstablecerNombreComercial(valor); break;
        }
    }

    [Theory]
    [MemberData(nameof(Roles))]
    public void El_nombre_comercial_se_recorta_y_vacio_es_null(string rol)
    {
        var r = Crear(rol);

        EstablecerNombreComercial(r, "  Turia Plataforma Norte  ");
        NombreComercial(r).Should().Be("Turia Plataforma Norte");

        EstablecerNombreComercial(r, "   ");
        NombreComercial(r).Should().BeNull();

        EstablecerNombreComercial(r, new string('x', 250));
        NombreComercial(r).Should().HaveLength(200);
    }

    [Theory]
    [MemberData(nameof(Roles))]
    public void CambiarIdentidad_copia_razon_social_y_NIF_sin_tocar_el_nombre_comercial(string rol)
    {
        var r = Crear(rol);
        EstablecerNombreComercial(r, "Turia Norte");

        r.CambiarIdentidad("  Frutas Turia y Asociados SL ", " A58818501 ", Reloj);

        r.Nombre.Should().Be("Frutas Turia y Asociados SL");
        r.NifFiscal.Should().Be("A58818501");
        NombreComercial(r).Should().Be("Turia Norte");
    }

    [Theory]
    [MemberData(nameof(Roles))]
    public void CambiarIdentidad_con_nombre_vacio_no_hace_nada(string rol)
    {
        var r = Crear(rol);

        r.CambiarIdentidad(" ", null, Reloj);

        r.Nombre.Should().Be("Frutas Turia SL");
        r.NifFiscal.Should().Be("B12345674");
    }

    [Theory]
    [MemberData(nameof(Roles))]
    public void VincularSujeto_guarda_el_sujeto_y_Guid_vacio_desvincula(string rol)
    {
        var r = Crear(rol);
        var sujeto = Guid.NewGuid();

        r.VincularSujeto(sujeto);
        r.SujetoId.Should().Be(sujeto);

        r.VincularSujeto(Guid.Empty);
        r.SujetoId.Should().BeNull();
    }
}
