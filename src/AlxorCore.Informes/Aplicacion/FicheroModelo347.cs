namespace AlxorCore.Informes.Aplicacion;

/// <summary>
/// Genera el fichero telemático del <b>modelo 347</b> (declaración anual de operaciones con terceros)
/// según el diseño de registro de la AEAT (Orden EHA/3012/2008 y sus modificaciones, hasta la
/// Orden HAC/1431/2025): registros de 500 posiciones, ISO-8859-1, un registro de declarante (tipo 1)
/// seguido de un registro por declarado y clave de operación (tipo 2).
///
/// <para>Los campos que el sistema todavía no informa (inmuebles, arrendamiento de locales, cobros en
/// metálico, criterio de caja, inversión del sujeto pasivo, depósito distinto del aduanero, BDNS)
/// van a ceros si son numéricos y en blanco si son marcas, como exige el diseño. Valida el fichero con
/// el servicio de predeclaración de la AEAT antes de presentarlo.</para>
/// </summary>
public static class FicheroModelo347
{
    public const string Modelo = "347";

    // Cabecera común (tipos 1 y 2 comparten 1..17).
    private const int PosTipoRegistro = 1;
    private const int ModeloDesde = 2, ModeloHasta = 4;
    private const int EjercicioDesde = 5, EjercicioHasta = 8;
    private const int NifDeclaranteDesde = 9, NifDeclaranteHasta = 17;

    // Tipo 1 (declarante). 59-135: bloque de presentación común (RegistroAeat.DatosPresentacion).
    private const int RazonSocialDesde = 18, RazonSocialHasta = 57;
    private const int PosTipoSoporte = 58;
    private const int NumeroDeclaradosDesde = 136, NumeroDeclaradosHasta = 144;
    private const int SignoImporteTotal = 145, ImporteTotalDesde = 146, ImporteTotalHasta = 160;
    private const int NumeroInmueblesDesde = 161, NumeroInmueblesHasta = 169;
    private const int SignoArrendamientos = 170, ArrendamientosDesde = 171, ArrendamientosHasta = 185;

    // Tipo 2 (declarado).
    private const int NifDeclaradoDesde = 18, NifDeclaradoHasta = 26;
    private const int NombreDeclaradoDesde = 36, NombreDeclaradoHasta = 75;
    private const int PosTipoHoja = 76;
    private const int ProvinciaDesde = 77, ProvinciaHasta = 78;
    private const int PosClaveOperacion = 82;
    private const int SignoImporteAnual = 83, ImporteAnualDesde = 84, ImporteAnualHasta = 98;
    private const int MetalicoDesde = 101, MetalicoHasta = 115;
    private const int SignoInmueblesAnual = 116, InmueblesAnualDesde = 117, InmueblesAnualHasta = 131;
    private const int EjercicioMetalicoDesde = 132, EjercicioMetalicoHasta = 135;

    /// <summary>
    /// Desglose trimestral: por cada trimestre, «signo + importe (13+2)» de las operaciones y a
    /// continuación «signo + importe» de las transmisiones de inmuebles sujetas a IVA. Empieza en la 136.
    /// </summary>
    private const int PrimerTrimestre = 136, LongitudBloqueTrimestre = 32;

    private const int SignoCriterioCaja = 284, CriterioCajaDesde = 285, CriterioCajaHasta = 299;
    private const int BdnsDesde = 300, BdnsHasta = 305;

    public static byte[] Generar(
        DeclaranteAeat declarante, int anio, IReadOnlyList<Modelo347LineaDto> lineas, PresentacionAeat? presentacion = null)
    {
        ArgumentNullException.ThrowIfNull(declarante);
        ArgumentNullException.ThrowIfNull(lineas);

        var datos = presentacion ?? new PresentacionAeat(PresentacionAeat.JustificantePorDefecto(Modelo, anio, 0));
        var registros = new List<RegistroAeat> { Cabecera(declarante, anio, lineas, datos) };
        registros.AddRange(lineas.Select(l => Declarado(declarante, anio, l)));
        return RegistroAeat.AFichero(registros);
    }

    private static RegistroAeat Cabecera(
        DeclaranteAeat declarante, int anio, IReadOnlyList<Modelo347LineaDto> lineas, PresentacionAeat presentacion)
    {
        var total = lineas.Sum(l => l.ImporteAnual);
        return new RegistroAeat()
            .Car(PosTipoRegistro, '1')
            .Alfa(ModeloDesde, ModeloHasta, Modelo)
            .Num(EjercicioDesde, EjercicioHasta, anio)
            .Alfa(NifDeclaranteDesde, NifDeclaranteHasta, IdentificadorAeat.Nif(declarante.Nif))
            .Alfa(RazonSocialDesde, RazonSocialHasta, declarante.RazonSocial)
            .Car(PosTipoSoporte, 'T')
            .DatosPresentacion(declarante, presentacion)
            .Num(NumeroDeclaradosDesde, NumeroDeclaradosHasta, lineas.Count)
            .Importe(SignoImporteTotal, ImporteTotalDesde, ImporteTotalHasta, total)
            .Ceros(NumeroInmueblesDesde, NumeroInmueblesHasta)
            .Importe(SignoArrendamientos, ArrendamientosDesde, ArrendamientosHasta, 0m);
    }

    private static RegistroAeat Declarado(DeclaranteAeat declarante, int anio, Modelo347LineaDto l)
    {
        var registro = new RegistroAeat()
            .Car(PosTipoRegistro, '2')
            .Alfa(ModeloDesde, ModeloHasta, Modelo)
            .Num(EjercicioDesde, EjercicioHasta, anio)
            .Alfa(NifDeclaranteDesde, NifDeclaranteHasta, IdentificadorAeat.Nif(declarante.Nif))
            .Alfa(NifDeclaradoDesde, NifDeclaradoHasta, IdentificadorAeat.Nif(l.Nif))
            .Alfa(NombreDeclaradoDesde, NombreDeclaradoHasta, l.Nombre)
            .Car(PosTipoHoja, 'D')
            .Alfa(ProvinciaDesde, ProvinciaHasta, l.CodigoProvincia)
            .Alfa(PosClaveOperacion, PosClaveOperacion, l.ClaveOperacion)
            .Importe(SignoImporteAnual, ImporteAnualDesde, ImporteAnualHasta, l.ImporteAnual)
            .Ceros(MetalicoDesde, MetalicoHasta)
            .Importe(SignoInmueblesAnual, InmueblesAnualDesde, InmueblesAnualHasta, 0m)
            .Ceros(EjercicioMetalicoDesde, EjercicioMetalicoHasta)
            .Importe(SignoCriterioCaja, CriterioCajaDesde, CriterioCajaHasta, 0m)
            .Ceros(BdnsDesde, BdnsHasta);

        var trimestres = new[] { l.T1, l.T2, l.T3, l.T4 };
        for (var t = 0; t < trimestres.Length; t++)
        {
            var signo = PrimerTrimestre + (t * LongitudBloqueTrimestre);
            registro
                .Importe(signo, signo + 1, signo + 15, trimestres[t])       // operaciones del trimestre
                .Importe(signo + 16, signo + 17, signo + 31, 0m);           // transmisiones de inmuebles del trimestre
        }

        return registro;
    }
}
