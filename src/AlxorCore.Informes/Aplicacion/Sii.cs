using AlxorCore.Facturacion.Dominio;
using System.Globalization;
using System.Text;
using System.Xml;
using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Gastos.Aplicacion;
using AlxorCore.Gastos.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Organizacion.Aplicacion.Modelos;
using AlxorCore.Organizacion.Aplicacion.Puertos;
using AlxorCore.Terceros.Aplicacion;
using AlxorCore.Terceros.Dominio;

namespace AlxorCore.Informes.Aplicacion;

/// <summary>Libro del Suministro Inmediato de Información (SII) a generar.</summary>
public enum TipoLibroSii
{
    /// <summary>Libro registro de facturas expedidas (emitidas).</summary>
    Emitidas = 1,

    /// <summary>Libro registro de facturas recibidas (gastos).</summary>
    Recibidas = 2,
}

/// <summary>
/// Genera el XML del <b>Suministro Inmediato de Información (SII)</b> de un periodo: el libro registro
/// de facturas expedidas o recibidas que se remitiría al servicio web de la AEAT (obligatorio para
/// grandes empresas, &gt;6 M€). Se genera con la estructura y espacios de nombres del SII; es
/// <b>mejor esfuerzo, a validar</b> con el esquema oficial. El envío en vivo (SOAP + certificado) es el
/// paso posterior, que solo requiere conectar el certificado sin rehacer esta generación.
/// </summary>
public sealed class GenerarSii
{
    private const string NsSuministro = "https://www2.agenciatributaria.gob.es/static_files/common/internet/dep/aplicaciones/es/aeat/ssii/fact/ws/SuministroInformacion.xsd";
    private const string NsLr = "https://www2.agenciatributaria.gob.es/static_files/common/internet/dep/aplicaciones/es/aeat/ssii/fact/ws/SuministroLR.xsd";
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    private readonly IConsultaFacturas _facturas;
    private readonly IConsultaGastos _gastos;
    private readonly IConsultaEmpresas _empresas;

    private readonly IConsultaProveedores? _proveedores;
    private readonly IConsultaUsoIva? _usoIva;

    public GenerarSii(
        IConsultaFacturas facturas, IConsultaGastos gastos, IConsultaEmpresas empresas, IConsultaProveedores? proveedores = null, IConsultaUsoIva? usoIva = null)
    {
        _facturas = facturas;
        _gastos = gastos;
        _empresas = empresas;
        _proveedores = proveedores;
        _usoIva = usoIva;
    }

    public async Task<Resultado<string>> EjecutarAsync(Guid empresaId, TipoLibroSii tipo, int ejercicio, int periodo, CancellationToken ct = default)
    {
        if (periodo is < 1 or > 12)
        {
            return Resultado.Fallo<string>(Error.Validacion("sii.periodo", "El periodo (mes) debe estar entre 1 y 12."));
        }

        var empresa = await _empresas.ObtenerAsync(empresaId, ct).ConfigureAwait(false);
        if (empresa is null)
        {
            return Resultado.Fallo<string>(Error.NoEncontrado("empresa.no_encontrada", "Empresa no encontrada."));
        }

        var desde = new DateOnly(ejercicio, periodo, 1);
        var hasta = desde.AddMonths(1).AddDays(-1);
        var periodoTexto = periodo.ToString("D2", Inv);

        using var texto = new TextoXmlUtf8();
        using var w = XmlWriter.Create(texto, new XmlWriterSettings { Indent = true });
        w.WriteStartDocument();

        // Lo gravado con IGIC se suministra a la Agencia Tributaria Canaria, no al SII de la AEAT.
        if (tipo == TipoLibroSii.Emitidas)
        {
            var todas = await _facturas.ListarAsync(empresaId, ct).ConfigureAwait(false);
            // La que se hizo a cambio de tickets se suministra también, en el mes de ellos: la clave F3 dice que su impuesto ya se declaró.
            var facturas = todas.Concat(await _facturas.ListarCanjesAsync(empresaId, ct).ConfigureAwait(false))
                .Where(f => f.Estado != "Anulada" && f.FechaDevengo >= desde && f.FechaDevengo <= hasta && ImpuestoIndirecto.LlevaIva(f))
                .OrderBy(f => f.FechaEmision).ThenBy(f => f.NumeroCompleto).ToList();
            EscribirEmitidas(w, empresa, ejercicio, periodoTexto, facturas, todas.ToDictionary(f => f.Id));
        }
        else
        {
            var gastos = ImportacionesEnLibros.Recibidas((await _gastos.ListarAsync(empresaId, ct).ConfigureAwait(false)).Where(g => EstadosGasto.Computa(g.Estado)).ToList(), empresa)
                .Where(g => g.Fecha >= desde && g.Fecha <= hasta && !ImpuestoIndirecto.EsIgic(g))
                .OrderBy(g => g.Fecha).ToList();

            // Cada registro identifica la factura del proveedor (su NIF, su nº y su fecha): sin esos datos
            // no se inventan, se pide completarlos.
            var incompletos = gastos.Where(g => string.IsNullOrWhiteSpace(g.NumeroFacturaProveedor) || string.IsNullOrWhiteSpace(g.ProveedorNif)).ToList();
            if (incompletos.Count > 0)
            {
                return Resultado.Fallo<string>(ErrorRecibidasIncompletas(incompletos));
            }

            // La clave de régimen de cada factura sale de la ficha de su proveedor (criterio de caja,
            // adquisición intracomunitaria, REAGP); sin ficha, el régimen general.
            var fichas = new Dictionary<Guid, ProveedorDto>();
            if (_proveedores is not null)
            {
                foreach (var id in gastos.Where(g => g.ProveedorId is not null).Select(g => g.ProveedorId!.Value).Distinct())
                {
                    if (await _proveedores.ObtenerAsync(id, ct).ConfigureAwait(false) is { } ficha)
                    {
                        fichas[id] = ficha;
                    }
                }
            }

            // Las compras a agricultores del REAGP llevan la compensación, no IVA: van como F6 con clave 02.
            var compensaciones = await CompensacionesReagp.CargarAsync(empresaId, _usoIva, ct).ConfigureAwait(false);
            EscribirRecibidas(w, empresa, ejercicio, periodoTexto,
                FacturasRecibidas.Agrupar(gastos, g => g.ProveedorId is { } id && fichas.TryGetValue(id, out var f) ? FacturasRecibidas.ClaveRegimen(f) : "01",
                    compensaciones.Es, compensaciones.Es));
        }

        w.WriteEndDocument();
        w.Flush();
        return Resultado.Ok(texto.ToString());
    }

    private static void EscribirCabecera(XmlWriter w, EmpresaDto empresa)
    {
        w.WriteStartElement("sii", "Cabecera", NsSuministro);
        w.WriteStartElement("IDVersionSii", NsSuministro);
        w.WriteString("1.1");
        w.WriteEndElement();
        w.WriteStartElement("Titular", NsSuministro);
        w.WriteElementString("NombreRazon", NsSuministro, empresa.RazonSocial);
        w.WriteElementString("NIF", NsSuministro, empresa.Nif);
        w.WriteEndElement();
        w.WriteElementString("TipoComunicacion", NsSuministro, "A0"); // A0 = alta de registros
        w.WriteEndElement();
    }

    private static void EscribirEmitidas(XmlWriter w, EmpresaDto empresa, int ejercicio, string periodo, IReadOnlyList<FacturaResumen> facturas, IReadOnlyDictionary<Guid, FacturaResumen> todas)
    {
        w.WriteStartElement("siiLR", "SuministroLRFacturasEmitidas", NsLr);
        EscribirCabecera(w, empresa);

        foreach (var f in facturas)
        {
            w.WriteStartElement("RegistroLRFacturasEmitidas", NsLr);

            EscribirPeriodo(w, ejercicio, periodo);

            w.WriteStartElement("IDFactura", NsLr);
            w.WriteStartElement("IDEmisorFactura", NsLr);
            w.WriteElementString("NIF", NsLr, empresa.Nif);
            w.WriteEndElement();
            w.WriteElementString("NumSerieFacturaEmisor", NsLr, f.NumeroCompleto);
            w.WriteElementString("FechaExpedicionFacturaEmisor", NsLr, f.FechaEmision.ToString("dd-MM-yyyy", Inv));
            w.WriteEndElement();

            w.WriteStartElement("FacturaExpedida", NsLr);
            w.WriteElementString("TipoFactura", NsLr, f.CodigoTipo);
            EscribirAgrupadas(w, f);
            EscribirRectificacion(w, f, todas);
            if (f.FechaOperacion != f.FechaEmision)
            {
                w.WriteElementString("FechaOperacion", NsLr, f.FechaOperacion.ToString("dd-MM-yyyy", Inv));
            }

            w.WriteElementString("ClaveRegimenEspecialOTrascendencia", NsLr, "01"); // régimen general
            w.WriteElementString("ImporteTotal", NsLr, Importe(f.ImporteConImpuestos));
            w.WriteElementString("DescripcionOperacion", NsLr, "Venta");

            // De una factura simplificada, y de la que la corrige, solo si se sabe quién es.
            var conNif = !string.IsNullOrWhiteSpace(f.ClienteNif);
            if (conNif || f.CodigoTipo is not ("F2" or "R5"))
            {
                w.WriteStartElement("Contraparte", NsLr);
                w.WriteElementString("NombreRazon", NsLr, f.ClienteNombre);
                if (conNif)
                {
                    EscribirIdentificacion(w, f.ClienteNif!, f.ClientePais);
                }

                w.WriteEndElement();
            }

            EscribirDesgloseSujeta(w, "CuotaRepercutida", f.BaseSinIgic, f.CuotaSinIgic);
            w.WriteEndElement(); // FacturaExpedida
            w.WriteEndElement(); // RegistroLRFacturasEmitidas
        }

        w.WriteEndElement();
    }

    /// <summary>De la que se hizo a cambio de tickets, cuáles son.</summary>
    private static void EscribirAgrupadas(XmlWriter w, FacturaResumen f)
    {
        if (f.Canjeados.Count == 0)
        {
            return;
        }

        w.WriteStartElement("FacturasAgrupadas", NsLr);
        foreach (var t in f.Canjeados)
        {
            w.WriteStartElement("IDFacturaAgrupada", NsLr);
            w.WriteElementString("NumSerieFacturaEmisor", NsLr, t.Numero);
            w.WriteElementString("FechaExpedicionFacturaEmisor", NsLr, t.Fecha.ToString("dd-MM-yyyy", Inv));
            w.WriteEndElement();
        }

        w.WriteEndElement();
    }

    /// <summary>Cómo corrige (por sustitución o por diferencias), a qué facturas y, si las sustituye, lo que sumaban.</summary>
    private static void EscribirRectificacion(XmlWriter w, FacturaResumen f, IReadOnlyDictionary<Guid, FacturaResumen> todas)
    {
        if (f.Rectificadas.Count == 0)
        {
            return;
        }

        w.WriteElementString("TipoRectificativa", NsLr, f.SustituyeA is null ? "I" : "S");
        w.WriteStartElement("FacturasRectificadas", NsLr);
        foreach (var r in f.Rectificadas)
        {
            w.WriteStartElement("IDFacturaRectificada", NsLr);
            w.WriteElementString("NumSerieFacturaEmisor", NsLr, r.Numero);
            w.WriteElementString("FechaExpedicionFacturaEmisor", NsLr, r.Fecha.ToString("dd-MM-yyyy", Inv));
            w.WriteEndElement();
        }

        w.WriteEndElement();
        if (f.SustituyeA is null)
        {
            return;
        }

        // Lo gravado con IGIC no va a la AEAT tampoco aquí.
        var importes = f.Rectificadas.Select(r => todas.TryGetValue(r.Id, out var era) ? (Base: era.BaseSinIgic, Cuota: era.CuotaSinIgic, r.Importes.Recargo) : (r.Importes.Base, Cuota: r.Importes.Iva, r.Importes.Recargo)).ToList();
        w.WriteStartElement("ImporteRectificacion", NsLr);
        w.WriteElementString("BaseRectificada", NsLr, Importe(importes.Sum(i => i.Base)));
        w.WriteElementString("CuotaRectificada", NsLr, Importe(importes.Sum(i => i.Cuota)));
        if (importes.Sum(i => i.Recargo) is var recargo && recargo != 0m)
        {
            w.WriteElementString("CuotaRecargoRectificado", NsLr, Importe(recargo));
        }

        w.WriteEndElement();
    }

    /// <summary>Máximo de gastos incompletos que se nombran en el error (el resto se cuenta).</summary>
    public const int MaximoIncompletosEnError = 10;

    private static Error ErrorRecibidasIncompletas(IReadOnlyList<GastoDto> incompletos)
    {
        static string Falta(GastoDto g) =>
            (string.IsNullOrWhiteSpace(g.NumeroFacturaProveedor), string.IsNullOrWhiteSpace(g.ProveedorNif)) switch
            {
                (true, true) => "sin nº ni NIF",
                (true, false) => "sin nº",
                _ => "sin NIF",
            };

        var nombrados = incompletos.Take(MaximoIncompletosEnError)
            .Select(g => $"{g.Fecha.ToString("dd/MM/yyyy", Inv)} {g.ProveedorTexto ?? "sin proveedor"} · {g.Concepto} ({Falta(g)})");
        var resto = incompletos.Count > MaximoIncompletosEnError ? $" y {incompletos.Count - MaximoIncompletosEnError} más" : string.Empty;
        return Error.Validacion("sii.recibidas_incompletas",
            $"No se puede generar el libro de recibidas: {(incompletos.Count == 1 ? "a una factura de compra del periodo le falta" : $"a {incompletos.Count} facturas de compra del periodo les falta")} el número del proveedor o su NIF. " +
            $"Complétalas en Facturas de compra: {string.Join("; ", nombrados)}{resto}.");
    }

    private static void EscribirRecibidas(XmlWriter w, EmpresaDto empresa, int ejercicio, string periodo, IReadOnlyList<FacturaRecibidaSii> facturas)
    {
        w.WriteStartElement("siiLR", "SuministroLRFacturasRecibidas", NsLr);
        EscribirCabecera(w, empresa);

        foreach (var f in facturas)
        {
            w.WriteStartElement("RegistroLRFacturasRecibidas", NsLr);

            EscribirPeriodo(w, ejercicio, periodo);

            w.WriteStartElement("IDFactura", NsLr);
            w.WriteStartElement("IDEmisorFactura", NsLr);
            // El recibo de compensación lo expide la propia empresa (LIVA art. 130): su NIF va como emisor y el
            // agricultor, como contraparte. A confirmar con la validación de la AEAT al conectar el envío.
            EscribirIdentificacion(w, f.ExpedidaPorElTitular ? empresa.Nif : f.Nif);
            w.WriteEndElement();
            w.WriteElementString("NumSerieFacturaEmisor", NsLr, f.Numero);
            w.WriteElementString("FechaExpedicionFacturaEmisor", NsLr, f.Fecha.ToString("dd-MM-yyyy", Inv));
            w.WriteEndElement();

            w.WriteStartElement("FacturaRecibida", NsLr);
            w.WriteElementString("TipoFactura", NsLr, f.TipoFactura);
            EscribirRectificacion(w, f);
            if (f.FechaOperacion is { } operacion && operacion != f.Fecha)
            {
                w.WriteElementString("FechaOperacion", NsLr, operacion.ToString("dd-MM-yyyy", Inv));
            }

            w.WriteElementString("ClaveRegimenEspecialOTrascendencia", NsLr, f.ClaveRegimen);
            w.WriteElementString("ImporteTotal", NsLr, Importe(f.ImporteTotal));
            w.WriteElementString("DescripcionOperacion", NsLr, f.Descripcion);

            // Lo que autoliquida la empresa va en su bloque, menos las adquisiciones intracomunitarias, que se distinguen por la clave de régimen 09.
            w.WriteStartElement("DesgloseFactura", NsLr);
            EscribirDetalles(w, "InversionSujetoPasivo", f, f.Tipos.Where(t => t.Inversion).ToList());
            EscribirDetalles(w, "DesgloseIVA", f, f.Tipos.Where(t => !t.Inversion).ToList());
            w.WriteEndElement(); // DesgloseFactura

            w.WriteStartElement("Contraparte", NsLr);
            w.WriteElementString("NombreRazon", NsLr, f.Proveedor);
            EscribirIdentificacion(w, f.Nif);
            w.WriteEndElement();

            w.WriteElementString("FechaRegContable", NsLr, f.FechaRegistro.ToString("dd-MM-yyyy", Inv));
            w.WriteElementString("CuotaDeducible", NsLr, Importe(f.CuotaDeducible));
            w.WriteEndElement(); // FacturaRecibida
            w.WriteEndElement(); // RegistroLRFacturasRecibidas
        }

        w.WriteEndElement();
    }

    /// <summary>En las recibidas solo es obligatorio decir los importes rectificados de la que sustituye a otras, pero lo demás se conoce y se informa también.</summary>
    private static void EscribirRectificacion(XmlWriter w, FacturaRecibidaSii f)
    {
        if (f.EsCompensacionReagp || f.Rectificacion is not { } r)
        {
            return;
        }

        w.WriteElementString("TipoRectificativa", NsLr, r.Sustituye ? "S" : "I");
        if (r.Facturas.Count > 0)
        {
            w.WriteStartElement("FacturasRectificadas", NsLr);
            foreach (var rectificada in r.Facturas)
            {
                w.WriteStartElement("IDFacturaRectificada", NsLr);
                w.WriteElementString("NumSerieFacturaEmisor", NsLr, rectificada.Numero);
                w.WriteElementString("FechaExpedicionFacturaEmisor", NsLr, rectificada.Fecha.ToString("dd-MM-yyyy", Inv));
                w.WriteEndElement();
            }

            w.WriteEndElement();
        }

        if (r.Sustituye)
        {
            w.WriteStartElement("ImporteRectificacion", NsLr);
            w.WriteElementString("BaseRectificada", NsLr, Importe(f.BaseRectificada));
            w.WriteElementString("CuotaRectificada", NsLr, Importe(f.CuotaRectificada));
            w.WriteEndElement();
        }
    }

    private static void EscribirDetalles(XmlWriter w, string bloque, FacturaRecibidaSii f, IReadOnlyList<TipoIvaRecibida> tipos)
    {
        if (tipos.Count == 0)
        {
            return;
        }

        w.WriteStartElement(bloque, NsLr);
        foreach (var tipo in tipos)
        {
            w.WriteStartElement("DetalleIVA", NsLr);
            if (tipo.Compensacion)
            {
                // Compensación del REAGP: base (el precio pagado), porcentaje e importe de la compensación;
                // sin tipo impositivo ni cuota soportada.
                w.WriteElementString("BaseImponible", NsLr, Importe(tipo.Base));
                w.WriteElementString("PorcentCompensacionREAGYP", NsLr, tipo.Porcentaje.ToString("0.##", Inv));
                w.WriteElementString("ImporteCompensacionREAGYP", NsLr, Importe(tipo.Cuota));
            }
            else
            {
                w.WriteElementString("TipoImpositivo", NsLr, tipo.Porcentaje.ToString("0.##", Inv));
                w.WriteElementString("BaseImponible", NsLr, Importe(tipo.Base));
                if (!f.EsImportacionSinDua)
                {
                    w.WriteElementString("CuotaSoportada", NsLr, Importe(tipo.Cuota));
                }

                if (tipo.PorcentajeRecargo != 0m)
                {
                    w.WriteElementString("TipoRecargoEquivalencia", NsLr, tipo.PorcentajeRecargo.ToString("0.##", Inv));
                    w.WriteElementString("CuotaRecargoEquivalencia", NsLr, Importe(tipo.Recargo));
                }
            }

            w.WriteEndElement();
        }

        w.WriteEndElement();
    }

    /// <summary>
    /// Identifica a la otra parte: NIF español (también con prefijo ES) o, si es de otro país, IDOtro con ese país y el tipo:
    /// 02, NIF-IVA de la Unión, o 04, documento de su país.
    /// </summary>
    private static void EscribirIdentificacion(XmlWriter w, string nif, string? domicilio = null)
    {
        var id = IdentificacionDocumento.De(nif, domicilio) ?? new IdentificacionDocumento(nif, null, TipoIdentificacion.Nif);
        if (id.Pais is null)
        {
            w.WriteElementString("NIF", NsLr, id.Numero);
            return;
        }

        w.WriteStartElement("IDOtro", NsLr);
        w.WriteElementString("CodigoPais", NsLr, id.Pais);
        w.WriteElementString("IDType", NsLr, id.ClaveAeat);
        w.WriteElementString("ID", NsLr, id.Numero);
        w.WriteEndElement();
    }

    private static void EscribirPeriodo(XmlWriter w, int ejercicio, string periodo)
    {
        w.WriteStartElement("PeriodoLiquidacion", NsLr);
        w.WriteElementString("Ejercicio", NsLr, ejercicio.ToString(Inv));
        w.WriteElementString("Periodo", NsLr, periodo);
        w.WriteEndElement();
    }

    private static void EscribirDesgloseSujeta(XmlWriter w, string nombreCuota, decimal baseImponible, decimal cuota)
    {
        w.WriteStartElement("TipoDesglose", NsLr);
        w.WriteStartElement("DesgloseFactura", NsLr);
        w.WriteStartElement("Sujeta", NsLr);
        w.WriteStartElement("NoExenta", NsLr);
        w.WriteElementString("TipoNoExenta", NsLr, "S1");
        EscribirDetalleIva(w, nombreCuota, baseImponible, cuota);
        w.WriteEndElement();
        w.WriteEndElement();
        w.WriteEndElement();
        w.WriteEndElement();
    }

    private static void EscribirDetalleIva(XmlWriter w, string nombreCuota, decimal baseImponible, decimal cuota)
    {
        var tipo = baseImponible > 0m ? Redondeo.Dos(cuota / baseImponible * 100m) : 0m;
        w.WriteStartElement("DesgloseIVA", NsLr);
        w.WriteStartElement("DetalleIVA", NsLr);
        w.WriteElementString("TipoImpositivo", NsLr, tipo.ToString("0.##", Inv));
        w.WriteElementString("BaseImponible", NsLr, Importe(baseImponible));
        w.WriteElementString(nombreCuota, NsLr, Importe(cuota));
        w.WriteEndElement();
        w.WriteEndElement();
    }

    private static string Importe(decimal valor) => Redondeo.Dos(valor).ToString("0.00", Inv);
}

/// <summary>
/// Un tipo de IVA de una factura recibida: porcentaje, base y cuota. Con <paramref name="Compensacion"/>, es la
/// compensación del REAGP: el porcentaje es el de la compensación (12 o 10,5) y la cuota, su importe.
/// </summary>
/// <param name="Inversion">Inversión del sujeto pasivo: la cuota la autoliquida la empresa y va en su propio bloque.</param>
public sealed record TipoIvaRecibida(decimal Porcentaje, decimal Base, decimal Cuota, bool Compensacion = false, bool Inversion = false)
{
    public decimal PorcentajeRecargo { get; init; }

    public decimal Recargo { get; init; }
}

/// <summary>
/// Una factura recibida tal como va al SII: la identifican el NIF del proveedor, su nº y su fecha, y
/// agrupa los registros que tienen esos datos (las facturas de antes, con un registro por tipo de IVA).
/// </summary>
/// <param name="ClaveRegimen">Clave de régimen especial o trascendencia (L3.2): 01 general, 02 REAGP, 07 criterio de caja, 09 adquisición intracomunitaria, 13 importación sin asociar a un DUA.</param>
/// <param name="ExpedidaPorElTitular">El documento lo expidió la empresa (recibo de compensación): su NIF va como emisor.</param>
public sealed record FacturaRecibidaSii(
    string Nif, string Numero, DateOnly Fecha, string Proveedor, string Descripcion,
    IReadOnlyList<TipoIvaRecibida> Tipos, decimal ImporteTotal, decimal CuotaDeducible, string ClaveRegimen = "01",
    bool ExpedidaPorElTitular = false)
{
    /// <summary>La de su registro contable, que es la del periodo en que se deduce.</summary>
    public DateOnly FechaRegistro { get; init; } = Fecha;

    /// <summary>La de la entrega o el servicio, si no es la de expedición.</summary>
    public DateOnly? FechaOperacion { get; init; }

    /// <summary>¿Es un recibo del REAGP (todo lo pagado es compensación)?</summary>
    public bool EsCompensacionReagp => Tipos.Count > 0 && Tipos.All(t => t.Compensacion);

    /// <summary>Qué rectifica, si es una rectificativa. Null en las demás.</summary>
    public RectificacionCompra? Rectificacion { get; init; }

    /// <summary>La base de las facturas a las que sustituye.</summary>
    public decimal BaseRectificada { get; init; }

    /// <summary>La cuota que se dedujo de ellas: si solo se deduce una parte, esa parte.</summary>
    public decimal CuotaRectificada { get; init; }

    /// <summary>En una importación, su clave de tipo: F5, LC o F6. Null en las demás.</summary>
    public string? TipoImportacion { get; init; }

    /// <summary>La factura de un proveedor extranjero que se anota sin su declaración aduanera: no lleva cuota.</summary>
    public bool EsImportacionSinDua => TipoImportacion == "F6";

    /// <summary>Tipo de factura (L2_RECI): F5 (importación), LC (liquidación complementaria de aduanas), F6 (justificante contable: el recibo del REAGP), de R1 a R5 (rectificativa) o F1 (factura).</summary>
    public string TipoFactura => TipoImportacion ?? (EsCompensacionReagp ? "F6" : Rectificacion is { } r ? r.Clave.ToString() : "F1");
}

/// <summary>Agrupa los gastos en facturas recibidas para el SII.</summary>
public static class FacturasRecibidas
{
    /// <summary>Longitud máxima de NombreRazon en el SII.</summary>
    public const int LongitudMaximaNombre = 120;

    /// <summary>Longitud máxima de DescripcionOperacion en el SII.</summary>
    public const int LongitudMaximaDescripcion = 500;

    /// <summary>
    /// Agrupa por (NIF, nº, fecha). Los gastos deben traer nº y NIF. El importe total es la suma de bases
    /// y cuotas (la retención de IRPF no forma parte del IVA de la factura). Los gastos que
    /// <paramref name="esCompensacion"/> reconoce llevan la compensación del REAGP: un recibo hecho solo de
    /// ellos es F6 con clave 02, y la compensación es deducible.
    /// </summary>
    public static IReadOnlyList<FacturaRecibidaSii> Agrupar(
        IEnumerable<GastoDto> gastos, Func<GastoDto, string>? claveRegimen = null, Func<GastoDto, bool>? esCompensacion = null, Func<GastoDto, DesgloseGasto, bool>? esCompensacionDeFila = null)
    {
        ArgumentNullException.ThrowIfNull(gastos);
        bool Compensa(GastoDto g) => esCompensacion?.Invoke(g) ?? false;
        return gastos
            .GroupBy(g => (Nif: g.ProveedorNif!.Trim().ToUpperInvariant(), Numero: g.NumeroFacturaProveedor!.Trim(), Fecha: g.FechaFactura ?? g.Fecha))
            .Select(grupo =>
            {
                var primero = grupo.First();
                // La que sustituye a otras se declara con los importes que lleva escritos y, aparte, los de aquellas: la diferencia la calcula la AEAT.
                var todas = grupo.SelectMany(g => g.PorImpuesto().Select(d => (Fila: d, Compensacion: Compensa(g) || (esCompensacionDeFila?.Invoke(g, d) ?? false)))).ToList();
                var filas = todas.TrueForAll(f => f.Compensacion) ? todas : todas.FindAll(f => !f.Fila.DeRectificada);
                var tipos = filas
                    .GroupBy(f => (f.Fila.PorcentajeIva, f.Compensacion, Inversion: f.Fila.Operacion == OperacionCompra.InversionSujetoPasivo, f.Fila.PorcentajeRecargo))
                    .OrderBy(t => t.Key.Compensacion).ThenByDescending(t => t.Key.PorcentajeIva)
                    .Select(t => new TipoIvaRecibida(t.Key.PorcentajeIva, Redondeo.Dos(t.Sum(x => x.Fila.Base)), Redondeo.Dos(t.Sum(x => x.Fila.Cuota)), t.Key.Compensacion, t.Key.Inversion)
                    {
                        PorcentajeRecargo = t.Key.PorcentajeRecargo, Recargo = Redondeo.Dos(t.Sum(x => x.Fila.Recargo)),
                    })
                    .ToList();
                var proveedor = Recortar(string.IsNullOrWhiteSpace(primero.ProveedorTexto) ? grupo.Key.Nif : primero.ProveedorTexto!, LongitudMaximaNombre);
                var descripcion = Recortar(string.Join(" · ", grupo.Select(g => g.Concepto).Where(c => !string.IsNullOrWhiteSpace(c)).Distinct()), LongitudMaximaDescripcion);
                var importacion = ImportacionesEnLibros.TipoFactura(primero);
                var reagp = tipos.All(t => t.Compensacion);
                return new FacturaRecibidaSii(
                    grupo.Key.Nif, grupo.Key.Numero, grupo.Key.Fecha, proveedor, descripcion.Length == 0 ? "Gasto" : descripcion, tipos,
                    Redondeo.Dos(filas.Sum(f => f.Fila.Base + (f.Fila.Diferida ? f.Fila.Cuota : f.Fila.Cobrada))), Redondeo.Dos(filas.Sum(f => f.Fila.CuotaDeducible)),
                    importacion == "F6" ? ImportacionesEnLibros.ClaveSinDua : importacion is not null ? "01"
                    : reagp ? ClaveReagp : filas.Exists(f => f.Fila.Operacion == OperacionCompra.Intracomunitaria) ? ClaveIntracomunitaria
                    // Si un proveedor de otro país de la Unión cobra IVA español, la operación es interior.
                    : claveRegimen?.Invoke(primero) is { } clave && (clave != ClaveIntracomunitaria || filas.TrueForAll(f => f.Fila.PorcentajeIva == 0m)) ? clave : "01",
                    grupo.Any(g => g.DocumentoExpedido == nameof(DocumentoExpedido.ReciboCompensacion)))
                {
                    FechaRegistro = primero.Fecha, FechaOperacion = primero.FechaOperacion, Rectificacion = primero.Rectificacion, TipoImportacion = importacion,
                    BaseRectificada = Redondeo.Dos(-todas.Where(f => f.Fila.DeRectificada).Sum(f => f.Fila.Base)),
                    CuotaRectificada = Redondeo.Dos(-todas.Where(f => f.Fila.DeRectificada).Sum(f => f.Fila.CuotaDeducible)),
                };
            })
            .OrderBy(f => f.Fecha).ThenBy(f => f.Nif, StringComparer.Ordinal).ThenBy(f => f.Numero, StringComparer.Ordinal)
            .ToList();
    }

    /// <summary>Clave de régimen (L3.2) del régimen especial de la agricultura, ganadería y pesca.</summary>
    public const string ClaveReagp = "02";

    /// <summary>Clave de régimen (L3.2) de las adquisiciones intracomunitarias de bienes y servicios.</summary>
    public const string ClaveIntracomunitaria = "09";

    /// <summary>
    /// Clave de régimen (L3.2) de las facturas de un proveedor según su ficha: 07 si está en el criterio de
    /// caja, 09 si es una adquisición intracomunitaria, 02 si es un agricultor del REAGP y 01 en otro caso.
    /// </summary>
    public static string ClaveRegimen(ProveedorDto proveedor)
    {
        ArgumentNullException.ThrowIfNull(proveedor);
        return proveedor.CriterioCaja ? "07" : proveedor.RegimenIva switch
        {
            RegimenIvaProveedor.Intracomunitario => ClaveIntracomunitaria,
            RegimenIvaProveedor.Agricultura => "02",
            _ => "01",
        };
    }

    private static string Recortar(string texto, int maximo) => texto.Length > maximo ? texto[..maximo] : texto;
}
