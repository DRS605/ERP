using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Terceros.Aplicacion;
using AlxorCore.Terceros.Dominio;

namespace AlxorCore.Facturacion.Aplicacion;

/// <summary>Qué es un cliente en un documento cuya factura puede ir a otro.</summary>
public enum PapelCliente
{
    /// <summary>El que lo recibe.</summary>
    Recibe = 1,

    /// <summary>El que lo paga: a él se factura.</summary>
    Paga = 2,

    /// <summary>Cualquiera de los dos.</summary>
    Cualquiera = 3,
}

/// <summary>Un cliente al que se factura lo de otro.</summary>
public sealed record ClientePagador(Guid Id, string Nombre);

/// <summary>A quién se factura un documento.</summary>
/// <param name="ClienteId">El que lo recibe.</param>
/// <param name="Ficha">La del que paga. Null si ya no existe.</param>
internal sealed record Pagador(Guid ClienteId, Guid Id, string Nombre, ClienteDto? Ficha)
{
    public bool EsOtro => Id != ClienteId;

    /// <summary>Cómo se le nombra al decir que ha pasado su límite de riesgo. Null si es el mismo que lo recibe.</summary>
    public string? OtroNombre => EsOtro ? Nombre : null;

    /// <summary>El que recibe lo del documento es el mismo al que se le factura.</summary>
    public static Pagador ElMismo(Guid clienteId, ClienteDto? cliente) => new(clienteId, clienteId, cliente?.Nombre ?? string.Empty, cliente);
}

/// <summary>
/// A quién se factura lo que se ofrece, se pide o se entrega a un cliente. Si no se dice en el documento, a quien digan los documentos de los que sale o, si no
/// sale de ninguno, a quien diga la ficha del cliente. Del que paga son el IVA, el recargo, la forma de pago y el riesgo; del que recibe, los precios, la
/// dirección, el transporte y el comercial.
/// </summary>
public sealed class PagadoresDeVenta
{
    private readonly IConsultaClientes _clientes;
    private readonly ControlBloqueosTercero _bloqueos;
    private readonly IAvisosPeticion _avisos;

    public PagadoresDeVenta(IConsultaClientes clientes, ControlBloqueosTercero bloqueos, IAvisosPeticion avisos)
    {
        _clientes = clientes;
        _bloqueos = bloqueos;
        _avisos = avisos;
    }

    /// <param name="cliente">El que lo recibe. Null si ya no existe.</param>
    /// <param name="elegido">Null = no se dice. Vacío o el propio cliente = a él mismo.</param>
    /// <param name="suyos">El documento que se cambia o, si es nuevo, los documentos de los que sale. Vacío = de ninguno.</param>
    internal async Task<Resultado<Pagador>> ResolverAsync(DocumentoConCabecera documento, Guid clienteId, ClienteDto? cliente, Guid? elegido, IReadOnlyList<IDocumentoConPagador> suyos, CancellationToken ct)
    {
        if (elegido is null && suyos.FirstOrDefault(s => s.PagadorId != suyos[0].PagadorId) is { } distinto)
        {
            return Resultado.Fallo<Pagador>(Error.Validacion($"{documento.Codigo}.varios_pagadores",
                $"Lo que se junta no se factura al mismo cliente: una parte es para {suyos[0].PagadorNombre} y otra para {distinto.PagadorNombre}. Elige a quién se factura el {documento.Nombre}."));
        }

        var id = elegido is { } dicho ? dicho == Guid.Empty ? clienteId : dicho : suyos.Count > 0 ? suyos[0].PagadorId : cliente?.FacturarAId ?? clienteId;
        if (id == clienteId)
        {
            return Resultado.Ok(Pagador.ElMismo(clienteId, cliente));
        }

        var ficha = await _clientes.ObtenerAsync(id, ct).ConfigureAwait(false);
        return ficha is null && !suyos.Any(s => s.PagadorId == id) ? Resultado.Fallo<Pagador>(Error.Validacion($"{documento.Codigo}.facturar_a", "No existe el cliente al que se quiere facturar."))
            : Resultado.Ok(new Pagador(clienteId, id, ficha?.Nombre ?? suyos.First(s => s.PagadorId == id).PagadorNombre, ficha));
    }

    /// <summary>
    /// Por qué no se puede facturar a otro cliente lo que se le vende a este: ha de poder comprar, igual que el que lo recibe. Null si se puede o si es el mismo.
    /// Si el IVA del que paga no casa con el sitio al que va la mercancía, solo se avisa.
    /// </summary>
    /// <param name="recibe">El que lo recibe. Null si ya no existe.</param>
    /// <param name="soloLoPedido">Ya se dijo a quién al pedirlo: solo se miran sus bloqueos.</param>
    internal async Task<Error?> NoValidoAsync(Pagador pagador, ClienteDto? recibe, string cliente, ProcesoBloqueado proceso, DateOnly? fecha, bool soloLoPedido, CancellationToken ct)
    {
        if (!pagador.EsOtro || pagador.Ficha is not { } ficha)
        {
            return null;
        }

        if (!soloLoPedido && recibe is not null && AvisoDeIva(ficha, recibe) is { } aviso)
        {
            _avisos.Avisar(aviso);
        }

        return !soloLoPedido && !ficha.Activo ? Error.Conflicto("cliente.pagador_de_baja", $"«{ficha.Nombre}», a quien se factura lo de «{cliente}», está dado de baja: elige a otro o reactívalo.")
            : !soloLoPedido && ficha.EsPotencial && proceso != ProcesoBloqueado.Presupuestos ? CondicionesVentaCliente.ErrorPotencial(ficha)
            : await _bloqueos.ClienteAsync(ficha, proceso, fecha, ct).ConfigureAwait(false);
    }

    /// <summary>
    /// Para no llevar IVA por entrega intracomunitaria o por exportación, la mercancía ha de salir de España (arts. 21 y 25 LIVA): no basta con que sea de fuera quien la paga.
    /// </summary>
    internal static string? AvisoDeIva(ClienteDto paga, ClienteDto recibe)
    {
        static bool SinIvaPorSalir(ClienteDto c) => c.RegimenIva is RegimenIvaCliente.Intracomunitario or RegimenIvaCliente.Exportacion;

        var enEspana = PaisesUe.Normalizar(recibe.Pais) is "" or "ES";
        return SinIvaPorSalir(paga) && !SinIvaPorSalir(recibe) && enEspana
                ? $"«{paga.Nombre}» se factura sin IVA ({RegimenIvaVenta.Nombre(paga.RegimenIva)}), pero la mercancía se entrega a «{recibe.Nombre}» en España: si no sale, lleva IVA. Revísalo."
            : SinIvaPorSalir(recibe) && paga.RegimenIva == RegimenIvaCliente.General
                ? $"«{paga.Nombre}» se factura con IVA, pero la mercancía va a «{recibe.Nombre}», que está fuera ({RegimenIvaVenta.Nombre(recibe.RegimenIva)}). Revísalo."
            : null;
    }

    /// <summary>
    /// De los clientes a los que se iba a facturar lo que se toma de otros documentos, los que no llevan el IVA como el de ahora: a sus líneas hay que ponérselo de nuevo.
    /// </summary>
    internal async Task<IReadOnlySet<Guid>> ConOtroIvaAsync(ClienteDto? ahora, IEnumerable<Guid> antes, CancellationToken ct)
    {
        var otros = new HashSet<Guid>();
        foreach (var id in antes.Distinct().Where(id => id != ahora?.Id))
        {
            var ficha = await _clientes.ObtenerAsync(id, ct).ConfigureAwait(false);
            if (Clase(ficha) != Clase(ahora))
            {
                otros.Add(id);
            }
        }

        return otros;

        static Catalogo.Dominio.ClaseIva? Clase(ClienteDto? c) => c is null ? null : RegimenIvaVenta.Clase(c.RegimenIva);
    }
}
