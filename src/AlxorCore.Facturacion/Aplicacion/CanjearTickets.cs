using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Organizacion.Aplicacion.Puertos;
using AlxorCore.Organizacion.Dominio;
using AlxorCore.Terceros.Aplicacion;
using AlxorCore.Terceros.Dominio;

namespace AlxorCore.Facturacion.Aplicacion;

/// <summary>Los tickets que se cambian por una sola factura completa, y quién la pide.</summary>
/// <param name="TicketIds">También valen las rectificativas de tickets que aún no están en ninguna factura.</param>
/// <param name="ClienteId">Null solo si lo que se cambia corrige a tickets que ya tienen su factura: va al mismo cliente.</param>
public sealed record CanjearTicketsComando(IReadOnlyList<Guid>? TicketIds, Guid? ClienteId = null);

/// <summary>La factura que saldría, sin emitirla.</summary>
/// <param name="Tickets">Los que se han elegido y las rectificativas que ya los corregían, que van con ellos.</param>
/// <param name="Pendiente">Lo que falta por cobrar de ellos: se sigue debiendo igual.</param>
public sealed record CanjePrevisto(string Serie, DateOnly Fecha, DateOnly FechaOperacion, Guid ClienteId, string Cliente, string? Nif, string? MencionFiscal, IReadOnlyList<TicketCanjeado> Tickets,
    IReadOnlyList<LineaCanjePrevista> Lineas, ImportesFactura Importes, IReadOnlyList<LineaCuadroImpuestos> Impuestos, decimal Pendiente, IReadOnlyList<string> Avisos);

/// <param name="Ticket">De cuál es, si hay varios.</param>
public sealed record LineaCanjePrevista(string? Ticket, string Descripcion, decimal Cantidad, decimal PrecioUnitario, decimal PorcentajeDescuento, decimal PorcentajeIva, decimal Base);

/// <summary>Un ticket que se puede cambiar por una factura.</summary>
/// <param name="Corregido">Lo que le han quitado, en negativo, o puesto las rectificativas que ya lo corrigen.</param>
/// <param name="Corrige">De una rectificativa, los tickets a los que corrige y que ya tienen su factura.</param>
public sealed record TicketCanjeable(Guid Id, string Numero, DateOnly Fecha, TimeOnly? Hora, Guid? ClienteId, string? Cliente, decimal Total, decimal Corregido, IReadOnlyList<string> Corrige);

/// <param name="HayMas">Hay más de los que se enseñan: conviene acotar la búsqueda.</param>
public sealed record ListaTicketsCanjeables(IReadOnlyList<TicketCanjeable> Tickets, bool HayMas);

/// <param name="Texto">En su número, en el del ticket al que sustituyen o en el nombre del cliente.</param>
/// <param name="ClienteId">Los suyos, sin los que no dicen de quién son.</param>
public sealed record FiltroTicketsCanjeables(string? Texto = null, Guid? ClienteId = null, DateOnly? Desde = null, DateOnly? Hasta = null)
{
    public const int Maximo = 100;
}

public interface IConsultaTicketsCanjeables
{
    /// <summary>Los que valen y no están en ninguna factura, y las rectificativas que han corregido a uno que ya la tiene. Del más reciente al más antiguo.</summary>
    Task<ListaTicketsCanjeables> ListarAsync(Guid empresaId, FiltroTicketsCanjeables filtro, CancellationToken ct = default);
}

/// <summary>
/// Caso de uso: cambiar uno o varios tickets por una <b>factura completa</b>, a nombre de quien la pide (Reglamento de facturación, arts. 7 y 15.6). No es otra venta ni otro
/// impuesto: la venta, su IVA, sus cobros y su mercancía siguen siendo los de los tickets, así que ni se contabiliza ni mueve existencias. Ante Hacienda es una F3, que dice a
/// qué simplificadas sustituye.
/// </summary>
public sealed class CanjearTickets
{
    private readonly IRepositorioFacturas _facturas;
    private readonly IConsultaClientes _clientes;
    private readonly IServicioNumeracion _numeracion;
    private readonly IResolverSerie _series;
    private readonly IConsultaEmpresas _empresas;
    private readonly IControlBloqueoDocumentos _control;
    private readonly IConsultaPagosDocumento _cobros;
    private readonly IUnidadDeTrabajoFacturacion _unidadDeTrabajo;
    private readonly TraduccionDocumentos _traduccion;
    private readonly IAvisosPeticion _avisos;
    private readonly IReloj _reloj;

    public CanjearTickets(IRepositorioFacturas facturas, IConsultaClientes clientes, IServicioNumeracion numeracion, IResolverSerie series, IConsultaEmpresas empresas, IControlBloqueoDocumentos control,
        IConsultaPagosDocumento cobros, IUnidadDeTrabajoFacturacion unidadDeTrabajo, TraduccionDocumentos traduccion, IAvisosPeticion avisos, IReloj reloj)
    {
        _facturas = facturas;
        _clientes = clientes;
        _numeracion = numeracion;
        _series = series;
        _empresas = empresas;
        _control = control;
        _cobros = cobros;
        _unidadDeTrabajo = unidadDeTrabajo;
        _traduccion = traduccion;
        _avisos = avisos;
        _reloj = reloj;
    }

    /// <param name="Provisional">Con todo menos su número.</param>
    private sealed record Preparado(IReadOnlyList<Factura> Tickets, ClienteFacturado Cliente, string? Idioma, string Serie, DateOnly Fecha, Factura Provisional, decimal Pendiente, IReadOnlyList<string> Avisos);

    /// <summary>La factura que saldría. No guarda nada.</summary>
    public async Task<Resultado<CanjePrevisto>> PreverAsync(Guid empresaId, CanjearTicketsComando comando, CancellationToken ct = default)
    {
        var preparado = await PrepararAsync(empresaId, comando, emitiendo: false, ct).ConfigureAwait(false);
        if (preparado.EsFallo)
        {
            return Resultado.Fallo<CanjePrevisto>(preparado.Error);
        }

        var (p, f) = (preparado.Valor, FacturaDto.Desde(preparado.Valor.Provisional));
        return Resultado.Ok(new CanjePrevisto(p.Serie, p.Fecha, f.FechaOperacion, f.ClienteId!.Value, f.ClienteNombre, f.ClienteNif, f.MencionFiscal, f.Canjeados,
            f.Lineas.Select(l => new LineaCanjePrevista(l.Ticket?.Numero, l.Descripcion, l.Cantidad, l.PrecioUnitario, l.PorcentajeDescuento, l.PorcentajeIva, l.Base)).ToList(),
            p.Provisional.Importes, f.Impuestos, p.Pendiente, p.Avisos));
    }

    public async Task<Resultado<FacturaDto>> EjecutarAsync(Guid empresaId, CanjearTicketsComando comando, CancellationToken ct = default)
    {
        var preparado = await PrepararAsync(empresaId, comando, emitiendo: true, ct).ConfigureAwait(false);
        if (preparado.EsFallo)
        {
            return Resultado.Fallo<FacturaDto>(preparado.Error);
        }

        // Todo comprobado: el número es lo último que se pide, para no dejar huecos en la serie.
        var p = preparado.Valor;
        var numero = await _numeracion.SiguienteAsync(empresaId, TipoDocumento.Factura, p.Fecha.Year, p.Serie, ct).ConfigureAwait(false);
        if (numero.EsFallo)
        {
            return Resultado.Fallo<FacturaDto>(numero.Error);
        }

        var emitida = Emitir(empresaId, new NumeroFactura(numero.Valor.Prefijo, numero.Valor.Ejercicio, numero.Valor.Numero), p.Fecha, p.Cliente, p.Tickets);
        if (emitida.EsFallo)
        {
            return Resultado.Fallo<FacturaDto>(emitida.Error);
        }

        var f = emitida.Valor;
        foreach (var ticket in p.Tickets)
        {
            if (ticket.CambiarPor(f) is { EsFallo: true } no)
            {
                return Resultado.Fallo<FacturaDto>(no.Error);
            }
        }

        await _traduccion.FijarAsync(f, p.Idioma, ct).ConfigureAwait(false);
        await RegistroVerifactu.AplicarAsync(empresaId, f, _empresas, _facturas, _reloj, ct).ConfigureAwait(false);
        _facturas.Agregar(f);
        await _unidadDeTrabajo.GuardarCambiosAsync(ct).ConfigureAwait(false);
        foreach (var aviso in p.Avisos)
        {
            _avisos.Avisar(aviso);
        }

        return Resultado.Ok(FacturaDto.Desde(f));
    }

    private async Task<Resultado<Preparado>> PrepararAsync(Guid empresaId, CanjearTicketsComando comando, bool emitiendo, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(comando);
        var leidos = await LeerAsync(empresaId, comando.TicketIds ?? [], emitiendo, ct).ConfigureAwait(false);
        if (leidos.EsFallo)
        {
            return Fallo(leidos.Error);
        }

        var (tickets, anteriores) = leidos.Valor;
        if (ReglasCanje.SePuedenCanjear(tickets) is { } noSePuede)
        {
            return Fallo(noSePuede);
        }

        if ((comando.ClienteId ?? (anteriores.Count > 0 ? anteriores[0].ClienteId : null)) is not { } clienteId)
        {
            return Fallo(Error.Validacion("canje.sin_cliente", "Di a nombre de quién va la factura."));
        }

        if (anteriores.FirstOrDefault(f => f.ClienteId != clienteId) is { } deOtro)
        {
            return Fallo(Error.Conflicto("canje.otro_cliente", $"Lo que se corrige está en la factura {deOtro.NumeroCompleto}, que es de {deOtro.ClienteNombre}: esta también tiene que ser a su nombre."));
        }

        // Si todo corrige a tickets que ya tienen su factura, esta va como aquella: con los mismos datos.
        ClienteFacturado cliente;
        var avisos = new List<string>();
        var ficha = await _clientes.ObtenerAsync(clienteId, ct).ConfigureAwait(false);
        if (anteriores.Count > 0 && tickets.All(t => t.MetodoRectificacion == MetodoRectificacion.Diferencias))
        {
            var suya = anteriores[^1];
            cliente = new ClienteFacturado(suya.ClienteId, suya.ClienteNombre, suya.ClienteNif, suya.ClienteCalle, suya.ClienteCodigoPostal, suya.ClientePoblacion, suya.ClienteProvincia, suya.Pais, suya.ActividadNegocioId);
        }
        else if (ficha is null)
        {
            return Fallo(Error.NoEncontrado("cliente.no_encontrado", "El cliente no existe."));
        }
        else if (!ficha.Activo)
        {
            return Fallo(TerceroDeBaja.Cliente(ficha.Nombre));
        }
        else if (ficha.EsPotencial)
        {
            return Fallo(CondicionesVentaCliente.ErrorPotencial(ficha));
        }
        else
        {
            cliente = new ClienteFacturado(ficha.Id, ficha.Nombre, ficha.NifEnDocumentos(), ficha.Calle, ficha.CodigoPostal, ficha.Poblacion, ficha.Provincia, ficha.Pais, ficha.ActividadNegocioId);
            avisos.AddRange(Avisos(ficha, tickets));
        }

        var pendiente = 0m;
        foreach (var ticket in tickets)
        {
            var falta = Redondeo.Dos(ticket.Total - await _cobros.TotalCobradoFacturaAsync(empresaId, ticket.Id, ct).ConfigureAwait(false));
            if (falta > 0m && ticket.ClienteId is { } debe && debe != clienteId)
            {
                return Fallo(Error.Conflicto("canje.debe_otro", $"Del ticket {ticket.NumeroCompleto} faltan por cobrar {Redondeo.Formatear(falta)} €, y los debe {ticket.ClienteNombre}: la factura tiene que ser a su nombre, o cóbraselos antes."));
            }

            pendiente += falta;
        }

        var fecha = _reloj.Hoy;
        if (!await _control.PermiteAsync(empresaId, TipoDocumento.Factura, fecha, ct).ConfigureAwait(false))
        {
            return Fallo(Error.Validacion("canje.periodo_bloqueado", "El periodo está cerrado para emitir facturas con fecha de hoy."));
        }

        // En el SII se declara en el mes de sus tickets, que ha de ser uno.
        if (tickets.Select(t => (t.FechaDevengo.Year, t.FechaDevengo.Month)).Distinct().Skip(1).Any()
            && (await _empresas.ObtenerAsync(empresaId, ct).ConfigureAwait(false))?.ModalidadFacturacion == ModalidadFacturacion.Sii)
        {
            return Fallo(Error.Validacion("canje.varios_meses", "La factura se declara en el SII en el mes de sus tickets: haz una con los de cada mes."));
        }

        var serie = await _series.ResolverPrefijoAsync(empresaId, TipoDocumento.Factura, clienteId, ct).ConfigureAwait(false);
        serie = string.IsNullOrWhiteSpace(serie) ? SerieNumeracion.PrefijoFacturaPorDefecto : serie.Trim().ToUpperInvariant();
        var provisional = Emitir(empresaId, new NumeroFactura(serie, fecha.Year, 0), fecha, cliente, tickets);
        return provisional.EsFallo ? Fallo(provisional.Error)
            : Resultado.Ok(new Preparado(tickets, cliente, ficha?.Idioma, serie, fecha, provisional.Valor, pendiente, avisos));

        static Resultado<Preparado> Fallo(Error error) => Resultado.Fallo<Preparado>(error);
    }

    /// <summary>Los tickets con las rectificativas que les cambian algo y aún no están en ninguna factura, y las facturas de los que ya la tienen y se corrigen aquí.</summary>
    /// <param name="reservar">Nadie más los cambia ni los corrige hasta que se guarde esta.</param>
    private async Task<Resultado<(List<Factura> Tickets, IReadOnlyList<Factura> Anteriores)>> LeerAsync(Guid empresaId, IReadOnlyList<Guid> pedidos, bool reservar, CancellationToken ct)
    {
        var ids = pedidos.Distinct().Order().ToList();
        if (ids.Count > ReglasCanje.TicketsMaximos)
        {
            return Fallo(Error.Validacion("canje.demasiados", $"En una factura no caben más de {ReglasCanje.TicketsMaximos} tickets."));
        }

        foreach (var id in reservar ? ids : [])
        {
            await _unidadDeTrabajo.BloquearAsync(Turnos.De("rectificar", id), ct).ConfigureAwait(false);
        }

        var tickets = (await _facturas.ListarPorIdsAsync(empresaId, ids, ct).ConfigureAwait(false)).ToList();
        if (tickets.Count != ids.Count)
        {
            return Fallo(Error.NoEncontrado("factura.no_encontrada", "Uno de los tickets no existe."));
        }

        var correcciones = await _facturas.ListarDiferenciasAsync(empresaId, ids, ct).ConfigureAwait(false);
        tickets.AddRange(correcciones.Where(c => c.CanjeadaEnId is null && !ids.Contains(c.Id)));

        // Una rectificativa puede corregir varios tickets: o van todos aquí, o ya tienen su factura.
        var estan = tickets.Select(t => t.Id).ToHashSet();
        var fuera = tickets.Where(t => t.MetodoRectificacion == MetodoRectificacion.Diferencias).SelectMany(t => t.Rectificadas.Select(r => (Correccion: t, r.Id))).Where(x => !estan.Contains(x.Id)).ToList();
        var corregidos = await _facturas.ListarPorIdsAsync(empresaId, fuera.Select(x => x.Id).Distinct().ToList(), ct).ConfigureAwait(false);
        if (corregidos.FirstOrDefault(t => t.CanjeadaEnId is null) is { } falta)
        {
            return Fallo(Error.Conflicto("canje.falta_ticket",
                $"La {fuera.Find(x => x.Id == falta.Id).Correccion.NumeroCompleto} corrige también al ticket {falta.NumeroCompleto}: añádelo, porque tienen que ir en la misma factura."));
        }

        var anteriores = await _facturas.ListarPorIdsAsync(empresaId, corregidos.Select(t => t.CanjeadaEnId!.Value).Distinct().ToList(), ct).ConfigureAwait(false);
        return Resultado.Ok((tickets.OrderBy(t => t.FechaEmision).ThenBy(t => t.CreadoEn).ToList(), anteriores));

        static Resultado<(List<Factura>, IReadOnlyList<Factura>)> Fallo(Error error) => Resultado.Fallo<(List<Factura>, IReadOnlyList<Factura>)>(error);
    }

    /// <summary>La factura con lo que hay que decir en ella, que es lo que decían los tickets.</summary>
    private Resultado<Factura> Emitir(Guid empresaId, NumeroFactura numero, DateOnly fecha, ClienteFacturado cliente, IReadOnlyList<Factura> tickets)
    {
        var emitida = Factura.EmitirCanje(empresaId, numero, fecha, cliente, tickets, _reloj);
        if (emitida.EsFallo)
        {
            return emitida;
        }

        var f = emitida.Valor;
        f.EstablecerMencionFiscal(Juntas(tickets.Select(t => t.MencionFiscal)));

        // La del plástico dice los kilos: con varios tickets hay que volver a sumarlos.
        var plasticos = tickets.Select(t => t.MencionPlastico).OfType<string>().Distinct(StringComparer.Ordinal).ToList();
        f.EstablecerMencionPlastico(tickets.Count == 1 || plasticos.Count == 0 ? plasticos.FirstOrDefault()
            : PlasticoDocumento.Mencion(f.Lineas.Select(l => (l.Cantidad, (IReadOnlyList<PlasticoDeLinea>?)l.Plastico)), informar: true, tickets.Any(t => t.ImpuestoPlasticoAparte) ? null : PlasticoEnVentas.Incluido));
        if (tickets.Select(t => t.ComercialId).Distinct().ToList() is [{ } comercial])
        {
            f.EstablecerComercial(comercial, tickets[0].ComercialNombre);
        }

        if (tickets.Select(t => t.AlmacenId).Distinct().ToList() is [{ } almacen])
        {
            f.EstablecerEnvio(almacen, tickets[0].AlmacenNombre, null);
        }

        return emitida;

        static string? Juntas(IEnumerable<string?> menciones) => string.Join(" ", menciones.OfType<string>().Distinct(StringComparer.Ordinal)) is { Length: > 0 } m ? m : null;
    }

    /// <summary>Lo que conviene saber de esos tickets antes de ponerlos a nombre de ese cliente.</summary>
    private static IEnumerable<string> Avisos(ClienteDto ficha, IReadOnlyList<Factura> tickets)
    {
        if (tickets.Where(t => t.ClienteId is { } id && id != ficha.Id).Select(t => t.ClienteNombre).Distinct().ToList() is { Count: > 0 } deOtros)
        {
            yield return $"Se vendió a nombre de {string.Join(", ", deOtros)}. Desde ahora esa venta cuenta como de {ficha.Nombre}.";
        }

        if (ficha.RecargoEquivalencia && !tickets.Any(t => t.RecargoEquivalencia))
        {
            yield return $"{ficha.Nombre} está en recargo de equivalencia y se vendió sin él: la factura sale con el IVA que se cobró.";
        }

        if (ficha.RegimenIva != RegimenIvaCliente.General)
        {
            yield return $"A {ficha.Nombre} se le vende con un IVA especial ({RegimenIvaVenta.Nombre(ficha.RegimenIva)}): la factura sale con el IVA que se cobró en el ticket.";
        }
    }
}
