using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Dominio;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Terceros.Dominio;

/// <summary>Se ha creado un agricultor.</summary>
public sealed record AgricultorCreado(Guid AgricultorId, Guid GrupoId, DateTimeOffset OcurridoEn) : IEventoDominio;

/// <summary>
/// Agricultor (o socio) que entrega mercancía a la empresa para su manipulado y comercialización. Es el
/// origen de la cadena agro-comercial: a él se le <b>recepciona</b> género, se le pagan <b>anticipos</b> y
/// se le <b>liquida</b> el resultado de la venta. Guarda los datos necesarios para pagarle (IRPF
/// agrario; sus cuentas bancarias están en su sujeto) y, cuando es <see cref="EsSocio"/>, su condición y número de socio en la cooperativa/S.A.T.
/// El identificador fiscal es opcional y se acepta como texto.
/// </summary>
public sealed class Agricultor : RaizAgregadoGrupo<Guid>, IRolDeSujeto
{
    public const int LongitudMaximaNombre = 200;
    public const int LongitudMaximaNombreComercial = 200;
    public const int LongitudMaximaCodigo = 12;
    public const int LongitudMaximaNumeroSocio = 20;
    public const int LongitudMaximaCodigoImpuesto = 15;
    public const int LongitudMaximaObservaciones = 2000;
    public const decimal IrpfMaximo = 60m;

    private Agricultor(Guid id)
        : base(id, Guid.Empty)
    {
        Nombre = null!;
        Direccion = Direccion.Vacia;
    }

    private Agricultor(Guid id, Guid grupoId, string nombre, string? nifFiscal, string? email, Direccion direccion, decimal irpf, DateTimeOffset ahora)
        : base(id, grupoId)
    {
        Nombre = nombre;
        NifFiscal = nifFiscal;
        Email = email;
        Direccion = direccion;
        PorcentajeIrpfDefecto = irpf;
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
    /// Código de agricultor (único por grupo). Es la parte significativa de la cuenta contable: con raíz
    /// 400, el código «1» corresponde a la cuenta 40000001. Se autonumera si no se indica y es editable.
    /// </summary>
    public string? Codigo { get; private set; }

    public string? NifFiscal { get; private set; }

    public string? Email { get; private set; }

    public Direccion Direccion { get; private set; }

    /// <summary>Retención de IRPF agrario por defecto (0–60 %). Se prerrellena en anticipos y liquidaciones.</summary>
    public decimal PorcentajeIrpfDefecto { get; private set; }

    /// <summary>¿Es <b>socio</b> de la cooperativa/S.A.T. (frente a un agricultor no socio que solo entrega género)?</summary>
    public bool EsSocio { get; private set; }

    /// <summary>Número de socio en la entidad. Solo tiene sentido cuando <see cref="EsSocio"/>. Opcional.</summary>
    public string? NumeroSocio { get; private set; }

    /// <summary>Fecha de alta como socio/agricultor. Opcional.</summary>
    public DateOnly? FechaAlta { get; private set; }

    /// <summary>
    /// Actividad de negocio (línea/división del grupo) con la que se clasifica el agricultor. Segmenta la
    /// información y controla qué usuarios lo ven. Null = sin actividad (visible para todos).
    /// </summary>
    public Guid? ActividadNegocioId { get; private set; }

    /// <summary>
    /// Sujeto (persona física/jurídica) del que este agricultor es un <i>rol</i>. Permite que un mismo NIF
    /// sea a la vez agricultor y, p. ej., cliente sin duplicar su identidad. Null si aún no está vinculado.
    /// </summary>
    public Guid? SujetoId { get; private set; }

    /// <summary>Régimen de IVA en lo que vende a la empresa: REAGP (compensación) o general (IVA).</summary>
    public RegimenAgricultor Regimen { get; private set; } = RegimenAgricultor.Reagp;

    /// <summary>
    /// Código del catálogo de IVA de la empresa que llevan sus recibos y autofacturas: la compensación del REAGP
    /// (<c>REAGP12</c> agrícola o forestal, <c>REAGP105</c> ganadera o pesquera) o, en régimen general, el IVA de
    /// lo que vende (<c>IVA4</c>, <c>IVA10</c>…).
    /// </summary>
    public string CodigoImpuesto { get; private set; } = FiscalAgricultor.CompensacionAgricola;

    /// <summary>Clave de su retención en el 111/190 (H01…H04). Null = no se le retiene.</summary>
    public string? ClaveRetencion { get; private set; }

    /// <summary>
    /// Fecha del acuerdo por el que la empresa le emite sus facturas (facturación por el destinatario, art. 5
    /// RD 1619/2012). La necesita el agricultor en régimen general; en el REAGP la empresa siempre le expide el recibo.
    /// </summary>
    public DateOnly? AutofacturacionDesde { get; private set; }

    /// <summary>
    /// Ficha de proveedor (del mismo sujeto) con la que se le compra: sus gastos, pedidos y facturas de compra. Su
    /// parte fiscal se lleva desde aquí.
    /// </summary>
    public Guid? ProveedorId { get; private set; }

    /// <summary>Fecha en que dejó de ser socio. Null = sigue siéndolo (o nunca lo fue).</summary>
    public DateOnly? FechaBajaSocio { get; private set; }

    /// <summary>Notas internas de la ficha: no salen en ningún documento.</summary>
    public string? Observaciones { get; private set; }

    public bool Activo { get; private set; }

    /// <summary>Cuándo se dio de baja (null si está de alta).</summary>
    public DateTimeOffset? FechaBaja { get; private set; }

    public DateTimeOffset CreadoEn { get; private set; }

    public DateTimeOffset ActualizadoEn { get; private set; }

    /// <summary>Fija el código de agricultor (dígitos, sin ceros a la izquierda; vacío = sin código).</summary>
    public void EstablecerCodigo(string? codigo) => Codigo = Cliente.NormalizarCodigo(codigo);

    /// <summary>Fija el código ya formateado (autonumerado con relleno) sin volver a normalizarlo.</summary>
    public void EstablecerCodigoExacto(string? codigo)
    {
        var limpio = string.IsNullOrWhiteSpace(codigo) ? null : codigo.Trim();
        Codigo = limpio is not null && limpio.Length > LongitudMaximaCodigo ? limpio[..LongitudMaximaCodigo] : limpio;
    }

    /// <summary>Marca o desmarca la condición de socio y fija (o limpia) su número de socio.</summary>
    public void EstablecerSocio(bool esSocio, string? numeroSocio)
    {
        EsSocio = esSocio;
        if (!esSocio)
        {
            NumeroSocio = null;
            return;
        }

        var limpio = Normalizar(numeroSocio);
        NumeroSocio = limpio is not null && limpio.Length > LongitudMaximaNumeroSocio ? limpio[..LongitudMaximaNumeroSocio] : limpio;
    }

    /// <summary>Fija la fecha de alta del agricultor/socio (null = sin fecha).</summary>
    public void EstablecerFechaAlta(DateOnly? fechaAlta) => FechaAlta = fechaAlta;

    /// <summary>Fija la fecha en que dejó de ser socio: no puede ser anterior a la de alta.</summary>
    public Resultado EstablecerBajaSocio(DateOnly? fechaBajaSocio)
    {
        if (fechaBajaSocio is { } baja && FechaAlta is { } alta && baja < alta)
        {
            return Resultado.Fallo(Error.Validacion("agricultor.baja_socio_anterior",
                $"La baja como socio ({baja:dd/MM/yyyy}) no puede ser anterior a su fecha de alta ({alta:dd/MM/yyyy})."));
        }

        FechaBajaSocio = fechaBajaSocio;
        return Resultado.Ok();
    }

    /// <summary>
    /// Fija su parte fiscal. El REAGP no admite sociedades mercantiles, cooperativas ni SAT, y es de la península o
    /// Baleares. Sin impuesto se propone el del régimen (o se conserva el que tiene si el régimen no cambia). Con
    /// retención y sin clave, se declara como actividad agrícola o ganadera (H01).
    /// </summary>
    public Resultado EstablecerFiscal(RegimenAgricultor regimen, string? codigoImpuesto, string? claveRetencion, DateOnly? autofacturacionDesde)
    {
        if (!Enum.IsDefined(regimen))
        {
            return Resultado.Fallo(Error.Validacion("agricultor.regimen_invalido", "El régimen del agricultor es «Reagp» o «General»."));
        }

        if (regimen == RegimenAgricultor.Reagp)
        {
            if (FiscalAgricultor.ExcluidoDelReagp(NifFiscal))
            {
                return Resultado.Fallo(Error.Validacion("agricultor.reagp_excluido",
                    "Las sociedades mercantiles, las cooperativas y las SAT no pueden estar en el REAGP: indica el régimen general para el agricultor."));
            }

            var pais = PaisesUe.Normalizar(Direccion.Pais);
            if ((pais.Length > 0 && pais != "ES") || PaisesUe.FueraDelTerritorioIva(pais, Direccion.CodigoPostal))
            {
                return Resultado.Fallo(Error.Validacion("agricultor.reagp_territorio",
                    "El REAGP con compensación es para agricultores, ganaderos o pescadores de la península o Baleares."));
            }
        }

        var codigo = string.IsNullOrWhiteSpace(codigoImpuesto)
            ? (regimen == Regimen && !string.IsNullOrEmpty(CodigoImpuesto) ? CodigoImpuesto : FiscalAgricultor.ImpuestoPropuesto(regimen))
            : codigoImpuesto.Replace(" ", string.Empty, StringComparison.Ordinal).ToUpperInvariant();
        if (codigo.Length > LongitudMaximaCodigoImpuesto || !codigo.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-' or '.'))
        {
            return Resultado.Fallo(Error.Validacion("agricultor.impuesto_invalido",
                $"«{codigoImpuesto!.Trim()}» no es un código de tipo de IVA (p. ej. REAGP12, REAGP105, IVA4)."));
        }

        string? clave = null;
        if (!string.IsNullOrWhiteSpace(claveRetencion))
        {
            var leida = Nucleo.Comun.ClaveRetencion.PorCodigoClave(claveRetencion);
            if (leida.EsFallo || !FiscalAgricultor.EsClaveAgraria(leida.Valor))
            {
                return Resultado.Fallo(Error.Validacion("agricultor.clave_retencion",
                    "La retención de un agricultor se declara con clave H: H01 (agrícola o ganadera), H02 (porcino y avicultura), H03 (forestal) o H04 (módulos)."));
            }

            clave = leida.Valor.Codigo;
        }
        else if (PorcentajeIrpfDefecto > 0m)
        {
            clave = Nucleo.Comun.ClaveRetencion.AgricolaGanadera.Codigo;
        }

        Regimen = regimen;
        CodigoImpuesto = codigo;
        ClaveRetencion = clave;
        AutofacturacionDesde = autofacturacionDesde;
        return Resultado.Ok();
    }

    /// <summary>Notas internas (hasta 2.000 caracteres; vacío = sin notas).</summary>
    public Resultado EstablecerObservaciones(string? observaciones)
    {
        var texto = string.IsNullOrWhiteSpace(observaciones) ? null : observaciones.Trim();
        if (texto is { Length: > LongitudMaximaObservaciones })
        {
            return Resultado.Fallo(Error.Validacion("agricultor.observaciones_largas", $"Las notas admiten hasta {LongitudMaximaObservaciones} caracteres."));
        }

        Observaciones = texto;
        return Resultado.Ok();
    }

    /// <summary>Le asigna la ficha de proveedor con la que se le compra (null = ninguna).</summary>
    public void VincularProveedor(Guid? proveedorId) => ProveedorId = proveedorId is { } p && p != Guid.Empty ? p : null;

    /// <summary>Régimen de IVA que lleva su ficha de proveedor: agricultura (REAGP) o general.</summary>
    public RegimenIvaProveedor RegimenDeCompra => Regimen == RegimenAgricultor.Reagp ? RegimenIvaProveedor.Agricultura : RegimenIvaProveedor.General;

    /// <summary>Clasifica el agricultor en una actividad de negocio (null o vacío = sin actividad).</summary>
    public void EstablecerActividad(Guid? actividadNegocioId) =>
        ActividadNegocioId = actividadNegocioId is { } a && a != Guid.Empty ? a : null;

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

    /// <summary>Vincula el agricultor a un sujeto (su identidad fiscal). Guid.Empty = desvincular.</summary>
    public void VincularSujeto(Guid? sujetoId) => SujetoId = sujetoId is { } s && s != Guid.Empty ? s : null;

    public static Resultado<Agricultor> Crear(
        Guid grupoId,
        string? nombre,
        string? nifFiscal,
        string? email,
        Direccion direccion,
        decimal porcentajeIrpfDefecto,
        IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(direccion);
        ArgumentNullException.ThrowIfNull(reloj);

        var error = Validar(nombre, porcentajeIrpfDefecto);
        if (error is not null)
        {
            return Resultado.Fallo<Agricultor>(error);
        }

        var contacto = ContactoFicha.Revisar(email, direccion, alta: true, null, null, "El email");
        if (contacto.EsFallo)
        {
            return Resultado.Fallo<Agricultor>(contacto.Error);
        }

        var agricultor = new Agricultor(
            Guid.NewGuid(), grupoId, nombre!.Trim(), Normalizar(nifFiscal), contacto.Valor.Email, contacto.Valor.Direccion, porcentajeIrpfDefecto, reloj.AhoraUtc);
        agricultor.RegistrarEvento(new AgricultorCreado(agricultor.Id, grupoId, reloj.AhoraUtc));
        return Resultado.Ok(agricultor);
    }

    public Resultado Actualizar(string? nombre, string? nifFiscal, string? email, Direccion direccion, decimal porcentajeIrpfDefecto, IReloj reloj)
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
        ActualizadoEn = reloj.AhoraUtc;
        return Resultado.Ok();
    }

    /// <summary>Da de baja al agricultor: deja de ofrecerse en los documentos nuevos y conserva su histórico.</summary>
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

    /// <summary>Vuelve a dar de alta a un agricultor dado de baja.</summary>
    public void Reactivar(IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        if (Activo)
        {
            return;
        }

        Activo = true;
        FechaBaja = null;
        ActualizadoEn = reloj.AhoraUtc;
    }

    private static Error? Validar(string? nombre, decimal irpf)
    {
        if (string.IsNullOrWhiteSpace(nombre))
        {
            return Error.Validacion("agricultor.nombre_vacio", "El nombre del agricultor es obligatorio.");
        }

        if (nombre.Trim().Length > LongitudMaximaNombre)
        {
            return Error.Validacion("agricultor.nombre_largo", "El nombre del agricultor es demasiado largo.");
        }

        if (irpf is < 0 or > IrpfMaximo)
        {
            return Error.Validacion("agricultor.irpf_invalido", "El porcentaje de IRPF no es válido.");
        }

        return null;
    }

    private static string? Normalizar(string? valor) => string.IsNullOrWhiteSpace(valor) ? null : valor.Trim();
}
