using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Dominio;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Terceros.Dominio;

/// <summary>Clase de transportista: cómo se mueve la mercancía y quién factura los portes.</summary>
public enum TipoTransportista
{
    /// <summary>Agencia de transporte o paquetería (recoge y entrega con sus medios).</summary>
    Agencia = 1,

    /// <summary>Empresa o autónomo de transporte por carretera (camión completo o grupaje).</summary>
    Carretera = 2,

    /// <summary>Medios propios de la empresa (transporte privado complementario): nadie le factura portes.</summary>
    Propio = 3,
}

/// <summary>Clase de vehículo de un transportista.</summary>
public enum TipoVehiculo
{
    Furgoneta = 1,

    /// <summary>Camión rígido (caja y cabina en un mismo chasis).</summary>
    Rigido = 2,

    /// <summary>Cabeza tractora (arrastra un semirremolque).</summary>
    Tractora = 3,

    Semirremolque = 4,

    Remolque = 5,
}

/// <summary>Nombres y reglas de las clases de vehículo.</summary>
public static class TiposVehiculo
{
    /// <summary>Nombre de la clase tal como se imprime («Cabeza tractora», «Camión rígido»…).</summary>
    public static string Nombre(TipoVehiculo tipo) => tipo switch
    {
        TipoVehiculo.Furgoneta => "Furgoneta",
        TipoVehiculo.Rigido => "Camión rígido",
        TipoVehiculo.Tractora => "Cabeza tractora",
        TipoVehiculo.Semirremolque => "Semirremolque",
        TipoVehiculo.Remolque => "Remolque",
        _ => tipo.ToString(),
    };

    /// <summary>Semirremolque o remolque: no lleva motor, va enganchado a otro vehículo.</summary>
    public static bool EsRemolque(TipoVehiculo tipo) => tipo is TipoVehiculo.Semirremolque or TipoVehiculo.Remolque;

    /// <summary>Clase, marca y modelo, y si es frigorífico: «Cabeza tractora · Volvo FH 500 · frigorífico».</summary>
    public static string Describir(VehiculoTransportista v)
    {
        ArgumentNullException.ThrowIfNull(v);
        var partes = new List<string> { Nombre(v.Tipo) };
        if (!string.IsNullOrWhiteSpace(v.MarcaModelo))
        {
            partes.Add(v.MarcaModelo!);
        }

        // «frigorífico» una sola vez, aunque ya venga en la marca y el modelo («Lamberet SR2 frigorífico»).
        if (v.Refrigerado && v.MarcaModelo?.Contains("frigor", StringComparison.OrdinalIgnoreCase) != true)
        {
            partes.Add("frigorífico");
        }

        return string.Join(" · ", partes);
    }
}

/// <summary>Datos de la ficha de un transportista (todo menos el código, los vehículos y los conductores).</summary>
public sealed record DatosFichaTransportista(
    string? Nombre,
    string? NifFiscal,
    TipoTransportista Tipo,
    string? Telefono,
    string? Email,
    Direccion Direccion,
    string? Autorizacion,
    Guid? ProveedorId,
    string? Observaciones);

/// <summary>Vehículo tal como llega de la ficha (con su id si ya existía).</summary>
public sealed record DatosVehiculo(Guid? Id, string? Matricula, TipoVehiculo Tipo, string? MarcaModelo, int? TaraKg, int? MmaKg, bool Refrigerado, bool Activo, bool EquipoAdr = false);

/// <summary>Conductor tal como llega de la ficha (con su id si ya existía).</summary>
public sealed record DatosConductor(Guid? Id, string? Nombre, string? Documento, string? Telefono, string? Permiso, bool Activo, DateOnly? AdrHasta = null);

/// <summary>Vehículo (camión, tractora, remolque…) de un transportista, para la carta de porte.</summary>
public sealed class VehiculoTransportista
{
    public const int LongitudMaximaMatricula = 12;
    public const int LongitudMaximaMarcaModelo = 80;
    public const int PesoMaximoKg = 100_000;

    private VehiculoTransportista()
    {
        Matricula = null!;
    }

    internal VehiculoTransportista(Guid id)
    {
        Id = id;
        Matricula = null!;
    }

    public Guid Id { get; private set; }

    /// <summary>Matrícula normalizada: mayúsculas, sin espacios ni guiones (1234BCD, R1234BCD).</summary>
    public string Matricula { get; private set; }

    public TipoVehiculo Tipo { get; private set; }

    public string? MarcaModelo { get; private set; }

    /// <summary>Tara (peso en vacío) en kg.</summary>
    public int? TaraKg { get; private set; }

    /// <summary>Masa máxima autorizada en kg.</summary>
    public int? MmaKg { get; private set; }

    /// <summary>Caja frigorífica o isoterma (producto fresco).</summary>
    public bool Refrigerado { get; private set; }

    /// <summary>Lleva lo que pide el ADR para mercancías peligrosas: paneles naranja, extintores y equipo de emergencia.</summary>
    public bool EquipoAdr { get; private set; }

    public bool Activo { get; private set; }

    /// <summary>Carga útil (MMA menos tara) si se conocen las dos.</summary>
    public int? CargaUtilKg => TaraKg is { } t && MmaKg is { } m ? m - t : null;

    /// <summary>Matrícula sin espacios, guiones ni puntos, en mayúsculas; null si queda vacía.</summary>
    public static string? NormalizarMatricula(string? matricula)
    {
        if (string.IsNullOrWhiteSpace(matricula))
        {
            return null;
        }

        var limpia = new string(matricula.Where(char.IsLetterOrDigit).Select(char.ToUpperInvariant).ToArray());
        return limpia.Length == 0 ? null : limpia;
    }

    internal void Fijar(string matricula, DatosVehiculo d, string? marcaModelo)
    {
        Matricula = matricula;
        Tipo = d.Tipo;
        MarcaModelo = marcaModelo;
        TaraKg = d.TaraKg;
        MmaKg = d.MmaKg;
        Refrigerado = d.Refrigerado;
        EquipoAdr = d.EquipoAdr;
        Activo = d.Activo;
    }
}

/// <summary>Conductor de un transportista, para la carta de porte.</summary>
public sealed class ConductorTransportista
{
    public const int LongitudMaximaNombre = 120;
    public const int LongitudMaximaDocumento = 20;
    public const int LongitudMaximaTelefono = 30;
    public const int LongitudMaximaPermiso = 20;

    private ConductorTransportista()
    {
        Nombre = null!;
    }

    internal ConductorTransportista(Guid id)
    {
        Id = id;
        Nombre = null!;
    }

    public Guid Id { get; private set; }

    public string Nombre { get; private set; }

    /// <summary>DNI, NIE o pasaporte (los españoles se validan).</summary>
    public string? Documento { get; private set; }

    public string? Telefono { get; private set; }

    /// <summary>Permiso de conducir (C, C+E…) o certificados (CAP).</summary>
    public string? Permiso { get; private set; }

    /// <summary>Último día en que vale su certificado de formación ADR (mercancías peligrosas). Null = no tiene.</summary>
    public DateOnly? AdrHasta { get; private set; }

    public bool Activo { get; private set; }

    internal void Fijar(string nombre, string? documento, string? telefono, string? permiso, DateOnly? adrHasta, bool activo)
    {
        Nombre = nombre;
        Documento = documento;
        Telefono = telefono;
        Permiso = permiso;
        AdrHasta = adrHasta;
        Activo = activo;
    }
}

/// <summary>
/// <b>Transportista</b> (agencia, empresa de transporte o medios propios) del grupo. Es un rol de un <see cref="Sujeto"/>:
/// su NIF, teléfonos, emails y direcciones son los del sujeto, como en clientes y proveedores. Reparte la mercancía de
/// los albaranes, pedidos, facturas y cartas de porte; puede ser el habitual de clientes y proveedores y cubrir rutas de
/// reparto. Los portes los factura su ficha de acreedor. Lleva sus vehículos y conductores para la carta de porte.
/// </summary>
public sealed class Transportista : RaizAgregadoGrupo<Guid>, IRolDeSujeto
{
    public const int LongitudMaximaNombre = 150;
    public const int LongitudMaximaCodigo = 20;
    public const int LongitudMaximaNif = 25;
    public const int LongitudMaximaTelefono = 30;
    public const int LongitudMaximaEmail = 254;
    public const int LongitudMaximaAutorizacion = 30;
    public const int LongitudMaximaObservaciones = 2000;
    public const int MaximoVehiculos = 200;
    public const int MaximoConductores = 200;

    private readonly List<VehiculoTransportista> _vehiculos = [];
    private readonly List<ConductorTransportista> _conductores = [];

    private Transportista(Guid id)
        : base(id, Guid.Empty)
    {
        Nombre = null!;
        Direccion = Direccion.Vacia;
    }

    private Transportista(Guid id, Guid grupoId, DateTimeOffset ahora)
        : base(id, grupoId)
    {
        Nombre = null!;
        Direccion = Direccion.Vacia;
        Tipo = TipoTransportista.Carretera;
        Activo = true;
        CreadoEn = ahora;
        ActualizadoEn = ahora;
    }

    /// <summary>Código del transportista: el que se le dé (p. ej. «SEUR») o el correlativo siguiente.</summary>
    public string? Codigo { get; private set; }

    /// <summary>Razón social (la del sujeto).</summary>
    public string Nombre { get; private set; }

    /// <summary>NIF (el del sujeto).</summary>
    public string? NifFiscal { get; private set; }

    /// <summary>Sujeto del que es rol (su identidad, contacto y direcciones).</summary>
    public Guid? SujetoId { get; private set; }

    public TipoTransportista Tipo { get; private set; }

    /// <summary>Teléfono de tráfico: al que se llama para encargar un transporte.</summary>
    public string? Telefono { get; private set; }

    /// <summary>Email de tráfico: al que se envían los encargos y las cartas de porte.</summary>
    public string? Email { get; private set; }

    /// <summary>Domicilio del transportista.</summary>
    public Direccion Direccion { get; private set; }

    /// <summary>Autorización de transporte (tarjeta MDP/MDL o licencia comunitaria).</summary>
    public string? Autorizacion { get; private set; }

    /// <summary>Ficha de acreedor que factura sus portes (no la tiene el transporte con medios propios).</summary>
    public Guid? ProveedorId { get; private set; }

    public string? Observaciones { get; private set; }

    public bool Activo { get; private set; }

    public DateTimeOffset? FechaBaja { get; private set; }

    public DateTimeOffset CreadoEn { get; private set; }

    public DateTimeOffset ActualizadoEn { get; private set; }

    public IReadOnlyList<VehiculoTransportista> Vehiculos => _vehiculos;

    public IReadOnlyList<ConductorTransportista> Conductores => _conductores;

    public static Resultado<Transportista> Crear(Guid grupoId, DatosFichaTransportista datos, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        var transportista = new Transportista(Guid.NewGuid(), grupoId, reloj.AhoraUtc);
        var r = transportista.Actualizar(datos, reloj);
        return r.EsFallo ? Resultado.Fallo<Transportista>(r.Error) : Resultado.Ok(transportista);
    }

    /// <summary>Fija los datos de la ficha. Si alguno no es válido no cambia nada.</summary>
    public Resultado Actualizar(DatosFichaTransportista datos, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(datos);
        ArgumentNullException.ThrowIfNull(reloj);

        if (string.IsNullOrWhiteSpace(datos.Nombre))
        {
            return Fallo("nombre_vacio", "El transportista necesita un nombre.");
        }

        if (datos.Nombre.Trim().Length > LongitudMaximaNombre)
        {
            return Fallo("nombre_largo", $"El nombre del transportista no puede pasar de {LongitudMaximaNombre} caracteres.");
        }

        if (!Enum.IsDefined(datos.Tipo))
        {
            return Fallo("tipo_invalido", "El transportista es una agencia, una empresa de transporte por carretera o medios propios.");
        }

        var proveedor = datos.ProveedorId is { } p && p != Guid.Empty ? p : (Guid?)null;
        if (proveedor is not null && datos.Tipo == TipoTransportista.Propio)
        {
            return Fallo("acreedor_propio", "Con medios propios nadie factura los portes: quita la ficha de acreedor o cambia la clase.");
        }

        // El NIF se guarda compacto (sin espacios, guiones ni puntos), como el identificador de su sujeto.
        var nif = Nif.Compactar(datos.NifFiscal) is { Length: > 0 } compacto ? compacto : null;
        if (nif is { Length: > LongitudMaximaNif })
        {
            return Fallo("nif_largo", "El NIF es demasiado largo.");
        }

        var telefono = Texto(datos.Telefono);
        if (telefono is { Length: > LongitudMaximaTelefono })
        {
            return Fallo("telefono_largo", $"El teléfono de tráfico no puede pasar de {LongitudMaximaTelefono} caracteres.");
        }

        var email = Texto(datos.Email);
        if (email is not null && (email.Length > LongitudMaximaEmail || !email.Contains('@', StringComparison.Ordinal)))
        {
            return Fallo("email_invalido", $"El email de tráfico «{email}» no es válido.");
        }

        var autorizacion = Texto(datos.Autorizacion)?.ToUpperInvariant();
        if (autorizacion is { Length: > LongitudMaximaAutorizacion })
        {
            return Fallo("autorizacion_larga", $"La autorización de transporte no puede pasar de {LongitudMaximaAutorizacion} caracteres.");
        }

        var observaciones = Texto(datos.Observaciones);
        if (observaciones is { Length: > LongitudMaximaObservaciones })
        {
            return Fallo("observaciones_largas", $"Las observaciones no pueden pasar de {LongitudMaximaObservaciones} caracteres.");
        }

        Nombre = datos.Nombre.Trim();
        NifFiscal = nif;
        Tipo = datos.Tipo;
        Telefono = telefono;
        Email = email;
        Direccion = datos.Direccion ?? Direccion.Vacia;
        Autorizacion = autorizacion;
        ProveedorId = proveedor;
        Observaciones = observaciones;
        ActualizadoEn = reloj.AhoraUtc;
        return Resultado.Ok();
    }

    /// <summary>Fija el código (ya normalizado y comprobado que no se repite).</summary>
    public void EstablecerCodigo(string? codigo) => Codigo = NormalizarCodigo(codigo);

    /// <summary>Código en mayúsculas, sin espacios a los lados y recortado al máximo; null si queda vacío.</summary>
    public static string? NormalizarCodigo(string? codigo)
    {
        var limpio = Texto(codigo)?.ToUpperInvariant();
        return limpio is { Length: > LongitudMaximaCodigo } ? limpio[..LongitudMaximaCodigo] : limpio;
    }

    /// <summary>
    /// Sustituye los vehículos: los que llegan con el id de uno que ya tenía lo actualizan, los demás son nuevos y los
    /// que no llegan se quitan. Cada uno con su matrícula (sin repetir), clase y pesos coherentes. Si alguno no es
    /// válido no cambia nada.
    /// </summary>
    public Resultado EstablecerVehiculos(IReadOnlyList<DatosVehiculo>? vehiculos, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        var lista = vehiculos ?? [];
        if (lista.Count > MaximoVehiculos)
        {
            return Fallo("demasiados_vehiculos", $"Un transportista puede tener como mucho {MaximoVehiculos} vehículos.");
        }

        var matriculas = new HashSet<string>(StringComparer.Ordinal);
        var revisados = new List<(DatosVehiculo Datos, string Matricula, string? MarcaModelo)>();
        for (var i = 0; i < lista.Count; i++)
        {
            var v = lista[i];
            var matricula = VehiculoTransportista.NormalizarMatricula(v.Matricula);
            if (matricula is null)
            {
                return Fallo("vehiculo_sin_matricula", $"Vehículo {i + 1}: indica la matrícula.");
            }

            if (matricula.Length is < 4 or > VehiculoTransportista.LongitudMaximaMatricula || !matricula.Any(char.IsDigit))
            {
                return Fallo("matricula_invalida", $"Vehículo {i + 1}: la matrícula «{v.Matricula?.Trim()}» no es válida.");
            }

            if (!matriculas.Add(matricula))
            {
                return Fallo("matricula_repetida", $"Vehículo {i + 1}: la matrícula {matricula} ya está en otro vehículo.");
            }

            if (!Enum.IsDefined(v.Tipo))
            {
                return Fallo("vehiculo_tipo_invalido", $"Vehículo {matricula}: la clase de vehículo no es válida.");
            }

            if (v.TaraKg is < 0 or > VehiculoTransportista.PesoMaximoKg || v.MmaKg is < 0 or > VehiculoTransportista.PesoMaximoKg)
            {
                return Fallo("vehiculo_peso_invalido", $"Vehículo {matricula}: la tara y la MMA van de 0 a 100.000 kg.");
            }

            if (v.TaraKg is { } tara && v.MmaKg is { } mma && mma < tara)
            {
                return Fallo("vehiculo_mma_menor", $"Vehículo {matricula}: la MMA ({mma} kg) no puede ser menor que la tara ({tara} kg).");
            }

            var marca = Texto(v.MarcaModelo);
            if (marca is { Length: > VehiculoTransportista.LongitudMaximaMarcaModelo })
            {
                return Fallo("vehiculo_marca_larga", $"Vehículo {matricula}: la marca y el modelo no pueden pasar de {VehiculoTransportista.LongitudMaximaMarcaModelo} caracteres.");
            }

            revisados.Add((v, matricula, marca));
        }

        var anteriores = _vehiculos.ToDictionary(x => x.Id);
        var nuevos = new List<VehiculoTransportista>();
        foreach (var (datos, matricula, marca) in revisados)
        {
            var vehiculo = datos.Id is { } id && anteriores.Remove(id, out var existente) ? existente : new VehiculoTransportista(Guid.NewGuid());
            vehiculo.Fijar(matricula, datos, marca);
            nuevos.Add(vehiculo);
        }

        _vehiculos.Clear();
        _vehiculos.AddRange(nuevos);
        ActualizadoEn = reloj.AhoraUtc;
        return Resultado.Ok();
    }

    /// <summary>
    /// Sustituye los conductores, como <see cref="EstablecerVehiculos"/>. Un DNI o NIE español se valida; otro documento
    /// (pasaporte) se guarda tal cual. No puede haber dos con el mismo documento.
    /// </summary>
    public Resultado EstablecerConductores(IReadOnlyList<DatosConductor>? conductores, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        var lista = conductores ?? [];
        if (lista.Count > MaximoConductores)
        {
            return Fallo("demasiados_conductores", $"Un transportista puede tener como mucho {MaximoConductores} conductores.");
        }

        var documentos = new HashSet<string>(StringComparer.Ordinal);
        var revisados = new List<(DatosConductor Datos, string Nombre, string? Documento, string? Telefono, string? Permiso)>();
        for (var i = 0; i < lista.Count; i++)
        {
            var c = lista[i];
            var nombre = Texto(c.Nombre);
            if (nombre is null)
            {
                return Fallo("conductor_sin_nombre", $"Conductor {i + 1}: indica el nombre y apellidos.");
            }

            if (nombre.Length > ConductorTransportista.LongitudMaximaNombre)
            {
                return Fallo("conductor_nombre_largo", $"Conductor {i + 1}: el nombre no puede pasar de {ConductorTransportista.LongitudMaximaNombre} caracteres.");
            }

            var documento = DocumentoConductor(c.Documento);
            if (documento is { Length: > ConductorTransportista.LongitudMaximaDocumento })
            {
                return Fallo("conductor_documento_largo", $"Conductor {nombre}: el documento es demasiado largo.");
            }

            if (documento is not null && PareceNifEspanol(documento) && Nif.Clasificar(documento) is null)
            {
                return Fallo("conductor_documento_invalido", $"Conductor {nombre}: el DNI o NIE «{documento}» no es válido (revisa la letra).");
            }

            if (documento is not null && !documentos.Add(documento))
            {
                return Fallo("conductor_repetido", $"Conductor {nombre}: el documento {documento} ya está en otro conductor.");
            }

            var telefono = Texto(c.Telefono);
            if (telefono is { Length: > ConductorTransportista.LongitudMaximaTelefono })
            {
                return Fallo("conductor_telefono_largo", $"Conductor {nombre}: el teléfono es demasiado largo.");
            }

            var permiso = Texto(c.Permiso)?.ToUpperInvariant();
            if (permiso is { Length: > ConductorTransportista.LongitudMaximaPermiso })
            {
                return Fallo("conductor_permiso_largo", $"Conductor {nombre}: el permiso no puede pasar de {ConductorTransportista.LongitudMaximaPermiso} caracteres.");
            }

            revisados.Add((c, nombre, documento, telefono, permiso));
        }

        var anteriores = _conductores.ToDictionary(x => x.Id);
        var nuevos = new List<ConductorTransportista>();
        foreach (var (datos, nombre, documento, telefono, permiso) in revisados)
        {
            var conductor = datos.Id is { } id && anteriores.Remove(id, out var existente) ? existente : new ConductorTransportista(Guid.NewGuid());
            conductor.Fijar(nombre, documento, telefono, permiso, datos.AdrHasta, datos.Activo);
            nuevos.Add(conductor);
        }

        _conductores.Clear();
        _conductores.AddRange(nuevos);
        ActualizadoEn = reloj.AhoraUtc;
        return Resultado.Ok();
    }

    /// <summary>Da de baja al transportista: deja de ofrecerse y de proponerse en los documentos nuevos y conserva su histórico.</summary>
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

    /// <summary>Vuelve a dar de alta a un transportista dado de baja.</summary>
    public void Reactivar(IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        Activo = true;
        FechaBaja = null;
        ActualizadoEn = reloj.AhoraUtc;
    }

    public void CambiarIdentidad(string nombre, string? nifFiscal, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        if (string.IsNullOrWhiteSpace(nombre))
        {
            return;
        }

        var limpio = nombre.Trim();
        Nombre = limpio.Length > LongitudMaximaNombre ? limpio[..LongitudMaximaNombre] : limpio;
        var nif = Texto(nifFiscal)?.ToUpperInvariant();
        NifFiscal = nif is { Length: > LongitudMaximaNif } ? nif[..LongitudMaximaNif] : nif;
        ActualizadoEn = reloj.AhoraUtc;
    }

    public void VincularSujeto(Guid? sujetoId) => SujetoId = sujetoId is { } s && s != Guid.Empty ? s : null;

    /// <summary>Documento del conductor: un NIF español se compacta (sin espacios ni guiones); otro, en mayúsculas.</summary>
    private static string? DocumentoConductor(string? documento)
    {
        var limpio = Texto(documento)?.ToUpperInvariant();
        if (limpio is null)
        {
            return null;
        }

        var compacto = Nif.Compactar(limpio);
        return PareceNifEspanol(compacto) ? compacto : limpio;
    }

    // DNI (8 cifras y letra) o NIE/NIF especial (X, Y, Z, K, L o M, 7 cifras y letra).
    private static bool PareceNifEspanol(string valor) =>
        valor.Length == 9 && char.IsLetter(valor[8]) && valor[1..8].All(char.IsDigit)
        && (char.IsDigit(valor[0]) || "XYZKLM".Contains(valor[0], StringComparison.Ordinal));

    private static Resultado Fallo(string codigo, string mensaje) => Resultado.Fallo(Error.Validacion("transportista." + codigo, mensaje));

    private static string? Texto(string? valor) => string.IsNullOrWhiteSpace(valor) ? null : valor.Trim();
}
