using AlxorCore.Catalogo.Aplicacion;
using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Organizacion.Aplicacion.Modelos;
using AlxorCore.Organizacion.Aplicacion.Puertos;
using AlxorCore.Organizacion.Dominio;
using AlxorCore.Terceros.Aplicacion;

namespace AlxorCore.Facturacion.Aplicacion;

/// <summary>La cadena de registros de facturación de cada empresa.</summary>
public interface IRepositorioRegistros
{
    /// <summary>
    /// El último de la cadena, o null si no hay ninguno. Reserva la cadena de la empresa hasta el siguiente guardado, de modo que dos registros simultáneos no se
    /// encadenen con el mismo anterior: se llama justo antes de generar el registro y se guarda después.
    /// </summary>
    Task<UltimoRegistro?> UltimoAsync(Guid empresaId, CancellationToken ct = default);

    void Agregar(RegistroFacturacion registro);

    /// <summary>El último de esa clase que tiene la factura.</summary>
    Task<RegistroFacturacion?> DeFacturaAsync(Guid facturaId, ClaseRegistro clase, CancellationToken ct = default);
}

/// <summary>
/// Genera el registro de facturación de una factura al expedirla y al anularla (RD 1007/2023, arts. 9 a 11): su contenido, su huella encadenada con la del
/// anterior y el fichero que se remite. Va en la misma transacción que la factura. Lo usan todas las que expiden o anulan.
/// </summary>
public sealed class RegistradorFacturas
{
    private readonly IConsultaEmpresas _empresas;
    private readonly IRepositorioRegistros _registros;
    private readonly IResolverIvaEmpresa _tipos;
    private readonly IConsultaClientes _clientes;
    private readonly IAvisosPeticion _avisos;
    private readonly OpcionesVerifactu _opciones;
    private readonly IReloj _reloj;

    public RegistradorFacturas(IConsultaEmpresas empresas, IRepositorioRegistros registros, IResolverIvaEmpresa tipos, IConsultaClientes clientes, IAvisosPeticion avisos,
        OpcionesVerifactu opciones, IReloj reloj)
    {
        (_empresas, _registros, _tipos, _clientes, _avisos, _opciones, _reloj) = (empresas, registros, tipos, clientes, avisos, opciones, reloj);
    }

    /// <summary>Registra una factura recién hecha. Si la empresa remite sus registros a la AEAT y este no lo admitiría, la factura no se puede expedir.</summary>
    public async Task<Resultado> AltaAsync(Guid empresaId, Factura factura, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(factura);
        if (await _empresas.ObtenerAsync(empresaId, ct).ConfigureAwait(false) is not { } emisor)
        {
            return Resultado.Fallo(SinEmpresa);
        }

        var alta = await ContenidoAsync(factura, emisor, ct).ConfigureAwait(false);
        var remite = emisor.ModalidadFacturacion == ModalidadFacturacion.Verifactu;
        if (remite && await NoLoAdmiteAsync(factura, alta, ct).ConfigureAwait(false) is { } no)
        {
            return Resultado.Fallo(no);
        }

        var (anterior, sistema, ahora) = await CadenaAsync(emisor, ct).ConfigureAwait(false);
        var registro = RegistroFacturacion.DeAlta(empresaId, factura.Id, alta, anterior, ahora, emisor.ModalidadFacturacion);
        var xml = XmlRegistro.Alta(alta with { Referencia = Referencia(registro) }, Cierre(registro, sistema));
        if (remite && XmlRegistro.Comprobar(xml) is { } incumple)
        {
            return Resultado.Fallo(Error.Validacion("verifactu.formato", $"El registro de facturación no cumple el formato de la AEAT: {incumple}"));
        }

        registro.GuardarXml(xml);
        factura.Registrar(registro);
        _registros.Agregar(registro);
        return Resultado.Ok();
    }

    /// <summary>Anula la factura y genera su registro de anulación.</summary>
    public async Task<Resultado> AnulacionAsync(Guid empresaId, Factura factura, string? motivo, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(factura);
        if (await _empresas.ObtenerAsync(empresaId, ct).ConfigureAwait(false) is not { } emisor)
        {
            return Resultado.Fallo(SinEmpresa);
        }

        var (anterior, sistema, ahora) = await CadenaAsync(emisor, ct).ConfigureAwait(false);
        var id = new IdFactura(emisor.Nif, factura.NumeroCompleto, factura.FechaEmision);
        var registro = RegistroFacturacion.DeAnulacion(empresaId, factura.Id, id, anterior, ahora, emisor.ModalidadFacturacion);
        if (factura.Anular(motivo, registro) is { EsFallo: true } no)
        {
            return no;
        }

        registro.GuardarXml(XmlRegistro.Anulacion(new AnulacionRegistro(id) { Referencia = Referencia(registro) }, Cierre(registro, sistema)));
        _registros.Agregar(registro);
        return Resultado.Ok();
    }

    /// <summary>Lo que impediría expedir esta factura si la empresa remite sus registros a la AEAT. Null si se puede.</summary>
    public async Task<Error?> RevisarAsync(Guid empresaId, Factura factura, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(factura);
        return await _empresas.ObtenerAsync(empresaId, ct).ConfigureAwait(false) is { ModalidadFacturacion: ModalidadFacturacion.Verifactu } emisor
            ? await NoLoAdmiteAsync(factura, await ContenidoAsync(factura, emisor, ct).ConfigureAwait(false), ct).ConfigureAwait(false) : null;
    }

    /// <summary>El registro de una factura en el formato de la AEAT. El de las anteriores a que se guardara se escribe con lo que se registró de ellas. Null si no lo tiene.</summary>
    public async Task<string?> XmlAsync(Guid empresaId, Factura factura, ClaseRegistro clase, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(factura);
        if (await _registros.DeFacturaAsync(factura.Id, clase, ct).ConfigureAwait(false) is not { } registro)
        {
            return null;
        }

        if (registro.Xml is { } guardado)
        {
            return guardado;
        }

        if (await _empresas.ObtenerAsync(empresaId, ct).ConfigureAwait(false) is not { } emisor)
        {
            return null;
        }

        var cierre = Cierre(registro, await SistemaAsync(empresaId, ct).ConfigureAwait(false));
        return clase == ClaseRegistro.Anulacion ? XmlRegistro.Anulacion(new AnulacionRegistro(registro.Factura) { Referencia = Referencia(registro) }, cierre)
            : XmlRegistro.Alta(await ContenidoAsync(factura, emisor, ct).ConfigureAwait(false) with
            {
                Factura = registro.Factura, TipoFactura = registro.TipoFactura!, CuotaTotal = registro.CuotaTotal ?? 0m, ImporteTotal = registro.ImporteTotal ?? 0m, Referencia = Referencia(registro),
            }, cierre);
    }

    private static readonly Error SinEmpresa = Error.NoEncontrado("empresa.no_encontrada", "La empresa no existe.");

    private static string Referencia(RegistroFacturacion registro) => registro.Id.ToString("N");

    private static CierreRegistro Cierre(RegistroFacturacion r, SistemaInformatico sistema) => new(r.Anterior, r.HuellaAnterior, sistema, r.Generacion, r.Huella);

    private async Task<SistemaInformatico> SistemaAsync(Guid empresaId, CancellationToken ct) =>
        _opciones.Sistema(empresaId, await _empresas.HayVariasAsync(ct).ConfigureAwait(false));

    /// <summary>
    /// El último registro, el programa y la hora del que va a generarse. Antes de encadenarlo se mira que el último conserve su huella y que no esté fechado después
    /// (Orden HAC/1177/2024, art. 7): se avisa, pero no se deja de facturar por ello.
    /// </summary>
    private async Task<(UltimoRegistro? Anterior, SistemaInformatico Sistema, DateTimeOffset Ahora)> CadenaAsync(EmpresaDto emisor, CancellationToken ct)
    {
        var sistema = await SistemaAsync(emisor.Id, ct).ConfigureAwait(false);
        var anterior = await _registros.UltimoAsync(emisor.Id, ct).ConfigureAwait(false);
        var ahora = _reloj.Ahora;
        if (emisor.ModalidadFacturacion == ModalidadFacturacion.Verifactu && anterior is not null)
        {
            if (!anterior.HuellaCorrecta)
            {
                _avisos.Avisar($"El último registro de facturación ({anterior.Factura?.Numero}) no conserva su huella: comprueba la cadena de registros.");
            }

            if (anterior.GeneradoEn > ahora.AddMinutes(1))
            {
                _avisos.Avisar($"El último registro de facturación tiene una hora posterior a la actual ({anterior.GeneradoEn.ToOffset(ahora.Offset):dd/MM/yyyy HH:mm}): comprueba el reloj del servidor.");
            }
        }

        return (anterior, sistema, ahora);
    }

    private async Task<AltaRegistro> ContenidoAsync(Factura factura, EmpresaDto emisor, CancellationToken ct)
    {
        var tipos = new Dictionary<string, IvaResuelto>(StringComparer.OrdinalIgnoreCase);
        foreach (var codigo in factura.Lineas.Select(l => l.CodigoIva).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (await _tipos.ResolverAsync(emisor.Id, codigo, ct).ConfigureAwait(false) is { } iva)
            {
                tipos[codigo] = iva;
            }
        }

        return ContenidoRegistro.De(factura, emisor, tipos);
    }

    private async Task<Error?> NoLoAdmiteAsync(Factura factura, AltaRegistro alta, CancellationToken ct)
    {
        // Solo un particular puede no dar su NIF (RD 1619/2012, art. 6.1.d).
        if (alta.SinIdentificar && factura.ClienteId is { } id && await _clientes.ObtenerAsync(id, ct).ConfigureAwait(false) is { EsParticular: false } cliente)
        {
            return Error.Validacion("verifactu.cliente_sin_nif", $"Falta el NIF de {cliente.Nombre}. Solo es optativo en las facturas a particulares.");
        }

        return ReglasRegistro.Comprobar(alta, _reloj.Hoy);
    }
}
