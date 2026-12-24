using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Organizacion.Aplicacion.Puertos;
using AlxorCore.Organizacion.Dominio;

namespace AlxorCore.Organizacion.Aplicacion.Modelos;

/// <summary>Vista completa de una empresa.</summary>
/// <summary>
/// Vista de una forma de pago (modalidad: contado, aplazada…): su código, el medio con que se cobra o paga, para
/// qué se usa (cobros, pagos o ambos), los plazos (iguales o por tramos con porcentaje) y si van a fin de mes.
/// </summary>
public sealed record FormaPagoDto(Guid Id, string Nombre, bool GeneraVencimiento, int DiasVencimiento, bool RegistrarPagoAutomatico, bool Activo, int NumeroPlazos, int DiasEntrePlazos, int? DiaPagoFijo, string ResumenPlazos,
    string Codigo = "", MedioPago Medio = MedioPago.NoIndicado, UsoFormaPago Uso = UsoFormaPago.Ambos, bool FinDeMes = false, IReadOnlyList<TramoVencimiento>? Tramos = null)
{
    /// <summary>Etiqueta del medio («Recibo domiciliado», «Transferencia»…).</summary>
    public string MedioEtiqueta => MediosPago.Etiqueta(Medio);

    /// <summary>Su nombre en los otros idiomas de los documentos, por código de idioma.</summary>
    public IReadOnlyDictionary<string, string> NombreEnIdiomas { get; init; } = Traducciones.Ninguna;

    public static FormaPagoDto Desde(AlxorCore.Organizacion.Dominio.FormaPago f) =>
        new(f.Id, f.Nombre, f.GeneraVencimiento, f.DiasVencimiento, f.RegistrarPagoAutomatico, f.Activo, f.NumeroPlazos, f.DiasEntrePlazos, f.DiaPagoFijo, f.ResumenPlazos,
            f.Codigo, f.Medio, f.Uso, f.FinDeMes, f.Tramos) { NombreEnIdiomas = f.NombreEnIdiomas };
}

public sealed record EmpresaDto(
    Guid Id, string Nif, string RazonSocial, RegimenIva RegimenIva, string Moneda, string Pais,
    string? Iban, string? IdentificadorAcreedor, MetodoValoracion MetodoValoracion, ControlRiesgo ControlRiesgo,
    string Calle, string CodigoPostal, string Poblacion, string Provincia,
    string? Telefono, string? Web, string? EmailContacto, string? ColorPrincipal, string? TextoPie, byte[]? LogoPng,
    PlanSuscripcion Plan = PlanSuscripcion.Autonomo, bool ExigirDobleFactor = false, Guid GrupoId = default,
    ModalidadFacturacion ModalidadFacturacion = ModalidadFacturacion.NoVerifactu,
    bool RiesgoIncluyeServidoSinFacturar = true, bool RiesgoIncluyePedidosSinServir = true)
{
    /// <summary>Zona horaria con la que trabaja (nombre IANA), la de su domicilio: las pantallas calculan con ella el día de hoy.</summary>
    public string Zona => ZonaHoraria.De(Pais, CodigoPostal).Nombre;

    public static EmpresaDto Desde(Empresa empresa) =>
        new(empresa.Id, empresa.Nif.Valor, empresa.RazonSocial, empresa.RegimenIva, empresa.Moneda, empresa.Pais,
            empresa.Iban, empresa.IdentificadorAcreedor, empresa.MetodoValoracion, empresa.ControlRiesgo,
            empresa.Direccion.Calle, empresa.Direccion.CodigoPostal, empresa.Direccion.Poblacion, empresa.Direccion.Provincia,
            empresa.Telefono, empresa.Web, empresa.EmailContacto, empresa.ColorPrincipal, empresa.TextoPie, empresa.LogoPng,
            empresa.Plan, empresa.ExigirDobleFactor, empresa.GrupoId, empresa.ModalidadFacturacion,
            empresa.RiesgoIncluyeServidoSinFacturar, empresa.RiesgoIncluyePedidosSinServir);
}

/// <summary>Resumen de una empresa a la que pertenece un usuario, con su rol.</summary>
public sealed record EmpresaResumen(Guid Id, string Nif, string RazonSocial, string RolCodigo);

/// <summary>Una serie y por dónde va este año.</summary>
/// <param name="Ejercicio">El año en curso.</param>
/// <param name="SiguienteNumero">El que llevará el próximo documento con fecha de este año.</param>
public sealed record SerieDto(Guid Id, TipoDocumento TipoDocumento, int Ejercicio, string Prefijo, long SiguienteNumero)
{
    public string Nombre { get; init; } = string.Empty;

    /// <summary>El próximo número, entero: «FA2026/000012».</summary>
    public string Siguiente { get; init; } = string.Empty;

    public bool ReiniciaCadaAnio { get; init; }

    /// <summary>Si se puede elegir al hacer un documento.</summary>
    public bool SeElige { get; init; }

    public bool Activa { get; init; }

    /// <summary>Si es la de la empresa para esos documentos, cuando nadie tiene otra.</summary>
    public bool General { get; init; }

    public IReadOnlyList<InicioSerie> Inicios { get; init; } = [];

    /// <summary>Los que lleva este año.</summary>
    public int Documentos { get; init; }

    /// <summary>La fecha del último de este año.</summary>
    public DateOnly? UltimaFecha { get; init; }

    /// <summary>Los números de este año que no lleva ningún documento.</summary>
    public long Faltan { get; init; }

    /// <summary>Si ha numerado algo, cualquier año.</summary>
    public bool Numerada { get; init; }

    /// <summary>A cuántos clientes, proveedores y centros se les numera con ella.</summary>
    public int Asignaciones { get; init; }
}

/// <summary>La ficha de una serie: lo suyo y quién la usa.</summary>
/// <param name="Asignadas">Los clientes, proveedores y centros que numeran con ella.</param>
/// <param name="Usos">Las cajas y las facturas periódicas que la tienen puesta.</param>
public sealed record FichaSerieDto(SerieDto Serie, IReadOnlyList<AsignacionSerieDto> Asignadas, IReadOnlyList<UsoDeSerie> Usos);

/// <summary>Los números de una serie un año, repasados.</summary>
/// <param name="PrimerNumero">Por cuál se dijo que empezaba. Null si empieza por donde le toca.</param>
/// <param name="Huecos">Los números que faltan, hasta <see cref="MaximoDeLista"/>.</param>
/// <param name="Faltan">Cuántos números faltan en total.</param>
/// <param name="Repetidos">Los que llevan dos documentos o más.</param>
/// <param name="Desordenados">Los que llevan una fecha anterior a la de un número más bajo.</param>
public sealed record EjercicioDeSerie(int Ejercicio, long? PrimerNumero, string Primero, string Ultimo, int Documentos, DateOnly PrimeraFecha, DateOnly UltimaFecha,
    IReadOnlyList<HuecoDeSerie> Huecos, long Faltan, IReadOnlyList<string> Repetidos, IReadOnlyList<FechaDesordenada> Desordenados, int TotalDesordenados)
{
    public const int MaximoDeLista = 50;
}

/// <summary>Números seguidos que no lleva ningún documento.</summary>
/// <param name="Hasta">Igual que <paramref name="Desde"/> si solo falta uno.</param>
public sealed record HuecoDeSerie(string Desde, string Hasta, long Cuantos);

/// <summary>Un documento con una fecha anterior a la de otro que tiene un número más bajo.</summary>
public sealed record FechaDesordenada(string Numero, DateOnly Fecha, string Anterior, DateOnly FechaAnterior);

/// <summary>De quién es una serie: la empresa, un cliente, un proveedor o un centro.</summary>
public sealed record AsignacionSerieDto(Guid Id, TipoDocumento TipoDocumento, AmbitoSerie Ambito, Guid? TerceroId, string Prefijo)
{
    /// <summary>El nombre del cliente, el proveedor o el centro.</summary>
    public string? Nombre { get; init; }

    public static AsignacionSerieDto Desde(AsignacionSerie a) =>
        new(a.Id, a.TipoDocumento, a.Ambito, a.TerceroId == Guid.Empty ? null : a.TerceroId, a.Prefijo);
}

/// <summary>Resultado de seleccionar una empresa: un token con el alcance de esa empresa.</summary>
public sealed record ResultadoSeleccionEmpresa(
    string Token,
    DateTimeOffset ExpiraEn,
    Guid EmpresaId,
    string RolCodigo,
    IReadOnlyCollection<string> Permisos);
