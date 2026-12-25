using System.Globalization;
using System.Text;
using AlxorCore.Documentos.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Terceros.Aplicacion;
using AlxorCore.Terceros.Dominio;

namespace AlxorCore.Informes.Aplicacion;

/// <summary>
/// Impresos y exportación del listado de terceros: el listado tabular (A4 apaisado, una cabecera por grupo con su
/// número de terceros), el detalle de datos (la ficha completa de cada tercero, seguidas o una por página) y el CSV.
/// </summary>
public static class ImpresoListadoTerceros
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    /// <summary>El listado como tabla imprimible.</summary>
    public static InformePdf Pdf(ListadoTercerosDto listado)
    {
        ArgumentNullException.ThrowIfNull(listado);
        var esClientes = listado.Clase == ClaseListadoTerceros.Clientes;
        var conComercial = esClientes && listado.Agrupacion != AgrupacionListadoTerceros.Comercial;
        var conZona = esClientes && listado.Agrupacion != AgrupacionListadoTerceros.Zona;
        var conTipo = listado.Agrupacion != AgrupacionListadoTerceros.Tipo;

        var columnas = new List<InformePdfColumna>
        {
            new("Código", false, 0.9f), new(Singular(listado.Clase, true), false, 2.4f), new("NIF", false, 1.3f), new("Domicilio", false, 2.4f),
            new("Teléfonos", false, 1.45f), new("Email", false, 3f), new("Contacto", false, 1.6f),
        };
        if (conComercial)
        {
            columnas.Add(new("Comercial", false, 1.4f));
        }

        if (conZona)
        {
            columnas.Add(new("Zona", false, 1.3f));
        }

        if (conTipo)
        {
            columnas.Add(new("Tipo", false, 1.5f));
        }

        columnas.Add(new("Situación", false, 1.05f));

        var filas = new List<IReadOnlyList<string>>();
        var estilos = new List<string>();
        var agrupado = listado.Agrupacion != AgrupacionListadoTerceros.Ninguna;
        foreach (var g in listado.Grupos)
        {
            if (agrupado)
            {
                filas.Add(Vacia(columnas.Count, $"{g.Nombre} · {Contar(g.Terceros.Count, listado.Clase)}"));
                estilos.Add(EstiloFilaInforme.Grupo);
            }

            foreach (var l in g.Terceros)
            {
                var fila = new List<string>
                {
                    l.Codigo ?? "", Lineas(l.Nombre, l.NombreComercial), l.Nif ?? "",
                    Lineas(l.Calle, Localidad(l)), Lineas(l.Telefono, l.Movil), l.Email ?? "", l.Contacto ?? "",
                };
                if (conComercial)
                {
                    fila.Add(l.Comercial ?? "");
                }

                if (conZona)
                {
                    fila.Add(l.Zona ?? "");
                }

                if (conTipo)
                {
                    fila.Add(TipoTexto(l) ?? "");
                }

                fila.Add(Situacion(l));
                filas.Add(fila);
                estilos.Add(string.Empty);
            }
        }

        var total = Vacia(columnas.Count, string.Empty);
        total[1] = $"Total · {Contar(listado.Resumen.Total, listado.Clase)}";
        return new InformePdf(listado.Titulo, Subtitulo(listado), columnas, filas, total, estilos);
    }

    /// <summary>
    /// El detalle de datos: una ficha por tercero con su identificación, contacto, condiciones comerciales y
    /// fiscales, banco, avisos (baja, potencial, bloqueos), personas de contacto, emails, direcciones y observaciones.
    /// </summary>
    public static LibroFichasPdf Detalle(ListadoTercerosDto listado, IReadOnlyList<DetalleTerceroDto> detalles, bool unaPorPagina = false)
    {
        ArgumentNullException.ThrowIfNull(listado);
        ArgumentNullException.ThrowIfNull(detalles);
        var titulo = $"Detalle de {ConsultarListadoTerceros.Plural(listado.Clase).ToLowerInvariant()}";
        return new LibroFichasPdf(titulo, Subtitulo(listado), detalles.Select(Ficha).ToList(), unaPorPagina,
            NombreArchivo(listado, "pdf", "detalle"), $"Ningún {Singular(listado.Clase, false)} cumple los filtros.");
    }

    /// <summary>La ficha de un tercero en el detalle de datos.</summary>
    public static FichaPdf Ficha(DetalleTerceroDto d)
    {
        ArgumentNullException.ThrowIfNull(d);
        var l = d.Linea;
        var datos = d.Cliente is { } c ? DatosCliente(d, c) : d.Proveedor is { } p ? DatosProveedor(d, p) : DatosComunes(d);

        var avisos = new List<FichaPdfAviso>();
        if (!l.Activo)
        {
            avisos.Add(new FichaPdfAviso(l.FechaBaja is { } baja ? $"Dado de baja el {Fecha(baja)}." : "Dado de baja."));
        }

        if (l.Potencial)
        {
            avisos.Add(new FichaPdfAviso("Cliente potencial, sin ventas.", TonoFichaPdf.Normal));
        }

        foreach (var b in d.Bloqueos)
        {
            var hasta = b.FechaFin is { } fin ? $" (hasta el {Fecha(fin)})" : string.Empty;
            var proceso = ProcesosBloqueo.Nombre(b.Proceso);
            avisos.Add(b.Nivel == NivelBloqueo.Bloqueo
                ? new FichaPdfAviso($"Bloqueado en {proceso}{hasta}: {b.Motivo}", TonoFichaPdf.Alerta)
                : new FichaPdfAviso($"Aviso en {proceso}{hasta}: {b.Motivo}"));
        }

        var contacto = d.Contacto;
        var secciones = new List<FichaPdfSeccion>
        {
            new("Personas de contacto",
                [new("Nombre", false, 1.6f), new("Cargo / departamento", false, 1.5f), new("Teléfono", false, 1f), new("Móvil", false, 1f), new("Email", false, 1.9f)],
                (contacto?.Contactos ?? []).Select(x => (IReadOnlyList<string>)
                [
                    x.Principal ? $"{x.Nombre} (principal)" : x.Nombre,
                    string.Join(" · ", new[] { x.Cargo, x.Departamento }.Where(v => !string.IsNullOrWhiteSpace(v))),
                    x.Telefono ?? "", x.Movil ?? "", x.Email ?? "",
                ]).ToList(),
                SinDatos: "Sin personas de contacto."),
            new("Emails",
                [new("Email", false, 2f), new("Uso", false, 1f), new("Descripción", false, 2f)],
                (contacto?.Emails ?? []).Select(e => (IReadOnlyList<string>)[e.Email, Mayuscula(UsosContacto.Nombre(e.Uso)), e.Descripcion ?? ""]).ToList(),
                SinDatos: "Sin emails registrados en el contacto."),
            new("Direcciones",
                [new("Uso", false, 0.9f), new("Nombre", false, 1.3f), new("Dirección", false, 2.6f), new("Contacto", false, 1.3f), new("Teléfono", false, 1f)],
                (contacto?.Direcciones ?? []).Select(x => (IReadOnlyList<string>)
                [
                    Mayuscula(UsosContacto.Nombre(x.Uso)) + (x.Predeterminada ? " (predet.)" : ""),
                    x.Nombre ?? "",
                    Lineas(ConsultarSituacionTerceros.Domicilio(x.Calle, x.CodigoPostal, x.Poblacion, x.Provincia, x.Pais),
                        x.ZonaRepartoId is { } z && d.Zonas.TryGetValue(z, out var zona) ? $"Ruta: {zona}" : null),
                    x.Contacto ?? "", x.Telefono ?? "",
                ]).ToList(),
                SinDatos: "Sin otras direcciones: se usa el domicilio de la ficha."),
        };

        var observaciones = new List<IReadOnlyList<string>>();
        var internas = d.Cliente?.Observaciones ?? d.Proveedor?.Observaciones;
        var enDocumentos = d.Cliente?.ObservacionesDocumentos ?? d.Proveedor?.ObservacionesDocumentos;
        if (!string.IsNullOrWhiteSpace(internas))
        {
            observaciones.Add(["Internas", internas.Trim()]);
        }

        if (!string.IsNullOrWhiteSpace(enDocumentos))
        {
            observaciones.Add(["En los documentos", enDocumentos.Trim()]);
        }

        if (observaciones.Count > 0)
        {
            secciones.Add(new FichaPdfSeccion("Observaciones", [new("Destino", false, 0.9f), new("Texto", false, 6f)], observaciones));
        }

        var titulo = string.IsNullOrWhiteSpace(l.Codigo) ? l.Nombre : $"{l.Codigo} · {l.Nombre}";
        return new FichaPdf(titulo, Rol(d), datos, [], secciones, avisos);
    }

    /// <summary>CSV para hoja de cálculo o para combinar correspondencia: separador «;», una fila por tercero.</summary>
    public static string Csv(ListadoTercerosDto listado)
    {
        ArgumentNullException.ThrowIfNull(listado);
        var esClientes = listado.Clase == ClaseListadoTerceros.Clientes;
        // En los acreedores, su clase; si van con los proveedores, además, quién es acreedor.
        var conTipoAcreedor = listado.Clase is ClaseListadoTerceros.Acreedores or ClaseListadoTerceros.ProveedoresYAcreedores;
        var conAcreedor = listado.Clase == ClaseListadoTerceros.ProveedoresYAcreedores;
        var cabecera = new List<string>
        {
            "Código", "Nombre", "Nombre comercial", "NIF", "Domicilio", "Código postal", "Población", "Provincia", "País",
            "Teléfono", "Móvil", "Email", "Web", "Contacto", "Tipo",
        };
        if (esClientes)
        {
            cabecera.AddRange(["Comercial", "Zona"]);
        }

        if (conAcreedor)
        {
            cabecera.Add("Acreedor");
        }

        if (conTipoAcreedor)
        {
            cabecera.Add("Tipo de acreedor");
        }

        cabecera.AddRange(["Forma de pago", "Situación", "Alta", "Baja", "Comunicaciones comerciales", "Fecha comunicaciones"]);
        if (listado.Agrupacion != AgrupacionListadoTerceros.Ninguna)
        {
            cabecera.Insert(0, "Grupo");
        }

        var sb = new StringBuilder().Append(string.Join(';', cabecera)).Append('\n');
        foreach (var g in listado.Grupos)
        {
            foreach (var l in g.Terceros)
            {
                var celdas = new List<string>
                {
                    l.Codigo ?? "", l.Nombre, l.NombreComercial ?? "", l.Nif ?? "", l.Calle ?? "", l.CodigoPostal ?? "", l.Poblacion ?? "",
                    l.Provincia ?? "", CuentaIban.NombrePais(string.IsNullOrWhiteSpace(l.Pais) ? "ES" : l.Pais.ToUpperInvariant()),
                    l.Telefono ?? "", l.Movil ?? "", l.Email ?? "", l.Web ?? "", l.Contacto ?? "", l.Tipo ?? "",
                };
                if (esClientes)
                {
                    celdas.AddRange([l.Comercial ?? "", l.Zona ?? ""]);
                }

                if (conAcreedor)
                {
                    celdas.Add(l.EsAcreedor ? "Sí" : "No");
                }

                if (conTipoAcreedor)
                {
                    celdas.Add(l.TipoAcreedor is { } t ? TiposAcreedor.Describir(t).Nombre : "");
                }

                celdas.AddRange([l.FormaPago ?? "", Situacion(l), Fecha(l.FechaAlta), Fecha(l.FechaBaja),
                    ConsultarListadoTerceros.NombreComunicaciones(l.Comunicaciones), Fecha(l.FechaComunicaciones)]);
                if (listado.Agrupacion != AgrupacionListadoTerceros.Ninguna)
                {
                    celdas.Insert(0, g.Nombre);
                }

                sb.Append(string.Join(';', celdas.Select(Escapar))).Append('\n');
            }
        }

        return sb.ToString();
    }

    /// <summary>Nombre del archivo: «listado-clientes-20261221.pdf», «detalle-proveedores-y-acreedores-20261221.pdf»…</summary>
    public static string NombreArchivo(ListadoTercerosDto listado, string extension, string que = "listado")
    {
        ArgumentNullException.ThrowIfNull(listado);
        return $"{que}-{GenerarPdfFicha.Slug(ConsultarListadoTerceros.Plural(listado.Clase))}-{listado.Fecha:yyyyMMdd}.{extension}";
    }

    /// <summary>Baja, bloqueo o aviso y potencial, como se leen en la columna «Situación».</summary>
    public static string Situacion(LineaListadoTercerosDto l)
    {
        ArgumentNullException.ThrowIfNull(l);
        var partes = new List<string>();
        if (!l.Activo)
        {
            partes.Add("Baja");
        }

        if (l.Bloqueo is { } nivel)
        {
            partes.Add(nivel == NivelBloqueo.Bloqueo ? "Bloqueado" : "Aviso");
        }

        if (l.Potencial)
        {
            partes.Add("Potencial");
        }

        return string.Join(" · ", partes);
    }

    /// <summary>El tipo como se lee: el de la ficha y, en los acreedores, su clase de acreedor delante.</summary>
    public static string? TipoTexto(LineaListadoTercerosDto l)
    {
        ArgumentNullException.ThrowIfNull(l);
        if (!l.EsAcreedor)
        {
            return l.Tipo;
        }

        var clase = l.TipoAcreedor is { } t ? $"Acreedor · {TiposAcreedor.Describir(t).Nombre}" : "Acreedor";
        return l.Tipo is null ? clase : $"{clase} · {l.Tipo}";
    }

    private static List<FichaPdfDato> DatosCliente(DetalleTerceroDto d, ClienteDto c)
    {
        var datos = DatosComunes(d);
        datos.AddRange(
        [
            new("Comercial", d.Linea.Comercial ?? "—"),
            new("Zona de reparto", d.Linea.Zona ?? "—"),
            new("Forma de cobro", d.Linea.FormaPago ?? "—"),
            new("Días de pago", DiasPago(d.DiasPago)),
            new("Tarifa", d.Tarifa ?? "General"),
            new("Transportista", d.Transportista ?? "—"),
            new("Portes", Portes(c.Portes)),
            new("Incoterm", c.Incoterm ?? "—"),
            new("Dto. pronto pago", c.DescuentoProntoPago > 0m ? Porcentaje(c.DescuentoProntoPago) : "—"),
            .. c.FacturarANombre is { } otro ? [new FichaPdfDato("Cliente de facturación", otro)] : Array.Empty<FichaPdfDato>(),
            new("Facturación", Facturacion(c)),
            .. c.Divisa is { } moneda ? [new FichaPdfDato("Moneda", moneda)] : Array.Empty<FichaPdfDato>(),
            new("Albaranes", (c.AlbaranValorado ? "Con precios" : "Sin precios") + c.AgrupacionAlbaran switch
            {
                AgrupacionAlbaran.UnoPorPedido => ", uno por pedido",
                AgrupacionAlbaran.Juntos => ", con todos sus pedidos juntos",
                _ => string.Empty,
            }),
            new("Límite de riesgo", c.LimiteRiesgo is { } lim ? Eur(lim) : "Sin límite"),
            new("Régimen de IVA", RegimenCliente(c.RegimenIva)),
            new("Recargo equiv.", c.RecargoEquivalencia ? "Sí" : "No"),
            new("Retención IRPF", c.PorcentajeIrpfDefecto > 0m ? Porcentaje(c.PorcentajeIrpfDefecto) : "No"),
            new("Modelo 347", c.ExcluirModelo347 ? "Excluido" : "Incluido"),
            new("IBAN de cobro", d.Iban ?? "—"),
            new("Mandato SEPA", c.MandatoReferencia is { } m ? (c.MandatoFecha is { } f ? $"{m} · firmado el {Fecha(f)}" : m) : "—"),
        ]);
        if (!string.IsNullOrWhiteSpace(c.NifIva) && c.NifIva != c.NifEnDocumentos())
        {
            datos.Add(new FichaPdfDato("NIF-IVA", c.NifIva));
        }

        if (c.EsAdministracionPublica)
        {
            datos.Add(new FichaPdfDato("DIR3", string.Join(" · ", new[] { c.Dir3OficinaContable, c.Dir3OrganoGestor, c.Dir3UnidadTramitadora }
                .Select(x => string.IsNullOrWhiteSpace(x) ? "—" : x))));
        }

        datos.AddRange(Fechas(d.Linea));
        return datos;
    }

    private static string Facturacion(ClienteDto c)
    {
        var cada = c.PeriodicidadFactura switch
        {
            PeriodicidadFactura.Quincenal => "Quincenal",
            PeriodicidadFactura.Semanal => "Semanal",
            PeriodicidadFactura.Diaria => "Diaria",
            _ => "Mensual",
        };
        return c.AgrupacionFactura switch
        {
            AgrupacionFactura.PorDireccion => $"{cada}, una por dirección",
            AgrupacionFactura.PorPedido => $"{cada}, una por pedido",
            AgrupacionFactura.PorReferencia => $"{cada}, una por referencia",
            AgrupacionFactura.PorAlbaran => $"{cada}, una por albarán",
            _ => cada,
        };
    }

    private static List<FichaPdfDato> DatosProveedor(DetalleTerceroDto d, ProveedorDto p)
    {
        var datos = DatosComunes(d);
        datos.AddRange(
        [
            new("Forma de pago", d.Linea.FormaPago ?? "—"),
            new("Días de pago", DiasPago(d.DiasPago)),
            new("Plazo de entrega", p.PlazoEntregaDias is { } plazo ? $"{plazo.ToString(Inv)} días" : "—"),
            new("Pedido mínimo", p.PedidoMinimo is { } minimo ? p.Divisa is { } suya ? $"{Redondeo.Formatear(minimo)} {suya}" : Eur(minimo) : "—"),
            .. p.Divisa is { } moneda ? [new FichaPdfDato("Moneda", moneda)] : Array.Empty<FichaPdfDato>(),
            new("Transportista", d.Transportista ?? "—"),
            new("Portes", Portes(p.Portes)),
            new("Incoterm", p.Incoterm ?? "—"),
            new("Dto. pronto pago", p.DescuentoProntoPago > 0m ? Porcentaje(p.DescuentoProntoPago) : "—"),
            new("Límite pendiente", p.LimiteRiesgo is { } lim ? Eur(lim) : "Sin límite"),
            new("Régimen de IVA", RegimenProveedor(p.RegimenIva)),
            new("IVA por defecto", p.CodigoIvaDefecto ?? "General"),
            new("Criterio de caja", p.CriterioCaja ? "Sí" : "No"),
            new("Retención IRPF", p.PorcentajeIrpfDefecto > 0m
                ? Porcentaje(p.PorcentajeIrpfDefecto) + (string.IsNullOrWhiteSpace(p.ClaveRetencion) ? "" : $" · clave {p.ClaveRetencion}")
                : "No"),
            new("Modelo 347", p.ExcluirModelo347 ? "Excluido" : "Incluido"),
            new("IBAN de pago", d.Iban ?? "—"),
        ]);
        if (!string.IsNullOrWhiteSpace(p.NifIva) && !string.IsNullOrWhiteSpace(p.NifFiscal))
        {
            datos.Add(new FichaPdfDato("NIF-IVA", p.NifIva));
        }

        if (!string.IsNullOrWhiteSpace(p.AgricultorNombre))
        {
            datos.Add(new FichaPdfDato("Agricultor", p.AgricultorNombre));
        }

        datos.AddRange(Fechas(d.Linea));
        return datos;
    }

    private static List<FichaPdfDato> DatosComunes(DetalleTerceroDto d)
    {
        var l = d.Linea;
        return
        [
            new("NIF", l.Nif ?? "—"),
            new("Nombre comercial", l.NombreComercial ?? "—"),
            new("Domicilio", l.Domicilio ?? "—"),
            new("Tipo", TipoTexto(l) ?? "—"),
            new("Teléfono", l.Telefono ?? "—"),
            new("Móvil", l.Movil ?? "—"),
            new("Fax", string.IsNullOrWhiteSpace(d.Contacto?.Fax) ? "—" : d.Contacto.Fax.Trim()),
            new("Web", l.Web ?? "—"),
            new("Email", l.Email ?? "—"),
            new("Contacto", l.Contacto ?? "—"),
            new("Comunicaciones comerciales", d.Contacto?.Comunicaciones.Describir() ?? ConsultarListadoTerceros.NombreComunicaciones(l.Comunicaciones)),
        ];
    }

    private static IEnumerable<FichaPdfDato> Fechas(LineaListadoTercerosDto l)
    {
        yield return new FichaPdfDato("Alta", l.FechaAlta is { } alta ? Fecha(alta) : "—");
        if (l.FechaBaja is { } baja)
        {
            yield return new FichaPdfDato("Baja", Fecha(baja));
        }
    }

    private static string Rol(DetalleTerceroDto d) =>
        d.Cliente is not null ? (d.Linea.Potencial ? "Cliente potencial" : "Cliente")
        : d.Linea.EsAcreedor ? "Acreedor"
        : "Proveedor";

    private static string Subtitulo(ListadoTercerosDto listado)
    {
        var sb = new StringBuilder($"A {Fecha(listado.Fecha)}");
        foreach (var f in listado.Filtros)
        {
            sb.Append(" · ").Append(f);
        }

        sb.Append(" · Por ").Append(listado.Orden switch
        {
            OrdenListadoTerceros.Codigo => "código",
            OrdenListadoTerceros.CodigoPostal => "código postal",
            OrdenListadoTerceros.Poblacion => "población",
            _ => "nombre",
        });
        return sb.ToString();
    }

    private static string Singular(ClaseListadoTerceros clase, bool mayuscula)
    {
        var s = clase switch
        {
            ClaseListadoTerceros.Clientes => "cliente",
            ClaseListadoTerceros.Acreedores => "acreedor",
            ClaseListadoTerceros.ProveedoresYAcreedores => "proveedor o acreedor",
            _ => "proveedor",
        };
        return mayuscula ? Mayuscula(s) : s;
    }

    private static string Contar(int n, ClaseListadoTerceros clase)
    {
        var (uno, varios) = clase switch
        {
            ClaseListadoTerceros.Clientes => ("cliente", "clientes"),
            ClaseListadoTerceros.Acreedores => ("acreedor", "acreedores"),
            ClaseListadoTerceros.ProveedoresYAcreedores => ("tercero", "terceros"),
            _ => ("proveedor", "proveedores"),
        };
        return $"{n.ToString(Inv)} {(n == 1 ? uno : varios)}";
    }

    private static string Localidad(LineaListadoTercerosDto l)
    {
        var localidad = string.Join(" ", new[] { l.CodigoPostal, l.Poblacion }.Where(x => x is not null));
        if (l.Provincia is { } provincia && !string.Equals(provincia, l.Poblacion, StringComparison.OrdinalIgnoreCase))
        {
            localidad = localidad.Length == 0 ? provincia : $"{localidad} ({provincia})";
        }

        if (l.Pais is { } pais && !string.Equals(pais, "ES", StringComparison.OrdinalIgnoreCase))
        {
            var nombre = CuentaIban.NombrePais(pais.ToUpperInvariant());
            localidad = localidad.Length == 0 ? nombre : $"{localidad} · {nombre}";
        }

        return localidad;
    }

    private static string DiasPago(IReadOnlyList<int> dias) =>
        dias.Count == 0 ? "—" : string.Join(", ", dias.Select(x => x.ToString(Inv)));

    private static string Portes(CondicionPortes portes) => portes switch
    {
        CondicionPortes.Pagados => "Pagados",
        CondicionPortes.Debidos => "Debidos",
        _ => "—",
    };

    private static string RegimenCliente(RegimenIvaCliente r) => r switch
    {
        RegimenIvaCliente.Intracomunitario => "Entrega intracomunitaria",
        RegimenIvaCliente.Exportacion => "Exportación",
        RegimenIvaCliente.Exento => "Exento",
        RegimenIvaCliente.InversionSujetoPasivo => "Inversión del sujeto pasivo",
        _ => "General",
    };

    private static string RegimenProveedor(RegimenIvaProveedor r) => r switch
    {
        RegimenIvaProveedor.Intracomunitario => "Adquisición intracomunitaria",
        RegimenIvaProveedor.Importacion => "Importación",
        RegimenIvaProveedor.Exento => "Exento",
        RegimenIvaProveedor.InversionSujetoPasivo => "Inversión del sujeto pasivo",
        RegimenIvaProveedor.Agricultura => "Agricultura (REAGP)",
        _ => "General",
    };

    /// <summary>Dos datos en dos líneas de la misma celda (el segundo, si lo hay).</summary>
    private static string Lineas(string? primera, string? segunda)
    {
        var a = string.IsNullOrWhiteSpace(primera) ? null : primera.Trim();
        var b = string.IsNullOrWhiteSpace(segunda) ? null : segunda.Trim();
        return a is null ? b ?? "" : b is null ? a : $"{a}\n{b}";
    }

    private static string[] Vacia(int columnas, string texto)
    {
        var fila = new string[columnas];
        Array.Fill(fila, "");
        fila[0] = texto;
        return fila;
    }

    private static string Mayuscula(string texto) => texto.Length == 0 ? texto : char.ToUpperInvariant(texto[0]) + texto[1..];

    private static string Fecha(DateOnly? f) => f is { } d ? d.ToString("dd/MM/yyyy", Inv) : "";

    private static string Eur(decimal v) => $"{Redondeo.Formatear(v)} €";

    private static string Porcentaje(decimal v) => v.ToString("0.##", Inv).Replace('.', ',') + " %";

    private static string Escapar(string valor) =>
        valor.Contains(';', StringComparison.Ordinal) || valor.Contains('"', StringComparison.Ordinal) || valor.Contains('\n', StringComparison.Ordinal)
            ? "\"" + valor.Replace("\"", "\"\"", StringComparison.Ordinal) + "\""
            : valor;
}
