using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Dominio;
using AlxorCore.Nucleo.Resultados;

namespace AlxorCore.Contabilidad.Dominio.Plastico;

/// <summary>Los datos con los que se declara: los CIP, cada cuánto y con quién habla la Agencia Tributaria.</summary>
/// <param name="Mensual">La empresa presenta el IVA cada mes, y entonces también este impuesto (art. 82.1 de la Ley 7/2022).</param>
public sealed record DatosConfiguracionPlastico(string? CipFabricante, string? CipAdquirente, bool Mensual, string? ContactoNombre, string? ContactoTelefono, string? ContactoEmail);

/// <summary>Los datos de la empresa en el impuesto sobre los envases de plástico.</summary>
public sealed class ConfiguracionPlastico : RaizAgregadoEmpresa<Guid>
{
    public const int LongitudMaximaContacto = 120;

    private ConfiguracionPlastico(Guid id)
        : base(id, Guid.Empty)
    {
    }

    private ConfiguracionPlastico(Guid id, Guid empresaId)
        : base(id, empresaId)
    {
    }

    public string? CipFabricante { get; private set; }

    public string? CipAdquirente { get; private set; }

    public bool Mensual { get; private set; }

    public string? ContactoNombre { get; private set; }

    public string? ContactoTelefono { get; private set; }

    public string? ContactoEmail { get; private set; }

    public static ConfiguracionPlastico Nueva(Guid empresaId) => new(Guid.NewGuid(), empresaId);

    /// <summary>El CIP con el que se presenta. En la solicitud de devolución vale el que tenga la empresa.</summary>
    public string? Cip(ActividadPlastico actividad) => actividad switch
    {
        ActividadPlastico.Fabricante => CipFabricante,
        ActividadPlastico.Adquirente => CipAdquirente,
        _ => CipAdquirente ?? CipFabricante,
    };

    public Resultado Actualizar(DatosConfiguracionPlastico datos)
    {
        ArgumentNullException.ThrowIfNull(datos);
        var fabricante = CodigoPlastico.Normalizar(datos.CipFabricante);
        var adquirente = CodigoPlastico.Normalizar(datos.CipAdquirente);
        var motivo = (fabricante is null ? null : CodigoPlastico.MotivoNoValido(fabricante, CodigoPlastico.Fabricante))
            ?? (adquirente is null ? null : CodigoPlastico.MotivoNoValido(adquirente, CodigoPlastico.Adquirente));
        if (motivo is not null)
        {
            return Resultado.Fallo(Error.Validacion("plastico.cip_no_valido", motivo));
        }

        var telefono = Telefono.Revisar(datos.ContactoTelefono, "El teléfono de la persona de contacto");
        var email = CorreoElectronico.Revisar(datos.ContactoEmail, "El email de la persona de contacto");
        if (telefono.EsFallo || email.EsFallo)
        {
            return Resultado.Fallo(telefono.EsFallo ? telefono.Error : email.Error);
        }

        var nombre = datos.ContactoNombre?.Trim() is { Length: > 0 } n ? n : null;
        if (nombre?.Length > LongitudMaximaContacto)
        {
            return Resultado.Fallo(Error.Validacion("plastico.contacto_largo", $"El nombre de la persona de contacto no puede pasar de {LongitudMaximaContacto} caracteres."));
        }

        (CipFabricante, CipAdquirente, Mensual) = (fabricante, adquirente, datos.Mensual);
        (ContactoNombre, ContactoTelefono, ContactoEmail) = (nombre, telefono.Valor, email.Valor);
        return Resultado.Ok();
    }
}
