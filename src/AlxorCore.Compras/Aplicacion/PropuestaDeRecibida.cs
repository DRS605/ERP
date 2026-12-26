using AlxorCore.Catalogo.Aplicacion;
using AlxorCore.Catalogo.Dominio;
using AlxorCore.Compras.Dominio;
using AlxorCore.Gastos.Aplicacion;
using AlxorCore.Gastos.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Multiempresa;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Organizacion.Aplicacion.Puertos;
using AlxorCore.Recepcion.Aplicacion.Lectura;
using AlxorCore.Recepcion.Aplicacion;
using AlxorCore.Recepcion.Dominio;
using AlxorCore.Terceros.Aplicacion;
using AlxorCore.Terceros.Dominio;

namespace AlxorCore.Compras.Aplicacion;

/// <summary>Un albarán, un pedido o un concepto pendiente que factura el documento recibido.</summary>
/// <param name="Tipo"><c>AlbaranCompra</c>, <c>PedidoCompra</c> o <c>Concepto</c>.</param>
/// <param name="Citado">El documento lo cita. Si no, se ha reconocido por su importe.</param>
public sealed record DocumentoCasadoDto(string Tipo, Guid Id, string NumeroCompleto, DateOnly Fecha, string? Referencia, decimal Importe, bool Citado);

/// <summary>Una línea que no se factura como se recibió o se pidió.</summary>
/// <param name="CantidadFactura">Cero si la factura no la trae.</param>
public sealed record DiferenciaRecibidaDto(string Descripcion, string Documento, string? Unidad, decimal CantidadDocumento, decimal CantidadFactura, decimal PrecioDocumento, decimal PrecioFactura);

/// <summary>Con qué dar de alta a un proveedor que todavía no tiene ficha.</summary>
/// <param name="Nombre">Vacío si no se reconoce en el documento.</param>
public sealed record ProveedorLeidoDto(string Nombre, string? NifFiscal, string? NifIva, string? Calle, string? CodigoPostal, string? Poblacion, string? Provincia, string Pais, string? Email, string? Telefono, string? Divisa, string RegimenIva, string? Iban);

/// <param name="Id">Null si la factura que rectifica no está registrada.</param>
public sealed record RectificadaPropuestaDto(Guid? Id, string? Numero, DateOnly? Fecha);

public sealed record RectificacionPropuestaDto(bool PorSustitucion, string? Motivo, IReadOnlyList<RectificadaPropuestaDto> Facturas);

/// <summary>Un documento recibido con todo lo que se propone para registrarlo.</summary>
/// <param name="Proveedor">Lo leído de quien la expide, si todavía no se sabe quién es.</param>
/// <param name="Vencimientos">Los que trae escritos, si suman su total. Null = los de la forma de pago.</param>
/// <param name="Lineas">Las de sus albaranes y pedidos o, sin ellos, las del documento.</param>
/// <param name="Registrada">La factura de compra que ya tiene ese número, si la hay.</param>
public sealed record PropuestaRecibidaDto(FacturaRecibidaDto Recibida, Guid? ProveedorId, string? ProveedorNombre, ProveedorLeidoDto? Proveedor, string? Numero, DateOnly? Fecha, DateOnly? FechaOperacion, string Divisa,
    decimal? Total, decimal? PorcentajeIrpf, IReadOnlyList<CuotaIndicada> Cuotas, IReadOnlyList<VencimientoLeido>? Vencimientos, LineasParaFactura Lineas, IReadOnlyList<DocumentoCasadoDto> Documentos,
    IReadOnlyList<DiferenciaRecibidaDto> Diferencias, RectificacionPropuestaDto? Rectificacion, FacturaRepetida? Registrada, IReadOnlyList<string> Avisos);

/// <summary>
/// Propone la factura de compra de un documento recibido: de qué proveedor es, qué albaranes o pedidos factura, sus líneas e impuestos, y lo que no cuadra con lo recibido o con la ficha.
/// No registra nada.
/// </summary>
public sealed class ProponerRecibida
{
    private readonly IRepositorioFacturasRecibidas _recibidas;
    private readonly EntradaDeFacturas _entrada;
    private readonly IUnidadDeTrabajoRecepcion _unidad;
    private readonly EmpezarFacturaCompra _empezar;
    private readonly PrepararLineasDeFactura _lineas;
    private readonly ArticulosDeRecibida _articulos;
    private readonly ICatalogoIvaEmpresa _iva;
    private readonly IRepositorioGastos _gastos;
    private readonly IConsultaEmpresas _empresas;
    private readonly IConsultaProveedores _proveedores;
    private readonly CuentasBancariasSujeto _cuentas;
    private readonly IConsultaCuentasPropias _propias;

    public ProponerRecibida(IRepositorioFacturasRecibidas recibidas, EntradaDeFacturas entrada, IUnidadDeTrabajoRecepcion unidad, EmpezarFacturaCompra empezar, PrepararLineasDeFactura lineas, ArticulosDeRecibida articulos,
        ICatalogoIvaEmpresa iva, IRepositorioGastos gastos, IConsultaEmpresas empresas, IConsultaProveedores proveedores, CuentasBancariasSujeto cuentas, IConsultaCuentasPropias propias) =>
        (_recibidas, _entrada, _unidad, _empezar, _lineas, _articulos, _iva, _gastos, _empresas, _proveedores, _cuentas, _propias) =
        (recibidas, entrada, unidad, empezar, lineas, articulos, iva, gastos, empresas, proveedores, cuentas, propias);

    /// <summary>Un documento del proveedor que podría ser el que se factura.</summary>
    private sealed record Candidato(DocumentoCasadoDto Documento, IReadOnlyList<string> Pedidos, ConceptoDeAcreedor? Concepto = null);

    /// <summary>Lo que se factura, ya en líneas.</summary>
    private sealed record Casado(LineasParaFactura Lineas, IReadOnlyList<DocumentoCasadoDto> Documentos, IReadOnlyList<DiferenciaRecibidaDto> Diferencias);

    /// <param name="proveedorId">El que se ha seleccionado, si no es el reconocido.</param>
    public async Task<Resultado<PropuestaRecibidaDto>> EjecutarAsync(Guid empresaId, Guid id, Guid? proveedorId, CancellationToken ct = default)
    {
        if (await _recibidas.ObtenerPorIdAsync(id, ct).ConfigureAwait(false) is not { } recibida || recibida.EmpresaId != empresaId)
        {
            return Fallo(ObtenerFacturaRecibida.NoExiste());
        }

        if (recibida.NoPendiente() is { } no)
        {
            return Fallo(no);
        }

        if (await _entrada.LeerAsync(recibida, ct).ConfigureAwait(false))
        {
            await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        }

        var leida = recibida.Leida ?? new FacturaLeida();
        var avisos = new List<string>();
        var catalogo = await _iva.ObtenerAsync(ct).ConfigureAwait(false);
        if (leida.Formato == FormatoFactura.Ninguno)
        {
            avisos.Add("El documento no contiene texto: introduce los datos de la factura.");
        }

        var (deQuien, inicio) = (proveedorId ?? recibida.ProveedorId, (InicioFacturaCompra?)null);
        if (deQuien is { } quien)
        {
            var empezada = await _empezar.EjecutarAsync(empresaId, quien, leida.Fecha, ct).ConfigureAwait(false);
            if (empezada.EsFallo)
            {
                return Fallo(empezada.Error);
            }

            inicio = empezada.Valor;
        }

        await RevisarAsync(empresaId, recibida, leida, inicio, avisos, ct).ConfigureAwait(false);
        var registrada = await RegistradaAsync(empresaId, inicio, leida.Nif, recibida.NumeroFactura ?? leida.Numero, leida.Fecha, ct).ConfigureAwait(false);
        if (registrada is not null)
        {
            avisos.Add($"La factura {recibida.NumeroFactura ?? leida.Numero} ya está registrada: {registrada.NumeroCompleto}, del {registrada.Fecha:dd/MM/yyyy}.");
        }

        var rectificacion = leida.Rectificativa ? await RectificacionAsync(empresaId, inicio, leida, ct).ConfigureAwait(false) : null;
        var articulos = await _articulos.DeAsync(inicio?.ProveedorId, leida.Lineas, ct).ConfigureAwait(false);
        var casado = inicio is null || rectificacion is not null ? null : await CasarAsync(empresaId, inicio, leida, recibida.Texto, articulos, catalogo, avisos, ct).ConfigureAwait(false);
        var lineas = casado?.Lineas ?? new LineasParaFactura(inicio?.ProveedorId, inicio?.Nombre ?? leida.Nombre, leida.Total is null && leida.Lineas.Count == 0 ? inicio?.Divisa ?? leida.Divisa : leida.Divisa, null, null,
            inicio?.FormaPago ?? new DeMaestro(null, null), DelDocumento(leida, articulos, inicio, catalogo, avisos));
        if (leida.Base is { } trae && casado is { Lineas.Lineas: var suyas } && suyas.Where(l => !l.Suplido).Sum(l => l.Importe) is var suman && !CasacionDeRecibida.Coincide(suman, trae))
        {
            avisos.Add($"La base de la factura es {Redondeo.Formatear(trae)} y la de {(casado.Documentos.Count == 1 ? casado.Documentos[0].NumeroCompleto : "los documentos que factura")}, {Redondeo.Formatear(suman)}: revisa las líneas.");
        }

        return Resultado.Ok(new PropuestaRecibidaDto(FacturaRecibidaDto.Desde(recibida), inicio?.ProveedorId, inicio?.Nombre, inicio is null && (leida.Nombre ?? leida.Nif) is not null ? Alta(leida) : null,
            recibida.NumeroFactura ?? leida.Numero, recibida.FechaFactura ?? leida.Fecha, leida.FechaOperacion == leida.Fecha ? null : leida.FechaOperacion, lineas.Divisa, leida.Total,
            leida.PorcentajeRetencion ?? (leida.Electronica && inicio is { PorcentajeIrpf: > 0m } ? 0m : null), Cuotas(leida, lineas.Lineas, catalogo), Vencimientos(leida), lineas, casado?.Documentos ?? [], casado?.Diferencias ?? [],
            rectificacion, registrada, avisos));
    }

    // ------------------------------------------------------------------------ Lo que no cuadra

    private async Task RevisarAsync(Guid empresaId, FacturaRecibida recibida, FacturaLeida leida, InicioFacturaCompra? inicio, List<string> avisos, CancellationToken ct)
    {
        var propio = (await _empresas.ObtenerAsync(empresaId, ct).ConfigureAwait(false))?.Nif;
        if (leida.NifDestinatario is { } para && propio is not null && !MismoNif(para, propio))
        {
            avisos.Add($"El documento está expedido a {para}, que no es el NIF de la empresa.");
        }
        else if (leida.Formato == FormatoFactura.Pdf && propio is not null && !LectorFacturaPdf.Nifs(recibida.Texto ?? string.Empty).Any(n => MismoNif(n, propio)))
        {
            avisos.Add("En el documento no consta el NIF de la empresa.");
        }

        if (inicio is null)
        {
            return;
        }

        if (inicio.Aviso is { } aviso)
        {
            avisos.Add(aviso);
        }

        if (await _proveedores.ObtenerAsync(inicio.ProveedorId, ct).ConfigureAwait(false) is not { } ficha)
        {
            return;
        }

        if (leida.Nif is { } nif)
        {
            if (new[] { ficha.NifFiscal, ficha.NifIva }.OfType<string>().ToList() is { Count: > 0 } suyos && !suyos.Exists(s => MismoNif(s, nif)))
            {
                avisos.Add($"El NIF del documento es {nif} y el de la ficha de {ficha.Nombre}, {suyos[0]}.");
            }
        }
        else if (recibida.Origen == OrigenRecepcion.Correo && recibida.ProveedorId == inicio.ProveedorId)
        {
            avisos.Add("Proveedor identificado por el remitente del correo: el documento no indica su NIF.");
        }

        var iban = CuentaIban.Normalizar(leida.Iban ?? leida.Vencimientos.Select(v => v.Iban).FirstOrDefault(i => i is not null));
        if (iban is null || ficha.SujetoId is not { } sujeto)
        {
            return;
        }

        // Un cambio de cuenta comunicado en una factura es el fraude más habitual: se dice antes de pagarla.
        var cuentas = await _cuentas.ListarAsync(sujeto, ct).ConfigureAwait(false);
        if (cuentas.Count > 0 && cuentas.All(c => c.Iban != iban) && (await _propias.ListarAsync(ct).ConfigureAwait(false)).All(c => CuentaIban.Normalizar(c.Iban) != iban))
        {
            avisos.Add($"La cuenta de pago del documento, {CuentaIban.Formatear(iban)}, no consta en la ficha del proveedor: confírmala con él antes de pagar.");
        }
    }

    private static bool MismoNif(string a, string b)
    {
        var (uno, otro) = (Nif.Compactar(a), Nif.Compactar(b));
        return uno == otro || $"ES{uno}" == otro || $"ES{otro}" == uno;
    }

    private async Task<FacturaRepetida?> RegistradaAsync(Guid empresaId, InicioFacturaCompra? inicio, string? nif, string? numero, DateOnly? fecha, CancellationToken ct)
    {
        var suNumero = numero?.Replace(" ", string.Empty, StringComparison.Ordinal);
        return string.IsNullOrEmpty(suNumero) || fecha is not { } dia || (inicio is null && nif is null) ? null
            : await _gastos.RepetidaAsync(empresaId, inicio?.ProveedorId, inicio?.Nif ?? nif, suNumero, dia.Year, null, ct).ConfigureAwait(false);
    }

    private async Task<RectificacionPropuestaDto> RectificacionAsync(Guid empresaId, InicioFacturaCompra? inicio, FacturaLeida leida, CancellationToken ct)
    {
        if (leida.Rectifica is not { Numero: { } numero } r)
        {
            return new RectificacionPropuestaDto(leida.Rectifica?.PorSustitucion ?? false, leida.Rectifica?.Motivo, []);
        }

        FacturaRepetida? suya = null;
        DateOnly?[] dias = r.Fecha is null && leida.Fecha is { } dia ? [dia, dia.AddYears(-1)] : [r.Fecha];
        foreach (var fecha in dias)
        {
            suya ??= await RegistradaAsync(empresaId, inicio, leida.Nif, numero, fecha, ct).ConfigureAwait(false);
        }

        return new RectificacionPropuestaDto(r.PorSustitucion, r.Motivo, [new RectificadaPropuestaDto(suya?.Id, numero, r.Fecha)]);
    }

    // ------------------------------------------------------------------------ Los albaranes y pedidos que factura

    private async Task<Casado?> CasarAsync(Guid empresaId, InicioFacturaCompra inicio, FacturaLeida leida, string? texto, IReadOnlyList<ProductoDto?> articulos, CatalogoIva catalogo, List<string> avisos, CancellationToken ct)
    {
        var elegidos = Elegir(inicio, leida, texto, avisos);
        if (elegidos.Count == 0)
        {
            return null;
        }

        var pedidas = new PedirLineasDeFactura(De("AlbaranCompra"), De("PedidoCompra"))
        {
            ProveedorId = inicio.ProveedorId, Divisa = leida.Divisa,
            Conceptos = elegidos.Select(c => c.Concepto).OfType<ConceptoDeAcreedor>().Select(c => new ConceptoALiquidar(c.Origen, c.DocumentoId, c.Fecha, c.Concepto, c.Destino)).ToList(),
        };
        var preparadas = await _lineas.EjecutarAsync(empresaId, pedidas, ct).ConfigureAwait(false);
        if (preparadas.EsFallo)
        {
            avisos.Add(preparadas.Error.Mensaje);
            return null;
        }

        var documentos = elegidos.ConvertAll(c => c.Documento);
        var suyas = preparadas.Valor.Lineas;
        if (leida.Lineas.Count == 0 || leida.Base is not { } trae || CasacionDeRecibida.Coincide(suyas.Where(l => !l.Suplido).Sum(l => l.Importe), trae))
        {
            return new Casado(preparadas.Valor, documentos, []);
        }

        var (lineas, diferencias) = Ajustar(suyas, leida, articulos, inicio, catalogo, avisos);
        return new Casado(preparadas.Valor with { Lineas = lineas }, documentos, diferencias);

        List<Guid> De(string tipo) => elegidos.Where(c => c.Documento.Tipo == tipo).Select(c => c.Documento.Id).ToList();
    }

    /// <summary>Los que cita y, si no cita ninguno, los que suman su base.</summary>
    private static List<Candidato> Elegir(InicioFacturaCompra inicio, FacturaLeida leida, string? texto, List<string> avisos)
    {
        var albaranes = inicio.Albaranes.Select(a => new Candidato(new DocumentoCasadoDto("AlbaranCompra", a.Id, a.NumeroCompleto, a.Fecha, a.Referencia, a.Importe, false), a.Lineas.Select(l => l.Pedido).OfType<string>().Distinct().ToList())).ToList();
        var pedidos = inicio.Pedidos.Select(p => new Candidato(new DocumentoCasadoDto("PedidoCompra", p.Id, p.NumeroCompleto, p.Fecha, p.Referencia, p.Importe, false), [])).ToList();
        var declarados = leida.Pedidos.Concat(leida.Albaranes).Concat(leida.Lineas.SelectMany(l => new[] { l.Pedido, l.Albaran })).OfType<string>().Distinct().ToList();
        var dice = string.Join('\n', declarados.Concat(leida.Lineas.Select(l => l.Descripcion)).Append(texto));
        bool Cita(string? numero) => CasacionDeRecibida.Cita(dice, numero) || declarados.Exists(d => CasacionDeRecibida.EsElMismo(d, numero));
        bool Citado(DocumentoCasadoDto d) => Cita(d.NumeroCompleto) || Cita(d.Referencia);

        var citados = albaranes.Where(a => Citado(a.Documento)).ToList();
        if (citados.Count == 0)
        {
            // Cita el pedido: se factura lo que se ha recibido de él y, si no ha llegado nada, el pedido.
            citados = albaranes.Where(a => a.Pedidos.Count > 0 && a.Pedidos.All(Cita)).ToList();
            citados.AddRange(pedidos.Where(p => Citado(p.Documento) && !citados.Exists(a => a.Pedidos.Contains(p.Documento.NumeroCompleto))));
        }

        if (citados.Count > 0)
        {
            return citados.ConvertAll(c => c with { Documento = c.Documento with { Citado = true } });
        }

        if (leida.Base is not { } trae || trae <= 0m)
        {
            return [];
        }

        var deMoneda = inicio.Albaranes.Concat(inicio.Pedidos).Where(d => d.Divisa == leida.Divisa).Select(d => d.Id).ToHashSet();
        var conceptos = DivisasConocidas.EsEuro(leida.Divisa)
            ? inicio.Conceptos.Select(c => new Candidato(new DocumentoCasadoDto("Concepto", c.DocumentoId, c.Documento, c.Fecha, c.Concepto, c.Pendiente, false), [], c)).ToList() : [];
        foreach (var grupo in new[] { albaranes.Where(a => deMoneda.Contains(a.Documento.Id)).ToList(), conceptos, pedidos.Where(p => deMoneda.Contains(p.Documento.Id)).ToList() })
        {
            var suman = CasacionDeRecibida.QueSuman(grupo, c => c.Documento.Importe, trae, out var varias);
            if (varias)
            {
                avisos.Add("El importe de la factura coincide con el de varios documentos pendientes: selecciona los que factura.");
                return [];
            }

            if (suman.Count > 0)
            {
                return [.. suman];
            }
        }

        return [];
    }

    /// <summary>
    /// Las líneas de los documentos con las cantidades y los precios que factura el proveedor. Una línea de la factura puede reunir varias del mismo artículo. Lo que no factura se queda pendiente, y lo que
    /// añade va aparte.
    /// </summary>
    private static (IReadOnlyList<LineaParaFacturaDto> Lineas, IReadOnlyList<DiferenciaRecibidaDto> Diferencias) Ajustar(IReadOnlyList<LineaParaFacturaDto> suyas, FacturaLeida leida, IReadOnlyList<ProductoDto?> articulos,
        InicioFacturaCompra inicio, CatalogoIva catalogo, List<string> avisos)
    {
        var porCasar = leida.Lineas.Select((l, i) => (Linea: l, Articulo: articulos[i])).ToList();
        var puestas = suyas.Select(_ => new List<LineaParaFacturaDto>()).ToList();
        var distintas = new DiferenciaRecibidaDto?[suyas.Count];
        var sinFacturar = new List<int>();
        foreach (var grupo in suyas.Select((l, i) => (Linea: l, Indice: i)).GroupBy(x => x.Linea.ProductoId?.ToString() ?? Escrita(x.Linea.Descripcion)))
        {
            var quedan = grupo.ToList();
            var dichas = porCasar.FindAll(x => x.Linea.Cantidad >= 0m && quedan.Exists(q => EsDe(x.Articulo, x.Linea, q.Linea)));
            foreach (var dicha in dichas.ToList())
            {
                // Lo que coincide se factura como está; con otra unidad solo se puede comparar el importe.
                var j = quedan.FindIndex(q => CasacionDeRecibida.Coincide(dicha.Linea.Importe, q.Linea.Importe) || dicha.Linea.Cantidad == 0m
                    || (dicha.Linea.Unidad is not null && q.Linea.Unidad is not null && UnidadMedida.Clave(dicha.Linea.Unidad) != UnidadMedida.Clave(q.Linea.Unidad)));
                if (j >= 0)
                {
                    puestas[quedan[j].Indice].Add(quedan[j].Linea);
                    quedan.RemoveAt(j);
                    dichas.Remove(dicha);
                    porCasar.Remove(dicha);
                }
            }

            foreach (var dicha in dichas.Where(_ => quedan.Count > 0).ToList())
            {
                porCasar.Remove(dicha);
                Repartir(dicha.Linea, quedan);
            }

            sinFacturar.AddRange(quedan.Select(q => q.Indice));
        }

        // Con todo lo que trae la factura identificado, lo que falta es que no se factura.
        var completa = porCasar.TrueForAll(x => x.Articulo is not null);
        foreach (var i in sinFacturar)
        {
            var l = suyas[i];
            if (completa && l.ProductoId is not null && l.ConceptoId is null)
            {
                distintas[i] = new DiferenciaRecibidaDto(l.Descripcion, l.Documento, l.Unidad, l.Cantidad, 0m, l.PrecioUnitario, 0m);
            }
            else
            {
                puestas[i].Add(l);
            }
        }

        var diferencias = distintas.OfType<DiferenciaRecibidaDto>().ToList();
        if (diferencias.Count > 0)
        {
            avisos.Add(diferencias.Count == 1 ? "Una línea no se factura como se recibió." : $"{diferencias.Count} líneas no se facturan como se recibieron.");
        }

        return ([.. puestas.SelectMany(p => p), .. porCasar.Select(x => Suelta(x.Linea, x.Articulo, inicio, catalogo))], diferencias);

        void Repartir(LineaLeida dice, List<(LineaParaFacturaDto Linea, int Indice)> quedan)
        {
            var (neto, falta) = (dice.Importe / dice.Cantidad, dice.Cantidad);
            while (falta > 0m && quedan.Count > 0)
            {
                var j = Math.Max(0, quedan.FindIndex(q => q.Linea.Cantidad == falta));
                var (l, indice) = quedan[j];
                quedan.RemoveAt(j);
                var cantidad = Math.Min(falta, l.Cantidad);
                falta -= cantidad;
                // Lo que factura de más no es de ningún albarán: quien la registra decide si lo admite.
                var demas = quedan.Count == 0 ? falta : 0m;
                var acordado = l.PrecioUnitario * (1m - (l.Descuento / 100m)) * (1m - (l.Descuento2 / 100m));
                if (cantidad + demas != l.Cantidad || !CasacionDeRecibida.Coincide(cantidad * neto, l.Importe))
                {
                    distintas[indice] = new DiferenciaRecibidaDto(l.Descripcion, l.Documento, l.Unidad, l.Cantidad, cantidad + demas, Redondeo.PrecioLinea(acordado), dice.Descuento == 0m && CasacionDeRecibida.Coincide(dice.Precio * dice.Cantidad, dice.Importe) ? dice.Precio : Redondeo.PrecioLinea(neto));
                }

                puestas[indice].Add(l with
                {
                    Cantidad = cantidad, PrecioUnitario = dice.Precio, Descuento = dice.Descuento, Descuento2 = 0m, Importe = cantidad == dice.Cantidad ? dice.Importe : Redondeo.Dos(cantidad * neto),
                    CodigoIva = CodigoDe(dice.Porcentaje, null, inicio, catalogo) ?? l.CodigoIva,
                });
                if (demas > 0m)
                {
                    puestas[indice].Add(Suelta(dice with { Cantidad = demas, Importe = Redondeo.Dos(demas * neto) }, null, inicio, catalogo) with { ProductoId = l.ProductoId, Unidad = l.Unidad });
                }
            }
        }

        static bool EsDe(ProductoDto? articulo, LineaLeida dice, LineaParaFacturaDto l) =>
            articulo is not null && l.ProductoId is { } p ? articulo.Id == p : Escrita(dice.Descripcion).Equals(Escrita(l.Descripcion), StringComparison.OrdinalIgnoreCase);

        static string Escrita(string texto) => TextoPlano.SinAcentos(texto).Trim();
    }

    // ------------------------------------------------------------------------ Lo que dice el documento

    private static List<LineaParaFacturaDto> DelDocumento(FacturaLeida leida, IReadOnlyList<ProductoDto?> articulos, InicioFacturaCompra? inicio, CatalogoIva catalogo, List<string> avisos)
    {
        foreach (var sin in leida.Impuestos.Where(i => i.Porcentaje > 0m && catalogo.PorPorcentaje(i.Porcentaje) is null).Select(i => i.Porcentaje).Distinct())
        {
            avisos.Add($"La empresa no tiene ningún tipo de IVA del {Redondeo.FormatearCompacto(sin)} %.");
        }

        if (leida.Lineas.Count > 0)
        {
            return leida.Lineas.Select((l, i) => Suelta(l, articulos[i], inicio, catalogo, leida.Impuestos.FirstOrDefault(x => x.Porcentaje == l.Porcentaje)?.Exencion)).ToList();
        }

        var concepto = leida.Numero is null ? "Factura" : $"Factura {leida.Numero}";
        if (leida.Impuestos.Count > 0)
        {
            return leida.Impuestos.Select(i => new LineaParaFacturaDto(null, leida.Impuestos.Count == 1 ? concepto : $"{concepto} · {Redondeo.FormatearCompacto(i.Porcentaje)} %", null, i.Base < 0m ? -1m : 1m, null, Math.Abs(i.Base), 0m, 0m,
                i.Base, CodigoDe(i.Porcentaje, i.Exencion, inicio, catalogo), null, string.Empty)).ToList();
        }

        return leida.Base is { } b && b != 0m ? [new LineaParaFacturaDto(null, concepto, null, b < 0m ? -1m : 1m, null, Math.Abs(b), 0m, 0m, b, null, null, string.Empty)] : [];
    }

    private static LineaParaFacturaDto Suelta(LineaLeida l, ProductoDto? articulo, InicioFacturaCompra? inicio, CatalogoIva catalogo, string? exencion = null)
    {
        var unidad = articulo is null ? l.Unidad : ArticulosDeRecibida.UnidadDe(articulo, l.Unidad);
        return new LineaParaFacturaDto(articulo?.Id, articulo?.Nombre ?? l.Descripcion, l.Referencia, l.Cantidad, unidad, l.Precio, l.Descuento, 0m, l.Importe, l.Suplido ? null : CodigoDe(l.Porcentaje, exencion, inicio, catalogo), null, string.Empty)
        {
            Suplido = l.Suplido,
        };
    }

    /// <summary>El tipo de IVA de la empresa con ese porcentaje. Null = el que diga el proveedor o el artículo.</summary>
    private static string? CodigoDe(decimal? porcentaje, string? exencion, InicioFacturaCompra? inicio, CatalogoIva catalogo) => porcentaje switch
    {
        null => null,
        > 0m => catalogo.PorPorcentaje(porcentaje.Value),
        _ when inicio?.CodigoIva is not null => null,
        _ when exencion is not null && EsInversion(exencion) => catalogo.Activos.Where(t => t.Clase == ClaseIva.InversionSujetoPasivo).Select(t => t.Codigo).FirstOrDefault(),
        _ => catalogo.PorPorcentaje(0m),
    };

    private static bool EsInversion(string exencion)
    {
        var texto = TextoPlano.SinAcentos(exencion);
        return texto.Contains("inversion del sujeto pasivo", StringComparison.OrdinalIgnoreCase) || texto.Contains("reverse charge", StringComparison.OrdinalIgnoreCase) || texto.Contains("VATEX-EU-AE", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Las cuotas que trae escritas, si no son las que salen de su base.</summary>
    private static List<CuotaIndicada> Cuotas(FacturaLeida leida, IReadOnlyList<LineaParaFacturaDto> lineas, CatalogoIva catalogo)
    {
        var cuotas = new List<CuotaIndicada>();
        var conCuota = leida.Impuestos.Where(i => i.Porcentaje > 0m).ToList();
        foreach (var i in conCuota)
        {
            var codigo = catalogo.PorPorcentaje(i.Porcentaje);
            var suman = lineas.Where(l => !l.Suplido && (l.CodigoIva is null ? conCuota.Count == 1 && leida.Impuestos.Count == 1 : l.CodigoIva == codigo)).Sum(l => l.Importe);
            var diferencia = Math.Abs(i.Cuota - Redondeo.Dos(i.Base * i.Porcentaje / 100m));
            if (codigo is not null && diferencia is > 0m and <= ImportesGasto.MaximoAjuste && Math.Abs(suman - i.Base) <= 0.01m)
            {
                cuotas.Add(new CuotaIndicada(codigo, i.Cuota, i.Recargo == 0m ? null : i.Recargo));
            }
        }

        return cuotas;
    }

    private static IReadOnlyList<VencimientoLeido>? Vencimientos(FacturaLeida leida) =>
        leida.Vencimientos.Count > 0 && leida.Total is > 0m and var total && leida.Vencimientos.Sum(v => v.Importe) == total && leida.Vencimientos.All(v => leida.Fecha is null || v.Fecha >= leida.Fecha) ? leida.Vencimientos : null;

    /// <summary>La ficha de quien la expide, para darlo de alta.</summary>
    private static ProveedorLeidoDto Alta(FacturaLeida leida)
    {
        var nif = Nif.Compactar(leida.Nif);
        var pais = PaisesUe.Iso(leida.Domicilio?.Pais is { Length: 2 } suyo ? suyo : nif.Length > 2 && PaisesUe.Contiene(nif[..2]) && char.IsAsciiLetter(nif[1]) ? nif[..2] : "ES");
        var deFuera = PaisesUe.NifIvaDeOtroEstado(nif, pais);
        var suNif = deFuera is null && nif.Length == 11 && nif.StartsWith("ES", StringComparison.Ordinal) ? nif[2..] : nif;
        var regimen = deFuera is not null ? RegimenIvaProveedor.Intracomunitario : PaisesUe.FueraDelTerritorioIva(pais, leida.Domicilio?.CodigoPostal) ? RegimenIvaProveedor.Importacion : RegimenIvaProveedor.General;
        var d = leida.Domicilio;
        return new ProveedorLeidoDto(leida.Nombre ?? string.Empty, deFuera is null && suNif.Length > 0 ? suNif : null, deFuera, d?.Calle, d?.CodigoPostal, d?.Poblacion, d?.Provincia ?? (pais == "ES" && d?.CodigoPostal is { } cp ? CodigosPostales.ProvinciaDe(cp) : null), pais, CorreoElectronico.EsValido(d?.Correo) ? d!.Correo : null, d?.Telefono,
            DivisasConocidas.EsEuro(leida.Divisa) ? null : leida.Divisa, regimen.ToString(), CuentaIban.Normalizar(leida.Iban ?? leida.Vencimientos.Select(v => v.Iban).FirstOrDefault(i => i is not null)) is { } iban && CuentaIban.EsValido(iban) ? iban : null);
    }

    private static Resultado<PropuestaRecibidaDto> Fallo(Error error) => Resultado.Fallo<PropuestaRecibidaDto>(error);
}

/// <summary>Reconoce los artículos de las líneas de una factura electrónica: por el código que les da la empresa, por el del proveedor o por su código de barras.</summary>
public sealed class ArticulosDeRecibida
{
    private readonly IConsultaProductos _productos;
    private readonly IRepositorioProveedoresArticulo _condiciones;

    public ArticulosDeRecibida(IConsultaProductos productos, IRepositorioProveedoresArticulo condiciones) => (_productos, _condiciones) = (productos, condiciones);

    /// <returns>El de cada línea, por orden. Null si no se reconoce.</returns>
    public async Task<IReadOnlyList<ProductoDto?>> DeAsync(Guid? proveedorId, IReadOnlyList<LineaLeida> lineas, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(lineas);
        if (lineas.Count == 0)
        {
            return [];
        }

        // Dos artículos con la misma referencia del proveedor no se distinguen: no se propone ninguno.
        var suyas = proveedorId is { } p && lineas.Any(l => l.Referencia is not null)
            ? (await _condiciones.ListarAsync(p, ct).ConfigureAwait(false)).Where(c => c.Referencia is not null).GroupBy(c => c.Referencia!.Trim(), StringComparer.OrdinalIgnoreCase)
                .Where(g => g.Select(c => c.ProductoId).Distinct().Count() == 1).ToDictionary(g => g.Key, g => g.First().ProductoId, StringComparer.OrdinalIgnoreCase)
            : [];
        var (vistos, articulos) = (new Dictionary<(string?, string?, string?), ProductoDto?>(), new List<ProductoDto?>());
        foreach (var l in lineas)
        {
            var clave = (l.ReferenciaPropia, l.Referencia, l.CodigoBarras);
            if (!vistos.TryGetValue(clave, out var articulo))
            {
                articulo = l.ReferenciaPropia is { } propia ? await _productos.PorReferenciaAsync(propia.Trim(), ct).ConfigureAwait(false) : null;
                articulo ??= l.Referencia is { } referencia && suyas.TryGetValue(referencia.Trim(), out var id) ? await _productos.ObtenerAsync(id, ct).ConfigureAwait(false) : null;
                articulo ??= l.CodigoBarras is { } barras ? await _productos.PorCodigoBarrasAsync(CodigosBarras.Claves(barras), ct).ConfigureAwait(false) : null;
                vistos[clave] = articulo = articulo is { Activo: true } ? articulo : null;
            }

            articulos.Add(articulo);
        }

        return articulos;
    }

    /// <summary>La unidad de la línea, si el artículo se maneja en ella. Null = la suya.</summary>
    internal static string? UnidadDe(ProductoDto articulo, string? escrita)
    {
        if (string.IsNullOrWhiteSpace(escrita))
        {
            return null;
        }

        var clave = UnidadMedida.Clave(escrita);
        return UnidadMedida.Clave(articulo.Unidad) == clave ? articulo.Unidad : articulo.Unidades?.FirstOrDefault(u => UnidadMedida.Clave(u.Unidad) == clave)?.Unidad;
    }
}
