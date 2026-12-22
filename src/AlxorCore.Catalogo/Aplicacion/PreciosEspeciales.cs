using AlxorCore.Catalogo.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Catalogo.Aplicacion;

/// <summary>Los precios especiales de un cliente o de un tipo de cliente en todas las empresas o en una: sus reglas y sus precios.</summary>
/// <param name="SumaDescuentos">Su descuento se suma al de la tarifa del cliente. Si no, lo sustituye.</param>
/// <param name="Vigente">Hoy está dentro de sus fechas.</param>
public sealed record HojaPreciosEspecialesDto(Guid Id, DateOnly? FechaInicio, DateOnly? FechaFin, string? Notas, string Divisa, bool PreciosConIva, bool PermiteCambiarPrecio, bool SumaDescuentos, bool Vigente,
    IReadOnlyList<PreciosEnTarifaDto> Precios, DateTimeOffset ActualizadoEn);

/// <summary>Los precios especiales de un cliente o de un tipo de cliente.</summary>
/// <param name="Nombre">El del cliente o el del tipo.</param>
/// <param name="TarifaId">La tarifa del cliente en la empresa. Null = la de por defecto.</param>
/// <param name="Tarifa">El nombre de la tarifa sobre la que se aplican. Null = no tiene ninguna: el precio de la ficha.</param>
/// <param name="DelGrupo">Los que valen en todas las empresas del grupo. Null = no tiene.</param>
/// <param name="DeLaEmpresa">Los que solo valen en la empresa activa, que van por delante. Null = no tiene.</param>
/// <param name="TipoId">El tipo del cliente, si lo tiene.</param>
/// <param name="PreciosDeSuTipo">Cuántas líneas de precios especiales tiene su tipo.</param>
public sealed record PreciosEspecialesDto(string Nombre, Guid? TarifaId, string? Tarifa, HojaPreciosEspecialesDto? DelGrupo, HojaPreciosEspecialesDto? DeLaEmpresa, Guid? TipoId, string? Tipo, int PreciosDeSuTipo);

/// <summary>Las reglas de unos precios especiales.</summary>
/// <param name="SoloEmpresa">Los de la empresa activa. Si no, los de todo el grupo.</param>
public sealed record DatosPreciosEspeciales(Guid? ClienteId = null, Guid? TipoClienteId = null, bool SoloEmpresa = false, DateOnly? FechaInicio = null, DateOnly? FechaFin = null, string? Notas = null, string? Divisa = null,
    bool PreciosConIva = false, bool PermiteCambiarPrecio = true, bool SumaDescuentos = true);

/// <summary>Los precios especiales de un artículo, de una familia o, sin decir ninguno, de todos.</summary>
public sealed record DatosPrecioEspecial(Guid? ClienteId = null, Guid? TipoClienteId = null, bool SoloEmpresa = false, Guid? ProductoId = null, Guid? FamiliaId = null, string? Unidad = null, decimal PrecioPor = 1m,
    IReadOnlyList<DatosPrecioVenta>? Precios = null, decimal? Precio = null, decimal DescuentoPorcentaje = 0m);

/// <summary>Copiar a un cliente o a un tipo de cliente los precios especiales de otro.</summary>
public sealed record CopiarPreciosEspeciales(Guid? ClienteId = null, Guid? TipoClienteId = null, Guid? DeClienteId = null, Guid? DeTipoClienteId = null);

/// <summary>Los que se han copiado y los que se han quedado como estaban porque ya los tenía.</summary>
public sealed record CopiaPreciosEspecialesDto(int Copiados, int YaTenia);

/// <summary>El precio especial que tiene un artículo para un cliente o para un tipo de cliente.</summary>
/// <param name="Linea">El suyo o, si no tiene, el de su familia o el de todos los artículos.</param>
public sealed record PrecioEspecialDeArticuloDto(Guid Id, Guid? ClienteId, Guid? TipoClienteId, string Nombre, string? Codigo, string Divisa, bool PreciosConIva, bool SoloEmpresa, bool Vigente, PreciosEnTarifaDto Linea);

/// <summary>Los precios especiales de los clientes y de los tipos de cliente.</summary>
public sealed class PreciosEspeciales
{
    private readonly IRepositorioTarifas _tarifas;
    private readonly PreciosDeTarifa _precios;
    private readonly CalculoDeTarifa _calculo;
    private readonly ImportacionDeTarifa _importacion;
    private readonly IConsultaProductos _productos;
    private readonly IClientesDeVenta _clientes;
    private readonly IUnidadDeTrabajoCatalogo _unidad;
    private readonly IReloj _reloj;

    public PreciosEspeciales(IRepositorioTarifas tarifas, PreciosDeTarifa precios, CalculoDeTarifa calculo, ImportacionDeTarifa importacion, IConsultaProductos productos, IClientesDeVenta clientes,
        IUnidadDeTrabajoCatalogo unidad, IReloj reloj)
    {
        _tarifas = tarifas;
        _precios = precios;
        _calculo = calculo;
        _importacion = importacion;
        _productos = productos;
        _clientes = clientes;
        _unidad = unidad;
        _reloj = reloj;
    }

    private DateOnly Hoy => DateOnly.FromDateTime(_reloj.AhoraUtc.UtcDateTime);

    public async Task<Resultado<PreciosEspecialesDto>> ObtenerAsync(Guid empresaId, DuenoPrecios dueno, CancellationToken ct = default)
    {
        var leido = await DuenoAsync(empresaId, dueno, ct).ConfigureAwait(false);
        if (leido.EsFallo)
        {
            return Resultado.Fallo<PreciosEspecialesDto>(leido.Error);
        }

        var (nombre, cliente) = leido.Valor;
        var suyos = await _tarifas.EspecialesAsync(dueno.ClienteId, dueno.TipoClienteId, ct).ConfigureAwait(false);
        var tarifas = (await _tarifas.ListarAsync(ct).ConfigureAwait(false)).Where(t => t.LaUsa(empresaId) && t.EstaVigente(Hoy)).ToList();
        var tarifa = tarifas.Find(t => t.Id == cliente?.TarifaId) ?? tarifas.Where(t => t.EsDefecto).MaxBy(t => t.EmpresaId is not null);
        var deSuTipo = 0;
        if (cliente?.TipoId is { } tipo)
        {
            var cuentas = await _tarifas.ContarLineasAsync(ct).ConfigureAwait(false);
            deSuTipo = (await _tarifas.EspecialesAsync(null, tipo, ct).ConfigureAwait(false)).Where(t => t.LaUsa(empresaId)).Sum(t => cuentas.GetValueOrDefault(t.Id).Total);
        }

        return Resultado.Ok(new PreciosEspecialesDto(nombre, cliente?.TarifaId, tarifa?.Nombre,
            await HojaAsync(empresaId, suyos.FirstOrDefault(t => t.EmpresaId is null), ct).ConfigureAwait(false),
            await HojaAsync(empresaId, suyos.FirstOrDefault(t => t.EmpresaId == empresaId), ct).ConfigureAwait(false),
            cliente?.TipoId, cliente?.Tipo, deSuTipo));
    }

    /// <summary>Guarda las fechas, las notas, la divisa y las reglas. Los precios se quedan como están.</summary>
    public async Task<Resultado<PreciosEspecialesDto>> GuardarAsync(Guid grupoId, Guid empresaId, DatosPreciosEspeciales datos, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(datos);
        var dueno = new DuenoPrecios(datos.ClienteId, datos.TipoClienteId);
        var ficha = new FichaPreciosEspeciales(datos.FechaInicio, datos.FechaFin, datos.Notas, datos.Divisa, datos.PreciosConIva, datos.PermiteCambiarPrecio, datos.SumaDescuentos);
        var hoja = await AbrirHojaAsync(grupoId, empresaId, dueno, datos.SoloEmpresa, ficha, ct).ConfigureAwait(false);
        if (hoja.EsFallo)
        {
            return Resultado.Fallo<PreciosEspecialesDto>(hoja.Error);
        }

        var r = hoja.Valor.ActualizarEspecial(ficha, _reloj);
        if (r.EsFallo)
        {
            return Resultado.Fallo<PreciosEspecialesDto>(r.Error);
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return await ObtenerAsync(empresaId, dueno, ct).ConfigureAwait(false);
    }

    /// <summary>Deja estos precios para el artículo, la familia o todos, y ninguno más.</summary>
    public async Task<Resultado<PreciosEnTarifaDto>> FijarAsync(Guid grupoId, Guid empresaId, DatosPrecioEspecial datos, AutorCambio autor, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(datos);
        var hoja = await AbrirHojaAsync(grupoId, empresaId, new DuenoPrecios(datos.ClienteId, datos.TipoClienteId), datos.SoloEmpresa, new FichaPreciosEspeciales(), ct).ConfigureAwait(false);
        return hoja.EsFallo ? Resultado.Fallo<PreciosEnTarifaDto>(hoja.Error)
            : await _precios.FijarAsync(empresaId, hoja.Valor, new DatosLineaTarifa(datos.ProductoId, datos.FamiliaId, datos.Unidad, datos.PrecioPor, datos.Precios, datos.Precio, datos.DescuentoPorcentaje), autor, ct)
                .ConfigureAwait(false);
    }

    /// <summary>Calcula en bloque sus precios. Si aún no tiene ninguno, los nuevos.</summary>
    public async Task<Resultado<PreciosCalculadosDto>> CalcularAsync(Guid grupoId, Guid empresaId, DuenoPrecios dueno, bool soloEmpresa, CalcularPreciosComando comando, AutorCambio autor, CancellationToken ct = default)
    {
        var hoja = await AbrirHojaAsync(grupoId, empresaId, dueno, soloEmpresa, new FichaPreciosEspeciales(), ct).ConfigureAwait(false);
        return hoja.EsFallo ? Resultado.Fallo<PreciosCalculadosDto>(hoja.Error) : await _calculo.EjecutarAsync(empresaId, hoja.Valor, comando, autor, ct).ConfigureAwait(false);
    }

    /// <summary>Pone los precios leídos de un fichero.</summary>
    public async Task<Resultado<TarifaImportadaDto>> ImportarAsync(Guid grupoId, Guid empresaId, DuenoPrecios dueno, bool soloEmpresa, IReadOnlyList<FilaTarifa> filas, OpcionesImportarTarifa opciones,
        AutorCambio autor, CancellationToken ct = default)
    {
        var hoja = await AbrirHojaAsync(grupoId, empresaId, dueno, soloEmpresa, new FichaPreciosEspeciales(), ct).ConfigureAwait(false);
        return hoja.EsFallo ? Resultado.Fallo<TarifaImportadaDto>(hoja.Error) : await _importacion.EjecutarAsync(hoja.Valor, filas, opciones, autor, ct).ConfigureAwait(false);
    }

    /// <summary>Copia los precios especiales de otro que aún valen. Los que ya tenga para lo mismo se quedan como están.</summary>
    public async Task<Resultado<CopiaPreciosEspecialesDto>> CopiarAsync(Guid grupoId, Guid empresaId, CopiarPreciosEspeciales comando, AutorCambio autor, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(comando);
        var destino = new DuenoPrecios(comando.ClienteId, comando.TipoClienteId);
        var origen = new DuenoPrecios(comando.DeClienteId, comando.DeTipoClienteId);
        var existe = await DuenoAsync(empresaId, origen, ct).ConfigureAwait(false);
        if (existe.EsFallo)
        {
            return Resultado.Fallo<CopiaPreciosEspecialesDto>(existe.Error);
        }

        if (origen == destino)
        {
            return Resultado.Fallo<CopiaPreciosEspecialesDto>(Error.Validacion("precios_especiales.mismo_origen", "Elige otro cliente u otro tipo del que copiar los precios."));
        }

        int copiados = 0, yaTenia = 0;
        foreach (var suya in await _tarifas.EspecialesAsync(origen.ClienteId, origen.TipoClienteId, ct).ConfigureAwait(false))
        {
            var lineas = await _tarifas.LineasAsync(suya.Id, ct).ConfigureAwait(false);
            if (lineas.Count == 0)
            {
                continue;
            }

            var hoja = await AbrirHojaAsync(grupoId, empresaId, destino, suya.EmpresaId is not null,
                new FichaPreciosEspeciales(suya.FechaInicio, suya.FechaFin, null, suya.Divisa, suya.PreciosConIva, suya.PermiteCambiarPrecio, suya.SumaDescuentos), ct).ConfigureAwait(false);
            if (hoja.EsFallo)
            {
                return Resultado.Fallo<CopiaPreciosEspecialesDto>(hoja.Error);
            }

            if (hoja.Valor.Divisa != suya.Divisa || hoja.Valor.PreciosConIva != suya.PreciosConIva)
            {
                return Resultado.Fallo<CopiaPreciosEspecialesDto>(Error.Validacion("precios_especiales.otra_divisa",
                    $"No se pueden copiar: sus precios están en {Describir(suya)} y los de «{existe.Valor.Nombre}» no se pueden mezclar con los que ya hay en {Describir(hoja.Valor)}."));
            }

            var actuales = (await _tarifas.LineasAsync(hoja.Valor.Id, ct).ConfigureAwait(false)).Select(l => (l.ProductoId, l.FamiliaId)).ToHashSet();
            foreach (var linea in lineas)
            {
                if (actuales.Contains((linea.ProductoId, linea.FamiliaId)))
                {
                    yaTenia++;
                }
                else if (linea.ParaTarifa(hoja.Valor, Hoy, _reloj) is { } copia)
                {
                    _tarifas.AgregarLinea(copia);
                    _tarifas.Registrar(CambioPrecioVenta.Entre(copia, FotoPrecios.Vacia, FotoPrecios.De(copia), ProcesoPrecio.Copia, autor, _reloj.AhoraUtc));
                    copiados++;
                }
            }
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(new CopiaPreciosEspecialesDto(copiados, yaTenia));
    }

    /// <summary>Qué clientes y qué tipos de cliente tienen un precio especial para ese artículo: suyo, de su familia o de todos.</summary>
    public async Task<Resultado<IReadOnlyList<PrecioEspecialDeArticuloDto>>> DeArticuloAsync(Guid grupoId, Guid empresaId, Guid productoId, CancellationToken ct = default)
    {
        if (await _productos.ObtenerAsync(productoId, ct).ConfigureAwait(false) is not { } articulo)
        {
            return Resultado.Fallo<IReadOnlyList<PrecioEspecialDeArticuloDto>>(Error.NoEncontrado("producto.no_encontrado", "El producto no existe."));
        }

        var especiales = await _precios.EnEspecialesAsync(grupoId, empresaId, articulo, ct).ConfigureAwait(false);
        var clientes = await _clientes.ClientesAsync(especiales.Select(e => e.Especial.ClienteId).OfType<Guid>().ToList(), ct).ConfigureAwait(false);
        var tipos = await _clientes.TiposAsync(especiales.Select(e => e.Especial.TipoClienteId).OfType<Guid>().ToList(), ct).ConfigureAwait(false);
        return Resultado.Ok<IReadOnlyList<PrecioEspecialDeArticuloDto>>(especiales.Select(e =>
            {
                var t = e.Especial;
                var (codigo, nombre) = t.ClienteId is { } c ? clientes.GetValueOrDefault(c) : (null, tipos.GetValueOrDefault(t.TipoClienteId!.Value)!);
                return new PrecioEspecialDeArticuloDto(t.Id, t.ClienteId, t.TipoClienteId, nombre ?? "", codigo, t.Divisa, t.PreciosConIva, t.EmpresaId is not null, t.EstaVigente(Hoy), e.Linea);
            })
            .Where(p => p.Nombre.Length > 0)
            .OrderBy(p => p.Linea.Ambito).ThenBy(p => p.ClienteId is null).ThenBy(p => p.Nombre, StringComparer.OrdinalIgnoreCase).ToList());
    }

    private async Task<HojaPreciosEspecialesDto?> HojaAsync(Guid empresaId, Tarifa? t, CancellationToken ct) => t is null ? null
        : new HojaPreciosEspecialesDto(t.Id, t.FechaInicio, t.FechaFin, t.Descripcion, t.Divisa, t.PreciosConIva, t.PermiteCambiarPrecio, t.SumaDescuentos, t.EstaVigente(Hoy),
            (await _precios.LineasAsync(empresaId, t.Id, ct).ConfigureAwait(false)).Valor, t.ActualizadoEn);

    // Los del dueño en la empresa o en el grupo; si aún no tiene, unos nuevos con esa ficha, sin guardar.
    private async Task<Resultado<Tarifa>> AbrirHojaAsync(Guid grupoId, Guid empresaId, DuenoPrecios dueno, bool soloEmpresa, FichaPreciosEspeciales ficha, CancellationToken ct)
    {
        var existe = await DuenoAsync(empresaId, dueno, ct).ConfigureAwait(false);
        if (existe.EsFallo)
        {
            return Resultado.Fallo<Tarifa>(existe.Error);
        }

        Guid? empresa = soloEmpresa ? empresaId : null;
        if ((await _tarifas.EspecialesAsync(dueno.ClienteId, dueno.TipoClienteId, ct).ConfigureAwait(false)).FirstOrDefault(t => t.EmpresaId == empresa) is { } hay)
        {
            return Resultado.Ok(hay);
        }

        var nueva = Tarifa.Especial(grupoId, dueno, empresa, ficha, _reloj);
        if (nueva.EsCorrecto)
        {
            _tarifas.Agregar(nueva.Valor);
        }

        return nueva;
    }

    private async Task<Resultado<(string Nombre, ClienteDeVenta? Cliente)>> DuenoAsync(Guid empresaId, DuenoPrecios dueno, CancellationToken ct)
    {
        if (!dueno.EsValido)
        {
            return Resultado.Fallo<(string, ClienteDeVenta?)>(Error.Validacion("precios_especiales.sin_dueno", "Los precios especiales son de un cliente o de un tipo de cliente."));
        }

        if (dueno.ClienteId is { } clienteId)
        {
            return await _clientes.ObtenerAsync(empresaId, clienteId, ct).ConfigureAwait(false) is { } cliente
                ? Resultado.Ok<(string, ClienteDeVenta?)>((cliente.Nombre, cliente))
                : Resultado.Fallo<(string, ClienteDeVenta?)>(Error.NoEncontrado("cliente.no_encontrado", "El cliente no existe."));
        }

        var tipo = dueno.TipoClienteId!.Value;
        return (await _clientes.TiposAsync([tipo], ct).ConfigureAwait(false)).TryGetValue(tipo, out var nombre)
            ? Resultado.Ok<(string, ClienteDeVenta?)>((nombre, null))
            : Resultado.Fallo<(string, ClienteDeVenta?)>(Error.NoEncontrado("tipo_tercero.no_encontrado", "El tipo de cliente no existe."));
    }

    private static string Describir(Tarifa t) => t.Divisa + (t.PreciosConIva ? " con IVA" : " sin IVA");
}
