using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Dominio;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Recepcion.Dominio;

/// <summary>Cómo ha llegado la factura de proveedor al sistema.</summary>
public enum OrigenRecepcion
{
    /// <summary>Llegó automáticamente al buzón de correo configurado.</summary>
    Correo = 1,

    /// <summary>La subió manualmente una persona.</summary>
    Manual = 2,
}

/// <summary>
/// Ciclo de vida de una factura recibida. Nunca se contabiliza algo que no se ha validado
/// por completo: el paso a <see cref="EstadoRecepcion.Contabilizada"/> exige pasar antes por
/// <see cref="EstadoRecepcion.Validada"/>.
/// </summary>
public enum EstadoRecepcion
{
    /// <summary>Está en la bandeja de entrada, pendiente de revisión.</summary>
    Recibida = 1,

    /// <summary>Una persona revisó y confirmó sus datos; lista para contabilizar.</summary>
    Validada = 2,

    /// <summary>Contabilizada: generó un gasto (y su IVA soportado).</summary>
    Contabilizada = 3,

    /// <summary>Descartada (duplicada, no es una factura, error…).</summary>
    Rechazada = 4,
}

/// <summary>
/// Factura de proveedor recibida (por correo o subida por un usuario) que espera en la bandeja de entrada hasta que se registra como
/// factura de compra, con sus datos ya leídos del documento, o se rechaza. Si esa factura se anula, vuelve a estar pendiente.
/// </summary>
public sealed class FacturaRecibida : RaizAgregadoEmpresa<Guid>
{
    /// <summary>Longitud máxima del nombre del archivo adjunto.</summary>
    public const int LongitudMaximaArchivo = 260;

    /// <summary>Lo que puede ocupar un documento: lo mismo que un adjunto de la factura de compra.</summary>
    public const int TamanoMaximo = 10 * 1024 * 1024;

    public const int LongitudMaximaTexto = 60_000;
    public const int LongitudMaximaNumero = 60;
    public const int LongitudMaximaProveedor = 200;
    public const int LongitudMaximaMotivo = 500;
    public const int LongitudMaximaAsunto = 500;
    public const int LongitudMaximaRemitente = 320;
    public const int LongitudMaximaPersona = 120;

    private readonly List<ArchivoRecibido> _archivos = [];

    private FacturaRecibida(Guid id)
        : base(id, Guid.Empty)
    {
        NombreArchivo = null!;
        TipoContenido = null!;
        Contenido = Array.Empty<byte>();
        Huella = null!;
    }

    private FacturaRecibida(Guid id, Guid empresaId, OrigenRecepcion origen, string? remitenteCorreo,
        string? asuntoCorreo, string nombreArchivo, string tipoContenido, byte[] contenido, DateTimeOffset ahora)
        : base(id, empresaId)
    {
        Origen = origen;
        RemitenteCorreo = remitenteCorreo;
        AsuntoCorreo = asuntoCorreo;
        NombreArchivo = nombreArchivo;
        TipoContenido = tipoContenido;
        Contenido = contenido;
        Tamano = contenido.Length;
        Huella = ArchivoRecibido.HuellaDe(contenido);
        FechaRecepcion = ahora;
        Estado = EstadoRecepcion.Recibida;
    }

    public OrigenRecepcion Origen { get; private set; }

    public DateTimeOffset FechaRecepcion { get; private set; }

    public string? RemitenteCorreo { get; private set; }

    public string? AsuntoCorreo { get; private set; }

    public string NombreArchivo { get; private set; }

    public string TipoContenido { get; private set; }

    /// <summary>El documento principal: la factura electrónica si la hay; si no, el PDF o la foto.</summary>
    public byte[] Contenido { get; private set; }

    public int Tamano { get; private set; }

    /// <summary>La del contenido, para reconocer un documento repetido.</summary>
    public string Huella { get; private set; }

    /// <summary>Los demás ficheros de la misma factura.</summary>
    public IReadOnlyList<ArchivoRecibido> Archivos => _archivos;

    /// <summary>Lo que se ha leído del documento. Null = no se ha intentado todavía.</summary>
    public FacturaLeida? Leida { get; private set; }

    /// <summary>De qué se han leído sus datos.</summary>
    public FormatoFactura? Formato { get; private set; }

    /// <summary>El texto del PDF, para buscar en él.</summary>
    public string? Texto { get; private set; }

    /// <summary>Quien la subió. Null si llegó por correo.</summary>
    public string? RecibidaPor { get; private set; }

    public EstadoRecepcion Estado { get; private set; }

    // --- Datos de la factura (nulos hasta que se validan) ---
    public Guid? ProveedorId { get; private set; }

    public string? ProveedorTexto { get; private set; }

    public string? NumeroFactura { get; private set; }

    public DateOnly? FechaFactura { get; private set; }

    public decimal? BaseImponible { get; private set; }

    /// <summary>El de la factura, en su moneda.</summary>
    public decimal? Total { get; private set; }

    public string? Divisa { get; private set; }

    public string? CodigoIva { get; private set; }

    public decimal? PorcentajeIrpf { get; private set; }

    /// <summary>Gasto generado al contabilizar (enlace, no dependencia).</summary>
    public Guid? GastoId { get; private set; }

    /// <summary>El número de registro de su factura de compra.</summary>
    public string? NumeroRegistro { get; private set; }

    public string? MotivoRechazo { get; private set; }

    /// <summary>Quien la registró o la rechazó, y cuándo.</summary>
    public string? ResueltaPor { get; private set; }

    public DateTimeOffset? ResueltaEn { get; private set; }

    public bool Pendiente => Estado is EstadoRecepcion.Recibida or EstadoRecepcion.Validada;

    /// <summary>Da de alta una factura en la bandeja de entrada.</summary>
    public static Resultado<FacturaRecibida> Recibir(Guid empresaId, OrigenRecepcion origen,
        string? remitenteCorreo, string? asuntoCorreo, string? nombreArchivo, string? tipoContenido,
        byte[]? contenido, IReloj reloj, string? recibidaPor = null, int orden = 0)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        if (string.IsNullOrWhiteSpace(nombreArchivo))
        {
            return Resultado.Fallo<FacturaRecibida>(Error.Validacion("recepcion.archivo_vacio", "El nombre del archivo es obligatorio."));
        }

        if (nombreArchivo.Length > LongitudMaximaArchivo)
        {
            return Resultado.Fallo<FacturaRecibida>(Error.Validacion("recepcion.archivo_largo", $"El nombre del archivo supera {LongitudMaximaArchivo} caracteres."));
        }

        if (contenido is null || contenido.Length == 0)
        {
            return Resultado.Fallo<FacturaRecibida>(Error.Validacion("recepcion.contenido_vacio", "El documento adjunto está vacío."));
        }

        if (contenido.Length > TamanoMaximo)
        {
            return Resultado.Fallo<FacturaRecibida>(Error.Validacion("recepcion.contenido_grande", $"El documento supera los {TamanoMaximo / 1024 / 1024} MB."));
        }

        var factura = new FacturaRecibida(Guid.NewGuid(), empresaId, origen, Recortado(remitenteCorreo, LongitudMaximaRemitente),
            Recortado(asuntoCorreo, LongitudMaximaAsunto), nombreArchivo.Trim(), string.IsNullOrWhiteSpace(tipoContenido) ? "application/octet-stream" : tipoContenido.Trim(),
            contenido, reloj.AhoraUtc) { RecibidaPor = Recortado(recibidaPor, LongitudMaximaPersona) };
        if (orden > 0)
        {
            factura.Huella = ArchivoRecibido.HuellaDe(contenido, orden);
        }

        factura.RegistrarEvento(new FacturaRecibidaRegistrada(factura.Id, empresaId, factura.FechaRecepcion));
        return Resultado.Ok(factura);
    }

    /// <summary>Añade otro fichero de la misma factura.</summary>
    public void Acompanar(string nombre, string tipo, byte[] contenido)
    {
        ArgumentNullException.ThrowIfNull(contenido);
        _archivos.Add(new ArchivoRecibido(FicheroRecibido.Nombre(nombre, LongitudMaximaArchivo), tipo, contenido));
    }

    /// <summary>Anota lo leído del documento, sin tocar los datos que alguien ya ha confirmado.</summary>
    public void Leer(FacturaLeida leida, string? texto)
    {
        ArgumentNullException.ThrowIfNull(leida);
        (Leida, Formato) = (leida, leida.Formato);
        // PostgreSQL no guarda el carácter nulo, que algunos PDF llevan en su texto.
        Texto = Recortado(texto?.Replace("\0", string.Empty, StringComparison.Ordinal), LongitudMaximaTexto);
        if (Estado is not EstadoRecepcion.Recibida)
        {
            return;
        }

        ProveedorTexto ??= Recortado(leida.Nombre, LongitudMaximaProveedor);
        NumeroFactura ??= Recortado(leida.Numero, LongitudMaximaNumero);
        FechaFactura ??= leida.Fecha;
        BaseImponible ??= leida.Base;
        PorcentajeIrpf ??= leida.PorcentajeRetencion;
        Total ??= leida.Total;
        Divisa ??= leida.Total is null ? null : leida.Divisa;
    }

    /// <summary>Anota de qué proveedor es, si se ha reconocido.</summary>
    public void Reconocer(Guid proveedorId, string nombre)
    {
        if (Estado is EstadoRecepcion.Recibida)
        {
            (ProveedorId, ProveedorTexto) = (proveedorId, Recortado(nombre, LongitudMaximaProveedor));
        }
    }

    /// <summary>
    /// Confirma o corrige los datos de la factura. Deja la factura <see cref="EstadoRecepcion.Validada"/>,
    /// lista para contabilizar. Se puede validar de nuevo (editar) mientras no esté contabilizada.
    /// </summary>
    public Resultado Validar(Guid? proveedorId, string? proveedorTexto, string? numeroFactura,
        DateOnly? fechaFactura, decimal baseImponible, string? codigoIva, decimal porcentajeIrpf)
    {
        var impuesto = Impuesto.PorCodigoImpuesto(string.IsNullOrWhiteSpace(codigoIva) ? Impuesto.IvaGeneral.Codigo : codigoIva);
        if (impuesto.EsFallo)
        {
            return Resultado.Fallo(impuesto.Error);
        }

        return ValidarConTipo(proveedorId, proveedorTexto, numeroFactura, fechaFactura, baseImponible, impuesto.Valor.Codigo, porcentajeIrpf);
    }

    /// <summary>
    /// Igual que <see cref="Validar"/> pero con el código de IVA <b>ya resuelto</b> (normalizado). Lo usa la
    /// capa de aplicación para aceptar los códigos del catálogo editable de la empresa; <see cref="Validar"/>
    /// lo reutiliza resolviendo contra el catálogo estatal fijo.
    /// </summary>
    public Resultado ValidarConTipo(Guid? proveedorId, string? proveedorTexto, string? numeroFactura,
        DateOnly? fechaFactura, decimal baseImponible, string codigoIva, decimal porcentajeIrpf)
    {
        if (Estado is EstadoRecepcion.Contabilizada)
        {
            return Resultado.Fallo(Error.Conflicto("recepcion.ya_contabilizada", "La factura ya está contabilizada."));
        }

        if (Estado is EstadoRecepcion.Rechazada)
        {
            return Resultado.Fallo(Error.Conflicto("recepcion.rechazada", "La factura está rechazada."));
        }

        if (proveedorId is null && string.IsNullOrWhiteSpace(proveedorTexto))
        {
            return Resultado.Fallo(Error.Validacion("recepcion.proveedor_vacio", "Indica el proveedor de la factura."));
        }

        if (fechaFactura is null)
        {
            return Resultado.Fallo(Error.Validacion("recepcion.fecha_vacia", "La fecha de la factura es obligatoria."));
        }

        if (baseImponible <= 0m)
        {
            return Resultado.Fallo(Error.Validacion("recepcion.base_invalida", "La base imponible debe ser mayor que cero."));
        }

        if (porcentajeIrpf is < 0m or > 60m)
        {
            return Resultado.Fallo(Error.Validacion("recepcion.irpf_invalido", "La retención de IRPF debe estar entre 0 % y 60 %."));
        }

        ProveedorId = proveedorId;
        ProveedorTexto = string.IsNullOrWhiteSpace(proveedorTexto) ? ProveedorTexto : proveedorTexto.Trim();
        NumeroFactura = string.IsNullOrWhiteSpace(numeroFactura) ? null : numeroFactura.Trim();
        FechaFactura = fechaFactura;
        BaseImponible = Redondeo.Dos(baseImponible);
        CodigoIva = codigoIva;
        PorcentajeIrpf = Redondeo.Dos(porcentajeIrpf);
        Estado = EstadoRecepcion.Validada;
        return Resultado.Ok();
    }

    /// <summary>Queda registrada en una factura de compra, con los datos de esta.</summary>
    /// <param name="quien">Quien la registra.</param>
    public Resultado Registrar(RegistroDeRecibida registro, string quien, DateTimeOffset ahora)
    {
        ArgumentNullException.ThrowIfNull(registro);
        if (NoPendiente() is { } no)
        {
            return Resultado.Fallo(no);
        }

        (GastoId, NumeroRegistro, ProveedorId) = (registro.GastoId, registro.NumeroRegistro, registro.ProveedorId);
        ProveedorTexto = Recortado(registro.Proveedor, LongitudMaximaProveedor) ?? ProveedorTexto;
        NumeroFactura = Recortado(registro.Numero, LongitudMaximaNumero) ?? NumeroFactura;
        (FechaFactura, BaseImponible, Total, Divisa, PorcentajeIrpf) = (registro.Fecha, registro.Base, registro.Total, registro.Divisa, registro.PorcentajeIrpf);
        Resolver(EstadoRecepcion.Contabilizada, quien, ahora);
        RegistrarEvento(new FacturaRecibidaContabilizada(Id, EmpresaId, registro.GastoId, ahora));
        return Resultado.Ok();
    }

    /// <summary>Completa la que se ha contabilizado con los datos de su factura de compra.</summary>
    public void Numerar(string? numeroRegistro, decimal total, string divisa, string quien, DateTimeOffset ahora)
    {
        if (Estado is EstadoRecepcion.Contabilizada)
        {
            (NumeroRegistro, Total, Divisa) = (numeroRegistro, total, divisa);
            Resolver(EstadoRecepcion.Contabilizada, quien, ahora);
        }
    }

    /// <summary>Su factura de compra se ha anulado o eliminado: vuelve a estar pendiente de registrar.</summary>
    public void Liberar()
    {
        if (Estado is EstadoRecepcion.Contabilizada)
        {
            (GastoId, NumeroRegistro, ResueltaPor, ResueltaEn, Estado) = (null, null, null, null, EstadoRecepcion.Recibida);
        }
    }

    /// <summary>La que se rechazó vuelve a estar pendiente.</summary>
    public Resultado Recuperar()
    {
        if (Estado is not EstadoRecepcion.Rechazada)
        {
            return Resultado.Fallo(Error.Conflicto("recepcion.no_rechazada", "La factura no está rechazada."));
        }

        (MotivoRechazo, ResueltaPor, ResueltaEn, Estado) = (null, null, null, EstadoRecepcion.Recibida);
        return Resultado.Ok();
    }

    /// <summary>Marca la factura como contabilizada, enlazando el gasto generado.</summary>
    public Resultado Contabilizar(Guid gastoId, DateTimeOffset ahora)
    {
        if (Estado is EstadoRecepcion.Contabilizada)
        {
            return Resultado.Fallo(Error.Conflicto("recepcion.ya_contabilizada", "La factura ya está contabilizada."));
        }

        if (Estado is not EstadoRecepcion.Validada)
        {
            return Resultado.Fallo(Error.Conflicto("recepcion.no_validada", "Valida la factura antes de contabilizarla."));
        }

        GastoId = gastoId;
        Estado = EstadoRecepcion.Contabilizada;
        RegistrarEvento(new FacturaRecibidaContabilizada(Id, EmpresaId, gastoId, ahora));
        return Resultado.Ok();
    }

    /// <summary>Descarta la factura (duplicada, ilegible, no es una factura…).</summary>
    public Resultado Rechazar(string? motivo, string quien, DateTimeOffset ahora)
    {
        if (NoPendiente() is { } no)
        {
            return Resultado.Fallo(no);
        }

        if (Recortado(motivo, LongitudMaximaMotivo) is not { } escrito)
        {
            return Resultado.Fallo(Error.Validacion("recepcion.motivo_vacio", "Indica el motivo del rechazo."));
        }

        MotivoRechazo = escrito;
        Resolver(EstadoRecepcion.Rechazada, quien, ahora);
        return Resultado.Ok();
    }

    /// <summary>Por qué ya no se puede registrar ni rechazar. Null = está pendiente.</summary>
    public Error? NoPendiente() => Estado switch
    {
        EstadoRecepcion.Contabilizada => Error.Conflicto("recepcion.ya_contabilizada", NumeroRegistro is null ? "La factura ya está registrada." : $"La factura ya está registrada con el número {NumeroRegistro}."),
        EstadoRecepcion.Rechazada => Error.Conflicto("recepcion.rechazada", "La factura está rechazada."),
        _ => null,
    };

    private void Resolver(EstadoRecepcion estado, string quien, DateTimeOffset ahora) => (Estado, ResueltaPor, ResueltaEn) = (estado, Recortado(quien, LongitudMaximaPersona), ahora);

    private static string? Recortado(string? texto, int maximo) => texto?.Trim() is { Length: > 0 } t ? t.Length > maximo ? t[..maximo].TrimEnd() : t : null;
}

/// <summary>Los datos de la factura de compra en la que se ha registrado una recibida.</summary>
/// <param name="Fecha">La de expedición.</param>
/// <param name="Base">En euros.</param>
/// <param name="Total">En su moneda.</param>
public sealed record RegistroDeRecibida(Guid GastoId, string? NumeroRegistro, Guid? ProveedorId, string? Proveedor, string? Numero, DateOnly? Fecha, decimal? Base, decimal? Total, string Divisa, decimal? PorcentajeIrpf);

/// <summary>Se registró una factura en la bandeja de entrada.</summary>
public sealed record FacturaRecibidaRegistrada(Guid FacturaRecibidaId, Guid EmpresaId, DateTimeOffset OcurridoEn) : IEventoDominio;

/// <summary>Una factura recibida se contabilizó (generó un gasto).</summary>
public sealed record FacturaRecibidaContabilizada(Guid FacturaRecibidaId, Guid EmpresaId, Guid GastoId, DateTimeOffset OcurridoEn) : IEventoDominio;
