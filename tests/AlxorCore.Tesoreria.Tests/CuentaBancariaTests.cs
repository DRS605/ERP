using AlxorCore.Tesoreria.Dominio;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Tesoreria.Tests;

public sealed class CuentaBancariaTests
{
    private static readonly RelojFijo Reloj = new();
    private static readonly Guid Empresa = Guid.NewGuid();
    private static readonly DatosFichaCuenta Datos = new("Operativa", "ES91 2100 0418 4502 0005 1332") { Codigo = "01" };

    [Fact]
    public void Una_nueva_toma_la_entidad_y_el_bic_de_su_iban()
    {
        var cuenta = CuentaBancaria.Crear(Empresa, Datos, true, Reloj).Valor;
        (cuenta.Codigo, cuenta.Iban, cuenta.Banco, cuenta.Bic).Should().Be(("01", "ES9121000418450200051332", "CaixaBank", "CAIXESBBXXX"));
        (cuenta.Activa, cuenta.Predeterminada, cuenta.Raiz).Should().Be((true, true, "572"));
        cuenta.Condiciones.Should().Be(CondicionesBancarias.Ninguna);
    }

    [Fact]
    public void Si_un_dato_no_vale_no_cambia_nada()
    {
        var cuenta = CuentaBancaria.Crear(Empresa, Datos, false, Reloj).Valor;
        foreach (var (datos, codigo) in new (DatosFichaCuenta, string)[]
        {
            (Datos with { Alias = " " }, "cuenta.alias_vacio"),
            (Datos with { Alias = "Otra", Subcuenta = "43000001" }, "cuenta.subcuenta_no_valida"),
            (Datos with { Alias = "Otra", Subcuenta = "57200001", Tipo = TipoCuentaBancaria.Credito }, "cuenta.subcuenta_no_valida"),
            (Datos with { Alias = "Otra", SufijoOrdenante = "1" }, "cuenta.sufijo_no_valido"),
            (Datos with { Alias = "Otra", IdentificadorAcreedor = "ES00000B12345674" }, "acreedor.identificador_invalido"),
            (Datos with { Alias = "Otra", Condiciones = new() { GestionPorcentaje = 101m } }, "cuenta.porcentaje_no_valido"),
            (Datos with { Alias = "Otra", Condiciones = new() { DescuentoLimite = -1m } }, "cuenta.importe_no_valido"),
            (Datos with { Alias = "Otra", Condiciones = new() { DescuentoDiasMinimos = 400 } }, "cuenta.dias_no_validos"),
        })
        {
            cuenta.Actualizar(datos).Error.Codigo.Should().Be(codigo);
            cuenta.Alias.Should().Be("Operativa");
        }
    }

    [Fact]
    public void Al_pasar_a_poliza_pide_otra_cuenta_contable_y_sin_decir_nada_conserva_la_suya()
    {
        var cuenta = CuentaBancaria.Crear(Empresa, Datos with { Condiciones = new() { Transferencia = 0.45m } }, false, Reloj).Valor;
        cuenta.PonerSubcuenta("57200001");

        cuenta.Actualizar(Datos with { Alias = "Principal", Codigo = null }).EsCorrecto.Should().BeTrue();
        (cuenta.Codigo, cuenta.Subcuenta, cuenta.Condiciones.Transferencia).Should().Be(("01", "57200001", 0.45m));

        cuenta.Actualizar(Datos with { Tipo = TipoCuentaBancaria.Credito }).EsCorrecto.Should().BeTrue();
        (cuenta.Subcuenta, cuenta.Raiz).Should().Be((null, "5201"));
    }
}
