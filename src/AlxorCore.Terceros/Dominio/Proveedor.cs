using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Dominio;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Terceros.Dominio;

/// <summary>Se ha creado un proveedor.</summary>
public sealed record ProveedorCreado(Guid ProveedorId, Guid GrupoId, DateTimeOffset OcurridoEn) : IEventoDominio;

/// <summary>Forma de pago habitual a un proveedor.</summary>
public enum FormaPago
{
    /// <summary>Sin especificar.</summary>
    NoIndicada = 0,

    /// <summary>Transferencia bancaria.</summary>
    Transferencia = 1,

    /// <summary>Domiciliación bancaria (recibo).</summary>
    Domiciliacion = 2,

    /// <summary>Efectivo.</summary>
    Efectivo = 3,

    /// <summary>Tarjeta.</summary>
    Tarjeta = 4,

    /// <summary>Pagaré.</summary>
    Pagare = 5,

    /// <summary>Confirming.</summary>
    Confirming = 6,

    /// <summary>Otra forma de pago.</summary>
    Otro = 7,

    /// <summary>Cheque.</summary>
    Cheque = 8,

    /// <summary>Compensación de saldos (no se le paga: se compensa con lo que nos debe).</summary>
    Compensacion = 9,
}

/// <summary>
/// Proveedor de una empresa: a quién se le compra o de quién se reciben gastos. Guarda sus datos
/// fiscales, incluida la retención de IRPF por defecto (habitual en proveedores autónomos).
/// </summary>
public sealed class Proveedor : RaizAgregadoGrupo<Guid>, IRolDeSujeto
{
    public const int LongitudMaximaNombre = 200;
    public const int LongitudMaximaNombreComercial = 200;
    public const int LongitudMaximaTipo = 80;
    public const int LongitudMaximaCodigo = 12;
    public const decimal IrpfMaximo = 60m;
    public const int LongitudMaximaObservaciones = 2000;
    public const int LongitudMaximaObservacionesDocumentos = 1000;
    public const int LongitudMaximaCodigoIva = 20;
    public const int PlazoEntregaMaximo = 365;

    private Proveedor(Guid id)
        : base(id, Guid.Empty)
    {
        Nombre = null!;
        Direccion = Direccion.Vacia;
    }

    private Proveedor(Guid id, Guid grupoId, string nombre, string? nifFiscal, string? email, Direccion direccion, decimal irpf, FormaPago formaPago, string? nifIva, DateTimeOffset ahora)
        : base(id, grupoId)
    {
        Nombre = nombre;
        NifFiscal = nifFiscal;
        Email = email;
        Direccion = direccion;
        PorcentajeIrpfDefecto = irpf;
        FormaPago = formaPago;
        NifIva = NormalizarIva(nifIva);
        Activo = true;
        CreadoEn = ahora;
        ActualizadoEn = ahora;
    }

    public string Nombre { get; private set; }

    /// <summary>
    /// Nombre comercial o alias propio de esta ficha (p. ej. «Mercadona · Plataforma Riba-roja»). La razón
    /// social (<see cref="Nombre"/>) es de la identidad y la comparten todos los roles del mismo NIF; el
    /// nombre comercial distingue fichas que comparten NIF. Null = se usa la razón social.
    /// </summary>
    public string? NombreComercial { get; private set; }

    /// <summary>
    /// Código de proveedor (único por grupo). Es la parte significativa de la cuenta contable: con raíz
    /// 400, el código «1» corresponde a la cuenta 40000001. Se autonumera si no se indica y es editable.
    /// </summary>
    public string? Codigo { get; private set; }

    /// <summary>
    /// ¿Es un <b>acreedor</b> (prestaciones de servicios ajenas a la actividad principal, cuenta 410) en
    /// lugar de un proveedor de la actividad (cuenta 400)? Cambia la raíz de su cuenta contable.
    /// </summary>
    public bool EsAcreedor { get; private set; }

    /// <summary>
    /// Tipo de acreedor (<see cref="Dominio.TipoAcreedor"/>): servicios, profesional, arrendador… Solo lo tiene un
    /// acreedor; null = sin indicar o no es acreedor.
    /// </summary>
    public TipoAcreedor? TipoAcreedor { get; private set; }

    public string? NifFiscal { get; private set; }

    public string? Email { get; private set; }

    public Direccion Direccion { get; private set; }

    /// <summary>Retención de IRPF por defecto (0–60 %). Se prerrellena al registrar un gasto suyo.</summary>
    public decimal PorcentajeIrpfDefecto { get; private set; }

    /// <summary>Forma de pago habitual a este proveedor.</summary>
    public FormaPago FormaPago { get; private set; }

    /// <summary>
    /// Clave de retención de IRPF del proveedor (<see cref="Nucleo.Comun.ClaveRetencion"/>: G01…G03,
    /// H01…H04, ARR). Decide si su retención va al 111/190 o al 115 y con qué clave se declara. Se copia
    /// en cada gasto con retención. Null = la de por defecto (G01, actividad profesional).
    /// </summary>
    public string? ClaveRetencion { get; private set; }

    /// <summary>
    /// NIF-IVA intracomunitario (VIES) del proveedor: país (2 letras) + número. Su presencia marca al
    /// proveedor como operador intracomunitario (modelo 349).
    /// </summary>
    public string? NifIva { get; private set; }

    /// <summary>
    /// Tipo o categoría del proveedor (p. ej. «Servicios», «Suministros», «Profesional»). Sirve para
    /// elegir la cuenta contable de gasto mediante reglas de contabilización. Null = sin tipo.
    /// </summary>
    public string? Tipo { get; private set; }

    /// <summary>Forma de pago habitual del proveedor (referencia opcional al catálogo de Organización).</summary>
    public Guid? FormaPagoDefectoId { get; private set; }

    /// <summary>
    /// Actividad de negocio (línea/división del grupo) con la que se clasifica el proveedor. Segmenta
    /// la información y controla qué usuarios lo ven en Compras. Null = sin actividad (visible a todos).
    /// </summary>
    public Guid? ActividadNegocioId { get; private set; }

    /// <summary>Límite de riesgo (compromiso de pago) con el proveedor. Null = sin límite. Editable.</summary>
    public decimal? LimiteRiesgo { get; private set; }


    /// <summary>
    /// Sujeto (persona física/jurídica) del que este proveedor es un <i>rol</i>. Permite que un mismo
    /// NIF sea a la vez proveedor y cliente sin duplicar su identidad. Null si aún no está vinculado.
    /// </summary>
    public Guid? SujetoId { get; private set; }

    public bool Activo { get; private set; }

    /// <summary>Cuándo se dio de baja (null si está de alta): dato de la ficha, no cambia al editar otros campos.</summary>
    public DateTimeOffset? FechaBaja { get; private set; }

    public DateTimeOffset CreadoEn { get; private set; }

    public DateTimeOffset ActualizadoEn { get; private set; }

    // ---- Condiciones de compra (T5a) ----

    /// <summary>Descuento por pronto pago que concede el proveedor (0–100 %).</summary>
    public decimal DescuentoProntoPago { get; private set; }

    /// <summary>Quién paga el transporte de lo que se le compra. Lo toma el pedido de compra si no indica otro.</summary>
    public CondicionPortes Portes { get; private set; }

    /// <summary>Incoterm 2020 habitual (EXW, FCA, DAP…). Lo toma el pedido de compra si no indica otro.</summary>
    public string? Incoterm { get; private set; }

    /// <summary>Transportista con el que suele llegar su mercancía. Lo toma el pedido de compra si no indica otro.</summary>
    public Guid? TransportistaHabitualId { get; private set; }

    /// <summary>Días que suele tardar en servir desde el pedido (0–365). Null = no se sabe.</summary>
    public int? PlazoEntregaDias { get; private set; }

    /// <summary>Importe mínimo de pedido que acepta, sin IVA y en su moneda. Null = sin mínimo.</summary>
    public decimal? PedidoMinimo { get; private set; }

    /// <summary>La moneda en la que se le compra (código ISO 4217). Null = en euros.</summary>
    public string? Divisa { get; private set; }

    /// <summary>El idioma de los documentos que se le mandan (ISO 639-1). Null = en español.</summary>
    public string? Idioma { get; private set; }

    /// <summary>Texto que se copia en las observaciones de sus pedidos (instrucciones de entrega, referencias…).</summary>
    public string? ObservacionesDocumentos { get; private set; }

    /// <summary>Notas internas de la ficha: no salen en ningún documento.</summary>
    public string? Observaciones { get; private set; }

    // ---- Fiscal (T5a) ----

    /// <summary>Régimen de IVA de lo que se le compra (general, intracomunitario, importación, exento, ISP o REAGP).</summary>
    public RegimenIvaProveedor RegimenIva { get; private set; }

    /// <summary>
    /// Código del tipo de IVA que se propone en sus gastos (IVA21, IVA10, IVA4…, del catálogo de la empresa).
    /// Null = el general, o el de la clase de su régimen si no es el general.
    /// </summary>
    public string? CodigoIvaDefecto { get; private set; }

    /// <summary>
    /// ¿Está acogido al régimen especial del criterio de caja (arts. 163 decies y ss. LIVA)? Sus facturas
    /// recibidas se declaran en el SII con la clave 07 y su IVA no se deduce hasta pagarlas.
    /// </summary>
    public bool CriterioCaja { get; private set; }

    /// <summary>¿Queda fuera del modelo 347 aunque supere el umbral (p. ej. operaciones ya declaradas en otro modelo)?</summary>
    public bool ExcluirModelo347 { get; private set; }

    /// <summary>
    /// Fija cómo se le compra por defecto: pronto pago, portes, Incoterm, plazo de entrega, pedido mínimo y las
    /// observaciones que se copian en sus pedidos.
    /// </summary>
    public Resultado EstablecerCondicionesCompra(decimal descuentoProntoPago, CondicionPortes portes, string? incoterm, int? plazoEntregaDias, decimal? pedidoMinimo,
        string? observacionesDocumentos)
    {
        if (descuentoProntoPago is < 0m or > 100m)
        {
            return Resultado.Fallo(Error.Validacion("proveedor.pronto_pago_invalido", "El descuento por pronto pago va de 0 a 100 %."));
        }

        if (!Enum.IsDefined(portes))
        {
            return Resultado.Fallo(Error.Validacion("proveedor.portes_invalidos", "La condición de portes no es válida: sin indicar, pagados o debidos."));
        }

        var codigo = Incoterms.Normalizar(incoterm);
        if (!Incoterms.EsValido(codigo))
        {
            return Resultado.Fallo(Error.Validacion("proveedor.incoterm_invalido", $"«{incoterm!.Trim()}» no es un Incoterm 2020: usa {string.Join(", ", Incoterms.Todos.Keys)}."));
        }

        if (plazoEntregaDias is < 0 or > PlazoEntregaMaximo)
        {
            return Resultado.Fallo(Error.Validacion("proveedor.plazo_entrega_invalido", $"El plazo de entrega va de 0 a {PlazoEntregaMaximo} días."));
        }

        if (pedidoMinimo is < 0m)
        {
            return Resultado.Fallo(Error.Validacion("proveedor.pedido_minimo_invalido", "El pedido mínimo no puede ser negativo."));
        }

        var texto = Texto(observacionesDocumentos);
        if (texto is { Length: > LongitudMaximaObservacionesDocumentos })
        {
            return Resultado.Fallo(Error.Validacion("proveedor.observaciones_documentos_largas",
                $"Las observaciones para sus pedidos admiten hasta {LongitudMaximaObservacionesDocumentos} caracteres."));
        }

        DescuentoProntoPago = Math.Round(descuentoProntoPago, 2, MidpointRounding.AwayFromZero);
        Portes = portes;
        Incoterm = codigo;
        PlazoEntregaDias = plazoEntregaDias;
        PedidoMinimo = pedidoMinimo is > 0m ? Math.Round(pedidoMinimo.Value, 2, MidpointRounding.AwayFromZero) : null;
        ObservacionesDocumentos = texto;
        return Resultado.Ok();
    }

    /// <summary>Transportista habitual (null o vacío = ninguno).</summary>
    public void EstablecerTransportistaHabitual(Guid? transportistaId) =>
        TransportistaHabitualId = transportistaId is { } t && t != Guid.Empty ? t : null;

    /// <summary>En qué moneda se le compra y en qué idioma se le escribe. Vacío, EUR o «es» = en euros y en español.</summary>
    public Resultado EstablecerDivisaEIdioma(string? divisa, string? idioma)
    {
        var leido = Idiomas.Leer(idioma);
        if (leido.EsFallo)
        {
            return Resultado.Fallo(leido.Error);
        }

        string? moneda = null;
        if (!string.IsNullOrWhiteSpace(divisa) && !DivisasConocidas.EsEuro(divisa))
        {
            if (DivisasConocidas.Buscar(divisa) is not { } conocida)
            {
                return Resultado.Fallo(Error.Validacion("proveedor.divisa", $"No hay ninguna moneda con el código «{divisa.Trim()}»."));
            }

            if (conocida.Decimales != 2)
            {
                return Resultado.Fallo(Error.Validacion("proveedor.divisa", $"Todavía no se admiten documentos en {conocida.Codigo} ({conocida.Nombre}): es una moneda sin céntimos."));
            }

            moneda = conocida.Codigo;
        }

        (Divisa, Idioma) = (moneda, leido.Valor);
        return Resultado.Ok();
    }

    /// <summary>Notas internas del proveedor (vacío = sin notas).</summary>
    public Resultado EstablecerObservaciones(string? observaciones)
    {
        var texto = Texto(observaciones);
        if (texto is { Length: > LongitudMaximaObservaciones })
        {
            return Resultado.Fallo(Error.Validacion("proveedor.observaciones_largas", $"Las observaciones admiten hasta {LongitudMaximaObservaciones} caracteres."));
        }

        Observaciones = texto;
        return Resultado.Ok();
    }

    /// <summary>
    /// Fija el régimen de IVA de sus compras, el IVA por defecto, el criterio de caja y si queda fuera del 347.
    /// Se llama con el domicilio y el NIF-IVA ya puestos: el intracomunitario pide NIF-IVA y un país de la UE
    /// distinto de España; la importación, un proveedor de fuera de la UE o de Canarias, Ceuta o Melilla; el
    /// REAGP y el criterio de caja, un proveedor español.
    /// </summary>
    public Resultado EstablecerFiscal(RegimenIvaProveedor regimenIva, string? codigoIvaDefecto, bool criterioCaja, bool excluirModelo347)
    {
        if (!Enum.IsDefined(regimenIva))
        {
            return Resultado.Fallo(Error.Validacion("proveedor.regimen_iva_invalido",
                "El régimen de IVA no es válido: general, intracomunitario, importación, exento, inversión del sujeto pasivo o agricultura (REAGP)."));
        }

        var pais = PaisesUe.Normalizar(Direccion.Pais);
        var espanol = (pais.Length == 0 || pais == "ES") && !PaisesUe.FueraDelTerritorioIva(pais, Direccion.CodigoPostal);
        if (regimenIva == RegimenIvaProveedor.Intracomunitario)
        {
            var paisOperador = pais.Length > 0 ? pais : PaisesUe.Normalizar(NifIva is { Length: >= 2 } n ? n[..2] : null);
            if (NifIva is null || paisOperador == "ES" || !PaisesUe.Contiene(paisOperador))
            {
                return Resultado.Fallo(Error.Validacion("proveedor.regimen_intracomunitario",
                    "La compra intracomunitaria requiere que el proveedor tenga NIF-IVA y esté en otro país de la UE."));
            }
        }

        if (regimenIva == RegimenIvaProveedor.Importacion && !PaisesUe.FueraDelTerritorioIva(pais, Direccion.CodigoPostal))
        {
            return Resultado.Fallo(Error.Validacion("proveedor.regimen_importacion",
                "La importación es para proveedores de fuera de la UE o de Canarias, Ceuta o Melilla: revisa el país o el código postal."));
        }

        if (regimenIva == RegimenIvaProveedor.Agricultura && !espanol)
        {
            return Resultado.Fallo(Error.Validacion("proveedor.regimen_agricultura",
                "El régimen especial de la agricultura (REAGP) es para agricultores, ganaderos o pescadores de la península o Baleares."));
        }

        if (criterioCaja && (!espanol || regimenIva != RegimenIvaProveedor.General))
        {
            return Resultado.Fallo(Error.Validacion("proveedor.criterio_caja",
                "El criterio de caja es un régimen del IVA español: solo es válido para proveedores de la península o Baleares en régimen general."));
        }

        var codigo = NormalizarCodigoIva(codigoIvaDefecto);
        if (codigo is not null && (codigo.Length > LongitudMaximaCodigoIva || !codigo.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-' or '.')))
        {
            return Resultado.Fallo(Error.Validacion("proveedor.iva_defecto_invalido",
                $"«{codigoIvaDefecto!.Trim()}» no es un código de tipo de IVA (p. ej. IVA21, IVA10, IVA4)."));
        }

        RegimenIva = regimenIva;
        CodigoIvaDefecto = codigo;
        CriterioCaja = criterioCaja;
        ExcluirModelo347 = excluirModelo347;
        return Resultado.Ok();
    }

    /// <summary>Código de tipo de IVA en mayúsculas y sin espacios (vacío = null).</summary>
    public static string? NormalizarCodigoIva(string? codigo) =>
        string.IsNullOrWhiteSpace(codigo) ? null : codigo.Replace(" ", string.Empty, StringComparison.Ordinal).ToUpperInvariant();

    /// <summary>Establece el tipo/categoría del proveedor (se recorta; vacío = sin tipo).</summary>
    /// <summary>Fija el código de proveedor (dígitos, sin ceros a la izquierda; vacío = sin código).</summary>
    public void EstablecerCodigo(string? codigo) => Codigo = Cliente.NormalizarCodigo(codigo);

    /// <summary>Fija el código ya formateado (autonumerado con relleno) sin volver a normalizarlo.</summary>
    public void EstablecerCodigoExacto(string? codigo)
    {
        var limpio = string.IsNullOrWhiteSpace(codigo) ? null : codigo.Trim();
        Codigo = limpio is not null && limpio.Length > LongitudMaximaCodigo ? limpio[..LongitudMaximaCodigo] : limpio;
    }

    /// <summary>Marca el proveedor como acreedor (cuenta 410) o como proveedor de la actividad (cuenta 400).</summary>
    public void EstablecerEsAcreedor(bool esAcreedor)
    {
        EsAcreedor = esAcreedor;
        if (!esAcreedor)
        {
            TipoAcreedor = null;
        }
    }

    /// <summary>
    /// Fija si es acreedor y de qué tipo. Un proveedor de la actividad no tiene tipo de acreedor: si no es
    /// acreedor, el tipo se descarta. Un tipo que no existe da <c>proveedor.tipo_acreedor_invalido</c> y no
    /// cambia nada.
    /// </summary>
    public Resultado EstablecerAcreedor(bool esAcreedor, TipoAcreedor? tipo)
    {
        if (tipo is { } t && !Enum.IsDefined(t))
        {
            return Resultado.Fallo(Error.Validacion("proveedor.tipo_acreedor_invalido",
                "El tipo de acreedor no es válido: servicios, profesional, arrendador, suministros, transportista, comisionista, aseguradora, financiera o administración."));
        }

        EsAcreedor = esAcreedor;
        TipoAcreedor = esAcreedor ? tipo : null;
        return Resultado.Ok();
    }

    public void EstablecerTipo(string? tipo)
    {
        var limpia = string.IsNullOrWhiteSpace(tipo) ? null : tipo.Trim();
        if (limpia is not null && limpia.Length > LongitudMaximaTipo)
        {
            limpia = limpia[..LongitudMaximaTipo];
        }

        Tipo = limpia;
    }

    /// <summary>Fija la forma de pago habitual del proveedor (null = sin defecto).</summary>
    public void EstablecerFormaPagoDefecto(Guid? formaPagoId) => FormaPagoDefectoId = formaPagoId;

    /// <summary>Fija la clave de retención (vacía = la de por defecto). Rechaza una clave que no existe.</summary>
    public Resultado EstablecerClaveRetencion(string? clave)
    {
        var normalizada = Nucleo.Comun.ClaveRetencion.Normalizar(clave);
        if (normalizada.EsFallo)
        {
            return Resultado.Fallo(normalizada.Error);
        }

        ClaveRetencion = normalizada.Valor;
        return Resultado.Ok();
    }

    /// <summary>
    /// Copia la parte fiscal de la ficha de agricultor con la que está vinculado: régimen (agricultura o general),
    /// impuesto de sus compras, retención y su clave. El criterio de caja solo se conserva en régimen general.
    /// </summary>
    public Resultado AplicarFiscalDeAgricultor(RegimenIvaProveedor regimenIva, string codigoImpuesto, decimal porcentajeIrpf, string? claveRetencion, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        if (porcentajeIrpf is < 0m or > IrpfMaximo)
        {
            return Resultado.Fallo(Error.Validacion("proveedor.irpf_invalido", "El porcentaje de IRPF no es válido."));
        }

        var fiscal = EstablecerFiscal(regimenIva, codigoImpuesto, regimenIva == RegimenIvaProveedor.General && CriterioCaja, ExcluirModelo347);
        if (fiscal.EsFallo)
        {
            return fiscal;
        }

        var clave = EstablecerClaveRetencion(claveRetencion);
        if (clave.EsFallo)
        {
            return clave;
        }

        PorcentajeIrpfDefecto = porcentajeIrpf;
        ActualizadoEn = reloj.AhoraUtc;
        return Resultado.Ok();
    }

    /// <summary>
    /// Pone el <paramref name="domicilio"/> del agricultor al que se le compra con esta ficha si la ficha no tiene
    /// (ni calle ni población): figura en el recibo de compensación y en la autofactura. Un domicilio propio no se toca.
    /// </summary>
    public bool CompletarDomicilioDeAgricultor(Direccion domicilio, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(domicilio);
        ArgumentNullException.ThrowIfNull(reloj);
        if (!string.IsNullOrWhiteSpace(Direccion.Calle) || !string.IsNullOrWhiteSpace(Direccion.Poblacion)
            || (string.IsNullOrWhiteSpace(domicilio.Calle) && string.IsNullOrWhiteSpace(domicilio.Poblacion)))
        {
            return false;
        }

        Direccion = domicilio;
        ActualizadoEn = reloj.AhoraUtc;
        return true;
    }

    /// <summary>Clasifica el proveedor en una actividad de negocio (null o vacío = sin actividad).</summary>
    public void EstablecerActividad(Guid? actividadNegocioId) =>
        ActividadNegocioId = actividadNegocioId is { } a && a != Guid.Empty ? a : null;

    /// <summary>Fija el límite de riesgo del proveedor (null o negativo = sin límite).</summary>
    public void EstablecerLimiteRiesgo(decimal? limite) => LimiteRiesgo = limite is > 0m ? limite : null;

    /// <summary>Fija el nombre comercial (vacío = sin nombre comercial).</summary>
    public void EstablecerNombreComercial(string? nombreComercial)
    {
        var limpio = string.IsNullOrWhiteSpace(nombreComercial) ? null : nombreComercial.Trim();
        NombreComercial = limpio is not null && limpio.Length > LongitudMaximaNombreComercial ? limpio[..LongitudMaximaNombreComercial] : limpio;
    }

    /// <summary>Copia la razón social y el NIF de su identidad (cambiados desde otro rol o desde el sujeto).</summary>
    public void CambiarIdentidad(string nombre, string? nifFiscal, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        if (string.IsNullOrWhiteSpace(nombre))
        {
            return;
        }

        var limpio = nombre.Trim();
        Nombre = limpio.Length > LongitudMaximaNombre ? limpio[..LongitudMaximaNombre] : limpio;
        NifFiscal = string.IsNullOrWhiteSpace(nifFiscal) ? null : nifFiscal.Trim();
        ActualizadoEn = reloj.AhoraUtc;
    }

    /// <summary>Vincula el proveedor a un sujeto (su identidad fiscal). Guid.Empty = desvincular.</summary>
    public void VincularSujeto(Guid? sujetoId) => SujetoId = sujetoId is { } s && s != Guid.Empty ? s : null;

    public static Resultado<Proveedor> Crear(
        Guid grupoId, string? nombre, string? nifFiscal, string? email, Direccion direccion, decimal porcentajeIrpfDefecto, FormaPago formaPago, IReloj reloj, string? nifIva = null)
    {
        ArgumentNullException.ThrowIfNull(direccion);
        ArgumentNullException.ThrowIfNull(reloj);

        var error = Validar(nombre, porcentajeIrpfDefecto);
        if (error is not null)
        {
            return Resultado.Fallo<Proveedor>(error);
        }

        var contacto = ContactoFicha.Revisar(email, direccion, alta: true, null, null, "El email");
        if (contacto.EsFallo)
        {
            return Resultado.Fallo<Proveedor>(contacto.Error);
        }

        var proveedor = new Proveedor(
            Guid.NewGuid(), grupoId, nombre!.Trim(), Normalizar(nifFiscal), contacto.Valor.Email, contacto.Valor.Direccion, porcentajeIrpfDefecto, formaPago, nifIva, reloj.AhoraUtc);
        proveedor.RegistrarEvento(new ProveedorCreado(proveedor.Id, grupoId, reloj.AhoraUtc));
        return Resultado.Ok(proveedor);
    }

    public Resultado Actualizar(string? nombre, string? nifFiscal, string? email, Direccion direccion, decimal porcentajeIrpfDefecto, FormaPago formaPago, IReloj reloj, string? nifIva = null)
    {
        ArgumentNullException.ThrowIfNull(direccion);
        ArgumentNullException.ThrowIfNull(reloj);

        var error = Validar(nombre, porcentajeIrpfDefecto);
        if (error is not null)
        {
            return Resultado.Fallo(error);
        }

        var contacto = ContactoFicha.Revisar(email, direccion, alta: false, Email, Direccion, "El email");
        if (contacto.EsFallo)
        {
            return Resultado.Fallo(contacto.Error);
        }

        Nombre = nombre!.Trim();
        NifFiscal = Normalizar(nifFiscal);
        Email = contacto.Valor.Email;
        Direccion = contacto.Valor.Direccion;
        PorcentajeIrpfDefecto = porcentajeIrpfDefecto;
        FormaPago = formaPago;
        NifIva = NormalizarIva(nifIva);
        ActualizadoEn = reloj.AhoraUtc;
        return Resultado.Ok();
    }

    /// <summary>Da de baja al proveedor: deja de ofrecerse en los documentos nuevos y conserva su histórico.</summary>
    public void Desactivar(IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        if (!Activo)
        {
            return;
        }

        Activo = false;
        FechaBaja = reloj.AhoraUtc;
        ActualizadoEn = reloj.AhoraUtc;
    }

    /// <summary>Vuelve a dar de alta a un proveedor dado de baja.</summary>
    public void Reactivar(IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        Activo = true;
        FechaBaja = null;
        ActualizadoEn = reloj.AhoraUtc;
    }

    private static Error? Validar(string? nombre, decimal irpf)
    {
        if (string.IsNullOrWhiteSpace(nombre))
        {
            return Error.Validacion("proveedor.nombre_vacio", "El nombre del proveedor es obligatorio.");
        }

        if (nombre.Trim().Length > LongitudMaximaNombre)
        {
            return Error.Validacion("proveedor.nombre_largo", "El nombre del proveedor es demasiado largo.");
        }

        if (irpf is < 0 or > IrpfMaximo)
        {
            return Error.Validacion("proveedor.irpf_invalido", "El porcentaje de IRPF no es válido.");
        }

        return null;
    }

    private static string? Normalizar(string? valor) => string.IsNullOrWhiteSpace(valor) ? null : valor.Trim();

    /// <summary>Texto libre: sin espacios sobrantes al principio y al final, con los saltos de línea de Windows unificados.</summary>
    private static string? Texto(string? valor) =>
        string.IsNullOrWhiteSpace(valor) ? null : valor.Replace("\r\n", "\n", StringComparison.Ordinal).Trim();

    private static string? NormalizarIva(string? nifIva) =>
        string.IsNullOrWhiteSpace(nifIva) ? null : nifIva.Replace(" ", string.Empty, StringComparison.Ordinal).ToUpperInvariant();
}
