using AlxorCore.Tesoreria.Dominio;

namespace AlxorCore.Tesoreria.Aplicacion;

/// <summary>Un vencimiento que se salda en un cobro o un pago.</summary>
/// <param name="Importe">Los euros que entran o salen por él. En negativo, los que se devuelven o se descuentan de un abono. Con <paramref name="ImporteDivisa"/> puede ir a cero: se toman al cambio del día.</param>
/// <param name="Vencimiento">El número del plazo. Null = los que vencen antes.</param>
/// <param name="ImporteDivisa">Lo que se paga en la moneda del documento. Null = lo que salda son los euros.</param>
public sealed record PartidaPedida(TipoDocumentoTesoreria Tipo, Guid DocumentoId, decimal Importe, int? Vencimiento = null, decimal? ImporteDivisa = null);

/// <summary>Un gasto, un ingreso o un ajuste que no es de un documento.</summary>
/// <param name="Importe">En positivo.</param>
/// <param name="Cargo">Si es a cargo de la empresa. Null = lo normal del concepto.</param>
/// <param name="Descripcion">Null = el nombre del concepto.</param>
/// <param name="Cuenta">La cuenta contable. Null = la del concepto.</param>
public sealed record ConceptoPedido(ConceptoOperacion Concepto, decimal Importe, bool? Cargo = null, string? Descripcion = null, string? Cuenta = null);

/// <summary>Un cobro, un pago, un traspaso o un movimiento directo que se registra.</summary>
/// <param name="CuentaBancariaId">Por dónde pasa el dinero o, en un traspaso, de dónde sale. Sin ella ni caja, la que corresponda.</param>
/// <param name="Importe">El de un traspaso, sin sus gastos. En lo demás sale de los vencimientos y los conceptos.</param>
/// <param name="Serie">Null = la de la empresa.</param>
public sealed record RegistrarOperacionComando(TipoOperacion Tipo, DateOnly? Fecha = null, Guid? CuentaBancariaId = null, Guid? CajaId = null, string? Medio = null, string? Referencia = null, string? Notas = null,
    IReadOnlyList<PartidaPedida>? Partidas = null, IReadOnlyList<ConceptoPedido>? Conceptos = null, Guid? DestinoCuentaId = null, Guid? DestinoCajaId = null, decimal Importe = 0m, string? Serie = null);

/// <summary>Los datos que se corrigen de una operación registrada.</summary>
public sealed record CorregirOperacionComando(Guid? CuentaBancariaId = null, string? Medio = null, string? Referencia = null, string? Notas = null);

public sealed record AnularOperacionComando(string? Motivo);

/// <summary>Una cuenta bancaria o una caja.</summary>
public sealed record LugarDto(Guid Id, string Nombre);

public sealed record PartidaDto(TipoDocumentoTesoreria Tipo, Guid DocumentoId, string Numero, int? Vencimiento, decimal Importe, string? Divisa, decimal? ImporteDivisa, decimal DiferenciaCambio, Guid? TerceroId, string? Tercero);

/// <param name="Importe">En positivo.</param>
public sealed record ConceptoAplicadoDto(ConceptoOperacion Concepto, string Descripcion, decimal Importe, bool Cargo, string Cuenta);

/// <summary>Un cobro, un pago, un traspaso o un movimiento directo, entero.</summary>
/// <param name="Importe">Los euros que entran (cobro, movimiento directo) o que salen (pago, traspaso).</param>
/// <param name="Cuenta">Por la que pasa o, en un traspaso, de la que sale.</param>
/// <param name="NoSeAnula">Por qué no se puede anular. Null si se puede.</param>
/// <param name="TieneAsiento">Lleva asiento propio. Si es de una caja, va en el de su cierre.</param>
public sealed record OperacionDto(Guid Id, string Numero, TipoOperacion Tipo, DateOnly Fecha, EstadoOperacion Estado, OrigenOperacion Origen, decimal Importe, LugarDto? Cuenta, LugarDto? Caja, Guid? TurnoCajaId,
    LugarDto? DestinoCuenta, LugarDto? DestinoCaja, decimal ImporteDestino, string? Medio, string? Referencia, string? Notas, Guid? TerceroId, string? Tercero, IReadOnlyList<PartidaDto> Partidas,
    IReadOnlyList<ConceptoAplicadoDto> Conceptos, string RegistradoPor, DateTimeOffset CreadoEn, string? MotivoAnulacion, string? AnuladaPor, DateTimeOffset? AnuladaEn, string? NoSeAnula, bool TieneAsiento);

/// <summary>Una línea de la lista de operaciones.</summary>
/// <param name="Documentos">Los números de los primeros documentos que salda.</param>
/// <param name="CuantosDocumentos">Cuántos vencimientos salda.</param>
public sealed record OperacionResumen(Guid Id, string Numero, TipoOperacion Tipo, DateOnly Fecha, EstadoOperacion Estado, OrigenOperacion Origen, decimal Importe, string? Cuenta, string? Destino, string? Medio,
    string? Referencia, Guid? TerceroId, string? Tercero, IReadOnlyList<string> Documentos, int CuantosDocumentos, string? Concepto);

/// <param name="HayMas">Se muestran las más recientes: hay más que cumplen el filtro.</param>
public sealed record ListaOperaciones(IReadOnlyList<OperacionResumen> Operaciones, bool HayMas);

/// <summary>Un movimiento en el extracto de una cuenta.</summary>
/// <param name="Importe">En positivo, lo que entra; en negativo, lo que sale.</param>
/// <param name="Saldo">El de la cuenta después de él.</param>
public sealed record MovimientoDeCuentaDto(OperacionResumen Operacion, decimal Importe, decimal Saldo);

/// <summary>El movimiento de una cuenta bancaria en un periodo, según lo registrado.</summary>
public sealed record ExtractoCuentaDto(DateOnly Desde, DateOnly Hasta, decimal SaldoAnterior, decimal Entradas, decimal Salidas, decimal SaldoFinal, IReadOnlyList<MovimientoDeCuentaDto> Movimientos);

/// <summary>Cómo se llaman las cuentas y las cajas de la empresa.</summary>
internal sealed class NombresDeLugares(IReadOnlyList<CuentaBancaria> cuentas, IReadOnlyList<Caja> cajas)
{
    public LugarDto? Cuenta(Guid? id) => id is { } suyo ? new LugarDto(suyo, cuentas.FirstOrDefault(c => c.Id == suyo)?.Alias ?? "Cuenta eliminada") : null;

    public LugarDto? Caja(Guid? id) => id is { } suyo ? new LugarDto(suyo, cajas.FirstOrDefault(c => c.Id == suyo)?.Nombre ?? "Caja eliminada") : null;

    public OperacionResumen Resumen(OperacionTesoreria o) =>
        new(o.Id, o.NumeroCompleto, o.Tipo, o.Fecha, o.Estado, o.Origen, o.Importe, (Cuenta(o.CuentaBancariaId) ?? Caja(o.CajaId))?.Nombre, (Cuenta(o.DestinoCuentaId) ?? Caja(o.DestinoCajaId))?.Nombre, o.Medio,
            o.Referencia, o.TerceroId, o.Tercero, o.Partidas.Select(p => p.Numero).Distinct().Take(3).ToList(), o.Partidas.Count, o.Conceptos.Count > 0 ? o.Conceptos[0].Descripcion : null);

    public OperacionDto Entera(OperacionTesoreria o, string? noSeAnula) =>
        new(o.Id, o.NumeroCompleto, o.Tipo, o.Fecha, o.Estado, o.Origen, o.Importe, Cuenta(o.CuentaBancariaId), Caja(o.CajaId), o.TurnoCajaId, Cuenta(o.DestinoCuentaId), Caja(o.DestinoCajaId), o.ImporteDestino, o.Medio,
            o.Referencia, o.Notas, o.TerceroId, o.Tercero,
            o.Partidas.Select(p => new PartidaDto(p.Tipo, p.DocumentoId, p.Numero, p.Vencimiento, p.Importe, p.Divisa, p.ImporteDivisa, p.DiferenciaCambio, p.TerceroId, p.Tercero)).ToList(),
            o.Conceptos.Select(c => new ConceptoAplicadoDto(c.Concepto, c.Descripcion, Math.Abs(c.Importe), c.Importe > 0m, c.Cuenta)).ToList(),
            o.RegistradoPor, o.CreadoEn, o.MotivoAnulacion, o.AnuladaPor, o.AnuladaEn, noSeAnula, AsientosDeTesoreria.TieneElSuyo(o));
}
