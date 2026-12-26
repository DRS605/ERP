using AlxorCore.Contabilidad.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Contabilidad.Aplicacion;

// --------------------------------------------------------------------------------------------
//  DTOs
// --------------------------------------------------------------------------------------------

public sealed record CuentaDto(Guid Id, string Codigo, string Nombre, int Grupo)
{
    public static CuentaDto Desde(Cuenta c) => new(c.Id, c.Codigo, c.Nombre, c.Grupo);
}

public sealed record ApunteDto(Guid Id, string CuentaCodigo, string? Concepto, decimal Debe, decimal Haber,
    bool Punteado, string? PunteoReferencia);

public sealed record AsientoDto(Guid Id, int Ejercicio, int Numero, DateOnly Fecha, string Concepto,
    string Origen, decimal Total, IReadOnlyList<ApunteDto> Apuntes)
{
    public static AsientoDto Desde(Asiento a) => new(a.Id, a.Ejercicio, a.Numero, a.Fecha, a.Concepto,
        a.Origen, a.TotalDebe, a.Apuntes.Select(p => new ApunteDto(p.Id, p.CuentaCodigo, p.Concepto, p.Debe, p.Haber, p.Punteado, p.PunteoReferencia)).ToList());
}

/// <summary>Línea del libro mayor de una cuenta (incluye el estado de punteo del apunte).</summary>
public sealed record LineaMayorDto(Guid ApunteId, DateOnly Fecha, int Numero, string Concepto, decimal Debe, decimal Haber,
    decimal SaldoAcumulado, bool Punteado, string? PunteoReferencia);

/// <summary>Fila del balance de sumas y saldos.</summary>
public sealed record SaldoCuentaDto(string CuentaCodigo, string CuentaNombre, decimal SumaDebe, decimal SumaHaber, decimal SaldoDeudor, decimal SaldoAcreedor);

/// <summary>Saldo agregado de una cuenta (suma de debe/haber), calculado en la base de datos.</summary>
public sealed record SaldoCuentaAgregado(string CuentaCodigo, decimal Debe, decimal Haber);

// --------------------------------------------------------------------------------------------
//  Puertos
// --------------------------------------------------------------------------------------------

public interface IRepositorioCuentas
{
    Task<IReadOnlyList<CuentaDto>> ListarAsync(Guid empresaId, CancellationToken ct = default);

    void Agregar(Cuenta cuenta);

    /// <summary>Espera a que nadie más esté creando cuentas de la empresa, y las siguientes esperan a que esta guarde.</summary>
    Task BloquearAsync(Guid empresaId, CancellationToken ct = default);

    Task<IReadOnlySet<string>> CodigosExistentesAsync(Guid empresaId, CancellationToken ct = default);

    /// <summary>Subcuenta individual enlazada a un tercero (con seguimiento para poder mutarla). Null si no tiene.</summary>
    Task<Cuenta?> ObtenerPorTerceroAsync(Guid empresaId, Guid terceroId, CancellationToken ct = default);

    /// <summary>Cuenta por su código (con seguimiento). Null si no existe.</summary>
    Task<Cuenta?> ObtenerPorCodigoAsync(Guid empresaId, string codigo, CancellationToken ct = default);

    /// <summary>Subcuentas individuales de un tipo de tercero: tercero_id → código de cuenta.</summary>
    Task<IReadOnlyDictionary<Guid, string>> SubcuentasPorTipoAsync(Guid empresaId, string tipoTercero, CancellationToken ct = default);
}

public interface IRepositorioAsientos
{
    void Agregar(Asiento asiento);

    /// <summary>El asiento con sus apuntes (para construir su contrasiento al anular el documento de origen).</summary>
    Task<Asiento?> ObtenerAsync(Guid id, CancellationToken ct = default);

    Task<int> SiguienteNumeroAsync(Guid empresaId, int ejercicio, CancellationToken ct = default);

    Task<IReadOnlyList<AsientoDto>> DiarioAsync(Guid empresaId, int ejercicio, CancellationToken ct = default);

    Task<IReadOnlyList<AsientoDto>> AsientosDeCuentaAsync(Guid empresaId, int ejercicio, string cuentaCodigo, CancellationToken ct = default);

    Task<IReadOnlyList<AsientoDto>> TodosAsync(Guid empresaId, int ejercicio, CancellationToken ct = default);

    /// <summary>
    /// Saldo (debe/haber) agregado por cuenta del ejercicio, calculado con <c>GROUP BY</c> en la base de
    /// datos: la memoria depende del número de cuentas, no del número de apuntes (escala a grandes volúmenes).
    /// </summary>
    Task<IReadOnlyList<SaldoCuentaAgregado>> SaldosAgregadosAsync(Guid empresaId, int ejercicio, CancellationToken ct = default);

    /// <summary>
    /// Saldo a una fecha de las cuentas que empiezan por el prefijo. Parte de la última apertura (la del cierre anterior o la
    /// de saldos iniciales) y, si no hay ninguna, de todo el diario; el asiento de cierre de su propio ejercicio no cuenta.
    /// </summary>
    Task<IReadOnlyList<SaldoCuentaAgregado>> SaldosAFechaAsync(Guid empresaId, DateOnly fecha, string prefijo, CancellationToken ct = default);

    /// <summary>¿El ejercicio tiene algún asiento de cierre? (para saber si está cerrado sin cargarlos todos).</summary>
    Task<bool> TieneCierreAsync(Guid empresaId, int ejercicio, CancellationToken ct = default);

    /// <summary>Carga (con seguimiento) los asientos que contienen alguno de estos apuntes, para puntearlos.</summary>
    Task<IReadOnlyList<Asiento>> ConApuntesAsync(Guid empresaId, IReadOnlyCollection<Guid> apunteIds, CancellationToken ct = default);

    /// <summary>Números de asiento usados en el ejercicio (orden ascendente), para detectar huecos.</summary>
    Task<IReadOnlyList<int>> NumerosAsync(Guid empresaId, int ejercicio, CancellationToken ct = default);
}

public interface IRepositorioConfigContabilidad
{
    Task<ConfiguracionContabilidad?> ObtenerAsync(Guid empresaId, CancellationToken ct = default);

    void Agregar(ConfiguracionContabilidad config);
}

public interface IUnidadDeTrabajoContabilidad : IUnidadDeTrabajo;

/// <summary>
/// Guarda de integridad de periodos: rechaza cualquier asiento cuya fecha caiga en un periodo
/// contable cerrado (ver <see cref="ConfiguracionContabilidad.FechaBloqueo"/>). Lo consultan todos los
/// casos de uso que asientan por fecha elegida por el usuario. El cierre de ejercicio NO pasa por aquí:
/// sus asientos de regularización y cierre se registran a 31/12 aunque el periodo esté bloqueado.
/// </summary>
internal static class GuardaPeriodo
{
    public static async Task<Resultado> VerificarAsync(Guid empresaId, DateOnly fecha, IRepositorioConfigContabilidad config, CancellationToken ct)
    {
        var cfg = await config.ObtenerAsync(empresaId, ct).ConfigureAwait(false);
        if (cfg is not null && !cfg.PermiteAsientoEn(fecha))
        {
            return Resultado.Fallo(Error.Conflicto(
                "periodo.bloqueado",
                $"El periodo contable está cerrado hasta el {cfg.FechaBloqueo:dd/MM/yyyy}; no admite asientos con fecha {fecha:dd/MM/yyyy}. Reabre el periodo en Ajustes de contabilidad si necesitas rectificar."));
        }

        return Resultado.Ok();
    }
}

// --------------------------------------------------------------------------------------------
//  Plan contable básico (subconjunto común del PGC)
// --------------------------------------------------------------------------------------------

/// <summary>Cuentas por defecto y subconjunto del PGC que se siembra por empresa.</summary>
public static class PlanBasico
{
    public const string CuentaCompras = "629";      // Otros servicios (gasto genérico de proveedor)
    public const string CuentaIvaSoportado = "472"; // H.P. IVA soportado
    public const string CuentaRetencion = "4751";   // H.P. acreedora por retenciones (compras)
    public const string CuentaProveedores = "400";  // Proveedores
    public const string CuentaProveedoresPendienteRecibir = "4009"; // Proveedores, facturas pendientes de recibir (albarán de compra contabilizado)
    public const string CuentaAcreedores = "410";    // Acreedores por prestaciones de servicios
    public const string CuentaVentas = "705";        // Prestaciones de servicios (ingreso genérico)
    public const string CuentaClientes = "430";      // Clientes
    public const string CuentaIvaRepercutido = "477"; // H.P. IVA repercutido
    public const string CuentaRecargoRepercutido = "4771"; // H.P. IVA repercutido, recargo de equivalencia
    public const string CuentaIgicSoportado = "4727"; // H.P. IGIC soportado (Canarias)
    public const string CuentaIgicRepercutido = "4777"; // H.P. IGIC repercutido (Canarias)
    public const string CuentaRetencionVenta = "473"; // H.P. retenciones y pagos a cuenta (ventas)
    public const string CuentaClientesPendienteFacturar = "4309"; // Clientes, facturas pendientes de formalizar (albarán contabilizado)
    public const string CuentaTrabajadores = "465";   // Remuneraciones pendientes de pago (raíz de trabajadores)

    public const string CuentaDevolucionImpuestos = "4709"; // Hacienda Pública, deudora por devolución de impuestos
    public const string CuentaComprasEnvases = "602"; // Donde va el impuesto de los envases comprados si su artículo no dice otra
    public const string CuentaOtrosTributos = "631";
    public const string CuentaSuplidos = "555"; // Lo pagado por cuenta de un cliente, hasta que se le pide
    public const string CuentaAduana = "4756"; // Lo liquidado en la aduana que paga la empresa
    public const string NombreAduana = "H.P. acreedora por importaciones";
    public const string CuentaImpuestoPlastico = "4755"; // Impuesto repercutido de los envases de plástico, pendiente de ingresar
    public const string NombreImpuestoPlastico = "H.P. acreedora por impuesto sobre los envases de plástico";

    /// <summary>Cuenta de resultado del ejercicio (regularización de gastos e ingresos en el cierre).</summary>
    public const string CuentaResultado = "129";

    public static readonly IReadOnlyList<(string Codigo, string Nombre)> Cuentas = new[]
    {
        ("129", "Resultado del ejercicio"),
        ("430", "Clientes"),
        ("4309", "Clientes, facturas pendientes de formalizar"),
        ("400", "Proveedores"),
        ("4009", "Proveedores, facturas pendientes de recibir"),
        ("410", "Acreedores por prestaciones de servicios"),
        ("472", "H.P. IVA soportado"),
        ("473", "H.P. retenciones y pagos a cuenta"),
        ("477", "H.P. IVA repercutido"),
        ("4771", "H.P. IVA repercutido, recargo de equivalencia"),
        ("475", "H.P. acreedora por conceptos fiscales"),
        ("4751", "H.P. acreedora por retenciones practicadas"),
        ("465", "Remuneraciones pendientes de pago"),
        (CuentaSuplidos, "Partidas pendientes de aplicación"),
        ("570", "Caja"),
        ("572", "Bancos"),
        ("600", "Compras de mercaderías"),
        ("621", "Arrendamientos y cánones"),
        ("622", "Reparaciones y conservación"),
        ("623", "Servicios de profesionales independientes"),
        ("628", "Suministros"),
        ("629", "Otros servicios"),
        ("700", "Ventas de mercaderías"),
        ("705", "Prestaciones de servicios"),

        // Inmovilizado material (activo no corriente) y sus cuentas asociadas.
        ("211", "Construcciones"),
        ("213", "Maquinaria"),
        ("216", "Mobiliario"),
        ("217", "Equipos para procesos de información"),
        ("218", "Elementos de transporte"),
        ("280", "Amortización acumulada del inmovilizado intangible"),
        ("281", "Amortización acumulada del inmovilizado material"),
        ("680", "Amortización del inmovilizado intangible"),
        ("681", "Amortización del inmovilizado material"),
        ("671", "Pérdidas procedentes del inmovilizado material"),
        ("771", "Beneficios procedentes del inmovilizado material"),

        // Impuesto sobre beneficios diferido (diferencias temporarias).
        ("4740", "Activos por diferencias temporarias deducibles"),
        ("479", "Pasivos por diferencias temporarias imponibles"),
        ("6301", "Impuesto diferido"),
    };
}

// --------------------------------------------------------------------------------------------
//  Casos de uso: plan de cuentas y modo
// --------------------------------------------------------------------------------------------

/// <summary>Lista el plan de cuentas de la empresa; lo siembra si aún no existe.</summary>
public sealed class ListarCuentas
{
    private readonly IRepositorioCuentas _cuentas;
    private readonly IUnidadDeTrabajoContabilidad _unidad;

    public ListarCuentas(IRepositorioCuentas cuentas, IUnidadDeTrabajoContabilidad unidad)
    {
        _cuentas = cuentas;
        _unidad = unidad;
    }

    public async Task<IReadOnlyList<CuentaDto>> EjecutarAsync(Guid empresaId, CancellationToken ct = default)
    {
        var creadas = await SembradorPlan.AsegurarAsync(empresaId, _cuentas, ct).ConfigureAwait(false);
        if (creadas > 0)
        {
            await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        }

        return await _cuentas.ListarAsync(empresaId, ct).ConfigureAwait(false);
    }
}

/// <summary>Siembra el plan básico si faltan cuentas.</summary>
internal static class SembradorPlan
{
    public static async Task<int> AsegurarAsync(Guid empresaId, IRepositorioCuentas cuentas, CancellationToken ct)
    {
        var existentes = await cuentas.CodigosExistentesAsync(empresaId, ct).ConfigureAwait(false);
        if (PlanBasico.Cuentas.All(c => existentes.Contains(c.Codigo)))
        {
            return 0;
        }

        // Falta alguna: puede estar creándolas otro a la vez.
        await cuentas.BloquearAsync(empresaId, ct).ConfigureAwait(false);
        existentes = await cuentas.CodigosExistentesAsync(empresaId, ct).ConfigureAwait(false);
        var creadas = 0;
        foreach (var (codigo, nombre) in PlanBasico.Cuentas)
        {
            if (existentes.Contains(codigo))
            {
                continue;
            }

            var cuenta = Cuenta.Crear(empresaId, codigo, nombre);
            if (cuenta.EsCorrecto)
            {
                cuentas.Agregar(cuenta.Valor);
                creadas++;
            }
        }

        return creadas;
    }
}

/// <summary>Obtiene el modo de contabilidad de la empresa (Simple por defecto).</summary>
public sealed class ObtenerModoContabilidad
{
    private readonly IRepositorioConfigContabilidad _config;

    public ObtenerModoContabilidad(IRepositorioConfigContabilidad config) => _config = config;

    public async Task<ModoContabilidad> EjecutarAsync(Guid empresaId, CancellationToken ct = default)
    {
        var config = await _config.ObtenerAsync(empresaId, ct).ConfigureAwait(false);
        return config?.Modo ?? ModoContabilidad.Simple;
    }
}

/// <summary>Cambia el modo de contabilidad de la empresa.</summary>
public sealed class CambiarModoContabilidad
{
    private readonly IRepositorioConfigContabilidad _config;
    private readonly IUnidadDeTrabajoContabilidad _unidad;

    public CambiarModoContabilidad(IRepositorioConfigContabilidad config, IUnidadDeTrabajoContabilidad unidad)
    {
        _config = config;
        _unidad = unidad;
    }

    public async Task<ModoContabilidad> EjecutarAsync(Guid empresaId, ModoContabilidad modo, CancellationToken ct = default)
    {
        var config = await _config.ObtenerAsync(empresaId, ct).ConfigureAwait(false);
        if (config is null)
        {
            _config.Agregar(new ConfiguracionContabilidad(empresaId, modo));
        }
        else
        {
            config.CambiarModo(modo);
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return modo;
    }
}

// --------------------------------------------------------------------------------------------
//  Casos de uso: asientos y libros
// --------------------------------------------------------------------------------------------

/// <summary>Datos de una línea al crear un asiento manual.</summary>
public sealed record LineaAsientoComando(string CuentaCodigo, decimal Debe, decimal Haber, string? Concepto = null);

/// <summary>Crea un asiento manual.</summary>
public sealed record CrearAsientoComando(DateOnly Fecha, string Concepto, IReadOnlyList<LineaAsientoComando> Lineas);

public sealed class CrearAsiento
{
    private readonly IRepositorioAsientos _asientos;
    private readonly IRepositorioConfigContabilidad _config;
    private readonly IUnidadDeTrabajoContabilidad _unidad;
    private readonly IReloj _reloj;

    public CrearAsiento(IRepositorioAsientos asientos, IRepositorioConfigContabilidad config, IUnidadDeTrabajoContabilidad unidad, IReloj reloj)
    {
        _asientos = asientos;
        _config = config;
        _unidad = unidad;
        _reloj = reloj;
    }

    public async Task<Resultado<AsientoDto>> EjecutarAsync(Guid empresaId, CrearAsientoComando comando, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(comando);
        var ejercicio = comando.Fecha.Year;

        // No se pueden añadir asientos manuales a un ejercicio ya cerrado (comprobación por EXISTS).
        if (await _asientos.TieneCierreAsync(empresaId, ejercicio, ct).ConfigureAwait(false))
        {
            return Resultado.Fallo<AsientoDto>(Error.Conflicto("asiento.ejercicio_cerrado", $"El ejercicio {ejercicio} está cerrado; no admite nuevos asientos."));
        }

        // Ni a un periodo cerrado (bloqueo contable): nadie retoca un mes ya declarado.
        var periodo = await GuardaPeriodo.VerificarAsync(empresaId, comando.Fecha, _config, ct).ConfigureAwait(false);
        if (periodo.EsFallo)
        {
            return Resultado.Fallo<AsientoDto>(periodo.Error);
        }

        var numero = await _asientos.SiguienteNumeroAsync(empresaId, ejercicio, ct).ConfigureAwait(false);
        var lineas = (comando.Lineas ?? Array.Empty<LineaAsientoComando>())
            .Select(l => new LineaAsiento(l.CuentaCodigo, l.Debe, l.Haber, l.Concepto)).ToList();

        // Solo la entrada manual puede admitir descuadres, si la empresa lo permite.
        var config = await _config.ObtenerAsync(empresaId, ct).ConfigureAwait(false);
        var permitirDescuadre = config?.PermitirAsientosDescuadrados ?? false;
        var asiento = Asiento.Crear(empresaId, ejercicio, numero, comando.Fecha, comando.Concepto, "Manual", lineas, _reloj, permitirDescuadre);
        if (asiento.EsFallo)
        {
            return Resultado.Fallo<AsientoDto>(asiento.Error);
        }

        _asientos.Agregar(asiento.Valor);
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(AsientoDto.Desde(asiento.Valor));
    }
}

/// <summary>Una línea del balance de apertura: una cuenta con su saldo deudor o acreedor.</summary>
public sealed record SaldoInicialLinea(string CuentaCodigo, decimal Debe, decimal Haber);

/// <summary>Balance de apertura a cargar al implantar una empresa a mitad de ejercicio.</summary>
public sealed record SaldosInicialesComando(DateOnly Fecha, IReadOnlyList<SaldoInicialLinea> Lineas, string? Concepto = null);

/// <summary>
/// Caso de uso: registra los <b>saldos iniciales</b> de una empresa como un asiento de apertura. Es la
/// mitad contable de una implantación: se carga el balance de situación del sistema anterior a la fecha
/// de arranque. El asiento debe cuadrar (debe = haber), como todo asiento. Solo se admite <b>uno</b> por
/// ejercicio (ni dos cargas, ni junto a una apertura generada por el cierre del ejercicio anterior).
/// </summary>
public sealed class RegistrarSaldosIniciales
{
    /// <summary>Origen del asiento de saldos iniciales (lo distingue del «Apertura» que genera el cierre).</summary>
    public const string Origen = "Saldos iniciales";

    private static readonly string[] OrigenesApertura = [Origen, "Apertura"];

    private readonly IRepositorioAsientos _asientos;
    private readonly IRepositorioConfigContabilidad _config;
    private readonly IUnidadDeTrabajoContabilidad _unidad;
    private readonly IReloj _reloj;

    public RegistrarSaldosIniciales(IRepositorioAsientos asientos, IRepositorioConfigContabilidad config, IUnidadDeTrabajoContabilidad unidad, IReloj reloj)
    {
        _asientos = asientos;
        _config = config;
        _unidad = unidad;
        _reloj = reloj;
    }

    public async Task<Resultado<AsientoDto>> EjecutarAsync(Guid empresaId, SaldosInicialesComando comando, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(comando);
        var ejercicio = comando.Fecha.Year;

        if (await _asientos.TieneCierreAsync(empresaId, ejercicio, ct).ConfigureAwait(false))
        {
            return Resultado.Fallo<AsientoDto>(Error.Conflicto("saldos.ejercicio_cerrado", $"El ejercicio {ejercicio} está cerrado; no admite saldos iniciales."));
        }

        var periodo = await GuardaPeriodo.VerificarAsync(empresaId, comando.Fecha, _config, ct).ConfigureAwait(false);
        if (periodo.EsFallo)
        {
            return Resultado.Fallo<AsientoDto>(periodo.Error);
        }

        var existentes = await _asientos.TodosAsync(empresaId, ejercicio, ct).ConfigureAwait(false);
        if (existentes.Any(a => OrigenesApertura.Contains(a.Origen, StringComparer.OrdinalIgnoreCase)))
        {
            return Resultado.Fallo<AsientoDto>(Error.Conflicto("saldos.apertura_existente", $"El ejercicio {ejercicio} ya tiene un asiento de apertura; no se pueden cargar saldos iniciales dos veces."));
        }

        var lineas = (comando.Lineas ?? Array.Empty<SaldoInicialLinea>())
            .Select(l => new LineaAsiento(l.CuentaCodigo, l.Debe, l.Haber, "Saldo inicial")).ToList();

        var numero = await _asientos.SiguienteNumeroAsync(empresaId, ejercicio, ct).ConfigureAwait(false);
        var concepto = string.IsNullOrWhiteSpace(comando.Concepto) ? "Apertura — saldos iniciales" : comando.Concepto!;
        var asiento = Asiento.Crear(empresaId, ejercicio, numero, comando.Fecha, concepto, Origen, lineas, _reloj);
        if (asiento.EsFallo)
        {
            return Resultado.Fallo<AsientoDto>(asiento.Error);
        }

        _asientos.Agregar(asiento.Valor);
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(AsientoDto.Desde(asiento.Valor));
    }
}

/// <summary>Libro diario: todos los asientos de un ejercicio, en orden.</summary>
public sealed class ListarDiario
{
    private readonly IRepositorioAsientos _asientos;

    public ListarDiario(IRepositorioAsientos asientos) => _asientos = asientos;

    public Task<IReadOnlyList<AsientoDto>> EjecutarAsync(Guid empresaId, int ejercicio, CancellationToken ct = default) =>
        _asientos.DiarioAsync(empresaId, ejercicio, ct);
}

/// <summary>Libro mayor de una cuenta: sus movimientos con saldo acumulado.</summary>
public sealed class MayorCuenta
{
    private readonly IRepositorioAsientos _asientos;

    public MayorCuenta(IRepositorioAsientos asientos) => _asientos = asientos;

    public async Task<IReadOnlyList<LineaMayorDto>> EjecutarAsync(Guid empresaId, int ejercicio, string cuentaCodigo, CancellationToken ct = default)
    {
        var asientos = await _asientos.AsientosDeCuentaAsync(empresaId, ejercicio, cuentaCodigo, ct).ConfigureAwait(false);
        var lineas = new List<LineaMayorDto>();
        var saldo = 0m;
        foreach (var a in asientos.OrderBy(x => x.Fecha).ThenBy(x => x.Numero))
        {
            foreach (var ap in a.Apuntes.Where(p => p.CuentaCodigo == cuentaCodigo))
            {
                saldo = Redondeo.Dos(saldo + ap.Debe - ap.Haber);
                lineas.Add(new LineaMayorDto(ap.Id, a.Fecha, a.Numero, a.Concepto, ap.Debe, ap.Haber, saldo, ap.Punteado, ap.PunteoReferencia));
            }
        }

        return lineas;
    }
}

/// <summary>
/// Extracto contable de una cuenta en un rango de fechas: saldo anterior (arrastre de lo anterior a la
/// fecha «desde»), movimientos del periodo con saldo acumulado, y totales. Es el «extracto de cuenta»
/// habitual (mayor acotado por fechas). Sin rango, cubre todo el ejercicio.
/// </summary>
public sealed record ExtractoCuentaDto(
    string CuentaCodigo, string CuentaNombre, DateOnly? Desde, DateOnly? Hasta,
    decimal SaldoAnterior, IReadOnlyList<LineaMayorDto> Lineas, decimal SaldoFinal, decimal TotalDebe, decimal TotalHaber);

/// <summary>Extracto de una cuenta acotado por fechas, con saldo anterior y saldo acumulado.</summary>
public sealed class ExtractoCuenta
{
    private readonly IRepositorioAsientos _asientos;
    private readonly IRepositorioCuentas _cuentas;

    public ExtractoCuenta(IRepositorioAsientos asientos, IRepositorioCuentas cuentas)
    {
        _asientos = asientos;
        _cuentas = cuentas;
    }

    public async Task<ExtractoCuentaDto> EjecutarAsync(Guid empresaId, int ejercicio, string cuentaCodigo, DateOnly? desde, DateOnly? hasta, CancellationToken ct = default)
    {
        var asientos = await _asientos.AsientosDeCuentaAsync(empresaId, ejercicio, cuentaCodigo, ct).ConfigureAwait(false);
        var cuentas = await _cuentas.ListarAsync(empresaId, ct).ConfigureAwait(false);
        var nombre = cuentas.FirstOrDefault(c => c.Codigo == cuentaCodigo)?.Nombre ?? "—";

        var movimientos = asientos
            .SelectMany(a => a.Apuntes.Where(p => p.CuentaCodigo == cuentaCodigo).Select(p => (Asiento: a, Apunte: p)))
            .OrderBy(x => x.Asiento.Fecha).ThenBy(x => x.Asiento.Numero).ToList();

        var saldoAnterior = 0m;
        foreach (var (a, p) in movimientos)
        {
            if (desde is { } d && a.Fecha < d)
            {
                saldoAnterior = Redondeo.Dos(saldoAnterior + p.Debe - p.Haber);
            }
        }

        var lineas = new List<LineaMayorDto>();
        var saldo = saldoAnterior;
        decimal totalDebe = 0m, totalHaber = 0m;
        foreach (var (a, p) in movimientos)
        {
            if (desde is { } d && a.Fecha < d)
            {
                continue;
            }

            if (hasta is { } h && a.Fecha > h)
            {
                continue;
            }

            saldo = Redondeo.Dos(saldo + p.Debe - p.Haber);
            totalDebe = Redondeo.Dos(totalDebe + p.Debe);
            totalHaber = Redondeo.Dos(totalHaber + p.Haber);
            lineas.Add(new LineaMayorDto(p.Id, a.Fecha, a.Numero, a.Concepto, p.Debe, p.Haber, saldo, p.Punteado, p.PunteoReferencia));
        }

        return new ExtractoCuentaDto(cuentaCodigo, nombre, desde, hasta, Redondeo.Dos(saldoAnterior), lineas, saldo, totalDebe, totalHaber);
    }
}

/// <summary>Resultado de una operación de punteo: cuántos apuntes se vieron afectados.</summary>
public sealed record ResultadoPunteoDto(int Afectados);

/// <summary>
/// Puntea o despuntea (concilia) un conjunto de apuntes del mayor. Puntear marca las líneas como
/// casadas/verificadas contra un extracto o documento externo, con una referencia opcional común;
/// despuntear retira la marca. Es una anotación de control: no modifica importes ni la contabilidad.
/// </summary>
public sealed class PuntearApuntes
{
    private readonly IRepositorioAsientos _asientos;
    private readonly IUnidadDeTrabajoContabilidad _unidad;
    private readonly IReloj _reloj;

    public PuntearApuntes(IRepositorioAsientos asientos, IUnidadDeTrabajoContabilidad unidad, IReloj reloj)
    {
        _asientos = asientos;
        _unidad = unidad;
        _reloj = reloj;
    }

    public async Task<Resultado<ResultadoPunteoDto>> EjecutarAsync(
        Guid empresaId, IReadOnlyList<Guid> apunteIds, bool puntear, string? referencia = null, CancellationToken ct = default)
    {
        if (apunteIds is null || apunteIds.Count == 0)
        {
            return Resultado.Ok(new ResultadoPunteoDto(0));
        }

        var ids = apunteIds.Distinct().ToList();
        var asientos = await _asientos.ConApuntesAsync(empresaId, ids, ct).ConfigureAwait(false);

        var afectados = 0;
        foreach (var asiento in asientos)
        {
            foreach (var id in ids)
            {
                var hecho = puntear ? asiento.PuntearApunte(id, referencia, _reloj) : asiento.DespuntearApunte(id);
                if (hecho)
                {
                    afectados++;
                }
            }
        }

        if (afectados > 0)
        {
            await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        }

        return Resultado.Ok(new ResultadoPunteoDto(afectados));
    }
}

/// <summary>
/// Diagnóstico de integridad contable de un ejercicio: cuadre global (Σ debe = Σ haber), número de
/// asientos y rango, huecos en la numeración correlativa y números duplicados. Es la foto que mira un
/// auditor antes de fiarse de la contabilidad.
/// </summary>
public sealed record VerificacionIntegridadDto(
    int Ejercicio, int NumeroAsientos, int? PrimerNumero, int? UltimoNumero,
    decimal TotalDebe, decimal TotalHaber, bool Cuadra,
    IReadOnlyList<int> HuecosNumeracion, IReadOnlyList<int> NumerosDuplicados);

/// <summary>Verifica la integridad contable del ejercicio (cuadre global y numeración correlativa).</summary>
public sealed class VerificarIntegridad
{
    private readonly IRepositorioAsientos _asientos;

    public VerificarIntegridad(IRepositorioAsientos asientos) => _asientos = asientos;

    public async Task<VerificacionIntegridadDto> EjecutarAsync(Guid empresaId, int ejercicio, CancellationToken ct = default)
    {
        var numeros = await _asientos.NumerosAsync(empresaId, ejercicio, ct).ConfigureAwait(false);
        var saldos = await _asientos.SaldosAgregadosAsync(empresaId, ejercicio, ct).ConfigureAwait(false);

        var totalDebe = Redondeo.Dos(saldos.Sum(s => s.Debe));
        var totalHaber = Redondeo.Dos(saldos.Sum(s => s.Haber));

        int? primero = numeros.Count > 0 ? numeros[0] : null;
        int? ultimo = numeros.Count > 0 ? numeros[^1] : null;

        // Huecos: números ausentes dentro del rango [primero, último] de la numeración correlativa.
        var presentes = new HashSet<int>(numeros);
        var huecos = new List<int>();
        if (primero is int desde && ultimo is int hasta)
        {
            for (var n = desde; n <= hasta; n++)
            {
                if (!presentes.Contains(n))
                {
                    huecos.Add(n);
                }
            }
        }

        // Duplicados: un mismo número usado en más de un asiento (no debería ocurrir: hay índice único).
        var duplicados = numeros.GroupBy(n => n).Where(g => g.Count() > 1).Select(g => g.Key).OrderBy(n => n).ToList();

        return new VerificacionIntegridadDto(
            ejercicio, numeros.Count, primero, ultimo,
            totalDebe, totalHaber, totalDebe == totalHaber, huecos, duplicados);
    }
}

/// <summary>Balance de sumas y saldos del ejercicio.</summary>
public sealed class BalanceSumasYSaldos
{
    private readonly IRepositorioAsientos _asientos;
    private readonly IRepositorioCuentas _cuentas;

    public BalanceSumasYSaldos(IRepositorioAsientos asientos, IRepositorioCuentas cuentas)
    {
        _asientos = asientos;
        _cuentas = cuentas;
    }

    public async Task<IReadOnlyList<SaldoCuentaDto>> EjecutarAsync(Guid empresaId, int ejercicio, CancellationToken ct = default)
    {
        // La suma por cuenta la calcula la base de datos (GROUP BY); no se cargan los apuntes en memoria.
        var agregados = await _asientos.SaldosAgregadosAsync(empresaId, ejercicio, ct).ConfigureAwait(false);
        var cuentas = await _cuentas.ListarAsync(empresaId, ct).ConfigureAwait(false);
        var nombres = cuentas.ToDictionary(c => c.Codigo, c => c.Nombre, StringComparer.Ordinal);

        return agregados.OrderBy(s => s.CuentaCodigo, StringComparer.Ordinal).Select(s =>
        {
            var debe = Redondeo.Dos(s.Debe);
            var haber = Redondeo.Dos(s.Haber);
            var saldo = Redondeo.Dos(debe - haber);
            return new SaldoCuentaDto(s.CuentaCodigo, nombres.GetValueOrDefault(s.CuentaCodigo, "—"), debe, haber,
                saldo > 0m ? saldo : 0m, saldo < 0m ? -saldo : 0m);
        }).ToList();
    }
}

/// <summary>
/// Genera el asiento de una factura de proveedor por partida doble:
/// (Debe) gasto 6xx + IVA soportado 472 / (Haber) retención 4751 + proveedores 400.
/// </summary>
public sealed class GenerarAsientoCompra
{
    private readonly IRepositorioAsientos _asientos;
    private readonly IRepositorioCuentas _cuentas;
    private readonly IRepositorioConfigContabilidad _config;
    private readonly IUnidadDeTrabajoContabilidad _unidad;
    private readonly IReloj _reloj;
    private readonly IResolverIvaBasico? _resolverIva;

    public GenerarAsientoCompra(IRepositorioAsientos asientos, IRepositorioCuentas cuentas, IRepositorioConfigContabilidad config, IUnidadDeTrabajoContabilidad unidad, IReloj reloj, IResolverIvaBasico? resolverIva = null)
    {
        _asientos = asientos;
        _cuentas = cuentas;
        _config = config;
        _unidad = unidad;
        _reloj = reloj;
        _resolverIva = resolverIva;
    }

    public async Task<Resultado<AsientoDto>> EjecutarAsync(Guid empresaId, string concepto, DateOnly fecha,
        decimal baseImponible, string codigoIva, decimal porcentajeIrpf, CancellationToken ct = default)
    {
        var periodo = await GuardaPeriodo.VerificarAsync(empresaId, fecha, _config, ct).ConfigureAwait(false);
        if (periodo.EsFallo)
        {
            return Resultado.Fallo<AsientoDto>(periodo.Error);
        }

        // El porcentaje sale del catálogo de IVA de la empresa (con respaldo estatal), igual que al facturar.
        var impuesto = await ResolucionIva.ResolverAsync(_resolverIva, empresaId, codigoIva, ct: ct).ConfigureAwait(false);
        if (impuesto.EsFallo)
        {
            return Resultado.Fallo<AsientoDto>(impuesto.Error);
        }

        var cuotaIva = Redondeo.Dos(baseImponible * impuesto.Valor.Porcentaje / 100m);
        var retencion = Redondeo.Dos(baseImponible * porcentajeIrpf / 100m);
        var totalProveedor = Redondeo.Dos(baseImponible + cuotaIva - retencion);

        var lineas = new List<LineaAsiento>
        {
            new(PlanBasico.CuentaCompras, baseImponible, 0m, concepto),
        };
        if (cuotaIva > 0m)
        {
            lineas.Add(new LineaAsiento(PlanBasico.CuentaIvaSoportado, cuotaIva, 0m, "IVA soportado"));
        }

        if (retencion > 0m)
        {
            lineas.Add(new LineaAsiento(PlanBasico.CuentaRetencion, 0m, retencion, "Retención IRPF"));
        }

        lineas.Add(new LineaAsiento(PlanBasico.CuentaProveedores, 0m, totalProveedor, concepto));

        await SembradorPlan.AsegurarAsync(empresaId, _cuentas, ct).ConfigureAwait(false);
        var ejercicio = fecha.Year;
        var numero = await _asientos.SiguienteNumeroAsync(empresaId, ejercicio, ct).ConfigureAwait(false);
        var asiento = Asiento.Crear(empresaId, ejercicio, numero, fecha, concepto, "Compra", lineas, _reloj);
        if (asiento.EsFallo)
        {
            return Resultado.Fallo<AsientoDto>(asiento.Error);
        }

        _asientos.Agregar(asiento.Valor);
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(AsientoDto.Desde(asiento.Valor));
    }
}
