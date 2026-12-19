namespace AlxorCore.Informes.Aplicacion;

/// <summary>
/// Genera el fichero telemático del <b>modelo 190</b> (resumen anual de retenciones de IRPF) según el
/// diseño de registro de la AEAT: registros de 500 posiciones, ISO-8859-1, un registro de declarante
/// (tipo 1) seguido de un registro por perceptor (tipo 2).
///
/// <para>El tipo 1 lleva el bloque de presentación (teléfono, persona de contacto, nº de justificante y
/// sustitutiva) y los totales: percepciones con signo (145-160) y retenciones sin signo (161-175). El
/// tipo 2 rellena hasta la posición 152 (especie, ingresos a cuenta, ejercicio de devengo y Ceuta o
/// Melilla a cero); los datos adicionales de las claves A, B, C y E (153 en adelante) no se generan
/// porque el sistema solo declara retenciones de proveedores (claves G, H, F…). Valida el fichero con
/// el <b>servicio de predeclaración de la AEAT</b> antes de presentarlo.</para>
/// </summary>
public static class FicheroModelo190
{
    // --- Posiciones del registro (1-indexadas, inclusivas). Diseño estándar de informativas. ---
    // Cabecera común (tipo 1 y tipo 2 comparten 1..17).
    private const int PosTipoRegistro = 1;
    private const int ModeloDesde = 2, ModeloHasta = 4;
    private const int EjercicioDesde = 5, EjercicioHasta = 8;
    private const int NifDeclaranteDesde = 9, NifDeclaranteHasta = 17;

    public const string Modelo = "190";

    // Tipo 1 (declarante / resumen). 59-135: bloque de presentación común (RegistroAeat.DatosPresentacion).
    private const int RazonSocialDesde = 18, RazonSocialHasta = 57;
    private const int PosTipoSoporte = 58;
    private const int NumeroPercepcionesDesde = 136, NumeroPercepcionesHasta = 144;
    private const int SignoImportePercepciones = 145;
    private const int ImportePercepcionesDesde = 146, ImportePercepcionesHasta = 160; // 13 enteros + 2 decimales
    private const int ImporteRetencionesDesde = 161, ImporteRetencionesHasta = 175;   // 13 enteros + 2 decimales, sin signo

    // Tipo 2 (perceptor).
    private const int NifPerceptorDesde = 18, NifPerceptorHasta = 26;
    private const int NombrePerceptorDesde = 36, NombrePerceptorHasta = 75;
    private const int ProvinciaDesde = 76, ProvinciaHasta = 77;
    private const int PosClave = 78;
    private const int SubclaveDesde = 79, SubclaveHasta = 80;
    private const int SignoPercepcionIntegra = 81;
    private const int PercepcionIntegraDesde = 82, PercepcionIntegraHasta = 94;       // 11 enteros + 2 decimales
    private const int RetencionesDesde = 95, RetencionesHasta = 107;                  // 11 enteros + 2 decimales
    private const int SignoEspecie = 108, EspecieDesde = 109, EspecieHasta = 121;     // percepciones en especie
    private const int IngresosCuentaDesde = 122, IngresosCuentaHasta = 134;           // ingresos a cuenta efectuados
    private const int IngresosRepercutidosDesde = 135, IngresosRepercutidosHasta = 147;
    private const int EjercicioDevengoDesde = 148, EjercicioDevengoHasta = 151;       // solo atrasos; si no, ceros
    private const int PosCeutaMelilla = 152;                                         // 0 = no

    private const string SubclaveGeneral = "01";

    public static byte[] Generar(DeclaranteAeat declarante, Modelo190Dto modelo, PresentacionAeat? presentacion = null)
    {
        ArgumentNullException.ThrowIfNull(declarante);
        ArgumentNullException.ThrowIfNull(modelo);

        var datos = presentacion ?? new PresentacionAeat(PresentacionAeat.JustificantePorDefecto(Modelo, modelo.Anio, 0));
        var registros = new List<RegistroAeat> { Cabecera(declarante, modelo, datos) };
        registros.AddRange(modelo.Perceptores.Select(p => Perceptor(declarante, modelo.Anio, p)));
        return RegistroAeat.AFichero(registros);
    }

    private static RegistroAeat Cabecera(DeclaranteAeat declarante, Modelo190Dto modelo, PresentacionAeat presentacion)
    {
        // El resumen solo cuenta los perceptores incluibles (con NIF).
        var percepciones = modelo.Perceptores.Sum(p => p.BasePercepciones);
        var retenciones = modelo.Perceptores.Sum(p => p.Retenciones);

        return new RegistroAeat()
            .Car(PosTipoRegistro, '1')
            .Alfa(ModeloDesde, ModeloHasta, Modelo)
            .Num(EjercicioDesde, EjercicioHasta, modelo.Anio)
            .Alfa(NifDeclaranteDesde, NifDeclaranteHasta, IdentificadorAeat.Nif(declarante.Nif))
            .Alfa(RazonSocialDesde, RazonSocialHasta, declarante.RazonSocial)
            .Car(PosTipoSoporte, 'T')
            .DatosPresentacion(declarante, presentacion)
            .Num(NumeroPercepcionesDesde, NumeroPercepcionesHasta, modelo.Perceptores.Count)
            .Importe(SignoImportePercepciones, ImportePercepcionesDesde, ImportePercepcionesHasta, percepciones)
            .Num(ImporteRetencionesDesde, ImporteRetencionesHasta, Centimos(retenciones));
    }

    private static RegistroAeat Perceptor(DeclaranteAeat declarante, int anio, PerceptorRetencionDto p)
    {
        return new RegistroAeat()
            .Car(PosTipoRegistro, '2')
            .Alfa(ModeloDesde, ModeloHasta, Modelo)
            .Num(EjercicioDesde, EjercicioHasta, anio)
            .Alfa(NifDeclaranteDesde, NifDeclaranteHasta, IdentificadorAeat.Nif(declarante.Nif))
            .Alfa(NifPerceptorDesde, NifPerceptorHasta, IdentificadorAeat.Nif(p.Nif))
            .Alfa(NombrePerceptorDesde, NombrePerceptorHasta, p.Nombre)
            .Alfa(ProvinciaDesde, ProvinciaHasta, ProvinciasAeat.Codigo(p.Provincia))
            .Alfa(PosClave, PosClave, p.Clave)
            .Alfa(SubclaveDesde, SubclaveHasta, string.IsNullOrWhiteSpace(p.Subclave) ? SubclaveGeneral : p.Subclave)
            .Importe(SignoPercepcionIntegra, PercepcionIntegraDesde, PercepcionIntegraHasta, p.BasePercepciones)
            .Num(RetencionesDesde, RetencionesHasta, Centimos(p.Retenciones))
            .Importe(SignoEspecie, EspecieDesde, EspecieHasta, 0m)
            .Ceros(IngresosCuentaDesde, IngresosCuentaHasta)
            .Ceros(IngresosRepercutidosDesde, IngresosRepercutidosHasta)
            .Ceros(EjercicioDevengoDesde, EjercicioDevengoHasta)
            .Car(PosCeutaMelilla, '0');
    }

    private static long Centimos(decimal importe) =>
        (long)Math.Round(Math.Abs(importe) * 100m, MidpointRounding.AwayFromZero);
}
