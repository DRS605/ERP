using System.Globalization;
using AlxorCore.Documentos.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Terceros.Dominio;
using AlxorCore.Tesoreria.Aplicacion;

namespace AlxorCore.Informes.Aplicacion;

/// <summary>
/// Compone el impreso de la ficha de situación de un cliente o de un proveedor: la cabecera con sus datos y
/// condiciones, los avisos (baja, límite superado, bloqueos), las cifras destacadas y una sección por cada
/// bloque de documentos abiertos. Lo imprime <see cref="GenerarPdfFicha"/> con la plantilla de la empresa.
/// </summary>
public static class ImpresoSituacionTerceros
{
    // La aplicación corre en modo de globalización invariante: los decimales se escriben a mano con coma.
    private static readonly CultureInfo Es = CultureInfo.InvariantCulture;

    public static FichaPdf Cliente(SituacionClienteDto s)
    {
        ArgumentNullException.ThrowIfNull(s);
        var r = s.Riesgo;
        var c = s.Cliente;

        var avisos = new List<FichaPdfAviso>();
        if (!c.Activo)
        {
            avisos.Add(new FichaPdfAviso("Cliente dado de baja: no se ofrece en los documentos nuevos."));
        }

        if (r.Estado == EstadoRiesgo.Superado && r.Limite is { } limiteSuperado)
        {
            avisos.Add(new FichaPdfAviso($"Riesgo superado: {Eur(r.Riesgo)} sobre un límite de {Eur(limiteSuperado)}.", TonoFichaPdf.Alerta));
        }

        avisos.AddRange(s.Bloqueos.Select(Aviso));

        var facturasVencidas = r.Facturas.Count(f => f.Vencido > 0m);
        var vigentes = s.Presupuestos.Count(p => !p.Caducado);
        var caducados = s.Presupuestos.Count - vigentes;
        var cifras = new List<FichaPdfCifra>
        {
            new("Riesgo", Eur(r.Riesgo), r.Limite is { } l ? $"{Porcentaje(r.PorcentajeConsumido)} de {Eur(l)}" : null, Tono(r.Estado)),
            new("Disponible", r.Disponible is { } d ? Eur(d) : "Sin límite", Avales(r.AvalVigente, r.Descubierto),
                r.Disponible is < 0m ? TonoFichaPdf.Alerta : TonoFichaPdf.Normal),
            new("Vencido", Eur(r.Vencido), facturasVencidas == 0 ? "Nada vencido" : Contar(facturasVencidas, "factura vencida", "facturas vencidas"),
                r.Vencido > 0m ? TonoFichaPdf.Alerta : TonoFichaPdf.Normal),
            new("Por vencer", Eur(r.PorVencer), NotaPorVencer(r.AbonosPendientes, r.CarteraInicial)),
            new("Servido sin facturar", Eur(r.ServidoSinFacturar), r.IncluyeServidoSinFacturar ? "Suma al riesgo" : "No suma al riesgo"),
            new("Pedido sin servir", Eur(r.PedidoSinServir), r.IncluyePedidosSinServir ? "Suma al riesgo" : "No suma al riesgo"),
            CifraActividad("Ventas", s.Actividad),
            new("Presupuestos vigentes", Eur(s.TotalPresupuestos),
                caducados == 0 ? Contar(vigentes, "presupuesto", "presupuestos") : $"{Contar(vigentes, "vigente", "vigentes")} · {Contar(caducados, "caducado", "caducados")}"),
        };

        var secciones = new List<FichaPdfSeccion>
        {
            new("Facturas pendientes de cobro",
                [Col("Factura"), Col("Emisión"), Col("Próx. vencimiento"), Num("Total"), Num("Pendiente"), Num("Vencido"), Num("Días venc.")],
                r.Facturas.Select(f => Fila(
                    f.Pendiente < 0m ? $"{f.Numero} (abono)" : f.Numero, Fecha(f.FechaEmision), Fecha(f.ProximoVencimiento),
                    Importe(f.Total), Importe(f.Pendiente), Importe(f.Vencido), f.DiasVencido > 0 ? f.DiasVencido.ToString(Es) : "")).ToList(),
                r.Facturas.Count == 0 ? null : ["Total", "", "", Importe(r.Facturas.Sum(f => f.Total)), Importe(r.Facturas.Sum(f => f.Pendiente)), Importe(r.Facturas.Sum(f => f.Vencido)), ""],
                "Sin facturas pendientes de cobro.", "Importes con IVA. Lo cobrado se descuenta de los vencimientos por orden."),
        };

        if (r.PartidasCartera.Count > 0)
        {
            secciones.Add(new FichaPdfSeccion("Cartera inicial pendiente",
                [Col("Referencia"), Col("Emisión"), Col("Vencimiento"), Col("Situación"), Num("Pendiente")],
                r.PartidasCartera.Select(p => Fila(p.Referencia ?? "—", Fecha(p.FechaEmision), Fecha(p.Vencimiento), p.Vencida ? "Vencida" : "Por vencer", Importe(p.Pendiente))).ToList(),
                ["Total", "", "", "", Importe(r.PartidasCartera.Sum(p => p.Pendiente))]));
        }

        secciones.Add(new FichaPdfSeccion("Pedidos abiertos",
            [Col("Pedido"), Col("Fecha"), Col("Estado"), Num("Servido sin facturar"), Num("Sin servir"), Num("Pendiente")],
            r.Pedidos.Select(p => Fila(Para(p.AlbaranId is null ? p.NumeroCompleto : $"Albarán {p.NumeroCompleto}", p.EntregadoA), Fecha(p.Fecha), p.AlbaranId is null ? EstadoPedidoVenta(p.Estado) : ImpresosAlbaranes.Estado(p.Estado), Importe(p.ServidoSinFacturar), Importe(p.SinServir),
                Importe(p.ServidoSinFacturar + p.SinServir))).ToList(),
            r.Pedidos.Count == 0 ? null : ["Total", "", "", Importe(r.ServidoSinFacturar), Importe(r.PedidoSinServir), Importe(r.ServidoSinFacturar + r.PedidoSinServir)],
            "Sin pedidos abiertos.", "Importes con IVA de lo que falta por facturar de cada pedido."));

        secciones.Add(new FichaPdfSeccion("Albaranes pendientes de facturar",
            [Col("Albarán"), Col("Fecha"), Col("Pedido"), Col("Referencia"), Col("Situación"), Num("Base"), Num("Importe")],
            s.Albaranes.Select(a => Fila(Para(a.NumeroCompleto, a.EntregadoA), Fecha(a.Fecha), a.PedidoNumero ?? "", a.Referencia ?? "", ImpresosAlbaranes.Estado(a.Estado), Importe(a.Base), Importe(a.Importe))).ToList(),
            s.Albaranes.Count == 0 ? null : ["Total", "", "", "", "", Importe(s.Albaranes.Sum(a => a.Base)), Importe(s.TotalAlbaranes)],
            "Sin albaranes pendientes de facturar.",
            "Al precio de cada albarán. Importe con IVA."));

        secciones.Add(new FichaPdfSeccion("Presupuestos abiertos",
            [Col("Presupuesto"), Col("Fecha"), Col("Validez"), Col("Situación"), Num("Total")],
            s.Presupuestos.Select(p => Fila(p.NumeroCompleto, Fecha(p.Fecha), Fecha(p.Validez), p.Caducado ? "Caducado" : "Vigente", Importe(p.Total))).ToList(),
            s.Presupuestos.Count == 0 ? null : ["Total", "", "", "", Importe(s.Presupuestos.Sum(p => p.Total))],
            "Sin presupuestos abiertos."));

        if (r.Avales.Count > 0)
        {
            secciones.Add(new FichaPdfSeccion("Avales y garantías",
                [Col("Entidad"), Col("Referencia"), Col("Vencimiento"), Col("Situación"), Num("Importe")],
                r.Avales.Select(a => Fila(a.Entidad, a.Referencia ?? "", Fecha(a.FechaVencimiento), a.Vigente ? "Vigente" : "No vigente", Importe(a.Importe))).ToList(),
                ["Vigentes", "", "", "", Importe(r.AvalVigente)]));
        }

        secciones.Add(UltimasFacturas(s.Actividad, "Últimas facturas emitidas"));

        return new FichaPdf("Situación de cliente", Subtitulo(c, s.ALaFecha), DatosCabecera(c, true), cifras, secciones, avisos,
            $"situacion-cliente-{GenerarPdfFicha.Slug($"{c.Codigo} {c.Nombre}")}-{s.ALaFecha:yyyyMMdd}.pdf");
    }

    public static FichaPdf Proveedor(SituacionProveedorDto s)
    {
        ArgumentNullException.ThrowIfNull(s);
        var p = s.Proveedor;
        var rol = s.EsAcreedor ? "acreedor" : "proveedor";

        var avisos = new List<FichaPdfAviso>();
        if (!p.Activo)
        {
            avisos.Add(new FichaPdfAviso($"{Mayuscula(rol)} dado de baja: no se ofrece en los documentos nuevos."));
        }

        if (s.Estado == EstadoRiesgo.Superado && s.Limite is { } limiteSuperado)
        {
            avisos.Add(new FichaPdfAviso($"Límite superado: {Eur(s.PendientePago)} pendientes de pago sobre un límite de {Eur(limiteSuperado)}.", TonoFichaPdf.Alerta));
        }

        avisos.AddRange(s.Bloqueos.Select(Aviso));

        var plazosVencidos = s.Vencimientos.Count(v => v.DiasVencido > 0);
        var compras = s.Compras;
        var cifras = new List<FichaPdfCifra>
        {
            new("Pendiente de pago", Eur(s.PendientePago), s.Limite is { } l
                ? $"{Porcentaje(s.PorcentajeConsumido)} de {Eur(l)}"
                : Contar(s.Vencimientos.Count, "plazo", "plazos"), Tono(s.Estado)),
            new("Disponible", s.Disponible is { } d ? Eur(d) : "Sin límite", null, s.Disponible is < 0m ? TonoFichaPdf.Alerta : TonoFichaPdf.Normal),
            new("Vencido", Eur(s.Vencido), plazosVencidos == 0 ? "Nada vencido" : Contar(plazosVencidos, "plazo vencido", "plazos vencidos"),
                s.Vencido > 0m ? TonoFichaPdf.Alerta : TonoFichaPdf.Normal),
            new("Por vencer", Eur(s.PorVencer), Contar(s.Vencimientos.Count - plazosVencidos, "plazo", "plazos")),
            new("Recibido sin facturar", Eur(compras.RecibidoSinFacturar), Contar(compras.Albaranes.Count, "albarán", "albaranes")),
            new("Pendiente de recibir", Eur(compras.PendienteRecibir), Contar(compras.Pedidos.Count, "pedido abierto", "pedidos abiertos")),
            new("Pendiente de facturar", Eur(compras.PendienteFacturar), "De los pedidos abiertos"),
            CifraActividad("Compras", s.Actividad),
        };

        var secciones = new List<FichaPdfSeccion>
        {
            new("Vencimientos pendientes de pago",
                [Col("Factura"), Col("Fecha"), Col("Plazo"), Col("Vencimiento"), Num("Importe"), Num("Pendiente"), Num("Días venc.")],
                s.Vencimientos.Select(v => Fila(
                    string.IsNullOrWhiteSpace(v.NumeroFacturaProveedor) ? v.Concepto : v.NumeroFacturaProveedor!, Fecha(v.FechaGasto),
                    v.TotalPlazos > 1 ? $"{v.Numero}/{v.TotalPlazos}" : "Único", Fecha(v.Fecha), Importe(v.Importe), Importe(v.Pendiente),
                    v.DiasVencido > 0 ? v.DiasVencido.ToString(Es) : "")).ToList(),
                s.Vencimientos.Count == 0 ? null : ["Total", "", "", "", Importe(s.Vencimientos.Sum(v => v.Importe)), Importe(s.PendientePago), ""],
                "Sin vencimientos pendientes de pago.", "Importes con IVA y descontada la retención. Lo pagado se descuenta de los plazos por orden."),
            new("Pedidos de compra abiertos",
                [Col("Pedido"), Col("Fecha"), Col("Estado"), Num("Total"), Num("Recibido sin facturar"), Num("Pend. recibir"), Num("Pend. facturar")],
                compras.Pedidos.Select(x => Fila(x.NumeroCompleto, Fecha(x.Fecha), x.Estado, Importe(x.Total), Importe(x.RecibidoSinFacturar),
                    Importe(x.PendienteRecibir), Importe(x.PendienteFacturar))).ToList(),
                compras.Pedidos.Count == 0 ? null : ["Total", "", "", Importe(compras.Pedidos.Sum(x => x.Total)), Importe(compras.RecibidoSinFacturar),
                    Importe(compras.PendienteRecibir), Importe(compras.PendienteFacturar)],
                "Sin pedidos de compra abiertos.", "Importes sin IVA."),
            new("Albaranes pendientes de facturar",
                [Col("Albarán"), Col("Fecha"), Col("Pedido"), Col("Referencia"), Num("Base")],
                compras.Albaranes.Select(a => Fila(a.NumeroCompleto, Fecha(a.Fecha), a.PedidoNumero, a.Referencia ?? "", Importe(a.Base))).ToList(),
                compras.Albaranes.Count == 0 ? null : ["Total", "", "", "", Importe(compras.Albaranes.Sum(a => a.Base))],
                "Sin albaranes pendientes de facturar.",
                "Lo que falta por facturar de cada línea se atribuye a sus albaranes más recientes. Importe sin IVA."),
            UltimasFacturas(s.Actividad, "Últimas facturas recibidas"),
        };

        return new FichaPdf($"Situación de {rol.ToLowerInvariant()}", Subtitulo(p, s.ALaFecha), DatosCabecera(p, false), cifras, secciones, avisos,
            $"situacion-{rol}-{GenerarPdfFicha.Slug($"{p.Codigo} {p.Nombre}")}-{s.ALaFecha:yyyyMMdd}.pdf");
    }

    /// <summary>Nombre del estado de un pedido de venta abierto tal como se lee en pantalla.</summary>
    public static string EstadoPedidoVenta(string estado) => estado switch
    {
        "Servido" => "En curso",
        _ => estado,
    };

    private static string Subtitulo(CabeceraSituacionDto c, DateOnly fecha) =>
        $"{(string.IsNullOrWhiteSpace(c.Codigo) ? c.Nombre : $"{c.Codigo} · {c.Nombre}")} · a {Fecha(fecha)}";

    private static List<FichaPdfDato> DatosCabecera(CabeceraSituacionDto c, bool esCliente)
    {
        var telefonos = string.Join(" · ", new[] { c.Telefono, c.Movil }.Where(t => !string.IsNullOrWhiteSpace(t)));
        var datos = new List<FichaPdfDato>
        {
            new("Código", c.Codigo ?? "—"),
            new("NIF", c.Nif ?? "—"),
            new("Razón social", c.Nombre),
            new("Nombre comercial", c.NombreComercial ?? "—"),
            new("Domicilio", c.Domicilio ?? "—"),
            new("Teléfono", telefonos.Length == 0 ? "—" : telefonos),
            new("Email", c.Email ?? "—"),
            new(esCliente ? "Forma de cobro" : "Forma de pago", c.FormaPago ?? "—"),
        };
        if (esCliente)
        {
            datos.Add(new FichaPdfDato("Comercial", c.Comercial ?? "—"));
            datos.Add(new FichaPdfDato("Zona", c.Zona ?? "—"));
        }

        datos.Add(new FichaPdfDato("Tipo", c.Tipo ?? "—"));
        datos.Add(new FichaPdfDato("Límite de riesgo", c.Limite is { } l ? Eur(l) : "Sin límite"));
        datos.Add(new FichaPdfDato("Estado", c.Activo ? "De alta" : "De baja"));
        return datos;
    }

    private static FichaPdfAviso Aviso(BloqueoSituacionDto b)
    {
        var hasta = b.FechaFin is { } fin ? $" (hasta el {Fecha(fin)})" : string.Empty;
        return b.Nivel == NivelBloqueo.Bloqueo
            ? new FichaPdfAviso($"Bloqueado en {b.ProcesoNombre}{hasta}: {b.Motivo}", TonoFichaPdf.Alerta)
            : new FichaPdfAviso($"Aviso en {b.ProcesoNombre}{hasta}: {b.Motivo}", TonoFichaPdf.Aviso);
    }

    private static FichaPdfCifra CifraActividad(string que, ActividadTerceroDto? a)
    {
        if (a is null)
        {
            return new FichaPdfCifra(que, "—");
        }

        var anterior = a.Ejercicio - 1;
        var nota = a.Variacion is { } v
            ? $"{(v > 0m ? "+" : v < 0m ? "−" : "")}{Decimal1(Math.Abs(v))} % frente a {anterior} a la misma fecha"
            : $"{anterior} a la misma fecha: {Eur(a.BaseAnteriorMismoPeriodo)}";
        return new FichaPdfCifra($"{que} {a.Ejercicio}", Eur(a.Base), nota);
    }

    private static FichaPdfSeccion UltimasFacturas(ActividadTerceroDto? a, string titulo) => new(titulo,
        [Col("Factura"), Col("Fecha"), Col("Concepto"), Col("Estado"), Num("Total"), Num("Pendiente")],
        (a?.Recientes ?? []).Select(d => Fila(d.Numero, Fecha(d.Fecha), d.Concepto ?? "", d.Estado, Importe(d.Total), Importe(d.Pendiente))).ToList(),
        null, "Sin facturas.");

    private static string Tono(EstadoRiesgo estado) => estado switch
    {
        EstadoRiesgo.Superado => TonoFichaPdf.Alerta,
        EstadoRiesgo.CercaDelLimite => TonoFichaPdf.Aviso,
        EstadoRiesgo.Holgado => TonoFichaPdf.Bien,
        _ => TonoFichaPdf.Normal,
    };

    private static string? Avales(decimal aval, decimal descubierto) =>
        aval > 0m ? $"Avales {Eur(aval)} · sin cubrir {Eur(descubierto)}" : null;

    private static string? NotaPorVencer(decimal abonos, decimal cartera)
    {
        var partes = new List<string>();
        if (abonos != 0m)
        {
            partes.Add($"Abonos {Eur(abonos)}");
        }

        if (cartera != 0m)
        {
            partes.Add($"Cartera inicial {Eur(cartera)}");
        }

        return partes.Count == 0 ? null : string.Join(" · ", partes);
    }

    /// <summary>El número y, si la mercancía va a otro cliente, a cuál.</summary>
    private static string Para(string numero, string? entregadoA) => entregadoA is null ? numero : $"{numero} · {entregadoA}";

    private static string Contar(int n, string uno, string varios) => $"{n.ToString(Es)} {(n == 1 ? uno : varios)}";

    private static string Mayuscula(string texto) => texto.Length == 0 ? texto : char.ToUpperInvariant(texto[0]) + texto[1..];

    private static string Porcentaje(decimal? p) => p is { } v ? $"{Decimal1(v)} %" : "—";

    private static string Decimal1(decimal v) => Math.Round(v, 1, MidpointRounding.AwayFromZero).ToString("0.0", Es).Replace('.', ',');

    private static string Eur(decimal v) => $"{Redondeo.Formatear(v)} €";

    private static string Importe(decimal v) => Redondeo.Formatear(v);

    private static string Fecha(DateOnly? f) => f is { } d ? d.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture) : "";

    private static InformePdfColumna Col(string titulo) => new(titulo, false);

    private static InformePdfColumna Num(string titulo) => new(titulo, true);

    private static string[] Fila(params string[] celdas) => celdas;
}
