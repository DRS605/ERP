using AlxorCore.Documentos.Aplicacion;
using AlxorCore.Gastos.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Organizacion.Aplicacion.Puertos;
using AlxorCore.Terceros.Aplicacion;

namespace AlxorCore.Api.Comun;

/// <summary>
/// Caso de uso: imprimir el recibo de compensación del REAGP o la autofactura que la empresa expidió por un gasto. Junta
/// el gasto, los datos del titular (su ficha de proveedor y, si se le compra como agricultor, su nº de socio) y los de la
/// empresa.
/// </summary>
public sealed class ImpresoDocumentoCompra
{
    private readonly IRepositorioGastos _gastos;
    private readonly IConsultaProveedores _proveedores;
    private readonly IConsultaAgricultores _agricultores;
    private readonly IConsultaEmpresas _empresas;
    private readonly IGeneradorPdfDocumentoCompra _generador;

    public ImpresoDocumentoCompra(IRepositorioGastos gastos, IConsultaProveedores proveedores, IConsultaAgricultores agricultores, IConsultaEmpresas empresas,
        IGeneradorPdfDocumentoCompra generador)
    {
        _gastos = gastos;
        _proveedores = proveedores;
        _agricultores = agricultores;
        _empresas = empresas;
        _generador = generador;
    }

    public async Task<Resultado<DocumentoPdf>> EjecutarAsync(Guid empresaId, Guid gastoId, CancellationToken ct = default)
    {
        var registrado = await _gastos.ObtenerPorIdAsync(gastoId, ct).ConfigureAwait(false);
        if (registrado is null || registrado.EmpresaId != empresaId)
        {
            return Resultado.Fallo<DocumentoPdf>(Error.NoEncontrado("gasto.no_encontrado", "El gasto no existe."));
        }

        var gasto = GastoDto.Desde(registrado);
        if (string.IsNullOrEmpty(gasto.DocumentoExpedido) || string.IsNullOrEmpty(gasto.NumeroFacturaProveedor))
        {
            return Resultado.Fallo<DocumentoPdf>(Error.Conflicto("gasto.sin_documento",
                "Este gasto no tiene recibo de compensación ni autofactura: la factura la expide el proveedor."));
        }

        var empresa = await _empresas.ObtenerAsync(empresaId, ct).ConfigureAwait(false);
        if (empresa is null)
        {
            return Resultado.Fallo<DocumentoPdf>(Error.NoEncontrado("empresa.no_encontrada", "La empresa no existe."));
        }

        var proveedor = gasto.ProveedorId is { } pid ? await _proveedores.ObtenerAsync(pid, ct).ConfigureAwait(false) : null;
        var agricultor = proveedor?.AgricultorId is { } aid ? await _agricultores.ObtenerAsync(aid, ct).ConfigureAwait(false) : null;
        var autofactura = string.Equals(gasto.DocumentoExpedido, nameof(Gastos.Dominio.DocumentoExpedido.Autofactura), StringComparison.Ordinal);

        // La que sustituye a otra lleva sus importes enteros: lo registrado es la diferencia.
        var filas = gasto.PorImpuesto().Where(d => !d.DeRectificada).ToList();
        var quita = gasto.PorImpuesto().Where(d => d.DeRectificada).ToList();
        var sustituido = gasto.Rectificacion?.Sustituido;
        var impreso = new DocumentoCompraImpresoDto(
            autofactura, gasto.NumeroFacturaProveedor, gasto.Fecha, gasto.LugarOperacion, gasto.Concepto,
            proveedor?.Nombre ?? gasto.ProveedorTexto ?? string.Empty, gasto.ProveedorNif, proveedor is null ? null : Domicilio(proveedor),
            agricultor is { EsSocio: true } ? agricultor.NumeroSocio : null,
            sustituido is null ? gasto.BaseImponible : filas.Sum(d => d.Base), gasto.CodigoIva, gasto.PorcentajeIva, sustituido is null ? gasto.CuotaIva : filas.Sum(d => d.Cuota),
            gasto.PorcentajeIrpf, gasto.RetencionIrpf + (sustituido?.Retencion ?? 0m), gasto.ClaveRetencion, gasto.Total + (sustituido?.Total ?? 0m),
            string.Equals(gasto.Estado, nameof(Gastos.Dominio.EstadoGasto.Anulado), StringComparison.Ordinal), gasto.FirmadoEn)
        {
            Lineas = gasto.Lineas is [{ Cantidad: 1m }] ? []
                : gasto.Lineas.Where(l => !l.Suplido).Select(l => new LineaDocumentoCompra(l.Descripcion, l.Cantidad, l.Unidad, l.Cantidad == 0m ? l.Base : Redondeo.PrecioLinea(l.Base / l.Cantidad), l.PorcentajeIva, l.Base)).ToList(),
            Impuestos = filas.Select(d => (d.PorcentajeIva, d.Base, d.Cuota)).ToList(),
            Rectificacion = gasto.Rectificacion is not { } r ? null : new RectificacionImpresa(r.Sustituye,
                string.Join(": ", new[] { Gastos.Dominio.RectificacionCompra.NombreDe(r.Causa), r.Explicacion }.Where(t => !string.IsNullOrWhiteSpace(t))),
                r.Facturas.Select(f => (f.Numero, f.Fecha)).ToList(), r.Desde, r.Hasta, sustituido is null ? null : -quita.Sum(d => d.Base), sustituido is null ? null : -quita.Sum(d => d.Cuota)),
        };

        var bytes = _generador.Generar(impreso, empresa);
        var nombre = (autofactura ? "autofactura-" : "recibo-compensacion-") + gasto.NumeroFacturaProveedor.Replace('/', '-') + ".pdf";
        return Resultado.Ok(new DocumentoPdf(nombre, bytes));
    }

    /// <summary>Domicilio en una línea: «Calle, 46000 Población (Provincia)».</summary>
    internal static string? Domicilio(ProveedorDto p)
    {
        var partes = new List<string>();
        if (!string.IsNullOrWhiteSpace(p.Calle)) partes.Add(p.Calle.Trim());
        var loc = string.Join(" ", new[] { p.CodigoPostal, p.Poblacion }.Where(s => !string.IsNullOrWhiteSpace(s)).Select(s => s.Trim()));
        if (!string.IsNullOrWhiteSpace(p.Provincia) && !string.IsNullOrWhiteSpace(loc) && !string.Equals(p.Provincia.Trim(), p.Poblacion?.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            loc += $" ({p.Provincia.Trim()})";
        }

        if (!string.IsNullOrWhiteSpace(loc)) partes.Add(loc);
        return partes.Count == 0 ? null : string.Join(", ", partes);
    }
}
