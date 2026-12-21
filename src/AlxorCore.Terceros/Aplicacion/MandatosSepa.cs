using System.Globalization;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Multiempresa;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Terceros.Dominio;

namespace AlxorCore.Terceros.Aplicacion;

// ---- DTOs ----

/// <summary>Lo que el banco tiene que saber del cambio de un mandato ya presentado (modificación del mandato).</summary>
/// <param name="ReferenciaAnterior">Referencia con la que se presentó antes, si ha cambiado (OrgnlMndtId).</param>
/// <param name="IbanAnterior">Cuenta en la que se cargaba antes, si ha cambiado dentro del mismo banco (OrgnlDbtrAcct).</param>
/// <param name="OtraEntidad">La cuenta nueva es de otro banco (SMNDA): el adeudo va como primero (FRST).</param>
public sealed record ModificacionMandato(string? ReferenciaAnterior, string? IbanAnterior, bool OtraEntidad);

/// <summary>
/// Un mandato SEPA con su cuenta y su uso en las remesas. <see cref="Estado"/>, <see cref="Aviso"/> y
/// <see cref="SiguienteSecuencia"/> están calculados para hoy; para otra fecha de cargo, <see cref="EstadoEn"/>.
/// </summary>
public sealed record MandatoSepaDto(
    Guid Id,
    Guid SujetoId,
    string Referencia,
    EsquemaMandato Esquema,
    TipoMandato Tipo,
    DateOnly? FechaFirma,
    Guid? CuentaId,
    string? Iban,
    string? IbanFormateado,
    string? Entidad,
    string? Bic,
    string? Titular,
    bool CuentaActiva,
    bool CuentaPredeterminada,
    DateOnly? FechaBaja,
    string? MotivoBaja,
    string? Notas,
    DateTimeOffset CreadoEn,
    int Adeudos,
    DateOnly? UltimoCargo,
    string? UltimaReferencia,
    string? UltimoIban,
    EstadoMandato Estado,
    string? Aviso,
    DateOnly? CaducaEl,
    string SiguienteSecuencia,
    ModificacionMandato? Modificacion)
{
    /// <summary>CORE o B2B, como va en el fichero.</summary>
    public string CodigoEsquema => MandatoSepa.Codigo(Esquema);

    /// <summary>¿Se ha presentado alguna vez al banco? Entonces no puede cambiar de esquema ni de tipo, ni eliminarse.</summary>
    public bool Presentado => UltimoCargo is not null;

    /// <summary>Su cuenta existe, está activa, tiene un IBAN válido y es de la zona SEPA.</summary>
    public bool CuentaUtilizable => Iban is not null && CuentaActiva && CuentaIban.EsValido(Iban) && CuentaIban.EsSepa(Iban);

    public UsoMandato UsoActual() => new(Adeudos, UltimoCargo, UltimaReferencia, UltimoIban);

    /// <summary>Situación para un cargo en <paramref name="fecha"/>.</summary>
    public EstadoMandato EstadoEn(DateOnly fecha) =>
        FechaBaja is not null ? EstadoMandato.Baja
        : !CuentaUtilizable ? EstadoMandato.SinCuenta
        : FechaFirma is null ? EstadoMandato.PendienteFirma
        : Tipo == TipoMandato.Unico && Adeudos > 0 ? EstadoMandato.Usado
        : CaducaEl is { } caduca && fecha > caduca ? EstadoMandato.Caducado
        : EstadoMandato.Vigente;

    /// <summary>Por qué no se puede usar para un cargo en <paramref name="fecha"/> (null si se puede).</summary>
    public string? AvisoEn(DateOnly fecha) => EstadoEn(fecha) switch
    {
        EstadoMandato.Baja => $"el mandato {Referencia} está de baja{(MotivoBaja is null ? string.Empty : $" ({MotivoBaja})")}.",
        EstadoMandato.SinCuenta when CuentaId is null || Iban is null => $"el mandato {Referencia} no tiene cuenta: elige en su pestaña Bancos en qué cuenta se carga.",
        EstadoMandato.SinCuenta when !CuentaActiva => $"la cuenta {IbanFormateado} del mandato {Referencia} está de baja.",
        EstadoMandato.SinCuenta when !CuentaIban.EsValido(Iban) => $"el IBAN {IbanFormateado} del mandato {Referencia} no es válido; corrígelo en su pestaña Bancos.",
        EstadoMandato.SinCuenta => $"la cuenta {IbanFormateado} del mandato {Referencia} no es de la zona SEPA.",
        EstadoMandato.PendienteFirma => $"el mandato {Referencia} está pendiente de firma (falta la fecha en que lo firmó).",
        EstadoMandato.Usado => $"el mandato {Referencia} es de un solo adeudo y ya se usó.",
        EstadoMandato.Caducado => $"el mandato {Referencia} caducó el {CaducaEl!.Value.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)} (36 meses sin adeudos): hace falta uno nuevo firmado.",
        _ => null,
    };

    public static MandatoSepaDto Desde(MandatoSepa m, CuentaBancariaSujeto? cuenta, UsoMandato uso, DateOnly hoy, IDirectorioEntidadesBancarias? directorio = null)
    {
        ArgumentNullException.ThrowIfNull(m);
        ArgumentNullException.ThrowIfNull(uso);
        var conocida = cuenta is null ? null : (directorio ?? EntidadesBancarias.Estandar).DeIban(cuenta.Iban);
        var iban = cuenta?.Iban;
        ModificacionMandato? modificacion = null;
        if (uso.Presentado)
        {
            var otraReferencia = uso.UltimaReferencia is { } r && !string.Equals(r, m.Referencia, StringComparison.Ordinal) ? r : null;
            var otraCuenta = uso.UltimoIban is { } i && iban is not null && !string.Equals(i, iban, StringComparison.Ordinal) ? i : null;
            if (otraReferencia is not null || otraCuenta is not null)
            {
                var otraEntidad = otraCuenta is not null && !CuentaIban.MismaEntidad(otraCuenta, iban);
                modificacion = new ModificacionMandato(otraReferencia, otraEntidad ? null : otraCuenta, otraEntidad);
            }
        }

        var vista = new MandatoSepaDto(m.Id, m.SujetoId, m.Referencia, m.Esquema, m.Tipo, m.FechaFirma, cuenta?.Id ?? m.CuentaId, iban,
            iban is null ? null : CuentaIban.Formatear(iban), cuenta?.Entidad ?? conocida?.Nombre, cuenta?.Bic ?? conocida?.Bic, cuenta?.Titular,
            cuenta?.Activa ?? false, cuenta?.PredeterminadaCobros ?? false, m.FechaBaja, m.MotivoBaja, m.Notas, m.CreadoEn,
            uso.Adeudos, uso.UltimoCargo, uso.UltimaReferencia, uso.UltimoIban, EstadoMandato.Vigente, null, m.CaducaEl(uso),
            modificacion?.OtraEntidad == true && m.Tipo == TipoMandato.Recurrente ? "FRST" : m.SiguienteSecuencia(uso), modificacion);
        return vista with { Estado = vista.EstadoEn(hoy), Aviso = vista.AvisoEn(hoy) };
    }
}

/// <summary>Lo que lleva el impreso del mandato para que lo firme el deudor.</summary>
/// <param name="Deudor">Nombre o razón social del deudor (el sujeto).</param>
/// <param name="Domicilio">Su domicilio fiscal (o el de su ficha de cliente).</param>
public sealed record MandatoImpresoDto(MandatoSepaDto Mandato, string Deudor, string? NifDeudor, Direccion? Domicilio);

/// <summary>El mandato que sale en la ficha del cliente (su «mandato de domiciliación» en la empresa activa).</summary>
public sealed record MandatoFicha(string Referencia, DateOnly? FechaFirma);

// ---- Datos de entrada ----

/// <summary>Datos de un mandato. Sin referencia se le pone una: el NIF del deudor y un número (B12345678-001).
/// Sin cuenta se usa la predeterminada para cobrarle.</summary>
public sealed record DatosMandatoSepa(
    string? Referencia = null,
    Guid? CuentaId = null,
    EsquemaMandato Esquema = EsquemaMandato.Core,
    TipoMandato Tipo = TipoMandato.Recurrente,
    DateOnly? FechaFirma = null,
    string? Notas = null);

/// <summary>Baja de un mandato: fecha (hoy si no se indica) y motivo.</summary>
public sealed record DatosBajaMandato(DateOnly? Fecha = null, string? Motivo = null);

// ---- Puertos ----

/// <summary>Persistencia de los mandatos (siempre de la empresa activa).</summary>
public interface IRepositorioMandatos
{
    Task<IReadOnlyList<MandatoSepa>> DeSujetosAsync(IReadOnlyCollection<Guid> sujetoIds, CancellationToken ct = default);

    Task<MandatoSepa?> ObtenerAsync(Guid id, CancellationToken ct = default);

    /// <summary>Mandato de la empresa con esa referencia (para que no se repita).</summary>
    Task<MandatoSepa?> PorReferenciaAsync(string referencia, CancellationToken ct = default);

    /// <summary>Domicilio del deudor para el impreso: el fiscal del sujeto o, si no tiene, el de su ficha de cliente.</summary>
    Task<Direccion?> DomicilioDeudorAsync(Guid sujetoId, CancellationToken ct = default);

    /// <summary>Mandatos de la empresa que cargan en alguna de esas cuentas.</summary>
    Task<IReadOnlyList<MandatoSepa>> DeCuentasAsync(IReadOnlyCollection<Guid> cuentaIds, CancellationToken ct = default);

    void Agregar(MandatoSepa mandato);

    void Eliminar(MandatoSepa mandato);
}

/// <summary>Consulta de los mandatos de los deudores para remesar (la usa Tesorería).</summary>
public interface IConsultaMandatosSepa
{
    /// <summary>Mandatos de la empresa activa de esos sujetos, con su cuenta y su uso.</summary>
    Task<IReadOnlyList<MandatoSepaDto>> DeSujetosAsync(Guid empresaId, IReadOnlyCollection<Guid> sujetoIds, CancellationToken ct = default);
}

/// <summary>El mandato elegido para un adeudo o por qué no hay ninguno que sirva.</summary>
public sealed record EleccionMandato(MandatoSepaDto? Mandato, string? Motivo);

/// <summary>
/// <b>Mandatos SEPA</b> de un deudor en la empresa activa (pestaña Bancos del cliente): alta, cambios, baja y
/// eliminación (solo si nunca se presentó al banco). Cada mandato carga en una cuenta del sujeto; la
/// referencia no se repite en la empresa. También aplica el mandato escrito en la ficha del cliente
/// (referencia y fecha de firma) y elige el mandato de cada adeudo de una remesa.
/// </summary>
public sealed class MandatosSepa : IConsultaMandatosSepa
{
    private readonly IRepositorioMandatos _repo;
    private readonly IRepositorioContactabilidad _cuentas;
    private readonly IRepositorioSujetos _sujetos;
    private readonly IUnidadDeTrabajoTerceros _uow;
    private readonly IContextoEmpresa _contexto;
    private readonly IReloj _reloj;
    private readonly IConsultaUsoMandatos? _uso;
    private readonly IEntidadesBancarias? _entidades;

    public MandatosSepa(IRepositorioMandatos repo, IRepositorioContactabilidad cuentas, IRepositorioSujetos sujetos, IUnidadDeTrabajoTerceros uow,
        IContextoEmpresa contexto, IReloj reloj, IConsultaUsoMandatos? uso = null, IEntidadesBancarias? entidades = null)
    {
        _entidades = entidades;
        _repo = repo;
        _cuentas = cuentas;
        _sujetos = sujetos;
        _uow = uow;
        _contexto = contexto;
        _reloj = reloj;
        _uso = uso;
    }

    private DateOnly Hoy => DateOnly.FromDateTime(_reloj.AhoraUtc.UtcDateTime);

    private async Task<IDirectorioEntidadesBancarias> DirectorioAsync(CancellationToken ct) =>
        _entidades is null ? EntidadesBancarias.Estandar : await _entidades.DirectorioAsync(ct).ConfigureAwait(false);

    /// <summary>Mandatos del sujeto en la empresa activa: los activos primero y, dentro, los más recientes.</summary>
    public async Task<Resultado<IReadOnlyList<MandatoSepaDto>>> ListarAsync(Guid sujetoId, CancellationToken ct = default)
    {
        if (await _sujetos.ObtenerPorIdAsync(sujetoId, ct).ConfigureAwait(false) is null)
        {
            return Resultado.Fallo<IReadOnlyList<MandatoSepaDto>>(Error.NoEncontrado("sujeto.no_encontrado", "El sujeto no existe."));
        }

        if (_contexto.EmpresaId is not Guid empresaId)
        {
            return Resultado.Ok<IReadOnlyList<MandatoSepaDto>>([]);
        }

        return Resultado.Ok(await DeSujetosAsync(empresaId, [sujetoId], ct).ConfigureAwait(false));
    }

    public async Task<Resultado<MandatoSepaDto>> ObtenerAsync(Guid id, CancellationToken ct = default)
    {
        var m = await _repo.ObtenerAsync(id, ct).ConfigureAwait(false);
        return m is null ? Resultado.Fallo<MandatoSepaDto>(NoEncontrado()) : Resultado.Ok(await VistaAsync(m, ct).ConfigureAwait(false));
    }

    /// <summary>Datos del impreso del mandato (para que lo firme el deudor).</summary>
    public async Task<Resultado<MandatoImpresoDto>> ImpresoAsync(Guid id, CancellationToken ct = default)
    {
        var m = await _repo.ObtenerAsync(id, ct).ConfigureAwait(false);
        if (m is null)
        {
            return Resultado.Fallo<MandatoImpresoDto>(NoEncontrado());
        }

        var sujeto = await _sujetos.ObtenerPorIdAsync(m.SujetoId, ct).ConfigureAwait(false);
        var domicilio = await _repo.DomicilioDeudorAsync(m.SujetoId, ct).ConfigureAwait(false);
        return Resultado.Ok(new MandatoImpresoDto(await VistaAsync(m, ct).ConfigureAwait(false), sujeto?.NombreCompleto ?? string.Empty, sujeto?.Identificador, domicilio));
    }

    public async Task<IReadOnlyList<MandatoSepaDto>> DeSujetosAsync(Guid empresaId, IReadOnlyCollection<Guid> sujetoIds, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(sujetoIds);
        if (sujetoIds.Count == 0)
        {
            return [];
        }

        var mandatos = (await _repo.DeSujetosAsync(sujetoIds.Distinct().ToList(), ct).ConfigureAwait(false)).Where(m => m.EmpresaId == empresaId).ToList();
        if (mandatos.Count == 0)
        {
            return [];
        }

        var usos = await UsosAsync(empresaId, mandatos.Select(m => m.Id).ToList(), ct).ConfigureAwait(false);
        var cuentas = new Dictionary<Guid, IReadOnlyList<CuentaBancariaSujeto>>();
        foreach (var sujetoId in mandatos.Select(m => m.SujetoId).Distinct())
        {
            cuentas[sujetoId] = await _cuentas.CuentasAsync(sujetoId, ct).ConfigureAwait(false);
        }

        var hoy = Hoy;
        var directorio = await DirectorioAsync(ct).ConfigureAwait(false);
        return Ordenar(mandatos.Select(m => MandatoSepaDto.Desde(m, CuentaDe(m, cuentas[m.SujetoId]), usos.GetValueOrDefault(m.Id) ?? UsoMandato.Ninguno, hoy, directorio))).ToList();
    }

    public async Task<Resultado<MandatoSepaDto>> CrearAsync(Guid sujetoId, DatosMandatoSepa datos, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(datos);
        if (_contexto.EmpresaId is not Guid empresaId)
        {
            return Resultado.Fallo<MandatoSepaDto>(SinEmpresa());
        }

        var sujeto = await _sujetos.ObtenerPorIdAsync(sujetoId, ct).ConfigureAwait(false);
        if (sujeto is null)
        {
            return Resultado.Fallo<MandatoSepaDto>(Error.NoEncontrado("sujeto.no_encontrado", "El sujeto no existe."));
        }

        var cuentas = await _cuentas.CuentasAsync(sujetoId, ct).ConfigureAwait(false);
        var cuenta = ComprobarCuenta(datos.CuentaId, cuentas, null);
        if (cuenta.EsFallo)
        {
            return Resultado.Fallo<MandatoSepaDto>(cuenta.Error);
        }

        var referencia = MandatoSepa.NormalizarReferencia(datos.Referencia)
            ?? await ReferenciaNuevaAsync(sujeto.Identificador, sujetoId, ct).ConfigureAwait(false);
        var libre = await ComprobarReferenciaAsync(referencia, null, ct).ConfigureAwait(false);
        if (libre.EsFallo)
        {
            return Resultado.Fallo<MandatoSepaDto>(libre.Error);
        }

        var m = MandatoSepa.Crear(empresaId, sujetoId, new DatosMandato(referencia, cuenta.Valor.Id, datos.Esquema, datos.Tipo, datos.FechaFirma, datos.Notas), Hoy, _reloj);
        if (m.EsFallo)
        {
            return Resultado.Fallo<MandatoSepaDto>(m.Error);
        }

        _repo.Agregar(m.Valor);
        await _uow.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(MandatoSepaDto.Desde(m.Valor, cuenta.Valor, UsoMandato.Ninguno, Hoy, await DirectorioAsync(ct).ConfigureAwait(false)));
    }

    /// <summary>
    /// Cambia un mandato. Si ya se presentó al banco puede cambiar de referencia o de cuenta (el siguiente
    /// adeudo lo comunica como modificación del mandato), pero no de esquema ni de tipo.
    /// </summary>
    public async Task<Resultado<MandatoSepaDto>> ActualizarAsync(Guid id, DatosMandatoSepa datos, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(datos);
        var m = await _repo.ObtenerAsync(id, ct).ConfigureAwait(false);
        if (m is null)
        {
            return Resultado.Fallo<MandatoSepaDto>(NoEncontrado());
        }

        var cuentas = await _cuentas.CuentasAsync(m.SujetoId, ct).ConfigureAwait(false);
        var cuenta = ComprobarCuenta(datos.CuentaId ?? m.CuentaId, cuentas, m.CuentaId);
        if (cuenta.EsFallo)
        {
            return Resultado.Fallo<MandatoSepaDto>(cuenta.Error);
        }

        var referencia = MandatoSepa.NormalizarReferencia(datos.Referencia) ?? m.Referencia;
        if (referencia != m.Referencia)
        {
            var libre = await ComprobarReferenciaAsync(referencia, m.Id, ct).ConfigureAwait(false);
            if (libre.EsFallo)
            {
                return Resultado.Fallo<MandatoSepaDto>(libre.Error);
            }
        }

        var uso = await UsoAsync(m, ct).ConfigureAwait(false);
        var r = m.Actualizar(new DatosMandato(referencia, cuenta.Valor.Id, datos.Esquema, datos.Tipo, datos.FechaFirma, datos.Notas), uso, Hoy, _reloj);
        if (r.EsFallo)
        {
            return Resultado.Fallo<MandatoSepaDto>(r.Error);
        }

        await _uow.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(MandatoSepaDto.Desde(m, cuenta.Valor, uso, Hoy, await DirectorioAsync(ct).ConfigureAwait(false)));
    }

    /// <summary>Lo da de baja (revocado, sustituido…): deja de domiciliarse, pero se conserva.</summary>
    public async Task<Resultado<MandatoSepaDto>> DarDeBajaAsync(Guid id, DatosBajaMandato datos, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(datos);
        var m = await _repo.ObtenerAsync(id, ct).ConfigureAwait(false);
        if (m is null)
        {
            return Resultado.Fallo<MandatoSepaDto>(NoEncontrado());
        }

        var r = m.DarDeBaja(datos.Fecha ?? Hoy, datos.Motivo, _reloj);
        if (r.EsFallo)
        {
            return Resultado.Fallo<MandatoSepaDto>(r.Error);
        }

        await _uow.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(await VistaAsync(m, ct).ConfigureAwait(false));
    }

    public async Task<Resultado<MandatoSepaDto>> ReactivarAsync(Guid id, CancellationToken ct = default)
    {
        var m = await _repo.ObtenerAsync(id, ct).ConfigureAwait(false);
        if (m is null)
        {
            return Resultado.Fallo<MandatoSepaDto>(NoEncontrado());
        }

        m.Reactivar(_reloj);
        await _uow.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(await VistaAsync(m, ct).ConfigureAwait(false));
    }

    /// <summary>Elimina un mandato que nunca se presentó al banco (uno ya usado solo se da de baja).</summary>
    public async Task<Resultado> EliminarAsync(Guid id, CancellationToken ct = default)
    {
        var m = await _repo.ObtenerAsync(id, ct).ConfigureAwait(false);
        if (m is null)
        {
            return Resultado.Fallo(NoEncontrado());
        }

        if ((await UsoAsync(m, ct).ConfigureAwait(false)).Presentado)
        {
            return Resultado.Fallo(Error.Conflicto("mandato.ya_usado", $"El mandato {m.Referencia} ya se ha presentado al banco en una remesa: no se puede eliminar, dalo de baja."));
        }

        _repo.Eliminar(m);
        await _uow.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok();
    }

    /// <summary>
    /// Elige el mandato para un cargo en <paramref name="cargo"/>: uno vigente (del <paramref name="esquema"/>
    /// pedido, si se pide), preferiblemente el de <paramref name="cuentaPreferida"/> (la cuenta por la que se
    /// le cobra en la empresa, según sus condiciones), si no el de la cuenta predeterminada para cobrarle y,
    /// si no, el firmado más reciente. Si ninguno sirve, explica por qué con el más prometedor.
    /// </summary>
    public static EleccionMandato Elegir(IReadOnlyList<MandatoSepaDto> mandatos, DateOnly cargo, EsquemaMandato? esquema = null, Guid? cuentaPreferida = null)
    {
        ArgumentNullException.ThrowIfNull(mandatos);
        if (mandatos.Count == 0)
        {
            return new EleccionMandato(null, "el cliente no tiene mandato SEPA de domiciliación: créalo en su pestaña Bancos.");
        }

        var vigentes = Ordenar(mandatos.Where(m => m.EstadoEn(cargo) == EstadoMandato.Vigente), cuentaPreferida).ToList();
        var elegido = vigentes.FirstOrDefault(m => esquema is null || m.Esquema == esquema);
        if (elegido is not null)
        {
            return new EleccionMandato(elegido, null);
        }

        if (vigentes.Count > 0)
        {
            var otro = vigentes[0];
            return new EleccionMandato(null, $"su mandato {otro.Referencia} es {otro.CodigoEsquema}: va en una remesa {otro.CodigoEsquema}, no en una {MandatoSepa.Codigo(esquema!.Value)}.");
        }

        var candidato = Ordenar(mandatos.Where(m => esquema is null || m.Esquema == esquema)).FirstOrDefault() ?? Ordenar(mandatos).First();
        return new EleccionMandato(null, candidato.AvisoEn(cargo) ?? "el cliente no tiene un mandato SEPA que se pueda usar.");
    }

    /// <summary>El mandato que muestra la ficha: el activo de la cuenta predeterminada para cobros o, si no, el más reciente.</summary>
    public static MandatoSepa? DeLaFicha(IEnumerable<MandatoSepa> mandatos, Guid? cuentaCobrosId)
    {
        ArgumentNullException.ThrowIfNull(mandatos);
        return mandatos.Where(m => m.FechaBaja is null)
            .OrderBy(m => cuentaCobrosId is not null && m.CuentaId == cuentaCobrosId ? 0 : 1)
            .ThenByDescending(m => m.FechaFirma ?? DateOnly.MinValue)
            .ThenByDescending(m => m.CreadoEn)
            .FirstOrDefault();
    }

    /// <summary>
    /// Aplica el mandato escrito en la ficha del cliente (referencia y fecha de firma) en la empresa activa:
    /// cambia el de la ficha o, si no tiene, crea uno CORE recurrente en la cuenta predeterminada para
    /// cobros. Si en la ficha se cambió el IBAN de domiciliación, el mandato pasa a esa cuenta (el siguiente
    /// adeudo lo comunica al banco). Sin referencia no cambia nada (los mandatos se quitan desde Bancos).
    /// No guarda: lo hace el caso de uso de la ficha.
    /// </summary>
    internal async Task<Resultado<MandatoFicha?>> AplicarDeFichaAsync(Guid sujetoId, string? referencia, DateOnly? fechaFirma, CuentaBancariaSujeto? cuentaCobros,
        bool cuentaCambiada, CancellationToken ct)
    {
        if (_contexto.EmpresaId is not Guid empresaId || sujetoId == Guid.Empty)
        {
            return Resultado.Ok<MandatoFicha?>(null);
        }

        var mandatos = await _repo.DeSujetosAsync([sujetoId], ct).ConfigureAwait(false);
        var actual = DeLaFicha(mandatos, cuentaCobros?.Id);
        var nueva = MandatoSepa.NormalizarReferencia(referencia);
        if (nueva is null)
        {
            return Resultado.Ok(actual is null ? null : new MandatoFicha(actual.Referencia, actual.FechaFirma));
        }

        if (actual is null)
        {
            var existente = await _repo.PorReferenciaAsync(nueva, ct).ConfigureAwait(false);
            if (existente is not null && existente.SujetoId != sujetoId)
            {
                return Resultado.Fallo<MandatoFicha?>(ReferenciaRepetida(nueva));
            }

            if (existente is not null)
            {
                // Era un mandato suyo de baja: vuelve a estar activo con los datos de la ficha.
                existente.Reactivar(_reloj);
                actual = existente;
            }
            else
            {
                var creado = MandatoSepa.Crear(empresaId, sujetoId, new DatosMandato(nueva, cuentaCobros?.Id, FechaFirma: fechaFirma), Hoy, _reloj);
                if (creado.EsFallo)
                {
                    return Resultado.Fallo<MandatoFicha?>(creado.Error);
                }

                _repo.Agregar(creado.Valor);
                return Resultado.Ok<MandatoFicha?>(new MandatoFicha(creado.Valor.Referencia, creado.Valor.FechaFirma));
            }
        }

        var cuentaId = cuentaCambiada && cuentaCobros is not null ? cuentaCobros.Id : actual.CuentaId ?? cuentaCobros?.Id;
        if (nueva == actual.Referencia && fechaFirma == actual.FechaFirma && cuentaId == actual.CuentaId)
        {
            return Resultado.Ok<MandatoFicha?>(new MandatoFicha(actual.Referencia, actual.FechaFirma));
        }

        if (nueva != actual.Referencia)
        {
            var libre = await ComprobarReferenciaAsync(nueva, actual.Id, ct).ConfigureAwait(false);
            if (libre.EsFallo)
            {
                return Resultado.Fallo<MandatoFicha?>(libre.Error);
            }
        }

        var uso = await UsoAsync(actual, ct).ConfigureAwait(false);
        var r = actual.Actualizar(new DatosMandato(nueva, cuentaId, actual.Esquema, actual.Tipo, fechaFirma, actual.Notas), uso, Hoy, _reloj);
        return r.EsFallo ? Resultado.Fallo<MandatoFicha?>(r.Error) : Resultado.Ok<MandatoFicha?>(new MandatoFicha(actual.Referencia, actual.FechaFirma));
    }

    /// <summary>
    /// Comprueba que se pueden quitar esas cuentas del sujeto: ningún mandato activo de la empresa carga en
    /// ellas (hay que darlo de baja o pasarlo a otra cuenta antes).
    /// </summary>
    internal static async Task<Resultado> ComprobarCuentasSinMandatosAsync(IRepositorioMandatos? repo, IReadOnlyCollection<CuentaBancariaSujeto> quitadas, CancellationToken ct)
    {
        if (repo is null || quitadas.Count == 0)
        {
            return Resultado.Ok();
        }

        var conMandato = (await repo.DeCuentasAsync(quitadas.Select(c => c.Id).ToList(), ct).ConfigureAwait(false)).FirstOrDefault(m => m.FechaBaja is null);
        if (conMandato is null)
        {
            return Resultado.Ok();
        }

        var cuenta = quitadas.First(c => c.Id == conMandato.CuentaId);
        return Resultado.Fallo(Error.Conflicto("cuenta.con_mandato",
            $"La cuenta {cuenta.IbanFormateado} tiene el mandato SEPA {conMandato.Referencia}: dala de baja en lugar de eliminarla, o pasa antes el mandato a otra cuenta."));
    }

    private static IEnumerable<MandatoSepaDto> Ordenar(IEnumerable<MandatoSepaDto> mandatos, Guid? cuentaPreferida = null) =>
        mandatos.OrderBy(m => m.FechaBaja is null ? 0 : 1)
            .ThenBy(m => cuentaPreferida is not null && m.CuentaId == cuentaPreferida ? 0 : 1)
            .ThenBy(m => m.CuentaPredeterminada ? 0 : 1)
            .ThenByDescending(m => m.FechaFirma ?? DateOnly.MinValue)
            .ThenByDescending(m => m.CreadoEn);

    private static CuentaBancariaSujeto? CuentaDe(MandatoSepa m, IReadOnlyList<CuentaBancariaSujeto> cuentas) =>
        m.CuentaId is { } id ? cuentas.FirstOrDefault(c => c.Id == id) : null;

    // La cuenta tiene que ser del sujeto, estar activa y servir para SEPA. Sin cuenta, la predeterminada para
    // cobros. Una cuenta que no cambia no se vuelve a comprobar (si se estropeó, el mandato lo avisa).
    private static Resultado<CuentaBancariaSujeto> ComprobarCuenta(Guid? cuentaId, IReadOnlyList<CuentaBancariaSujeto> cuentas, Guid? actual)
    {
        var cuenta = cuentaId is { } id ? cuentas.FirstOrDefault(c => c.Id == id) : cuentas.FirstOrDefault(c => c.Activa && c.PredeterminadaCobros);
        if (cuenta is null)
        {
            return Resultado.Fallo<CuentaBancariaSujeto>(Error.Validacion("mandato.cuenta_requerida",
                cuentaId is null ? "El cliente no tiene cuenta bancaria: añádela en Bancos antes de crear el mandato." : "Esa cuenta no es de este cliente."));
        }

        if (cuenta.Id == actual)
        {
            return Resultado.Ok(cuenta);
        }

        if (!cuenta.Activa)
        {
            return Resultado.Fallo<CuentaBancariaSujeto>(Error.Validacion("mandato.cuenta_baja", $"La cuenta {cuenta.IbanFormateado} está de baja: elige una activa."));
        }

        if (!CuentaIban.EsValido(cuenta.Iban))
        {
            return Resultado.Fallo<CuentaBancariaSujeto>(Error.Validacion("mandato.cuenta_invalida", $"El IBAN {cuenta.IbanFormateado} no es válido: corrígelo en Bancos."));
        }

        if (!cuenta.EsSepa)
        {
            return Resultado.Fallo<CuentaBancariaSujeto>(Error.Validacion("mandato.cuenta_no_sepa", $"La cuenta {cuenta.IbanFormateado} no es de la zona SEPA: no se puede domiciliar en ella."));
        }

        return Resultado.Ok(cuenta);
    }

    private async Task<Resultado> ComprobarReferenciaAsync(string referencia, Guid? propio, CancellationToken ct)
    {
        var revisada = MandatoSepa.RevisarReferencia(referencia);
        if (revisada.EsFallo)
        {
            return Resultado.Fallo(revisada.Error);
        }

        var existente = await _repo.PorReferenciaAsync(revisada.Valor, ct).ConfigureAwait(false);
        return existente is null || existente.Id == propio ? Resultado.Ok() : Resultado.Fallo(ReferenciaRepetida(revisada.Valor));
    }

    // NIF del deudor y un número correlativo: B12345678-001, B12345678-002…
    private async Task<string> ReferenciaNuevaAsync(string? identificador, Guid sujetoId, CancellationToken ct)
    {
        var limpio = new string((identificador ?? string.Empty).ToUpperInvariant().Where(char.IsAsciiLetterOrDigit).ToArray());
        var raiz = limpio.Length > 0 ? limpio[..Math.Min(limpio.Length, 25)] : "M" + sujetoId.ToString("N", CultureInfo.InvariantCulture)[..12].ToUpperInvariant();
        var numero = (await _repo.DeSujetosAsync([sujetoId], ct).ConfigureAwait(false)).Count + 1;
        while (true)
        {
            var referencia = string.Create(CultureInfo.InvariantCulture, $"{raiz}-{numero:D3}");
            if (await _repo.PorReferenciaAsync(referencia, ct).ConfigureAwait(false) is null)
            {
                return referencia;
            }

            numero++;
        }
    }

    private async Task<MandatoSepaDto> VistaAsync(MandatoSepa m, CancellationToken ct)
    {
        var cuentas = await _cuentas.CuentasAsync(m.SujetoId, ct).ConfigureAwait(false);
        return MandatoSepaDto.Desde(m, CuentaDe(m, cuentas), await UsoAsync(m, ct).ConfigureAwait(false), Hoy, await DirectorioAsync(ct).ConfigureAwait(false));
    }

    private async Task<UsoMandato> UsoAsync(MandatoSepa m, CancellationToken ct) =>
        (await UsosAsync(m.EmpresaId, [m.Id], ct).ConfigureAwait(false)).GetValueOrDefault(m.Id) ?? UsoMandato.Ninguno;

    private async Task<IReadOnlyDictionary<Guid, UsoMandato>> UsosAsync(Guid empresaId, IReadOnlyCollection<Guid> ids, CancellationToken ct) =>
        _uso is null || ids.Count == 0 ? new Dictionary<Guid, UsoMandato>() : await _uso.UsoAsync(empresaId, ids, ct).ConfigureAwait(false);

    private static Error NoEncontrado() => Error.NoEncontrado("mandato.no_encontrado", "El mandato no existe.");

    private static Error SinEmpresa() => Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero: el mandato es de la empresa que cobra.");

    private static Error ReferenciaRepetida(string referencia) =>
        Error.Conflicto("mandato.referencia_repetida", $"La referencia {referencia} ya es de otro mandato de la empresa: cada mandato lleva la suya.");
}
