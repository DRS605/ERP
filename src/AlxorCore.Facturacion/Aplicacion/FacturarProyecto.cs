using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;

namespace AlxorCore.Facturacion.Aplicacion;

/// <summary>
/// Datos para facturar un proyecto. <paramref name="PorcentajeMargen"/> es el recargo sobre el coste
/// imputado (0 = facturar a coste); el margen real del proyecto será el ingreso facturado menos el coste.
/// </summary>
public sealed record FacturarProyectoComando(
    decimal PorcentajeMargen = 0m, string CodigoIva = "IVA21",
    DateOnly? FechaEmision = null, int? DiasVencimiento = null, Guid? FormaPagoId = null);

/// <summary>
/// Factura un proyecto: genera una <b>factura real</b> (con toda su maquinaria: numeración, VeriFactu,
/// vencimientos, contabilización) a partir del coste imputado agrupado por tipo (mano de obra, materiales
/// y gastos), aplicando el margen indicado, y la enlaza al proyecto para registrar su ingreso.
/// </summary>
public sealed class FacturarProyecto
{
    private readonly IProyectosFacturacion _proyectos;
    private readonly EmitirFactura _emitir;

    public FacturarProyecto(IProyectosFacturacion proyectos, EmitirFactura emitir)
    {
        _proyectos = proyectos;
        _emitir = emitir;
    }

    public async Task<Resultado<FacturaDto>> EjecutarAsync(Guid empresaId, Guid proyectoId, FacturarProyectoComando comando, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(comando);

        var proyecto = await _proyectos.ObtenerFacturableAsync(empresaId, proyectoId, ct).ConfigureAwait(false);
        if (proyecto is null)
        {
            return Resultado.Fallo<FacturaDto>(Error.NoEncontrado("proyecto.no_encontrado", "El proyecto no existe."));
        }

        if (proyecto.YaFacturado)
        {
            return Resultado.Fallo<FacturaDto>(Error.Conflicto("proyecto.ya_facturado", "El proyecto ya está facturado."));
        }

        if (proyecto.Estado == "Cancelado")
        {
            return Resultado.Fallo<FacturaDto>(Error.Conflicto("proyecto.cancelado", "Un proyecto cancelado no se puede facturar."));
        }

        if (proyecto.ClienteId is not { } clienteId)
        {
            return Resultado.Fallo<FacturaDto>(Error.Validacion("proyecto.sin_cliente", "Asigna un cliente al proyecto antes de facturarlo."));
        }

        var factor = 1m + comando.PorcentajeMargen / 100m;
        var codigoIva = string.IsNullOrWhiteSpace(comando.CodigoIva) ? "IVA21" : comando.CodigoIva;

        var lineas = new List<LineaComando>();
        void Agregar(string concepto, decimal coste, bool servicio)
        {
            var baseLinea = Math.Round(coste * factor, 2, MidpointRounding.AwayFromZero);
            if (baseLinea > 0m)
            {
                lineas.Add(new LineaComando(1m, $"{concepto} — {proyecto.Nombre}", baseLinea, codigoIva, Servicio: servicio));
            }
        }

        // La mano de obra es prestación de servicios: no lleva recargo de equivalencia aunque el
        // cliente esté en el régimen (solo grava entregas de bienes).
        Agregar("Mano de obra", proyecto.CosteManoObra, servicio: true);
        Agregar("Materiales", proyecto.CosteMateriales, servicio: false);
        Agregar("Gastos", proyecto.CosteGastos, servicio: false);

        if (lineas.Count == 0)
        {
            return Resultado.Fallo<FacturaDto>(Error.Validacion("proyecto.sin_coste", "El proyecto no tiene coste imputado pendiente de facturar."));
        }

        var comandoFactura = new EmitirFacturaComando(clienteId, lineas, comando.FechaEmision,
            DiasVencimiento: comando.DiasVencimiento, FormaPagoId: comando.FormaPagoId) { Divisa = DivisasConocidas.Euro }; // sus costes están en euros

        var factura = await _emitir.EjecutarAsync(empresaId, comandoFactura, ct).ConfigureAwait(false);
        if (factura.EsFallo)
        {
            return Resultado.Fallo<FacturaDto>(factura.Error);
        }

        var marcado = await _proyectos.MarcarFacturadoAsync(empresaId, proyectoId, factura.Valor.Id, factura.Valor.BaseImponible, ct).ConfigureAwait(false);
        if (marcado.EsFallo)
        {
            return Resultado.Fallo<FacturaDto>(marcado.Error);
        }

        return Resultado.Ok(factura.Valor);
    }
}
