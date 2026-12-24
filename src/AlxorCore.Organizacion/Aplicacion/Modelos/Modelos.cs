using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Tiempo;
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

/// <summary>Vista de una serie de numeración.</summary>
public sealed record SerieDto(Guid Id, TipoDocumento TipoDocumento, int Ejercicio, string Prefijo, long SiguienteNumero)
{
    public static SerieDto Desde(SerieNumeracion serie) =>
        new(serie.Id, serie.TipoDocumento, serie.Ejercicio, serie.Prefijo, serie.SiguienteNumero);
}

/// <summary>Vista de una asignación de serie (empresa/cliente/proveedor por tipo de documento).</summary>
public sealed record AsignacionSerieDto(Guid Id, TipoDocumento TipoDocumento, AmbitoSerie Ambito, Guid? TerceroId, string Prefijo)
{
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
