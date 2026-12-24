namespace AlxorCore.Informes.Aplicacion;

/// <summary>
/// Genera el fichero telemático del <b>modelo 349</b> (declaración recapitulativa de operaciones
/// intracomunitarias) según el diseño de registro de la AEAT (Orden HAC/174/2020 y siguientes):
/// registros de 500 posiciones, ISO-8859-1, un registro de declarante (tipo 1, con el periodo y los
/// totales) seguido de un registro por operador intracomunitario y clave (tipo 2) y de otro por cada
/// operador, clave y periodo anterior que se corrige (también de tipo 2, con otras posiciones).
///
/// <para>Un operador con base negativa que no dice qué corrige se devuelve aparte en
/// <see cref="Modelo349Dto.Negativos"/> y no entra en el fichero. Valida el
/// fichero con el servicio de predeclaración de la AEAT antes de presentarlo.</para>
/// </summary>
public static class FicheroModelo349
{
    public const string Modelo = "349";

    // Cabecera común.
    private const int PosTipoRegistro = 1;
    private const int ModeloDesde = 2, ModeloHasta = 4;
    private const int EjercicioDesde = 5, EjercicioHasta = 8;
    private const int NifDeclaranteDesde = 9, NifDeclaranteHasta = 17;

    // Tipo 1 (declarante). 59-135: bloque de presentación común (RegistroAeat.DatosPresentacion).
    private const int RazonSocialDesde = 18, RazonSocialHasta = 57;
    private const int PosTipoSoporte = 58;
    private const int PeriodoDesde = 136, PeriodoHasta = 137;                         // «1T».."4T"
    private const int NumeroOperadoresDesde = 138, NumeroOperadoresHasta = 146;
    private const int ImporteOperacionesDesde = 147, ImporteOperacionesHasta = 161;   // 13 enteros + 2 decimales, sin signo
    private const int NumeroRectificacionesDesde = 162, NumeroRectificacionesHasta = 170;
    private const int ImporteRectificacionesDesde = 171, ImporteRectificacionesHasta = 185;

    // Tipo 2 (operador intracomunitario). 18-75 en blanco.
    private const int NifOperadorDesde = 76, NifOperadorHasta = 92;                   // país (2) + número (15)
    private const int NombreDesde = 93, NombreHasta = 132;
    private const int PosClave = 133;
    private const int BaseDesde = 134, BaseHasta = 146;                               // 11 enteros + 2 decimales, sin signo

    // Tipo 2 de rectificación: 134-146 en blanco.
    private const int EjercicioRectificadoDesde = 147, EjercicioRectificadoHasta = 150;
    private const int PeriodoRectificadoDesde = 151, PeriodoRectificadoHasta = 152;   // «1T».."4T"
    private const int BaseRectificadaDesde = 153, BaseRectificadaHasta = 165;         // 11 enteros + 2 decimales, sin signo
    private const int BaseAnteriorDesde = 166, BaseAnteriorHasta = 178;

    public static byte[] Generar(DeclaranteAeat declarante, Modelo349Dto modelo, PresentacionAeat? presentacion = null)
    {
        ArgumentNullException.ThrowIfNull(declarante);
        ArgumentNullException.ThrowIfNull(modelo);

        var datos = presentacion ?? new PresentacionAeat(PresentacionAeat.JustificantePorDefecto(Modelo, modelo.Anio, modelo.Trimestre));
        var registros = new List<RegistroAeat> { Cabecera(declarante, modelo, datos) };
        registros.AddRange(modelo.Operadores.Select(o => Operador(declarante, modelo.Anio, o)));
        registros.AddRange((modelo.Rectificaciones ?? []).Select(r => Rectificacion(declarante, modelo.Anio, r)));
        return RegistroAeat.AFichero(registros);
    }

    private static RegistroAeat Cabecera(DeclaranteAeat declarante, Modelo349Dto modelo, PresentacionAeat presentacion)
    {
        var rectificaciones = modelo.Rectificaciones ?? [];
        return new RegistroAeat()
            .Car(PosTipoRegistro, '1')
            .Alfa(ModeloDesde, ModeloHasta, Modelo)
            .Num(EjercicioDesde, EjercicioHasta, modelo.Anio)
            .Alfa(NifDeclaranteDesde, NifDeclaranteHasta, IdentificadorAeat.Nif(declarante.Nif))
            .Alfa(RazonSocialDesde, RazonSocialHasta, declarante.RazonSocial)
            .Car(PosTipoSoporte, 'T')
            .DatosPresentacion(declarante, presentacion)
            .Alfa(PeriodoDesde, PeriodoHasta, modelo.Periodo)
            .Num(NumeroOperadoresDesde, NumeroOperadoresHasta, modelo.Operadores.Count)
            .Num(ImporteOperacionesDesde, ImporteOperacionesHasta, Centimos(modelo.BaseTotal))
            .Num(NumeroRectificacionesDesde, NumeroRectificacionesHasta, rectificaciones.Count)
            .Num(ImporteRectificacionesDesde, ImporteRectificacionesHasta, Centimos(rectificaciones.Sum(r => r.BaseRectificada)));
    }

    private static RegistroAeat Operador(DeclaranteAeat declarante, int anio, Modelo349OperadorDto o) =>
        Registro(declarante, anio, o.NifIva, o.Nombre, o.Clave).Num(BaseDesde, BaseHasta, Centimos(o.BaseImponible));

    private static RegistroAeat Rectificacion(DeclaranteAeat declarante, int anio, Modelo349RectificacionDto r) =>
        Registro(declarante, anio, r.NifIva, r.Nombre, r.Clave)
            .Num(EjercicioRectificadoDesde, EjercicioRectificadoHasta, r.Ejercicio)
            .Alfa(PeriodoRectificadoDesde, PeriodoRectificadoHasta, r.Periodo)
            .Num(BaseRectificadaDesde, BaseRectificadaHasta, Centimos(r.BaseRectificada))
            .Num(BaseAnteriorDesde, BaseAnteriorHasta, Centimos(r.BaseAnterior));

    private static RegistroAeat Registro(DeclaranteAeat declarante, int anio, string nifIva, string nombre, string clave) =>
        new RegistroAeat()
            .Car(PosTipoRegistro, '2')
            .Alfa(ModeloDesde, ModeloHasta, Modelo)
            .Num(EjercicioDesde, EjercicioHasta, anio)
            .Alfa(NifDeclaranteDesde, NifDeclaranteHasta, IdentificadorAeat.Nif(declarante.Nif))
            .Alfa(NifOperadorDesde, NifOperadorHasta, nifIva)
            .Alfa(NombreDesde, NombreHasta, nombre)
            .Alfa(PosClave, PosClave, clave);

    private static long Centimos(decimal importe) =>
        (long)Math.Round(Math.Abs(importe) * 100m, MidpointRounding.AwayFromZero);
}
