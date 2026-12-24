using AlxorCore.Nucleo.Aplicacion;
using System.Globalization;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Organizacion.Aplicacion.Modelos;
using AlxorCore.Organizacion.Aplicacion.Puertos;
using AlxorCore.Organizacion.Dominio;

namespace AlxorCore.Organizacion.Aplicacion;

/// <summary>
/// Datos de una forma de pago (crear/actualizar). <paramref name="Codigo"/> vacío = el siguiente libre;
/// <paramref name="Tramos"/> con días y porcentaje sustituye a los plazos iguales; <paramref name="Activo"/>
/// null = no cambia (false la desactiva, true la vuelve a dejar disponible), y también <paramref name="NombreEnIdiomas"/>
/// (su nombre en los otros idiomas de los documentos, por código de idioma).
/// </summary>
public sealed record DatosFormaPago(string Nombre, bool GeneraVencimiento, int DiasVencimiento, bool RegistrarPagoAutomatico, int NumeroPlazos = 1, int DiasEntrePlazos = 0, int? DiaPagoFijo = null,
    string? Codigo = null, MedioPago Medio = MedioPago.NoIndicado, UsoFormaPago Uso = UsoFormaPago.Ambos, bool FinDeMes = false, IReadOnlyList<TramoVencimiento>? Tramos = null, bool? Activo = null,
    IReadOnlyDictionary<string, string?>? NombreEnIdiomas = null);

/// <summary>Un vencimiento de la simulación de una forma de pago: su número, fecha, importe y parte del total.</summary>
public sealed record VencimientoSimuladoDto(int Numero, DateOnly Fecha, decimal Importe, decimal Porcentaje);

/// <summary>Resultado de simular una forma de pago sobre un importe y una fecha: sus vencimientos y el resumen.</summary>
public sealed record SimulacionFormaPagoDto(string ResumenPlazos, IReadOnlyList<VencimientoSimuladoDto> Vencimientos);

/// <summary>Lista las formas de pago de la empresa activa; con <c>uso</c>, solo las que valen para cobros o para pagos.</summary>
public sealed class ListarFormasPago
{
    private readonly IConsultaFormasPago _consulta;

    public ListarFormasPago(IConsultaFormasPago consulta) => _consulta = consulta;

    public async Task<IReadOnlyList<FormaPagoDto>> EjecutarAsync(Guid empresaId, bool incluirInactivas = false, UsoFormaPago? uso = null, CancellationToken ct = default)
    {
        var formas = await _consulta.ListarAsync(empresaId, incluirInactivas, ct).ConfigureAwait(false);
        return uso switch
        {
            UsoFormaPago.Cobros => formas.Where(f => MediosPago.ValeParaCobros(f.Uso)).ToList(),
            UsoFormaPago.Pagos => formas.Where(f => MediosPago.ValeParaPagos(f.Uso)).ToList(),
            _ => formas,
        };
    }
}

/// <summary>
/// Calcula, sin guardar nada, los vencimientos que daría una forma de pago (guardada o en edición) para un importe
/// y una fecha: el mismo cálculo que al facturar o registrar un gasto, salvo los días de pago del tercero.
/// </summary>
public static class SimuladorFormaPago
{
    public static Resultado<SimulacionFormaPagoDto> Simular(DatosFormaPago datos, decimal importe, DateOnly fecha)
    {
        ArgumentNullException.ThrowIfNull(datos);
        if (importe <= 0m)
        {
            return Resultado.Fallo<SimulacionFormaPagoDto>(Error.Validacion("forma_pago.simulacion_importe", "Indica un importe mayor que cero para ver los vencimientos."));
        }

        var forma = FormaPago.Crear(Guid.Empty, string.IsNullOrWhiteSpace(datos.Nombre) ? "Simulación" : datos.Nombre, datos.GeneraVencimiento, datos.DiasVencimiento,
            datos.RegistrarPagoAutomatico, datos.NumeroPlazos, datos.DiasEntrePlazos, datos.DiaPagoFijo, datos.Medio, datos.Uso, datos.FinDeMes, datos.Tramos);
        if (forma.EsFallo)
        {
            return Resultado.Fallo<SimulacionFormaPagoDto>(forma.Error);
        }

        var importeRedondeado = Redondeo.Dos(importe);
        var vencimientos = forma.Valor.CalcularVencimientos(importeRedondeado, fecha)
            .Select((v, i) => new VencimientoSimuladoDto(i + 1, v.Fecha, v.Importe, Redondeo.Dos(v.Importe * 100m / importeRedondeado)))
            .ToList();
        return Resultado.Ok(new SimulacionFormaPagoDto(forma.Valor.ResumenPlazos, vencimientos));
    }
}

/// <summary>Crea o actualiza una forma de pago.</summary>
public sealed class GuardarFormaPago
{
    private readonly IRepositorioFormasPago _formas;
    private readonly IUnidadDeTrabajoOrganizacion _unidad;

    public GuardarFormaPago(IRepositorioFormasPago formas, IUnidadDeTrabajoOrganizacion unidad)
    {
        _formas = formas;
        _unidad = unidad;
    }

    public async Task<Resultado<FormaPagoDto>> EjecutarAsync(Guid empresaId, Guid? id, DatosFormaPago datos, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(datos);

        var codigo = FormaPago.NormalizarCodigo(datos.Codigo);
        if (codigo.EsFallo)
        {
            return Resultado.Fallo<FormaPagoDto>(codigo.Error);
        }

        await _unidad.BloquearAsync(Turnos.De("forma_pago", empresaId), ct).ConfigureAwait(false);
        var todas = await _formas.ListarAsync(empresaId, incluirInactivas: true, ct).ConfigureAwait(false);
        FormaPago forma;
        if (id is { } formaId)
        {
            var existente = await _formas.ObtenerAsync(formaId, ct).ConfigureAwait(false);
            if (existente is null || existente.EmpresaId != empresaId)
            {
                return Resultado.Fallo<FormaPagoDto>(Error.NoEncontrado("forma_pago.no_encontrada", "La forma de pago no existe."));
            }

            var r = existente.Actualizar(datos.Nombre, datos.GeneraVencimiento, datos.DiasVencimiento, datos.RegistrarPagoAutomatico, datos.NumeroPlazos, datos.DiasEntrePlazos, datos.DiaPagoFijo,
                datos.Medio, datos.Uso, datos.FinDeMes, datos.Tramos);
            if (r.EsFallo)
            {
                return Resultado.Fallo<FormaPagoDto>(r.Error);
            }

            forma = existente;
        }
        else
        {
            var creada = FormaPago.Crear(empresaId, datos.Nombre, datos.GeneraVencimiento, datos.DiasVencimiento, datos.RegistrarPagoAutomatico, datos.NumeroPlazos, datos.DiasEntrePlazos, datos.DiaPagoFijo,
                datos.Medio, datos.Uso, datos.FinDeMes, datos.Tramos);
            if (creada.EsFallo)
            {
                return Resultado.Fallo<FormaPagoDto>(creada.Error);
            }

            forma = creada.Valor;
        }

        if (datos.NombreEnIdiomas is { } nombres && forma.EstablecerNombreEnIdiomas(nombres) is { EsFallo: true } traducido)
        {
            return Resultado.Fallo<FormaPagoDto>(traducido.Error);
        }

        // Código: el indicado (único en la empresa, también entre las desactivadas) o, sin él, el que ya tenía o el siguiente libre.
        var otras = todas.Where(f => f.Id != forma.Id).ToList();
        if (codigo.Valor is { } indicado)
        {
            var repetida = otras.FirstOrDefault(f => string.Equals(f.Codigo, indicado, StringComparison.OrdinalIgnoreCase));
            if (repetida is not null)
            {
                return Resultado.Fallo<FormaPagoDto>(Error.Conflicto("forma_pago.codigo_repetido", $"El código «{indicado}» ya es de la forma de pago «{repetida.Nombre}»."));
            }

            forma.EstablecerCodigo(indicado);
        }
        else if (string.IsNullOrEmpty(forma.Codigo))
        {
            forma.EstablecerCodigo(SiguienteCodigo(otras.Select(f => f.Codigo)));
        }

        if (datos.Activo == false)
        {
            forma.Desactivar();
        }
        else if (datos.Activo == true)
        {
            forma.Reactivar();
        }

        if (id is null)
        {
            _formas.Agregar(forma);
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(FormaPagoDto.Desde(forma));
    }

    /// <summary>El siguiente código numérico libre (01, 02… 10, 11…), a partir del mayor de los numéricos.</summary>
    public static string SiguienteCodigo(IEnumerable<string?> existentes)
    {
        var usados = existentes.Where(c => !string.IsNullOrEmpty(c)).Select(c => c!).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var mayor = usados.Select(c => int.TryParse(c, NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : 0).DefaultIfEmpty(0).Max();
        var siguiente = mayor + 1;
        while (usados.Contains(siguiente.ToString("00", CultureInfo.InvariantCulture)))
        {
            siguiente++;
        }

        return siguiente.ToString("00", CultureInfo.InvariantCulture);
    }
}

/// <summary>Desactiva una forma de pago (no se borra para preservar el histórico de documentos).</summary>
public sealed class EliminarFormaPago
{
    private readonly IRepositorioFormasPago _formas;
    private readonly IUnidadDeTrabajoOrganizacion _unidad;

    public EliminarFormaPago(IRepositorioFormasPago formas, IUnidadDeTrabajoOrganizacion unidad)
    {
        _formas = formas;
        _unidad = unidad;
    }

    public async Task<Resultado> EjecutarAsync(Guid empresaId, Guid id, CancellationToken ct = default)
    {
        var forma = await _formas.ObtenerAsync(id, ct).ConfigureAwait(false);
        if (forma is null || forma.EmpresaId != empresaId)
        {
            return Resultado.Fallo(Error.NoEncontrado("forma_pago.no_encontrada", "La forma de pago no existe."));
        }

        forma.Desactivar();
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok();
    }
}
