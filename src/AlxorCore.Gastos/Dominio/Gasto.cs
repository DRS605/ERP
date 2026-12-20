using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Dominio;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Gastos.Dominio;

/// <summary>Estado de un gasto.</summary>
public enum EstadoGasto
{
    Registrado = 1,
    Anulado = 2,

    /// <summary>Supera el umbral de aprobación: retenido hasta que un aprobador lo valide.</summary>
    PendienteAprobacion = 3,
}

/// <summary>Se ha registrado un gasto.</summary>
public sealed record GastoRegistrado(Guid GastoId, Guid EmpresaId, decimal Total, DateTimeOffset OcurridoEn) : IEventoDominio;

/// <summary>
/// Gasto (factura recibida simplificada) de una empresa. El proveedor se guarda como texto libre
/// (en el MVP no hay entidad Proveedor). Calcula el IVA soportado y la retención de IRPF.
/// </summary>
public sealed class Gasto : RaizAgregadoEmpresa<Guid>
{
    public const int LongitudMaximaConcepto = 200;
    public const decimal IrpfMaximo = 60m;

    /// <summary>Longitud máxima del nº de la factura del proveedor (la del SII, NumSerieFacturaEmisor).</summary>
    public const int LongitudMaximaNumeroFactura = 60;

    /// <summary>Longitud máxima del NIF del proveedor (NIF español o NIF-IVA extranjero).</summary>
    public const int LongitudMaximaNif = 20;

    private readonly List<VencimientoGasto> _vencimientos = [];

    private Gasto(Guid id)
        : base(id, Guid.Empty)
    {
        Concepto = null!;
        CodigoIva = null!;
    }

    private Gasto(Guid id, Guid empresaId, Guid? proveedorId, string? proveedorTexto, string concepto, DateOnly fecha, decimal baseImponible, string codigoIva, decimal porcentajeIva, decimal porcentajeIrpf, DateTimeOffset ahora)
        : base(id, empresaId)
    {
        ProveedorId = proveedorId;
        ProveedorTexto = proveedorTexto;
        Concepto = concepto;
        Fecha = fecha;
        FechaVencimiento = fecha;
        BaseImponible = baseImponible;
        CodigoIva = codigoIva;
        PorcentajeIva = porcentajeIva;
        CuotaIva = Redondeo.Dos(baseImponible * porcentajeIva / 100m);
        PorcentajeIrpf = porcentajeIrpf;
        RetencionIrpf = Redondeo.Dos(baseImponible * porcentajeIrpf / 100m);
        Total = Redondeo.Dos(BaseImponible + CuotaIva - RetencionIrpf);
        Estado = EstadoGasto.Registrado;
        CreadoEn = ahora;
        ActualizadoEn = ahora;
    }

    /// <summary>Proveedor asociado (opcional; permite gastos rápidos sin proveedor fijo).</summary>
    public Guid? ProveedorId { get; private set; }

    /// <summary>Nombre del proveedor (copia del proveedor asociado, o texto libre).</summary>
    public string? ProveedorTexto { get; private set; }

    /// <summary>
    /// Actividad de negocio del proveedor en el momento de registrar (snapshot). Permite segmentar
    /// las compras/gastos por línea/división de negocio en los informes. Null = sin actividad.
    /// </summary>
    public Guid? ActividadNegocioId { get; private set; }

    /// <summary>Centro de coste al que se imputa el gasto (dimensión analítica). Null = sin centro.</summary>
    public Guid? CentroCosteId { get; private set; }

    public string Concepto { get; private set; }

    public DateOnly Fecha { get; private set; }

    /// <summary>
    /// Forma de pago con la que se paga (la indicada, la de las condiciones del proveedor en la empresa o su
    /// habitual). Null = sin forma de pago: vence según las condiciones del proveedor o al contado.
    /// </summary>
    public Guid? FormaPagoId { get; private set; }

    /// <summary>Fecha del último vencimiento (la del gasto si se paga al contado).</summary>
    public DateOnly FechaVencimiento { get; private set; }

    /// <summary>Vencimientos (plazos de pago) del gasto, por orden. Su suma es el total.</summary>
    public IReadOnlyList<VencimientoGasto> Vencimientos => _vencimientos.AsReadOnly();

    public decimal BaseImponible { get; private set; }

    public string CodigoIva { get; private set; }

    public decimal PorcentajeIva { get; private set; }

    public decimal CuotaIva { get; private set; }

    public decimal PorcentajeIrpf { get; private set; }

    public decimal RetencionIrpf { get; private set; }

    /// <summary>
    /// Número de la factura tal como la expidió el proveedor (su serie y número). Es el que identifica la
    /// factura en el libro registro de recibidas y en el SII. Null si el gasto no tiene factura (tique).
    /// </summary>
    public string? NumeroFacturaProveedor { get; private set; }

    /// <summary>
    /// NIF del proveedor en el momento del gasto (copia de la ficha, o el tecleado si el proveedor es texto
    /// libre). Puede ser un NIF-IVA extranjero (prefijo de país). Lo usan el libro de recibidas, el SII y
    /// los modelos de retenciones.
    /// </summary>
    public string? ProveedorNif { get; private set; }

    /// <summary>
    /// Clave de retención (<see cref="ClaveRetencion"/>) con la que se declara la retención de este gasto:
    /// decide si va al 111/190 o al 115 y con qué clave y subclave. Null si el gasto no tiene retención.
    /// </summary>
    public string? ClaveRetencion { get; private set; }

    public decimal Total { get; private set; }

    public EstadoGasto Estado { get; private set; }

    public DateTimeOffset CreadoEn { get; private set; }

    public DateTimeOffset ActualizadoEn { get; private set; }

    public static Resultado<Gasto> Registrar(
        Guid empresaId, Guid? proveedorId, string? proveedorTexto, string? concepto, DateOnly fecha, decimal baseImponible, string? codigoIva, decimal porcentajeIrpf, IReloj reloj)
    {
        var impuesto = Impuesto.PorCodigoImpuesto(string.IsNullOrWhiteSpace(codigoIva) ? Impuesto.IvaGeneral.Codigo : codigoIva);
        if (impuesto.EsFallo)
        {
            return Resultado.Fallo<Gasto>(impuesto.Error);
        }

        return RegistrarConTipo(
            empresaId, proveedorId, proveedorTexto, concepto, fecha, baseImponible,
            impuesto.Valor.Codigo, impuesto.Valor.Porcentaje, porcentajeIrpf, reloj);
    }

    /// <summary>
    /// Registra un gasto con el tipo de IVA <b>ya resuelto</b> (código normalizado + porcentaje). Lo usa la
    /// capa de aplicación para aplicar el catálogo de IVA editable de la empresa; <see cref="Registrar"/> lo
    /// reutiliza resolviendo contra el catálogo estatal fijo.
    /// </summary>
    public static Resultado<Gasto> RegistrarConTipo(
        Guid empresaId, Guid? proveedorId, string? proveedorTexto, string? concepto, DateOnly fecha, decimal baseImponible, string codigoIva, decimal porcentajeIva, decimal porcentajeIrpf, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);

        if (string.IsNullOrWhiteSpace(concepto))
        {
            return Resultado.Fallo<Gasto>(Error.Validacion("gasto.concepto_vacio", "El concepto es obligatorio."));
        }

        if (concepto.Trim().Length > LongitudMaximaConcepto)
        {
            return Resultado.Fallo<Gasto>(Error.Validacion("gasto.concepto_largo", "El concepto es demasiado largo."));
        }

        if (baseImponible < 0)
        {
            return Resultado.Fallo<Gasto>(Error.Validacion("gasto.base_negativa", "La base no puede ser negativa."));
        }

        if (porcentajeIrpf is < 0 or > IrpfMaximo)
        {
            return Resultado.Fallo<Gasto>(Error.Validacion("gasto.irpf_invalido", "El porcentaje de IRPF no es válido."));
        }

        var gasto = new Gasto(
            Guid.NewGuid(), empresaId, proveedorId, Normalizar(proveedorTexto), concepto.Trim(), fecha, Redondeo.Dos(baseImponible),
            codigoIva, porcentajeIva, porcentajeIrpf, reloj.AhoraUtc);
        gasto.RegistrarEvento(new GastoRegistrado(gasto.Id, empresaId, gasto.Total, reloj.AhoraUtc));
        return Resultado.Ok(gasto);
    }

    /// <summary>
    /// Fija los datos de la factura del proveedor: su número y el NIF del proveedor. El NIF se guarda en
    /// mayúsculas y sin espacios, guiones ni puntos. Vacío = sin dato.
    /// </summary>
    public Resultado EstablecerFacturaProveedor(string? numeroFactura, string? nif)
    {
        var numero = Normalizar(numeroFactura);
        if (numero is not null && numero.Length > LongitudMaximaNumeroFactura)
        {
            return Resultado.Fallo(Error.Validacion("gasto.numero_factura_largo",
                $"El nº de la factura del proveedor admite hasta {LongitudMaximaNumeroFactura} caracteres."));
        }

        var nifLimpio = NormalizarNif(nif);
        if (nifLimpio is not null && nifLimpio.Length > LongitudMaximaNif)
        {
            return Resultado.Fallo(Error.Validacion("gasto.nif_largo", $"El NIF del proveedor admite hasta {LongitudMaximaNif} caracteres."));
        }

        NumeroFacturaProveedor = numero;
        ProveedorNif = nifLimpio;
        return Resultado.Ok();
    }

    /// <summary>
    /// Fija la clave de retención. Sin retención no hay clave; con retención y sin clave indicada se
    /// aplica la de por defecto (G01). Rechaza una clave que no existe.
    /// </summary>
    public Resultado EstablecerClaveRetencion(string? clave)
    {
        var normalizada = Nucleo.Comun.ClaveRetencion.Normalizar(clave);
        if (normalizada.EsFallo)
        {
            return Resultado.Fallo(normalizada.Error);
        }

        ClaveRetencion = PorcentajeIrpf > 0m ? normalizada.Valor ?? Nucleo.Comun.ClaveRetencion.PorDefecto.Codigo : null;
        return Resultado.Ok();
    }

    /// <summary>NIF en mayúsculas, sin espacios, guiones ni puntos (null si queda vacío).</summary>
    public static string? NormalizarNif(string? nif)
    {
        if (string.IsNullOrWhiteSpace(nif))
        {
            return null;
        }

        var limpio = new string(nif.Where(c => !char.IsWhiteSpace(c) && c is not '-' and not '.').ToArray()).ToUpperInvariant();
        return limpio.Length == 0 ? null : limpio;
    }

    /// <summary>
    /// Genera los vencimientos del gasto desde su fecha (reemplaza los que hubiera): un plazo por cada uno de
    /// la forma de pago, a partes iguales (el último absorbe el redondeo), llevados a los días de pago del mes
    /// del proveedor. Al contado, un único vencimiento en la fecha del gasto. Deja <see cref="FechaVencimiento"/>
    /// en la del último plazo.
    /// </summary>
    public void GenerarVencimientos(Guid? formaPagoId, bool generaVencimiento, int diasPrimerPlazo, int numeroPlazos, int diasEntrePlazos, IReadOnlyCollection<int>? diasPago,
        bool finDeMes = false, IReadOnlyList<TramoVencimiento>? tramos = null)
    {
        FormaPagoId = formaPagoId is { } f && f != Guid.Empty ? f : null;
        _vencimientos.Clear();
        var numero = 1;
        foreach (var v in CalendarioVencimientos.CalcularConDiasPago(Total, Fecha, generaVencimiento, diasPrimerPlazo, numeroPlazos, diasEntrePlazos, diasPago, finDeMes, tramos))
        {
            _vencimientos.Add(new VencimientoGasto(EmpresaId, numero++, v.Fecha, v.Importe));
        }

        FechaVencimiento = _vencimientos[^1].Fecha;
    }

    /// <summary>Clasifica el gasto en una actividad de negocio (snapshot del proveedor). Null/vacío = sin actividad.</summary>
    public void EstablecerActividad(Guid? actividadNegocioId) =>
        ActividadNegocioId = actividadNegocioId is { } a && a != Guid.Empty ? a : null;

    /// <summary>Imputa el gasto a un centro de coste (dimensión analítica). Null/vacío = sin centro.</summary>
    public void EstablecerCentroCoste(Guid? centroCosteId) =>
        CentroCosteId = centroCosteId is { } c && c != Guid.Empty ? c : null;

    /// <summary>
    /// Modifica los datos <b>no contables</b> del gasto (concepto, fecha, proveedor). Los importes
    /// (base, IVA, IRPF) no se tocan: cambiarlos equivale a anular y volver a registrar, para no
    /// desencajar la contabilización. Solo sobre un gasto registrado.
    /// </summary>
    public Resultado Modificar(string? concepto, DateOnly fecha, Guid? proveedorId, string? proveedorTexto, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        if (Estado != EstadoGasto.Registrado)
        {
            return Resultado.Fallo(Error.Conflicto("gasto.no_modificable", "Solo se modifica un gasto registrado. Para cambiar importes, anúlalo y vuelve a registrarlo."));
        }

        if (string.IsNullOrWhiteSpace(concepto))
        {
            return Resultado.Fallo(Error.Validacion("gasto.concepto_vacio", "El concepto es obligatorio."));
        }

        if (concepto.Trim().Length > LongitudMaximaConcepto)
        {
            return Resultado.Fallo(Error.Validacion("gasto.concepto_largo", "El concepto es demasiado largo."));
        }

        Concepto = concepto.Trim();
        Fecha = fecha;
        ProveedorId = proveedorId;
        ProveedorTexto = Normalizar(proveedorTexto);
        ActualizadoEn = reloj.AhoraUtc;
        return Resultado.Ok();
    }

    public void Anular(IReloj reloj)
    {
        Estado = EstadoGasto.Anulado;
        ActualizadoEn = reloj.AhoraUtc;
    }

    /// <summary>
    /// Marca el gasto como <b>pendiente de aprobación</b> (supera el umbral). Mientras esté pendiente
    /// no es efectivo: se retira el evento de alta para que no se contabilice ni dispare webhooks
    /// hasta que lo apruebe un aprobador.
    /// </summary>
    public void MarcarPendienteAprobacion(IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        if (Estado != EstadoGasto.Registrado)
        {
            return;
        }

        Estado = EstadoGasto.PendienteAprobacion;
        ActualizadoEn = reloj.AhoraUtc;
        LimpiarEventos();
    }

    /// <summary>Aprueba un gasto pendiente: pasa a registrado y vuelve a emitir el evento de alta.</summary>
    public Resultado Aprobar(IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        if (Estado != EstadoGasto.PendienteAprobacion)
        {
            return Resultado.Fallo(Error.Conflicto("gasto.no_pendiente", "El gasto no está pendiente de aprobación."));
        }

        Estado = EstadoGasto.Registrado;
        ActualizadoEn = reloj.AhoraUtc;
        RegistrarEvento(new GastoRegistrado(Id, EmpresaId, Total, reloj.AhoraUtc));
        return Resultado.Ok();
    }

    /// <summary>Rechaza un gasto pendiente: queda anulado y no llega a contabilizarse.</summary>
    public Resultado RechazarAprobacion(IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        if (Estado != EstadoGasto.PendienteAprobacion)
        {
            return Resultado.Fallo(Error.Conflicto("gasto.no_pendiente", "El gasto no está pendiente de aprobación."));
        }

        Estado = EstadoGasto.Anulado;
        ActualizadoEn = reloj.AhoraUtc;
        return Resultado.Ok();
    }

    private static string? Normalizar(string? valor) => string.IsNullOrWhiteSpace(valor) ? null : valor.Trim();
}
