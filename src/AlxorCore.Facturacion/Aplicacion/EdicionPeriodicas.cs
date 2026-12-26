using AlxorCore.Catalogo.Aplicacion;
using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Terceros.Aplicacion;
using AlxorCore.Terceros.Dominio;

namespace AlxorCore.Facturacion.Aplicacion;

/// <summary>Con qué se empieza una factura periódica de un cliente, y lo que llevará cada una en lo que no se diga.</summary>
/// <param name="Usuarios">Quiénes la pueden llevar.</param>
public sealed record ParaPeriodicaDto(PropuestaCabecera Propuesta, Guid? ActividadNegocioId, decimal PorcentajeIrpf, decimal DescuentoProntoPago, bool RecargoEquivalencia, string? Idioma, IReadOnlyList<Autor> Usuarios);

/// <summary>Una de las facturas que saldrían de una periódica.</summary>
/// <param name="Importe">Lo que suman sus líneas, sin impuestos ni cargos, en su moneda.</param>
/// <param name="CambianPrecios">Es la primera con los precios revisados.</param>
public sealed record CuotaPrevista(int Numero, DateOnly Fecha, DateOnly? Desde, DateOnly? Hasta, decimal Importe, bool CambianPrecios);

/// <summary>Cómo saldría la próxima factura de una periódica, y cuándo tocan las siguientes.</summary>
/// <param name="Factura">Null si ya no toca ninguna.</param>
/// <param name="Textos">El de cada línea, con el periodo ya puesto.</param>
/// <param name="Atrasadas">Las que ya habrían tocado antes de esa: quedarían sin facturar.</param>
public sealed record PeriodicaPrevista(FacturaNuevaPrevista? Factura, CuotaPeriodica? Cuota, IReadOnlyList<string> Textos, string? Referencia, string? Observaciones, IReadOnlyList<CuotaPrevista> Calendario, int Atrasadas);

/// <summary>Da de alta y cambia facturas periódicas, y calcula lo que saldría de ellas.</summary>
public sealed class EdicionPeriodicas
{
    /// <summary>Las facturas que se enseñan del calendario.</summary>
    private const int EnElCalendario = 12;

    private readonly IConsultaClientes _clientes;
    private readonly IConsultaProductos _productos;
    private readonly IRepositorioFacturasRecurrentes _repositorio;
    private readonly IUnidadDeTrabajoFacturacion _unidad;
    private readonly LineasDeVenta _lineasDeVenta;
    private readonly MonedasDeVenta _monedas;
    private readonly CabecerasDeVenta _cabeceras;
    private readonly ImputacionCentros _centros;
    private readonly IConsultaAlmacenes _almacenes;
    private readonly ControlBloqueosTercero _bloqueos;
    private readonly IUsuariosDeEmpresa _usuarios;
    private readonly CalculoPeriodicas _calculo;
    private readonly IAvisosPeticion _avisos;
    private readonly IReloj _reloj;
    private readonly DetallesDeCargos _detalles;
    private readonly CargosDeVenta _cargos;

    public EdicionPeriodicas(IConsultaClientes clientes, IConsultaProductos productos, IRepositorioFacturasRecurrentes repositorio, IUnidadDeTrabajoFacturacion unidad, LineasDeVenta lineasDeVenta,
        MonedasDeVenta monedas, CabecerasDeVenta cabeceras, ImputacionCentros centros, IConsultaAlmacenes almacenes, ControlBloqueosTercero bloqueos, IUsuariosDeEmpresa usuarios, CalculoPeriodicas calculo,
        IAvisosPeticion avisos, IReloj reloj, DetallesDeCargos detalles, CargosDeVenta cargos)
    {
        _cargos = cargos;
        _detalles = detalles;
        _clientes = clientes;
        _productos = productos;
        _repositorio = repositorio;
        _unidad = unidad;
        _lineasDeVenta = lineasDeVenta;
        _monedas = monedas;
        _cabeceras = cabeceras;
        _centros = centros;
        _almacenes = almacenes;
        _bloqueos = bloqueos;
        _usuarios = usuarios;
        _calculo = calculo;
        _avisos = avisos;
        _reloj = reloj;
    }

    /// <summary>Lo habitual en un cliente.</summary>
    public async Task<Resultado<ParaPeriodicaDto>> EmpezarAsync(Guid empresaId, Guid clienteId, CancellationToken ct = default) =>
        await _clientes.ObtenerAsync(clienteId, ct).ConfigureAwait(false) is not { } cliente ? Resultado.Fallo<ParaPeriodicaDto>(NoExisteElCliente())
        : Resultado.Ok(new ParaPeriodicaDto(await _cabeceras.DelClienteAsync(empresaId, cliente, ct).ConfigureAwait(false), cliente.ActividadNegocioId, cliente.PorcentajeIrpfDefecto,
            cliente.DescuentoProntoPago, cliente.RecargoEquivalencia, cliente.Idioma, await _usuarios.ActivosAsync(empresaId, ct).ConfigureAwait(false)));

    public async Task<Resultado<FacturaRecurrenteDto>> CrearAsync(Guid empresaId, DatosFacturaRecurrente datos, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(datos);
        var nueva = await NuevaAsync(empresaId, datos, ct).ConfigureAwait(false);
        if (nueva.EsFallo)
        {
            return No(nueva.Error);
        }

        // Si la primera no se podría emitir tal como está, se dice ahora y no el día que toque.
        var (r, cliente) = nueva.Valor;
        if (await _calculo.PonerImportesAsync(r, cliente, ct).ConfigureAwait(false) is { } noSale)
        {
            return No(noSale);
        }

        _repositorio.Agregar(r);
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(FacturaRecurrenteDto.Desde(r, _reloj.Hoy, cliente.Nombre));
    }

    public async Task<Resultado<FacturaRecurrenteDto>> ModificarAsync(Guid empresaId, Guid id, DatosFacturaRecurrente datos, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(datos);

        // Que no se esté emitiendo a la vez.
        await _unidad.BloquearAsync(Turnos.De(GestionPeriodicas.Turno, id), ct).ConfigureAwait(false);
        if (await _repositorio.ObtenerPorIdAsync(id, ct).ConfigureAwait(false) is not { } r)
        {
            return No(GestionPeriodicas.NoExiste());
        }

        var cambiada = await CambiarAsync(empresaId, r, datos, ct).ConfigureAwait(false);
        if (cambiada.EsFallo)
        {
            return No(cambiada.Error);
        }

        // Si hoy no se podría emitir (el cliente está bloqueado…) los cambios se guardan igual: para eso puede ser el cambio.
        var cliente = cambiada.Valor;
        if (r.Estado == EstadoPeriodica.Activa && await _calculo.PonerImportesAsync(r, cliente, ct).ConfigureAwait(false) is { } noSale)
        {
            _avisos.Avisar($"Con estos datos no se puede emitir: {noSale.Mensaje}");
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(FacturaRecurrenteDto.Desde(r, _reloj.Hoy, cliente.Nombre));
    }

    /// <summary>Cómo saldría la próxima y cuándo tocan las demás. No guarda nada.</summary>
    /// <param name="id">La que se está cambiando. Null si es nueva.</param>
    public async Task<Resultado<PeriodicaPrevista>> PreverAsync(Guid empresaId, Guid? id, DatosFacturaRecurrente datos, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(datos);
        FacturaRecurrente? r;
        ClienteDto cliente;
        if (id is { } suya)
        {
            if ((r = await _repositorio.ObtenerPorIdAsync(suya, ct).ConfigureAwait(false)) is null)
            {
                return Resultado.Fallo<PeriodicaPrevista>(GestionPeriodicas.NoExiste());
            }

            var cambiada = await CambiarAsync(empresaId, r, datos, ct).ConfigureAwait(false);
            if (cambiada.EsFallo)
            {
                return Resultado.Fallo<PeriodicaPrevista>(cambiada.Error);
            }

            cliente = cambiada.Valor;
        }
        else
        {
            var nueva = await NuevaAsync(empresaId, datos, ct).ConfigureAwait(false);
            if (nueva.EsFallo)
            {
                return Resultado.Fallo<PeriodicaPrevista>(nueva.Error);
            }

            (r, cliente) = nueva.Valor;
        }

        var cuota = r.LaQueToca(_reloj.Hoy) ?? (r.Siguientes(1) is [var primera] ? primera : null);
        if (cuota is null)
        {
            return Resultado.Ok(new PeriodicaPrevista(null, null, [], null, null, [], 0));
        }

        var factura = await _calculo.PreverAsync(r, cuota, cliente, ct).ConfigureAwait(false);
        var dichos = _avisos.Recoger();
        if (factura.EsFallo)
        {
            return Resultado.Fallo<PeriodicaPrevista>(factura.Error);
        }

        var atrasadas = r.Siguientes(int.MaxValue, cuota.Fecha.AddDays(-1)).Count;
        var calendario = new List<CuotaPrevista>();
        var revision = r.Revision == RevisionPrecios.Porcentaje ? r.ProximaRevision : null;
        foreach (var c in r.Siguientes(atrasadas + EnElCalendario).Skip(atrasadas))
        {
            var cambian = revision is { } dia && c.Fecha >= dia;
            calendario.Add(new CuotaPrevista(c.Numero, c.Fecha, c.Desde, c.Hasta, Redondeo.Dos(r.LineasPara(c, null).Sum(l => Redondeo.Dos(l.Cantidad * l.PrecioUnitario * (1m - (l.PorcentajeDescuento / 100m))))), cambian));
            while (revision is { } pasada && c.Fecha >= pasada)
            {
                revision = pasada.AddYears(1);
            }
        }

        return Resultado.Ok(new PeriodicaPrevista(factura.Valor with { Avisos = [.. factura.Valor.Avisos, .. dichos] }, cuota, r.LineasPara(cuota, cliente.Idioma).Select(l => l.Descripcion).ToList(),
            r.ReferenciaPara(cuota, cliente.Idioma), r.ObservacionesPara(cuota, cliente.Idioma) ?? cliente.ObservacionesDocumentos, calendario, atrasadas));
    }

    private async Task<Resultado<(FacturaRecurrente Periodica, ClienteDto Cliente)>> NuevaAsync(Guid empresaId, DatosFacturaRecurrente datos, CancellationToken ct)
    {
        var suyo = await ClienteAsync(datos.ClienteId, ct).ConfigureAwait(false);
        if (suyo.EsFallo)
        {
            return Resultado.Fallo<(FacturaRecurrente, ClienteDto)>(suyo.Error);
        }

        var cliente = suyo.Valor;
        var quien = await _usuarios.ActualAsync(ct).ConfigureAwait(false);
        var preparados = await PrepararAsync(empresaId, cliente, datos, null, quien, ct).ConfigureAwait(false);
        if (preparados.EsFallo)
        {
            return Resultado.Fallo<(FacturaRecurrente, ClienteDto)>(preparados.Error);
        }

        var creada = FacturaRecurrente.Crear(empresaId, cliente.Id, preparados.Valor, quien, _reloj);
        return creada.EsFallo ? Resultado.Fallo<(FacturaRecurrente, ClienteDto)>(creada.Error) : Resultado.Ok((creada.Valor, cliente));
    }

    private async Task<Resultado<ClienteDto>> CambiarAsync(Guid empresaId, FacturaRecurrente r, DatosFacturaRecurrente datos, CancellationToken ct)
    {
        ClienteDto? cliente;
        if (datos.ClienteId == Guid.Empty || datos.ClienteId == r.ClienteId)
        {
            cliente = await _clientes.ObtenerAsync(r.ClienteId, ct).ConfigureAwait(false);
            if (cliente is null)
            {
                return Resultado.Fallo<ClienteDto>(NoExisteElCliente());
            }
        }
        else
        {
            var otro = await ClienteAsync(datos.ClienteId, ct).ConfigureAwait(false);
            if (otro.EsFallo)
            {
                return otro;
            }

            cliente = otro.Valor;
            if (r.CambiarCliente(cliente.Id) is { EsFallo: true } no)
            {
                return Resultado.Fallo<ClienteDto>(no.Error);
            }
        }

        var quien = await _usuarios.ActualAsync(ct).ConfigureAwait(false);
        var preparados = await PrepararAsync(empresaId, cliente, datos, r, quien, ct).ConfigureAwait(false);
        if (preparados.EsFallo)
        {
            return Resultado.Fallo<ClienteDto>(preparados.Error);
        }

        var hecho = r.Actualizar(preparados.Valor, quien, _reloj.AhoraUtc);
        return hecho.EsFallo ? Resultado.Fallo<ClienteDto>(hecho.Error) : Resultado.Ok(cliente);
    }

    /// <summary>Un cliente al que se le pueda empezar a facturar.</summary>
    private async Task<Resultado<ClienteDto>> ClienteAsync(Guid clienteId, CancellationToken ct)
    {
        if (await _clientes.ObtenerAsync(clienteId, ct).ConfigureAwait(false) is not { } cliente)
        {
            return Resultado.Fallo<ClienteDto>(NoExisteElCliente());
        }

        if (!cliente.Activo)
        {
            return Resultado.Fallo<ClienteDto>(TerceroDeBaja.Cliente(cliente.Nombre));
        }

        if (cliente.EsPotencial)
        {
            return Resultado.Fallo<ClienteDto>(CondicionesVentaCliente.ErrorPotencial(cliente));
        }

        // Una periódica es una serie de facturas: no se programa a un cliente bloqueado para facturarle.
        return await _bloqueos.ClienteAsync(cliente, ProcesoBloqueado.FacturasVenta, null, ct).ConfigureAwait(false) is { } bloqueo ? Resultado.Fallo<ClienteDto>(bloqueo) : Resultado.Ok(cliente);
    }

    /// <param name="actual">La que se cambia: lo que ya llevaba se respeta aunque ahora esté de baja. Null si es nueva.</param>
    private async Task<Resultado<DatosPeriodica>> PrepararAsync(Guid empresaId, ClienteDto cliente, DatosFacturaRecurrente datos, FacturaRecurrente? actual, Autor quien, CancellationToken ct)
    {
        var (hoy, pedidas) = (_reloj.Hoy, datos.Lineas ?? []);
        if (pedidas.Count == 0)
        {
            return Resultado.Fallo<DatosPeriodica>(Error.Validacion("recurrente.sin_lineas", "La factura periódica debe tener al menos una línea."));
        }

        if (pedidas.Any(l => l.SegunTarifa && l.ProductoId is null))
        {
            return Resultado.Fallo<DatosPeriodica>(Error.Validacion("recurrente.tarifa_sin_articulo", "Solo una línea con artículo puede ir según tarifa: las demás necesitan su precio."));
        }

        // Los que ya tenía se quedan aunque se hayan dado de baja: al emitir se dirá.
        var suyos = (actual?.Lineas ?? []).Select(l => l.ProductoId).ToHashSet();
        if (await ArticuloEnDocumento.ComprobarVentaAsync(_productos, pedidas.Select(l => l.ProductoId).Where(p => !suyos.Contains(p)), ct).ConfigureAwait(false) is { } articulo)
        {
            return Resultado.Fallo<DatosPeriodica>(articulo);
        }

        // Los precios son los del día de la primera factura, en la moneda de la periódica.
        var fecha = datos.PrimeraEmision > hoy ? datos.PrimeraEmision : hoy;
        var divisa = datos.Divisa ?? actual?.Divisa;
        var acordado = actual is not null && DivisasConocidas.EsLaMisma(actual.Divisa, divisa) ? actual.CambioAcordado : null;
        var enQue = await _monedas.ResolverAsync(DocumentoConCabecera.Periodica, empresaId, new MonedaPedida(divisa, datos.Cambio ?? acordado ?? 0m), cliente, fecha, null, [], ct).ConfigureAwait(false);
        if (enQue.EsFallo)
        {
            return Resultado.Fallo<DatosPeriodica>(enQue.Error);
        }

        var moneda = enQue.Valor;
        var acordados = actual is not null && DivisasConocidas.EsLaMisma(actual.Divisa, moneda.Divisa)
            ? actual.Lineas.Where(l => l.ProductoId is not null).Select(l => new PrecioAcordado(l.ProductoId!.Value, l.PrecioUnitario, l.PorcentajeDescuento)).ToList() : null;

        // La que va según tarifa guarda el precio de ese día para verlo; el bueno se pone al emitir cada factura.
        var lineas = await _lineasDeVenta.ResolverAsync(empresaId, pedidas.Select(l => new LineaComando(l.Cantidad, l.Descripcion, l.SegunTarifa ? null : l.PrecioUnitario, l.CodigoIva,
            l.SegunTarifa ? null : l.PorcentajeDescuento, l.ProductoId, Servicio: l.Servicio) { Id = Guid.NewGuid() }).ToList(), _lineasDeVenta.Venta(cliente.Id, fecha, aMano: true, moneda, acordados), ct: ct).ConfigureAwait(false);
        if (lineas.EsFallo)
        {
            return Resultado.Fallo<DatosPeriodica>(lineas.Error);
        }

        var cabecera = datos.Cabecera is { } escrita ? await CabeceraAsync(empresaId, escrita, actual?.Cabecera, ct).ConfigureAwait(false) : Resultado.Ok(actual?.Cabecera ?? new CabeceraPeriodica());
        if (cabecera.EsFallo)
        {
            return Resultado.Fallo<DatosPeriodica>(cabecera.Error);
        }

        var cargos = await CargosDeAsync(empresaId, cliente, datos, actual, lineas.Valor, moneda, ct).ConfigureAwait(false);
        if (cargos.EsFallo)
        {
            return Resultado.Fallo<DatosPeriodica>(cargos.Error);
        }

        var responsable = await ResponsableAsync(empresaId, datos.ResponsableId, actual, quien, ct).ConfigureAwait(false);
        if (responsable.EsFallo)
        {
            return Resultado.Fallo<DatosPeriodica>(responsable.Error);
        }

        return Resultado.Ok(new DatosPeriodica(datos.Nombre, datos.Periodicidad, datos.PrimeraEmision, lineas.Valor.Select((l, i) => new LineaPlantilla(l.Descripcion, l.Cantidad, l.PrecioUnitario, l.CodigoIva,
            l.PorcentajeIva, l.PorcentajeDescuento, l.ProductoId, pedidas[i].SegunTarifa, pedidas[i].Servicio) { Id = l.Id }).ToList())
        {
            FechaFin = datos.FechaFin,
            MaximoFacturas = datos.MaximoFacturas,
            DiaDelMes = datos.DiaDelMes,
            Periodo = datos.Periodo ?? actual?.Periodo ?? PeriodoFacturado.Ninguno,
            PorcentajeIrpf = datos.PorcentajeIrpf ?? actual?.PorcentajeIrpf ?? cliente.PorcentajeIrpfDefecto,
            Revision = datos.Revision ?? actual?.Revision ?? RevisionPrecios.Ninguna,
            RevisionPorcentaje = datos.Revision is null ? actual?.RevisionPorcentaje : datos.RevisionPorcentaje,
            ProximaRevision = datos.Revision is null ? actual?.ProximaRevision : datos.ProximaRevision,
            EmisionAutomatica = datos.EmisionAutomatica ?? actual?.EmisionAutomatica ?? true,
            EnviarPorCorreo = datos.EnviarPorCorreo ?? actual?.EnviarPorCorreo ?? false,
            Responsable = responsable.Valor,
            Cabecera = cabecera.Valor,
            Divisa = moneda.Divisa,
            CambioAcordado = moneda.Pactado ? moneda.PorEuro : null,
            Cargos = cargos.Valor,
        });
    }

    private async Task<Resultado<IReadOnlyList<DatosCargo>?>> CargosDeAsync(Guid empresaId, ClienteDto cliente, DatosFacturaRecurrente datos, FacturaRecurrente? actual, List<NuevaLinea> lineas, MonedaDocumento moneda, CancellationToken ct)
    {
        if (datos.CargosDeLaEmpresa || datos.Cargos is null)
        {
            return Resultado.Ok<IReadOnlyList<DatosCargo>?>(datos.CargosDeLaEmpresa || actual?.Cargos is null ? null
                : CargosDeVenta.EnLasNuevas(actual.Cargos, actual.Lineas.Select(l => (l.Id, l.ProductoId, l.Descripcion)), lineas.Select(l => (l.Id!.Value, l.ProductoId, l.Descripcion))));
        }

        var suyos = new List<DatosCargo>();
        var conSuIva = CargosDeVenta.ConSuIva(lineas);
        foreach (var cargo in datos.Cargos.Where(c => !c.DelArticulo))
        {
            var leido = cargo.Datos(conSuIva);
            if (leido.EsFallo)
            {
                return Resultado.Fallo<IReadOnlyList<DatosCargo>?>(leido.Error);
            }

            suyos.Add(leido.Valor);
        }

        var comprobados = await _detalles.ComprobarAsync(empresaId, suyos, ct: ct).ConfigureAwait(false);
        return comprobados.EsFallo ? Resultado.Fallo<IReadOnlyList<DatosCargo>?>(comprobados.Error)
            : Resultado.Ok<IReadOnlyList<DatosCargo>?>([.. comprobados.Valor, .. await _cargos.DelArticuloAsync(empresaId, cliente, datos.Cargos, conSuIva, moneda, ct).ConfigureAwait(false)]);
    }

    private async Task<Resultado<Autor?>> ResponsableAsync(Guid empresaId, Guid? pedido, FacturaRecurrente? actual, Autor quien, CancellationToken ct)
    {
        if (pedido is null)
        {
            return Resultado.Ok(actual is null ? quien.Id is null ? null : quien : actual.ResponsableId is { } tenia ? new Autor(tenia, actual.ResponsableNombre ?? string.Empty) : null);
        }

        if (pedido == Guid.Empty || pedido == actual?.ResponsableId)
        {
            return Resultado.Ok(pedido == Guid.Empty ? null : new Autor(pedido, actual!.ResponsableNombre ?? string.Empty));
        }

        return (await _usuarios.ActivosAsync(empresaId, ct).ConfigureAwait(false)).FirstOrDefault(u => u.Id == pedido) is { } suyo ? Resultado.Ok<Autor?>(suyo)
            : Resultado.Fallo<Autor?>(Error.Validacion("recurrente.responsable", "El responsable debe ser un usuario de la empresa."));
    }

    private async Task<Resultado<CabeceraPeriodica>> CabeceraAsync(Guid empresaId, CabeceraPeriodica pedida, CabeceraPeriodica? actual, CancellationToken ct)
    {
        var comercial = await _cabeceras.ComercialAsync(DocumentoConCabecera.Periodica, pedida.ComercialId, actual?.ComercialId, actual?.ComercialNombre, ct).ConfigureAwait(false);
        var transportista = await _cabeceras.TransportistaAsync(DocumentoConCabecera.Periodica, pedida.TransportistaId, actual?.TransportistaId, actual?.TransportistaNombre, ct).ConfigureAwait(false);
        var formaPago = await _cabeceras.FormaPagoAsync(pedida.FormaPagoId, actual?.FormaPagoId, actual?.FormaPagoNombre, ct).ConfigureAwait(false);
        if (comercial.EsFallo || transportista.EsFallo || formaPago.EsFallo)
        {
            return Resultado.Fallo<CabeceraPeriodica>(comercial.EsFallo ? comercial.Error : transportista.EsFallo ? transportista.Error : formaPago.Error);
        }

        if (await _centros.ComprobarAsync(empresaId, pedida.CentroCosteId, actual?.CentroCosteId, ct).ConfigureAwait(false) is { } centroNoValido)
        {
            return Resultado.Fallo<CabeceraPeriodica>(centroNoValido);
        }

        var almacen = pedida.AlmacenId is not { } elegido || elegido == Guid.Empty ? Resultado.Ok(string.Empty)
            : elegido == actual?.AlmacenId ? Resultado.Ok(actual.AlmacenNombre ?? string.Empty)
            : await _almacenes.ParaServirAsync(elegido, ct).ConfigureAwait(false);
        return almacen.EsFallo ? Resultado.Fallo<CabeceraPeriodica>(almacen.Error)
            : Resultado.Ok(pedida with
            {
                // Vacío es «ninguno», que no es lo mismo que «el del cliente».
                ComercialId = pedida.ComercialId == Guid.Empty ? Guid.Empty : comercial.Valor.Id,
                ComercialNombre = comercial.Valor.Nombre,
                TransportistaId = pedida.TransportistaId == Guid.Empty ? Guid.Empty : transportista.Valor.Id,
                TransportistaNombre = transportista.Valor.Nombre,
                FormaPagoId = formaPago.Valor.Id,
                FormaPagoNombre = formaPago.Valor.Nombre,
                AlmacenNombre = almacen.Valor,
            });
    }

    private static Error NoExisteElCliente() => Error.NoEncontrado("cliente.no_encontrado", "El cliente no existe.");

    private static Resultado<FacturaRecurrenteDto> No(Error error) => Resultado.Fallo<FacturaRecurrenteDto>(error);
}

/// <summary>La factura que sale de una periódica: lo que lleva y lo que suma.</summary>
public sealed class CalculoPeriodicas
{
    private readonly EmitirFactura _emitir;
    private readonly IReloj _reloj;

    public CalculoPeriodicas(EmitirFactura emitir, IReloj reloj)
    {
        _emitir = emitir;
        _reloj = reloj;
    }

    /// <summary>La factura que toca en una fecha.</summary>
    /// <param name="fecha">El día en que se emite.</param>
    /// <param name="idioma">El de la factura.</param>
    internal static EmitirFacturaComando Factura(FacturaRecurrente r, CuotaPeriodica cuota, DateOnly fecha, string? idioma)
    {
        var c = r.Cabecera;
        var suyas = r.LineasPara(cuota, idioma);
        var ids = suyas.ToDictionary(l => l.Id!.Value, _ => Guid.NewGuid());
        var lineas = suyas.Select(l => new LineaComando(l.Cantidad, l.Descripcion, l.SegunTarifa ? null : l.PrecioUnitario, l.CodigoIva, l.SegunTarifa ? null : l.PorcentajeDescuento, l.ProductoId, Servicio: l.Servicio)
        {
            Id = ids[l.Id!.Value],
        }).ToList();
        return new EmitirFacturaComando(r.ClienteId, lineas, FechaEmision: fecha, PorcentajeIrpf: r.PorcentajeIrpf, Serie: c.Serie, FormaPagoId: c.FormaPagoId, ActividadNegocioId: c.ActividadNegocioId,
            CentroCosteId: c.CentroCosteId, Cargos: r.Cargos?.Select(x => CargoComando.De(x.EnOtra(ids))).ToList(), Referencia: r.ReferenciaPara(cuota, idioma), Observaciones: r.ObservacionesPara(cuota, idioma),
            ComercialId: c.ComercialId, AlmacenId: c.AlmacenId, DireccionEnvio: c.DireccionEnvio, Incoterm: c.Incoterm, TransportistaId: c.TransportistaId, Portes: c.Portes,
            DescuentoProntoPago: c.DescuentoProntoPago, OmitirCargosDefecto: r.Cargos is not null)
        {
            NotasInternas = c.NotasInternas,
            Divisa = r.Divisa,
            Cambio = r.CambioAcordado,
            PeriodoDesde = cuota.Desde,
            PeriodoHasta = cuota.Hasta,
        };
    }

    internal Task<Resultado<FacturaNuevaPrevista>> PreverAsync(FacturaRecurrente r, CuotaPeriodica cuota, ClienteDto cliente, CancellationToken ct) =>
        _emitir.PreverNuevaAsync(r.EmpresaId, Factura(r, cuota, cuota.Fecha > _reloj.Hoy ? cuota.Fecha : _reloj.Hoy, cliente.Idioma), Guid.Empty, null, ct);

    /// <summary>Anota lo que suma la próxima factura con todo.</summary>
    /// <returns>Por qué no se podría emitir. Null si se podría.</returns>
    internal async Task<Error?> PonerImportesAsync(FacturaRecurrente r, ClienteDto cliente, CancellationToken ct)
    {
        if ((r.LaQueToca(_reloj.Hoy) ?? (r.Siguientes(1) is [var primera] ? primera : null)) is not { } cuota)
        {
            return null;
        }

        var prevista = await PreverAsync(r, cuota, cliente, ct).ConfigureAwait(false);
        r.PonerImportes(prevista.EsFallo ? null : new ImportesFactura(prevista.Valor.Base, prevista.Valor.Iva, prevista.Valor.Recargo, prevista.Valor.Retencion, prevista.Valor.Total)
        {
            Suplidos = prevista.Valor.Suplidos.Sum(s => s.Importe),
        });
        return prevista.EsFallo ? prevista.Error : null;
    }
}
