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

    /// <summary>IBAN del proveedor para pagarle por transferencia/confirming. Opcional.</summary>
    public string? Iban { get; private set; }

    /// <summary>
    /// Sujeto (persona física/jurídica) del que este proveedor es un <i>rol</i>. Permite que un mismo
    /// NIF sea a la vez proveedor y cliente sin duplicar su identidad. Null si aún no está vinculado.
    /// </summary>
    public Guid? SujetoId { get; private set; }

    public bool Activo { get; private set; }

    public DateTimeOffset CreadoEn { get; private set; }

    public DateTimeOffset ActualizadoEn { get; private set; }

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
    public void EstablecerEsAcreedor(bool esAcreedor) => EsAcreedor = esAcreedor;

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

    /// <summary>Clasifica el proveedor en una actividad de negocio (null o vacío = sin actividad).</summary>
    public void EstablecerActividad(Guid? actividadNegocioId) =>
        ActividadNegocioId = actividadNegocioId is { } a && a != Guid.Empty ? a : null;

    /// <summary>Fija el límite de riesgo del proveedor (null o negativo = sin límite).</summary>
    public void EstablecerLimiteRiesgo(decimal? limite) => LimiteRiesgo = limite is > 0m ? limite : null;

    /// <summary>Fija el IBAN del proveedor (se normaliza; vacío = sin IBAN).</summary>
    public void EstablecerIban(string? iban) =>
        Iban = string.IsNullOrWhiteSpace(iban) ? null : iban.Replace(" ", string.Empty, StringComparison.Ordinal).ToUpperInvariant();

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

    public void Desactivar(IReloj reloj)
    {
        Activo = false;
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

    private static string? NormalizarIva(string? nifIva) =>
        string.IsNullOrWhiteSpace(nifIva) ? null : nifIva.Replace(" ", string.Empty, StringComparison.Ordinal).ToUpperInvariant();
}
