using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Dominio;
using AlxorCore.Nucleo.Resultados;

namespace AlxorCore.Inventario.Dominio;

/// <summary>Qué es un almacén.</summary>
public enum TipoAlmacen
{
    /// <summary>Un local de la empresa.</summary>
    Propio = 1,

    /// <summary>Mercancía de la empresa en casa de otro: un cliente que la tiene en depósito, un operador logístico, un maquilador.</summary>
    Deposito = 2,

    /// <summary>Un vehículo: el camión de reparto, la furgoneta de un comercial o de un técnico.</summary>
    Movil = 3,

    /// <summary>Lo que ha salido de un almacén y no ha llegado a otro. No es de donde se sirve ni a donde se recibe.</summary>
    Transito = 4,
}

/// <summary>Los datos de la ficha de un almacén.</summary>
/// <param name="Codigo">Único en el grupo.</param>
public sealed record DatosAlmacen(string? Codigo, string? Nombre)
{
    public TipoAlmacen Tipo { get; init; } = TipoAlmacen.Propio;

    /// <summary>En un depósito, el cliente que tiene la mercancía.</summary>
    public Guid? ClienteId { get; init; }

    /// <summary>En un depósito, el proveedor que la tiene: operador logístico, maquilador…</summary>
    public Guid? ProveedorId { get; init; }

    /// <summary>En un almacén móvil, la matrícula del vehículo.</summary>
    public string? Matricula { get; init; }

    /// <summary>Si de lo que hay en él se sirve a los clientes. Un taller o un almacén de suministros, no.</summary>
    public bool SirveVentas { get; init; } = true;

    public Direccion? Direccion { get; init; }

    /// <summary>Quién lo lleva.</summary>
    public string? Responsable { get; init; }

    public string? Telefono { get; init; }

    public string? Email { get; init; }

    /// <summary>Cuándo se carga y se descarga: «L-V 8:00-14:00».</summary>
    public string? Horario { get; init; }

    /// <summary>Dónde se deja lo que entra de un artículo sin ubicación habitual en este almacén.</summary>
    public Guid? UbicacionEntradaId { get; init; }

    /// <summary>A qué centro de coste va lo que se consume de él, si el artículo no tiene el suyo.</summary>
    public Guid? CentroCosteId { get; init; }

    /// <summary>A qué cuenta del grupo 3 van sus existencias al regularizarlas. Vacía = a la de cada artículo.</summary>
    public string? CuentaExistencias { get; init; }

    public string? Observaciones { get; init; }
}

/// <summary>
/// Un almacén. Puede ser <b>privado</b> de su empresa o <b>compartido</b> con todo el grupo (holding):
/// un mismo almacén físico que operan varias empresas del grupo. El stock (existencias y movimientos)
/// sigue perteneciendo a cada empresa, de modo que cada sociedad ve y valora el suyo dentro del almacén.
/// </summary>
public sealed class Almacen : RaizAgregadoEmpresaCompartible<Guid>
{
    public const int LongitudMaximaCodigo = 20;
    public const int LongitudMaximaNombre = 120;
    public const int LongitudMaximaMatricula = 15;
    public const int LongitudMaximaResponsable = 120;
    public const int LongitudMaximaHorario = 120;
    public const int LongitudMaximaObservaciones = 1000;
    public const int LongitudMaximaMotivo = 200;
    public const int LongitudMaximaCuenta = 12;

    private Almacen(Guid id) : base(id, Guid.Empty, Guid.Empty, false) { Codigo = null!; Nombre = null!; }

    private Almacen(Guid id, Guid empresaId, Guid grupoId, string codigo, string nombre, bool esCompartido)
        : base(id, empresaId, grupoId, esCompartido)
    {
        Codigo = codigo;
        Nombre = nombre;
        Activo = true;
    }

    public string Codigo { get; private set; }

    public string Nombre { get; private set; }

    public TipoAlmacen Tipo { get; private set; } = TipoAlmacen.Propio;

    public Guid? ClienteId { get; private set; }

    public Guid? ProveedorId { get; private set; }

    public string? Matricula { get; private set; }

    public bool SirveVentas { get; private set; } = true;

    public Direccion Direccion { get; private set; } = Direccion.Vacia;

    public string? Responsable { get; private set; }

    public string? Telefono { get; private set; }

    public string? Email { get; private set; }

    public string? Horario { get; private set; }

    public Guid? UbicacionEntradaId { get; private set; }

    public Guid? CentroCosteId { get; private set; }

    /// <summary>La cuenta de sus existencias, solo en la empresa del almacén. Null = la de cada artículo.</summary>
    public string? CuentaExistencias { get; private set; }

    public string? Observaciones { get; private set; }

    public bool Activo { get; private set; }

    /// <summary>
    /// Bloqueado (un recuento, una obra, una inspección): no entra nada, y lo que hay ni se sirve ni se reserva ni se gasta en
    /// fabricaciones. A mano se puede sacar, traspasar o recontar.
    /// </summary>
    public bool Bloqueado { get; private set; }

    public string? MotivoBloqueo { get; private set; }

    public DateOnly? BloqueadoDesde { get; private set; }

    /// <summary>¿Puede ser el almacén por defecto de una empresa? Ahí va lo que no dice almacén.</summary>
    public bool PuedeSerPrincipal => Activo && !Bloqueado && Tipo != TipoAlmacen.Transito;

    /// <summary>¿Se sirve de él a los clientes? El de tránsito nunca: la mercancía está de camino.</summary>
    public bool ParaVentas => SirveVentas && Tipo != TipoAlmacen.Transito;

    public static Resultado<Almacen> Crear(Guid empresaId, Guid grupoId, string? codigo, string? nombre, bool esCompartido = false) =>
        Crear(empresaId, grupoId, new DatosAlmacen(codigo, nombre), esCompartido);

    public static Resultado<Almacen> Crear(Guid empresaId, Guid grupoId, DatosAlmacen datos, bool esCompartido = false)
    {
        var almacen = new Almacen(Guid.NewGuid(), empresaId, grupoId, string.Empty, string.Empty, esCompartido);
        var datosPuestos = almacen.Actualizar(datos);
        return datosPuestos.EsFallo ? Resultado.Fallo<Almacen>(datosPuestos.Error) : Resultado.Ok(almacen);
    }

    /// <summary>Pone los datos de la ficha. Si algo no vale no cambia nada.</summary>
    public Resultado Actualizar(DatosAlmacen datos)
    {
        ArgumentNullException.ThrowIfNull(datos);
        if (string.IsNullOrWhiteSpace(datos.Codigo))
        {
            return Fallo("almacen.codigo_vacio", "El código del almacén es obligatorio.");
        }

        if (string.IsNullOrWhiteSpace(datos.Nombre))
        {
            return Fallo("almacen.nombre_vacio", "El nombre del almacén es obligatorio.");
        }

        if ((Largo("El código", datos.Codigo, LongitudMaximaCodigo) ?? Largo("El nombre", datos.Nombre, LongitudMaximaNombre)
            ?? Largo("El responsable", datos.Responsable, LongitudMaximaResponsable) ?? Largo("La matrícula", datos.Matricula, LongitudMaximaMatricula)
            ?? Largo("El horario", datos.Horario, LongitudMaximaHorario) ?? Largo("Las observaciones", datos.Observaciones, LongitudMaximaObservaciones)) is { } largo)
        {
            return Resultado.Fallo(largo);
        }

        if (!Enum.IsDefined(datos.Tipo))
        {
            return Fallo("almacen.tipo_invalido", "El tipo de almacén no existe.");
        }

        if (datos is { ClienteId: not null, ProveedorId: not null } && datos.Tipo == TipoAlmacen.Deposito)
        {
            return Fallo("almacen.dos_depositarios", "El depósito lo tiene un cliente o un proveedor, no los dos.");
        }

        var d = datos.Direccion ?? Direccion.Vacia;
        var direccion = Direccion.Crear(d.Calle, d.CodigoPostal, d.Poblacion, d.Provincia, d.Pais);
        if ((Largo("La calle", direccion.Calle, 200) ?? Largo("El código postal", direccion.CodigoPostal, 10) ?? Largo("La población", direccion.Poblacion, 120)
            ?? Largo("La provincia", direccion.Provincia, 120) ?? Largo("El país, con su código de dos letras,", direccion.Pais, 2)) is { } larga)
        {
            return Resultado.Fallo(larga);
        }

        var revisada = direccion.Completar(direccion.CambiaCodigoPostal(Direccion));
        if (revisada.EsFallo)
        {
            return Resultado.Fallo(revisada.Error);
        }

        // Lo que no se ha tocado se respeta aunque hoy no se admitiera.
        var telefono = Revisado(datos.Telefono, Telefono, t => Nucleo.Comun.Telefono.Revisar(t));
        if (telefono.EsFallo)
        {
            return Resultado.Fallo(telefono.Error);
        }

        var email = Revisado(datos.Email, Email, e => CorreoElectronico.Revisar(e));
        if (email.EsFallo)
        {
            return Resultado.Fallo(email.Error);
        }

        var cuenta = Texto(datos.CuentaExistencias);
        if (cuenta is not null && (cuenta.Length > LongitudMaximaCuenta || !CuentasExistencias.Es(cuenta)))
        {
            return Fallo("almacen.cuenta_existencias", $"La cuenta {cuenta} no puede ser de existencias. Selecciona una del grupo 3 (300, 310, 350…).");
        }

        Codigo = datos.Codigo.Trim();
        Nombre = datos.Nombre.Trim();
        Tipo = datos.Tipo;
        ClienteId = datos.Tipo == TipoAlmacen.Deposito ? SiHay(datos.ClienteId) : null;
        ProveedorId = datos.Tipo == TipoAlmacen.Deposito ? SiHay(datos.ProveedorId) : null;
        Matricula = datos.Tipo == TipoAlmacen.Movil ? Texto(datos.Matricula)?.ToUpperInvariant() : null;
        SirveVentas = datos.SirveVentas && datos.Tipo != TipoAlmacen.Transito;
        Direccion = revisada.Valor;
        Responsable = Texto(datos.Responsable);
        Telefono = telefono.Valor;
        Email = email.Valor;
        Horario = Texto(datos.Horario);
        UbicacionEntradaId = SiHay(datos.UbicacionEntradaId);
        CentroCosteId = SiHay(datos.CentroCosteId);
        CuentaExistencias = cuenta;
        Observaciones = Texto(datos.Observaciones);
        return Resultado.Ok();
    }

    /// <summary>Comparte el almacén con todo el grupo (lo hace visible/usable por las empresas hermanas).</summary>
    public void Compartir() => EsCompartido = true;

    /// <summary>Deja de compartir el almacén: vuelve a ser privado de su empresa propietaria.</summary>
    public void DejarDeCompartir() => EsCompartido = false;

    public void Desactivar() => Activo = false;

    public void Activar() => Activo = true;

    /// <summary>Lo bloquea desde ese día. El motivo es obligatorio: es lo que ve quien intenta usarlo.</summary>
    public Resultado Bloquear(string? motivo, DateOnly dia)
    {
        if (string.IsNullOrWhiteSpace(motivo))
        {
            return Fallo("almacen.motivo_vacio", "Indica el motivo del bloqueo, que se muestra al intentar usarlo.");
        }

        if (Largo("El motivo", motivo, LongitudMaximaMotivo) is { } largo)
        {
            return Resultado.Fallo(largo);
        }

        BloqueadoDesde = Bloqueado ? BloqueadoDesde : dia;
        Bloqueado = true;
        MotivoBloqueo = motivo.Trim();
        return Resultado.Ok();
    }

    public void Desbloquear()
    {
        Bloqueado = false;
        MotivoBloqueo = null;
        BloqueadoDesde = null;
    }

    /// <summary>Se ha eliminado la ubicación en la que se dejaba lo que entra.</summary>
    public void QuitarUbicacionEntrada() => UbicacionEntradaId = null;

    internal static Error? Largo(string que, string? texto, int maximo) =>
        texto?.Trim().Length > maximo ? Error.Validacion("almacen.texto_largo", $"{que} no puede superar {maximo} caracteres.") : null;

    internal static string? Texto(string? texto) => string.IsNullOrWhiteSpace(texto) ? null : texto.Trim();

    private static Resultado<string?> Revisado(string? nuevo, string? actual, Func<string?, Resultado<string?>> revisar) =>
        string.Equals(Texto(nuevo), actual, StringComparison.Ordinal) ? Resultado.Ok(actual) : revisar(nuevo);

    private static Guid? SiHay(Guid? id) => id == Guid.Empty ? null : id;

    private static Resultado Fallo(string codigo, string mensaje) => Resultado.Fallo(Error.Validacion(codigo, mensaje));
}

/// <summary>
/// El almacén principal de una empresa: adonde va lo que no dice almacén (recepciones, movimientos desde la ficha del artículo,
/// ventas). Es de la empresa y no del almacén, porque una empresa puede tener como principal el que comparte otra del grupo.
/// </summary>
public sealed class AlmacenPrincipal : RaizAgregadoEmpresa<Guid>
{
    private AlmacenPrincipal() : base(Guid.Empty, Guid.Empty) { }

    public AlmacenPrincipal(Guid empresaId, Guid almacenId) : base(Guid.NewGuid(), empresaId) => AlmacenId = almacenId;

    public Guid AlmacenId { get; private set; }

    public void Cambiar(Guid almacenId) => AlmacenId = almacenId;
}
