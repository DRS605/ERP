using System.Security.Cryptography;
using System.Text.Json;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Autorizacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Organizacion.Aplicacion.Puertos;
using AlxorCore.Organizacion.Dominio;
using AlxorCore.Terceros.Aplicacion;

namespace AlxorCore.Documentos.Disenos;

/// <summary>Qué documentos se imprimen con un diseño. Sin serie, cliente ni proveedor, los de la empresa.</summary>
/// <param name="DisenoId">Null = el estándar.</param>
public sealed record AsignacionDisenoDto(Guid Id, TipoImpreso Tipo, AmbitoDiseno Ambito, Guid? SerieId, string? Serie, Guid? ClienteId, string? Cliente, Guid? DisenoId, string? Diseno)
{
    /// <summary>En los documentos de compra.</summary>
    public Guid? ProveedorId { get; init; }

    public string? Proveedor { get; init; }
}

public sealed record DisenoDto(Guid Id, TipoImpreso Tipo, string Nombre, bool Correcto, int Version, string? CambiadoPor, DateTimeOffset ActualizadoEn, IReadOnlyList<AsignacionDisenoDto> Asignaciones);

/// <summary>Un diseño con todo lo suyo.</summary>
/// <param name="Reparos">Lo que hay que corregir, y los avisos.</param>
public sealed record FichaDisenoDto(DisenoDto Datos, Diseno Contenido, IReadOnlyList<ReparoDiseno> Reparos, IReadOnlyList<VersionDisenoResumen> Versiones);

/// <param name="Contenido">Null = el de otro diseño o, si no se dice cuál, el estándar.</param>
/// <param name="CopiaDe">El diseño del que se parte.</param>
public sealed record CrearDisenoComando(TipoImpreso Tipo, string? Nombre, Diseno? Contenido = null, Guid? CopiaDe = null);

/// <param name="Version">La que se abrió para modificarla.</param>
/// <param name="Nota">Qué se ha cambiado.</param>
public sealed record GuardarDisenoComando(string? Nombre, Diseno Contenido, int Version, string? Nota = null);

/// <param name="SerieId">Los documentos de una serie.</param>
/// <param name="ClienteId">Los de un cliente.</param>
/// <param name="DisenoId">Null = el estándar.</param>
/// <param name="Quitar">Sin asignación propia: el que corresponda por la serie o por la empresa.</param>
public sealed record AsignarDisenoComando(TipoImpreso Tipo, Guid? SerieId, Guid? ClienteId, Guid? DisenoId, bool Quitar = false)
{
    /// <summary>Los de un proveedor, en los documentos de compra.</summary>
    public Guid? ProveedorId { get; init; }
}

/// <summary>Un diseño para llevarlo a otra empresa o a otra instalación, con sus imágenes.</summary>
/// <param name="Formato">Siempre <see cref="Marca"/>.</param>
public sealed record FicheroDiseno(string Formato, TipoImpreso Tipo, string Nombre, Diseno Contenido, IReadOnlyList<ImagenDeFichero>? Imagenes)
{
    public const string Marca = "core-evolution/diseno-impreso/1";

    /// <summary>Con sus imágenes en base 64.</summary>
    public const int TamanoMaximo = 16 * 1024 * 1024;
}

public sealed record ImagenDeFichero(Guid Id, string Nombre, byte[] Contenido);

/// <summary>Los diseños de impresos de una empresa: alta, cambios, versiones, a qué documentos se aplican, imágenes, y exportarlos e importarlos.</summary>
public sealed class GestionDisenos(IRepositorioDisenos disenos, IRepositorioSeries series, IConsultaClientes clientes, IConsultaProveedores proveedores, ICamposPropios campos, SelectorDeDisenos selector,
    IMotorImpresos motor, IUnidadDeTrabajoOrganizacion unidad, IPermisosUsuario usuario, IReloj reloj)
{
    // --- Consultas

    public async Task<IReadOnlyList<DisenoDto>> ListarAsync(Guid empresaId, CancellationToken ct = default)
    {
        var lista = await disenos.ListarAsync(empresaId, ct).ConfigureAwait(false);
        var asignaciones = await AsignacionesAsync(empresaId, ct: ct).ConfigureAwait(false);
        return lista.Select(d => Vista(d, asignaciones)).OrderBy(d => d.Tipo).ThenBy(d => d.Nombre, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    public async Task<Resultado<FichaDisenoDto>> ObtenerAsync(Guid empresaId, Guid id, CancellationToken ct = default)
    {
        var diseno = await SuyoAsync(empresaId, id, ct).ConfigureAwait(false);
        return diseno.EsFallo ? Resultado.Fallo<FichaDisenoDto>(diseno.Error) : Resultado.Ok(await FichaAsync(diseno.Valor, null, ct).ConfigureAwait(false));
    }

    /// <summary>Como estaba en una de sus versiones.</summary>
    public async Task<Resultado<Diseno>> VersionAsync(Guid empresaId, Guid id, int numero, CancellationToken ct = default)
    {
        var diseno = await SuyoAsync(empresaId, id, ct).ConfigureAwait(false);
        return diseno.EsFallo ? Resultado.Fallo<Diseno>(diseno.Error)
            : await disenos.VersionAsync(id, numero, ct).ConfigureAwait(false) is { } version && Diseno.DeJson(version.Contenido) is { } contenido ? Resultado.Ok(contenido)
            : Resultado.Fallo<Diseno>(Error.NoEncontrado("diseno.version", "La versión no existe."));
    }

    /// <summary>A qué documentos se aplica cada diseño.</summary>
    /// <param name="clienteId">Solo las de ese cliente.</param>
    /// <param name="proveedorId">Solo las de ese proveedor.</param>
    public async Task<IReadOnlyList<AsignacionDisenoDto>> AsignacionesAsync(Guid empresaId, Guid? clienteId = null, Guid? proveedorId = null, CancellationToken ct = default)
    {
        var todas = (await disenos.AsignacionesAsync(empresaId, ct: ct).ConfigureAwait(false))
            .Where(a => (clienteId is null || a.ClienteId == clienteId) && (proveedorId is null || a.ProveedorId == proveedorId)).ToList();
        if (todas.Count == 0)
        {
            return [];
        }

        var nombres = (await disenos.ListarAsync(empresaId, ct).ConfigureAwait(false)).ToDictionary(d => d.Id, d => d.Nombre);
        var deSerie = todas.Exists(a => a.SerieId is not null) ? (await series.ListarAsync(empresaId, ct).ConfigureAwait(false)).ToDictionary(s => s.Id, s => s.Prefijo) : [];
        var deCliente = await clientes.NombresAsync(todas.Select(a => a.ClienteId).OfType<Guid>().ToList(), ct).ConfigureAwait(false);
        var deProveedor = await proveedores.NombresAsync(todas.Select(a => a.ProveedorId).OfType<Guid>().ToList(), ct).ConfigureAwait(false);
        return todas.Select(a => new AsignacionDisenoDto(a.Id, a.Documento.EnImpresos(), a.Ambito, a.SerieId, a.SerieId is { } s ? deSerie.GetValueOrDefault(s) : null,
                a.ClienteId, a.ClienteId is { } c ? deCliente.GetValueOrDefault(c) : null, a.DisenoId, a.DisenoId is { } d ? nombres.GetValueOrDefault(d) : null)
            {
                ProveedorId = a.ProveedorId, Proveedor = a.ProveedorId is { } p ? deProveedor.GetValueOrDefault(p) : null,
            })
            .OrderBy(a => a.Tipo).ThenBy(a => a.Ambito).ThenBy(a => a.Serie ?? a.Cliente ?? a.Proveedor, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    // --- Alta, cambios y baja

    public async Task<Resultado<FichaDisenoDto>> CrearAsync(Guid empresaId, CrearDisenoComando comando, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(comando);
        if (!Enum.IsDefined(comando.Tipo))
        {
            return No(Error.Validacion("diseno.documento", "El documento no admite diseños propios."));
        }

        var contenido = comando.Contenido?.SinNulos();
        if (contenido is null && comando.CopiaDe is { } origen)
        {
            var copiado = await SuyoAsync(empresaId, origen, ct).ConfigureAwait(false);
            if (copiado.EsFallo)
            {
                return No(copiado.Error);
            }

            if (copiado.Valor.Documento != comando.Tipo.EnSeries())
            {
                return No(Error.Validacion("diseno.documento", $"El diseño «{copiado.Valor.Nombre}» es de otro tipo de documento."));
            }

            contenido = Diseno.DeJson(copiado.Valor.Contenido);
        }

        contenido ??= motor.Estandar(comando.Tipo);
        await TurnoAsync(empresaId, ct).ConfigureAwait(false);
        return await AltaAsync(empresaId, comando.Tipo, comando.Nombre, contenido, null, ct).ConfigureAwait(false);

        static Resultado<FichaDisenoDto> No(Error e) => Resultado.Fallo<FichaDisenoDto>(e);
    }

    public Task<Resultado<FichaDisenoDto>> GuardarAsync(Guid empresaId, Guid id, GuardarDisenoComando comando, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(comando);
        return CambiarAsync(empresaId, id, comando.Version, comando.Nota, d => Task.FromResult(Resultado.Ok((comando.Nombre, comando.Contenido.SinNulos()))), ct);
    }

    /// <summary>Vuelve a dejarlo como estaba en una versión anterior. Queda como una versión nueva.</summary>
    public Task<Resultado<FichaDisenoDto>> RecuperarAsync(Guid empresaId, Guid id, int numero, CancellationToken ct = default) =>
        CambiarAsync(empresaId, id, null, $"Versión {numero} recuperada", async d =>
        {
            var version = await VersionAsync(empresaId, id, numero, ct).ConfigureAwait(false);
            return version.EsFallo ? Resultado.Fallo<(string?, Diseno)>(version.Error) : Resultado.Ok(((string?)d.Nombre, version.Valor));
        }, ct);

    public async Task<Resultado> EliminarAsync(Guid empresaId, Guid id, CancellationToken ct = default)
    {
        await TurnoAsync(empresaId, ct).ConfigureAwait(false);
        var diseno = await SuyoAsync(empresaId, id, ct).ConfigureAwait(false);
        if (diseno.EsFallo)
        {
            return Resultado.Fallo(diseno.Error);
        }

        if (await UsosAsync(empresaId, id, ct).ConfigureAwait(false) is { Count: > 0 } usos)
        {
            return Resultado.Fallo(Error.Conflicto("diseno.en_uso", $"El diseño «{diseno.Valor.Nombre}» está asignado a {string.Join(", ", usos)}. Retira antes la asignación."));
        }

        disenos.Eliminar(diseno.Valor);
        await unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok();
    }

    // --- A qué documentos se aplica

    /// <summary>Con qué diseño se imprimen los documentos de la empresa, de una serie, de un cliente o de un proveedor.</summary>
    /// <returns>Null = se ha quitado la asignación.</returns>
    public async Task<Resultado<AsignacionDisenoDto?>> AsignarAsync(Guid empresaId, AsignarDisenoComando comando, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(comando);
        if (!Enum.IsDefined(comando.Tipo))
        {
            return No(Error.Validacion("diseno.documento", "El documento no admite diseños propios."));
        }

        var documento = comando.Tipo.EnSeries();
        var deCompra = DocumentosDeSerie.De(documento).DeCompra;
        if ((deCompra ? comando.ClienteId : comando.ProveedorId) is not null)
        {
            return No(Error.Validacion("diseno.asignacion", $"El diseño de {DocumentosDeSerie.De(documento).EnPlural} se asigna por {(deCompra ? "proveedor" : "cliente")}."));
        }

        await TurnoAsync(empresaId, ct).ConfigureAwait(false);
        var tenia = (await disenos.AsignacionesAsync(empresaId, documento, ct).ConfigureAwait(false))
            .FirstOrDefault(a => a.SerieId == comando.SerieId && a.ClienteId == comando.ClienteId && a.ProveedorId == comando.ProveedorId);

        // Para la empresa, imprimir con el estándar es lo mismo que no tener ninguno.
        if (comando.Quitar || comando is { DisenoId: null, SerieId: null, ClienteId: null, ProveedorId: null })
        {
            if (tenia is not null)
            {
                disenos.Eliminar(tenia);
                await unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
            }

            return Resultado.Ok<AsignacionDisenoDto?>(null);
        }

        DisenoImpreso? diseno = null;
        if (comando.DisenoId is { } id)
        {
            var suyo = await SuyoAsync(empresaId, id, ct).ConfigureAwait(false);
            if (suyo.EsFallo)
            {
                return No(suyo.Error);
            }

            diseno = suyo.Valor;
        }

        if (tenia is not null)
        {
            var cambio = tenia.PasarA(diseno);
            if (cambio.EsFallo)
            {
                return No(cambio.Error);
            }
        }
        else
        {
            SerieNumeracion? serie = null;
            if (comando.SerieId is { } serieId)
            {
                serie = await series.ObtenerAsync(serieId, ct).ConfigureAwait(false);
                if (serie is null || serie.EmpresaId != empresaId)
                {
                    return No(Error.NoEncontrado("serie.no_encontrada", "La serie no existe."));
                }
            }

            if (comando.ClienteId is { } clienteId && await clientes.ObtenerAsync(clienteId, ct).ConfigureAwait(false) is null)
            {
                return No(Error.NoEncontrado("cliente.no_encontrado", "El cliente no existe."));
            }

            if (comando.ProveedorId is { } proveedorId && await proveedores.ObtenerAsync(proveedorId, ct).ConfigureAwait(false) is null)
            {
                return No(Error.NoEncontrado("proveedor.no_encontrado", "El proveedor no existe."));
            }

            var nueva = AsignacionDiseno.Crear(empresaId, documento, serie, comando.ClienteId ?? comando.ProveedorId, diseno, reloj);
            if (nueva.EsFallo)
            {
                return No(nueva.Error);
            }

            disenos.Agregar(tenia = nueva.Valor);
        }

        await unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok<AsignacionDisenoDto?>((await AsignacionesAsync(empresaId, ct: ct).ConfigureAwait(false)).First(a => a.Id == tenia.Id));

        static Resultado<AsignacionDisenoDto?> No(Error e) => Resultado.Fallo<AsignacionDisenoDto?>(e);
    }

    // --- Imágenes

    public Task<IReadOnlyList<ImagenImpresoResumen>> ImagenesAsync(Guid empresaId, CancellationToken ct = default) => disenos.ImagenesAsync(empresaId, ct);

    public async Task<Resultado<ImagenImpreso>> ImagenAsync(Guid empresaId, Guid id, CancellationToken ct = default) =>
        await disenos.ImagenAsync(id, ct).ConfigureAwait(false) is { } imagen && imagen.EmpresaId == empresaId ? Resultado.Ok(imagen)
            : Resultado.Fallo<ImagenImpreso>(Error.NoEncontrado("diseno.imagen_no_encontrada", "La imagen no existe."));

    /// <summary>Si ya la tiene, no la guarda dos veces.</summary>
    public async Task<Resultado<ImagenImpresoResumen>> SubirImagenAsync(Guid empresaId, string? nombre, byte[] contenido, CancellationToken ct = default)
    {
        await TurnoAsync(empresaId, ct).ConfigureAwait(false);
        var imagen = await ConseguirImagenAsync(empresaId, nombre, contenido, ct).ConfigureAwait(false);
        if (imagen.EsFallo)
        {
            return Resultado.Fallo<ImagenImpresoResumen>(imagen.Error);
        }

        await unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok((await disenos.ImagenesAsync(empresaId, ct).ConfigureAwait(false)).First(i => i.Id == imagen.Valor));
    }

    public async Task<Resultado> RenombrarImagenAsync(Guid empresaId, Guid id, string? nombre, CancellationToken ct = default)
    {
        var imagen = await ImagenAsync(empresaId, id, ct).ConfigureAwait(false);
        var cambio = imagen.EsFallo ? Resultado.Fallo(imagen.Error) : imagen.Valor.CambiarNombre(nombre);
        if (!cambio.EsFallo)
        {
            await unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        }

        return cambio;
    }

    public async Task<Resultado> EliminarImagenAsync(Guid empresaId, Guid id, CancellationToken ct = default)
    {
        await TurnoAsync(empresaId, ct).ConfigureAwait(false);
        var imagen = await ImagenAsync(empresaId, id, ct).ConfigureAwait(false);
        if (imagen.EsFallo)
        {
            return Resultado.Fallo(imagen.Error);
        }

        if (await disenos.DisenosConImagenAsync(empresaId, id, ct).ConfigureAwait(false) is { Count: > 0 } usos)
        {
            return Resultado.Fallo(Error.Conflicto("diseno.imagen_en_uso", $"La imagen «{imagen.Valor.Nombre}» está en uso en {string.Join(", ", usos.Select(u => $"«{u}»"))}."));
        }

        disenos.Eliminar(imagen.Valor);
        await unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok();
    }

    // --- Exportar e importar

    /// <summary>El diseño y sus imágenes en un solo fichero.</summary>
    public async Task<Resultado<(string Nombre, byte[] Contenido)>> ExportarAsync(Guid empresaId, Guid id, CancellationToken ct = default)
    {
        var diseno = await SuyoAsync(empresaId, id, ct).ConfigureAwait(false);
        if (diseno.EsFallo)
        {
            return Resultado.Fallo<(string, byte[])>(diseno.Error);
        }

        var contenido = Diseno.DeJson(diseno.Valor.Contenido) ?? new Diseno();
        var contenidos = await selector.ImagenesAsync(empresaId, contenido, ct).ConfigureAwait(false);
        var imagenes = (await disenos.ImagenesAsync(empresaId, ct).ConfigureAwait(false)).Where(i => contenidos.ContainsKey(i.Id)).Select(i => new ImagenDeFichero(i.Id, i.Nombre, contenidos[i.Id])).ToList();
        var tipo = diseno.Valor.Documento.EnImpresos();
        var nombre = new string(TextoPlano.SinAcentos($"{tipo}-{diseno.Valor.Nombre}").ToLowerInvariant().Select(c => char.IsAsciiLetterOrDigit(c) ? c : '-').ToArray());
        return Resultado.Ok(($"diseno-{nombre}.json", JsonSerializer.SerializeToUtf8Bytes(new FicheroDiseno(FicheroDiseno.Marca, tipo, diseno.Valor.Nombre, contenido, imagenes), Diseno.Opciones)));
    }

    /// <summary>Da de alta el diseño de un fichero. Si ya hay otro con su nombre, se numera; las imágenes que la empresa ya tenga no se repiten.</summary>
    public async Task<Resultado<FichaDisenoDto>> ImportarAsync(Guid empresaId, ReadOnlyMemory<byte> fichero, CancellationToken ct = default)
    {
        if (Leer(fichero.Span) is not { } leido)
        {
            return Resultado.Fallo<FichaDisenoDto>(Error.Validacion("diseno.fichero", "El fichero no contiene un diseño de impreso."));
        }

        await TurnoAsync(empresaId, ct).ConfigureAwait(false);
        var contenido = leido.Contenido.SinNulos();
        var usadas = contenido.Elementos.Select(e => e.ImagenId).OfType<Guid>().ToHashSet();
        var nuevas = new Dictionary<Guid, Guid>();
        var contenidos = new Dictionary<Guid, byte[]>();
        foreach (var imagen in (leido.Imagenes ?? []).Where(i => i is not null && usadas.Contains(i.Id)).DistinctBy(i => i.Id))
        {
            var guardada = await ConseguirImagenAsync(empresaId, imagen.Nombre, imagen.Contenido, ct).ConfigureAwait(false);
            if (guardada.EsFallo)
            {
                return Resultado.Fallo<FichaDisenoDto>(guardada.Error);
            }

            nuevas[imagen.Id] = guardada.Valor;
            contenidos[guardada.Valor] = imagen.Contenido;
        }

        var nombre = await NombreLibreAsync(empresaId, leido.Tipo.EnSeries(), leido.Nombre, ct).ConfigureAwait(false);
        return await AltaAsync(empresaId, leido.Tipo, nombre, ConImagenes(contenido, nuevas), "Importado", ct, contenidos).ConfigureAwait(false);
    }

    private static FicheroDiseno? Leer(ReadOnlySpan<byte> fichero)
    {
        try
        {
            return JsonSerializer.Deserialize<FicheroDiseno>(fichero, Diseno.Opciones) is { Formato: FicheroDiseno.Marca, Contenido: not null } leido && Enum.IsDefined(leido.Tipo) ? leido : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static Diseno ConImagenes(Diseno diseno, Dictionary<Guid, Guid> nuevas)
    {
        IReadOnlyList<Franja> Cambiadas(IReadOnlyList<Franja> franjas) => franjas.Select(f => f with
        {
            Columnas = f.Columnas.Select(c => c with
            {
                Elementos = c.Elementos.Select(e => e.ImagenId is { } id && nuevas.TryGetValue(id, out var otra) ? e with { ImagenId = otra } : e).ToList(),
            }).ToList(),
        }).ToList();

        return nuevas.Count == 0 ? diseno : diseno with { Cabecera = Cambiadas(diseno.Cabecera), Cuerpo = Cambiadas(diseno.Cuerpo), Pie = Cambiadas(diseno.Pie) };
    }

    private async Task<string> NombreLibreAsync(Guid empresaId, TipoDocumento documento, string? nombre, CancellationToken ct)
    {
        var limpio = string.IsNullOrWhiteSpace(nombre) ? "Diseño importado" : nombre.Trim();
        var probado = limpio;
        for (var n = 2; await disenos.HayOtroAsync(empresaId, documento, probado, null, ct).ConfigureAwait(false); n++)
        {
            var final = $" ({n})";
            probado = (limpio.Length + final.Length > DisenoImpreso.LongitudMaximaNombre ? limpio[..(DisenoImpreso.LongitudMaximaNombre - final.Length)] : limpio) + final;
        }

        return probado;
    }

    // --- Común

    private Task TurnoAsync(Guid empresaId, CancellationToken ct) => unidad.BloquearAsync(Turnos.De("disenos", empresaId), ct);

    private async Task<Resultado<DisenoImpreso>> SuyoAsync(Guid empresaId, Guid id, CancellationToken ct) =>
        await disenos.ObtenerAsync(id, ct).ConfigureAwait(false) is { } diseno && diseno.EmpresaId == empresaId ? Resultado.Ok(diseno)
            : Resultado.Fallo<DisenoImpreso>(Error.NoEncontrado("diseno.no_encontrado", "El diseño no existe."));

    /// <param name="imagenes">Las que se dan de alta con él: todavía no se pueden leer.</param>
    private async Task<Resultado<FichaDisenoDto>> AltaAsync(Guid empresaId, TipoImpreso tipo, string? nombre, Diseno contenido, string? nota, CancellationToken ct, IReadOnlyDictionary<Guid, byte[]>? imagenes = null)
    {
        var reparos = await RevisarAsync(empresaId, tipo, contenido, ct, imagenes).ConfigureAwait(false);
        var nuevo = DisenoImpreso.Crear(empresaId, tipo.EnSeries(), nombre, contenido.EnJson(), !reparos.Any(r => r.Impide), usuario.NombreUsuario, reloj);
        if (nuevo.EsFallo)
        {
            return Resultado.Fallo<FichaDisenoDto>(nuevo.Error);
        }

        if (await RepetidoAsync(nuevo.Valor, ct).ConfigureAwait(false) is { } repetido)
        {
            return Resultado.Fallo<FichaDisenoDto>(repetido);
        }

        disenos.Agregar(nuevo.Valor);
        disenos.Agregar(VersionDiseno.De(nuevo.Valor, nota));
        await unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(await FichaAsync(nuevo.Valor, reparos, ct).ConfigureAwait(false));
    }

    /// <param name="version">La que tiene que tener ahora. Null = cualquiera.</param>
    private async Task<Resultado<FichaDisenoDto>> CambiarAsync(Guid empresaId, Guid id, int? version, string? nota, Func<DisenoImpreso, Task<Resultado<(string? Nombre, Diseno Contenido)>>> cambio, CancellationToken ct)
    {
        await TurnoAsync(empresaId, ct).ConfigureAwait(false);
        var suyo = await SuyoAsync(empresaId, id, ct).ConfigureAwait(false);
        if (suyo.EsFallo)
        {
            return No(suyo.Error);
        }

        var diseno = suyo.Valor;
        if (version is { } abierta && abierta != diseno.Version)
        {
            var quien = diseno.CambiadoPor is null ? "otro usuario" : diseno.CambiadoPor;
            return No(Error.Conflicto("diseno.cambiado", $"{quien} ha guardado la versión {diseno.Version} de este diseño después de abrirlo. Los cambios se pueden guardar como un diseño nuevo."));
        }

        var nuevo = await cambio(diseno).ConfigureAwait(false);
        if (nuevo.EsFallo)
        {
            return No(nuevo.Error);
        }

        var reparos = await RevisarAsync(empresaId, diseno.Documento.EnImpresos(), nuevo.Valor.Contenido, ct).ConfigureAwait(false);
        var correcto = !reparos.Any(r => r.Impide);
        if (!correcto && await UsosAsync(empresaId, id, ct).ConfigureAwait(false) is { Count: > 0 } usos)
        {
            return No(Error.Conflicto("diseno.con_errores", $"El diseño está asignado a {string.Join(", ", usos)} y no puede guardarse con errores: {reparos.First(r => r.Impide).Mensaje}"));
        }

        var guardado = diseno.Guardar(nuevo.Valor.Nombre, nuevo.Valor.Contenido.EnJson(), correcto, usuario.NombreUsuario, reloj);
        if (guardado.EsFallo)
        {
            return No(guardado.Error);
        }

        if (await RepetidoAsync(diseno, ct).ConfigureAwait(false) is { } repetido)
        {
            return No(repetido);
        }

        if (guardado.Valor)
        {
            disenos.Agregar(VersionDiseno.De(diseno, nota));
            await disenos.PodarVersionesAsync(id, diseno.Version - VersionDiseno.Maximo + 1, ct).ConfigureAwait(false);
        }

        await unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(await FichaAsync(diseno, reparos, ct).ConfigureAwait(false));

        static Resultado<FichaDisenoDto> No(Error e) => Resultado.Fallo<FichaDisenoDto>(e);
    }

    private async Task<Error?> RepetidoAsync(DisenoImpreso diseno, CancellationToken ct) =>
        await disenos.HayOtroAsync(diseno.EmpresaId, diseno.Documento, diseno.Nombre, diseno.Id, ct).ConfigureAwait(false)
            ? Error.Conflicto("diseno.nombre_repetido", $"Ya existe un diseño «{diseno.Nombre}» para {DocumentosDeSerie.De(diseno.Documento).EnPlural}.") : null;

    private async Task<IReadOnlyList<ReparoDiseno>> RevisarAsync(Guid empresaId, TipoImpreso tipo, Diseno contenido, CancellationToken ct, IReadOnlyDictionary<Guid, byte[]>? nuevas = null)
    {
        var imagenes = await selector.ImagenesAsync(empresaId, contenido, ct).ConfigureAwait(false);
        return motor.Revisar(tipo, contenido, await campos.ListarAsync(empresaId, ct).ConfigureAwait(false),
            nuevas is null ? imagenes : nuevas.Concat(imagenes).DistinctBy(i => i.Key).ToDictionary(i => i.Key, i => i.Value));
    }

    /// <summary>A qué está asignado, para decirlo en una frase.</summary>
    private async Task<IReadOnlyList<string>> UsosAsync(Guid empresaId, Guid id, CancellationToken ct)
    {
        var suyas = (await AsignacionesAsync(empresaId, ct: ct).ConfigureAwait(false)).Where(a => a.DisenoId == id).ToList();
        var usos = suyas.Take(3).Select(a => a.Ambito switch
        {
            AmbitoDiseno.Serie => $"la serie {a.Serie}",
            AmbitoDiseno.Cliente => $"el cliente {a.Cliente}",
            _ => "la empresa",
        }).ToList();
        return suyas.Count > usos.Count ? [.. usos, $"{suyas.Count - usos.Count} más"] : usos;
    }

    private async Task<FichaDisenoDto> FichaAsync(DisenoImpreso d, IReadOnlyList<ReparoDiseno>? reparos, CancellationToken ct)
    {
        var contenido = Diseno.DeJson(d.Contenido) ?? new Diseno();
        var resumen = new DisenoResumen(d.Id, d.Documento, d.Nombre, d.Correcto, d.Version, d.CambiadoPor, d.ActualizadoEn);
        return new FichaDisenoDto(Vista(resumen, await AsignacionesAsync(d.EmpresaId, ct: ct).ConfigureAwait(false)), contenido,
            reparos ?? await RevisarAsync(d.EmpresaId, d.Documento.EnImpresos(), contenido, ct).ConfigureAwait(false), await disenos.VersionesAsync(d.Id, ct).ConfigureAwait(false));
    }

    private static DisenoDto Vista(DisenoResumen d, IReadOnlyList<AsignacionDisenoDto> asignaciones) =>
        new(d.Id, d.Documento.EnImpresos(), d.Nombre, d.Correcto, d.Version, d.CambiadoPor, d.ActualizadoEn, asignaciones.Where(a => a.DisenoId == d.Id).ToList());

    private async Task<Resultado<Guid>> ConseguirImagenAsync(Guid empresaId, string? nombre, byte[]? contenido, CancellationToken ct)
    {
        var nueva = ImagenImpreso.Crear(empresaId, nombre, contenido, reloj);
        if (nueva.EsFallo)
        {
            return Resultado.Fallo<Guid>(nueva.Error);
        }

        if (!motor.SePuedeImprimir(nueva.Valor.Contenido))
        {
            return Resultado.Fallo<Guid>(Error.Validacion("diseno.imagen_formato", "La imagen está dañada o su formato no se puede imprimir."));
        }

        var iguales = (await disenos.ImagenesAsync(empresaId, ct).ConfigureAwait(false)).Where(i => i.Tamano == nueva.Valor.Tamano && i.Tipo == nueva.Valor.Tipo).Select(i => i.Id).ToList();
        var huella = SHA256.HashData(nueva.Valor.Contenido);
        foreach (var (id, suyo) in await disenos.ContenidosAsync(empresaId, iguales, ct).ConfigureAwait(false))
        {
            if (SHA256.HashData(suyo).AsSpan().SequenceEqual(huella))
            {
                return Resultado.Ok(id);
            }
        }

        disenos.Agregar(nueva.Valor);
        return Resultado.Ok(nueva.Valor.Id);
    }
}
