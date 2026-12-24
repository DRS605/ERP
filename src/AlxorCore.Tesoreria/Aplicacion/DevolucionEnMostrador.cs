using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;

namespace AlxorCore.Tesoreria.Aplicacion;

/// <summary>Lo que un cliente trae de vuelta al mostrador, y cómo se le devuelve el dinero.</summary>
/// <param name="Lineas">De los tickets o las facturas con los que se lo llevó.</param>
/// <param name="Metodo">Con qué se le devuelve lo que ya había pagado. Null = se le deja a favor, si se sabe quién es.</param>
/// <param name="CajaId">De qué caja sale el dinero, que tiene que estar abierta. Hay que decirla si la empresa lleva cajas.</param>
/// <param name="AlmacenId">Donde entra. Null = cada cosa, en el que salió.</param>
public sealed record DevolucionMostradorComando(IReadOnlyList<LineaDevolverComando>? Lineas, Guid? MotivoId = null, string? Explicacion = null, string? Metodo = null, Guid? CajaId = null,
    Guid? AlmacenId = null);

/// <summary>Lo que se le abonaría y cuánto dinero hay que darle.</summary>
/// <param name="Abono">Lo que baja de lo que se le vendió, con su IVA.</param>
/// <param name="Descontado">De ello, lo que aún no había pagado: deja de deberlo.</param>
/// <param name="ADevolver">Lo que hay que darle.</param>
/// <param name="PuedeQuedarAFavor">Se sabe quién es: se le puede dejar a favor para otra compra.</param>
public sealed record DevolucionMostradorPrevista(IReadOnlyList<RectificativaDeDevolucion> Rectificativas, decimal Abono, decimal Descontado, decimal ADevolver, bool PuedeQuedarAFavor,
    IReadOnlyList<string> Avisos);

/// <summary>Un documento que ha salido de la devolución, para darlo al cliente.</summary>
public sealed record PapelDeDevolucion(Guid Id, string Numero, decimal Importe);

/// <summary>Lo que se ha hecho.</summary>
/// <param name="Facturas">Si el ticket se había cambiado por una factura, las que dicen lo que cambia en ella.</param>
/// <param name="AFavor">Lo que le queda a favor en los abonos.</param>
/// <param name="Error">Lo que no se ha podido hacer, si algo ha fallado a medias. Null si está todo.</param>
public sealed record DevolucionMostradorHecha(Guid DevolucionId, string Devolucion, IReadOnlyList<PapelDeDevolucion> Abonos, IReadOnlyList<PapelDeDevolucion> Facturas, decimal Abono, decimal Devuelto,
    decimal AFavor, string? Error);

/// <summary>
/// Caso de uso: devolver en el mostrador, de una vez. Lo que trae el cliente entra en el almacén con su devolución, se le abona en su ticket o su factura y se le da el dinero de la
/// caja. Antes de hacer nada se comprueba todo; si después algo falla a medias, lo hecho vale y se sigue desde la ficha de la devolución.
/// </summary>
public sealed class DevolucionEnMostrador
{
    private readonly IEjecutorAislado _aislado;
    private readonly IConsultaFacturas _facturas;
    private readonly GestionDevoluciones _devoluciones;
    private readonly AbonarDevolucion _abonos;
    private readonly SaldosAFavor _saldos;
    private readonly GestionCajas _cajas;

    public DevolucionEnMostrador(IEjecutorAislado aislado, IConsultaFacturas facturas, GestionDevoluciones devoluciones, AbonarDevolucion abonos, SaldosAFavor saldos, GestionCajas cajas)
    {
        _aislado = aislado;
        _facturas = facturas;
        _devoluciones = devoluciones;
        _abonos = abonos;
        _saldos = saldos;
        _cajas = cajas;
    }

    /// <summary>Lo que se le abonaría y lo que hay que darle, sin hacer nada.</summary>
    public async Task<Resultado<DevolucionMostradorPrevista>> PreverAsync(Guid empresaId, DevolucionMostradorComando d, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(d);
        var previsto = await _abonos.PreverNuevaAsync(empresaId, Devolucion(d), ct).ConfigureAwait(false);
        if (previsto.EsFallo)
        {
            return Resultado.Fallo<DevolucionMostradorPrevista>(previsto.Error);
        }

        var (abono, clienteId) = previsto.Valor;
        if (abono.Rectificativas.FirstOrDefault(r => !DivisasConocidas.EsEuro(r.Prevista.Divisa)) is { } fuera)
        {
            return Resultado.Fallo<DevolucionMostradorPrevista>(Error.Validacion("devolucion.en_divisa",
                $"La {string.Join(", ", fuera.Facturas)} no está en euros: haz la devolución desde Ventas › Devoluciones."));
        }

        // De lo que se le abona se quita antes lo que aún debe de esos mismos tickets.
        var descontado = 0m;
        foreach (var r in abono.Rectificativas)
        {
            var debe = 0m;
            foreach (var id in r.FacturaIds)
            {
                debe += Math.Max(0m, await _saldos.SaldoAsync(empresaId, id, ct).ConfigureAwait(false));
            }

            descontado += Math.Min(debe, Math.Max(0m, -r.Prevista.Importes.Total));
        }

        var total = -abono.Rectificativas.Sum(r => r.Prevista.Importes.Total);
        return Resultado.Ok(new DevolucionMostradorPrevista(abono.Rectificativas, total, descontado, total - descontado, clienteId is not null,
            abono.Rectificativas.SelectMany(r => r.Prevista.Avisos).Concat(abono.SinFacturar.Select(l => $"{l.Cantidad.EnEspanol()} de «{l.Descripcion}» ya no van en ninguna factura: no se abonan."))
                .Distinct().ToList()));
    }

    public async Task<Resultado<DevolucionMostradorHecha>> EjecutarAsync(Guid empresaId, DevolucionMostradorComando d, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(d);
        static Resultado<DevolucionMostradorHecha> No(Error error) => Resultado.Fallo<DevolucionMostradorHecha>(error);

        // Aparte: lo que se lee para prever no vale después de reservarlo.
        var previsto = await _aislado.EjecutarAsync<DevolucionEnMostrador, DevolucionMostradorPrevista>(empresaId, caso => caso.PreverAsync(empresaId, d, ct)).ConfigureAwait(false);
        if (previsto.EsFallo)
        {
            return No(previsto.Error);
        }

        var metodo = string.IsNullOrWhiteSpace(d.Metodo) ? null : d.Metodo.Trim();
        if (previsto.Valor.ADevolver > 0m)
        {
            if (metodo is null && !previsto.Valor.PuedeQuedarAFavor)
            {
                return No(Error.Validacion("devolucion.sin_devolver", "Di cómo se le devuelve el dinero: sin saber quién es el cliente no se le puede dejar a favor."));
            }

            // La caja se queda reservada hasta que salga el dinero: nadie la cierra a medias.
            if (metodo is not null && ((await _cajas.EnAsync(empresaId, d.CajaId, paraCobrar: true, ct).ConfigureAwait(false)) is { EsFallo: true } sinCaja))
            {
                return No(sinCaja.Error);
            }

            if (metodo is not null && await _cajas.TurnoParaAsync(empresaId, d.CajaId, metodo, ct).ConfigureAwait(false) is { EsFallo: true } noVale)
            {
                return No(noVale.Error);
            }
        }

        var hecha = await _devoluciones.CrearAsync(empresaId, Devolucion(d), ct).ConfigureAwait(false);
        if (hecha.EsFallo)
        {
            return No(hecha.Error);
        }

        // A partir de aquí la mercancía ya ha entrado: aunque se corte la petición, se sigue hasta el final.
        var abonada = await _abonos.EjecutarAsync(empresaId, hecha.Valor.Id, new AbonarDevolucionComando(), CancellationToken.None).ConfigureAwait(false);
        if (abonada.EsFallo)
        {
            return Resultado.Ok(new DevolucionMostradorHecha(hecha.Valor.Id, hecha.Valor.NumeroCompleto, [], [], 0m, 0m, 0m, $"No se ha podido abonar: {abonada.Error.Mensaje}"));
        }

        var error = abonada.Valor.Error is { } parte ? $"No se ha podido abonar todo: {parte}" : null;
        var (devuelto, aFavor, facturas) = (0m, 0m, new List<PapelDeDevolucion>());
        foreach (var abono in abonada.Valor.Abonos)
        {
            var suyo = Math.Max(0m, -await _saldos.SaldoAsync(empresaId, abono.Id, CancellationToken.None).ConfigureAwait(false));
            if (suyo > 0m && metodo is not null
                && await _saldos.DevolverAsync(empresaId, abono.Id, new DevolverSaldoComando(suyo, Metodo: metodo, CajaId: d.CajaId), CancellationToken.None).ConfigureAwait(false) is var salida)
            {
                error ??= salida.EsFallo ? $"El abono está hecho, pero no se ha apuntado el dinero que se le devuelve: {salida.Error.Mensaje}" : null;
                devuelto += salida.EsCorrecto ? suyo : 0m;
                aFavor += salida.EsCorrecto ? 0m : suyo;
            }
            else
            {
                aFavor += suyo;
            }

            if ((await _facturas.ObtenerAsync(abono.Id, CancellationToken.None).ConfigureAwait(false))?.CanjeadaEnId is { } canje
                && await _facturas.ObtenerAsync(canje, CancellationToken.None).ConfigureAwait(false) is { } factura)
            {
                facturas.Add(new PapelDeDevolucion(factura.Id, factura.NumeroCompleto, factura.Total));
            }
        }

        return Resultado.Ok(new DevolucionMostradorHecha(hecha.Valor.Id, hecha.Valor.NumeroCompleto, abonada.Valor.Abonos.Select(a => new PapelDeDevolucion(a.Id, a.Numero, a.Total)).ToList(), facturas,
            -abonada.Valor.Abonos.Sum(a => a.Total), devuelto, aFavor, error));
    }

    private static DevolucionVentaComando Devolucion(DevolucionMostradorComando d) => new(d.Lineas, d.MotivoId, d.Explicacion, AlmacenId: d.AlmacenId);
}
