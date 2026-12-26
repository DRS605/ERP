using System.Text.Json.Serialization;
using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Dominio;
using AlxorCore.Nucleo.Resultados;

namespace AlxorCore.Tesoreria.Dominio;

/// <summary>Si el dinero entra en el cajón o sale de él.</summary>
public enum TipoApunteCaja
{
    Entrada = 1,
    Salida = 2,
}

/// <summary>De dónde viene o a dónde va el dinero que no es de una venta.</summary>
public enum MotivoApunteCaja
{
    /// <summary>Monedas y billetes para poder dar cambio.</summary>
    Cambio = 1,

    /// <summary>Se ingresa en el banco, o se ha sacado de él.</summary>
    Banco = 2,

    CajaFuerte = 3,

    /// <summary>Una compra pequeña que se paga con lo que hay en la caja.</summary>
    Compra = 4,

    /// <summary>Un adelanto a alguien de la empresa.</summary>
    Anticipo = 5,

    /// <summary>Pasa a otra caja, o viene de ella.</summary>
    OtraCaja = 6,

    Otro = 9,
}

/// <summary>Dinero que entra en el cajón, o sale de él, sin ser de una venta.</summary>
public sealed class ApunteCaja : EntidadBase<Guid>
{
    private ApunteCaja(Guid id) : base(id)
    {
        Quien = null!;
    }

    internal ApunteCaja(TipoApunteCaja tipo, MotivoApunteCaja motivo, decimal importe, string? concepto, string quien, DateTimeOffset ahora) : base(Guid.NewGuid())
    {
        (Tipo, Motivo, Importe, Concepto, Quien, En) = (tipo, motivo, importe, concepto, quien, ahora);
    }

    public TipoApunteCaja Tipo { get; private set; }

    public MotivoApunteCaja Motivo { get; private set; }

    /// <summary>Siempre en positivo.</summary>
    public decimal Importe { get; private set; }

    public string? Concepto { get; private set; }

    public string Quien { get; private set; }

    public DateTimeOffset En { get; private set; }

    /// <summary>El traspaso con el que ha entrado o salido, si viene del banco o de otra caja o va a ellos.</summary>
    public Guid? OperacionId { get; private set; }

    internal void DeTraspaso(Guid operacionId) => OperacionId = operacionId;

    /// <summary>Lo que cambia el dinero del cajón.</summary>
    public decimal ConSigno => Tipo == TipoApunteCaja.Entrada ? Importe : -Importe;
}

/// <summary>Lo que se ha contado de cada forma de pago y lo que debería haber.</summary>
public sealed record RecuentoCaja(string Metodo, decimal Esperado, decimal Contado)
{
    /// <summary>Lo que sobra (positivo) o falta (negativo).</summary>
    [JsonIgnore]
    public decimal Diferencia => Contado - Esperado;
}

/// <summary>Cuántos billetes o monedas de un valor se han contado.</summary>
public sealed record PiezaContada(decimal Valor, int Cuantas);

/// <summary>Algo que se ha hecho en el turno y conviene recordar: se ha cambiado el fondo, se ha vuelto a abrir…</summary>
public sealed record AnotacionCaja(DateTimeOffset En, string Quien, string Texto);

/// <summary>
/// Desde que se abre una caja hasta que se cierra. Se abre con lo que se cuenta en el cajón, se cobra en ella, y al cerrarla se vuelve a contar: lo que falte o
/// sobre queda escrito, con lo que se lleva quien la cierra y lo que se deja para la próxima vez.
/// </summary>
public sealed class TurnoCaja : RaizAgregadoEmpresa<Guid>
{
    public const int LongitudMaximaConcepto = 200;
    public const int LongitudMaximaNota = 1000;
    public const string Efectivo = CobroMostrador.Efectivo;

    /// <summary>Los billetes y las monedas de euro.</summary>
    public static readonly IReadOnlyList<decimal> Piezas = [500m, 200m, 100m, 50m, 20m, 10m, 5m, 2m, 1m, 0.5m, 0.2m, 0.1m, 0.05m, 0.02m, 0.01m];

    private readonly List<ApunteCaja> _apuntes = [];

    private TurnoCaja(Guid id) : base(id, Guid.Empty)
    {
        CajaNombre = null!;
        AbiertoPor = null!;
    }

    private TurnoCaja(Guid id, Guid empresaId, Caja caja, int numero, Autor quien, DateTimeOffset ahora) : base(id, empresaId)
    {
        (CajaId, CajaNombre, Numero, AbiertoPorId, AbiertoPor, AbiertoEn) = (caja.Id, caja.Nombre, numero, quien.Id, quien.Nombre, ahora);
    }

    public Guid CajaId { get; private set; }

    /// <summary>Cómo se llamaba.</summary>
    public string CajaNombre { get; private set; }

    /// <summary>El de esa caja: 1, 2, 3…</summary>
    public int Numero { get; private set; }

    /// <summary>El día en que se abrió.</summary>
    public DateOnly Dia { get; private set; }

    public DateTimeOffset AbiertoEn { get; private set; }

    public Guid? AbiertoPorId { get; private set; }

    public string AbiertoPor { get; private set; }

    /// <summary>Lo que había en el cajón al abrirla.</summary>
    public decimal Fondo { get; private set; }

    /// <summary>Lo que se dejó al cerrar el turno anterior. Null en el primero.</summary>
    public decimal? FondoAnterior { get; private set; }

    /// <summary>Lo que ha desaparecido (negativo) o aparecido (positivo) entre un turno y otro.</summary>
    public decimal DiferenciaAlAbrir => FondoAnterior is { } dejado ? Fondo - dejado : 0m;

    /// <summary>Lo que ha entrado y salido del cajón sin ser de una venta.</summary>
    public IReadOnlyCollection<ApunteCaja> Apuntes => _apuntes.AsReadOnly();

    public DateTimeOffset? CerradoEn { get; private set; }

    public Guid? CerradoPorId { get; private set; }

    public string? CerradoPor { get; private set; }

    public bool Abierto => CerradoEn is null;

    /// <summary>Lo contado al cerrarla. Vacío si sigue abierta.</summary>
    public IReadOnlyList<RecuentoCaja> Recuento { get; private set; } = [];

    /// <summary>Con qué billetes y monedas. Vacío si no se dijo.</summary>
    public IReadOnlyList<PiezaContada> Desglose { get; private set; } = [];

    /// <summary>Lo que se ha cobrado en el turno, menos lo que se ha devuelto y pagado con ello.</summary>
    public decimal Cobrado { get; private set; }

    /// <summary>Lo que sobra o falta entre todas las formas de pago.</summary>
    public decimal Diferencia { get; private set; }

    /// <summary>Lo que se deja en el cajón para la próxima vez.</summary>
    public decimal FondoFinal { get; private set; }

    /// <summary>El efectivo que se lleva quien la cierra.</summary>
    public decimal Retirado { get; private set; }

    public string? Nota { get; private set; }

    /// <summary>Con el que se contabiliza el cierre. Otro en cada cierre: al volver a abrirla, el asiento del anterior se anula.</summary>
    public Guid? ContableId { get; private set; }

    public IReadOnlyList<AnotacionCaja> Anotaciones { get; private set; } = [];

    /// <summary>El efectivo que tendría que haber sin contar lo cobrado: el de abrirla y lo que se ha metido y sacado.</summary>
    public decimal EfectivoSinVentas => Fondo + _apuntes.Sum(a => a.ConSigno);

    /// <param name="anterior">Lo que se dejó al cerrarla la última vez. Null si no se ha abierto nunca.</param>
    public static Resultado<TurnoCaja> Abrir(Caja caja, int numero, decimal fondo, decimal? anterior, string? nota, Autor quien, DateOnly dia, DateTimeOffset ahora)
    {
        ArgumentNullException.ThrowIfNull(caja);
        ArgumentNullException.ThrowIfNull(quien);
        if (!caja.Activa)
        {
            return Resultado.Fallo<TurnoCaja>(Error.Conflicto("caja.de_baja", $"La caja «{caja.Nombre}» está de baja."));
        }

        var turno = new TurnoCaja(Guid.NewGuid(), caja.EmpresaId, caja, numero, quien, ahora) { Dia = dia, FondoAnterior = anterior };
        var puesto = turno.PonerFondo(fondo);
        var anotada = puesto.EsFallo ? puesto : turno.Anotar(nota);
        return anotada.EsFallo ? Resultado.Fallo<TurnoCaja>(anotada.Error) : Resultado.Ok(turno);
    }

    /// <summary>Corrige lo que se dijo que había al abrirla.</summary>
    public Resultado CambiarFondo(decimal fondo, Autor quien, DateTimeOffset ahora)
    {
        ArgumentNullException.ThrowIfNull(quien);
        var antes = Fondo;
        var puesto = SiAbierto(() => PonerFondo(fondo));
        if (puesto.EsCorrecto && antes != Fondo)
        {
            Recordar(quien, ahora, $"El fondo de apertura pasa de {Redondeo.Formatear(antes)} € a {Redondeo.Formatear(Fondo)} €.");
        }

        return puesto;
    }

    /// <summary>Anota dinero que entra en el cajón o sale de él.</summary>
    /// <param name="hay">El efectivo que tendría que haber ahora.</param>
    /// <param name="sinDecirlo">Quien lo apunta no puede ver cuánto debería haber.</param>
    public Resultado<ApunteCaja> Apuntar(TipoApunteCaja tipo, MotivoApunteCaja motivo, decimal importe, string? concepto, decimal hay, bool sinDecirlo, Autor quien, DateTimeOffset ahora)
    {
        ArgumentNullException.ThrowIfNull(quien);
        var suyo = Redondeo.Dos(importe);
        var texto = string.IsNullOrWhiteSpace(concepto) ? null : concepto.Trim();
        if (!Abierto)
        {
            return Resultado.Fallo<ApunteCaja>(YaCerrada());
        }

        if (!Enum.IsDefined(tipo) || !Enum.IsDefined(motivo))
        {
            return Fallo("caja.apunte_no_valido", "Indica si es una entrada o una salida y su motivo.");
        }

        if (suyo is <= 0m or > Caja.ImporteMaximo)
        {
            return Fallo("caja.importe_no_valido", "El importe debe ser mayor que cero.");
        }

        if (texto?.Length > LongitudMaximaConcepto)
        {
            return Fallo("caja.texto_largo", $"El concepto admite {LongitudMaximaConcepto} caracteres.");
        }

        if (texto is null && motivo is MotivoApunteCaja.Compra or MotivoApunteCaja.Anticipo or MotivoApunteCaja.Otro)
        {
            return Fallo("caja.sin_concepto", motivo switch
            {
                MotivoApunteCaja.Compra => "Indica el concepto de la compra.",
                MotivoApunteCaja.Anticipo => "Indica el destinatario del anticipo.",
                _ => "Indica el destino.",
            });
        }

        if (tipo == TipoApunteCaja.Salida && suyo > hay)
        {
            return Resultado.Fallo<ApunteCaja>(Error.Conflicto("caja.no_hay_tanto",
                sinDecirlo ? "En la caja no debería haber tanto efectivo." : $"En la caja debería haber {Redondeo.Formatear(hay)} €: no se pueden sacar {Redondeo.Formatear(suyo)} €."));
        }

        var apunte = new ApunteCaja(tipo, motivo, suyo, texto, quien.Nombre, ahora);
        _apuntes.Add(apunte);
        return Resultado.Ok(apunte);

        static Resultado<ApunteCaja> Fallo(string codigo, string mensaje) => Resultado.Fallo<ApunteCaja>(Error.Validacion(codigo, mensaje));
    }

    /// <summary>Anota un traspaso con el banco o con otra caja.</summary>
    /// <param name="hay">El efectivo que tendría que haber ahora.</param>
    public Resultado<ApunteCaja> Traspasar(TipoApunteCaja tipo, decimal importe, bool conOtraCaja, string? concepto, Guid operacionId, decimal hay, bool sinDecirlo, Autor quien, DateTimeOffset ahora)
    {
        var hecho = Apuntar(tipo, conOtraCaja ? MotivoApunteCaja.OtraCaja : MotivoApunteCaja.Banco, importe, concepto, hay, sinDecirlo, quien, ahora);
        if (hecho.EsCorrecto)
        {
            hecho.Valor.DeTraspaso(operacionId);
        }

        return hecho;
    }

    /// <summary>Quita los de un traspaso que se anula.</summary>
    public Resultado QuitarTraspaso(Guid operacionId, Autor quien, DateTimeOffset ahora) =>
        _apuntes.Find(a => a.OperacionId == operacionId) is { } suyo ? QuitarApunte(suyo.Id, quien, ahora) : Resultado.Ok();

    /// <summary>Quita un apunte que se puso por error.</summary>
    public Resultado QuitarApunte(Guid apunteId, Autor quien, DateTimeOffset ahora)
    {
        ArgumentNullException.ThrowIfNull(quien);
        if (!Abierto)
        {
            return Resultado.Fallo(YaCerrada());
        }

        if (_apuntes.Find(a => a.Id == apunteId) is not { } suyo)
        {
            return Resultado.Fallo(Error.NoEncontrado("caja.apunte_no_encontrado", "El apunte ya no existe."));
        }

        _apuntes.Remove(suyo);
        Recordar(quien, ahora, $"Se quita una {(suyo.Tipo == TipoApunteCaja.Entrada ? "entrada" : "salida")} de {Redondeo.Formatear(suyo.Importe)} €{(suyo.Concepto is null ? string.Empty : $" ({suyo.Concepto})")} registrado por {suyo.Quien}.");
        return Resultado.Ok();
    }

    /// <summary>La cierra con lo que se ha contado.</summary>
    /// <param name="cobrado">Lo cobrado en el turno con cada forma de pago, menos lo devuelto y lo pagado.</param>
    /// <param name="contado">Lo que se ha contado de cada una.</param>
    /// <param name="fondoFinal">Lo que se deja en el cajón.</param>
    public Resultado Cerrar(IReadOnlyDictionary<string, decimal> cobrado, IReadOnlyDictionary<string, decimal> contado, IReadOnlyList<PiezaContada>? desglose, decimal fondoFinal, string? nota, Autor quien,
        DateTimeOffset ahora)
    {
        ArgumentNullException.ThrowIfNull(cobrado);
        ArgumentNullException.ThrowIfNull(contado);
        ArgumentNullException.ThrowIfNull(quien);
        if (!Abierto)
        {
            return Resultado.Fallo(YaCerrada());
        }

        var suyos = contado.ToDictionary(c => c.Key.Trim(), c => Redondeo.Dos(c.Value), StringComparer.OrdinalIgnoreCase);
        var recuento = new List<RecuentoCaja>();
        foreach (var (metodo, esperado) in Esperado(cobrado))
        {
            if (!suyos.Remove(metodo, out var hay))
            {
                if (esperado == 0m && metodo != Efectivo)
                {
                    continue;
                }

                return Fallo("caja.falta_contar", metodo == Efectivo ? "Indica el efectivo contado." : $"Indica el importe cobrado con {CobroMostrador.EnFrase(metodo)}.");
            }

            recuento.Add(new RecuentoCaja(metodo, esperado, hay));
        }

        recuento.AddRange(suyos.Where(c => c.Value != 0m).Select(c => new RecuentoCaja(c.Key, 0m, c.Value)));
        var efectivo = recuento.Find(r => r.Metodo == Efectivo)?.Contado ?? 0m;
        if (efectivo < 0m || recuento.Exists(r => Math.Abs(r.Contado) > Caja.ImporteMaximo))
        {
            return Fallo("caja.importe_no_valido", "El importe contado no es válido.");
        }

        var piezas = (desglose ?? []).Where(p => p.Cuantas != 0).ToList();
        if (piezas.Exists(p => p.Cuantas < 0 || !Piezas.Contains(p.Valor)) || piezas.DistinctBy(p => p.Valor).Count() != piezas.Count || (piezas.Count > 0 && piezas.Sum(p => p.Valor * p.Cuantas) != efectivo))
        {
            return Fallo("caja.desglose_no_cuadra", "El desglose de billetes y monedas no coincide con el efectivo contado.");
        }

        var queda = Redondeo.Dos(fondoFinal);
        if (queda < 0m || queda > efectivo)
        {
            return Fallo("caja.fondo_no_valido", $"No se pueden dejar {Redondeo.Formatear(queda)} € en caja: se han contado {Redondeo.Formatear(efectivo)} €.");
        }

        var anotada = Anotar(nota);
        if (anotada.EsFallo)
        {
            return anotada;
        }

        (Recuento, Desglose) = (recuento, piezas);
        (Cobrado, Diferencia) = (cobrado.Values.Sum(), recuento.Sum(r => r.Diferencia));
        (FondoFinal, Retirado) = (queda, efectivo - queda);
        (CerradoEn, CerradoPorId, CerradoPor, ContableId) = (ahora, quien.Id, quien.Nombre, Guid.NewGuid());
        return Resultado.Ok();
    }

    /// <summary>Lo que tendría que haber con cada forma de pago. El efectivo, siempre y el primero.</summary>
    public IReadOnlyList<(string Metodo, decimal Importe)> Esperado(IReadOnlyDictionary<string, decimal> cobrado)
    {
        ArgumentNullException.ThrowIfNull(cobrado);
        return [(Efectivo, EfectivoSinVentas + cobrado.Where(EsEfectivo).Sum(c => c.Value)), .. cobrado.Where(c => !EsEfectivo(c)).OrderByDescending(c => c.Value).Select(c => (c.Key, c.Value))];

        static bool EsEfectivo(KeyValuePair<string, decimal> cobro) => string.Equals(cobro.Key, Efectivo, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>La vuelve a abrir para corregir algo. Lo contado se vuelve a contar.</summary>
    public Resultado Reabrir(string? motivo, Autor quien, DateTimeOffset ahora)
    {
        ArgumentNullException.ThrowIfNull(quien);
        if (Abierto)
        {
            return Resultado.Fallo(Error.Conflicto("caja.ya_abierta", "La caja ya está abierta."));
        }

        if (string.IsNullOrWhiteSpace(motivo) || motivo.Trim().Length > LongitudMaximaConcepto)
        {
            return Fallo("caja.sin_motivo", $"Indica el motivo de la reapertura, con un máximo de {LongitudMaximaConcepto} caracteres.");
        }

        Recordar(quien, ahora, $"Se vuelve a abrir. La había cerrado {CerradoPor} con {Redondeo.Formatear(Diferencia)} € de diferencia. {motivo.Trim()}");
        (Recuento, Desglose) = ([], []);
        (Cobrado, Diferencia, FondoFinal, Retirado) = (0m, 0m, 0m, 0m);
        (CerradoEn, CerradoPorId, CerradoPor, ContableId) = (null, null, null, null);
        return Resultado.Ok();
    }

    /// <summary>Lo que hay que saber de él: por qué falta dinero, qué ha pasado…</summary>
    public Resultado Anotar(string? nota)
    {
        var suya = string.IsNullOrWhiteSpace(nota) ? null : nota.Trim();
        if (suya?.Length > LongitudMaximaNota)
        {
            return Fallo("caja.texto_largo", $"La nota admite {LongitudMaximaNota} caracteres.");
        }

        Nota = suya ?? Nota;
        return Resultado.Ok();
    }

    /// <summary>Cambia la nota, también para quitarla.</summary>
    public Resultado CambiarNota(string? nota)
    {
        var antes = Nota;
        Nota = null;
        var puesta = Anotar(nota);
        Nota = puesta.EsFallo ? antes : Nota;
        return puesta;
    }

    private Resultado PonerFondo(decimal fondo)
    {
        var suyo = Redondeo.Dos(fondo);
        if (suyo is < 0m or > Caja.ImporteMaximo)
        {
            return Fallo("caja.importe_no_valido", "El fondo de apertura no es válido.");
        }

        Fondo = suyo;
        return Resultado.Ok();
    }

    private Resultado SiAbierto(Func<Resultado> hacer) => Abierto ? hacer() : Resultado.Fallo(YaCerrada());

    private void Recordar(Autor quien, DateTimeOffset ahora, string texto) => Anotaciones = [.. Anotaciones, new AnotacionCaja(ahora, quien.Nombre, texto)];

    private Error YaCerrada() => Error.Conflicto("caja.turno_cerrado", $"El turno {Numero} de «{CajaNombre}» ya está cerrado.");

    private static Resultado Fallo(string codigo, string mensaje) => Resultado.Fallo(Error.Validacion(codigo, mensaje));
}
