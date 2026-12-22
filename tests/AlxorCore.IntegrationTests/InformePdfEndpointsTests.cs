using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using FluentAssertions;
using UglyToad.PdfPig;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>Pruebas de integración de la impresión de informes (PDF A4 con plantilla de empresa).</summary>
public sealed class InformePdfEndpointsTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public InformePdfEndpointsTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record RegistroPeticion(string Email, string Nombre, string Contrasena);

    private sealed record LoginPeticion(string Email, string Contrasena);

    private sealed record LoginRespuesta(string Token);

    private sealed record CrearEmpresaPeticion(string Nif, string RazonSocial);

    private sealed record EmpresaDto(Guid Id, string Nif, string RazonSocial);

    private sealed record SeleccionRespuesta(string Token, Guid EmpresaId);

    private sealed record ColumnaPeticion(string Titulo, bool Numerica);

    private sealed record InformePdfPeticion(string Titulo, string? Subtitulo, object[] Columnas, string[][] Filas, string[]? Totales);

    private sealed record EnviarInformePeticion(string Email, string? Asunto, string? Cuerpo, InformePdfPeticion Informe);

    private static int _contadorNif = 70_000_000;

    private static string EmailUnico() => $"u{Guid.NewGuid():N}@ejemplo.com";

    private static string GenerarNif()
    {
        const string letras = "TRWAGMYFPDXBNJZSQVHLCKE";
        var numero = System.Threading.Interlocked.Increment(ref _contadorNif) % 100_000_000;
        return $"{numero:D8}{letras[numero % 23]}";
    }

    private async Task<HttpClient> ClienteConEmpresaAsync()
    {
        var cliente = _fabrica.CreateClient();
        var email = EmailUnico();
        await cliente.PostAsJsonAsync("/auth/registro", new RegistroPeticion(email, "Ana", "contrasena123"));
        var login = await cliente.PostAsJsonAsync("/auth/login", new LoginPeticion(email, "contrasena123"));
        var token = (await login.Content.ReadFromJsonAsync<LoginRespuesta>())!.Token;
        cliente.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var crear = await cliente.PostAsJsonAsync("/empresas", new CrearEmpresaPeticion(GenerarNif(), "Mi Empresa SL"));
        var empresa = await crear.Content.ReadFromJsonAsync<EmpresaDto>();
        var seleccion = await cliente.PostAsync(new Uri($"/empresas/{empresa!.Id}/seleccionar", UriKind.Relative), content: null);
        var alcance = await seleccion.Content.ReadFromJsonAsync<SeleccionRespuesta>();
        cliente.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", alcance!.Token);
        return cliente;
    }

    [Fact]
    public async Task Generar_pdf_de_informe_devuelve_un_pdf()
    {
        var cliente = await ClienteConEmpresaAsync();

        var peticion = new InformePdfPeticion(
            "Pagos pendientes",
            "3 registros",
            new object[] { new ColumnaPeticion("Concepto", false), new ColumnaPeticion("Importe", true) },
            new[]
            {
                new[] { "Maquinaria de obra", "6.050,00 €" },
                new[] { "Asesoría fiscal", "318,00 €" },
                new[] { "Formación externa", "363,00 €" },
            },
            new[] { "Total · 3", "6.731,00 €" });

        var respuesta = await cliente.PostAsJsonAsync("/informes/pdf", peticion);

        respuesta.StatusCode.Should().Be(HttpStatusCode.OK);
        respuesta.Content.Headers.ContentType!.MediaType.Should().Be("application/pdf");
        var bytes = await respuesta.Content.ReadAsByteArrayAsync();
        bytes.Length.Should().BeGreaterThan(500);
        System.Text.Encoding.ASCII.GetString(bytes, 0, 4).Should().Be("%PDF");
    }

    [Fact]
    public async Task Informe_sin_columnas_devuelve_400()
    {
        var cliente = await ClienteConEmpresaAsync();

        var peticion = new InformePdfPeticion("Vacío", null, Array.Empty<object>(), Array.Empty<string[]>(), null);

        var respuesta = await cliente.PostAsJsonAsync("/informes/pdf", peticion);

        respuesta.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Enviar_informe_por_correo_responde_204()
    {
        var cliente = await ClienteConEmpresaAsync();

        var informe = new InformePdfPeticion(
            "Pagos pendientes",
            "1 registro",
            new object[] { new ColumnaPeticion("Concepto", false), new ColumnaPeticion("Importe", true) },
            new[] { new[] { "Asesoría fiscal", "318,00 €" } },
            new[] { "Total · 1", "318,00 €" });
        var peticion = new EnviarInformePeticion("destino@ejemplo.com", "Informe de pagos", null, informe);

        var respuesta = await cliente.PostAsJsonAsync("/informes/pdf/email", peticion);

        respuesta.StatusCode.Should().Be(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task Enviar_informe_sin_destinatario_devuelve_400()
    {
        var cliente = await ClienteConEmpresaAsync();

        var informe = new InformePdfPeticion(
            "Pagos",
            null,
            new object[] { new ColumnaPeticion("Concepto", false) },
            new[] { new[] { "Asesoría fiscal" } },
            null);
        var peticion = new EnviarInformePeticion("", null, null, informe);

        var respuesta = await cliente.PostAsJsonAsync("/informes/pdf/email", peticion);

        respuesta.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public async Task Una_fila_de_varias_lineas_no_se_parte_entre_dos_paginas(int sueltas)
    {
        var cliente = await ClienteConEmpresaAsync();
        var filas = Enumerable.Range(0, sueltas).Select(i => new[] { $"S{i}", "" }).Concat(Enumerable.Range(0, 40).Select(i => new[] { $"A{i}\nB{i}\nC{i}", $"{i}" })).ToArray();
        var respuesta = await cliente.PostAsJsonAsync("/informes/pdf", new InformePdfPeticion("PRUEBA", null, [new ColumnaPeticion("Texto", false), new ColumnaPeticion("Número", true)], filas, null));
        respuesta.StatusCode.Should().Be(HttpStatusCode.OK);

        using var pdf = PdfDocument.Open(await respuesta.Content.ReadAsByteArrayAsync());
        pdf.NumberOfPages.Should().BeGreaterThan(2);
        var paginas = pdf.GetPages().Select(p => p.GetWords().Select(w => w.Text).ToHashSet()).ToList();
        for (var i = 0; i < 40; i++)
        {
            paginas.Should().ContainSingle(p => p.Contains($"A{i}")).Which.Should().Contain([$"B{i}", $"C{i}"]);
        }
    }
}
