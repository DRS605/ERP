using AlxorCore.Catalogo.Aplicacion;
using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Terceros.Aplicacion;

namespace AlxorCore.Facturacion.Aplicacion;

/// <summary>Cargo/abono por defecto de la empresa.</summary>
/// <param name="CodigoIva">En blanco, en uno que se limita a un artículo o a una familia: el de la línea en la que entre.</param>
public sealed record CargoAbonoDefectoDto(
    Guid Id, string Concepto, decimal Valor, string CodigoIva, bool Porcentaje, bool EsAbono, bool Activo, int Orden,
    string Ambito, string? TipoClienteDestino, Guid? ClienteDestinoId, CalculoCargo Calculo, DestinoCargo Destino, RepartoCargo Reparto, BaseCargo Base)
{
    /// <summary>Cómo se llama en los otros idiomas de los documentos, por código de idioma.</summary>
    public IReadOnlyDictionary<string, string> ConceptoEnIdiomas { get; init; } = Traducciones.Ninguna;

    /// <summary>La cuenta contable de su línea, si va aparte. Null = la que digan las reglas de contabilización.</summary>
    public string? Cuenta { get; init; }

    /// <summary>El proveedor al que se lo paga la empresa. Null = a nadie.</summary>
    public Guid? AcreedorId { get; init; }

    public string? AcreedorNombre { get; init; }

    /// <summary>No cuenta para la comisión del comercial.</summary>
    public bool SinComision { get; init; }

    /// <summary>El artículo al que se limita. Con él o con una familia, entra en cada una de sus líneas.</summary>
    public Guid? ProductoId { get; init; }

    public string? ProductoNombre { get; init; }

    /// <summary>La familia a la que se limita, con sus subfamilias.</summary>
    public Guid? FamiliaId { get; init; }

    public string? FamiliaNombre { get; init; }

    public static CargoAbonoDefectoDto Desde(CargoAbonoDefecto c, DestinoDeConcepto? destino = null) =>
        new(c.Id, c.Concepto, c.Valor, c.CodigoIva, c.Calculo == CalculoCargo.Porcentaje, c.EsAbono, c.Activo, c.Orden,
            c.Ambito.ToString(), c.TipoClienteDestino, c.ClienteDestinoId, c.Calculo, c.Destino, c.Reparto, c.Base)
        {
            ConceptoEnIdiomas = c.ConceptoEnIdiomas, Cuenta = c.CuentaContable, AcreedorId = c.AcreedorId, AcreedorNombre = c.AcreedorNombre, SinComision = c.SinComision,
            ProductoId = c.ProductoId, ProductoNombre = c.ProductoId is null ? null : destino?.Nombre, FamiliaId = c.FamiliaId, FamiliaNombre = c.FamiliaId is null ? null : destino?.Nombre,
        };
}

/// <summary>Datos para crear o actualizar un cargo/abono por defecto.</summary>
/// <param name="Porcentaje">Si no se dice <paramref name="Calculo"/>: con él es un tanto por ciento y, sin él, un importe.</param>
/// <param name="ConceptoEnIdiomas">Cómo se llama en los otros idiomas de los documentos, por código de idioma. Null = no cambia.</param>
public sealed record CargoAbonoDefectoComando(
    string? Concepto, decimal Valor, string? CodigoIva, bool Porcentaje = false, bool EsAbono = false, int Orden = 0,
    AmbitoCargoAbono Ambito = AmbitoCargoAbono.Global, string? TipoClienteDestino = null, Guid? ClienteDestinoId = null, CalculoCargo? Calculo = null,
    DestinoCargo Destino = DestinoCargo.Aparte, RepartoCargo Reparto = RepartoCargo.PorImporte, BaseCargo Base = BaseCargo.Neto,
    IReadOnlyDictionary<string, string?>? ConceptoEnIdiomas = null, string? Cuenta = null, Guid? AcreedorId = null, bool SinComision = false)
{
    /// <summary>El artículo al que se limita: entra en cada una de sus líneas. Null = a ninguno.</summary>
    public Guid? ProductoId { get; init; }

    /// <summary>La familia a la que se limita, con sus subfamilias: entra en cada una de las líneas de sus artículos. Null = a ninguna.</summary>
    public Guid? FamiliaId { get; init; }

    internal Resultado<DatosCargo> Datos()
    {
        var sinIva = string.IsNullOrWhiteSpace(CodigoIva);
        var deLinea = new ArticulosDeConcepto(ProductoId, FamiliaId).EsDeLinea;
        if (Destino == DestinoCargo.Aparte && sinIva && !deLinea)
        {
            return Resultado.Fallo<DatosCargo>(Error.Validacion("cargo.iva_obligatorio", "Indica el IVA del concepto adicional en línea aparte."));
        }

        var datos = new CargoComando(Concepto, Valor, CodigoIva, Porcentaje, EsAbono, Calculo, Destino, deLinea ? RepartoCargo.PorImporte : Reparto, Base, PorDefecto: true, Cuenta, AcreedorId, SinComision).Datos();
        return datos.EsFallo || !deLinea || !sinIva ? datos : Resultado.Ok(datos.Valor with { CodigoIva = string.Empty });
    }
}

/// <summary>Repositorio de cargos/abonos por defecto (por empresa).</summary>
public interface IRepositorioCargosDefecto
{
    void Agregar(CargoAbonoDefecto cargo);

    void Eliminar(CargoAbonoDefecto cargo);

    Task<CargoAbonoDefecto?> ObtenerAsync(Guid empresaId, Guid id, CancellationToken ct = default);

    Task<IReadOnlyList<CargoAbonoDefecto>> ListarAsync(Guid empresaId, CancellationToken ct = default);

    /// <summary>Solo los activos, en el orden en que se aplican.</summary>
    Task<IReadOnlyList<CargoAbonoDefecto>> ListarActivosAsync(Guid empresaId, CancellationToken ct = default);
}

/// <summary>Los cargos y abonos por defecto que alcanzan a un cliente: los de todos, los de su tipo y los suyos.</summary>
public static class CargosAbonosAplicables
{
    public static IReadOnlyList<CargoAbonoDefecto> Resolver(IEnumerable<CargoAbonoDefecto> activos, Guid clienteId, string? tipoCliente) =>
        activos.Where(c => c.AplicaA(clienteId, tipoCliente)).OrderBy(c => c.Orden).ToList();
}

/// <summary>Caso de uso: gestionar (CRUD) los cargos/abonos por defecto de la empresa.</summary>
public sealed class GestionCargosDefecto
{
    private readonly IRepositorioCargosDefecto _repositorio;
    private readonly IUnidadDeTrabajoFacturacion _unidad;
    private readonly IReloj _reloj;
    private readonly IConsultaTiposTercero? _tipos;
    private readonly DetallesDeCargos _detalles;
    private readonly ConceptosPorArticulo _articulos;

    public GestionCargosDefecto(IRepositorioCargosDefecto repositorio, IUnidadDeTrabajoFacturacion unidad, IReloj reloj, DetallesDeCargos detalles, ConceptosPorArticulo articulos, IConsultaTiposTercero? tipos = null)
    {
        _articulos = articulos;
        _detalles = detalles;
        _repositorio = repositorio;
        _unidad = unidad;
        _reloj = reloj;
        _tipos = tipos;
    }

    /// <summary>
    /// El tipo de cliente destino tiene que existir en el maestro y ser de clientes; se guarda escrito como allí (que es
    /// lo que se renombra si el tipo cambia de nombre). Si no cambia respecto a lo guardado, se acepta tal cual.
    /// </summary>
    private async Task<Resultado<CargoAbonoDefectoComando>> ResolverTipoAsync(CargoAbonoDefectoComando comando, string? actual, CancellationToken ct)
    {
        if (_tipos is null || comando.Ambito != AmbitoCargoAbono.TipoCliente || string.IsNullOrWhiteSpace(comando.TipoClienteDestino)
            || string.Equals(comando.TipoClienteDestino.Trim(), actual, StringComparison.OrdinalIgnoreCase))
        {
            return Resultado.Ok(comando);
        }

        var nombre = await _tipos.NombreAsync(comando.TipoClienteDestino, deClientes: true, ct).ConfigureAwait(false);
        return nombre is null
            ? Resultado.Fallo<CargoAbonoDefectoComando>(Error.Validacion(
                "cargo.tipo_cliente_desconocido",
                $"El tipo de cliente «{comando.TipoClienteDestino.Trim()}» no existe en el maestro de tipos de cliente/proveedor (o no es de clientes)."))
            : Resultado.Ok(comando with { TipoClienteDestino = nombre });
    }

    private async Task<Resultado<DatosCargo>> DatosAsync(Guid empresaId, CargoAbonoDefectoComando comando, CargoAbonoDefecto? actual, CancellationToken ct)
    {
        var datos = comando.Datos();
        if (datos.EsFallo)
        {
            return datos;
        }

        // Un acreedor o un artículo que se dieron de baja después se quedan donde estaban.
        if (await _articulos.ComprobarAsync(new ArticulosDeConcepto(comando.ProductoId, comando.FamiliaId), actual?.Articulos, ct).ConfigureAwait(false) is { } noValen)
        {
            return Resultado.Fallo<DatosCargo>(noValen);
        }

        var comprobado = await _detalles.ComprobarAsync(empresaId, [datos.Valor], soloDeAlta: comando.AcreedorId != actual?.AcreedorId, ct).ConfigureAwait(false);
        return comprobado.EsFallo ? Resultado.Fallo<DatosCargo>(comprobado.Error) : Resultado.Ok(comprobado.Valor[0]);
    }

    public async Task<IReadOnlyList<CargoAbonoDefectoDto>> ListarAsync(Guid empresaId, CancellationToken ct = default) =>
        await ConNombresAsync(await _repositorio.ListarAsync(empresaId, ct).ConfigureAwait(false), ct).ConfigureAwait(false);

    public async Task<Resultado<CargoAbonoDefectoDto>> ObtenerAsync(Guid empresaId, Guid id, CancellationToken ct = default) =>
        await _repositorio.ObtenerAsync(empresaId, id, ct).ConfigureAwait(false) is { } cargo ? Resultado.Ok(await ConNombreAsync(cargo, ct).ConfigureAwait(false))
            : Resultado.Fallo<CargoAbonoDefectoDto>(Error.NoEncontrado("cargo.no_encontrado", "El concepto adicional no existe."));

    private async Task<List<CargoAbonoDefectoDto>> ConNombresAsync(IReadOnlyList<CargoAbonoDefecto> cargos, CancellationToken ct) =>
        cargos.Zip(await _articulos.DestinosAsync(cargos.Select(c => c.Articulos).ToList(), ct).ConfigureAwait(false), CargoAbonoDefectoDto.Desde).ToList();

    private async Task<CargoAbonoDefectoDto> ConNombreAsync(CargoAbonoDefecto cargo, CancellationToken ct) => (await ConNombresAsync([cargo], ct).ConfigureAwait(false))[0];

    public async Task<Resultado<CargoAbonoDefectoDto>> CrearAsync(Guid empresaId, CargoAbonoDefectoComando comando, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(comando);
        var tipo = await ResolverTipoAsync(comando, null, ct).ConfigureAwait(false);
        if (tipo.EsFallo)
        {
            return Resultado.Fallo<CargoAbonoDefectoDto>(tipo.Error);
        }

        comando = tipo.Valor;
        var datos = await DatosAsync(empresaId, comando, null, ct).ConfigureAwait(false);
        if (datos.EsFallo)
        {
            return Resultado.Fallo<CargoAbonoDefectoDto>(datos.Error);
        }

        var creado = CargoAbonoDefecto.Crear(empresaId, datos.Valor, comando.Orden, comando.Ambito, comando.TipoClienteDestino, comando.ClienteDestinoId, _reloj,
            new ArticulosDeConcepto(comando.ProductoId, comando.FamiliaId));
        if (creado.EsFallo)
        {
            return Resultado.Fallo<CargoAbonoDefectoDto>(creado.Error);
        }

        if (comando.ConceptoEnIdiomas is { } conceptos && creado.Valor.EstablecerConceptoEnIdiomas(conceptos) is { EsFallo: true } traducido)
        {
            return Resultado.Fallo<CargoAbonoDefectoDto>(traducido.Error);
        }

        _repositorio.Agregar(creado.Valor);
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(await ConNombreAsync(creado.Valor, ct).ConfigureAwait(false));
    }

    public async Task<Resultado<CargoAbonoDefectoDto>> ActualizarAsync(Guid empresaId, Guid id, CargoAbonoDefectoComando comando, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(comando);
        var cargo = await _repositorio.ObtenerAsync(empresaId, id, ct).ConfigureAwait(false);
        if (cargo is null)
        {
            return Resultado.Fallo<CargoAbonoDefectoDto>(Error.NoEncontrado("cargo.no_encontrado", "El concepto adicional no existe."));
        }

        var tipo = await ResolverTipoAsync(comando, cargo.TipoClienteDestino, ct).ConfigureAwait(false);
        if (tipo.EsFallo)
        {
            return Resultado.Fallo<CargoAbonoDefectoDto>(tipo.Error);
        }

        comando = tipo.Valor;
        var datos = await DatosAsync(empresaId, comando, cargo, ct).ConfigureAwait(false);
        if (datos.EsFallo)
        {
            return Resultado.Fallo<CargoAbonoDefectoDto>(datos.Error);
        }

        var r = cargo.Actualizar(datos.Valor, comando.Orden, comando.Ambito, comando.TipoClienteDestino, comando.ClienteDestinoId, _reloj,
            new ArticulosDeConcepto(comando.ProductoId, comando.FamiliaId));
        if (r.EsFallo)
        {
            return Resultado.Fallo<CargoAbonoDefectoDto>(r.Error);
        }

        if (comando.ConceptoEnIdiomas is { } conceptos && cargo.EstablecerConceptoEnIdiomas(conceptos) is { EsFallo: true } traducido)
        {
            return Resultado.Fallo<CargoAbonoDefectoDto>(traducido.Error);
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(await ConNombreAsync(cargo, ct).ConfigureAwait(false));
    }

    public async Task<Resultado> ActivarAsync(Guid empresaId, Guid id, bool activo, CancellationToken ct = default)
    {
        var cargo = await _repositorio.ObtenerAsync(empresaId, id, ct).ConfigureAwait(false);
        if (cargo is null)
        {
            return Resultado.Fallo(Error.NoEncontrado("cargo.no_encontrado", "El concepto adicional no existe."));
        }

        cargo.Activar(activo, _reloj);
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok();
    }

    public async Task<Resultado> EliminarAsync(Guid empresaId, Guid id, CancellationToken ct = default)
    {
        var cargo = await _repositorio.ObtenerAsync(empresaId, id, ct).ConfigureAwait(false);
        if (cargo is null)
        {
            return Resultado.Fallo(Error.NoEncontrado("cargo.no_encontrado", "El concepto adicional no existe."));
        }

        _repositorio.Eliminar(cargo);
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok();
    }
}
