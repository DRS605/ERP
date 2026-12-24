using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Dominio;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Facturacion.Dominio;

/// <summary>Qué se hace con los precios de una factura periódica cada año.</summary>
public enum RevisionPrecios
{
    /// <summary>Son siempre los mismos.</summary>
    Ninguna = 0,

    /// <summary>Cambian solos un tanto por ciento.</summary>
    Porcentaje = 1,

    /// <summary>Se avisa a quien la lleva para que diga cuánto cambian.</summary>
    Avisar = 2,
}

/// <summary>Cómo está una factura periódica.</summary>
public enum EstadoPeriodica
{
    Activa = 1,

    /// <summary>No se emite aunque llegue su fecha.</summary>
    Pausada = 2,

    /// <summary>Ha llegado a su última fecha o a su última factura.</summary>
    Terminada = 3,
}

/// <summary>Lo que le ha pasado a una factura periódica.</summary>
public enum TipoSucesoPeriodica
{
    Creada = 1,
    Cambiada = 2,
    Emitida = 3,
    NoEmitida = 4,
    SinFacturar = 5,
    Descartada = 6,
    Saltada = 7,
    Revisada = 8,
    Pausada = 9,
    Reanudada = 10,
    Terminada = 11,
    Correo = 12,
}

/// <summary>Un apunte del historial de una factura periódica.</summary>
/// <param name="Quien">Null si la ha hecho el programa solo.</param>
/// <param name="FacturaId">La factura que se emitió, si es de una.</param>
public sealed record SucesoPeriodica(DateTimeOffset En, TipoSucesoPeriodica Tipo, string Texto, string? Quien = null, Guid? FacturaId = null);

/// <summary>
/// Lo que lleva la cabecera de cada factura de una periódica. Lo que se deja sin decir lo pone la ficha del cliente el día en que se emite.
/// </summary>
public sealed record CabeceraPeriodica
{
    /// <summary>La serie de las facturas. Null = la del cliente o la de la empresa.</summary>
    public string? Serie { get; init; }

    public Guid? FormaPagoId { get; init; }

    public string? FormaPagoNombre { get; init; }

    /// <summary>Null = el del cliente; vacío = ninguno.</summary>
    public Guid? ComercialId { get; init; }

    public string? ComercialNombre { get; init; }

    public Guid? ActividadNegocioId { get; init; }

    public Guid? CentroCosteId { get; init; }

    /// <summary>De dónde sale la mercancía.</summary>
    public Guid? AlmacenId { get; init; }

    public string? AlmacenNombre { get; init; }

    /// <summary>Null = el del cliente; vacío = ninguno.</summary>
    public Guid? TransportistaId { get; init; }

    public string? TransportistaNombre { get; init; }

    public PortesFactura? Portes { get; init; }

    /// <summary>Null = el del cliente; vacío = ninguno.</summary>
    public string? Incoterm { get; init; }

    public string? DireccionEnvio { get; init; }

    public decimal? DescuentoProntoPago { get; init; }

    /// <summary>El contrato o el pedido del cliente.</summary>
    public string? Referencia { get; init; }

    /// <summary>Se imprimen. Null = las del cliente; vacías = ningunas.</summary>
    public string? Observaciones { get; init; }

    /// <summary>Solo se leen dentro.</summary>
    public string? NotasInternas { get; init; }

    internal CabeceraPeriodica Recortada() => this with
    {
        Serie = Texto(Serie, SerieMaxima),
        FormaPagoId = Alguno(FormaPagoId),
        FormaPagoNombre = Texto(FormaPagoNombre, PedidoVenta.LongitudMaximaTexto),
        ComercialNombre = Texto(ComercialNombre, PedidoVenta.LongitudMaximaTexto),
        ActividadNegocioId = Alguno(ActividadNegocioId),
        CentroCosteId = Alguno(CentroCosteId),
        AlmacenId = Alguno(AlmacenId),
        AlmacenNombre = Texto(AlmacenNombre, PedidoVenta.LongitudMaximaTexto),
        TransportistaNombre = Texto(TransportistaNombre, PedidoVenta.LongitudMaximaTexto),
        Incoterm = Incoterm?.Trim().ToUpperInvariant() is { } codigo ? codigo.Length == 0 || Factura.IncotermsValidos.Contains(codigo) ? codigo : null : null,
        DireccionEnvio = Texto(DireccionEnvio, PedidoVenta.LongitudMaximaDireccionEnvio),
        DescuentoProntoPago = DescuentoProntoPago is { } tanto ? Math.Clamp(tanto, 0m, 100m) : null,
        Referencia = Texto(Referencia, Factura.LongitudMaximaReferencia),
        Observaciones = Observaciones is null ? null : Texto(Observaciones, Factura.LongitudMaximaObservaciones) ?? string.Empty,
        NotasInternas = Texto(NotasInternas, Factura.LongitudMaximaObservaciones),
    };

    public const int SerieMaxima = 10;

    private static Guid? Alguno(Guid? id) => id == Guid.Empty ? null : id;

    private static string? Texto(string? valor, int maximo) => CabeceraPresupuesto.Recortar(valor, maximo);
}

/// <summary>Una factura periódica como ha de quedar.</summary>
/// <param name="ProximaEmision">Cuándo toca la siguiente.</param>
public sealed record DatosPeriodica(string? Nombre, Periodicidad Periodicidad, DateOnly ProximaEmision, IReadOnlyList<LineaPlantilla> Lineas)
{
    /// <summary>A partir de cuándo ya no se factura. Null = no termina.</summary>
    public DateOnly? FechaFin { get; init; }

    /// <summary>Cuántas facturas son. Null = no termina.</summary>
    public int? MaximoFacturas { get; init; }

    /// <summary>Qué día del mes toca; el 31, el último. Null = el de <see cref="ProximaEmision"/>.</summary>
    public int? DiaDelMes { get; init; }

    public PeriodoFacturado Periodo { get; init; }

    public decimal PorcentajeIrpf { get; init; }

    public RevisionPrecios Revision { get; init; }

    /// <summary>Lo que suben cada año. Negativo si bajan.</summary>
    public decimal? RevisionPorcentaje { get; init; }

    /// <summary>Desde qué fecha se aplican los precios nuevos.</summary>
    public DateOnly? ProximaRevision { get; init; }

    /// <summary>Se emite sola al llegar su fecha. Si no, solo se avisa.</summary>
    public bool EmisionAutomatica { get; init; } = true;

    /// <summary>Se le manda al cliente por correo en cuanto se emite.</summary>
    public bool EnviarPorCorreo { get; init; }

    /// <summary>A quién se avisa de lo que pase con ella.</summary>
    public Autor? Responsable { get; init; }

    public CabeceraPeriodica Cabecera { get; init; } = new();

    /// <summary>En la que están sus precios.</summary>
    public string Divisa { get; init; } = DivisasConocidas.Euro;

    /// <summary>Las unidades que se dan por un euro, si se ha acordado con el cliente. Null = el cambio del día en que se emite cada una.</summary>
    public decimal? CambioAcordado { get; init; }

    /// <summary>Los cargos y abonos de cada factura. Null = los que la empresa aplique siempre ese día.</summary>
    public IReadOnlyList<DatosCargo>? Cargos { get; init; }
}

/// <summary>
/// Una factura que se repite: una cuota, un alquiler, un contrato de mantenimiento. No es una factura: es de donde salen, una cada vez que llega su fecha,
/// cada una con su número y ya inalterable. Aquí se guarda qué se factura, a quién, cada cuánto, qué periodo cubre, hasta cuándo y cómo cambian sus precios.
/// </summary>
public sealed class FacturaRecurrente : RaizAgregadoEmpresa<Guid>
{
    public const decimal IrpfMaximo = 60m;
    public const int LongitudMaximaNombre = 200;
    public const int LongitudMaximaFallo = 500;

    /// <summary>Con cuánta antelación se avisa de que toca revisar los precios.</summary>
    public const int DiasDeAvisoRevision = 15;

    /// <summary>Una revisión hecha a mano vale por la que toca si esta cae dentro de estos días.</summary>
    private const int DiasDeRevisionAdelantada = 60;

    /// <summary>Los apuntes que se guardan: los últimos.</summary>
    private const int SucesosQueSeGuardan = 200;

    /// <summary>Más facturas o periodos atrasados no se miran de una vez.</summary>
    private const int MaximoDeVencidas = 600;

    private readonly List<LineaRecurrente> _lineas = [];

    private FacturaRecurrente(Guid id)
        : base(id, Guid.Empty)
    {
        Nombre = null!;
        Cabecera = null!;
    }

    private FacturaRecurrente(Guid empresaId, Guid clienteId, DateTimeOffset ahora)
        : base(Guid.NewGuid(), empresaId)
    {
        Nombre = null!;
        Cabecera = null!;
        ClienteId = clienteId;
        Activa = true;
        CreadoEn = ahora;
    }

    public string Nombre { get; private set; }

    public Guid ClienteId { get; private set; }

    // --- Cuándo ---

    public Periodicidad Periodicidad { get; private set; }

    /// <summary>Qué día del mes toca; el 31, el último. Null en las semanales.</summary>
    public int? DiaDelMes { get; private set; }

    /// <summary>Fecha en la que toca emitir la siguiente.</summary>
    public DateOnly ProximaEmision { get; private set; }

    /// <summary>A partir de cuándo ya no se factura. Null = no termina.</summary>
    public DateOnly? FechaFin { get; private set; }

    /// <summary>Cuántas facturas son. Null = no termina.</summary>
    public int? MaximoFacturas { get; private set; }

    public PeriodoFacturado Periodo { get; private set; }

    /// <summary>Si está pausada no se emite aunque llegue su fecha.</summary>
    public bool Activa { get; private set; }

    // --- Cómo ---

    public bool EmisionAutomatica { get; private set; } = true;

    public bool EnviarPorCorreo { get; private set; }

    /// <summary>A quién se avisa: de que no se ha podido emitir, de que toca emitirla a mano o revisar sus precios.</summary>
    public Guid? ResponsableId { get; private set; }

    public string? ResponsableNombre { get; private set; }

    // --- Qué ---

    public CabeceraPeriodica Cabecera { get; private set; }

    public decimal PorcentajeIrpf { get; private set; }

    public string Divisa { get; private set; } = DivisasConocidas.Euro;

    /// <summary>Las unidades que se dan por un euro, si se ha acordado con el cliente. Null = el cambio del día.</summary>
    public decimal? CambioAcordado { get; private set; }

    public IReadOnlyList<LineaRecurrente> Lineas => _lineas.OrderBy(l => l.Orden).ToList();

    /// <summary>Los cargos y abonos de cada factura. Null = los que la empresa aplique siempre ese día.</summary>
    public IReadOnlyList<DatosCargo>? Cargos { get; private set; }

    /// <summary>Lo que suma cada factura con todo, como salió al calcularla por última vez. Null = no se ha podido calcular.</summary>
    public ImportesFactura? Importes { get; private set; }

    // --- Precios ---

    public RevisionPrecios Revision { get; private set; }

    public decimal? RevisionPorcentaje { get; private set; }

    public DateOnly? ProximaRevision { get; private set; }

    // --- Cómo va ---

    /// <summary>Las facturas emitidas.</summary>
    public int FacturasGeneradas { get; private set; }

    /// <summary>El número de la última que tocó, se facturara o no.</summary>
    public int UltimaCuota { get; private set; }

    /// <summary>El día en que tocó la última, se facturara o no.</summary>
    public DateOnly? FechaUltimaCuota { get; private set; }

    /// <summary>El día en que se emitió la última factura.</summary>
    public DateOnly? UltimaEmision { get; private set; }

    /// <summary>Las que tocaron y no se facturaron: se está a tiempo de hacerlo o de dejarlas.</summary>
    public IReadOnlyList<CuotaPeriodica> SinFacturar { get; private set; } = [];

    /// <summary>Por qué no se ha podido emitir la que toca. Null si no ha habido nada que lo impida.</summary>
    public string? UltimoFallo { get; private set; }

    public DateTimeOffset? UltimoFalloEn { get; private set; }

    /// <summary>De qué factura se ha avisado ya que hay que emitirla a mano.</summary>
    public DateOnly? EmisionAvisada { get; private set; }

    /// <summary>De qué revisión de precios se ha avisado ya.</summary>
    public DateOnly? RevisionAvisada { get; private set; }

    /// <summary>Lo que le ha ido pasando, lo último primero.</summary>
    public IReadOnlyList<SucesoPeriodica> Sucesos { get; private set; } = [];

    public DateTimeOffset CreadoEn { get; private set; }

    /// <summary>Ya no toca ninguna más.</summary>
    public bool HaTerminado => (FechaFin is { } fin && ProximaEmision > fin) || (MaximoFacturas is { } maximo && UltimaCuota >= maximo);

    public EstadoPeriodica Estado => HaTerminado ? EstadoPeriodica.Terminada : Activa ? EstadoPeriodica.Activa : EstadoPeriodica.Pausada;

    /// <summary>Crea una factura periódica con sus líneas.</summary>
    public static Resultado<FacturaRecurrente> Crear(Guid empresaId, Guid clienteId, DatosPeriodica datos, Autor? quien, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(datos);
        ArgumentNullException.ThrowIfNull(reloj);

        if (Validar(datos, ultimaCuota: 0) is { } error)
        {
            return Resultado.Fallo<FacturaRecurrente>(error);
        }

        var nueva = new FacturaRecurrente(empresaId, clienteId, reloj.AhoraUtc);
        nueva.Poner(datos, DiaDe(datos, null));
        nueva.Apuntar(TipoSucesoPeriodica.Creada, "Alta.", quien, reloj.AhoraUtc);
        nueva.RegistrarEvento(new FacturaRecurrenteCreada(nueva.Id, empresaId, nueva.Nombre, reloj.AhoraUtc));
        return Resultado.Ok(nueva);
    }

    /// <summary>Cambia sus datos y sus líneas. Lo ya facturado no cambia.</summary>
    public Resultado Actualizar(DatosPeriodica datos, Autor? quien, DateTimeOffset ahora)
    {
        ArgumentNullException.ThrowIfNull(datos);

        if (Validar(datos, UltimaCuota) is { } error)
        {
            return Resultado.Fallo(error);
        }

        if (FechaUltimaCuota is { } ultima && datos.ProximaEmision <= ultima)
        {
            return Resultado.Fallo(Error.Validacion("recurrente.fecha_pasada",
                $"La del {ultima:dd/MM/yyyy} ya {(SinFacturar.Any(s => s.Fecha == ultima) ? "está entre las que quedaron sin facturar" : "se ha emitido")}: la próxima ha de ser posterior."));
        }

        var habiaTerminado = HaTerminado;
        var antes = Resumen();
        Poner(datos, DiaDe(datos, this));
        if (habiaTerminado && !HaTerminado)
        {
            Activa = true;
        }
        else if (HaTerminado)
        {
            Activa = false;
        }

        // Con los datos nuevos puede que ya se pueda.
        (UltimoFallo, UltimoFalloEn) = (null, null);
        var cambios = Resumen().Zip(antes).Where(p => p.First.Valor != p.Second.Valor).Select(p => $"{p.First.Que}: {p.Second.Valor} → {p.First.Valor}").ToList();
        Apuntar(TipoSucesoPeriodica.Cambiada, cambios.Count == 0 ? "Se cambian sus datos." : $"{string.Join(". ", cambios)}.", quien, ahora);
        return Resultado.Ok();
    }

    /// <summary>La pasa a otro cliente. Solo si todavía no se le ha facturado nada a este.</summary>
    public Resultado CambiarCliente(Guid clienteId)
    {
        if (clienteId == ClienteId)
        {
            return Resultado.Ok();
        }

        if (FacturasGeneradas > 0)
        {
            return Resultado.Fallo(Error.Conflicto("recurrente.otro_cliente", $"«{Nombre}» ya tiene facturas emitidas a su cliente: para facturar a otro, crea una copia."));
        }

        ClienteId = clienteId;
        return Resultado.Ok();
    }

    /// <summary>Guarda lo que suma cada factura con sus impuestos, cargos y retención.</summary>
    public void PonerImportes(ImportesFactura? importes) => Importes = importes;

    // ------------------------------------------------------------------ Las que tocan

    /// <summary>Las siguientes que tocan, desde la próxima.</summary>
    /// <param name="hasta">Null = todas las que quepan en <paramref name="cuantas"/>.</param>
    public IReadOnlyList<CuotaPeriodica> Siguientes(int cuantas, DateOnly? hasta = null)
    {
        var suyas = new List<CuotaPeriodica>();
        var (numero, fecha) = (UltimaCuota + 1, ProximaEmision);
        while (suyas.Count < cuantas && (hasta is null || fecha <= hasta) && (FechaFin is null || fecha <= FechaFin) && (MaximoFacturas is null || numero <= MaximoFacturas))
        {
            suyas.Add(Cuota(numero++, fecha));
            fecha = Periodicidad.Avanzar(fecha, DiaDelMes);
        }

        return suyas;
    }

    /// <summary>¿Hay alguna que emitir ese día?</summary>
    public bool EstaVencida(DateOnly hoy) => Activa && Siguientes(1, hoy).Count > 0;

    /// <summary>La que toca emitir. Si se han juntado varias, la última: las anteriores quedan sin facturar hasta que alguien decida. Null si no toca ninguna.</summary>
    public CuotaPeriodica? LaQueToca(DateOnly hoy) => Siguientes(MaximoDeVencidas, hoy) is [.., var ultima] ? ultima : null;

    /// <summary>Lo que lleva cada línea en una factura: su texto con el periodo y su precio con las revisiones que ya le tocan.</summary>
    /// <param name="idioma">El de la factura. Null = español.</param>
    public IReadOnlyList<LineaPlantilla> LineasPara(CuotaPeriodica cuota, string? idioma)
    {
        ArgumentNullException.ThrowIfNull(cuota);
        var veces = RevisionesHasta(cuota.Fecha);
        return Lineas.Select(l => new LineaPlantilla(Texto(l.Descripcion, cuota, idioma, LineaAlbaranVenta.LongitudMaximaDescripcion), l.Cantidad, l.SegunTarifa ? l.PrecioUnitario : Revisado(l.PrecioUnitario, veces),
            l.CodigoIva, l.PorcentajeIva, l.PorcentajeDescuento, l.ProductoId, l.SegunTarifa, l.Servicio) { Id = l.Id }).ToList();
    }

    /// <summary>Las observaciones de una factura, con el periodo. Null = las del cliente.</summary>
    public string? ObservacionesPara(CuotaPeriodica cuota, string? idioma) =>
        Cabecera.Observaciones is { } suyas ? Texto(suyas, cuota, idioma, Factura.LongitudMaximaObservaciones) : null;

    /// <summary>La referencia de una factura, con el periodo.</summary>
    public string? ReferenciaPara(CuotaPeriodica cuota, string? idioma) =>
        Cabecera.Referencia is { } suya ? Texto(suya, cuota, idioma, Factura.LongitudMaximaReferencia) : null;

    /// <summary>
    /// Anota la factura que se ha emitido y pasa a la siguiente fecha. Las anteriores que tocaban y no se han emitido quedan sin facturar.
    /// </summary>
    /// <returns>Las que han quedado sin facturar.</returns>
    public IReadOnlyList<CuotaPeriodica> RegistrarEmision(CuotaPeriodica cuota, Factura factura, Autor? quien, DateTimeOffset ahora)
    {
        ArgumentNullException.ThrowIfNull(factura);
        return RegistrarEmision(cuota, factura.FechaEmision, factura.Id, factura.NumeroCompleto, quien, ahora);
    }

    internal IReadOnlyList<CuotaPeriodica> RegistrarEmision(CuotaPeriodica cuota, DateOnly emitida, Guid facturaId, string numero, Autor? quien, DateTimeOffset ahora)
    {
        ArgumentNullException.ThrowIfNull(cuota);
        FacturasGeneradas++;
        UltimaEmision = emitida;
        (UltimoFallo, UltimoFalloEn) = (null, null);

        var revisadas = 0;
        IReadOnlyList<CuotaPeriodica> quedan = [];
        if (SinFacturar.Any(s => s.Numero == cuota.Numero))
        {
            SinFacturar = SinFacturar.Where(s => s.Numero != cuota.Numero).ToList();
        }
        else
        {
            quedan = Siguientes(MaximoDeVencidas, cuota.Fecha.AddDays(-1));
            SinFacturar = [.. SinFacturar, .. quedan];
            revisadas = RevisionesHasta(cuota.Fecha);
            Pasar(cuota);
        }

        Apuntar(TipoSucesoPeriodica.Emitida, $"Se emite la factura {numero}{Cual(cuota)}.", quien, ahora, facturaId);
        if (revisadas > 0)
        {
            AplicarRevision(RevisionPorcentaje ?? 0m, revisadas);
            ProximaRevision = ProximaRevision!.Value.AddYears(revisadas);
            Apuntar(TipoSucesoPeriodica.Revisada, $"Desde esa factura los precios cambian un {EnTantoPorCiento(RevisionPorcentaje ?? 0m)}.", quien, ahora);
        }

        if (quedan.Count > 0)
        {
            Apuntar(TipoSucesoPeriodica.SinFacturar, quedan.Count == 1 ? $"Sin facturar la{Cual(quedan[0])}." : $"{quedan.Count} periodos sin facturar: del {quedan[0].Fecha:dd/MM/yyyy} al {quedan[^1].Fecha:dd/MM/yyyy}.", quien, ahora);
        }

        Terminar(quien, ahora);
        return quedan;
    }

    /// <summary>Pone en las líneas que van según tarifa los precios que han llevado en la última factura, en el orden de las líneas.</summary>
    public void PonerPrecios(IReadOnlyList<(decimal Precio, decimal Descuento)> emitidos)
    {
        ArgumentNullException.ThrowIfNull(emitidos);
        foreach (var (linea, emitido) in Lineas.Zip(emitidos))
        {
            if (linea.SegunTarifa)
            {
                linea.PonerPrecio(emitido.Precio, emitido.Descuento);
            }
        }
    }

    /// <summary>Anota por qué no se ha podido emitir la que toca.</summary>
    /// <returns>Si no se había dicho ya: no se avisa dos veces de lo mismo.</returns>
    public bool AnotarFallo(string motivo, DateTimeOffset ahora)
    {
        var suyo = CabeceraPresupuesto.Recortar(motivo, LongitudMaximaFallo) ?? "Motivo sin indicar.";
        if (suyo == UltimoFallo && EmisionAvisada == ProximaEmision)
        {
            return false;
        }

        (UltimoFallo, UltimoFalloEn, EmisionAvisada) = (suyo, ahora, ProximaEmision);
        Apuntar(TipoSucesoPeriodica.NoEmitida, $"No se puede emitir la del {ProximaEmision:dd/MM/yyyy}: {suyo}", null, ahora);
        return true;
    }

    /// <summary>Anota lo que ha pasado al mandársela al cliente.</summary>
    /// <param name="error">Null si se ha mandado.</param>
    public void AnotarCorreo(string numero, Guid facturaId, string? error, DateTimeOffset ahora) =>
        Apuntar(TipoSucesoPeriodica.Correo, error is null ? $"Factura {numero} enviada por correo." : $"No se ha podido enviar por correo la factura {numero}: {error}", null, ahora, facturaId);

    // ------------------------------------------------------------------ Lo que decide alguien

    /// <summary>La que toca no se factura: se pasa a la siguiente, que lleva su número.</summary>
    public Resultado<CuotaPeriodica> Saltar(Autor? quien, DateTimeOffset ahora)
    {
        if (HaTerminado)
        {
            return Resultado.Fallo<CuotaPeriodica>(YaTermino());
        }

        var cuota = Cuota(UltimaCuota + 1, ProximaEmision);
        ProximaEmision = Periodicidad.Avanzar(ProximaEmision, DiaDelMes);
        (UltimoFallo, UltimoFalloEn) = (null, null);
        Apuntar(TipoSucesoPeriodica.Saltada, $"No se factura la{Cual(cuota)}.", quien, ahora);
        Terminar(quien, ahora);
        return Resultado.Ok(cuota);
    }

    /// <summary>Decide que ya no se van a facturar las que quedaron sin hacer.</summary>
    /// <param name="numeros">Null = todas.</param>
    public Resultado Descartar(IReadOnlyCollection<int>? numeros, Autor? quien, DateTimeOffset ahora)
    {
        var fuera = SinFacturar.Where(s => numeros is null || numeros.Contains(s.Numero)).ToList();
        if (fuera.Count == 0)
        {
            return Resultado.Fallo(Error.NoEncontrado("recurrente.sin_pendientes", "El periodo ya no está pendiente de facturar."));
        }

        SinFacturar = SinFacturar.Except(fuera).ToList();
        Apuntar(TipoSucesoPeriodica.Descartada, fuera.Count == 1 ? $"Se decide no facturar la{Cual(fuera[0])}." : $"{fuera.Count} periodos descartados sin facturar: del {fuera[0].Fecha:dd/MM/yyyy} al {fuera[^1].Fecha:dd/MM/yyyy}.", quien, ahora);
        return Resultado.Ok();
    }

    /// <summary>Cambia los precios fijos un tanto por ciento. Los que van según tarifa y los cargos y abonos no cambian.</summary>
    /// <param name="porcentaje">Cero = se revisan y se dejan como están.</param>
    /// <param name="proxima">Cuándo toca la siguiente. Null = un año después de la que tocaba, si es la de ahora.</param>
    public Resultado Revisar(decimal porcentaje, DateOnly? proxima, DateOnly hoy, Autor? quien, DateTimeOffset ahora)
    {
        if (!PorcentajeValido(porcentaje))
        {
            return Resultado.Fallo(RevisionNoValida());
        }

        if (HaTerminado)
        {
            return Resultado.Fallo(YaTermino());
        }

        if (porcentaje != 0m)
        {
            if (Lineas.All(l => l.SegunTarifa))
            {
                return Resultado.Fallo(Error.Validacion("recurrente.sin_precios_fijos", $"Los precios de «{Nombre}» son los de la tarifa del cliente: cámbialos en ella."));
            }

            AplicarRevision(porcentaje, 1);
        }

        if (Revision != RevisionPrecios.Ninguna && proxima is not null)
        {
            ProximaRevision = proxima;
        }
        else if (ProximaRevision is { } tocaba && tocaba.DayNumber - hoy.DayNumber <= DiasDeRevisionAdelantada)
        {
            ProximaRevision = tocaba.AddYears(1);
        }

        Apuntar(TipoSucesoPeriodica.Revisada, porcentaje == 0m ? "Precios revisados sin cambios." : $"Los precios cambian un {EnTantoPorCiento(porcentaje)}.", quien, ahora);
        return Resultado.Ok();
    }

    /// <summary>Deja de emitirse hasta que se reanude.</summary>
    public void Pausar(Autor? quien, DateTimeOffset ahora)
    {
        if (Activa)
        {
            Activa = false;
            Apuntar(TipoSucesoPeriodica.Pausada, "Se pausa.", quien, ahora);
        }
    }

    /// <summary>Vuelve a emitirse, desde la próxima fecha que toque: lo de mientras ha estado parada no se factura.</summary>
    public Resultado Reanudar(DateOnly hoy, Autor? quien, DateTimeOffset ahora)
    {
        if (HaTerminado)
        {
            return Resultado.Fallo(YaTermino());
        }

        if (Activa)
        {
            return Resultado.Ok();
        }

        var pasadas = 0;
        while (ProximaEmision < hoy)
        {
            pasadas++;
            ProximaEmision = Periodicidad.Avanzar(ProximaEmision, DiaDelMes);
        }

        Activa = true;
        var mientras = pasadas switch
        {
            0 => string.Empty,
            1 => " Un periodo de la pausa queda sin facturar.",
            _ => $" {pasadas} periodos de la pausa quedan sin facturar.",
        };
        Apuntar(TipoSucesoPeriodica.Reanudada, $"Se reanuda{(HaTerminado ? string.Empty : $": la próxima, el {ProximaEmision:dd/MM/yyyy}")}.{mientras}", quien, ahora);
        Terminar(quien, ahora);
        return Resultado.Ok();
    }

    // ------------------------------------------------------------------ De qué hay que avisar

    /// <summary>La que hay que emitir a mano y de la que no se ha avisado. Null si ninguna.</summary>
    public CuotaPeriodica? PorAvisar(DateOnly hoy) => Activa && !EmisionAutomatica && LaQueToca(hoy) is { } toca && EmisionAvisada != toca.Fecha ? toca : null;

    /// <summary>Hay que decir cuánto cambian los precios.</summary>
    public bool TocaRevisar(DateOnly hoy) => Activa && Revision == RevisionPrecios.Avisar && ProximaRevision is { } dia && dia.DayNumber - hoy.DayNumber <= DiasDeAvisoRevision;

    public bool RevisionPorAvisar(DateOnly hoy) => TocaRevisar(hoy) && RevisionAvisada != ProximaRevision;

    public void AvisadaLaEmision(DateOnly fecha) => EmisionAvisada = fecha;

    public void AvisadaLaRevision() => RevisionAvisada = ProximaRevision;

    // ------------------------------------------------------------------ Por dentro

    private void Poner(DatosPeriodica d, int? dia)
    {
        Nombre = d.Nombre!.Trim();
        (Periodicidad, DiaDelMes, ProximaEmision, FechaFin, MaximoFacturas, Periodo) = (d.Periodicidad, dia, d.ProximaEmision, d.FechaFin, d.MaximoFacturas, d.Periodo);
        PorcentajeIrpf = d.PorcentajeIrpf;
        (Revision, RevisionPorcentaje, ProximaRevision) = d.Revision switch
        {
            RevisionPrecios.Porcentaje => (d.Revision, d.RevisionPorcentaje, d.ProximaRevision),
            RevisionPrecios.Avisar => (d.Revision, null, d.ProximaRevision),
            _ => (RevisionPrecios.Ninguna, (decimal?)null, (DateOnly?)null),
        };
        (EmisionAutomatica, EnviarPorCorreo) = (d.EmisionAutomatica, d.EnviarPorCorreo);
        (ResponsableId, ResponsableNombre) = (d.Responsable?.Id, CabeceraPresupuesto.Recortar(d.Responsable?.Nombre, Autor.LongitudMaximaNombre));
        Cabecera = d.Cabecera.Recortada();
        (Divisa, CambioAcordado) = (d.Divisa, DivisasConocidas.EsEuro(d.Divisa) ? null : d.CambioAcordado);
        Cargos = d.Cargos?.ToList();
        Importes = null;

        _lineas.Clear();
        _lineas.AddRange(d.Lineas.Select((l, i) => new LineaRecurrente(EmpresaId, i + 1, l)));
    }

    /// <summary>El día del mes: el que se dice; si no, el que ya tenía mientras no se mueva la fecha, o el de la próxima.</summary>
    private static int? DiaDe(DatosPeriodica d, FacturaRecurrente? actual) =>
        d.Periodicidad == Periodicidad.Semanal ? null : d.DiaDelMes ?? (actual is { DiaDelMes: { } suyo } && actual.ProximaEmision == d.ProximaEmision ? suyo : d.ProximaEmision.Day);

    private CuotaPeriodica Cuota(int numero, DateOnly fecha)
    {
        var periodo = Periodicidad.PeriodoDe(Periodo, fecha, DiaDelMes);
        return new CuotaPeriodica(numero, fecha, periodo?.Desde, periodo?.Hasta);
    }

    private void Pasar(CuotaPeriodica cuota)
    {
        (UltimaCuota, FechaUltimaCuota) = (cuota.Numero, cuota.Fecha);
        ProximaEmision = Periodicidad.Avanzar(cuota.Fecha, DiaDelMes);
    }

    private void Terminar(Autor? quien, DateTimeOffset ahora)
    {
        if (Activa && HaTerminado)
        {
            Activa = false;
            Apuntar(TipoSucesoPeriodica.Terminada, "Era la última: ya ha terminado.", quien, ahora);
        }
    }

    private string Texto(string texto, CuotaPeriodica cuota, string? idioma, int maximo) =>
        TextoPeriodico.Rellenar(texto, cuota, MaximoFacturas, idioma) is var relleno && relleno.Length > maximo ? relleno[..maximo] : relleno;

    private int RevisionesHasta(DateOnly fecha)
    {
        var veces = 0;
        while (Revision == RevisionPrecios.Porcentaje && ProximaRevision is { } dia && dia.AddYears(veces) <= fecha)
        {
            veces++;
        }

        return veces;
    }

    private decimal Revisado(decimal precio, int veces)
    {
        for (var i = 0; i < veces; i++)
        {
            precio = Subido(precio, RevisionPorcentaje ?? 0m);
        }

        return precio;
    }

    /// <summary>Con los decimales que ya tenía, y dos como poco: 45,00 € sigue siendo un precio con céntimos.</summary>
    private static decimal Subido(decimal precio, decimal porcentaje) =>
        Math.Round(precio * (1m + (porcentaje / 100m)), Math.Max(2, Decimales(precio)), MidpointRounding.AwayFromZero);

    private static int Decimales(decimal precio) => Math.Min(6, (int)((precio / 1.0000000000000000000000000000m).Scale));

    private void AplicarRevision(decimal porcentaje, int veces)
    {
        foreach (var linea in _lineas.Where(l => !l.SegunTarifa))
        {
            var precio = linea.PrecioUnitario;
            for (var i = 0; i < veces; i++)
            {
                precio = Subido(precio, porcentaje);
            }

            linea.PonerPrecio(precio, linea.PorcentajeDescuento);
        }
    }

    private void Apuntar(TipoSucesoPeriodica tipo, string texto, Autor? quien, DateTimeOffset ahora, Guid? facturaId = null) =>
        Sucesos = [new SucesoPeriodica(ahora, tipo, texto, quien?.Nombre, facturaId), .. Sucesos.Take(SucesosQueSeGuardan - 1)];

    /// <summary>« del 01/02/2026 (febrero de 2026)».</summary>
    private static string Cual(CuotaPeriodica cuota) =>
        $" del {cuota.Fecha:dd/MM/yyyy}{(cuota is { Desde: { } desde, Hasta: { } hasta } ? $" ({TextoPeriodico.EnPalabras(new Periodo(desde, hasta))})" : string.Empty)}";

    private static string EnTantoPorCiento(decimal porcentaje) => $"{Redondeo.FormatearCompacto(porcentaje)} %";

    private Error YaTermino() => Error.Conflicto("recurrente.terminada", $"«{Nombre}» está finalizada. Para seguir facturándola, modifica su duración.");

    /// <summary>Lo que se dice en el historial cuando cambia.</summary>
    private List<(string Que, string Valor)> Resumen() =>
    [
        ("Nombre", Nombre),
        ("Periodicidad", Periodicidad.ToString().ToLowerInvariant()),
        ("Próxima", $"{ProximaEmision:dd/MM/yyyy}"),
        ("Hasta", FechaFin is { } fin ? $"{fin:dd/MM/yyyy}" : MaximoFacturas is { } maximo ? $"{maximo} facturas" : "sin fin"),
        ("Suma de sus líneas", $"{Redondeo.Formatear(_lineas.Sum(l => l.Base))} {(DivisasConocidas.EsEuro(Divisa) ? "€" : Divisa)}"),
        ("IRPF", EnTantoPorCiento(PorcentajeIrpf)),
        ("Revisión de precios", Revision switch
        {
            RevisionPrecios.Porcentaje => $"{EnTantoPorCiento(RevisionPorcentaje ?? 0m)} el {ProximaRevision:dd/MM/yyyy}",
            RevisionPrecios.Avisar => $"avisar el {ProximaRevision:dd/MM/yyyy}",
            _ => "no",
        }),
        ("Emisión", EmisionAutomatica ? "automática" : "manual"),
        ("Envío por correo", EnviarPorCorreo ? "sí" : "no"),
        ("Responsable", ResponsableNombre ?? "sin asignar"),
    ];

    private static bool PorcentajeValido(decimal porcentaje) => porcentaje is > -100m and <= 100m;

    private static Error RevisionNoValida() => Error.Validacion("recurrente.revision_porcentaje", "Los precios pueden cambiar entre un −99 % y un 100 % cada vez.");

    private static Error? Validar(DatosPeriodica d, int ultimaCuota)
    {
        if (string.IsNullOrWhiteSpace(d.Nombre))
        {
            return No("sin_nombre", "La factura periódica necesita un nombre.");
        }

        if (d.Nombre.Trim().Length > LongitudMaximaNombre)
        {
            return No("nombre_largo", $"El nombre no puede pasar de {LongitudMaximaNombre} caracteres.");
        }

        if (!Enum.IsDefined(d.Periodicidad) || !Enum.IsDefined(d.Periodo))
        {
            return No("periodicidad", "La periodicidad no es válida.");
        }

        if (d.DiaDelMes is { } dia and (< 1 or > CalendarioPeriodico.UltimoDia))
        {
            return No("dia_del_mes", $"El mes no tiene día {dia}.");
        }

        if (d.FechaFin is { } fin && fin < d.ProximaEmision && ultimaCuota == 0)
        {
            return No("fecha_fin", "La fecha de fin no puede ser anterior a la próxima emisión.");
        }

        if (d.MaximoFacturas is { } maximo && maximo < Math.Max(1, ultimaCuota))
        {
            return No("maximo_facturas", ultimaCuota > 0 ? $"Ya se han emitido {ultimaCuota}: el total no puede ser menor." : "Indica al menos una factura.");
        }

        if (d.PorcentajeIrpf is < 0 or > IrpfMaximo)
        {
            return No("irpf_invalido", "El porcentaje de IRPF no es válido.");
        }

        if (!Enum.IsDefined(d.Revision) || (d.Revision != RevisionPrecios.Ninguna && d.ProximaRevision is null))
        {
            return No("revision_fecha", "Indica la fecha de revisión de precios.");
        }

        if (d.Revision == RevisionPrecios.Porcentaje && (d.RevisionPorcentaje is not { } tanto || tanto == 0m || !PorcentajeValido(tanto)))
        {
            return d.RevisionPorcentaje is null or 0m ? No("revision_sin_porcentaje", "Indica la variación anual de los precios.") : RevisionNoValida();
        }

        if (DatosCargo.NoCaben(d.Cargos ?? [], d.Lineas.Select(l => l.Id).OfType<Guid>()) is { } noCaben)
        {
            return noCaben;
        }

        return TextoPeriodico.Comprobar(d.Cabecera.Observaciones, d.Periodo, d.MaximoFacturas) ?? TextoPeriodico.Comprobar(d.Cabecera.Referencia, d.Periodo, d.MaximoFacturas) ?? ValidarLineas(d);
    }

    private static Error? ValidarLineas(DatosPeriodica d)
    {
        if (d.Lineas.Count == 0)
        {
            return No("sin_lineas", "La factura periódica debe tener al menos una línea.");
        }

        foreach (var linea in d.Lineas)
        {
            if (string.IsNullOrWhiteSpace(linea.Descripcion))
            {
                return No("linea_sin_descripcion", "Cada línea necesita una descripción.");
            }

            if (linea.Descripcion.Trim().Length > LineaAlbaranVenta.LongitudMaximaDescripcion)
            {
                return No("linea_larga", $"La descripción de una línea no puede pasar de {LineaAlbaranVenta.LongitudMaximaDescripcion} caracteres.");
            }

            if (linea.Cantidad <= 0)
            {
                return No("linea_cantidad", "La cantidad debe ser mayor que cero.");
            }

            if (linea.PrecioUnitario < 0)
            {
                return No("linea_precio", "El precio no puede ser negativo.");
            }

            if (linea.PorcentajeDescuento is < 0 or > 100)
            {
                return No("linea_descuento", "El descuento debe estar entre 0 y 100.");
            }

            if (TextoPeriodico.Comprobar(linea.Descripcion, d.Periodo, d.MaximoFacturas) is { } marca)
            {
                return marca;
            }
        }

        return null;
    }

    private static Error No(string codigo, string mensaje) => Error.Validacion($"recurrente.{codigo}", mensaje);
}

/// <summary>Una línea de una factura periódica.</summary>
/// <param name="Descripcion">Puede llevar marcas que cambian en cada factura: ver <see cref="TextoPeriodico"/>.</param>
/// <param name="Servicio">Es un servicio: sin recargo de equivalencia.</param>
public sealed record LineaPlantilla(
    string Descripcion,
    decimal Cantidad,
    decimal PrecioUnitario,
    string CodigoIva,
    decimal PorcentajeIva,
    decimal PorcentajeDescuento = 0m,
    Guid? ProductoId = null,
    bool SegunTarifa = false,
    bool Servicio = false)
{
    /// <summary>La línea de la periódica: la que dicen los cargos y abonos de una sola.</summary>
    public Guid? Id { get; init; }
}

/// <summary>
/// Línea de una factura periódica. Se copia a cada factura emitida; sus importes aquí son solo orientativos, la factura real los recalcula al emitir.
/// </summary>
public sealed class LineaRecurrente : EntidadBase<Guid>
{
    private LineaRecurrente(Guid id)
        : base(id)
    {
        Descripcion = null!;
        CodigoIva = null!;
    }

    internal LineaRecurrente(Guid empresaId, int orden, LineaPlantilla datos)
        : base(datos.Id ?? Guid.NewGuid())
    {
        EmpresaId = empresaId;
        Orden = orden;
        ProductoId = datos.ProductoId;
        Descripcion = datos.Descripcion.Trim();
        Cantidad = datos.Cantidad;
        CodigoIva = datos.CodigoIva;
        PorcentajeIva = datos.PorcentajeIva;
        SegunTarifa = datos.SegunTarifa;
        Servicio = datos.Servicio;
        PonerPrecio(datos.PrecioUnitario, datos.PorcentajeDescuento);
    }

    public Guid EmpresaId { get; private set; }

    /// <summary>Puesto de la línea en el documento (1, 2, 3…): el orden en que se escribió.</summary>
    public int Orden { get; private set; }

    public Guid? ProductoId { get; private set; }

    public string Descripcion { get; private set; }

    public decimal Cantidad { get; private set; }

    public decimal PrecioUnitario { get; private set; }

    public decimal PorcentajeDescuento { get; private set; }

    public string CodigoIva { get; private set; }

    public decimal PorcentajeIva { get; private set; }

    /// <summary>
    /// Cada factura lleva el precio y el descuento que le toquen al cliente el día que se emita. Los de aquí son los de la última
    /// vez que se calcularon. Falso: siempre los de la línea.
    /// </summary>
    public bool SegunTarifa { get; private set; }

    /// <summary>Es un servicio: sin recargo de equivalencia.</summary>
    public bool Servicio { get; private set; }

    public decimal Base { get; private set; }

    public decimal CuotaIva { get; private set; }

    internal void PonerPrecio(decimal precio, decimal descuento)
    {
        PrecioUnitario = Redondeo.PrecioLinea(precio);
        PorcentajeDescuento = descuento;
        Base = Redondeo.Dos(Cantidad * PrecioUnitario * (1 - (PorcentajeDescuento / 100m)));
        CuotaIva = Redondeo.Dos(Base * PorcentajeIva / 100m);
    }
}

/// <summary>Se ha creado una factura recurrente.</summary>
public sealed record FacturaRecurrenteCreada(
    Guid FacturaRecurrenteId,
    Guid EmpresaId,
    string Nombre,
    DateTimeOffset OcurridoEn) : IEventoDominio;
