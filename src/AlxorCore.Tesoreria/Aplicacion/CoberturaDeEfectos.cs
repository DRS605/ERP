using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Tesoreria.Dominio;

namespace AlxorCore.Tesoreria.Aplicacion;

/// <summary>Un vencimiento que se va a documentar.</summary>
internal sealed record VencimientoCubierto(DatosPartidaEfecto Partida, DateOnly Vence, Guid? TerceroId, string Tercero, Guid? CuentaBancariaId);

/// <summary>Reparte unos vencimientos entre varios efectos.</summary>
public static class RepartoEfectos
{
    /// <summary>Cada efecto cubre lo que vence antes. Los abonos se descuentan en el primero.</summary>
    /// <param name="importes">Los de los efectos, que suman lo mismo que las partidas.</param>
    public static IReadOnlyList<IReadOnlyList<DatosPartidaEfecto>> Repartir(IEnumerable<(DatosPartidaEfecto Partida, DateOnly Vence)> partidas, IReadOnlyList<decimal> importes)
    {
        ArgumentNullException.ThrowIfNull(partidas);
        ArgumentNullException.ThrowIfNull(importes);
        var cola = new LinkedList<DatosPartidaEfecto>(partidas.OrderBy(p => p.Partida.Importe >= 0m).ThenBy(p => p.Vence).ThenBy(p => p.Partida.Referencia, StringComparer.Ordinal).ThenBy(p => p.Partida.NumeroVencimiento)
            .Select(p => p.Partida));
        var repartidas = new List<IReadOnlyList<DatosPartidaEfecto>>();
        foreach (var importe in importes)
        {
            var (falta, suyas) = (Redondeo.Dos(importe), new List<DatosPartidaEfecto>());
            while (cola.First is { Value: var p } && (falta > 0m || p.Importe < 0m))
            {
                var toma = p.Importe < 0m ? p.Importe : Math.Min(falta, p.Importe);
                suyas.Add(p with { Importe = toma });
                falta = Redondeo.Dos(falta - toma);
                cola.RemoveFirst();
                if (toma != p.Importe)
                {
                    cola.AddFirst(p with { Importe = Redondeo.Dos(p.Importe - toma) });
                }
            }

            repartidas.Add(suyas);
        }

        return repartidas;
    }
}

/// <summary>Lo que queda libre de unos vencimientos para documentarlo con un efecto.</summary>
public sealed class CoberturaDeEfectos
{
    private readonly LectorDocumentos _documentos;
    private readonly IRepositorioMovimientos _movimientos;
    private readonly IRepositorioRemesas _remesas;

    public CoberturaDeEfectos(LectorDocumentos documentos, IRepositorioMovimientos movimientos, IRepositorioRemesas remesas) => (_documentos, _movimientos, _remesas) = (documentos, movimientos, remesas);

    /// <summary>Lo pendiente de un plazo que no está en una remesa ni en otro efecto. En negativo, si es un abono.</summary>
    /// <param name="salvo">Los efectos que no se cuentan, porque se sustituyen.</param>
    private async Task<decimal> LibreAsync(Guid empresaId, DocumentoDeTesoreria d, int plazo, IReadOnlyCollection<Guid> salvo, CancellationToken ct)
    {
        var liquidado = await _movimientos.SumaAsync(d.Tipo, d.Id, ct).ConfigureAwait(false);
        var (falta, pendiente) = (Redondeo.Dos(d.Total - liquidado), 0m);
        if (falta < 0m)
        {
            // Un abono va entero, como si tuviera un solo vencimiento.
            pendiente = plazo == 1 ? falta : 0m;
        }
        else
        {
            var pagado = ConsultarSaldo.Asignado(await _movimientos.ListarAsync(d.Tipo, d.Id, ct).ConfigureAwait(false));
            pendiente = RepartoVencimientos.Calcular(d.Plazos, liquidado, pagado.Euros).Where(p => p.Numero == plazo).Sum(p => p.Pendiente);
        }

        var ocupado = (await _remesas.LineasVivasAsync(empresaId, [d.Id], ct).ConfigureAwait(false))
            .Where(l => l.Tipo == d.Tipo && l.NumeroVencimiento == plazo && l.PorCargar && !(l.EfectoId is { } suyo && salvo.Contains(suyo))).Sum(l => l.Importe);
        return Redondeo.Dos(pendiente - ocupado);
    }

    /// <summary>Si otro efecto o una remesa tiene algo de un documento.</summary>
    internal async Task<bool> OcupadoAsync(Guid empresaId, Guid documentoId, Guid salvo, CancellationToken ct) =>
        (await _remesas.LineasVivasAsync(empresaId, [documentoId], ct).ConfigureAwait(false)).Any(l => l.PorCargar && l.EfectoId != salvo);

    /// <summary>Comprueba que unos vencimientos se pueden documentar con el importe pedido.</summary>
    internal async Task<Resultado<List<VencimientoCubierto>>> CubrirAsync(Guid empresaId, SentidoMovimiento sentido, IReadOnlyList<VencimientoDeEfecto> pedidos, DateOnly fecha, IReadOnlyCollection<Guid> salvo, CancellationToken ct)
    {
        if (pedidos.Count == 0)
        {
            return Fallo(Error.Validacion("efecto.sin_vencimientos", "Selecciona al menos un vencimiento."));
        }

        if (pedidos.GroupBy(p => (p.Tipo, p.DocumentoId, p.Numero)).Any(g => g.Count() > 1))
        {
            return Fallo(Error.Validacion("efecto.vencimiento_repetido", "Cada vencimiento debe aparecer una sola vez y con su importe."));
        }

        var cubiertos = new List<VencimientoCubierto>();
        foreach (var p in pedidos)
        {
            var leido = await _documentos.ParaSaldarAsync(empresaId, p.Tipo, p.DocumentoId, fecha, ct).ConfigureAwait(false);
            if (leido.EsFallo)
            {
                return Fallo(leido.Error);
            }

            var d = leido.Valor;
            if (d.Sentido != sentido)
            {
                return Fallo(Error.Validacion("efecto.sentido_no_valido", sentido == SentidoMovimiento.Pago ? $"{d.Numero} es un documento por cobrar: no se paga con un efecto de la empresa."
                    : $"{d.Numero} es un documento por pagar: no se cobra con un efecto recibido."));
            }

            if (d.TotalDivisa is not null)
            {
                return Fallo(Error.Conflicto("efecto.divisa", $"{d.Numero} está en {d.Divisa}: los efectos se registran en euros."));
            }

            if (d.Plazos.FirstOrDefault(v => v.Numero == p.Numero) is not { } plazo)
            {
                return Fallo(Error.Validacion("efecto.vencimiento_no_valido", $"{d.Numero} no tiene el vencimiento {p.Numero}."));
            }

            var cual = d.Plazos.Count > 1 ? $"el vencimiento {p.Numero} de {d.Numero}" : d.Numero;
            var libre = await LibreAsync(empresaId, d, p.Numero, salvo, ct).ConfigureAwait(false);
            var importe = Redondeo.Dos(p.Importe ?? libre);
            if (libre == 0m)
            {
                return Fallo(Error.Conflicto("efecto.sin_pendiente", $"{char.ToUpperInvariant(cual[0]) + cual[1..]} no tiene importe pendiente sin remesar ni documentar."));
            }

            if (importe == 0m || Math.Sign(importe) != Math.Sign(libre) || Math.Abs(importe) > Math.Abs(libre))
            {
                return Fallo(Error.Conflicto("efecto.importe_excesivo", $"De {cual} se pueden documentar {Redondeo.Formatear(libre)} €."));
            }

            cubiertos.Add(new VencimientoCubierto(new DatosPartidaEfecto(d.Tipo, d.Id, p.Numero, d.Plazos.Count, d.Numero, importe), plazo.Fecha, d.TerceroId, d.Tercero ?? string.Empty, d.CuentaBancariaId));
        }

        return cubiertos.Select(c => (c.TerceroId, Nombre: c.TerceroId is null ? c.Tercero.ToUpperInvariant() : null)).Distinct().Count() > 1
            ? Fallo(Error.Validacion("efecto.varios_terceros", "Los vencimientos de un efecto deben ser del mismo cliente o proveedor.")) : Resultado.Ok(cubiertos);

        static Resultado<List<VencimientoCubierto>> Fallo(Error error) => Resultado.Fallo<List<VencimientoCubierto>>(error);
    }

    /// <summary>Por qué un efecto no puede volver a ocupar sus vencimientos. Null si puede.</summary>
    internal async Task<Error?> NoVuelveAsync(Efecto efecto, CancellationToken ct)
    {
        foreach (var p in efecto.Partidas)
        {
            var libre = await _documentos.LeerAsync(efecto.EmpresaId, p.TipoDocumento, p.DocumentoId, ct).ConfigureAwait(false) is { } d ? await LibreAsync(efecto.EmpresaId, d, p.NumeroVencimiento, [efecto.Id], ct).ConfigureAwait(false) : 0m;
            if (p.Importe < 0m ? libre > p.Importe : libre < p.Importe)
            {
                return Error.Conflicto("efecto.vencimiento_ocupado", $"{p.Descripcion} ya se ha saldado, remesado o documentado con otro efecto después de la devolución.");
            }
        }

        return null;
    }
}
