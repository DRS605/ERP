using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Dominio;

namespace AlxorCore.Facturacion.Dominio;

/// <summary>
/// Línea de una factura. Todos sus importes se calculan y se "congelan" al emitir. Pertenece al
/// agregado <see cref="Factura"/> y no se modifica de forma independiente.
/// </summary>
public sealed class LineaFactura : EntidadBase<Guid>
{
    private LineaFactura(Guid id)
        : base(id)
    {
        Descripcion = null!;
        CodigoIva = null!;
    }

    /// <param name="moneda">La de la factura. El precio y los cargos de la línea están en ella; la factura se declara y se contabiliza en euros.</param>
    internal LineaFactura(Guid empresaId, int orden, NuevaLinea datos, MonedaDocumento moneda)
        : base(datos.Id ?? Guid.NewGuid())
    {
        EmpresaId = empresaId;
        Orden = orden;
        ProductoId = datos.ProductoId;
        Descripcion = datos.Descripcion.Trim();
        Cantidad = datos.Cantidad;
        UnidadPrecio = string.IsNullOrWhiteSpace(datos.UnidadPrecio) ? null : datos.UnidadPrecio.Trim();
        PrecioEnUnidadPrecio = datos is { EnEuros: true, PrecioEnUnidadPrecio: { } enEuros } ? moneda.PrecioDeEuros(enEuros) : datos.PrecioEnUnidadPrecio;
        FactorPrecio = datos.FactorPrecio;
        // Precio por unidad pactada (p. ej. 1,20 €/kg con 400 kg por palé): el precio unitario de la
        // línea (por unidad de cantidad) se deriva del precio en la unidad pactada × su factor.
        var precio = datos.PrecioEnUnidadPrecio is { } precioPactado
            ? Redondeo.PrecioLinea(precioPactado * datos.FactorPrecio)
            : Redondeo.PrecioLinea(datos.PrecioUnitario);
        PrecioUnitario = datos.EnEuros ? precio : moneda.PrecioAEuros(precio);
        // El margen cuenta también lo que cuesta venderla y no se le cobra aparte al cliente (el transporte propio, una comisión…).
        CosteUnitario = datos.CosteUnitario + moneda.PrecioAEuros(CalculoCargos.EnElCoste(datos.Instantanea?.Cargos));
        PorcentajeDescuento = datos.PorcentajeDescuento;
        CodigoIva = datos.CodigoIva;
        PorcentajeIva = datos.PorcentajeIva;
        PorcentajeRecargo = datos.PorcentajeRecargo;
        // Solo una venta de mercancía puede venir ya entregada, y nunca más de lo que se factura.
        CantidadEntregada = EsVentaDeMercancia ? Math.Clamp(datos.CantidadEntregada, 0m, datos.Cantidad) : 0m;
        var i = datos.Instantanea;
        (Kit, ReferenciaCliente, Medidas, Cargos) = (i?.Kit, i?.ReferenciaCliente, i?.Medidas is { } m ? m with { } : null, i?.Cargos ?? []);
        Plastico = datos.Plastico ?? [];
        EsImpuestoPlastico = datos.ImpuestoPlastico;
        AlbaranId = datos.Origen?.Albaran?.Id;
        AlbaranNumero = datos.Origen?.Albaran?.Numero;
        AlbaranFecha = datos.Origen?.Albaran?.Fecha;
        LineaAlbaranId = datos.Origen?.Albaran?.LineaId;
        PedidoId = datos.Origen?.Pedido?.Id;
        PedidoNumero = datos.Origen?.Pedido?.Numero;
        PresupuestoId = datos.Origen?.Presupuesto?.Id;
        PresupuestoNumero = datos.Origen?.Presupuesto?.Numero;
        LineaPresupuestoId = datos.Origen?.Presupuesto?.LineaId;
        EntregadoAId = datos.Origen?.Entregado?.Id;
        EntregadoANombre = datos.Origen?.Entregado?.Nombre;
        SuReferencia = string.IsNullOrWhiteSpace(datos.Origen?.SuReferencia) ? null : datos.Origen.SuReferencia.Trim();
        RectificaFacturaId = datos.Rectifica?.FacturaId;
        RectificaLineaId = datos.Rectifica?.LineaId;
        (CuentaContable, AcreedorId, AcreedorNombre, SinComision) = (datos.Cargo?.Cuenta, datos.Cargo?.Acreedor?.Id, datos.Cargo?.Acreedor?.Nombre, datos.Cargo?.SinComision ?? false);
        (CalculoCargo, CargoDeLineaId, EsServicio) = (datos.Calculo, datos.CargoDeLineaId, datos.Servicio);

        if (datos.PreciosConIvaIncluido)
        {
            // Tickets de TPV: el precio de venta es CON IVA (precio de estantería). El precio unitario con
            // IVA se redondea a 2 decimales ANTES de multiplicar por la cantidad (es el precio que ve el
            // cliente en la etiqueta), de modo que 2 uds. de 1,35 € son exactamente 2,70 € y no 2,71 €.
            // Después se desglosa la base/IVA hacia atrás para que el total cuadre al céntimo.
            var brutoUnitario = Redondeo.Dos(PrecioUnitario * (1 + (PorcentajeIva / 100m)));
            var brutoLinea = Redondeo.Dos(Cantidad * brutoUnitario * (1 - (PorcentajeDescuento / 100m)));
            Base = Redondeo.Dos(brutoLinea / (1 + (PorcentajeIva / 100m)));
            CuotaIva = brutoLinea - Base;
            CuotaRecargo = Redondeo.Dos(Base * PorcentajeRecargo / 100m);
        }
        else
        {
            // En otra moneda manda el importe que se le factura al cliente: en euros es lo que vale ese, no otra cuenta con el precio cambiado.
            var suBase = Redondeo.Dos(Cantidad * precio * (1 - (PorcentajeDescuento / 100m)));
            Base = datos.EnEuros ? suBase : moneda.AEuros(suBase);
            CuotaIva = Redondeo.Dos(Base * PorcentajeIva / 100m);
            CuotaRecargo = Redondeo.Dos(Base * PorcentajeRecargo / 100m);
            if (!moneda.EsEuro)
            {
                PrecioDivisa = datos.EnEuros ? moneda.PrecioDeEuros(precio) : precio;
                BaseDivisa = datos.EnEuros ? moneda.DeEuros(suBase) : suBase;
                CuotaIvaDivisa = Redondeo.Dos(BaseDivisa.Value * PorcentajeIva / 100m);
                CuotaRecargoDivisa = Redondeo.Dos(BaseDivisa.Value * PorcentajeRecargo / 100m);
            }
        }
    }

    /// <summary>La misma línea de un ticket en la factura por la que se cambia, con los mismos importes. La mercancía ya salió con el ticket.</summary>
    private LineaFactura(LineaFactura l, int orden, Guid ticketId)
        : base(Guid.NewGuid())
    {
        (EmpresaId, Orden, CanjeaTicketId) = (l.EmpresaId, orden, ticketId);
        (ProductoId, Descripcion, Cantidad, PrecioUnitario, PrecioDivisa) = (l.ProductoId, l.Descripcion, l.Cantidad, l.PrecioUnitario, l.PrecioDivisa);
        (UnidadPrecio, PrecioEnUnidadPrecio, FactorPrecio, CosteUnitario, PorcentajeDescuento) = (l.UnidadPrecio, l.PrecioEnUnidadPrecio, l.FactorPrecio, l.CosteUnitario, l.PorcentajeDescuento);
        (CodigoIva, PorcentajeIva, PorcentajeRecargo) = (l.CodigoIva, l.PorcentajeIva, l.PorcentajeRecargo);
        (Base, CuotaIva, CuotaRecargo, BaseDivisa, CuotaIvaDivisa, CuotaRecargoDivisa) = (l.Base, l.CuotaIva, l.CuotaRecargo, l.BaseDivisa, l.CuotaIvaDivisa, l.CuotaRecargoDivisa);
        (Kit, ReferenciaCliente, Medidas, Cargos) = (l.Kit, l.ReferenciaCliente, l.Medidas is { } m ? m with { } : null, l.Cargos.Select(c => c with { }).ToList());
        (Plastico, EsImpuestoPlastico, SuReferencia) = (l.Plastico, l.EsImpuestoPlastico, l.SuReferencia);
        (CuentaContable, AcreedorId, AcreedorNombre, SinComision, CalculoCargo) = (l.CuentaContable, l.AcreedorId, l.AcreedorNombre, l.SinComision, l.CalculoCargo);
        EsServicio = l.EsServicio;
        CantidadEntregada = EsVentaDeMercancia ? Cantidad : 0m;
    }

    internal LineaFactura EnCanje(int orden, Guid ticketId) => new(this, orden, ticketId);

    /// <summary>En la factura que se hace a cambio de tickets, el ticket (o la rectificativa) del que es la línea.</summary>
    public Guid? CanjeaTicketId { get; private set; }

    /// <summary>Empresa (para el aislamiento multiempresa de la tabla de líneas).</summary>
    public Guid EmpresaId { get; private set; }

    /// <summary>Puesto de la línea en el documento (1, 2, 3…): el orden en que se escribió.</summary>
    public int Orden { get; private set; }

    public Guid? ProductoId { get; private set; }

    /// <summary>Es la prestación de un servicio y no la entrega de un bien: no se declara igual si es para otro país.</summary>
    public bool EsServicio { get; private set; }

    public string Descripcion { get; private set; }

    public decimal Cantidad { get; private set; }

    /// <summary>El precio de una unidad en euros.</summary>
    public decimal PrecioUnitario { get; private set; }

    /// <summary>El que se le factura al cliente si la factura no es en euros. Null si lo es.</summary>
    public decimal? PrecioDivisa { get; private set; }

    /// <summary>El precio de una unidad en la moneda de la factura.</summary>
    public decimal PrecioDocumento => PrecioDivisa ?? PrecioUnitario;

    /// <summary>Unidad en la que se pactó el precio (p. ej. «kg», «caja», «palé»). Null si coincide con la de cantidad.</summary>
    public string? UnidadPrecio { get; private set; }

    /// <summary>Precio en la unidad pactada (p. ej. 1,20 €/kg), en la moneda de la factura. Null si el precio se dio por unidad de cantidad.</summary>
    public decimal? PrecioEnUnidadPrecio { get; private set; }

    /// <summary>Factor de conversión: unidades de precio por cada unidad de cantidad (p. ej. 400 kg por palé).</summary>
    public decimal FactorPrecio { get; private set; }

    /// <summary>Lo que cuesta una unidad, congelado al emitir (para el margen): el artículo y los cargos que son solo coste. 0 si no se conoce.</summary>
    public decimal CosteUnitario { get; private set; }

    public decimal PorcentajeDescuento { get; private set; }

    public string CodigoIva { get; private set; }

    public decimal PorcentajeIva { get; private set; }

    /// <summary>Porcentaje de recargo de equivalencia (0 si no aplica).</summary>
    public decimal PorcentajeRecargo { get; private set; }

    /// <summary>
    /// Parte de la cantidad que ya salió del almacén con un albarán antes de facturar (factura de un
    /// pedido servido). No vuelve a salir al emitir la factura ni vuelve al almacén si se anula.
    /// </summary>
    public decimal CantidadEntregada { get; private set; }

    /// <summary>El albarán con el que se entregó, su número y su día. Null si la línea no viene de un albarán.</summary>
    public Guid? AlbaranId { get; private set; }

    public string? AlbaranNumero { get; private set; }

    public DateOnly? AlbaranFecha { get; private set; }

    /// <summary>Cuál de las líneas del albarán es. Null si no viene de uno o si es anterior a que se guardara.</summary>
    public Guid? LineaAlbaranId { get; private set; }

    /// <summary>El pedido con el que se pidió y su número. Null si no salió de ninguno.</summary>
    public Guid? PedidoId { get; private set; }

    public string? PedidoNumero { get; private set; }

    /// <summary>El presupuesto en el que se ofreció, su número y cuál de sus líneas. Null si pasó por un pedido o un albarán, o no se ofreció en ninguno.</summary>
    public Guid? PresupuestoId { get; private set; }

    public string? PresupuestoNumero { get; private set; }

    public Guid? LineaPresupuestoId { get; private set; }

    /// <summary>Con lo que lo identifica el cliente: el número de su pedido o la referencia del albarán.</summary>
    public string? SuReferencia { get; private set; }

    /// <summary>El cliente que lo recibió, si se factura a otro. Null = el de la factura.</summary>
    public Guid? EntregadoAId { get; private set; }

    public string? EntregadoANombre { get; private set; }

    /// <summary>Si va en una rectificativa, la factura que corrige. Null si es de todas las que corrige la rectificativa, o en las anteriores a que se guardara.</summary>
    public Guid? RectificaFacturaId { get; private set; }

    /// <summary>Si va en una rectificativa, la línea que corrige. Null si no estaba en la factura que corrige.</summary>
    public Guid? RectificaLineaId { get; private set; }

    /// <summary>
    /// Cantidad que esta línea mueve en el almacén: la vendida que no se había entregado ya. Las líneas sin
    /// artículo y los abonos (precio negativo) no mueven stock.
    /// </summary>
    public decimal CantidadQueMueveStock => EsVentaDeMercancia ? Cantidad - CantidadEntregada : 0m;

    /// <summary>Lo que llevaba el kit al emitir, si el artículo es un kit.</summary>
    public KitDeLinea? Kit { get; private set; }

    /// <summary>El código que le da el cliente al artículo.</summary>
    public string? ReferenciaCliente { get; private set; }

    /// <summary>Lo que pesa y abulta cada unidad. Null si no es mercancía o el documento es anterior a que se guardara.</summary>
    public MedidasDeLinea? Medidas { get; private set; }

    /// <summary>Los cargos y abonos que van dentro de su precio o cuentan como coste suyo, en la moneda de la factura.</summary>
    public IReadOnlyList<CargoDeLinea> Cargos { get; private set; } = [];

    /// <summary>El precio de una unidad sin los cargos de este documento, en la moneda de la factura.</summary>
    public decimal PrecioSinCargos => PrecioDocumento - CalculoCargos.EnElPrecio(Cargos, propios: true);

    public InstantaneaDeLinea Instantanea() => InstantaneaDeLinea.Pasar(Kit, ReferenciaCliente, Medidas, Cargos);

    /// <summary>El plástico que lleva cada unidad, para el impuesto sobre los envases. Vacío si no lleva.</summary>
    public IReadOnlyList<PlasticoDeLinea> Plastico { get; private set; } = [];

    /// <summary>Es la línea del impuesto de los envases de plástico que repercute la factura: los kilos y su tipo.</summary>
    public bool EsImpuestoPlastico { get; private set; }

    /// <summary>Lo que esta línea saca del almacén: el artículo o, si es un kit, sus componentes.</summary>
    public IEnumerable<(Guid ProductoId, decimal Cantidad)> MercanciaQueMueve => MercanciaDeLinea.De(ProductoId, Kit, CantidadQueMueveStock);

    /// <summary>La línea vende mercancía de un artículo (no es texto libre ni un abono con precio negativo).</summary>
    public bool EsVentaDeMercancia => ProductoId is not null && Cantidad > 0m && PrecioUnitario >= 0m;

    /// <summary>Lo que una rectificativa por diferencias quita, o añade, de la mercancía que se vendió: el artículo o, si es un kit, sus componentes.</summary>
    internal IEnumerable<(Guid ProductoId, decimal Cantidad)> MercanciaQueCambia => PrecioUnitario < 0m ? []
        : MercanciaDeLinea.De(ProductoId, Kit, Math.Abs(Cantidad)).Select(m => (m.ProductoId, Math.Sign(Cantidad) * m.Cantidad));

    /// <summary>La misma línea con otra cantidad, para corregirla en una rectificativa.</summary>
    /// <param name="moneda">La de la factura.</param>
    /// <param name="conIvaIncluido">Se vendió a precio de etiqueta: se redondea con el IVA dentro.</param>
    internal NuevaLinea Copia(decimal cantidad, MonedaDocumento moneda, bool conIvaIncluido, LineaRectificada rectifica) => new(
        Descripcion, cantidad, PrecioDocumento, CodigoIva, PorcentajeIva, PorcentajeDescuento, ProductoId,
        // Lo que cuestan sus cargos se vuelve a sumar al crearla.
        CosteUnitario - moneda.PrecioAEuros(CalculoCargos.EnElCoste(Cargos)), PorcentajeRecargo, conIvaIncluido, UnidadPrecio, PrecioEnUnidadPrecio, FactorPrecio,
        PermiteImporteNegativo: PrecioDocumento < 0m, Instantanea: Instantanea(), Plastico: Plastico,
        Origen: EntregadoAId is { } id ? new OrigenDeLinea(null, null, null, Entregado: new ReceptorDeLinea(id, EntregadoANombre ?? string.Empty)) : null, Rectifica: rectifica)
    {
        Cargo = CuentaContable is null && AcreedorId is null && !SinComision ? null
            : new DetalleCargo(CuentaContable, AcreedorId is { } acreedor ? new AcreedorCargo(acreedor, AcreedorNombre ?? string.Empty) : null, SinComision),
        Calculo = CalculoCargo,
        Servicio = EsServicio,
    };

    /// <summary>La cuenta que se le puso al cargo del que es la línea. Null = la que digan el artículo o las reglas de contabilización.</summary>
    public string? CuentaContable { get; private set; }

    /// <summary>Si es de un cargo, el proveedor al que se lo paga la empresa.</summary>
    public Guid? AcreedorId { get; private set; }

    public string? AcreedorNombre { get; private set; }

    /// <summary>Es de un cargo que no cuenta para la comisión del comercial.</summary>
    public bool SinComision { get; private set; }

    /// <summary>Si es de un cargo o abono, cómo se ha calculado. Null si no lo es o si es anterior a que se guardara.</summary>
    public CalculoCargo? CalculoCargo { get; private set; }

    /// <summary>Si es de un cargo o abono de una sola línea, cuál es la suya. Null = es de toda la factura.</summary>
    public Guid? CargoDeLineaId { get; private set; }

    /// <summary>Base imponible de la línea (cantidad × precio − descuento).</summary>
    public decimal Base { get; private set; }

    /// <summary>Cuota de IVA de la línea.</summary>
    public decimal CuotaIva { get; private set; }

    /// <summary>Cuota de recargo de equivalencia de la línea (0 si no aplica).</summary>
    public decimal CuotaRecargo { get; private set; }

    /// <summary>Lo mismo en la moneda de la factura. Null si es en euros.</summary>
    public decimal? BaseDivisa { get; private set; }

    public decimal? CuotaIvaDivisa { get; private set; }

    public decimal? CuotaRecargoDivisa { get; private set; }

    /// <summary>La base, la cuota y el recargo que se le facturan al cliente, en la moneda de la factura.</summary>
    public decimal BaseDocumento => BaseDivisa ?? Base;

    public decimal CuotaIvaDocumento => CuotaIvaDivisa ?? CuotaIva;

    public decimal CuotaRecargoDocumento => CuotaRecargoDivisa ?? CuotaRecargo;

    /// <summary>Coste total de la línea (coste unitario × cantidad).</summary>
    public decimal CosteTotal => Redondeo.Dos(CosteUnitario * Cantidad);

    /// <summary>Margen comercial de la línea (base de venta − coste total).</summary>
    public decimal Margen => Redondeo.Dos(Base - CosteTotal);

    /// <summary>
    /// Comisión del comercial (% sobre la base) congelada al emitir: la regla que tocaba entonces (cliente y familia,
    /// cliente, familia o la general). Null si la factura no tiene comercial o es anterior a las comisiones por línea.
    /// </summary>
    public decimal? PorcentajeComision { get; private set; }

    /// <summary>De la base de la línea, lo que cuenta para la comisión: sin los cargos y abonos de su precio que no cuentan.</summary>
    public decimal BaseComision
    {
        get
        {
            var fuera = Cargos.Where(c => c is { Destino: DestinoCargo.EnElPrecio, SinComision: true }).Sum(c => c.PorUnidad);
            if (SinComision || fuera == 0m || BaseDocumento == 0m)
            {
                return SinComision ? 0m : Base;
            }

            // Los cargos de una línea están en la moneda de la factura.
            var suyo = Redondeo.Dos(Cantidad * fuera * (1m - (PorcentajeDescuento / 100m)));
            return Base - (BaseDivisa is null ? suyo : Redondeo.Dos(suyo * Base / BaseDocumento));
        }
    }

    /// <summary>Comisión de la línea (lo que cuenta para ella × % congelado); 0 sin comercial.</summary>
    public decimal ImporteComision => PorcentajeComision is { } p ? Redondeo.Dos(BaseComision * p / 100m) : 0m;

    internal void FijarComision(decimal? porcentaje) => PorcentajeComision = porcentaje;
}
