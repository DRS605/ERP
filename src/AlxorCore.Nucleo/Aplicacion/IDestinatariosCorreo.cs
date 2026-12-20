using AlxorCore.Nucleo.Comun;

namespace AlxorCore.Nucleo.Aplicacion;

/// <summary>
/// Un email al que se puede enviar un documento de un tercero, con su procedencia (la ficha, los emails
/// por uso del tercero o una persona de contacto). Los <see cref="Recomendado"/> son los que se usan si
/// al enviar no se escribe ninguno.
/// </summary>
public sealed record DestinatarioCorreo(string Email, string? Nombre, string Origen, bool Recomendado);

/// <summary>
/// Puerto que resuelve a qué emails enviar un documento de un cliente o un proveedor según su uso
/// (facturas, pedidos…). Lo implementa Terceros; lo usan Documentos y Compras sin depender de Terceros.
/// </summary>
public interface IDestinatariosCorreo
{
    Task<IReadOnlyList<DestinatarioCorreo>> DeClienteAsync(Guid clienteId, UsoCorreo uso, CancellationToken ct = default);

    Task<IReadOnlyList<DestinatarioCorreo>> DeProveedorAsync(Guid proveedorId, UsoCorreo uso, CancellationToken ct = default);
}
