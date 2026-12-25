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
    private readonly IRepositorioVerifactu _verifactu;
    private readonly IResolverIvaEmpresa _tipos;
    private readonly IConsultaClientes _clientes;
    private readonly IAvisosPeticion _avisos;
    private readonly OpcionesVerifactu _opciones;
    private readonly IReloj _reloj;

    public RegistradorFacturas(IConsultaEmpresas empresas, IRepositorioRegistros registros, IRepositorioVerifactu verifactu, IResolverIvaEmpresa tipos, IConsultaClientes clientes,
        IAvisosPeticion avisos, OpcionesVerifactu opciones, IReloj reloj)
    {
        (_empresas, _registros, _verifactu, _tipos, _clientes, _avisos, _opciones, _reloj) = (empresas, registros, verifactu, tipos, clientes, avisos, opciones, reloj);
    }

    /// <summary>Registra una factura recién hecha. Si la empresa remite sus registros a la AEAT y este no lo admitiría, la factura no se puede expedir.</summary>
    public async Task<Resultado> AltaAsync(Guid empresaId, Factura factura, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(factura);
        if (await _empresas.ObtenerAsync(empresaId, ct).ConfigureAwait(false) is not { } emisor)
        {
            return Resultado.Fallo(SinEmpresa);
        }

        var anterior = await _registros.UltimoAsync(empresaId, ct).ConfigureAwait(false);
        var alta = await ContenidoAsync(factura, emisor, ct).ConfigureAwait(false);
        var destino = await DestinoAsync(emisor, ct).ConfigureAwait(false);
        if (destino.SeRemite && await NoLoAdmiteAsync(factura, alta, ct).ConfigureAwait(false) is { } no)
        {
            return Resultado.Fallo(no);
        }

        var (sistema, ahora) = await CierreAsync(emisor, destino, anterior, ct).ConfigureAwait(false);
        var registro = RegistroFacturacion.DeAlta(empresaId, factura.Id, alta, anterior, ahora, destino);
        if (Escribir(registro, alta, sistema) is { } incumple)
        {
            return Resultado.Fallo(incumple);
        }

        factura.Registrar(registro);
        _registros.Agregar(registro);
        return Resultado.Ok();
    }

    /// <summary>Guarda el registro de alta como se remite. Si no cumple el formato de la AEAT y se va a remitir, dice por qué.</summary>
    private static Error? Escribir(RegistroFacturacion registro, AltaRegistro alta, SistemaInformatico sistema)
    {
        var xml = XmlRegistro.Alta(alta with { Referencia = registro.Referencia }, Cierre(registro, sistema));
        if (registro.Estado == EstadoRemision.Pendiente && XmlRegistro.Comprobar(xml) is { } incumple)
        {
            return Error.Validacion("verifactu.formato", $"El registro de facturación no cumple el formato de la AEAT: {incumple}");
        }

        registro.GuardarXml(xml);
        return null;
    }

    /// <summary>Si la empresa remite ahora sus registros y a qué servicio. Terminado el año en que comunicó que lo dejaba, ya no.</summary>
    private async Task<DestinoRegistro> DestinoAsync(EmpresaDto emisor, CancellationToken ct)
    {
        if (emisor.ModalidadFacturacion != ModalidadFacturacion.Verifactu)
        {
            return new DestinoRegistro(emisor.ModalidadFacturacion);
        }

        var configuracion = await _verifactu.ConfiguracionAsync(ct).ConfigureAwait(false);
        return configuracion?.FinRemision < _reloj.Hoy ? new DestinoRegistro(ModalidadFacturacion.NoVerifactu)
            : new DestinoRegistro(ModalidadFacturacion.Verifactu, configuracion?.Entorno ?? EntornoAeat.Pruebas);
    }

    /// <summary>Anula la factura y genera su registro de anulación.</summary>
    public async Task<Resultado> AnulacionAsync(Guid empresaId, Factura factura, string? motivo, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(factura);
        if (await _empresas.ObtenerAsync(empresaId, ct).ConfigureAwait(false) is not { } emisor)
        {
            return Resultado.Fallo(SinEmpresa);
        }

        var anterior = await _registros.UltimoAsync(empresaId, ct).ConfigureAwait(false);
        var destino = await DestinoAsync(emisor, ct).ConfigureAwait(false);
        var anulacion = new AnulacionRegistro(new IdFactura(emisor.Nif, factura.NumeroCompleto, factura.FechaEmision))
        {
            SinRegistroPrevio = destino.SeRemite && !Consta(await _verifactu.DeFacturaAsync(factura.Id, ct).ConfigureAwait(false), destino.Entorno),
        };
        var (sistema, ahora) = await CierreAsync(emisor, destino, anterior, ct).ConfigureAwait(false);
        var registro = RegistroFacturacion.DeAnulacion(empresaId, factura.Id, anulacion, anterior, ahora, destino);
        if (factura.Anular(motivo, registro) is { EsFallo: true } no)
        {
            return no;
        }

        registro.GuardarXml(XmlRegistro.Anulacion(anulacion with { Referencia = registro.Referencia }, Cierre(registro, sistema)));
        _registros.Agregar(registro);
        return Resultado.Ok();
    }

    /// <summary>La AEAT tiene el alta de la factura, o la tendrá cuando llegue lo que se remita ahora: los que esperan van delante.</summary>
    private static bool Consta(IEnumerable<RegistroFacturacion> registros, EntornoAeat? entorno) =>
        registros.Any(r => r.Clase == ClaseRegistro.Alta && r.Entorno == entorno && (r.Consta || r.SinRespuesta));

    /// <summary>
    /// Genera otro registro de una factura para corregir el que tiene la AEAT o el que no ha aceptado: uno de alta como subsanación, con los datos corregidos, o
    /// uno de anulación. Solo cambia lo que se declara, no la factura: si lo que está mal es la factura, hay que rectificarla.
    /// </summary>
    public async Task<Resultado<RegistroFacturacion>> CorregirAsync(Guid empresaId, Factura factura, RegistroFacturacion malo, CorreccionRegistro correccion, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(factura);
        ArgumentNullException.ThrowIfNull(malo);
        ArgumentNullException.ThrowIfNull(correccion);
        if (await _empresas.ObtenerAsync(empresaId, ct).ConfigureAwait(false) is not { } emisor)
        {
            return Resultado.Fallo<RegistroFacturacion>(SinEmpresa);
        }

        // El turno de la cadena, antes de mirar los registros de la factura: así no se corrige dos veces el mismo.
        var anterior = await _registros.UltimoAsync(empresaId, ct).ConfigureAwait(false);
        var destino = new DestinoRegistro(ModalidadFacturacion.Verifactu, (await _verifactu.ConfiguracionAsync(ct).ConfigureAwait(false))?.Entorno ?? EntornoAeat.Pruebas);
        var (sistema, ahora) = await CierreAsync(emisor, destino, anterior, ct).ConfigureAwait(false);
        var suyos = await _verifactu.DeFacturaAsync(factura.Id, ct).ConfigureAwait(false);
        if (suyos.Count == 0 || suyos[^1].Id != malo.Id)
        {
            return No("verifactu.ya_corregido", $"Hay un registro posterior de {factura.NumeroCompleto}: la corrección se hace sobre el último.");
        }

        if (malo.SinRespuesta)
        {
            return No("verifactu.sin_respuesta", $"El registro de {factura.NumeroCompleto} está pendiente de la respuesta de la AEAT.");
        }

        if (malo.Estado == EstadoRemision.NoRemitido)
        {
            return No("verifactu.no_remitido", $"{factura.NumeroCompleto} se expidió sin remitir su registro a la AEAT: no hay registro que corregir.");
        }

        var consta = Consta(suyos, destino.Entorno);
        RegistroFacturacion nuevo;
        if (malo.Clase == ClaseRegistro.Anulacion)
        {
            if (malo.Consta && malo.Entorno == destino.Entorno)
            {
                return No("verifactu.anulacion_aceptada", $"La anulación de {factura.NumeroCompleto} ya consta en la AEAT.");
            }

            var anulacion = new AnulacionRegistro(malo.Factura) { SinRegistroPrevio = !consta, RechazoPrevio = consta && malo.Entorno == destino.Entorno };
            nuevo = RegistroFacturacion.DeAnulacion(empresaId, factura.Id, anulacion, anterior, ahora, destino);
            nuevo.GuardarXml(XmlRegistro.Anulacion(anulacion with { Referencia = nuevo.Referencia }, Cierre(nuevo, sistema)));
        }
        else
        {
            var corregida = CorreccionDeRegistro.Aplicar(await DeclaradoAsync(malo, factura, emisor, ct).ConfigureAwait(false), correccion);
            if (corregida.EsFallo)
            {
                return Resultado.Fallo<RegistroFacturacion>(corregida.Error);
            }

            var alta = corregida.Valor with
            {
                Subsanacion = true,
                RechazoPrevio = !consta ? AltaRegistro.NoConsta : malo.Estado == EstadoRemision.Rechazado ? AltaRegistro.SubsanacionRechazada : null,
            };
            if (await NoLoAdmiteAsync(factura, alta, ct).ConfigureAwait(false) is { } no)
            {
                return Resultado.Fallo<RegistroFacturacion>(no);
            }

            nuevo = RegistroFacturacion.DeAlta(empresaId, factura.Id, alta, anterior, ahora, destino);
            if (Escribir(nuevo, alta, sistema) is { } incumple)
            {
                return Resultado.Fallo<RegistroFacturacion>(incumple);
            }
        }

        _registros.Agregar(nuevo.Corrigiendo(malo));
        return Resultado.Ok(nuevo);

        static Resultado<RegistroFacturacion> No(string codigo, string mensaje) => Resultado.Fallo<RegistroFacturacion>(Error.Conflicto(codigo, mensaje));
    }

    /// <summary>Lo que declara un registro de alta y lo que declararía hoy, con las claves que tienen ahora los tipos de IVA.</summary>
    public async Task<(AltaRegistro Declarado, AltaRegistro Actual)?> DeclaracionAsync(Guid empresaId, Factura factura, RegistroFacturacion registro, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(factura);
        ArgumentNullException.ThrowIfNull(registro);
        return registro.Clase != ClaseRegistro.Alta || await _empresas.ObtenerAsync(empresaId, ct).ConfigureAwait(false) is not { } emisor ? null
            : (await DeclaradoAsync(registro, factura, emisor, ct).ConfigureAwait(false), await ContenidoAsync(factura, emisor, ct).ConfigureAwait(false));
    }

    private async Task<AltaRegistro> DeclaradoAsync(RegistroFacturacion registro, Factura factura, EmpresaDto emisor, CancellationToken ct) => registro.Xml is { } xml ? XmlRegistro.LeerAlta(xml)
        : await ContenidoAsync(factura, emisor, ct).ConfigureAwait(false) with
        {
            Factura = registro.Factura, TipoFactura = registro.TipoFactura!, CuotaTotal = registro.CuotaTotal ?? 0m, ImporteTotal = registro.ImporteTotal ?? 0m,
        };

    /// <summary>Lo que impediría expedir esta factura si la empresa remite sus registros a la AEAT. Null si se puede.</summary>
    public async Task<Error?> RevisarAsync(Guid empresaId, Factura factura, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(factura);
        return await _empresas.ObtenerAsync(empresaId, ct).ConfigureAwait(false) is { ModalidadFacturacion: ModalidadFacturacion.Verifactu } emisor
            && (await DestinoAsync(emisor, ct).ConfigureAwait(false)).SeRemite ? await NoLoAdmiteAsync(factura, await ContenidoAsync(factura, emisor, ct).ConfigureAwait(false), ct).ConfigureAwait(false) : null;
    }

    /// <summary>El registro de una factura en el formato de la AEAT. El de las anteriores a que se guardara se escribe con lo que se registró de ellas. Null si no lo tiene.</summary>
    public async Task<string?> XmlAsync(Guid empresaId, Factura factura, ClaseRegistro clase, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(factura);
        return await _registros.DeFacturaAsync(factura.Id, clase, ct).ConfigureAwait(false) is { } registro ? await XmlAsync(empresaId, factura, registro, ct).ConfigureAwait(false) : null;
    }

    /// <summary>Un registro en el formato de la AEAT.</summary>
    public async Task<string?> XmlAsync(Guid empresaId, Factura factura, RegistroFacturacion registro, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(factura);
        ArgumentNullException.ThrowIfNull(registro);
        if (registro.Xml is { } guardado)
        {
            return guardado;
        }

        if (await _empresas.ObtenerAsync(empresaId, ct).ConfigureAwait(false) is not { } emisor)
        {
            return null;
        }

        var cierre = Cierre(registro, await SistemaAsync(empresaId, ct).ConfigureAwait(false));
        return registro.Clase == ClaseRegistro.Anulacion ? XmlRegistro.Anulacion(new AnulacionRegistro(registro.Factura) { Referencia = registro.Referencia }, cierre)
            : XmlRegistro.Alta(await DeclaradoAsync(registro, factura, emisor, ct).ConfigureAwait(false) with { Referencia = registro.Referencia }, cierre);
    }

    private static readonly Error SinEmpresa = Error.NoEncontrado("empresa.no_encontrada", "La empresa no existe.");

    private static CierreRegistro Cierre(RegistroFacturacion r, SistemaInformatico sistema) => new(r.Anterior, r.HuellaAnterior, sistema, r.Generacion, r.Huella);

    private async Task<SistemaInformatico> SistemaAsync(Guid empresaId, CancellationToken ct) =>
        _opciones.Sistema(empresaId, await _empresas.HayVariasAsync(ct).ConfigureAwait(false));

    /// <summary>
    /// El programa y la hora del registro que va a generarse. Antes de encadenarlo se mira que el último conserve su huella y que no esté fechado después
    /// (Orden HAC/1177/2024, art. 7): se avisa, pero no se deja de facturar por ello.
    /// </summary>
    private async Task<(SistemaInformatico Sistema, DateTimeOffset Ahora)> CierreAsync(EmpresaDto emisor, DestinoRegistro destino, UltimoRegistro? anterior, CancellationToken ct)
    {
        var sistema = await SistemaAsync(emisor.Id, ct).ConfigureAwait(false);
        var ahora = _reloj.Ahora;
        if (destino.SeRemite && anterior is not null)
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

        return (sistema, ahora);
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
