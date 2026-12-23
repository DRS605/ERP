using System.Text;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Dominio;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Catalogo.Dominio;

/// <summary>Qué mide una unidad. Entre unidades de la misma magnitud se puede convertir sola (1 t = 1000 kg).</summary>
public enum MagnitudUnidad
{
    /// <summary>Piezas sueltas y agrupaciones fijas (unidad, par, docena, millar).</summary>
    Unidades = 1,

    /// <summary>Envases y embalajes (caja, saco, palé): lo que contienen depende de cada artículo.</summary>
    Envase = 2,

    /// <summary>Peso; la referencia es el kilogramo.</summary>
    Peso = 3,

    /// <summary>Volumen; la referencia es el litro.</summary>
    Volumen = 4,

    /// <summary>Longitud; la referencia es el metro.</summary>
    Longitud = 5,

    /// <summary>Superficie; la referencia es el metro cuadrado.</summary>
    Superficie = 6,

    /// <summary>Tiempo; la referencia es la hora.</summary>
    Tiempo = 7,

    /// <summary>Cualquier otra (energía, servicios…): sin conversión.</summary>
    Otra = 8,
}

/// <summary>Datos de una unidad del maestro.</summary>
public sealed record DatosUnidadMedida(
    string? Codigo,
    string? Nombre,
    string? Plural = null,
    string? Sinonimos = null,
    string? CodigoEdi = null,
    MagnitudUnidad Magnitud = MagnitudUnidad.Otra,
    decimal? Equivalencia = null,
    int Decimales = 0);

/// <summary>
/// <b>Unidad de medida</b> del grupo: el código con el que sale en los documentos («ud», «kg», «caja»), su nombre,
/// las otras formas de escribirla, su código internacional para EDI y factura electrónica (Recomendaciones 20 y 21
/// de UN/ECE), qué mide y con cuántos decimales se cuenta. Todas las unidades de los artículos salen de aquí: «Ud»,
/// «uds» y «unidad» son la misma.
/// </summary>
public sealed class UnidadMedida : RaizAgregadoGrupo<Guid>
{
    public const int LongitudMaximaCodigo = 20;
    public const int LongitudMaximaNombre = 60;
    public const int LongitudMaximaSinonimos = 200;
    public const int LongitudMaximaCodigoEdi = 3;
    public const int DecimalesMaximos = 3;

    /// <summary>Unidad que toma un artículo si no se indica otra ni la hay en los ajustes.</summary>
    public const string PorDefecto = "ud";

    private UnidadMedida(Guid id)
        : base(id, Guid.Empty)
    {
        Codigo = null!;
        Nombre = null!;
    }

    private UnidadMedida(Guid id, Guid grupoId, DateTimeOffset ahora)
        : base(id, grupoId)
    {
        Codigo = null!;
        Nombre = null!;
        Activa = true;
        CreadoEn = ahora;
        ActualizadoEn = ahora;
    }

    /// <summary>Código corto, el que sale en los documentos. Único en el grupo sin distinguir mayúsculas.</summary>
    public string Codigo { get; private set; }

    public string Nombre { get; private set; }

    /// <summary>Nombre en plural («Cajas»). Null = no se indica.</summary>
    public string? Plural { get; private set; }

    /// <summary>Otras formas de escribirla, separadas por comas («uds, unid, pza»): al importar o al teclear se reconocen.</summary>
    public string? Sinonimos { get; private set; }

    /// <summary>Código internacional (UN/ECE, Recomendación 20 para medidas y 21 —con la X delante— para envases).</summary>
    public string? CodigoEdi { get; private set; }

    /// <summary>Es un palé, se llame como se llame.</summary>
    public bool EsPale => CodigoEdi == "XPX";

    public MagnitudUnidad Magnitud { get; private set; }

    /// <summary>
    /// A cuántas unidades de referencia de su magnitud equivale (1 t = 1000 kg; 1 docena = 12 unidades). Null = no
    /// tiene equivalencia fija: lo que contiene una caja se dice en cada artículo.
    /// </summary>
    public decimal? Equivalencia { get; private set; }

    /// <summary>Decimales con los que se cuenta: 0 en las piezas y los envases, 3 en los kilos.</summary>
    public int Decimales { get; private set; }

    /// <summary>Código que tiene en la lista estándar (aunque aquí se le haya cambiado). Null = unidad propia.</summary>
    public string? CodigoEstandar { get; private set; }

    /// <summary>De la lista estándar: no se elimina (se da de baja) y se puede volver a sus datos de origen.</summary>
    public bool Estandar => CodigoEstandar is not null;

    /// <summary>De la lista, con algún dato distinto del de origen (sin contar las otras formas de escribirla).</summary>
    public bool CambiadaRespectoDeLaLista => ListaEstandar.FirstOrDefault(u => u.Codigo == CodigoEstandar) is { } origen
        && (Codigo, Nombre, Plural, CodigoEdi, Magnitud, Equivalencia, Decimales)
            != (origen.Codigo, origen.Nombre, origen.Plural, origen.CodigoEdi, origen.Magnitud, origen.Equivalencia, origen.Decimales);

    /// <summary>De baja no se ofrece para nuevos artículos; los que ya la usan la conservan.</summary>
    public bool Activa { get; private set; }

    public DateTimeOffset CreadoEn { get; private set; }

    public DateTimeOffset ActualizadoEn { get; private set; }

    public static Resultado<UnidadMedida> Crear(Guid grupoId, DatosUnidadMedida datos, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        var unidad = new UnidadMedida(Guid.NewGuid(), grupoId, reloj.AhoraUtc);
        var r = unidad.Actualizar(datos, reloj);
        return r.EsFallo ? Resultado.Fallo<UnidadMedida>(r.Error) : Resultado.Ok(unidad);
    }

    /// <summary>Unidad de la lista estándar.</summary>
    public static UnidadMedida CrearEstandar(Guid grupoId, DatosUnidadMedida datos, IReloj reloj)
    {
        var unidad = Crear(grupoId, datos, reloj).Valor;
        unidad.CodigoEstandar = datos.Codigo;
        return unidad;
    }

    public Resultado Actualizar(DatosUnidadMedida datos, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(datos);
        ArgumentNullException.ThrowIfNull(reloj);

        var codigo = Limpio(datos.Codigo);
        var nombre = Limpio(datos.Nombre);
        var plural = Limpio(datos.Plural);
        var edi = Limpio(datos.CodigoEdi)?.ToUpperInvariant();
        if (codigo is null)
        {
            return Fallo("unidad.codigo_vacio", "El código de la unidad es obligatorio.");
        }

        if (codigo.Length > LongitudMaximaCodigo)
        {
            return Fallo("unidad.codigo_largo", $"El código de la unidad tiene como mucho {LongitudMaximaCodigo} caracteres.");
        }

        if (codigo.Any(c => char.IsControl(c) || c is ',' or ';'))
        {
            return Fallo("unidad.codigo_invalido", "El código de la unidad no puede llevar comas, puntos y comas ni saltos de línea.");
        }

        if (nombre is null)
        {
            return Fallo("unidad.nombre_vacio", "El nombre de la unidad es obligatorio.");
        }

        if (nombre.Length > LongitudMaximaNombre || plural is { Length: > LongitudMaximaNombre })
        {
            return Fallo("unidad.nombre_largo", $"El nombre y el plural tienen como mucho {LongitudMaximaNombre} caracteres.");
        }

        var sinonimos = NormalizarSinonimos(datos.Sinonimos, codigo);
        if (sinonimos is { Length: > LongitudMaximaSinonimos })
        {
            return Fallo("unidad.sinonimos_largos", $"Las otras formas de escribirla ocupan como mucho {LongitudMaximaSinonimos} caracteres.");
        }

        if (edi is not null && (edi.Length is < 2 or > LongitudMaximaCodigoEdi || !edi.All(char.IsAsciiLetterOrDigit)))
        {
            return Fallo("unidad.edi_invalido", "El código EDI (UN/ECE) tiene 2 o 3 letras o cifras: C62, KGM, XBX.");
        }

        if (!Enum.IsDefined(datos.Magnitud))
        {
            return Fallo("unidad.magnitud_invalida", "La magnitud de la unidad no es válida.");
        }

        if (datos.Equivalencia is <= 0m)
        {
            return Fallo("unidad.equivalencia_invalida", "La equivalencia tiene que ser mayor que cero.");
        }

        if (datos.Decimales is < 0 or > DecimalesMaximos)
        {
            return Fallo("unidad.decimales_invalidos", $"Los decimales van de 0 a {DecimalesMaximos}.");
        }

        Codigo = codigo;
        Nombre = nombre;
        Plural = plural;
        Sinonimos = sinonimos;
        CodigoEdi = edi;
        Magnitud = datos.Magnitud;
        // Un envase no equivale a nada fijo: depende del artículo.
        Equivalencia = datos.Magnitud is MagnitudUnidad.Envase or MagnitudUnidad.Otra ? null
            : datos.Equivalencia is { } e ? Math.Round(e, 6, MidpointRounding.AwayFromZero) : null;
        Decimales = datos.Decimales;
        ActualizadoEn = reloj.AhoraUtc;
        return Resultado.Ok();
    }

    /// <summary>Vuelve a los datos de la lista estándar, conservando las otras formas de escribirla que se le hayan añadido.</summary>
    public Resultado Restablecer(IReloj reloj)
    {
        var origen = ListaEstandar.FirstOrDefault(u => u.Codigo == CodigoEstandar);
        if (origen is null)
        {
            return Resultado.Fallo(Error.Conflicto("unidad.no_estandar", $"«{Codigo}» es una unidad propia: no tiene datos de origen a los que volver."));
        }

        var propios = Sinonimos;
        var r = Actualizar(origen, reloj);
        foreach (var s in PartirSinonimos(propios))
        {
            AgregarSinonimo(s, reloj);
        }

        return r;
    }

    public void CambiarEstado(bool activa, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        Activa = activa;
        ActualizadoEn = reloj.AhoraUtc;
    }

    /// <summary>Añade una forma de escribirla (al unificar otra unidad con esta), si cabe y no la tiene ya.</summary>
    public void AgregarSinonimo(string texto, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        if (SeEscribe(texto))
        {
            return;
        }

        var juntos = NormalizarSinonimos(Sinonimos is null ? texto : $"{Sinonimos}, {texto}", Codigo);
        if (juntos is { Length: <= LongitudMaximaSinonimos })
        {
            Sinonimos = juntos;
            ActualizadoEn = reloj.AhoraUtc;
        }
    }

    /// <summary>¿Este texto es una forma de escribir la unidad? Mira el código, el nombre, el plural, las otras formas y el código EDI.</summary>
    public bool SeEscribe(string? texto)
    {
        var clave = Clave(texto);
        return clave.Length > 0 && Formas().Any(f => Clave(f) == clave);
    }

    /// <summary>Todas las formas de escribirla, la principal primero.</summary>
    public IEnumerable<string> Formas()
    {
        yield return Codigo;
        yield return Nombre;
        if (Plural is not null)
        {
            yield return Plural;
        }

        foreach (var s in PartirSinonimos(Sinonimos))
        {
            yield return s;
        }

        if (CodigoEdi is not null)
        {
            yield return CodigoEdi;
        }
    }

    /// <summary>
    /// Cuántas unidades de <paramref name="otra"/> hay en una de esta, si miden lo mismo y las dos tienen equivalencia
    /// (1 t → 1000 kg). Null si no se puede saber sin mirar el artículo.
    /// </summary>
    public decimal? Convertir(UnidadMedida otra)
    {
        ArgumentNullException.ThrowIfNull(otra);
        return Magnitud == otra.Magnitud && Equivalencia is { } esta && otra.Equivalencia is { } laOtra
            ? Math.Round(esta / laOtra, 6, MidpointRounding.AwayFromZero)
            : null;
    }

    /// <summary>
    /// Forma comparable de un texto de unidad: sin mayúsculas, acentos, espacios ni punto final, y con ² y ³ como 2 y 3.
    /// «Ud.», «UD» y «ud» son lo mismo; «m²» y «M2», también.
    /// </summary>
    public static string Clave(string? texto)
    {
        if (string.IsNullOrWhiteSpace(texto))
        {
            return "";
        }

        var sb = new StringBuilder(texto.Length);
        foreach (var c in TextoPlano.SinAcentos(texto.Trim().TrimEnd('.')))
        {
            if (!char.IsWhiteSpace(c))
            {
                sb.Append(c switch { '²' => '2', '³' => '3', _ => char.ToLowerInvariant(c) });
            }
        }

        return sb.ToString();
    }

    /// <summary>
    /// Lista estándar con la que empieza cada grupo. Los códigos EDI son los de las Recomendaciones 20 (medidas) y 21
    /// (envases, con la X delante) de UN/ECE, los que piden EDIFACT, Facturae/UBL y Peppol.
    /// </summary>
    public static IReadOnlyList<DatosUnidadMedida> ListaEstandar { get; } =
    [
        new("ud", "Unidad", "Unidades", "uds, un, unid, u, pieza, piezas, pza, pz", "C62", MagnitudUnidad.Unidades, 1m, 0),
        new("par", "Par", "Pares", null, "PR", MagnitudUnidad.Unidades, 2m, 0),
        new("doc", "Docena", "Docenas", "dna", "DZN", MagnitudUnidad.Unidades, 12m, 0),
        new("ciento", "Ciento", "Cientos", "cto", "CEN", MagnitudUnidad.Unidades, 100m, 0),
        new("millar", "Millar", "Millares", "mil", "MIL", MagnitudUnidad.Unidades, 1000m, 0),
        new("juego", "Juego", "Juegos", "set, kit", "SET", MagnitudUnidad.Unidades, null, 0),
        new("caja", "Caja", "Cajas", "cj, cjs, cja", "XBX", MagnitudUnidad.Envase, null, 0),
        new("paquete", "Paquete", "Paquetes", "paq, pack", "XPK", MagnitudUnidad.Envase, null, 0),
        new("bolsa", "Bolsa", "Bolsas", "bls", "XBG", MagnitudUnidad.Envase, null, 0),
        new("saco", "Saco", "Sacos", "sc", "XSA", MagnitudUnidad.Envase, null, 0),
        new("malla", "Malla", "Mallas", null, "XNT", MagnitudUnidad.Envase, null, 0),
        new("bandeja", "Bandeja", "Bandejas", "bdj", "XPU", MagnitudUnidad.Envase, null, 0),
        new("botella", "Botella", "Botellas", "bot", "XBO", MagnitudUnidad.Envase, null, 0),
        new("bote", "Bote o lata", "Botes", "lata, latas", "XCX", MagnitudUnidad.Envase, null, 0),
        new("tarro", "Tarro", "Tarros", null, "XJR", MagnitudUnidad.Envase, null, 0),
        new("garrafa", "Garrafa", "Garrafas", "grf", "X3H", MagnitudUnidad.Envase, null, 0),
        new("bidón", "Bidón", "Bidones", null, "XDR", MagnitudUnidad.Envase, null, 0),
        new("cubo", "Cubo", "Cubos", null, "XBJ", MagnitudUnidad.Envase, null, 0),
        new("rollo", "Rollo", "Rollos", "rl", "XRO", MagnitudUnidad.Envase, null, 0),
        new("manojo", "Manojo", "Manojos", "mjo", "XBH", MagnitudUnidad.Envase, null, 0),
        new("capa", "Capa de palé", "Capas", null, null, MagnitudUnidad.Envase, null, 0),
        new("palé", "Palé", "Palés", "palet, palets, pallet, pallets, plt", "XPX", MagnitudUnidad.Envase, null, 0),
        new("kg", "Kilogramo", "Kilogramos", "kgs, kilo, kilos, k", "KGM", MagnitudUnidad.Peso, 1m, 3),
        new("g", "Gramo", "Gramos", "gr, grs", "GRM", MagnitudUnidad.Peso, 0.001m, 0),
        new("t", "Tonelada", "Toneladas", "tn, tm, ton", "TNE", MagnitudUnidad.Peso, 1000m, 3),
        new("l", "Litro", "Litros", "lt, lts, ltr", "LTR", MagnitudUnidad.Volumen, 1m, 2),
        new("ml", "Mililitro", "Mililitros", "cc", "MLT", MagnitudUnidad.Volumen, 0.001m, 0),
        new("cl", "Centilitro", "Centilitros", null, "CLT", MagnitudUnidad.Volumen, 0.01m, 0),
        new("hl", "Hectolitro", "Hectolitros", null, "HLT", MagnitudUnidad.Volumen, 100m, 2),
        new("m3", "Metro cúbico", "Metros cúbicos", null, "MTQ", MagnitudUnidad.Volumen, 1000m, 3),
        new("m", "Metro", "Metros", "mt, mts", "MTR", MagnitudUnidad.Longitud, 1m, 2),
        new("cm", "Centímetro", "Centímetros", null, "CMT", MagnitudUnidad.Longitud, 0.01m, 1),
        new("mm", "Milímetro", "Milímetros", null, "MMT", MagnitudUnidad.Longitud, 0.001m, 0),
        new("km", "Kilómetro", "Kilómetros", "kms", "KMT", MagnitudUnidad.Longitud, 1000m, 2),
        new("m2", "Metro cuadrado", "Metros cuadrados", null, "MTK", MagnitudUnidad.Superficie, 1m, 2),
        new("ha", "Hectárea", "Hectáreas", "has", "HAR", MagnitudUnidad.Superficie, 10000m, 3),
        new("h", "Hora", "Horas", "hr, hrs", "HUR", MagnitudUnidad.Tiempo, 1m, 2),
        new("min", "Minuto", "Minutos", null, "MIN", MagnitudUnidad.Tiempo, 0.016667m, 0),
        new("día", "Día", "Días", null, "DAY", MagnitudUnidad.Tiempo, null, 1),
        new("semana", "Semana", "Semanas", "sem", "WEE", MagnitudUnidad.Tiempo, null, 0),
        new("mes", "Mes", "Meses", null, "MON", MagnitudUnidad.Tiempo, null, 0),
        new("año", "Año", "Años", null, "ANN", MagnitudUnidad.Tiempo, null, 0),
        new("kWh", "Kilovatio hora", "Kilovatios hora", null, "KWH", MagnitudUnidad.Otra, null, 2),
    ];

    /// <summary>
    /// Busca la unidad que corresponde a un texto: primero por código y después por nombre, plural, otras formas y código
    /// EDI. Devuelve null si ninguna se escribe así.
    /// </summary>
    public static UnidadMedida? Buscar(IEnumerable<UnidadMedida> unidades, string? texto)
    {
        ArgumentNullException.ThrowIfNull(unidades);
        var clave = Clave(texto);
        if (clave.Length == 0)
        {
            return null;
        }

        UnidadMedida? porForma = null;
        foreach (var u in unidades)
        {
            if (Clave(u.Codigo) == clave)
            {
                return u;
            }

            // A igualdad, una activa antes que una de baja.
            if (u.SeEscribe(texto) && (porForma is null || (!porForma.Activa && u.Activa)))
            {
                porForma = u;
            }
        }

        return porForma;
    }

    /// <summary>
    /// La cantidad redondeada hacia arriba a lo que se puede pedir en una unidad: 2,08 cajas son 3 cajas; 2,0834 kg, 2,084.
    /// La unidad que no está en la lista se cuenta con el máximo de decimales.
    /// </summary>
    public static decimal AlAlza(IEnumerable<UnidadMedida> unidades, string? unidad, decimal cantidad)
    {
        var escala = 1m;
        for (var i = Buscar(unidades, unidad)?.Decimales ?? DecimalesMaximos; i > 0; i--)
        {
            escala *= 10m;
        }

        // El factor se guarda con 6 decimales: 10 / 3,333333 son 3 y no 3,0000003, que subiría a 4.
        return Math.Ceiling(Math.Round(cantidad, 5, MidpointRounding.AwayFromZero) * escala) / escala;
    }

    /// <summary>
    /// La unidad como se lee detrás de una cantidad: «1 garrafa», «48 garrafas». Los símbolos y las abreviaturas no cambian
    /// («2 ud», «10 kg»), ni lo que no está en el maestro.
    /// </summary>
    public static string TrasCantidad(IEnumerable<UnidadMedida> unidades, string unidad, decimal cantidad)
    {
        ArgumentNullException.ThrowIfNull(unidad);
        return cantidad != 1m && Buscar(unidades, unidad) is { Plural: { } plural, Codigo.Length: > 2 } u && Clave(plural).StartsWith(Clave(u.Codigo), StringComparison.Ordinal)
            ? plural.ToLowerInvariant()
            : unidad;
    }

    private static string? NormalizarSinonimos(string? texto, string codigo)
    {
        var vistos = new HashSet<string>(StringComparer.Ordinal) { Clave(codigo) };
        var limpios = PartirSinonimos(texto).Where(s => vistos.Add(Clave(s))).ToList();
        return limpios.Count == 0 ? null : string.Join(", ", limpios);
    }

    private static string[] PartirSinonimos(string? texto) =>
        (texto ?? "").Split((char[])[',', ';', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    private static string? Limpio(string? texto) => string.IsNullOrWhiteSpace(texto) ? null : texto.Trim();

    private static Resultado Fallo(string codigo, string mensaje) => Resultado.Fallo(Error.Validacion(codigo, mensaje));
}
