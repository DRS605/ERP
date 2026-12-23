using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;

namespace AlxorCore.Contabilidad.Dominio.Plastico;

/// <summary>Lo que cuadra o no de un artículo que fabrica la empresa: lo que debería quedar según el libro y lo que hay en el almacén.</summary>
public sealed record CuadrePlastico(Guid ProductoId, string Articulo, ClavePlastico Clave, RegimenPlastico Regimen, decimal Inicial, decimal Fabricado, decimal Entregado, decimal Bajas,
    decimal Queda, decimal Almacen, decimal DiferenciaNoReciclado)
{
    /// <summary>Lo que falta en el almacén si es negativa, o lo que sobra.</summary>
    public decimal Diferencia => ImpuestoPlastico.Kg(Almacen - Queda);
}

/// <summary>El libro de un periodo y lo que hay que mirar antes de presentarlo.</summary>
/// <param name="SinEfecto">Lo que se decidió que no cambia nada: lo devuelto que volvió al almacén.</param>
/// <param name="Cuadre">Fabricante: el libro frente al almacén, por artículo.</param>
/// <param name="PorRevisar">Fabricante: lo que quitan las rectificativas y aún no se ha dicho qué pasó.</param>
/// <param name="Propuestas">Solicitud de devolución: lo enviado fuera que no consta comprado en la UE.</param>
public sealed record ResultadoPlastico(IReadOnlyList<AsientoPlastico> Libro, IReadOnlyList<AsientoPlastico> SinEfecto, IReadOnlyList<CuadrePlastico> Cuadre,
    IReadOnlyList<RectificacionPlastico> PorRevisar, IReadOnlyList<OperacionPlastico> Propuestas, IReadOnlyList<string> Avisos);

/// <summary>Una declaración presentada de otro periodo: su fecha dice hasta cuándo lo que salió de España estaba exento.</summary>
public sealed record PresentacionPlastico(DateOnly Desde, DateOnly Hasta, DateOnly Fecha);

/// <summary>
/// El cálculo del impuesto sobre los envases de plástico: qué va al libro de cada periodo y cómo tributa (arts. 67 a 82 de la Ley 7/2022). No lee
/// nada: recibe los movimientos y los apuntes.
/// </summary>
public static class CalculoPlastico
{
    private const decimal KgMensualesExentos = 5m;

    /// <summary>
    /// El día en que tributa lo comprado en otro país de la UE: el 15 del mes siguiente a la salida del transporte o, si es antes, el de la factura
    /// del proveedor (art. 74.3).
    /// </summary>
    public static DateOnly Devengo(DateOnly salida, DateOnly? factura)
    {
        var quince = new DateOnly(salida.Year, salida.Month, 15).AddMonths(1);
        return factura is { } f && f < quince ? f : quince;
    }

    /// <summary>La contabilidad de quien fabrica: existencias, fabricación, entregas y bajas.</summary>
    public static ResultadoPlastico DeFabricante(PeriodoPlastico periodo, FabricacionPlastico almacen, IReadOnlyList<OperacionPlastico> ventas,
        IReadOnlyList<RectificacionPlastico> rectificaciones, IReadOnlyList<ApuntePlastico> apuntes)
    {
        ArgumentNullException.ThrowIfNull(periodo);
        ArgumentNullException.ThrowIfNull(almacen);
        var delPeriodo = apuntes.Where(a => a.Fecha >= periodo.Desde && a.Fecha <= periodo.Hasta).ToList();
        var asientos = almacen.Iniciales.Where(e => e.Kg > 0m)
            .Select(e => new AsientoPlastico(0, ConceptoPlastico.ExistenciaInicial, e.Clave, e.ProductoId, e.Articulo, periodo.Desde, $"Existencias a {periodo.Desde.AddDays(-1):dd/MM/yyyy}",
                e.Kg, e.KgNoReciclado, e.Regimen, Origen: DocumentoPlastico.Almacen))
            .Concat(almacen.Fabricado.Select(o => De(o, ConceptoPlastico.Fabricacion)))
            .Concat(ventas.Where(v => v.Fabricado).Select(v => De(v, ConceptoPlastico.Entrega)))
            .Concat(delPeriodo.Select(De)).ToList();

        var decididas = delPeriodo.Where(a => a.DocumentoId is not null).Select(a => (a.DocumentoId, a.ProductoId)).ToHashSet();
        var porRevisar = rectificaciones.Where(r => !decididas.Contains((r.DocumentoId, r.ProductoId))).ToList();
        var avisos = new List<string>();
        if (almacen.SinStock.Count > 0)
        {
            avisos.Add($"{Nombres(almacen.SinStock)}: sin control de stock no se sabe cuánto se fabrica ni cuánto queda. Actívalo en su ficha o apúntalo a mano.");
        }

        if (almacen.Iniciales.Concat(almacen.Finales).Where(e => e.Kg < 0m).Select(e => e.Articulo).Distinct().ToList() is { Count: > 0 } negativos)
        {
            avisos.Add($"{Nombres(negativos)}: el almacén tiene existencias negativas. Falta alguna entrada.");
        }

        var libro = Numerar(ActividadPlastico.Fabricante, asientos);
        if (libro.Where(a => a.Tributa).Sum(a => a.KgNoReciclado) < 0m)
        {
            avisos.Add("Las entregas que no se hicieron suman más que las del periodo: la base se queda en cero.");
        }

        return new ResultadoPlastico(libro, asientos.Where(a => a.Concepto == ConceptoPlastico.VueltaAlAlmacen).ToList(), Cuadrar(almacen, asientos), porRevisar, [], avisos);
    }

    /// <summary>
    /// El libro de quien compra en otros países de la UE. Lo que después sale de España o se destruye está exento si pasa antes de acabar el plazo
    /// de la declaración en la que tributa (art. 75.d y e), y si no, deduce lo pagado (art. 80.1).
    /// </summary>
    /// <param name="compras">Todo lo comprado, no solo lo del periodo: lo que sale ahora pudo comprarse antes.</param>
    /// <param name="ventas">Lo vendido fuera de España, en las mismas fechas.</param>
    public static ResultadoPlastico DeAdquirente(PeriodoPlastico periodo, IReadOnlyList<OperacionPlastico> compras, IReadOnlyList<OperacionPlastico> ventas,
        IReadOnlyList<ApuntePlastico> apuntes, IReadOnlyList<PresentacionPlastico> presentadas)
    {
        ArgumentNullException.ThrowIfNull(periodo);
        var (capas, salidas) = Repartir(periodo.EsMensual, compras, ventas, apuntes, presentadas);
        var asientos = capas.Where(c => c.Devengo >= periodo.Desde && c.Devengo <= periodo.Hasta).SelectMany(c => c.Asientos()).ToList();
        var avisos = new List<string>();
        foreach (var (capa, salida, kg, noReciclado, dia) in salidas.SelectMany(s => s.Deducciones).Where(d => d.Dia >= periodo.Desde && d.Dia <= periodo.Hasta))
        {
            asientos.Add(salida with { Kg = kg, KgNoReciclado = noReciclado, Deduce = true });
            if (!presentadas.Any(p => p.Desde <= capa.Devengo && p.Hasta >= capa.Devengo))
            {
                avisos.Add($"{salida.Articulo}: se deduce lo pagado en {PeriodoPlastico.De(capa.Devengo, periodo.EsMensual)}, y esa declaración no consta presentada.");
            }
        }

        avisos.AddRange(salidas.Where(s => s.Asiento.ApunteId is not null && ImpuestoPlastico.Kg(s.SinCompra) > 0m && s.Asiento.Fecha >= periodo.Desde && s.Asiento.Fecha <= periodo.Hasta)
            .Select(s => $"{s.Asiento.Articulo}: {Kilos(s.SinCompra)} del apunte «{s.Asiento.Justificante}» no constan comprados en otro país de la UE, y no deducen."));
        return new ResultadoPlastico(Numerar(ActividadPlastico.Adquirente, asientos), [], [], [], [], avisos.Distinct().ToList());
    }

    /// <summary>
    /// La solicitud de devolución de un trimestre: lo que se ha apuntado, y lo que se propone porque salió de España y no consta comprado en la UE ni
    /// lo fabrica la empresa, así que el impuesto se pagó al comprarlo aquí.
    /// </summary>
    public static ResultadoPlastico DeDevolucion(PeriodoPlastico periodo, bool mensual, IReadOnlyList<OperacionPlastico> compras, IReadOnlyList<OperacionPlastico> ventas,
        IReadOnlyList<ApuntePlastico> apuntesAdquirente, IReadOnlyList<PresentacionPlastico> presentadas, IReadOnlyList<ApuntePlastico> solicitudes)
    {
        ArgumentNullException.ThrowIfNull(periodo);
        var pedidas = solicitudes.Where(a => a.DocumentoId is not null).Select(a => (a.DocumentoId, a.ProductoId)).ToHashSet();
        var propuestas = Repartir(mensual, compras, ventas, apuntesAdquirente, presentadas).Salidas
            .Where(s => s.Venta is { Regimen: RegimenPlastico.Sujeto } v && v.Fecha >= periodo.Desde && v.Fecha <= periodo.Hasta && ImpuestoPlastico.Kg(s.SinCompraNoReciclado) > 0m
                && !pedidas.Contains((v.DocumentoId, v.ProductoId)))
            .Select(s => s.Venta! with { Kg = ImpuestoPlastico.Kg(s.SinCompra), KgNoReciclado = ImpuestoPlastico.Kg(s.SinCompraNoReciclado) }).ToList();
        var pedido = solicitudes.Where(a => a.Fecha >= periodo.Desde && a.Fecha <= periodo.Hasta).Select(De).ToList();
        return new ResultadoPlastico(Numerar(ActividadPlastico.Devolucion, pedido), [], [], [], propuestas, []);
    }

    // ------------------------------------------------------------------------------ Compras y salidas

    /// <summary>Una compra a otro país de la UE, y lo que de ella ha ido saliendo.</summary>
    private sealed class Capa(AsientoPlastico asiento, DateOnly llegada, DateOnly devengo, DateOnly limite, DateOnly finPeriodo)
    {
        private readonly Dictionary<RegimenPlastico, (decimal Kg, decimal KgNoReciclado)> _exento = [];

        public AsientoPlastico Asiento { get; } = asiento;

        public DateOnly Llegada { get; } = llegada;

        public DateOnly Devengo { get; } = devengo;

        /// <summary>Hasta qué día lo que sale está exento: el final del plazo de su declaración, o el día en que se presentó.</summary>
        public DateOnly Limite { get; } = limite;

        public DateOnly FinPeriodo { get; } = finPeriodo;

        public RegimenPlastico Regimen { get; set; } = asiento.Regimen;

        public decimal Queda { get; private set; } = asiento.Kg;

        public decimal NoReciclado(decimal kg) => Asiento.Kg == 0m ? 0m : kg * Asiento.KgNoReciclado / Asiento.Kg;

        public decimal Sacar(decimal kg)
        {
            var sale = Math.Min(kg, Queda);
            Queda -= sale;
            return sale;
        }

        public void Eximir(RegimenPlastico regimen, decimal kg)
        {
            var (suyo, noReciclado) = _exento.GetValueOrDefault(regimen);
            _exento[regimen] = (suyo + kg, noReciclado + NoReciclado(kg));
        }

        /// <summary>Un asiento con lo que tributa y otro por cada motivo por el que parte no lo hace.</summary>
        public IEnumerable<AsientoPlastico> Asientos()
        {
            var resto = Asiento with
            {
                Fecha = Devengo,
                Regimen = Regimen,
                Kg = Asiento.Kg - _exento.Values.Sum(e => e.Kg),
                KgNoReciclado = Asiento.KgNoReciclado - _exento.Values.Sum(e => e.KgNoReciclado),
            };
            return (ImpuestoPlastico.Kg(resto.Kg) > 0m || _exento.Count == 0 ? [resto] : Array.Empty<AsientoPlastico>())
                .Concat(_exento.OrderBy(e => e.Key).Select(e => resto with { Regimen = e.Key, Kg = e.Value.Kg, KgNoReciclado = e.Value.KgNoReciclado }));
        }
    }

    private sealed record Deduccion(Capa Capa, AsientoPlastico Salida, decimal Kg, decimal KgNoReciclado, DateOnly Dia);

    /// <summary>Lo que sale de España, se destruye o se devuelve, con la parte de cada compra que le toca.</summary>
    private sealed class Salida(AsientoPlastico asiento, OperacionPlastico? venta)
    {
        public AsientoPlastico Asiento { get; } = asiento;

        public OperacionPlastico? Venta { get; } = venta;

        public List<Deduccion> Deducciones { get; } = [];

        /// <summary>Lo que no consta comprado en la UE.</summary>
        public decimal SinCompra { get; set; } = asiento.Kg;

        public decimal SinCompraNoReciclado => Asiento.Kg == 0m ? 0m : SinCompra * Asiento.KgNoReciclado / Asiento.Kg;
    }

    /// <summary>Reparte lo que sale entre lo comprado de ese artículo, empezando por lo más antiguo.</summary>
    private static (List<Capa> Capas, List<Salida> Salidas) Repartir(bool mensual, IReadOnlyList<OperacionPlastico> compras, IReadOnlyList<OperacionPlastico> ventas,
        IReadOnlyList<ApuntePlastico> apuntes, IReadOnlyList<PresentacionPlastico> presentadas)
    {
        var capas = compras.Select(o => Nueva(De(o, ConceptoPlastico.Adquisicion), o.Fecha, Devengo(o.Fecha, o.FechaFactura)))
            .Concat(apuntes.Where(a => a.Concepto == ConceptoPlastico.Adquisicion).Select(a => Nueva(De(a), a.Fecha, a.Fecha)))
            .Where(c => c.Devengo >= ImpuestoPlastico.EnVigorDesde)
            .OrderBy(c => c.Llegada).ThenBy(c => c.Asiento.Justificante, StringComparer.Ordinal).ToList();

        // Hasta 5 kg al mes de plástico no reciclado en envases, no tributan; con uno más, tributa todo (art. 75.f).
        foreach (var mes in capas.Where(c => c.Asiento.Clave == ClavePlastico.Envase && !ImpuestoPlastico.EsNoSujeto(c.Regimen)).GroupBy(c => (c.Devengo.Year, c.Devengo.Month))
            .Where(g => g.Sum(c => c.Asiento.KgNoReciclado) <= KgMensualesExentos))
        {
            foreach (var capa in mes.Where(c => c.Regimen == RegimenPlastico.Sujeto))
            {
                capa.Regimen = RegimenPlastico.HastaCincoKilos;
            }
        }

        var salidas = ventas.Where(v => v is { FueraDeEspana: true, Fabricado: false }).Select(v => new Salida(De(v, ConceptoPlastico.EnvioFuera) with { Regimen = RegimenPlastico.Sujeto }, v))
            .Concat(apuntes.Where(a => a.Concepto != ConceptoPlastico.Adquisicion).Select(a => new Salida(De(a), null)))
            .OrderBy(s => s.Asiento.Fecha).ThenBy(s => s.Asiento.Justificante, StringComparer.Ordinal).ToList();
        foreach (var salida in salidas.Where(s => s.Asiento.ProductoId is not null))
        {
            foreach (var capa in capas.Where(c => c.Queda > 0m && c.Asiento.ProductoId == salida.Asiento.ProductoId && c.Llegada <= salida.Asiento.Fecha))
            {
                var kg = capa.Sacar(salida.SinCompra);
                salida.SinCompra -= kg;
                if (capa.Regimen == RegimenPlastico.Sujeto)
                {
                    Aplicar(capa, salida, kg);
                }

                if (salida.SinCompra <= 0m)
                {
                    break;
                }
            }
        }

        return (capas, salidas);

        Capa Nueva(AsientoPlastico asiento, DateOnly llegada, DateOnly devengo)
        {
            var periodo = PeriodoPlastico.De(devengo, mensual);
            var suya = presentadas.FirstOrDefault(p => p.Desde <= devengo && p.Hasta >= devengo);
            return new Capa(asiento, llegada, devengo, suya is not null && suya.Fecha < periodo.FinPlazo ? suya.Fecha : periodo.FinPlazo, suya?.Hasta ?? periodo.Hasta);
        }

        static void Aplicar(Capa capa, Salida salida, decimal kg)
        {
            var concepto = salida.Asiento.Concepto;
            if (concepto != ConceptoPlastico.Devolucion && salida.Asiento.Fecha <= capa.Limite)
            {
                capa.Eximir(concepto == ConceptoPlastico.EnvioFuera ? RegimenPlastico.ReenviadoFuera : RegimenPlastico.DestruidoEnPlazo, kg);
                return;
            }

            // Se deduce lo pagado en una declaración anterior: nunca en la misma.
            var dia = salida.Asiento.Fecha > capa.FinPeriodo ? salida.Asiento.Fecha : capa.FinPeriodo.AddDays(1);
            salida.Deducciones.Add(new Deduccion(capa, salida.Asiento, kg, capa.NoReciclado(kg), dia));
        }
    }

    // ------------------------------------------------------------------------------ Libro

    /// <summary>
    /// Junta lo del mismo documento, artículo y régimen, lo ordena por fecha con las existencias iniciales delante, como pide el anexo V de la Orden, y
    /// lo numera. Lo que no va al libro oficial se queda fuera.
    /// </summary>
    private static List<AsientoPlastico> Numerar(ActividadPlastico actividad, IEnumerable<AsientoPlastico> asientos) =>
        asientos.Where(a => ReglasLibroPlastico.Numero(actividad, a.Concepto) is not null || a.Concepto == ConceptoPlastico.Solicitud)
            .GroupBy(a => (a.Concepto, a.ProductoId, a.Articulo, a.Clave, a.Fecha, a.Justificante, a.Regimen, a.Origen, a.DocumentoId, a.ApunteId))
            .Select(g => g.First() with { Kg = g.Sum(a => a.Kg), KgNoReciclado = g.Sum(a => a.KgNoReciclado) })
            .OrderBy(a => a.Concepto == ConceptoPlastico.ExistenciaInicial ? 0 : 1).ThenBy(a => a.Fecha).ThenBy(a => a.Concepto).ThenBy(a => a.Justificante, StringComparer.Ordinal)
            .ThenBy(a => a.Articulo, StringComparer.Ordinal).ThenBy(a => a.Regimen)
            .Select((a, i) => a with { Numero = i + 1 }).ToList();

    private static List<CuadrePlastico> Cuadrar(FabricacionPlastico almacen, List<AsientoPlastico> asientos)
    {
        var finales = almacen.Finales.ToDictionary(e => e.ProductoId);
        var conStock = almacen.Iniciales.Select(e => e.ProductoId).Concat(almacen.Fabricado.Select(o => o.ProductoId)).Concat(finales.Keys).ToHashSet();
        var cuadre = new List<CuadrePlastico>();
        foreach (var g in asientos.Where(a => a.ProductoId is { } id && conStock.Contains(id)).GroupBy(a => a.ProductoId!.Value))
        {
            var (inicial, fabricado, entregado, bajas) = (Suma(ConceptoPlastico.ExistenciaInicial), Suma(ConceptoPlastico.Fabricacion),
                Suma(ConceptoPlastico.Entrega) + Suma(ConceptoPlastico.EntregaNoHecha) - Suma(ConceptoPlastico.VueltaAlAlmacen), Suma(ConceptoPlastico.Baja));
            var hay = finales.GetValueOrDefault(g.Key);
            var primero = g.First();
            cuadre.Add(new CuadrePlastico(g.Key, primero.Articulo, primero.Clave, hay?.Regimen ?? primero.Regimen, Kg(inicial.Kg), Kg(fabricado.Kg), Kg(entregado.Kg), Kg(bajas.Kg),
                Kg(inicial.Kg + fabricado.Kg - entregado.Kg - bajas.Kg), Kg(hay?.Kg ?? 0m),
                Kg((hay?.KgNoReciclado ?? 0m) - (inicial.NoReciclado + fabricado.NoReciclado - entregado.NoReciclado - bajas.NoReciclado))));

            Peso Suma(ConceptoPlastico concepto) => new(g.Where(a => a.Concepto == concepto).Sum(a => a.Kg), g.Where(a => a.Concepto == concepto).Sum(a => a.KgNoReciclado));
        }

        return cuadre.OrderBy(c => c.Articulo, StringComparer.Ordinal).ToList();

        static decimal Kg(decimal kg) => ImpuestoPlastico.Kg(kg);
    }

    private readonly record struct Peso(decimal Kg, decimal NoReciclado)
    {
        public static Peso operator +(Peso a, Peso b) => new(a.Kg + b.Kg, a.NoReciclado + b.NoReciclado);

        public static Peso operator -(Peso a, Peso b) => new(a.Kg - b.Kg, a.NoReciclado - b.NoReciclado);
    }

    private static AsientoPlastico De(OperacionPlastico o, ConceptoPlastico concepto) =>
        new(0, concepto, o.Clave, o.ProductoId, o.Articulo, o.Fecha, o.Documento, o.Kg, o.KgNoReciclado, o.Regimen, o.Tercero, o.Nif, Origen: o.Origen, DocumentoId: o.DocumentoId);

    private static AsientoPlastico De(ApuntePlastico a)
    {
        var signo = a.Concepto == ConceptoPlastico.EntregaNoHecha ? -1m : 1m;
        return new AsientoPlastico(0, a.Concepto, a.Clave, a.ProductoId, a.Articulo, a.Fecha, a.Justificante, signo * a.Kg, signo * a.KgNoReciclado, a.Regimen, a.Tercero, a.Nif,
            Deduce: a.Concepto == ConceptoPlastico.Solicitud || (a is { Actividad: ActividadPlastico.Fabricante, Concepto: ConceptoPlastico.Devolucion }), Motivo: a.Motivo,
            DocumentoId: a.DocumentoId, ApunteId: a.Id);
    }

    private static string Kilos(decimal kg) => ImpuestoPlastico.Kg(kg).ToString("0.###", System.Globalization.CultureInfo.InvariantCulture).Replace('.', ',') + " kg";

    private static string Nombres(IReadOnlyList<string> nombres)
    {
        const int aLaVista = 4;
        return string.Join(", ", nombres.Take(aLaVista)) + (nombres.Count > aLaVista ? $" y {nombres.Count - aLaVista} más" : string.Empty);
    }
}
