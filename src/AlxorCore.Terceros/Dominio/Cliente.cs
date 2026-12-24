using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Dominio;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Terceros.Dominio;

/// <summary>Se ha creado un cliente.</summary>
public sealed record ClienteCreado(Guid ClienteId, Guid GrupoId, DateTimeOffset OcurridoEn) : IEventoDominio;

/// <summary>
/// Cliente de una empresa. Guarda los datos fiscales necesarios para facturarle. El identificador
/// fiscal (<see cref="NifFiscal"/>) es opcional y se acepta como texto: un cliente puede ser
/// extranjero y no tener NIF español.
/// </summary>
public sealed class Cliente : RaizAgregadoGrupo<Guid>, IRolDeSujeto
{
    public const int LongitudMaximaNombre = 200;
    public const int LongitudMaximaNombreComercial = 200;
    public const int LongitudMaximaTipo = 80;
    public const int LongitudMaximaDir3 = 20;
    public const int LongitudMaximaCodigo = 12;
    public const decimal IrpfMaximo = 60m;
    public const int LongitudMaximaObservaciones = 2000;
    public const int LongitudMaximaObservacionesDocumentos = 1000;

    /// <summary>Mayor límite de riesgo que se puede guardar (numeric(14,2)).</summary>
    public const decimal LimiteRiesgoMaximo = 999_999_999_999.99m;

    /// <summary>Avales que puede tener a la vez un cliente.</summary>
    public const int MaximoAvales = 20;

    private readonly List<CambioLimiteRiesgo> _historialLimiteRiesgo = new();
    private readonly List<AvalCliente> _avales = new();

    private Cliente(Guid id)
        : base(id, Guid.Empty)
    {
        Nombre = null!;
        Direccion = Direccion.Vacia;
    }

    private Cliente(Guid id, Guid grupoId, string nombre, string? nifFiscal, string? email, Direccion direccion, decimal irpf, bool recargoEquivalencia, string? nifIva, DateTimeOffset ahora)
        : base(id, grupoId)
    {
        Nombre = nombre;
        NifFiscal = nifFiscal;
        Email = email;
        Direccion = direccion;
        PorcentajeIrpfDefecto = irpf;
        RecargoEquivalencia = recargoEquivalencia;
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
    /// Código de cliente (único por grupo). Es la parte significativa de la cuenta contable: con raíz
    /// 430, el código «1» corresponde a la cuenta 43000001. Se autonumera si no se indica y es editable.
    /// </summary>
    public string? Codigo { get; private set; }

    public string? NifFiscal { get; private set; }

    public string? Email { get; private set; }

    public Direccion Direccion { get; private set; }

    /// <summary>Retención de IRPF por defecto (0–60 %). Se prerrellena al facturar.</summary>
    public decimal PorcentajeIrpfDefecto { get; private set; }

    /// <summary>El cliente está en régimen de recargo de equivalencia (minorista): al facturarle se aplica por defecto.</summary>
    public bool RecargoEquivalencia { get; private set; }

    /// <summary>
    /// NIF-IVA intracomunitario (VIES) del cliente: código de país (2 letras) + número, p. ej.
    /// «DE123456789». Su presencia marca al cliente como operador intracomunitario (modelo 349).
    /// </summary>
    public string? NifIva { get; private set; }

    /// <summary>
    /// Tipo o categoría del cliente (p. ej. «Nacional», «Intracomunitario», «Minorista»). Sirve para
    /// elegir la cuenta contable de ingreso mediante reglas de contabilización. Null = sin tipo.
    /// </summary>
    public string? Tipo { get; private set; }

    /// <summary>Forma de pago habitual del cliente (referencia opcional al catálogo de Organización).</summary>
    public Guid? FormaPagoDefectoId { get; private set; }

    /// <summary>
    /// Actividad de negocio (línea/división del grupo) con la que se clasifica el cliente. Segmenta la
    /// información y controla qué usuarios lo ven en Ventas. Null = sin actividad (visible para todos).
    /// </summary>
    public Guid? ActividadNegocioId { get; private set; }

    /// <summary>Límite de riesgo (crédito) concedido al cliente. Null = sin límite. Editable.</summary>
    public decimal? LimiteRiesgo { get; private set; }

    /// <summary>Comercial/agente que atiende al cliente (maestro de comerciales). Null = sin asignar.</summary>
    public Guid? ComercialId { get; private set; }

    /// <summary>Tarifa (lista de precios) asignada al cliente. Null = se le aplica la tarifa por defecto o el catálogo.</summary>
    public Guid? TarifaId { get; private set; }

    /// <summary>Zona/ruta de reparto a la que pertenece el cliente (maestro de zonas de reparto). Null = sin asignar.</summary>
    public Guid? ZonaRepartoId { get; private set; }

    /// <summary>Transportista habitual para las entregas al cliente (maestro de transportistas). Null = sin asignar.</summary>
    public Guid? TransportistaHabitualId { get; private set; }

    /// <summary>El cliente al que se factura lo que se le entrega a este. Null = a él mismo.</summary>
    public Guid? FacturarAId { get; private set; }

    /// <summary>
    /// Sujeto (persona física/jurídica) del que este cliente es un <i>rol</i>. Permite que un mismo NIF
    /// sea a la vez cliente y proveedor sin duplicar su identidad. Null en clientes aún no vinculados.
    /// </summary>
    public Guid? SujetoId { get; private set; }

    public bool Activo { get; private set; }

    /// <summary>Cuándo se dio de baja (null si está de alta): dato de la ficha, no cambia al editar otros campos.</summary>
    public DateTimeOffset? FechaBaja { get; private set; }

    public DateTimeOffset CreadoEn { get; private set; }

    public DateTimeOffset ActualizadoEn { get; private set; }

    /// <summary>
    /// El cliente es una <b>Administración Pública</b>: al facturarle, la factura electrónica
    /// (Facturae) debe remitirse por FACe con los centros administrativos DIR3.
    /// </summary>
    public bool EsAdministracionPublica { get; private set; }

    /// <summary>Código DIR3 de la <b>Oficina Contable</b> (rol fiscal 01) del destinatario AAPP.</summary>
    public string? Dir3OficinaContable { get; private set; }

    /// <summary>Código DIR3 del <b>Órgano Gestor</b> (rol fiscal 02) del destinatario AAPP.</summary>
    public string? Dir3OrganoGestor { get; private set; }

    /// <summary>Código DIR3 de la <b>Unidad Tramitadora</b> (rol fiscal 03) del destinatario AAPP.</summary>
    public string? Dir3UnidadTramitadora { get; private set; }

    /// <summary>
    /// Cliente potencial: se le pueden hacer presupuestos, pero no pedidos, albaranes ni facturas hasta
    /// que se marque como cliente.
    /// </summary>
    public bool EsPotencial { get; private set; }

    /// <summary>Notas internas sobre el cliente (no salen en sus documentos).</summary>
    public string? Observaciones { get; private set; }

    /// <summary>
    /// Texto que llevan sus pedidos y facturas cuando no se escriben otras observaciones (p. ej. «Entregar
    /// en muelle 3», «Indicar su nº de pedido»).
    /// </summary>
    public string? ObservacionesDocumentos { get; private set; }

    /// <summary>Descuento por pronto pago habitual (0–100 %): se aplica en sus facturas si no se indica otro.</summary>
    public decimal DescuentoProntoPago { get; private set; }

    /// <summary>Condición de portes habitual (quién paga el transporte) de sus pedidos y facturas.</summary>
    public CondicionPortes Portes { get; private set; }

    /// <summary>Incoterm 2020 habitual de sus ventas (null = sin indicar).</summary>
    public string? Incoterm { get; private set; }

    /// <summary>
    /// Régimen de IVA de sus ventas. Fuera del general, sus documentos llevan en todas las líneas el tipo
    /// de IVA de la empresa de esa clase (entrega intracomunitaria, exportación, exento o inversión del
    /// sujeto pasivo), sea cual sea el IVA del artículo.
    /// </summary>
    public RegimenIvaCliente RegimenIva { get; private set; }

    /// <summary>Sus operaciones no se declaran en el modelo 347 (p. ej. van en otro modelo o están exentas de declarar).</summary>
    public bool ExcluirModelo347 { get; private set; }

    /// <summary>¿Tiene los tres centros DIR3 necesarios para enviar la Facturae por FACe?</summary>
    public bool CentrosDir3Completos =>
        EsAdministracionPublica
        && !string.IsNullOrWhiteSpace(Dir3OficinaContable)
        && !string.IsNullOrWhiteSpace(Dir3OrganoGestor)
        && !string.IsNullOrWhiteSpace(Dir3UnidadTramitadora);

    /// <summary>Fija el código de cliente (dígitos, sin ceros a la izquierda; vacío = sin código).</summary>
    public void EstablecerCodigo(string? codigo) => Codigo = NormalizarCodigo(codigo);

    /// <summary>
    /// Fija el código ya formateado (p. ej. el autonumerado con relleno de ceros), <b>sin</b> volver a
    /// normalizarlo, de modo que se conserva el relleno a longitud fija. Se recorta al máximo de columna.
    /// </summary>
    public void EstablecerCodigoExacto(string? codigo)
    {
        var limpio = string.IsNullOrWhiteSpace(codigo) ? null : codigo.Trim();
        Codigo = limpio is not null && limpio.Length > LongitudMaximaCodigo ? limpio[..LongitudMaximaCodigo] : limpio;
    }

    /// <summary>
    /// Normaliza un código a su forma canónica: solo dígitos, sin ceros a la izquierda. Devuelve null si
    /// no queda ningún dígito significativo. Así «0001» y «1» son el mismo código.
    /// </summary>
    public static string? NormalizarCodigo(string? codigo)
    {
        if (string.IsNullOrWhiteSpace(codigo))
        {
            return null;
        }

        var digitos = new string(codigo.Where(char.IsDigit).ToArray()).TrimStart('0');
        if (digitos.Length == 0)
        {
            return null;
        }

        return digitos.Length > LongitudMaximaCodigo ? digitos[..LongitudMaximaCodigo] : digitos;
    }

    /// <summary>Establece el tipo/categoría del cliente (se recorta; vacío = sin tipo).</summary>
    public void EstablecerTipo(string? tipo)
    {
        var limpia = string.IsNullOrWhiteSpace(tipo) ? null : tipo.Trim();
        if (limpia is not null && limpia.Length > LongitudMaximaTipo)
        {
            limpia = limpia[..LongitudMaximaTipo];
        }

        Tipo = limpia;
    }

    /// <summary>Fija la forma de pago habitual del cliente (null = sin defecto).</summary>
    public void EstablecerFormaPagoDefecto(Guid? formaPagoId) => FormaPagoDefectoId = formaPagoId;

    /// <summary>Clasifica el cliente en una actividad de negocio (null o vacío = sin actividad).</summary>
    public void EstablecerActividad(Guid? actividadNegocioId) =>
        ActividadNegocioId = actividadNegocioId is { } a && a != Guid.Empty ? a : null;

    /// <summary>Cambios del límite de riesgo, del más antiguo al más reciente.</summary>
    public IReadOnlyList<CambioLimiteRiesgo> HistorialLimiteRiesgo => _historialLimiteRiesgo;

    /// <summary>Avales que respaldan el crédito del cliente.</summary>
    public IReadOnlyList<AvalCliente> Avales => _avales;

    /// <summary>
    /// Cambia el límite de riesgo (null o 0 = sin límite) y deja constancia en el historial con el motivo y
    /// quién lo cambia. Si el límite no cambia, no hace nada. Un límite negativo no se admite.
    /// </summary>
    public Resultado CambiarLimiteRiesgo(decimal? limite, string? motivo, string? usuario, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        if (limite is < 0m)
        {
            return Resultado.Fallo(Error.Validacion("cliente.limite_riesgo_negativo", "El límite de riesgo no puede ser negativo. Déjalo vacío para no poner límite."));
        }

        if (limite > LimiteRiesgoMaximo)
        {
            return Resultado.Fallo(Error.Validacion("cliente.limite_riesgo_excesivo", "El límite de riesgo es demasiado alto."));
        }

        var porque = Texto(motivo);
        if (porque is { Length: > CambioLimiteRiesgo.LongitudMaximaMotivo })
        {
            return Resultado.Fallo(Error.Validacion("cliente.motivo_limite_largo", $"El motivo del cambio de límite es demasiado largo (máximo {CambioLimiteRiesgo.LongitudMaximaMotivo} caracteres)."));
        }

        decimal? nuevo = limite is > 0m ? Redondeo.Dos(limite.Value) : null;
        if (nuevo == LimiteRiesgo)
        {
            return Resultado.Ok();
        }

        _historialLimiteRiesgo.Add(CambioLimiteRiesgo.Crear(reloj.AhoraUtc, LimiteRiesgo, nuevo, porque, usuario));
        LimiteRiesgo = nuevo;
        ActualizadoEn = reloj.AhoraUtc;
        return Resultado.Ok();
    }

    /// <summary>
    /// Sustituye los avales del cliente por los indicados (lista vacía = sin avales). Todo o nada: si uno no
    /// es válido, no cambia ninguno.
    /// </summary>
    public Resultado EstablecerAvales(IReadOnlyList<DatosAval> avales, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(avales);
        ArgumentNullException.ThrowIfNull(reloj);
        if (avales.Count > MaximoAvales)
        {
            return Resultado.Fallo(Error.Validacion("cliente.demasiados_avales", $"Un cliente puede tener como mucho {MaximoAvales} avales."));
        }

        var nuevos = new List<AvalCliente>(avales.Count);
        for (var i = 0; i < avales.Count; i++)
        {
            var aval = AvalCliente.Crear(avales[i], i + 1);
            if (aval.EsFallo)
            {
                return Resultado.Fallo(aval.Error);
            }

            nuevos.Add(aval.Valor);
        }

        _avales.Clear();
        _avales.AddRange(nuevos);
        ActualizadoEn = reloj.AhoraUtc;
        return Resultado.Ok();
    }

    /// <summary>Importe avalado que cubre en <paramref name="fecha"/> (suma de los avales vigentes).</summary>
    public decimal AvalVigente(DateOnly fecha) => _avales.Where(a => a.VigenteEl(fecha)).Sum(a => a.Importe);

    /// <summary>Asigna el comercial/agente que atiende al cliente (Guid.Empty o null = sin asignar).</summary>
    public void EstablecerComercial(Guid? comercialId) => ComercialId = comercialId is { } c && c != Guid.Empty ? c : null;

    /// <summary>Asigna la tarifa (lista de precios) del cliente (Guid.Empty o null = sin asignar).</summary>
    public void EstablecerTarifa(Guid? tarifaId) => TarifaId = tarifaId is { } t && t != Guid.Empty ? t : null;

    /// <summary>Asigna la zona/ruta de reparto del cliente (Guid.Empty o null = sin asignar).</summary>
    public void EstablecerZonaReparto(Guid? zonaRepartoId) => ZonaRepartoId = zonaRepartoId is { } z && z != Guid.Empty ? z : null;

    /// <summary>Asigna el transportista habitual del cliente (Guid.Empty o null = sin asignar).</summary>
    public void EstablecerTransportistaHabitual(Guid? transportistaId) => TransportistaHabitualId = transportistaId is { } t && t != Guid.Empty ? t : null;

    /// <summary>Fija a qué cliente se factura lo que se le entrega (Guid.Empty, null o él mismo = a él).</summary>
    public void EstablecerFacturarA(Guid? clienteId) => FacturarAId = clienteId is { } c && c != Guid.Empty && c != Id ? c : null;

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

    /// <summary>
    /// Condiciones de venta habituales: descuento por pronto pago, portes, Incoterm y el texto para sus
    /// documentos. Las propone cada pedido y factura del cliente si no se indican otras.
    /// </summary>
    public Resultado EstablecerCondicionesVenta(decimal descuentoProntoPago, CondicionPortes portes, string? incoterm, string? observacionesDocumentos)
    {
        if (descuentoProntoPago is < 0m or > 100m)
        {
            return Resultado.Fallo(Error.Validacion("cliente.pronto_pago_invalido", "El descuento por pronto pago va de 0 a 100 %."));
        }

        if (!Enum.IsDefined(portes))
        {
            return Resultado.Fallo(Error.Validacion("cliente.portes_invalidos", "La condición de portes no es válida: sin indicar, pagados o debidos."));
        }

        var codigo = Incoterms.Normalizar(incoterm);
        if (!Incoterms.EsValido(codigo))
        {
            return Resultado.Fallo(Error.Validacion("cliente.incoterm_invalido", $"«{incoterm!.Trim()}» no es un Incoterm 2020: usa {string.Join(", ", Incoterms.Todos.Keys)}."));
        }

        var texto = Texto(observacionesDocumentos);
        if (texto is { Length: > LongitudMaximaObservacionesDocumentos })
        {
            return Resultado.Fallo(Error.Validacion("cliente.observaciones_documentos_largas", $"Las observaciones para sus documentos admiten hasta {LongitudMaximaObservacionesDocumentos} caracteres."));
        }

        DescuentoProntoPago = Math.Round(descuentoProntoPago, 2, MidpointRounding.AwayFromZero);
        Portes = portes;
        Incoterm = codigo;
        ObservacionesDocumentos = texto;
        return Resultado.Ok();
    }

    /// <summary>¿Quiere sus albaranes con precios? Si no, solo llevan las cantidades.</summary>
    public bool AlbaranValorado { get; private set; }

    public void EstablecerAlbaranValorado(bool valorado) => AlbaranValorado = valorado;

    /// <summary>La moneda en la que se le factura (código ISO 4217). Null = en euros.</summary>
    public string? Divisa { get; private set; }

    /// <param name="divisa">Vacía o EUR = en euros.</param>
    public Resultado EstablecerDivisa(string? divisa)
    {
        if (string.IsNullOrWhiteSpace(divisa) || DivisasConocidas.EsEuro(divisa))
        {
            Divisa = null;
            return Resultado.Ok();
        }

        if (DivisasConocidas.Buscar(divisa) is not { } conocida)
        {
            return Resultado.Fallo(Error.Validacion("cliente.divisa", $"No hay ninguna moneda con el código «{divisa.Trim()}»."));
        }

        if (conocida.Decimales != 2)
        {
            return Resultado.Fallo(Error.Validacion("cliente.divisa", $"Todavía no se puede facturar en {conocida.Codigo} ({conocida.Nombre}): es una moneda sin céntimos."));
        }

        Divisa = conocida.Codigo;
        return Resultado.Ok();
    }

    /// <summary>El idioma de los documentos que recibe (ISO 639-1). Null = en español.</summary>
    public string? Idioma { get; private set; }

    /// <param name="idioma">Vacío o «es» = en español.</param>
    public Resultado EstablecerIdioma(string? idioma)
    {
        var leido = Idiomas.Leer(idioma);
        if (leido.EsFallo)
        {
            return Resultado.Fallo(leido.Error);
        }

        Idioma = leido.Valor;
        return Resultado.Ok();
    }

    /// <summary>Cómo quiere los albaranes de sus pedidos.</summary>
    public AgrupacionAlbaran AgrupacionAlbaran { get; private set; }

    public Resultado EstablecerAgrupacionAlbaran(AgrupacionAlbaran agrupacion)
    {
        if (!Enum.IsDefined(agrupacion))
        {
            return Resultado.Fallo(Error.Validacion("cliente.agrupacion_albaran", "Elige cómo quiere los albaranes de sus pedidos: uno por pedido, juntos o le da igual."));
        }

        AgrupacionAlbaran = agrupacion;
        return Resultado.Ok();
    }

    /// <summary>Qué entregas suyas van en la misma factura.</summary>
    public AgrupacionFactura AgrupacionFactura { get; private set; }

    /// <summary>Cada cuánto se le factura lo entregado.</summary>
    public PeriodicidadFactura PeriodicidadFactura { get; private set; }

    public Resultado EstablecerFacturacion(AgrupacionFactura agrupacion, PeriodicidadFactura periodicidad)
    {
        if (!Enum.IsDefined(agrupacion) || !Enum.IsDefined(periodicidad))
        {
            return Resultado.Fallo(Error.Validacion("cliente.facturacion_invalida", "Elige cómo se agrupan sus albaranes al facturar y cada cuánto se le factura."));
        }

        AgrupacionFactura = agrupacion;
        PeriodicidadFactura = periodicidad;
        return Resultado.Ok();
    }

    /// <summary>Notas internas del cliente (vacío = sin notas).</summary>
    public Resultado EstablecerObservaciones(string? observaciones)
    {
        var texto = Texto(observaciones);
        if (texto is { Length: > LongitudMaximaObservaciones })
        {
            return Resultado.Fallo(Error.Validacion("cliente.observaciones_largas", $"Las observaciones admiten hasta {LongitudMaximaObservaciones} caracteres."));
        }

        Observaciones = texto;
        return Resultado.Ok();
    }

    /// <summary>Marca o desmarca al cliente como potencial (aún sin ventas).</summary>
    public void MarcarPotencial(bool esPotencial) => EsPotencial = esPotencial;

    /// <summary>Vincula el cliente a un sujeto (su identidad fiscal). Guid.Empty = desvincular.</summary>
    public void VincularSujeto(Guid? sujetoId) => SujetoId = sujetoId is { } s && s != Guid.Empty ? s : null;

    /// <summary>
    /// Marca al cliente como Administración Pública y fija sus centros administrativos <b>DIR3</b>
    /// (Oficina Contable, Órgano Gestor y Unidad Tramitadora), necesarios para remitir la factura
    /// electrónica (Facturae) a través de FACe. Si no es AAPP, se limpian los códigos.
    /// </summary>
    /// <remarks>
    /// Una AAPP necesita los tres códigos y con formato DIR3 (9 caracteres: una letra y ocho letras o
    /// cifras). Se comprueba al marcarla como AAPP o al cambiar un código: una ficha antigua con los
    /// códigos incompletos se puede seguir editando mientras no se toquen.
    /// </remarks>
    public Resultado EstablecerCentrosDir3(bool esAdministracionPublica, string? oficinaContable, string? organoGestor, string? unidadTramitadora)
    {
        if (!esAdministracionPublica)
        {
            EsAdministracionPublica = false;
            Dir3OficinaContable = null;
            Dir3OrganoGestor = null;
            Dir3UnidadTramitadora = null;
            return Resultado.Ok();
        }

        var oc = NormalizarDir3(oficinaContable);
        var og = NormalizarDir3(organoGestor);
        var ut = NormalizarDir3(unidadTramitadora);
        var cambia = !EsAdministracionPublica || oc != Dir3OficinaContable || og != Dir3OrganoGestor || ut != Dir3UnidadTramitadora;
        if (cambia)
        {
            if (oc is null || og is null || ut is null)
            {
                return Resultado.Fallo(Error.Validacion("cliente.dir3_incompleto",
                    "Una Administración pública necesita sus tres códigos DIR3: oficina contable, órgano gestor y unidad tramitadora."));
            }

            foreach (var (codigo, rol) in new[] { (oc, "oficina contable"), (og, "órgano gestor"), (ut, "unidad tramitadora") })
            {
                if (!EsCodigoDir3(codigo))
                {
                    return Resultado.Fallo(Error.Validacion("cliente.dir3_invalido",
                        $"El código DIR3 de la {rol} «{codigo}» no es válido: son 9 caracteres, una letra y ocho letras o cifras (p. ej. L01280796)."));
                }
            }
        }

        EsAdministracionPublica = true;
        Dir3OficinaContable = oc;
        Dir3OrganoGestor = og;
        Dir3UnidadTramitadora = ut;
        return Resultado.Ok();
    }

    /// <summary>¿Tiene forma de código DIR3? Nueve caracteres: una letra y ocho letras o cifras.</summary>
    public static bool EsCodigoDir3(string? codigo) =>
        codigo is { Length: 9 } c && char.IsAsciiLetterUpper(c[0]) && c.Skip(1).All(ch => char.IsAsciiDigit(ch) || char.IsAsciiLetterUpper(ch));

    /// <summary>
    /// Fija el régimen de IVA de sus ventas y si queda fuera del modelo 347. El régimen intracomunitario
    /// pide NIF-IVA y un país de la UE distinto de España; la exportación, un cliente fuera de la UE o en
    /// Canarias, Ceuta o Melilla. Por eso se llama con el domicilio y el NIF-IVA ya puestos.
    /// </summary>
    public Resultado EstablecerFiscal(RegimenIvaCliente regimenIva, bool excluirModelo347)
    {
        if (!Enum.IsDefined(regimenIva))
        {
            return Resultado.Fallo(Error.Validacion("cliente.regimen_iva_invalido",
                "El régimen de IVA no es válido: general, intracomunitario, exportación, exento o inversión del sujeto pasivo."));
        }

        var pais = PaisesUe.Normalizar(Direccion.Pais);
        if (regimenIva == RegimenIvaCliente.Intracomunitario)
        {
            var paisOperador = pais.Length > 0 ? pais : PaisesUe.Normalizar(NifIva is { Length: >= 2 } n ? n[..2] : null);
            if (NifIva is null || paisOperador == "ES" || !PaisesUe.Contiene(paisOperador))
            {
                return Resultado.Fallo(Error.Validacion("cliente.regimen_intracomunitario",
                    "Para venderle como intracomunitario el cliente necesita NIF-IVA y estar en otro país de la UE."));
            }
        }

        if (regimenIva == RegimenIvaCliente.Exportacion && !PaisesUe.FueraDelTerritorioIva(pais, Direccion.CodigoPostal))
        {
            return Resultado.Fallo(Error.Validacion("cliente.regimen_exportacion",
                "La exportación es para clientes de fuera de la UE o de Canarias, Ceuta o Melilla: revisa el país o el código postal."));
        }

        RegimenIva = regimenIva;
        ExcluirModelo347 = excluirModelo347;
        return Resultado.Ok();
    }

    /// <summary>Es un particular: no actúa como empresario ni profesional.</summary>
    public bool EsParticular { get; private set; }

    /// <summary>Es una persona o entidad vinculada a la empresa (art. 79.Cinco de la Ley del IVA): de un socio, del mismo grupo...</summary>
    public bool EsVinculado { get; private set; }

    /// <summary>Su concurso de acreedores. Null si no está ni ha estado en concurso.</summary>
    public ConcursoCliente? Concurso { get; private set; }

    /// <summary>Lo que hace falta saber de él para recuperar el IVA de lo que no pague.</summary>
    public Resultado EstablecerImpago(bool esParticular, bool esVinculado, ConcursoCliente? concurso)
    {
        if (esParticular && EsAdministracionPublica)
        {
            return Resultado.Fallo(Error.Validacion("cliente.particular", "Una Administración pública no es un particular."));
        }

        if (concurso is not null && concurso != Concurso)
        {
            var revisado = ConcursoCliente.Revisar(concurso);
            if (revisado.EsFallo)
            {
                return Resultado.Fallo(revisado.Error);
            }

            concurso = revisado.Valor;
        }

        EsParticular = esParticular;
        EsVinculado = esVinculado;
        Concurso = concurso;
        return Resultado.Ok();
    }

    /// <summary>Pide que la factura diga el impuesto ya pagado por los envases de plástico que no fabrica la empresa (art. 82.9.b de la Ley 7/2022).</summary>
    public bool InformarPlastico { get; private set; }

    /// <summary>
    /// Por lo que destina a esos envases, lo que le vende el fabricante no lleva el impuesto: usos sanitarios (art. 75.a) o semielaborados y
    /// cierres que no acaban en un envase (art. 75.g). Null = tributa.
    /// </summary>
    public RegimenPlastico? ExencionPlastico { get; private set; }

    /// <summary>Fecha de la declaración con la que acredita ese destino: exime las ventas desde ese día.</summary>
    public DateOnly? DeclaracionPlastico { get; private set; }

    /// <summary>Fija cómo se le trata en el impuesto sobre los envases de plástico no reutilizables.</summary>
    public Resultado EstablecerImpuestoPlastico(bool informar, RegimenPlastico? exencion, DateOnly? declaracion)
    {
        if (exencion is { } e && !ImpuestoPlastico.ValeParaCliente(e))
        {
            return Resultado.Fallo(Error.Validacion("cliente.exencion_plastico",
                "La exención del impuesto del plástico de un cliente es por usos sanitarios (art. 75.a) o por destinarlo a algo que no es un envase (art. 75.g)."));
        }

        if (exencion is not null && declaracion is null)
        {
            return Resultado.Fallo(Error.Validacion("cliente.declaracion_plastico",
                "Para no repercutirle el impuesto del plástico hace falta su declaración previa: indica la fecha."));
        }

        InformarPlastico = informar;
        ExencionPlastico = exencion;
        DeclaracionPlastico = exencion is null ? null : declaracion;
        return Resultado.Ok();
    }

    public static Resultado<Cliente> Crear(
        Guid grupoId,
        string? nombre,
        string? nifFiscal,
        string? email,
        Direccion direccion,
        decimal porcentajeIrpfDefecto,
        IReloj reloj,
        bool recargoEquivalencia = false,
        string? nifIva = null)
    {
        ArgumentNullException.ThrowIfNull(direccion);
        ArgumentNullException.ThrowIfNull(reloj);

        var error = Validar(nombre, porcentajeIrpfDefecto);
        if (error is not null)
        {
            return Resultado.Fallo<Cliente>(error);
        }

        var contacto = ContactoFicha.Revisar(email, direccion, alta: true, null, null, "El email de facturación");
        if (contacto.EsFallo)
        {
            return Resultado.Fallo<Cliente>(contacto.Error);
        }

        var cliente = new Cliente(
            Guid.NewGuid(), grupoId, nombre!.Trim(), Normalizar(nifFiscal), contacto.Valor.Email, contacto.Valor.Direccion, porcentajeIrpfDefecto, recargoEquivalencia, nifIva, reloj.AhoraUtc);
        cliente.RegistrarEvento(new ClienteCreado(cliente.Id, grupoId, reloj.AhoraUtc));
        return Resultado.Ok(cliente);
    }

    public Resultado Actualizar(string? nombre, string? nifFiscal, string? email, Direccion direccion, decimal porcentajeIrpfDefecto, IReloj reloj, bool recargoEquivalencia = false, string? nifIva = null)
    {
        ArgumentNullException.ThrowIfNull(direccion);
        ArgumentNullException.ThrowIfNull(reloj);

        var error = Validar(nombre, porcentajeIrpfDefecto);
        if (error is not null)
        {
            return Resultado.Fallo(error);
        }

        var contacto = ContactoFicha.Revisar(email, direccion, alta: false, Email, Direccion, "El email de facturación");
        if (contacto.EsFallo)
        {
            return Resultado.Fallo(contacto.Error);
        }

        Nombre = nombre!.Trim();
        NifFiscal = Normalizar(nifFiscal);
        Email = contacto.Valor.Email;
        Direccion = contacto.Valor.Direccion;
        PorcentajeIrpfDefecto = porcentajeIrpfDefecto;
        RecargoEquivalencia = recargoEquivalencia;
        NifIva = NormalizarIva(nifIva);
        ActualizadoEn = reloj.AhoraUtc;
        return Resultado.Ok();
    }

    /// <summary>Da de baja al cliente: deja de ofrecerse en los documentos nuevos y conserva su histórico.</summary>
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

    /// <summary>Vuelve a dar de alta a un cliente dado de baja.</summary>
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
            return Error.Validacion("cliente.nombre_vacio", "El nombre del cliente es obligatorio.");
        }

        if (nombre.Trim().Length > LongitudMaximaNombre)
        {
            return Error.Validacion("cliente.nombre_largo", "El nombre del cliente es demasiado largo.");
        }

        if (irpf is < 0 or > IrpfMaximo)
        {
            return Error.Validacion("cliente.irpf_invalido", "El porcentaje de IRPF no es válido.");
        }

        return null;
    }

    private static string? Normalizar(string? valor) => string.IsNullOrWhiteSpace(valor) ? null : valor.Trim();

    /// <summary>Texto libre: sin espacios sobrantes al principio y al final, con los saltos de línea de Windows unificados.</summary>
    private static string? Texto(string? valor) =>
        string.IsNullOrWhiteSpace(valor) ? null : valor.Replace("\r\n", "\n", StringComparison.Ordinal).Trim();

    private static string? NormalizarIva(string? nifIva) =>
        string.IsNullOrWhiteSpace(nifIva) ? null : nifIva.Replace(" ", string.Empty, StringComparison.Ordinal).ToUpperInvariant();

    private static string? NormalizarDir3(string? valor)
    {
        if (string.IsNullOrWhiteSpace(valor))
        {
            return null;
        }

        var limpia = valor.Replace(" ", string.Empty, StringComparison.Ordinal).ToUpperInvariant();
        return limpia.Length > LongitudMaximaDir3 ? limpia[..LongitudMaximaDir3] : limpia;
    }
}
