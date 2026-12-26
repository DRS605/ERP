using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Consultas;
using AlxorCore.Nucleo.Dominio;
using AlxorCore.Nucleo.Multiempresa;
using AlxorCore.Persistencia;
using AlxorCore.Terceros.Aplicacion;
using AlxorCore.Terceros.Dominio;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AlxorCore.Terceros.Infraestructura;

/// <summary>Contexto de persistencia del módulo Terceros.</summary>
public sealed class TercerosDbContext : DbContextEmpresaBase, IUnidadDeTrabajoTerceros
{
    public TercerosDbContext(DbContextOptions<TercerosDbContext> opciones, IPublicadorEventos publicador, IContextoEmpresa contexto)
        : base(opciones, publicador, contexto)
    {
    }

    public const string Esquema = "terceros";

    public DbSet<Cliente> Clientes => Set<Cliente>();

    public DbSet<Proveedor> Proveedores => Set<Proveedor>();

    public DbSet<Sujeto> Sujetos => Set<Sujeto>();

    public DbSet<CategoriaTercero> TiposTercero => Set<CategoriaTercero>();

    public DbSet<Comercial> Comerciales => Set<Comercial>();

    public DbSet<Agricultor> Agricultores => Set<Agricultor>();

    public DbSet<ZonaReparto> ZonasReparto => Set<ZonaReparto>();

    public DbSet<Transportista> Transportistas => Set<Transportista>();

    public DbSet<CondicionesTerceroEmpresa> CondicionesTerceros => Set<CondicionesTerceroEmpresa>();

    public DbSet<DireccionSujeto> DireccionesSujeto => Set<DireccionSujeto>();

    public DbSet<ContactoSujeto> ContactosSujeto => Set<ContactoSujeto>();

    public DbSet<CuentaBancariaSujeto> CuentasBancariasSujeto => Set<CuentaBancariaSujeto>();

    public DbSet<EmailSujeto> EmailsSujeto => Set<EmailSujeto>();

    public DbSet<BloqueoTercero> BloqueosTercero => Set<BloqueoTercero>();

    public DbSet<MandatoSepa> MandatosSepa => Set<MandatoSepa>();

    public DbSet<EntidadBancaria> EntidadesBancarias => Set<EntidadBancaria>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Esquema);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(TercerosDbContext).Assembly);
        AplicarFiltroMultiempresa(modelBuilder);
    }
}

internal sealed class ConfiguracionCliente : IEntityTypeConfiguration<Cliente>
{
    public void Configure(EntityTypeBuilder<Cliente> builder)
    {
        builder.ToTable("cliente");
        builder.HasKey(c => c.Id);
        builder.Property(c => c.Id).HasColumnName("id");
        builder.Property(c => c.GrupoId).HasColumnName("grupo_id").IsRequired();
        builder.Property(c => c.Nombre).HasColumnName("nombre").HasMaxLength(Cliente.LongitudMaximaNombre).IsRequired();
        builder.Property(c => c.NombreComercial).HasColumnName("nombre_comercial").HasMaxLength(Cliente.LongitudMaximaNombreComercial);
        builder.Property(c => c.Codigo).HasColumnName("codigo").HasMaxLength(Cliente.LongitudMaximaCodigo);
        builder.Property(c => c.NifFiscal).HasColumnName("nif_fiscal").HasMaxLength(20);
        builder.Property(c => c.Email).HasColumnName("email").HasMaxLength(254);
        builder.OwnsOne(c => c.Direccion, d =>
        {
            d.Property(p => p.Calle).HasColumnName("direccion_calle").HasMaxLength(200);
            d.Property(p => p.CodigoPostal).HasColumnName("direccion_cp").HasMaxLength(10);
            d.Property(p => p.Poblacion).HasColumnName("direccion_poblacion").HasMaxLength(120);
            d.Property(p => p.Provincia).HasColumnName("direccion_provincia").HasMaxLength(120);
            d.Property(p => p.Pais).HasColumnName("direccion_pais").HasMaxLength(2);
        });
        builder.Property(c => c.PorcentajeIrpfDefecto).HasColumnName("irpf_defecto").HasColumnType("numeric(5,2)").IsRequired();
        builder.Property(c => c.RecargoEquivalencia).HasColumnName("recargo_equivalencia").IsRequired();
        builder.Property(c => c.NifIva).HasColumnName("nif_iva").HasMaxLength(20);
        builder.Property(c => c.Tipo).HasColumnName("tipo").HasMaxLength(Cliente.LongitudMaximaTipo);
        builder.Property(c => c.FormaPagoDefectoId).HasColumnName("forma_pago_defecto_id");
        builder.Property(c => c.ActividadNegocioId).HasColumnName("actividad_negocio_id");
        builder.Property(c => c.LimiteRiesgo).HasColumnName("limite_riesgo").HasColumnType("numeric(14,2)");
        builder.Property(c => c.ComercialId).HasColumnName("comercial_id");
        builder.Property(c => c.TarifaId).HasColumnName("tarifa_id");
        builder.Property(c => c.ZonaRepartoId).HasColumnName("zona_reparto_id");
        builder.Property(c => c.TransportistaHabitualId).HasColumnName("transportista_habitual_id");
        builder.Property(c => c.FacturarAId).HasColumnName("facturar_a_id");
        builder.Property(c => c.Divisa).HasColumnName("divisa").HasMaxLength(3);
        builder.Property(c => c.Idioma).HasColumnName("idioma").HasMaxLength(2);
        builder.Property(c => c.EsParticular).HasColumnName("es_particular").IsRequired().HasDefaultValue(false);
        builder.Property(c => c.EsVinculado).HasColumnName("es_vinculado").IsRequired().HasDefaultValue(false);
        builder.Property(c => c.Concurso).HasColumnName("concurso").HasColumnType("jsonb").HasConversion(ConversionJson.Objeto<ConcursoCliente>());
        builder.Property(c => c.SujetoId).HasColumnName("sujeto_id");
        builder.Property(c => c.Activo).HasColumnName("activo").IsRequired();
        builder.Property(c => c.FechaBaja).HasColumnName("fecha_baja");
        builder.Property(c => c.CreadoEn).HasColumnName("creado_en").IsRequired();
        builder.Property(c => c.ActualizadoEn).HasColumnName("actualizado_en").IsRequired();
        builder.Property(c => c.EsAdministracionPublica).HasColumnName("es_administracion_publica").IsRequired();
        builder.Property(c => c.Dir3OficinaContable).HasColumnName("dir3_oficina_contable").HasMaxLength(Cliente.LongitudMaximaDir3);
        builder.Property(c => c.Dir3OrganoGestor).HasColumnName("dir3_organo_gestor").HasMaxLength(Cliente.LongitudMaximaDir3);
        builder.Property(c => c.Dir3UnidadTramitadora).HasColumnName("dir3_unidad_tramitadora").HasMaxLength(Cliente.LongitudMaximaDir3);
        builder.Property(c => c.EsPotencial).HasColumnName("es_potencial").IsRequired();
        builder.Property(c => c.Observaciones).HasColumnName("observaciones").HasMaxLength(Cliente.LongitudMaximaObservaciones);
        builder.Property(c => c.ObservacionesDocumentos).HasColumnName("observaciones_documentos").HasMaxLength(Cliente.LongitudMaximaObservacionesDocumentos);
        builder.Property(c => c.DescuentoProntoPago).HasColumnName("descuento_pronto_pago").HasColumnType("numeric(5,2)").IsRequired();
        builder.Property(c => c.Portes).HasColumnName("portes").HasMaxLength(10).HasConversion<string>().IsRequired();
        builder.Property(c => c.Incoterm).HasColumnName("incoterm").HasMaxLength(3);
        builder.Property(c => c.RegimenIva).HasColumnName("regimen_iva").HasMaxLength(25).HasConversion<string>().IsRequired();
        builder.Property(c => c.ExcluirModelo347).HasColumnName("excluir_modelo_347").IsRequired();
        builder.Property(c => c.AlbaranValorado).HasColumnName("albaran_valorado").IsRequired().HasDefaultValue(false);
        builder.Property(c => c.AgrupacionAlbaran).HasColumnName("agrupacion_albaran").HasMaxLength(20).HasConversion<string>().IsRequired().HasDefaultValue(AgrupacionAlbaran.Indiferente).HasSentinel(AgrupacionAlbaran.Indiferente);
        builder.Property(c => c.AgrupacionFactura).HasColumnName("agrupacion_factura").HasMaxLength(20).HasConversion<string>().IsRequired().HasDefaultValue(AgrupacionFactura.TodoJunto).HasSentinel(AgrupacionFactura.TodoJunto);
        builder.Property(c => c.PeriodicidadFactura).HasColumnName("periodicidad_factura").HasMaxLength(20).HasConversion<string>().IsRequired().HasDefaultValue(PeriodicidadFactura.Mensual).HasSentinel(PeriodicidadFactura.Mensual);
        builder.Property(c => c.InformarPlastico).HasColumnName("informar_plastico").IsRequired().HasDefaultValue(false);
        builder.Property(c => c.ExencionPlastico).HasColumnName("exencion_plastico").HasMaxLength(30).HasConversion<string>();
        builder.Property(c => c.DeclaracionPlastico).HasColumnName("declaracion_plastico");
        builder.OwnsMany(c => c.HistorialLimiteRiesgo, h =>
        {
            h.ToTable("cliente_limite_riesgo");
            h.WithOwner().HasForeignKey("cliente_id");
            h.HasKey(x => x.Id);
            h.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
            h.Property(x => x.Fecha).HasColumnName("fecha").IsRequired();
            h.Property(x => x.Anterior).HasColumnName("anterior").HasColumnType("numeric(14,2)");
            h.Property(x => x.Nuevo).HasColumnName("nuevo").HasColumnType("numeric(14,2)");
            h.Property(x => x.Motivo).HasColumnName("motivo").HasMaxLength(CambioLimiteRiesgo.LongitudMaximaMotivo);
            h.Property(x => x.Usuario).HasColumnName("usuario").HasMaxLength(CambioLimiteRiesgo.LongitudMaximaUsuario);
        });
        builder.OwnsMany(c => c.Avales, a =>
        {
            a.ToTable("cliente_aval");
            a.WithOwner().HasForeignKey("cliente_id");
            a.HasKey(x => x.Id);
            a.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
            a.Property(x => x.Entidad).HasColumnName("entidad").HasMaxLength(AvalCliente.LongitudMaximaEntidad).IsRequired();
            a.Property(x => x.Importe).HasColumnName("importe").HasColumnType("numeric(14,2)").IsRequired();
            a.Property(x => x.Referencia).HasColumnName("referencia").HasMaxLength(AvalCliente.LongitudMaximaReferencia);
            a.Property(x => x.FechaInicio).HasColumnName("fecha_inicio");
            a.Property(x => x.FechaVencimiento).HasColumnName("fecha_vencimiento");
            a.Property(x => x.Notas).HasColumnName("notas").HasMaxLength(AvalCliente.LongitudMaximaNotas);
        });

        builder.HasIndex(c => new { c.GrupoId, c.Nombre }).HasDatabaseName("ix_cliente_grupo_nombre");
        builder.HasIndex(c => new { c.GrupoId, c.Codigo }).IsUnique().HasDatabaseName("ux_cliente_grupo_codigo");
        builder.HasIndex(c => c.FacturarAId).HasFilter("facturar_a_id IS NOT NULL").HasDatabaseName("ix_cliente_facturar_a");
        builder.Ignore(c => c.EventosDominio);
        builder.Ignore(c => c.CentrosDir3Completos);
    }
}

internal sealed class RepositorioClientes : IRepositorioClientes, IConsultaClientes, IConsultaCreditoClientes
{
    private readonly TercerosDbContext _contexto;
    private readonly AlxorCore.Nucleo.Aplicacion.IFormatoCodigos _formato;

    public RepositorioClientes(TercerosDbContext contexto, AlxorCore.Nucleo.Aplicacion.IFormatoCodigos formato)
    {
        _contexto = contexto;
        _formato = formato;
    }

    public Task<Cliente?> ObtenerPorIdAsync(Guid id, CancellationToken ct = default) =>
        _contexto.Clientes.SingleOrDefaultAsync(c => c.Id == id, ct);

    public void Agregar(Cliente cliente) => _contexto.Clientes.Add(cliente);

    public void Eliminar(Cliente cliente) => _contexto.Clientes.Remove(cliente);

    public async Task<string> SiguienteCodigoAsync(Guid grupoId, CancellationToken ct = default)
    {
        await _contexto.BloquearAsync(Turnos.De("cliente", grupoId), ct).ConfigureAwait(false);
        return await CodigoPropuestoAsync(grupoId, ct).ConfigureAwait(false);
    }

    public async Task<string> CodigoPropuestoAsync(Guid grupoId, CancellationToken ct = default)
    {
        var codigos = await _contexto.Clientes.Where(c => c.Codigo != null).Select(c => c.Codigo!).ToListAsync(ct).ConfigureAwait(false);
        codigos.AddRange(_contexto.Clientes.Local.Where(c => c.Codigo != null).Select(c => c.Codigo!)); // altas aún sin guardar (importación)
        long maximo = 0;
        foreach (var cod in codigos)
        {
            if (long.TryParse(cod, out var n) && n > maximo)
            {
                maximo = n;
            }
        }

        return await _formato.FormatearAsync(grupoId, "cliente", maximo + 1, ct).ConfigureAwait(false);
    }

    public async Task<bool> ExisteCodigoAsync(Guid grupoId, string codigo, Guid? exceptoId, CancellationToken ct = default)
    {
        await _contexto.BloquearAsync(Turnos.De("cliente", grupoId), ct).ConfigureAwait(false);
        return await _contexto.Clientes.AnyAsync(c => c.Codigo == codigo && (exceptoId == null || c.Id != exceptoId), ct).ConfigureAwait(false);
    }

    async Task<IReadOnlyList<Cliente>> IRepositorioClientes.FacturadosAAsync(Guid grupoId, Guid clienteId, CancellationToken ct)
    {
        await _contexto.BloquearAsync(Turnos.De("cliente", grupoId), ct).ConfigureAwait(false);
        return await _contexto.Clientes.Where(c => c.FacturarAId == clienteId).OrderBy(c => c.Nombre).ToListAsync(ct).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<Cliente>> PorCodigoONifAsync(Guid grupoId, IReadOnlyCollection<ReferenciaACliente> referencias, CancellationToken ct = default)
    {
        var suyos = await _contexto.Clientes.AsNoTracking().Where(c => c.Codigo != null || c.NifFiscal != null).Select(c => new { c.Id, c.Codigo, c.NifFiscal }).ToListAsync(ct).ConfigureAwait(false);
        var ids = suyos.Where(c => referencias.Any(r => r.EsSuNif(c.NifFiscal) || r.EsSuCodigo(c.Codigo))).Select(c => c.Id).ToList();
        return await _contexto.Clientes.Where(c => ids.Contains(c.Id)).ToListAsync(ct).ConfigureAwait(false);
    }

    async Task<IReadOnlyDictionary<Guid, string>> IConsultaClientes.NombresAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct) => ids.Count == 0 ? new Dictionary<Guid, string>()
        : await _contexto.Clientes.Where(c => ids.Contains(c.Id)).Select(c => new { c.Id, c.Nombre }).ToDictionaryAsync(c => c.Id, c => c.Nombre, ct).ConfigureAwait(false);

    async Task<IReadOnlyList<ClienteFacturadoAOtro>> IConsultaClientes.FacturadosAAsync(Guid clienteId, CancellationToken ct) =>
        await _contexto.Clientes.AsNoTracking().Where(c => c.FacturarAId == clienteId).OrderBy(c => c.Nombre)
            .Select(c => new ClienteFacturadoAOtro(c.Id, c.Codigo, c.Nombre, c.Direccion.Poblacion, c.Activo)).ToListAsync(ct).ConfigureAwait(false);

    public async Task<ClienteDto?> ObtenerAsync(Guid clienteId, CancellationToken ct = default)
    {
        var cliente = await _contexto.Clientes.SingleOrDefaultAsync(c => c.Id == clienteId, ct).ConfigureAwait(false);
        if (cliente is null)
        {
            return null;
        }

        return (await VistasClientes.DeAsync(_contexto, [cliente], ct).ConfigureAwait(false))[0];
    }

    async Task<CreditoClienteDto?> IConsultaCreditoClientes.ObtenerAsync(Guid clienteId, DateOnly hoy, CancellationToken ct)
    {
        var cliente = await _contexto.Clientes.AsNoTracking().SingleOrDefaultAsync(c => c.Id == clienteId, ct).ConfigureAwait(false);
        return cliente is null ? null : CreditoClienteDto.Desde(cliente, hoy, conHistorial: true);
    }

    async Task<IReadOnlyList<CreditoClienteDto>> IConsultaCreditoClientes.ListarAsync(Guid grupoId, DateOnly hoy, CancellationToken ct)
    {
        var clientes = await _contexto.Clientes.AsNoTracking().OrderBy(c => c.Nombre).ToListAsync(ct).ConfigureAwait(false);
        return clientes.Select(c => CreditoClienteDto.Desde(c, hoy, conHistorial: false)).ToList();
    }

    public async Task<IReadOnlyList<ClienteDto>> ListarAsync(Guid grupoId, bool incluirInactivos = false, IReadOnlyCollection<Guid>? actividadesPermitidas = null, CancellationToken ct = default)
    {
        var consulta = _contexto.Clientes.AsQueryable();
        if (!incluirInactivos)
        {
            consulta = consulta.Where(c => c.Activo);
        }

        consulta = FiltrarPorActividad(consulta, actividadesPermitidas);

        var clientes = await consulta.OrderBy(c => c.Nombre).ToListAsync(ct).ConfigureAwait(false);
        return await VistasClientes.DeAsync(_contexto, clientes, ct).ConfigureAwait(false);
    }

    public async Task<PaginaResultado<ClienteDto>> BuscarAsync(Guid grupoId, FiltroTerceros filtro, Paginacion paginacion, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(filtro);
        ArgumentNullException.ThrowIfNull(paginacion);

        var consulta = _contexto.Clientes.AsQueryable();
        if (!filtro.IncluirInactivos)
        {
            consulta = consulta.Where(c => c.Activo);
        }

        if (!string.IsNullOrWhiteSpace(filtro.Texto))
        {
            var patron = $"%{filtro.Texto.Trim()}%";
            consulta = consulta.Where(c =>
                EF.Functions.ILike(c.Nombre, patron) ||
                (c.NombreComercial != null && EF.Functions.ILike(c.NombreComercial, patron)) ||
                (c.Codigo != null && EF.Functions.ILike(c.Codigo, patron)) ||
                (c.NifFiscal != null && EF.Functions.ILike(c.NifFiscal, patron)) ||
                (c.NifIva != null && EF.Functions.ILike(c.NifIva, patron)) ||
                (c.Email != null && EF.Functions.ILike(c.Email, patron)));
        }

        consulta = FiltrarPorActividad(consulta, filtro.ActividadesPermitidas);

        var total = await consulta.CountAsync(ct).ConfigureAwait(false);
        var clientes = await consulta
            .OrderBy(c => c.Nombre)
            .Skip(paginacion.Saltar).Take(paginacion.TamanoPagina)
            .ToListAsync(ct).ConfigureAwait(false);
        return PaginaResultado<ClienteDto>.Crear(await VistasClientes.DeAsync(_contexto, clientes, ct).ConfigureAwait(false), total, paginacion);
    }

    // Visibilidad por actividad (área Ventas): null => sin restricción; con conjunto => solo esas
    // actividades más los clientes sin actividad (visibles siempre).
    private static IQueryable<Cliente> FiltrarPorActividad(IQueryable<Cliente> consulta, IReadOnlyCollection<Guid>? actividadesPermitidas)
    {
        if (actividadesPermitidas is null)
        {
            return consulta;
        }

        var ids = actividadesPermitidas as IReadOnlyList<Guid> ?? actividadesPermitidas.ToList();
        return consulta.Where(c => c.ActividadNegocioId == null || ids.Contains(c.ActividadNegocioId.Value));
    }
}

internal sealed class ConfiguracionProveedor : IEntityTypeConfiguration<Proveedor>
{
    public void Configure(EntityTypeBuilder<Proveedor> builder)
    {
        builder.ToTable("proveedor");
        builder.HasKey(p => p.Id);
        builder.Property(p => p.Id).HasColumnName("id");
        builder.Property(p => p.GrupoId).HasColumnName("grupo_id").IsRequired();
        builder.Property(p => p.Nombre).HasColumnName("nombre").HasMaxLength(Proveedor.LongitudMaximaNombre).IsRequired();
        builder.Property(p => p.NombreComercial).HasColumnName("nombre_comercial").HasMaxLength(Proveedor.LongitudMaximaNombreComercial);
        builder.Property(p => p.Codigo).HasColumnName("codigo").HasMaxLength(Proveedor.LongitudMaximaCodigo);
        builder.Property(p => p.EsAcreedor).HasColumnName("es_acreedor").IsRequired();
        builder.Property(p => p.TipoAcreedor).HasColumnName("tipo_acreedor").HasMaxLength(20).HasConversion<string>();
        builder.Property(p => p.NifFiscal).HasColumnName("nif_fiscal").HasMaxLength(20);
        builder.Property(p => p.Email).HasColumnName("email").HasMaxLength(254);
        builder.OwnsOne(p => p.Direccion, d =>
        {
            d.Property(x => x.Calle).HasColumnName("direccion_calle").HasMaxLength(200);
            d.Property(x => x.CodigoPostal).HasColumnName("direccion_cp").HasMaxLength(10);
            d.Property(x => x.Poblacion).HasColumnName("direccion_poblacion").HasMaxLength(120);
            d.Property(x => x.Provincia).HasColumnName("direccion_provincia").HasMaxLength(120);
            d.Property(x => x.Pais).HasColumnName("direccion_pais").HasMaxLength(2);
        });
        builder.Property(p => p.PorcentajeIrpfDefecto).HasColumnName("irpf_defecto").HasColumnType("numeric(5,2)").IsRequired();
        builder.Property(p => p.FormaPago).HasColumnName("forma_pago").HasMaxLength(20).HasConversion<string>().IsRequired();
        builder.Property(p => p.NifIva).HasColumnName("nif_iva").HasMaxLength(20);
        builder.Property(p => p.Tipo).HasColumnName("tipo").HasMaxLength(Proveedor.LongitudMaximaTipo);
        builder.Property(p => p.FormaPagoDefectoId).HasColumnName("forma_pago_defecto_id");
        builder.Property(p => p.ActividadNegocioId).HasColumnName("actividad_negocio_id");
        builder.Property(p => p.LimiteRiesgo).HasColumnName("limite_riesgo").HasColumnType("numeric(14,2)");
        builder.Property(p => p.ClaveRetencion).HasColumnName("clave_retencion").HasMaxLength(3);
        builder.Property(p => p.DescuentoProntoPago).HasColumnName("descuento_pronto_pago").HasColumnType("numeric(5,2)").IsRequired();
        builder.Property(p => p.Portes).HasColumnName("portes").HasMaxLength(10).HasConversion<string>().IsRequired();
        builder.Property(p => p.Incoterm).HasColumnName("incoterm").HasMaxLength(3);
        builder.Property(p => p.TransportistaHabitualId).HasColumnName("transportista_habitual_id");
        builder.Property(p => p.PlazoEntregaDias).HasColumnName("plazo_entrega_dias");
        builder.Property(p => p.PedidoMinimo).HasColumnName("pedido_minimo").HasColumnType("numeric(14,2)");
        builder.Property(p => p.Divisa).HasColumnName("divisa").HasMaxLength(3);
        builder.Property(p => p.Idioma).HasColumnName("idioma").HasMaxLength(2);
        builder.Property(p => p.ObservacionesDocumentos).HasColumnName("observaciones_documentos").HasMaxLength(Proveedor.LongitudMaximaObservacionesDocumentos);
        builder.Property(p => p.Observaciones).HasColumnName("observaciones").HasMaxLength(Proveedor.LongitudMaximaObservaciones);
        builder.Property(p => p.RegimenIva).HasColumnName("regimen_iva").HasMaxLength(25).HasConversion<string>().IsRequired();
        builder.Property(p => p.CodigoIvaDefecto).HasColumnName("codigo_iva_defecto").HasMaxLength(Proveedor.LongitudMaximaCodigoIva);
        builder.Property(p => p.CriterioCaja).HasColumnName("criterio_caja").IsRequired();
        builder.Property(p => p.ExcluirModelo347).HasColumnName("excluir_modelo_347").IsRequired();
        builder.Property(p => p.SujetoId).HasColumnName("sujeto_id");
        builder.Property(p => p.Activo).HasColumnName("activo").IsRequired();
        builder.Property(p => p.FechaBaja).HasColumnName("fecha_baja");
        builder.Property(p => p.CreadoEn).HasColumnName("creado_en").IsRequired();
        builder.Property(p => p.ActualizadoEn).HasColumnName("actualizado_en").IsRequired();

        builder.HasIndex(p => new { p.GrupoId, p.Nombre }).HasDatabaseName("ix_proveedor_grupo_nombre");
        builder.HasIndex(p => new { p.GrupoId, p.Codigo }).IsUnique().HasDatabaseName("ux_proveedor_grupo_codigo");
        builder.Ignore(p => p.EventosDominio);
    }
}

internal sealed class RepositorioProveedores : IRepositorioProveedores, IConsultaProveedores
{
    private readonly TercerosDbContext _contexto;
    private readonly AlxorCore.Nucleo.Aplicacion.IFormatoCodigos _formato;

    public RepositorioProveedores(TercerosDbContext contexto, AlxorCore.Nucleo.Aplicacion.IFormatoCodigos formato)
    {
        _contexto = contexto;
        _formato = formato;
    }

    async Task<IReadOnlyDictionary<Guid, string>> IConsultaProveedores.NombresAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct) => ids.Count == 0 ? new Dictionary<Guid, string>()
        : await _contexto.Proveedores.Where(p => ids.Contains(p.Id)).Select(p => new { p.Id, p.Nombre }).ToDictionaryAsync(p => p.Id, p => p.Nombre, ct).ConfigureAwait(false);

    async Task<IReadOnlyList<ProveedorIdentificado>> IConsultaProveedores.IdentificarAsync(IReadOnlyCollection<string> nifs, string? correo, CancellationToken ct)
    {
        // Un NIF español puede estar escrito con el «ES» delante, en el documento o en la ficha.
        var buscados = nifs.SelectMany(n => n.Length == 9 ? new[] { n, $"ES{n}" } : n.Length == 11 && n.StartsWith("ES", StringComparison.Ordinal) ? [n, n[2..]] : [n]).Distinct(StringComparer.Ordinal).ToList();
        var direccion = CorreoElectronico.EsValido(correo) ? CorreoElectronico.Normalizar(correo)!.Replace(@"\", @"\\", StringComparison.Ordinal).Replace("%", @"\%", StringComparison.Ordinal).Replace("_", @"\_", StringComparison.Ordinal) : null;
        var suyos = await _contexto.Proveedores.AsNoTracking()
            .Where(p => (p.NifFiscal != null && buscados.Contains(p.NifFiscal)) || (p.NifIva != null && buscados.Contains(p.NifIva))
                || (direccion != null && _contexto.EmailsSujeto.Any(e => e.SujetoId == p.SujetoId && EF.Functions.ILike(e.Email, direccion, @"\"))))
            .Select(p => new { p.Id, p.Nombre, p.NifFiscal, p.NifIva, p.Activo }).ToListAsync(ct).ConfigureAwait(false);
        return suyos.ConvertAll(p => new ProveedorIdentificado(p.Id, p.Nombre, p.NifFiscal is { } f && buscados.Contains(f) ? f : p.NifIva is { } i && buscados.Contains(i) ? i : null, p.NifFiscal is not null || p.NifIva is not null, p.Activo));
    }

    public Task<Proveedor?> ObtenerPorIdAsync(Guid id, CancellationToken ct = default) =>
        _contexto.Proveedores.SingleOrDefaultAsync(p => p.Id == id, ct);

    public void Agregar(Proveedor proveedor) => _contexto.Proveedores.Add(proveedor);

    public void Eliminar(Proveedor proveedor) => _contexto.Proveedores.Remove(proveedor);

    public async Task<string> SiguienteCodigoAsync(Guid grupoId, CancellationToken ct = default)
    {
        await _contexto.BloquearAsync(Turnos.De("proveedor", grupoId), ct).ConfigureAwait(false);
        return await CodigoPropuestoAsync(grupoId, ct).ConfigureAwait(false);
    }

    public async Task<string> CodigoPropuestoAsync(Guid grupoId, CancellationToken ct = default)
    {
        var codigos = await _contexto.Proveedores.Where(p => p.Codigo != null).Select(p => p.Codigo!).ToListAsync(ct).ConfigureAwait(false);
        codigos.AddRange(_contexto.Proveedores.Local.Where(p => p.Codigo != null).Select(p => p.Codigo!)); // altas aún sin guardar (importación)
        long maximo = 0;
        foreach (var cod in codigos)
        {
            if (long.TryParse(cod, out var n) && n > maximo)
            {
                maximo = n;
            }
        }

        return await _formato.FormatearAsync(grupoId, "proveedor", maximo + 1, ct).ConfigureAwait(false);
    }

    public async Task<bool> ExisteCodigoAsync(Guid grupoId, string codigo, Guid? exceptoId, CancellationToken ct = default)
    {
        await _contexto.BloquearAsync(Turnos.De("proveedor", grupoId), ct).ConfigureAwait(false);
        return await _contexto.Proveedores.AnyAsync(p => p.Codigo == codigo && (exceptoId == null || p.Id != exceptoId), ct).ConfigureAwait(false);
    }

    public async Task<ProveedorDto?> ObtenerAsync(Guid proveedorId, CancellationToken ct = default)
    {
        var proveedor = await _contexto.Proveedores.SingleOrDefaultAsync(p => p.Id == proveedorId, ct).ConfigureAwait(false);
        if (proveedor is null)
        {
            return null;
        }

        return (await VistasAsync([proveedor], ct).ConfigureAwait(false))[0];
    }

    // La vista de cada proveedor lleva su IBAN de pagos y, si con él se le compra a un agricultor, ese agricultor (su parte
    // fiscal se lleva desde el agricultor: la ficha la bloquea, también al abrirla desde la lista).
    private async Task<List<ProveedorDto>> VistasAsync(IReadOnlyList<Proveedor> proveedores, CancellationToken ct)
    {
        var ibanes = await CuentasPredeterminadas.IbanesAsync(_contexto, proveedores.Select(p => p.SujetoId), UsoCuentaBancaria.Pagos, ct).ConfigureAwait(false);
        var ids = proveedores.Select(p => p.Id).ToList();
        var agricultores = await _contexto.Agricultores.AsNoTracking()
            .Where(a => a.ProveedorId != null && ids.Contains(a.ProveedorId.Value))
            .ToDictionaryAsync(a => a.ProveedorId!.Value, ct).ConfigureAwait(false);
        return proveedores.Select(p => ProveedorDto.Desde(p, CuentasPredeterminadas.De(ibanes, p.SujetoId), agricultores.GetValueOrDefault(p.Id))).ToList();
    }

    public async Task<IReadOnlyList<ProveedorDto>> ListarAsync(Guid grupoId, bool incluirInactivos = false, IReadOnlyCollection<Guid>? actividadesPermitidas = null, CancellationToken ct = default)
    {
        var consulta = _contexto.Proveedores.AsQueryable();
        if (!incluirInactivos)
        {
            consulta = consulta.Where(p => p.Activo);
        }

        consulta = FiltrarPorActividad(consulta, actividadesPermitidas);

        var proveedores = await consulta.OrderBy(p => p.Nombre).ToListAsync(ct).ConfigureAwait(false);
        return await VistasAsync(proveedores, ct).ConfigureAwait(false);
    }

    public async Task<PaginaResultado<ProveedorDto>> BuscarAsync(Guid grupoId, FiltroTerceros filtro, Paginacion paginacion, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(filtro);
        ArgumentNullException.ThrowIfNull(paginacion);

        var consulta = _contexto.Proveedores.AsQueryable();
        if (!filtro.IncluirInactivos)
        {
            consulta = consulta.Where(p => p.Activo);
        }

        if (filtro.EsAcreedor is { } acreedor)
        {
            consulta = consulta.Where(p => p.EsAcreedor == acreedor);
        }

        if (filtro.TipoAcreedor is { } tipoAcreedor)
        {
            consulta = consulta.Where(p => p.TipoAcreedor == tipoAcreedor);
        }

        if (!string.IsNullOrWhiteSpace(filtro.Texto))
        {
            var patron = $"%{filtro.Texto.Trim()}%";
            consulta = consulta.Where(p =>
                EF.Functions.ILike(p.Nombre, patron) ||
                (p.NombreComercial != null && EF.Functions.ILike(p.NombreComercial, patron)) ||
                (p.Codigo != null && EF.Functions.ILike(p.Codigo, patron)) ||
                (p.NifFiscal != null && EF.Functions.ILike(p.NifFiscal, patron)) ||
                (p.NifIva != null && EF.Functions.ILike(p.NifIva, patron)) ||
                (p.Email != null && EF.Functions.ILike(p.Email, patron)));
        }

        consulta = FiltrarPorActividad(consulta, filtro.ActividadesPermitidas);

        var total = await consulta.CountAsync(ct).ConfigureAwait(false);
        var proveedores = await consulta
            .OrderBy(p => p.Nombre)
            .Skip(paginacion.Saltar).Take(paginacion.TamanoPagina)
            .ToListAsync(ct).ConfigureAwait(false);
        return PaginaResultado<ProveedorDto>.Crear(await VistasAsync(proveedores, ct).ConfigureAwait(false), total, paginacion);
    }

    // Visibilidad por actividad (área Compras): null => sin restricción; con conjunto => solo esas
    // actividades más los proveedores sin actividad (visibles siempre).
    private static IQueryable<Proveedor> FiltrarPorActividad(IQueryable<Proveedor> consulta, IReadOnlyCollection<Guid>? actividadesPermitidas)
    {
        if (actividadesPermitidas is null)
        {
            return consulta;
        }

        var ids = actividadesPermitidas as IReadOnlyList<Guid> ?? actividadesPermitidas.ToList();
        return consulta.Where(p => p.ActividadNegocioId == null || ids.Contains(p.ActividadNegocioId.Value));
    }
}

internal sealed class ConfiguracionAgricultor : IEntityTypeConfiguration<Agricultor>
{
    public void Configure(EntityTypeBuilder<Agricultor> builder)
    {
        builder.ToTable("agricultor");
        builder.HasKey(a => a.Id);
        builder.Property(a => a.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(a => a.GrupoId).HasColumnName("grupo_id").IsRequired();
        builder.Property(a => a.Nombre).HasColumnName("nombre").HasMaxLength(Agricultor.LongitudMaximaNombre).IsRequired();
        builder.Property(a => a.NombreComercial).HasColumnName("nombre_comercial").HasMaxLength(Agricultor.LongitudMaximaNombreComercial);
        builder.Property(a => a.Codigo).HasColumnName("codigo").HasMaxLength(Agricultor.LongitudMaximaCodigo);
        builder.Property(a => a.NifFiscal).HasColumnName("nif_fiscal").HasMaxLength(20);
        builder.Property(a => a.Email).HasColumnName("email").HasMaxLength(254);
        builder.OwnsOne(a => a.Direccion, d =>
        {
            d.Property(x => x.Calle).HasColumnName("direccion_calle").HasMaxLength(200);
            d.Property(x => x.CodigoPostal).HasColumnName("direccion_cp").HasMaxLength(10);
            d.Property(x => x.Poblacion).HasColumnName("direccion_poblacion").HasMaxLength(120);
            d.Property(x => x.Provincia).HasColumnName("direccion_provincia").HasMaxLength(120);
            d.Property(x => x.Pais).HasColumnName("direccion_pais").HasMaxLength(2);
        });
        builder.Property(a => a.PorcentajeIrpfDefecto).HasColumnName("irpf_defecto").HasColumnType("numeric(5,2)").IsRequired();
        builder.Property(a => a.EsSocio).HasColumnName("es_socio").IsRequired();
        builder.Property(a => a.NumeroSocio).HasColumnName("numero_socio").HasMaxLength(Agricultor.LongitudMaximaNumeroSocio);
        builder.Property(a => a.FechaAlta).HasColumnName("fecha_alta");
        builder.Property(a => a.ActividadNegocioId).HasColumnName("actividad_negocio_id");
        builder.Property(a => a.SujetoId).HasColumnName("sujeto_id");
        builder.Property(a => a.Regimen).HasColumnName("regimen").HasMaxLength(10).HasConversion<string>().IsRequired();
        builder.Property(a => a.CodigoImpuesto).HasColumnName("codigo_impuesto").HasMaxLength(Agricultor.LongitudMaximaCodigoImpuesto).IsRequired();
        builder.Property(a => a.ClaveRetencion).HasColumnName("clave_retencion").HasMaxLength(3);
        builder.Property(a => a.AutofacturacionDesde).HasColumnName("autofacturacion_desde");
        builder.Property(a => a.ProveedorId).HasColumnName("proveedor_id");
        builder.Property(a => a.FechaBajaSocio).HasColumnName("fecha_baja_socio");
        builder.Property(a => a.Observaciones).HasColumnName("observaciones").HasMaxLength(Agricultor.LongitudMaximaObservaciones);
        builder.Property(a => a.Activo).HasColumnName("activo").IsRequired();
        builder.Property(a => a.FechaBaja).HasColumnName("fecha_baja");
        builder.Property(a => a.CreadoEn).HasColumnName("creado_en").IsRequired();
        builder.Property(a => a.ActualizadoEn).HasColumnName("actualizado_en").IsRequired();

        builder.HasIndex(a => new { a.GrupoId, a.Nombre }).HasDatabaseName("ix_agricultor_grupo_nombre");
        builder.HasIndex(a => new { a.GrupoId, a.Codigo }).IsUnique().HasDatabaseName("ux_agricultor_grupo_codigo");
        // Con una ficha de proveedor se compra a un solo agricultor.
        builder.HasIndex(a => a.ProveedorId).IsUnique().HasFilter("proveedor_id IS NOT NULL").HasDatabaseName("ux_agricultor_proveedor");
        builder.Ignore(a => a.EventosDominio);
    }
}

internal sealed class RepositorioAgricultores : IRepositorioAgricultores, IConsultaAgricultores
{
    private readonly TercerosDbContext _contexto;
    private readonly AlxorCore.Nucleo.Aplicacion.IFormatoCodigos _formato;

    public RepositorioAgricultores(TercerosDbContext contexto, AlxorCore.Nucleo.Aplicacion.IFormatoCodigos formato)
    {
        _contexto = contexto;
        _formato = formato;
    }

    public Task<Agricultor?> ObtenerPorIdAsync(Guid id, CancellationToken ct = default) =>
        _contexto.Agricultores.SingleOrDefaultAsync(a => a.Id == id, ct);

    public void Agregar(Agricultor agricultor) => _contexto.Agricultores.Add(agricultor);

    public void Eliminar(Agricultor agricultor) => _contexto.Agricultores.Remove(agricultor);

    public async Task<string> SiguienteCodigoAsync(Guid grupoId, CancellationToken ct = default)
    {
        await _contexto.BloquearAsync(Turnos.De("agricultor", grupoId), ct).ConfigureAwait(false);
        return await CodigoPropuestoAsync(grupoId, ct).ConfigureAwait(false);
    }

    public async Task<string> CodigoPropuestoAsync(Guid grupoId, CancellationToken ct = default)
    {
        var codigos = await _contexto.Agricultores.Where(a => a.Codigo != null).Select(a => a.Codigo!).ToListAsync(ct).ConfigureAwait(false);
        long maximo = 0;
        foreach (var cod in codigos)
        {
            if (long.TryParse(cod, out var n) && n > maximo)
            {
                maximo = n;
            }
        }

        return await _formato.FormatearAsync(grupoId, "agricultor", maximo + 1, ct).ConfigureAwait(false);
    }

    public async Task<bool> ExisteCodigoAsync(Guid grupoId, string codigo, Guid? exceptoId, CancellationToken ct = default)
    {
        await _contexto.BloquearAsync(Turnos.De("agricultor", grupoId), ct).ConfigureAwait(false);
        return await _contexto.Agricultores.AnyAsync(a => a.Codigo == codigo && (exceptoId == null || a.Id != exceptoId), ct).ConfigureAwait(false);
    }

    public Task<Agricultor?> DeProveedorAsync(Guid proveedorId, CancellationToken ct = default) =>
        _contexto.Agricultores.SingleOrDefaultAsync(a => a.ProveedorId == proveedorId, ct);

    public async Task<AgricultorDto?> ObtenerAsync(Guid agricultorId, CancellationToken ct = default)
    {
        var agricultor = await _contexto.Agricultores.SingleOrDefaultAsync(a => a.Id == agricultorId, ct).ConfigureAwait(false);
        if (agricultor is null)
        {
            return null;
        }

        return (await VistasAsync([agricultor], ct).ConfigureAwait(false))[0];
    }

    /// <summary>Vistas de los agricultores con el IBAN de pagos de su sujeto y la ficha de proveedor con la que se les compra.</summary>
    private async Task<IReadOnlyList<AgricultorDto>> VistasAsync(IReadOnlyList<Agricultor> agricultores, CancellationToken ct)
    {
        var ibanes = await CuentasPredeterminadas.IbanesAsync(_contexto, agricultores.Select(a => a.SujetoId), UsoCuentaBancaria.Pagos, ct).ConfigureAwait(false);
        var ids = agricultores.Where(a => a.ProveedorId != null).Select(a => a.ProveedorId!.Value).Distinct().ToList();
        var proveedores = ids.Count == 0
            ? new Dictionary<Guid, ProveedorDeAgricultorDto>()
            : await _contexto.Proveedores.AsNoTracking().Where(p => ids.Contains(p.Id))
                .Select(p => new ProveedorDeAgricultorDto(p.Id, p.Codigo, p.NombreComercial ?? p.Nombre, p.Activo))
                .ToDictionaryAsync(p => p.Id, ct).ConfigureAwait(false);
        return agricultores.Select(a => AgricultorDto.Desde(a, CuentasPredeterminadas.De(ibanes, a.SujetoId),
            a.ProveedorId is { } id && proveedores.TryGetValue(id, out var p) ? p : null)).ToList();
    }

    public async Task<IReadOnlyList<AgricultorDto>> ListarAsync(Guid grupoId, bool incluirInactivos = false, IReadOnlyCollection<Guid>? actividadesPermitidas = null, CancellationToken ct = default)
    {
        var consulta = _contexto.Agricultores.AsQueryable();
        if (!incluirInactivos)
        {
            consulta = consulta.Where(a => a.Activo);
        }

        consulta = FiltrarPorActividad(consulta, actividadesPermitidas);

        var agricultores = await consulta.OrderBy(a => a.Nombre).ToListAsync(ct).ConfigureAwait(false);
        return await VistasAsync(agricultores, ct).ConfigureAwait(false);
    }

    public async Task<PaginaResultado<AgricultorDto>> BuscarAsync(Guid grupoId, FiltroTerceros filtro, Paginacion paginacion, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(filtro);
        ArgumentNullException.ThrowIfNull(paginacion);

        var consulta = _contexto.Agricultores.AsQueryable();
        if (!filtro.IncluirInactivos)
        {
            consulta = consulta.Where(a => a.Activo);
        }

        if (!string.IsNullOrWhiteSpace(filtro.Texto))
        {
            var patron = $"%{filtro.Texto.Trim()}%";
            consulta = consulta.Where(a =>
                EF.Functions.ILike(a.Nombre, patron) ||
                (a.NombreComercial != null && EF.Functions.ILike(a.NombreComercial, patron)) ||
                (a.Codigo != null && EF.Functions.ILike(a.Codigo, patron)) ||
                (a.NifFiscal != null && EF.Functions.ILike(a.NifFiscal, patron)) ||
                (a.NumeroSocio != null && EF.Functions.ILike(a.NumeroSocio, patron)) ||
                (a.Email != null && EF.Functions.ILike(a.Email, patron)));
        }

        consulta = FiltrarPorActividad(consulta, filtro.ActividadesPermitidas);

        var total = await consulta.CountAsync(ct).ConfigureAwait(false);
        var agricultores = await consulta
            .OrderBy(a => a.Nombre)
            .Skip(paginacion.Saltar).Take(paginacion.TamanoPagina)
            .ToListAsync(ct).ConfigureAwait(false);
        return PaginaResultado<AgricultorDto>.Crear(await VistasAsync(agricultores, ct).ConfigureAwait(false), total, paginacion);
    }

    private static IQueryable<Agricultor> FiltrarPorActividad(IQueryable<Agricultor> consulta, IReadOnlyCollection<Guid>? actividadesPermitidas)
    {
        if (actividadesPermitidas is null)
        {
            return consulta;
        }

        var ids = actividadesPermitidas as IReadOnlyList<Guid> ?? actividadesPermitidas.ToList();
        return consulta.Where(a => a.ActividadNegocioId == null || ids.Contains(a.ActividadNegocioId.Value));
    }
}

internal sealed class ConfiguracionTransportista : IEntityTypeConfiguration<Transportista>
{
    public void Configure(EntityTypeBuilder<Transportista> builder)
    {
        builder.ToTable("transportista");
        builder.HasKey(t => t.Id);
        builder.Property(t => t.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(t => t.GrupoId).HasColumnName("grupo_id").IsRequired();
        builder.Property(t => t.Codigo).HasColumnName("codigo").HasMaxLength(Transportista.LongitudMaximaCodigo);
        builder.Property(t => t.Nombre).HasColumnName("nombre").HasMaxLength(Transportista.LongitudMaximaNombre).IsRequired();
        builder.Property(t => t.NifFiscal).HasColumnName("nif_fiscal").HasMaxLength(Transportista.LongitudMaximaNif);
        builder.Property(t => t.SujetoId).HasColumnName("sujeto_id");
        builder.Property(t => t.Tipo).HasColumnName("tipo").HasMaxLength(10).HasConversion<string>().IsRequired();
        builder.Property(t => t.Telefono).HasColumnName("telefono").HasMaxLength(Transportista.LongitudMaximaTelefono);
        builder.Property(t => t.Email).HasColumnName("email").HasMaxLength(Transportista.LongitudMaximaEmail);
        builder.OwnsOne(t => t.Direccion, d =>
        {
            d.Property(x => x.Calle).HasColumnName("direccion_calle").HasMaxLength(200).IsRequired().HasDefaultValue(string.Empty);
            d.Property(x => x.CodigoPostal).HasColumnName("direccion_cp").HasMaxLength(10).IsRequired().HasDefaultValue(string.Empty);
            d.Property(x => x.Poblacion).HasColumnName("direccion_poblacion").HasMaxLength(120).IsRequired().HasDefaultValue(string.Empty);
            d.Property(x => x.Provincia).HasColumnName("direccion_provincia").HasMaxLength(120).IsRequired().HasDefaultValue(string.Empty);
            d.Property(x => x.Pais).HasColumnName("direccion_pais").HasMaxLength(2).IsRequired().HasDefaultValue("ES");
        });
        builder.Navigation(t => t.Direccion).IsRequired();
        builder.Property(t => t.Autorizacion).HasColumnName("autorizacion").HasMaxLength(Transportista.LongitudMaximaAutorizacion);
        builder.Property(t => t.ProveedorId).HasColumnName("proveedor_id");
        builder.Property(t => t.Observaciones).HasColumnName("observaciones").HasMaxLength(Transportista.LongitudMaximaObservaciones);
        builder.Property(t => t.Activo).HasColumnName("activo").IsRequired();
        builder.Property(t => t.FechaBaja).HasColumnName("fecha_baja");
        builder.Property(t => t.CreadoEn).HasColumnName("creado_en").IsRequired();
        builder.Property(t => t.ActualizadoEn).HasColumnName("actualizado_en").IsRequired();
        builder.OwnsMany(t => t.Vehiculos, v =>
        {
            v.ToTable("transportista_vehiculo");
            v.WithOwner().HasForeignKey("transportista_id");
            v.HasKey(x => x.Id);
            v.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
            v.Property(x => x.Matricula).HasColumnName("matricula").HasMaxLength(VehiculoTransportista.LongitudMaximaMatricula).IsRequired();
            v.Property(x => x.Tipo).HasColumnName("tipo").HasMaxLength(15).HasConversion<string>().IsRequired();
            v.Property(x => x.MarcaModelo).HasColumnName("marca_modelo").HasMaxLength(VehiculoTransportista.LongitudMaximaMarcaModelo);
            v.Property(x => x.TaraKg).HasColumnName("tara_kg");
            v.Property(x => x.MmaKg).HasColumnName("mma_kg");
            v.Property(x => x.Refrigerado).HasColumnName("refrigerado").IsRequired();
            v.Property(x => x.EquipoAdr).HasColumnName("equipo_adr").IsRequired().HasDefaultValue(false);
            v.Property(x => x.Activo).HasColumnName("activo").IsRequired();
            v.Ignore(x => x.CargaUtilKg);
            v.HasIndex("transportista_id", nameof(VehiculoTransportista.Matricula)).IsUnique().HasDatabaseName("ux_transportista_vehiculo_matricula");
        });
        builder.Navigation(t => t.Vehiculos).UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.OwnsMany(t => t.Conductores, c =>
        {
            c.ToTable("transportista_conductor");
            c.WithOwner().HasForeignKey("transportista_id");
            c.HasKey(x => x.Id);
            c.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
            c.Property(x => x.Nombre).HasColumnName("nombre").HasMaxLength(ConductorTransportista.LongitudMaximaNombre).IsRequired();
            c.Property(x => x.Documento).HasColumnName("documento").HasMaxLength(ConductorTransportista.LongitudMaximaDocumento);
            c.Property(x => x.Telefono).HasColumnName("telefono").HasMaxLength(ConductorTransportista.LongitudMaximaTelefono);
            c.Property(x => x.Permiso).HasColumnName("permiso").HasMaxLength(ConductorTransportista.LongitudMaximaPermiso);
            c.Property(x => x.AdrHasta).HasColumnName("adr_hasta");
            c.Property(x => x.Activo).HasColumnName("activo").IsRequired();
            c.HasIndex("transportista_id").HasDatabaseName("ix_transportista_conductor_transportista");
        });
        builder.Navigation(t => t.Conductores).UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.HasIndex(t => new { t.GrupoId, t.Codigo }).IsUnique().HasDatabaseName("ux_transportista_grupo_codigo");
        builder.HasIndex(t => new { t.GrupoId, t.Nombre }).HasDatabaseName("ix_transportista_grupo_nombre");
        builder.HasIndex(t => t.SujetoId).HasDatabaseName("ix_transportista_sujeto");
        builder.Ignore(t => t.EventosDominio);
    }
}

internal sealed class RepositorioTransportistas : IRepositorioTransportistas
{
    private readonly TercerosDbContext _contexto;
    private readonly AlxorCore.Nucleo.Aplicacion.IFormatoCodigos _formato;

    public RepositorioTransportistas(TercerosDbContext contexto, AlxorCore.Nucleo.Aplicacion.IFormatoCodigos formato)
    {
        _contexto = contexto;
        _formato = formato;
    }

    public async Task<IReadOnlyList<Transportista>> ListarAsync(Guid grupoId, bool soloActivos, CancellationToken ct = default)
    {
        var consulta = _contexto.Transportistas.AsQueryable();
        if (soloActivos)
        {
            consulta = consulta.Where(t => t.Activo);
        }

        return await consulta.ToListAsync(ct).ConfigureAwait(false);
    }

    public Task<Transportista?> ObtenerPorIdAsync(Guid id, CancellationToken ct = default) =>
        _contexto.Transportistas.SingleOrDefaultAsync(t => t.Id == id, ct);

    public Task<bool> ExisteNombreAsync(Guid grupoId, string nombre, Guid? exceptoId, CancellationToken ct = default)
    {
        // Comparación exacta sin distinguir mayúsculas: los comodines del ILIKE se escapan.
        var patron = nombre.Trim().Replace("\\", "\\\\", StringComparison.Ordinal).Replace("%", "\\%", StringComparison.Ordinal).Replace("_", "\\_", StringComparison.Ordinal);
        return _contexto.Transportistas.AnyAsync(t => EF.Functions.ILike(t.Nombre, patron, "\\") && (exceptoId == null || t.Id != exceptoId), ct);
    }

    public async Task<bool> ExisteCodigoAsync(Guid grupoId, string codigo, Guid? exceptoId, CancellationToken ct = default)
    {
        await _contexto.BloquearAsync(Turnos.De("transportista", grupoId), ct).ConfigureAwait(false);
        return await _contexto.Transportistas.AnyAsync(t => t.Codigo == codigo && (exceptoId == null || t.Id != exceptoId), ct).ConfigureAwait(false);
    }

    public async Task<string> SiguienteCodigoAsync(Guid grupoId, CancellationToken ct = default)
    {
        await _contexto.BloquearAsync(Turnos.De("transportista", grupoId), ct).ConfigureAwait(false);
        return await CodigoPropuestoAsync(grupoId, ct).ConfigureAwait(false);
    }

    public async Task<string> CodigoPropuestoAsync(Guid grupoId, CancellationToken ct = default)
    {
        var codigos = await _contexto.Transportistas.Where(t => t.Codigo != null).Select(t => t.Codigo!).ToListAsync(ct).ConfigureAwait(false);
        long maximo = 0;
        foreach (var cod in codigos)
        {
            if (long.TryParse(cod, out var n) && n > maximo)
            {
                maximo = n;
            }
        }

        // El correlativo no puede chocar con un código alfanumérico que ya sea un número formateado.
        var siguiente = maximo + 1;
        string candidato;
        do
        {
            candidato = await _formato.FormatearAsync(grupoId, "transportista", siguiente++, ct).ConfigureAwait(false);
        }
        while (codigos.Contains(candidato, StringComparer.Ordinal));

        return candidato;
    }

    public async Task<IReadOnlyDictionary<Guid, UsoMaestroTransportista>> UsosAsync(CancellationToken ct = default)
    {
        var rutas = await _contexto.ZonasReparto.AsNoTracking().Where(z => z.TransportistaId != null)
            .GroupBy(z => z.TransportistaId!.Value).Select(g => new { g.Key, N = g.Count() })
            .ToDictionaryAsync(x => x.Key, x => x.N, ct).ConfigureAwait(false);
        var clientes = await _contexto.Clientes.AsNoTracking().Where(c => c.TransportistaHabitualId != null)
            .GroupBy(c => c.TransportistaHabitualId!.Value).Select(g => new { g.Key, N = g.Count() })
            .ToDictionaryAsync(x => x.Key, x => x.N, ct).ConfigureAwait(false);
        var proveedores = await _contexto.Proveedores.AsNoTracking().Where(p => p.TransportistaHabitualId != null)
            .GroupBy(p => p.TransportistaHabitualId!.Value).Select(g => new { g.Key, N = g.Count() })
            .ToDictionaryAsync(x => x.Key, x => x.N, ct).ConfigureAwait(false);
        return rutas.Keys.Concat(clientes.Keys).Concat(proveedores.Keys).Distinct()
            .ToDictionary(id => id, id => new UsoMaestroTransportista(rutas.GetValueOrDefault(id), clientes.GetValueOrDefault(id), proveedores.GetValueOrDefault(id)));
    }

    public async Task<IReadOnlyDictionary<Guid, string>> NombresAcreedoresAsync(IReadOnlyCollection<Guid> proveedorIds, CancellationToken ct = default)
    {
        if (proveedorIds.Count == 0)
        {
            return new Dictionary<Guid, string>();
        }

        var ids = proveedorIds.ToList();
        return await _contexto.Proveedores.AsNoTracking().Where(p => ids.Contains(p.Id))
            .Select(p => new { p.Id, Nombre = p.NombreComercial ?? p.Nombre })
            .ToDictionaryAsync(x => x.Id, x => x.Nombre, ct).ConfigureAwait(false);
    }

    public async Task<UsoTransportistaDto> UsoAsync(Guid transportistaId, CancellationToken ct = default)
    {
        var zonas = await _contexto.ZonasReparto.AsNoTracking().Where(z => z.TransportistaId == transportistaId).ToListAsync(ct).ConfigureAwait(false);
        var rutas = zonas.OrderBy(z => z.Orden).ThenBy(z => z.Nombre, StringComparer.CurrentCultureIgnoreCase)
            .Select(z => new RutaDeTransportistaDto(z.Id, z.Codigo, z.Nombre, z.DiasEnTexto(), z.Activa)).ToList();
        var clientes = await _contexto.Clientes.AsNoTracking().Where(c => c.TransportistaHabitualId == transportistaId)
            .OrderBy(c => c.Nombre)
            .Select(c => new TerceroDeTransportistaDto(c.Id, c.Codigo, c.NombreComercial ?? c.Nombre, c.Direccion.Poblacion == "" ? null : c.Direccion.Poblacion, c.Activo))
            .ToListAsync(ct).ConfigureAwait(false);
        var proveedores = await _contexto.Proveedores.AsNoTracking().Where(p => p.TransportistaHabitualId == transportistaId)
            .OrderBy(p => p.Nombre)
            .Select(p => new TerceroDeTransportistaDto(p.Id, p.Codigo, p.NombreComercial ?? p.Nombre, p.Direccion.Poblacion == "" ? null : p.Direccion.Poblacion, p.Activo))
            .ToListAsync(ct).ConfigureAwait(false);
        return new UsoTransportistaDto(rutas, clientes, proveedores);
    }

    public async Task<AsignadosTransportista> AsignadosAsync(Guid transportistaId, CancellationToken ct = default) =>
        new(await _contexto.ZonasReparto.Where(z => z.TransportistaId == transportistaId).ToListAsync(ct).ConfigureAwait(false),
            await _contexto.Clientes.Where(c => c.TransportistaHabitualId == transportistaId).ToListAsync(ct).ConfigureAwait(false),
            await _contexto.Proveedores.Where(p => p.TransportistaHabitualId == transportistaId).ToListAsync(ct).ConfigureAwait(false));

    public void Agregar(Transportista transportista) => _contexto.Transportistas.Add(transportista);

    public void Eliminar(Transportista transportista) => _contexto.Transportistas.Remove(transportista);
}

internal sealed class ConfiguracionZonaReparto : IEntityTypeConfiguration<ZonaReparto>
{
    public void Configure(EntityTypeBuilder<ZonaReparto> builder)
    {
        builder.ToTable("zona_reparto");
        builder.HasKey(z => z.Id);
        builder.Property(z => z.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(z => z.GrupoId).HasColumnName("grupo_id").IsRequired();
        builder.Property(z => z.Nombre).HasColumnName("nombre").HasMaxLength(ZonaReparto.LongitudMaximaNombre).IsRequired();
        builder.Property(z => z.Codigo).HasColumnName("codigo").HasMaxLength(ZonaReparto.LongitudMaximaCodigo);
        builder.Property(z => z.DiasMascara).HasColumnName("dias_reparto").IsRequired().HasDefaultValue(0);
        builder.Ignore(z => z.DiasReparto);
        builder.Property(z => z.Orden).HasColumnName("orden").IsRequired();
        builder.Property(z => z.TransportistaId).HasColumnName("transportista_id");
        builder.Property(z => z.Observaciones).HasColumnName("observaciones").HasMaxLength(ZonaReparto.LongitudMaximaObservaciones);
        builder.Property(z => z.Activa).HasColumnName("activa").IsRequired();
        builder.Property(z => z.CreadoEn).HasColumnName("creado_en").IsRequired();
        builder.Property(z => z.ActualizadoEn).HasColumnName("actualizado_en").IsRequired();

        builder.HasIndex(z => new { z.GrupoId, z.Nombre }).IsUnique().HasDatabaseName("ux_zona_reparto_grupo_nombre");
        builder.Ignore(z => z.EventosDominio);
    }
}

internal sealed class RepositorioZonasReparto : IRepositorioZonasReparto
{
    private readonly TercerosDbContext _contexto;

    public RepositorioZonasReparto(TercerosDbContext contexto) => _contexto = contexto;

    public async Task<IReadOnlyList<ZonaReparto>> ListarAsync(Guid grupoId, bool soloActivas, CancellationToken ct = default)
    {
        var consulta = _contexto.ZonasReparto.AsQueryable();
        if (soloActivas)
        {
            consulta = consulta.Where(z => z.Activa);
        }

        return await consulta.ToListAsync(ct).ConfigureAwait(false);
    }

    public Task<ZonaReparto?> ObtenerPorIdAsync(Guid id, CancellationToken ct = default) =>
        _contexto.ZonasReparto.SingleOrDefaultAsync(z => z.Id == id, ct);

    public Task<bool> ExisteNombreAsync(Guid grupoId, string nombre, Guid? exceptoId, CancellationToken ct = default) =>
        _contexto.ZonasReparto.AnyAsync(z => EF.Functions.ILike(z.Nombre, nombre) && (exceptoId == null || z.Id != exceptoId), ct);

    public async Task<IReadOnlyDictionary<Guid, UsoZonaReparto>> UsosAsync(CancellationToken ct = default)
    {
        var clientes = await _contexto.Clientes.AsNoTracking()
            .Where(c => c.ZonaRepartoId != null)
            .GroupBy(c => c.ZonaRepartoId!.Value)
            .Select(g => new { Zona = g.Key, Total = g.Count() })
            .ToListAsync(ct).ConfigureAwait(false);
        var direcciones = await _contexto.DireccionesSujeto.AsNoTracking()
            .Where(d => d.ZonaRepartoId != null)
            .GroupBy(d => d.ZonaRepartoId!.Value)
            .Select(g => new { Zona = g.Key, Total = g.Count() })
            .ToListAsync(ct).ConfigureAwait(false);

        var porCliente = clientes.ToDictionary(x => x.Zona, x => x.Total);
        var porDireccion = direcciones.ToDictionary(x => x.Zona, x => x.Total);
        return porCliente.Keys.Union(porDireccion.Keys).ToDictionary(
            z => z,
            z => new UsoZonaReparto(porCliente.GetValueOrDefault(z), porDireccion.GetValueOrDefault(z)));
    }

    public async Task<IReadOnlyList<ClienteDeZonaDto>> ClientesAsync(Guid zonaId, CancellationToken ct = default)
    {
        var porFicha = await (
                from c in _contexto.Clientes.AsNoTracking()
                where c.ZonaRepartoId == zonaId
                join s in _contexto.Sujetos.AsNoTracking() on c.SujetoId equals s.Id into sujetos
                from s in sujetos.DefaultIfEmpty()
                select new { c.Id, c.Codigo, c.Nombre, c.Activo, c.Direccion.Calle, c.Direccion.CodigoPostal, c.Direccion.Poblacion, Telefono = s == null ? null : s.Telefono ?? s.Movil })
            .ToListAsync(ct).ConfigureAwait(false);

        var porDireccion = await (
                from d in _contexto.DireccionesSujeto.AsNoTracking()
                where d.ZonaRepartoId == zonaId
                join c in _contexto.Clientes.AsNoTracking() on (Guid?)d.SujetoId equals c.SujetoId
                join s in _contexto.Sujetos.AsNoTracking() on d.SujetoId equals s.Id into sujetos
                from s in sujetos.DefaultIfEmpty()
                select new
                {
                    ClienteId = c.Id, c.Codigo, c.Nombre, c.Activo, DireccionId = d.Id, DireccionNombre = d.Nombre, d.Direccion.Calle, d.Direccion.CodigoPostal, d.Direccion.Poblacion, d.Contacto,
                    Telefono = d.Telefono ?? (s == null ? null : s.Telefono ?? s.Movil), d.Observaciones,
                })
            .ToListAsync(ct).ConfigureAwait(false);

        return porFicha
            .Select(c => new ClienteDeZonaDto(c.Id, c.Codigo, c.Nombre, c.Activo, true, null, null, c.Calle, PoblacionDe(c.CodigoPostal, c.Poblacion), null, c.Telefono, null))
            .Concat(porDireccion.Select(d => new ClienteDeZonaDto(d.ClienteId, d.Codigo, d.Nombre, d.Activo, false, d.DireccionId, d.DireccionNombre,
                d.Calle, PoblacionDe(d.CodigoPostal, d.Poblacion), d.Contacto, d.Telefono, d.Observaciones)))
            .OrderBy(c => c.Nombre, StringComparer.OrdinalIgnoreCase)
            .ThenByDescending(c => c.PorFicha)
            .ThenBy(c => c.DireccionNombre, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static string PoblacionDe(string? codigoPostal, string? poblacion) =>
        string.Join(" ", new[] { codigoPostal, poblacion }.Where(x => !string.IsNullOrWhiteSpace(x)));

    public void Agregar(ZonaReparto zona) => _contexto.ZonasReparto.Add(zona);

    public void Eliminar(ZonaReparto zona) => _contexto.ZonasReparto.Remove(zona);
}

internal sealed class ConfiguracionComercial : IEntityTypeConfiguration<Comercial>
{
    public void Configure(EntityTypeBuilder<Comercial> builder)
    {
        builder.ToTable("comercial");
        builder.HasKey(c => c.Id);
        builder.Property(c => c.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(c => c.GrupoId).HasColumnName("grupo_id").IsRequired();
        builder.Property(c => c.Codigo).HasColumnName("codigo").HasMaxLength(Comercial.LongitudMaximaCodigo);
        builder.Property(c => c.Nombre).HasColumnName("nombre").HasMaxLength(Comercial.LongitudMaximaNombre).IsRequired();
        builder.Property(c => c.NifFiscal).HasColumnName("nif_fiscal").HasMaxLength(Comercial.LongitudMaximaNif);
        builder.Property(c => c.SujetoId).HasColumnName("sujeto_id");
        builder.Property(c => c.Tipo).HasColumnName("tipo").HasMaxLength(10).HasConversion<string>().IsRequired();
        builder.Property(c => c.Email).HasColumnName("email").HasMaxLength(254);
        builder.OwnsOne(c => c.Direccion, d =>
        {
            d.Property(x => x.Calle).HasColumnName("direccion_calle").HasMaxLength(200).IsRequired().HasDefaultValue(string.Empty);
            d.Property(x => x.CodigoPostal).HasColumnName("direccion_cp").HasMaxLength(10).IsRequired().HasDefaultValue(string.Empty);
            d.Property(x => x.Poblacion).HasColumnName("direccion_poblacion").HasMaxLength(120).IsRequired().HasDefaultValue(string.Empty);
            d.Property(x => x.Provincia).HasColumnName("direccion_provincia").HasMaxLength(120).IsRequired().HasDefaultValue(string.Empty);
            d.Property(x => x.Pais).HasColumnName("direccion_pais").HasMaxLength(2).IsRequired().HasDefaultValue("ES");
        });
        builder.Navigation(c => c.Direccion).IsRequired();
        builder.Property(c => c.ComisionPorcentaje).HasColumnName("comision_porcentaje").HasColumnType("numeric(5,2)").IsRequired();
        builder.Property(c => c.Devengo).HasColumnName("devengo").HasMaxLength(12).HasConversion<string>().IsRequired();
        builder.Property(c => c.ResponsableId).HasColumnName("responsable_id");
        builder.Property(c => c.ProveedorId).HasColumnName("proveedor_id");
        builder.Property(c => c.Observaciones).HasColumnName("observaciones").HasMaxLength(Comercial.LongitudMaximaObservaciones);
        builder.Property(c => c.Activo).HasColumnName("activo").IsRequired();
        builder.Property(c => c.FechaBaja).HasColumnName("fecha_baja");
        builder.Property(c => c.CreadoEn).HasColumnName("creado_en").IsRequired();
        builder.Property(c => c.ActualizadoEn).HasColumnName("actualizado_en").IsRequired();
        builder.OwnsMany(c => c.Comisiones, m =>
        {
            m.ToTable("comercial_comision");
            m.WithOwner().HasForeignKey("comercial_id");
            m.HasKey(x => x.Id);
            m.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
            m.Property(x => x.ClienteId).HasColumnName("cliente_id");
            m.Property(x => x.FamiliaId).HasColumnName("familia_id");
            m.Property(x => x.Porcentaje).HasColumnName("porcentaje").HasColumnType("numeric(5,2)").IsRequired();
            m.HasIndex(x => x.ClienteId).HasDatabaseName("ix_comercial_comision_cliente");
        });
        builder.Navigation(c => c.Comisiones).UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.HasIndex(c => new { c.GrupoId, c.Codigo }).IsUnique().HasDatabaseName("ux_comercial_grupo_codigo");
        builder.HasIndex(c => new { c.GrupoId, c.Nombre }).HasDatabaseName("ix_comercial_grupo_nombre");
        builder.HasIndex(c => c.SujetoId).HasDatabaseName("ix_comercial_sujeto");
        builder.Ignore(c => c.EventosDominio);
    }
}

internal sealed class RepositorioComerciales : IRepositorioComerciales
{
    private readonly TercerosDbContext _contexto;
    private readonly AlxorCore.Nucleo.Aplicacion.IFormatoCodigos _formato;

    public RepositorioComerciales(TercerosDbContext contexto, AlxorCore.Nucleo.Aplicacion.IFormatoCodigos formato)
    {
        _contexto = contexto;
        _formato = formato;
    }

    public async Task<IReadOnlyList<Comercial>> ListarAsync(Guid grupoId, bool soloActivos, CancellationToken ct = default)
    {
        var consulta = _contexto.Comerciales.AsQueryable();
        if (soloActivos)
        {
            consulta = consulta.Where(c => c.Activo);
        }

        return await consulta.ToListAsync(ct).ConfigureAwait(false);
    }

    public Task<Comercial?> ObtenerPorIdAsync(Guid id, CancellationToken ct = default) =>
        _contexto.Comerciales.SingleOrDefaultAsync(c => c.Id == id, ct);

    public async Task<bool> ExisteCodigoAsync(Guid grupoId, string codigo, Guid? exceptoId, CancellationToken ct = default)
    {
        await _contexto.BloquearAsync(Turnos.De("comercial", grupoId), ct).ConfigureAwait(false);
        return await _contexto.Comerciales.AnyAsync(c => c.Codigo == codigo && (exceptoId == null || c.Id != exceptoId), ct).ConfigureAwait(false);
    }

    public async Task<string> SiguienteCodigoAsync(Guid grupoId, CancellationToken ct = default)
    {
        await _contexto.BloquearAsync(Turnos.De("comercial", grupoId), ct).ConfigureAwait(false);
        return await CodigoPropuestoAsync(grupoId, ct).ConfigureAwait(false);
    }

    public async Task<string> CodigoPropuestoAsync(Guid grupoId, CancellationToken ct = default)
    {
        var codigos = await _contexto.Comerciales.Where(c => c.Codigo != null).Select(c => c.Codigo!).ToListAsync(ct).ConfigureAwait(false);
        long maximo = 0;
        foreach (var cod in codigos)
        {
            if (long.TryParse(cod, out var n) && n > maximo)
            {
                maximo = n;
            }
        }

        return await _formato.FormatearAsync(grupoId, "comercial", maximo + 1, ct).ConfigureAwait(false);
    }

    public async Task<IReadOnlyDictionary<Guid, int>> ClientesPorComercialAsync(Guid grupoId, CancellationToken ct = default) =>
        await _contexto.Clientes.AsNoTracking().Where(c => c.ComercialId != null)
            .GroupBy(c => c.ComercialId!.Value)
            .Select(g => new { g.Key, N = g.Count() })
            .ToDictionaryAsync(x => x.Key, x => x.N, ct).ConfigureAwait(false);

    public async Task<IReadOnlyList<ClienteDeComercialDto>> ClientesDeAsync(Guid comercialId, CancellationToken ct = default) =>
        await _contexto.Clientes.AsNoTracking().Where(c => c.ComercialId == comercialId)
            .OrderBy(c => c.Nombre)
            .Select(c => new ClienteDeComercialDto(c.Id, c.Codigo, c.Nombre, c.NombreComercial, c.Direccion.Poblacion == "" ? null : c.Direccion.Poblacion, c.Activo))
            .ToListAsync(ct).ConfigureAwait(false);

    public async Task<int> TraspasarClientesAsync(Guid comercialId, Guid? destinoId, IReadOnlyCollection<Guid>? clienteIds, CancellationToken ct = default)
    {
        var consulta = _contexto.Clientes.Where(c => c.ComercialId == comercialId);
        if (clienteIds is { Count: > 0 })
        {
            var ids = clienteIds.ToList();
            consulta = consulta.Where(c => ids.Contains(c.Id));
        }

        var clientes = await consulta.ToListAsync(ct).ConfigureAwait(false);
        foreach (var c in clientes)
        {
            c.EstablecerComercial(destinoId);
        }

        return clientes.Count;
    }

    public async Task<IReadOnlyList<Comercial>> ConComisionesDeClienteAsync(Guid clienteId, CancellationToken ct = default) =>
        await _contexto.Comerciales.Where(c => c.Comisiones.Any(x => x.ClienteId == clienteId)).ToListAsync(ct).ConfigureAwait(false);

    public void Agregar(Comercial comercial) => _contexto.Comerciales.Add(comercial);

    public void Eliminar(Comercial comercial) => _contexto.Comerciales.Remove(comercial);
}

internal sealed class ConfiguracionCategoriaTercero : IEntityTypeConfiguration<CategoriaTercero>
{
    public void Configure(EntityTypeBuilder<CategoriaTercero> builder)
    {
        builder.ToTable("categoria_tercero");
        builder.HasKey(t => t.Id);
        builder.Property(t => t.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(t => t.GrupoId).HasColumnName("grupo_id").IsRequired();
        builder.Property(t => t.Codigo).HasColumnName("codigo").HasMaxLength(CategoriaTercero.LongitudMaximaCodigo);
        builder.Property(t => t.Nombre).HasColumnName("nombre").HasMaxLength(CategoriaTercero.LongitudMaximaNombre).IsRequired();
        builder.Property(t => t.Observaciones).HasColumnName("observaciones").HasMaxLength(CategoriaTercero.LongitudMaximaObservaciones);
        builder.Property(t => t.Ambito).HasColumnName("ambito").HasConversion<string>().HasMaxLength(12).IsRequired();
        builder.Property(t => t.Activo).HasColumnName("activo").IsRequired();
        builder.Property(t => t.CreadoEn).HasColumnName("creado_en").IsRequired();
        builder.Property(t => t.ActualizadoEn).HasColumnName("actualizado_en").IsRequired();

        builder.HasIndex(t => new { t.GrupoId, t.Nombre }).IsUnique().HasDatabaseName("ux_categoria_tercero_grupo_nombre");
        builder.HasIndex(t => new { t.GrupoId, t.Codigo }).IsUnique().HasFilter("codigo IS NOT NULL").HasDatabaseName("ux_categoria_tercero_grupo_codigo");
        builder.Ignore(t => t.EventosDominio);
        builder.Ignore(t => t.AplicaACliente);
        builder.Ignore(t => t.AplicaAProveedor);
    }
}

internal sealed class RepositorioCategoriasTercero : IRepositorioCategoriasTercero
{
    private readonly TercerosDbContext _contexto;

    public RepositorioCategoriasTercero(TercerosDbContext contexto) => _contexto = contexto;

    public async Task<IReadOnlyList<CategoriaTercero>> ListarAsync(Guid grupoId, AmbitoCategoria? ambito, bool soloActivos, CancellationToken ct = default)
    {
        var consulta = _contexto.TiposTercero.AsQueryable();
        if (soloActivos)
        {
            consulta = consulta.Where(t => t.Activo);
        }

        if (ambito is { } a)
        {
            consulta = a == AmbitoCategoria.Cliente
                ? consulta.Where(t => t.Ambito == AmbitoCategoria.Cliente || t.Ambito == AmbitoCategoria.Ambos)
                : a == AmbitoCategoria.Proveedor
                    ? consulta.Where(t => t.Ambito == AmbitoCategoria.Proveedor || t.Ambito == AmbitoCategoria.Ambos)
                    : consulta;
        }

        return await consulta.ToListAsync(ct).ConfigureAwait(false);
    }

    public Task<CategoriaTercero?> ObtenerPorIdAsync(Guid id, CancellationToken ct = default) =>
        _contexto.TiposTercero.SingleOrDefaultAsync(t => t.Id == id, ct);

    public Task<CategoriaTercero?> ObtenerPorNombreAsync(string nombre, CancellationToken ct = default)
    {
        var patron = Patron(nombre);
        return _contexto.TiposTercero.FirstOrDefaultAsync(t => EF.Functions.ILike(t.Nombre, patron, Escape), ct);
    }

    public Task<bool> ExisteNombreAsync(Guid grupoId, string nombre, Guid? exceptoId, CancellationToken ct = default)
    {
        var patron = Patron(nombre);
        return _contexto.TiposTercero.AnyAsync(t => EF.Functions.ILike(t.Nombre, patron, Escape) && (exceptoId == null || t.Id != exceptoId), ct);
    }

    public Task<bool> ExisteCodigoAsync(Guid grupoId, string codigo, Guid? exceptoId, CancellationToken ct = default)
    {
        var patron = Patron(codigo);
        return _contexto.TiposTercero.AnyAsync(
            t => t.Codigo != null && EF.Functions.ILike(t.Codigo, patron, Escape) && (exceptoId == null || t.Id != exceptoId), ct);
    }

    public Task<bool> ExisteCategoriaActivaAsync(Guid grupoId, string nombre, AmbitoCategoria lado, CancellationToken ct = default)
    {
        var patron = Patron(nombre);
        return _contexto.TiposTercero.AnyAsync(
            t => t.Activo && EF.Functions.ILike(t.Nombre, patron, Escape) &&
                 (t.Ambito == lado || t.Ambito == AmbitoCategoria.Ambos), ct);
    }

    public async Task<IReadOnlyDictionary<string, (int Clientes, int Proveedores)>> ContarTercerosPorTipoAsync(CancellationToken ct = default)
    {
        var clientes = await _contexto.Clientes.AsNoTracking().Where(c => c.Tipo != null)
            .GroupBy(c => c.Tipo!).Select(g => new { g.Key, N = g.Count() }).ToListAsync(ct).ConfigureAwait(false);
        var proveedores = await _contexto.Proveedores.AsNoTracking().Where(p => p.Tipo != null)
            .GroupBy(p => p.Tipo!).Select(g => new { g.Key, N = g.Count() }).ToListAsync(ct).ConfigureAwait(false);
        var cuentas = new Dictionary<string, (int Clientes, int Proveedores)>(StringComparer.Ordinal);
        foreach (var c in clientes)
        {
            var clave = c.Key.Trim().ToLowerInvariant();
            cuentas[clave] = cuentas.TryGetValue(clave, out var n) ? (n.Clientes + c.N, n.Proveedores) : (c.N, 0);
        }

        foreach (var p in proveedores)
        {
            var clave = p.Key.Trim().ToLowerInvariant();
            cuentas[clave] = cuentas.TryGetValue(clave, out var n) ? (n.Clientes, n.Proveedores + p.N) : (0, p.N);
        }

        return cuentas;
    }

    public async Task<IReadOnlyList<TerceroDeTipoDto>> ClientesConTipoAsync(string nombre, CancellationToken ct = default)
    {
        var patron = Patron(nombre);
        return await _contexto.Clientes.AsNoTracking().Where(c => c.Tipo != null && EF.Functions.ILike(c.Tipo, patron, Escape))
            .OrderBy(c => c.Nombre)
            .Select(c => new TerceroDeTipoDto(c.Id, c.Codigo, c.NombreComercial ?? c.Nombre, c.NifFiscal, c.Activo, false))
            .ToListAsync(ct).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<TerceroDeTipoDto>> ProveedoresConTipoAsync(string nombre, CancellationToken ct = default)
    {
        var patron = Patron(nombre);
        return await _contexto.Proveedores.AsNoTracking().Where(p => p.Tipo != null && EF.Functions.ILike(p.Tipo, patron, Escape))
            .OrderBy(p => p.Nombre)
            .Select(p => new TerceroDeTipoDto(p.Id, p.Codigo, p.NombreComercial ?? p.Nombre, p.NifFiscal, p.Activo, p.EsAcreedor))
            .ToListAsync(ct).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<UsoTipoFuera>> UsoFueraAsync(string nombre, CancellationToken ct = default) =>
        await _contexto.Database
            .SqlQuery<UsoTipoFuera>($"SELECT o_origen AS \"Origen\", o_empresa AS \"Empresa\", o_cantidad AS \"Cantidad\" FROM public.alxor_uso_tipo_tercero({nombre})")
            .ToListAsync(ct).ConfigureAwait(false);

    public async Task RenombrarAsync(string anterior, string nuevo, CancellationToken ct = default)
    {
        await _contexto.AbrirTransaccionAsync(ct).ConfigureAwait(false);
        var patron = Patron(anterior);
        await _contexto.Clientes.Where(c => c.Tipo != null && EF.Functions.ILike(c.Tipo, patron, Escape))
            .ExecuteUpdateAsync(u => u.SetProperty(c => c.Tipo, nuevo), ct).ConfigureAwait(false);
        await _contexto.Proveedores.Where(p => p.Tipo != null && EF.Functions.ILike(p.Tipo, patron, Escape))
            .ExecuteUpdateAsync(u => u.SetProperty(p => p.Tipo, nuevo), ct).ConfigureAwait(false);
        await _contexto.Database
            .SqlQuery<int>($"SELECT public.alxor_renombrar_tipo_tercero({anterior}, {nuevo}) AS \"Value\"")
            .SingleAsync(ct).ConfigureAwait(false);
    }

    public async Task<(int Clientes, int Proveedores)> TraspasarAsync(string nombre, string? destino, bool clientes, bool proveedores, CancellationToken ct = default)
    {
        await _contexto.AbrirTransaccionAsync(ct).ConfigureAwait(false);
        var patron = Patron(nombre);
        var c = clientes
            ? await _contexto.Clientes.Where(x => x.Tipo != null && EF.Functions.ILike(x.Tipo, patron, Escape))
                .ExecuteUpdateAsync(u => u.SetProperty(x => x.Tipo, destino), ct).ConfigureAwait(false)
            : 0;
        var p = proveedores
            ? await _contexto.Proveedores.Where(x => x.Tipo != null && EF.Functions.ILike(x.Tipo, patron, Escape))
                .ExecuteUpdateAsync(u => u.SetProperty(x => x.Tipo, destino), ct).ConfigureAwait(false)
            : 0;
        return (c, p);
    }

    public void Agregar(CategoriaTercero tipo) => _contexto.TiposTercero.Add(tipo);

    public void Eliminar(CategoriaTercero tipo) => _contexto.TiposTercero.Remove(tipo);

    private const string Escape = "\\";

    /// <summary>Patrón ILIKE que casa exactamente con el texto, sin distinguir mayúsculas (escapa los comodines).</summary>
    private static string Patron(string texto) =>
        texto.Trim().Replace("\\", "\\\\", StringComparison.Ordinal).Replace("%", "\\%", StringComparison.Ordinal).Replace("_", "\\_", StringComparison.Ordinal);
}

internal sealed class ConfiguracionSujeto : IEntityTypeConfiguration<Sujeto>
{
    public void Configure(EntityTypeBuilder<Sujeto> builder)
    {
        builder.ToTable("sujeto");
        builder.HasKey(s => s.Id);
        builder.Property(s => s.Id).HasColumnName("id");
        builder.Property(s => s.GrupoId).HasColumnName("grupo_id").IsRequired();
        builder.Property(s => s.Tipo).HasColumnName("tipo").HasMaxLength(20).HasConversion<string>().IsRequired();
        builder.Property(s => s.TipoIdentificador).HasColumnName("tipo_identificador").HasMaxLength(20).HasConversion<string>().IsRequired();
        builder.Property(s => s.Identificador).HasColumnName("identificador").HasMaxLength(Sujeto.LongitudMaximaIdentificador);
        builder.Property(s => s.Nombre).HasColumnName("nombre").HasMaxLength(Sujeto.LongitudMaximaNombre).IsRequired();
        builder.Property(s => s.PrimerApellido).HasColumnName("primer_apellido").HasMaxLength(Sujeto.LongitudMaximaApellido);
        builder.Property(s => s.SegundoApellido).HasColumnName("segundo_apellido").HasMaxLength(Sujeto.LongitudMaximaApellido);
        builder.Property(s => s.PaisEmisor).HasColumnName("pais_emisor").HasMaxLength(2).IsRequired();
        builder.Property(s => s.Activo).HasColumnName("activo").IsRequired();
        builder.Property(s => s.Telefono).HasColumnName("telefono").HasMaxLength(Telefono.LongitudMaxima);
        builder.Property(s => s.Movil).HasColumnName("movil").HasMaxLength(Telefono.LongitudMaxima);
        builder.Property(s => s.Fax).HasColumnName("fax").HasMaxLength(Telefono.LongitudMaxima);
        builder.Property(s => s.Web).HasColumnName("web").HasMaxLength(PaginaWeb.LongitudMaxima);
        builder.Property(s => s.Comunicaciones).HasColumnName("comunicaciones").HasMaxLength(20).HasConversion<string>().IsRequired();
        builder.Property(s => s.FechaComunicaciones).HasColumnName("fecha_comunicaciones");
        builder.Property(s => s.OrigenComunicaciones).HasColumnName("origen_comunicaciones").HasMaxLength(Sujeto.LongitudMaximaOrigenComunicaciones);
        builder.Property(s => s.CreadoEn).HasColumnName("creado_en").IsRequired();
        builder.Property(s => s.ActualizadoEn).HasColumnName("actualizado_en").IsRequired();

        builder.HasIndex(s => new { s.GrupoId, s.Nombre }).HasDatabaseName("ix_sujeto_grupo_nombre");
        // Unicidad del identificador fiscal dentro del grupo (solo cuando lo tiene): dedupe por NIF.
        builder.HasIndex(s => new { s.GrupoId, s.Identificador })
            .IsUnique()
            .HasFilter("identificador IS NOT NULL")
            .HasDatabaseName("ux_sujeto_grupo_identificador");
        builder.Ignore(s => s.EventosDominio);
        builder.Ignore(s => s.NombreCompleto);
        builder.Ignore(s => s.EsIntracomunitario);
    }
}

internal sealed class RepositorioSujetos : IRepositorioSujetos, IConsultaSujetos
{
    private readonly TercerosDbContext _contexto;

    public RepositorioSujetos(TercerosDbContext contexto) => _contexto = contexto;

    public Task<Sujeto?> ObtenerPorIdAsync(Guid id, CancellationToken ct = default) =>
        _contexto.Sujetos.SingleOrDefaultAsync(s => s.Id == id, ct);

    public async Task<Sujeto?> ObtenerPorIdentificadorAsync(Guid grupoId, string identificadorNormalizado, CancellationToken ct = default)
    {
        // Primero los dados de alta en esta misma unidad de trabajo (una importación con el NIF repetido).
        var local = _contexto.Sujetos.Local.FirstOrDefault(s => s.GrupoId == grupoId && s.Identificador == identificadorNormalizado);
        return local ?? await _contexto.Sujetos.SingleOrDefaultAsync(s => s.Identificador == identificadorNormalizado, ct).ConfigureAwait(false);
    }

    public void Agregar(Sujeto sujeto) => _contexto.Sujetos.Add(sujeto);

    public async Task<SujetoDto?> ObtenerAsync(Guid sujetoId, CancellationToken ct = default)
    {
        var sujeto = await _contexto.Sujetos.SingleOrDefaultAsync(s => s.Id == sujetoId, ct).ConfigureAwait(false);
        if (sujeto is null)
        {
            return null;
        }

        var esCliente = await _contexto.Clientes.AnyAsync(c => c.SujetoId == sujetoId, ct).ConfigureAwait(false);
        var esProveedor = await _contexto.Proveedores.AnyAsync(p => p.SujetoId == sujetoId, ct).ConfigureAwait(false);
        return SujetoDto.Desde(sujeto, esCliente, esProveedor);
    }

    public async Task<PaginaResultado<SujetoDto>> BuscarAsync(Guid grupoId, string? texto, bool incluirInactivos, Paginacion paginacion, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(paginacion);

        var consulta = _contexto.Sujetos.AsQueryable();
        if (!incluirInactivos)
        {
            consulta = consulta.Where(s => s.Activo);
        }

        if (!string.IsNullOrWhiteSpace(texto))
        {
            var patron = $"%{texto.Trim()}%";
            consulta = consulta.Where(s =>
                EF.Functions.ILike(s.Nombre, patron) ||
                (s.PrimerApellido != null && EF.Functions.ILike(s.PrimerApellido, patron)) ||
                (s.Identificador != null && EF.Functions.ILike(s.Identificador, patron)));
        }

        var total = await consulta.CountAsync(ct).ConfigureAwait(false);
        var sujetos = await consulta
            .OrderBy(s => s.Nombre)
            .Skip(paginacion.Saltar).Take(paginacion.TamanoPagina)
            .ToListAsync(ct).ConfigureAwait(false);

        var ids = sujetos.Select(s => s.Id).ToList();
        var idsCliente = await _contexto.Clientes.Where(c => c.SujetoId != null && ids.Contains(c.SujetoId!.Value))
            .Select(c => c.SujetoId!.Value).Distinct().ToListAsync(ct).ConfigureAwait(false);
        var idsProveedor = await _contexto.Proveedores.Where(p => p.SujetoId != null && ids.Contains(p.SujetoId!.Value))
            .Select(p => p.SujetoId!.Value).Distinct().ToListAsync(ct).ConfigureAwait(false);
        var setCliente = idsCliente.ToHashSet();
        var setProveedor = idsProveedor.ToHashSet();

        var dtos = sujetos.Select(s => SujetoDto.Desde(s, setCliente.Contains(s.Id), setProveedor.Contains(s.Id))).ToList();
        return PaginaResultado<SujetoDto>.Crear(dtos, total, paginacion);
    }
}

/// <summary>Fichas (roles) de un sujeto: clientes, proveedores, agricultores, comerciales y transportistas que apuntan a él.</summary>
internal sealed class RepositorioRolesSujeto : IRolesSujeto
{
    private readonly TercerosDbContext _contexto;

    public RepositorioRolesSujeto(TercerosDbContext contexto) => _contexto = contexto;

    public async Task<IReadOnlyList<IRolDeSujeto>> ListarAsync(Guid sujetoId, CancellationToken ct = default)
    {
        // Se cargan las de la base y se devuelven las que sigue habiendo en memoria: así entran también
        // las fichas dadas de alta en esta misma unidad de trabajo (p. ej. dos filas de una importación
        // con el mismo NIF) y quedan fuera las que se acaban de mover a otro sujeto.
        await _contexto.Clientes.Where(c => c.SujetoId == sujetoId).LoadAsync(ct).ConfigureAwait(false);
        await _contexto.Proveedores.Where(p => p.SujetoId == sujetoId).LoadAsync(ct).ConfigureAwait(false);
        await _contexto.Agricultores.Where(a => a.SujetoId == sujetoId).LoadAsync(ct).ConfigureAwait(false);
        await _contexto.Comerciales.Where(c => c.SujetoId == sujetoId).LoadAsync(ct).ConfigureAwait(false);
        await _contexto.Transportistas.Where(t => t.SujetoId == sujetoId).LoadAsync(ct).ConfigureAwait(false);

        var roles = new List<IRolDeSujeto>();
        roles.AddRange(_contexto.Clientes.Local.Where(c => c.SujetoId == sujetoId));
        roles.AddRange(_contexto.Proveedores.Local.Where(p => p.SujetoId == sujetoId));
        roles.AddRange(_contexto.Agricultores.Local.Where(a => a.SujetoId == sujetoId));
        roles.AddRange(_contexto.Comerciales.Local.Where(c => c.SujetoId == sujetoId));
        roles.AddRange(_contexto.Transportistas.Local.Where(t => t.SujetoId == sujetoId));
        return roles;
    }

    public async Task<IReadOnlyList<RolSujetoDto>> VistaAsync(Guid sujetoId, CancellationToken ct = default)
    {
        var vista = new List<RolSujetoDto>();
        vista.AddRange(await _contexto.Clientes.AsNoTracking().Where(c => c.SujetoId == sujetoId)
            .Select(c => new RolSujetoDto("cliente", c.Id, c.Codigo, c.Nombre, c.NombreComercial, c.Activo)).ToListAsync(ct).ConfigureAwait(false));
        vista.AddRange(await _contexto.Proveedores.AsNoTracking().Where(p => p.SujetoId == sujetoId)
            .Select(p => new RolSujetoDto(p.EsAcreedor ? "acreedor" : "proveedor", p.Id, p.Codigo, p.Nombre, p.NombreComercial, p.Activo)).ToListAsync(ct).ConfigureAwait(false));
        vista.AddRange(await _contexto.Agricultores.AsNoTracking().Where(a => a.SujetoId == sujetoId)
            .Select(a => new RolSujetoDto("agricultor", a.Id, a.Codigo, a.Nombre, a.NombreComercial, a.Activo)).ToListAsync(ct).ConfigureAwait(false));
        vista.AddRange(await _contexto.Comerciales.AsNoTracking().Where(c => c.SujetoId == sujetoId)
            .Select(c => new RolSujetoDto("comercial", c.Id, c.Codigo, c.Nombre, null, c.Activo)).ToListAsync(ct).ConfigureAwait(false));
        vista.AddRange(await _contexto.Transportistas.AsNoTracking().Where(t => t.SujetoId == sujetoId)
            .Select(t => new RolSujetoDto("transportista", t.Id, t.Codigo, t.Nombre, null, t.Activo)).ToListAsync(ct).ConfigureAwait(false));
        return vista;
    }
}

internal sealed class ConfiguracionCondicionesTercero : IEntityTypeConfiguration<CondicionesTerceroEmpresa>
{
    public void Configure(EntityTypeBuilder<CondicionesTerceroEmpresa> builder)
    {
        builder.ToTable("condiciones_tercero_empresa");
        builder.HasKey(c => c.Id);
        builder.Property(c => c.Id).HasColumnName("id");
        builder.Property(c => c.EmpresaId).HasColumnName("empresa_id").IsRequired();
        builder.Property(c => c.Tipo).HasColumnName("tipo").HasMaxLength(15).HasConversion<string>().IsRequired();
        builder.Property(c => c.TerceroId).HasColumnName("tercero_id").IsRequired();
        builder.Property(c => c.FormaPagoId).HasColumnName("forma_pago_id");
        builder.Property(c => c.DiasVencimiento).HasColumnName("dias_vencimiento").IsRequired();
        builder.Property(c => c.DiaPago1).HasColumnName("dia_pago_1").IsRequired();
        builder.Property(c => c.DiaPago2).HasColumnName("dia_pago_2").IsRequired();
        builder.Property(c => c.DiaPago3).HasColumnName("dia_pago_3").IsRequired();
        builder.Property(c => c.CuentaBancariaSujetoId).HasColumnName("cuenta_bancaria_sujeto_id");
        builder.Property(c => c.CuentaBancariaEmpresaId).HasColumnName("cuenta_bancaria_empresa_id");
        // La columna es de 15 (como se creó); el dominio solo admite hasta 12, lo que cabe en el plan contable.
        builder.Property(c => c.CuentaGasto).HasColumnName("cuenta_gasto").HasMaxLength(15);
        builder.Property(c => c.TarifaId).HasColumnName("tarifa_id");
        builder.Property(c => c.CreadoEn).HasColumnName("creado_en").IsRequired();
        builder.Property(c => c.ActualizadoEn).HasColumnName("actualizado_en").IsRequired();

        builder.HasIndex(c => new { c.EmpresaId, c.Tipo, c.TerceroId }).IsUnique().HasDatabaseName("ux_condiciones_tercero_empresa");
        builder.HasIndex(c => c.CuentaBancariaSujetoId).HasDatabaseName("ix_condiciones_tercero_cuenta_sujeto");
        builder.Ignore(c => c.DiasPago);
        builder.Ignore(c => c.EventosDominio);
    }
}

internal sealed class RepositorioCondicionesTercero : IRepositorioCondicionesTercero
{
    private readonly TercerosDbContext _contexto;

    public RepositorioCondicionesTercero(TercerosDbContext contexto) => _contexto = contexto;

    public Task<CondicionesTerceroEmpresa?> ObtenerAsync(TipoTercero tipo, Guid terceroId, CancellationToken ct = default) =>
        _contexto.CondicionesTerceros.SingleOrDefaultAsync(c => c.Tipo == tipo && c.TerceroId == terceroId, ct);

    public async Task<IReadOnlyList<CondicionesTerceroEmpresa>> DeEmpresaAsync(Guid empresaId, TipoTercero tipo, IReadOnlyCollection<Guid> terceroIds, CancellationToken ct = default)
    {
        if (terceroIds.Count == 0)
        {
            return [];
        }

        var ids = terceroIds.Distinct().ToList();
        return await _contexto.CondicionesTerceros.IgnoreQueryFilters().AsNoTracking()
            .Where(c => c.EmpresaId == empresaId && c.Tipo == tipo && ids.Contains(c.TerceroId)).ToListAsync(ct).ConfigureAwait(false);
    }

    // Las cuentas bancarias son del sujeto (del grupo) y las condiciones de cada empresa: al quitar una cuenta
    // hay que verla en todas las empresas del grupo.
    public async Task<IReadOnlyList<CondicionesTerceroEmpresa>> QueUsanCuentasAsync(IReadOnlyCollection<Guid> cuentaIds, CancellationToken ct = default)
    {
        if (cuentaIds.Count == 0)
        {
            return [];
        }

        var ids = cuentaIds.Distinct().ToList();
        return await _contexto.CondicionesTerceros.IgnoreQueryFilters()
            .Where(c => c.CuentaBancariaSujetoId != null && ids.Contains(c.CuentaBancariaSujetoId.Value)).ToListAsync(ct).ConfigureAwait(false);
    }

    public void Agregar(CondicionesTerceroEmpresa condiciones) => _contexto.CondicionesTerceros.Add(condiciones);

    public async Task<IReadOnlyDictionary<Guid, Guid>> TarifasDeClientesAsync(CancellationToken ct = default) =>
        await _contexto.CondicionesTerceros.AsNoTracking().Where(c => c.Tipo == TipoTercero.Cliente && c.TarifaId != null)
            .ToDictionaryAsync(c => c.TerceroId, c => c.TarifaId!.Value, ct).ConfigureAwait(false);

    // Las condiciones son de cada empresa (filtro global por empresa), pero el tercero es del grupo: al
    // eliminarlo se quitan las de todas sus empresas (la RLS de esta tabla deja las de las empresas del grupo activo).
    public async Task EliminarDeTerceroAsync(TipoTercero tipo, Guid terceroId, CancellationToken ct = default)
    {
        var todas = await _contexto.CondicionesTerceros.IgnoreQueryFilters()
            .Where(c => c.Tipo == tipo && c.TerceroId == terceroId).ToListAsync(ct).ConfigureAwait(false);
        _contexto.CondicionesTerceros.RemoveRange(todas);
    }
}

internal sealed class ConfiguracionBloqueoTercero : IEntityTypeConfiguration<BloqueoTercero>
{
    public void Configure(EntityTypeBuilder<BloqueoTercero> builder)
    {
        builder.ToTable("bloqueo_tercero");
        builder.HasKey(b => b.Id);
        builder.Property(b => b.Id).HasColumnName("id");
        builder.Property(b => b.EmpresaId).HasColumnName("empresa_id").IsRequired();
        builder.Property(b => b.SujetoId).HasColumnName("sujeto_id").IsRequired();
        builder.Property(b => b.Proceso).HasColumnName("proceso").HasMaxLength(30).HasConversion<string>().IsRequired();
        builder.Property(b => b.Nivel).HasColumnName("nivel").HasMaxLength(10).HasConversion<string>().IsRequired();
        builder.Property(b => b.Motivo).HasColumnName("motivo").HasMaxLength(BloqueoTercero.LongitudMaximaMotivo).IsRequired();
        builder.Property(b => b.CreadoPor).HasColumnName("creado_por").HasMaxLength(BloqueoTercero.LongitudMaximaUsuario);
        builder.Property(b => b.LevantadoEn).HasColumnName("levantado_en");
        builder.Property(b => b.LevantadoPor).HasColumnName("levantado_por").HasMaxLength(BloqueoTercero.LongitudMaximaUsuario);
        builder.Property(b => b.FechaInicio).HasColumnName("fecha_inicio");
        builder.Property(b => b.FechaFin).HasColumnName("fecha_fin");
        builder.Property(b => b.Activo).HasColumnName("activo").IsRequired();
        builder.Property(b => b.CreadoEn).HasColumnName("creado_en").IsRequired();
        builder.Property(b => b.ActualizadoEn).HasColumnName("actualizado_en").IsRequired();

        builder.HasIndex(b => new { b.EmpresaId, b.SujetoId, b.Activo }).HasDatabaseName("ix_bloqueo_tercero_empresa_sujeto_activo");
        builder.Ignore(b => b.EventosDominio);
    }
}

internal sealed class RepositorioBloqueosTercero : IRepositorioBloqueosTercero, IBloqueosTercero
{
    private readonly TercerosDbContext _contexto;

    public RepositorioBloqueosTercero(TercerosDbContext contexto) => _contexto = contexto;

    public void Agregar(BloqueoTercero bloqueo) => _contexto.BloqueosTercero.Add(bloqueo);

    public Task<BloqueoTercero?> ObtenerPorIdAsync(Guid id, CancellationToken ct = default) =>
        _contexto.BloqueosTercero.SingleOrDefaultAsync(b => b.Id == id, ct);

    public async Task<IReadOnlyList<BloqueoTercero>> ListarPorSujetoAsync(Guid sujetoId, CancellationToken ct = default) =>
        await _contexto.BloqueosTercero.AsNoTracking()
            .Where(b => b.SujetoId == sujetoId)
            .OrderByDescending(b => b.Activo).ThenByDescending(b => b.CreadoEn)
            .ToListAsync(ct).ConfigureAwait(false);

    public async Task<IReadOnlyList<BloqueoTerceroDto>> VigentesAsync(IReadOnlyCollection<Guid>? sujetos, DateOnly fecha, CancellationToken ct = default)
    {
        var consulta = _contexto.BloqueosTercero.AsNoTracking()
            .Where(b => b.Activo && (b.FechaInicio == null || b.FechaInicio <= fecha) && (b.FechaFin == null || b.FechaFin >= fecha));
        if (sujetos is not null)
        {
            if (sujetos.Count == 0)
            {
                return [];
            }

            var ids = sujetos.Distinct().ToList();
            consulta = consulta.Where(b => ids.Contains(b.SujetoId));
        }

        var bloqueos = await consulta.OrderBy(b => b.CreadoEn).ToListAsync(ct).ConfigureAwait(false);
        return bloqueos.Select(b => BloqueoTerceroDto.Desde(b, fecha)).ToList();
    }
}

internal sealed class ConfiguracionDireccionSujeto : IEntityTypeConfiguration<DireccionSujeto>
{
    public void Configure(EntityTypeBuilder<DireccionSujeto> builder)
    {
        builder.ToTable("direccion_sujeto");
        builder.HasKey(d => d.Id);
        builder.Property(d => d.Id).HasColumnName("id");
        builder.Property(d => d.GrupoId).HasColumnName("grupo_id").IsRequired();
        builder.Property(d => d.SujetoId).HasColumnName("sujeto_id").IsRequired();
        builder.Property(d => d.Uso).HasColumnName("uso").HasMaxLength(15).HasConversion<string>().IsRequired();
        builder.Property(d => d.Nombre).HasColumnName("nombre").HasMaxLength(DireccionSujeto.LongitudMaximaNombre);
        builder.OwnsOne(d => d.Direccion, x =>
        {
            x.Property(p => p.Calle).HasColumnName("calle").HasMaxLength(200);
            x.Property(p => p.CodigoPostal).HasColumnName("cp").HasMaxLength(10);
            x.Property(p => p.Poblacion).HasColumnName("poblacion").HasMaxLength(120);
            x.Property(p => p.Provincia).HasColumnName("provincia").HasMaxLength(120);
            x.Property(p => p.Pais).HasColumnName("pais").HasMaxLength(2);
        });
        builder.Property(d => d.Contacto).HasColumnName("contacto").HasMaxLength(DireccionSujeto.LongitudMaximaContacto);
        builder.Property(d => d.Telefono).HasColumnName("telefono").HasMaxLength(Telefono.LongitudMaxima);
        builder.Property(d => d.Observaciones).HasColumnName("observaciones").HasMaxLength(DireccionSujeto.LongitudMaximaObservaciones);
        builder.Property(d => d.Predeterminada).HasColumnName("predeterminada").IsRequired();
        builder.Property(d => d.ZonaRepartoId).HasColumnName("zona_reparto_id");
        builder.Property(d => d.CreadoEn).HasColumnName("creado_en").IsRequired();
        builder.Property(d => d.ActualizadoEn).HasColumnName("actualizado_en").IsRequired();
        builder.HasIndex(d => d.SujetoId).HasDatabaseName("ix_direccion_sujeto_sujeto");
        builder.HasIndex(d => d.ZonaRepartoId).HasDatabaseName("ix_direccion_sujeto_zona");
        builder.Ignore(d => d.EventosDominio);
    }
}

internal sealed class ConfiguracionContactoSujeto : IEntityTypeConfiguration<ContactoSujeto>
{
    public void Configure(EntityTypeBuilder<ContactoSujeto> builder)
    {
        builder.ToTable("contacto_sujeto");
        builder.HasKey(c => c.Id);
        builder.Property(c => c.Id).HasColumnName("id");
        builder.Property(c => c.GrupoId).HasColumnName("grupo_id").IsRequired();
        builder.Property(c => c.SujetoId).HasColumnName("sujeto_id").IsRequired();
        builder.Property(c => c.Nombre).HasColumnName("nombre").HasMaxLength(ContactoSujeto.LongitudMaxima).IsRequired();
        builder.Property(c => c.Cargo).HasColumnName("cargo").HasMaxLength(ContactoSujeto.LongitudMaxima);
        builder.Property(c => c.Departamento).HasColumnName("departamento").HasMaxLength(ContactoSujeto.LongitudMaxima);
        builder.Property(c => c.Telefono).HasColumnName("telefono").HasMaxLength(ContactoSujeto.LongitudMaxima);
        builder.Property(c => c.Movil).HasColumnName("movil").HasMaxLength(ContactoSujeto.LongitudMaxima);
        builder.Property(c => c.Email).HasColumnName("email").HasMaxLength(CorreoElectronico.LongitudMaxima);
        builder.Property(c => c.Notas).HasColumnName("notas").HasMaxLength(ContactoSujeto.LongitudMaximaNotas);
        builder.Property(c => c.Principal).HasColumnName("principal").IsRequired();
        builder.Property(c => c.CreadoEn).HasColumnName("creado_en").IsRequired();
        builder.Property(c => c.ActualizadoEn).HasColumnName("actualizado_en").IsRequired();
        builder.HasIndex(c => c.SujetoId).HasDatabaseName("ix_contacto_sujeto_sujeto");
        builder.Ignore(c => c.EventosDominio);
    }
}

internal sealed class ConfiguracionEntidadBancaria : IEntityTypeConfiguration<EntidadBancaria>
{
    public void Configure(EntityTypeBuilder<EntidadBancaria> builder)
    {
        builder.ToTable("entidad_bancaria");
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(e => e.GrupoId).HasColumnName("grupo_id").IsRequired();
        builder.Property(e => e.Pais).HasColumnName("pais").HasMaxLength(2).IsRequired();
        builder.Property(e => e.Codigo).HasColumnName("codigo").HasMaxLength(EntidadBancaria.LongitudMaximaCodigo);
        builder.Property(e => e.Nombre).HasColumnName("nombre").HasMaxLength(EntidadBancaria.LongitudMaximaNombre).IsRequired();
        builder.Property(e => e.Bic).HasColumnName("bic").HasMaxLength(11);
        builder.Property(e => e.Telefono).HasColumnName("telefono").HasMaxLength(EntidadBancaria.LongitudMaximaTelefono);
        builder.Property(e => e.Email).HasColumnName("email").HasMaxLength(EntidadBancaria.LongitudMaximaEmail);
        builder.Property(e => e.Web).HasColumnName("web").HasMaxLength(EntidadBancaria.LongitudMaximaWeb);
        builder.Property(e => e.Notas).HasColumnName("notas").HasMaxLength(EntidadBancaria.LongitudMaximaNotas);
        builder.Property(e => e.Activa).HasColumnName("activa").IsRequired();
        builder.Property(e => e.Estandar).HasColumnName("estandar").IsRequired();
        builder.Property(e => e.CreadoEn).HasColumnName("creado_en").IsRequired();
        builder.Property(e => e.ActualizadoEn).HasColumnName("actualizado_en").IsRequired();
        builder.Ignore(e => e.Conocida);
        builder.Ignore(e => e.DeLaListaEstandar);
        builder.Ignore(e => e.CambiadaRespectoDeLaLista);
        builder.HasIndex(e => new { e.GrupoId, e.Pais, e.Codigo }).IsUnique().HasFilter("codigo IS NOT NULL").HasDatabaseName("ux_entidad_bancaria_grupo_pais_codigo");
        builder.Ignore(e => e.EventosDominio);
    }
}

/// <summary>El maestro de entidades bancarias del grupo activo (el filtro por grupo del contexto).</summary>
internal sealed class RepositorioEntidadesBancarias : IRepositorioEntidadesBancarias
{
    private readonly TercerosDbContext _c;

    public RepositorioEntidadesBancarias(TercerosDbContext c) => _c = c;

    public async Task<IReadOnlyList<EntidadBancaria>> ListarAsync(CancellationToken ct = default) =>
        await _c.EntidadesBancarias.ToListAsync(ct).ConfigureAwait(false);

    public Task<EntidadBancaria?> ObtenerPorIdAsync(Guid id, CancellationToken ct = default) =>
        _c.EntidadesBancarias.SingleOrDefaultAsync(e => e.Id == id, ct);

    public Task<bool> ExisteCodigoAsync(string pais, string codigo, Guid? exceptoId, CancellationToken ct = default) =>
        _c.EntidadesBancarias.AnyAsync(e => e.Pais == pais && e.Codigo == codigo && (exceptoId == null || e.Id != exceptoId), ct);

    public async Task<IReadOnlyList<string>> IbanesDeTercerosAsync(CancellationToken ct = default) =>
        await _c.CuentasBancariasSujeto.AsNoTracking().Select(c => c.Iban).ToListAsync(ct).ConfigureAwait(false);

    public async Task<IReadOnlyList<CuentaEnEntidadDto>> CuentasDeTercerosAsync(EntidadBancaria entidad, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(entidad);
        var pais = entidad.Pais;
        var cuentas = (await _c.CuentasBancariasSujeto.AsNoTracking().Where(c => c.Iban.StartsWith(pais)).ToListAsync(ct).ConfigureAwait(false))
            .Where(c => entidad.EsDeIban(c.Iban))
            .ToList();
        if (cuentas.Count == 0)
        {
            return [];
        }

        var sujetoIds = cuentas.Select(c => c.SujetoId).Distinct().ToList();
        var sujetos = await _c.Sujetos.AsNoTracking().Where(s => sujetoIds.Contains(s.Id)).ToDictionaryAsync(s => s.Id, ct).ConfigureAwait(false);
        var fichas = new List<(Guid SujetoId, RolSujetoDto Rol)>();
        fichas.AddRange((await _c.Clientes.AsNoTracking().Where(c => c.SujetoId != null && sujetoIds.Contains(c.SujetoId.Value))
            .Select(c => new { S = c.SujetoId!.Value, R = new RolSujetoDto("cliente", c.Id, c.Codigo, c.Nombre, c.NombreComercial, c.Activo) })
            .ToListAsync(ct).ConfigureAwait(false)).Select(x => (x.S, x.R)));
        fichas.AddRange((await _c.Proveedores.AsNoTracking().Where(p => p.SujetoId != null && sujetoIds.Contains(p.SujetoId.Value))
            .Select(p => new { S = p.SujetoId!.Value, R = new RolSujetoDto(p.EsAcreedor ? "acreedor" : "proveedor", p.Id, p.Codigo, p.Nombre, p.NombreComercial, p.Activo) })
            .ToListAsync(ct).ConfigureAwait(false)).Select(x => (x.S, x.R)));
        fichas.AddRange((await _c.Agricultores.AsNoTracking().Where(a => a.SujetoId != null && sujetoIds.Contains(a.SujetoId.Value))
            .Select(a => new { S = a.SujetoId!.Value, R = new RolSujetoDto("agricultor", a.Id, a.Codigo, a.Nombre, a.NombreComercial, a.Activo) })
            .ToListAsync(ct).ConfigureAwait(false)).Select(x => (x.S, x.R)));
        var porSujeto = fichas.ToLookup(f => f.SujetoId, f => f.Rol);

        return cuentas
            .Select(c =>
            {
                var s = sujetos.GetValueOrDefault(c.SujetoId);
                var nombre = s?.NombreCompleto ?? "—";
                return new CuentaEnEntidadDto(c.Id, c.SujetoId, nombre, s?.Identificador, c.IbanFormateado, c.Titular, c.PredeterminadaCobros, c.PredeterminadaPagos,
                    c.Activa, porSujeto[c.SujetoId].ToList());
            })
            .OrderByDescending(c => c.Activa)
            .ThenBy(c => c.Sujeto, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public void Agregar(EntidadBancaria entidad) => _c.EntidadesBancarias.Add(entidad);

    public void Eliminar(EntidadBancaria entidad) => _c.EntidadesBancarias.Remove(entidad);
}

/// <summary>
/// Implementación del puerto <see cref="IEntidadesBancarias"/>: el maestro del grupo activo como directorio, cargado una
/// vez por petición.
/// </summary>
internal sealed class ServicioEntidadesBancarias : IEntidadesBancarias
{
    private readonly TercerosDbContext _c;
    private IDirectorioEntidadesBancarias? _cargado;

    public ServicioEntidadesBancarias(TercerosDbContext c) => _c = c;

    public async Task<IDirectorioEntidadesBancarias> DirectorioAsync(CancellationToken ct = default) =>
        _cargado ??= await CargarAsync(_c, ct).ConfigureAwait(false);

    internal static async Task<IDirectorioEntidadesBancarias> CargarAsync(TercerosDbContext c, CancellationToken ct) =>
        new DirectorioEntidadesBancarias(await c.EntidadesBancarias.AsNoTracking().ToListAsync(ct).ConfigureAwait(false));
}

internal sealed class ConfiguracionCuentaBancariaSujeto : IEntityTypeConfiguration<CuentaBancariaSujeto>
{
    public void Configure(EntityTypeBuilder<CuentaBancariaSujeto> builder)
    {
        builder.ToTable("cuenta_bancaria_sujeto");
        builder.HasKey(c => c.Id);
        builder.Property(c => c.Id).HasColumnName("id");
        builder.Property(c => c.GrupoId).HasColumnName("grupo_id").IsRequired();
        builder.Property(c => c.SujetoId).HasColumnName("sujeto_id").IsRequired();
        builder.Property(c => c.Iban).HasColumnName("iban").HasMaxLength(CuentaIban.LongitudMaxima).IsRequired();
        builder.Property(c => c.Bic).HasColumnName("bic").HasMaxLength(11);
        builder.Property(c => c.Entidad).HasColumnName("entidad").HasMaxLength(CuentaBancariaSujeto.LongitudMaximaEntidad);
        builder.Property(c => c.Titular).HasColumnName("titular").HasMaxLength(CuentaBancariaSujeto.LongitudMaximaTitular);
        builder.Property(c => c.PredeterminadaCobros).HasColumnName("predeterminada_cobros").IsRequired();
        builder.Property(c => c.PredeterminadaPagos).HasColumnName("predeterminada_pagos").IsRequired();
        builder.Property(c => c.Activa).HasColumnName("activa").IsRequired();
        builder.Property(c => c.Notas).HasColumnName("notas").HasMaxLength(CuentaBancariaSujeto.LongitudMaximaNotas);
        builder.Ignore(c => c.IbanFormateado);
        builder.Ignore(c => c.EsSepa);
        builder.Property(c => c.CreadoEn).HasColumnName("creado_en").IsRequired();
        builder.Property(c => c.ActualizadoEn).HasColumnName("actualizado_en").IsRequired();
        builder.HasIndex(c => new { c.SujetoId, c.Iban }).IsUnique().HasDatabaseName("ux_cuenta_bancaria_sujeto_iban");
        builder.Ignore(c => c.EventosDominio);
    }
}

internal sealed class ConfiguracionEmailSujeto : IEntityTypeConfiguration<EmailSujeto>
{
    public void Configure(EntityTypeBuilder<EmailSujeto> builder)
    {
        builder.ToTable("email_sujeto");
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).HasColumnName("id");
        builder.Property(e => e.GrupoId).HasColumnName("grupo_id").IsRequired();
        builder.Property(e => e.SujetoId).HasColumnName("sujeto_id").IsRequired();
        builder.Property(e => e.Email).HasColumnName("email").HasMaxLength(CorreoElectronico.LongitudMaxima).IsRequired();
        builder.Property(e => e.Uso).HasColumnName("uso").HasMaxLength(15).HasConversion<string>().IsRequired();
        builder.Property(e => e.Descripcion).HasColumnName("descripcion").HasMaxLength(EmailSujeto.LongitudMaximaDescripcion);
        builder.Property(e => e.CreadoEn).HasColumnName("creado_en").IsRequired();
        builder.Property(e => e.ActualizadoEn).HasColumnName("actualizado_en").IsRequired();
        builder.HasIndex(e => e.SujetoId).HasDatabaseName("ix_email_sujeto_sujeto");
        builder.Ignore(e => e.EventosDominio);
    }
}

internal sealed class RepositorioContactabilidad : IRepositorioContactabilidad, IConsultaCuentasTerceros, IConsultaContactabilidad
{
    private readonly TercerosDbContext _c;

    public RepositorioContactabilidad(TercerosDbContext c) => _c = c;

    public async Task<IReadOnlyDictionary<Guid, ContactabilidadDto>> DeSujetosAsync(IReadOnlyCollection<Guid> sujetoIds, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(sujetoIds);
        if (sujetoIds.Count == 0)
        {
            return new Dictionary<Guid, ContactabilidadDto>();
        }

        var ids = sujetoIds.Distinct().ToList();
        var sujetos = await _c.Sujetos.AsNoTracking().Where(s => ids.Contains(s.Id)).ToListAsync(ct).ConfigureAwait(false);
        var emails = (await _c.EmailsSujeto.AsNoTracking().Where(x => ids.Contains(x.SujetoId)).ToListAsync(ct).ConfigureAwait(false))
            .ToLookup(x => x.SujetoId);
        var contactos = (await _c.ContactosSujeto.AsNoTracking().Where(x => ids.Contains(x.SujetoId)).ToListAsync(ct).ConfigureAwait(false))
            .ToLookup(x => x.SujetoId);
        var direcciones = (await _c.DireccionesSujeto.AsNoTracking().Where(x => ids.Contains(x.SujetoId)).ToListAsync(ct).ConfigureAwait(false))
            .ToLookup(x => x.SujetoId);

        return sujetos.ToDictionary(s => s.Id, s => new ContactabilidadDto(
            s.Id, s.Telefono, s.Movil, s.Fax, s.Web,
            emails[s.Id].OrderBy(e => e.Uso).ThenBy(e => e.CreadoEn).Select(EmailSujetoDto.Desde).ToList(),
            contactos[s.Id].OrderByDescending(x => x.Principal).ThenBy(x => x.Nombre, StringComparer.OrdinalIgnoreCase).Select(ContactoSujetoDto.Desde).ToList(),
            direcciones[s.Id].OrderBy(d => d.Uso).ThenByDescending(d => d.Predeterminada).ThenBy(d => d.CreadoEn).Select(DireccionSujetoDto.Desde).ToList(),
            [],
            ConsentimientoComunicaciones.De(s)));
    }

    public async Task<IReadOnlyList<DireccionSujeto>> DireccionesAsync(Guid sujetoId, CancellationToken ct = default) =>
        await _c.DireccionesSujeto.Where(d => d.SujetoId == sujetoId).OrderBy(d => d.Uso).ThenByDescending(d => d.Predeterminada).ThenBy(d => d.CreadoEn).ToListAsync(ct).ConfigureAwait(false);
    public Task<DireccionSujeto?> DireccionAsync(Guid id, CancellationToken ct = default) => _c.DireccionesSujeto.SingleOrDefaultAsync(d => d.Id == id, ct);
    public void AgregarDireccion(DireccionSujeto d) => _c.DireccionesSujeto.Add(d);
    public void EliminarDireccion(DireccionSujeto d) => _c.DireccionesSujeto.Remove(d);

    public async Task<IReadOnlyList<ContactoSujeto>> ContactosAsync(Guid sujetoId, CancellationToken ct = default) =>
        await _c.ContactosSujeto.Where(x => x.SujetoId == sujetoId).OrderByDescending(x => x.Principal).ThenBy(x => x.Nombre).ToListAsync(ct).ConfigureAwait(false);
    public Task<ContactoSujeto?> ContactoAsync(Guid id, CancellationToken ct = default) => _c.ContactosSujeto.SingleOrDefaultAsync(x => x.Id == id, ct);
    public void AgregarContacto(ContactoSujeto c) => _c.ContactosSujeto.Add(c);
    public void EliminarContacto(ContactoSujeto c) => _c.ContactosSujeto.Remove(c);

    public async Task<IReadOnlyList<EmailSujeto>> EmailsAsync(Guid sujetoId, CancellationToken ct = default) =>
        await _c.EmailsSujeto.Where(x => x.SujetoId == sujetoId).OrderBy(x => x.Uso).ThenBy(x => x.CreadoEn).ToListAsync(ct).ConfigureAwait(false);
    public Task<EmailSujeto?> EmailAsync(Guid id, CancellationToken ct = default) => _c.EmailsSujeto.SingleOrDefaultAsync(x => x.Id == id, ct);
    public void AgregarEmail(EmailSujeto e) => _c.EmailsSujeto.Add(e);
    public void EliminarEmail(EmailSujeto e) => _c.EmailsSujeto.Remove(e);

    public async Task<IReadOnlyList<CuentaBancariaSujeto>> CuentasAsync(Guid sujetoId, CancellationToken ct = default) =>
        await _c.CuentasBancariasSujeto.Where(x => x.SujetoId == sujetoId).OrderBy(x => x.CreadoEn).ThenBy(x => x.Iban).ToListAsync(ct).ConfigureAwait(false);
    public Task<CuentaBancariaSujeto?> CuentaAsync(Guid id, CancellationToken ct = default) => _c.CuentasBancariasSujeto.SingleOrDefaultAsync(x => x.Id == id, ct);
    public void AgregarCuenta(CuentaBancariaSujeto c) => _c.CuentasBancariasSujeto.Add(c);
    public void EliminarCuenta(CuentaBancariaSujeto c) => _c.CuentasBancariasSujeto.Remove(c);

    public async Task<IReadOnlyDictionary<Guid, CuentaPredeterminadaDto>> PredeterminadasAsync(IReadOnlyCollection<Guid> sujetoIds, UsoCuentaBancaria uso, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(sujetoIds);
        if (sujetoIds.Count == 0)
        {
            return new Dictionary<Guid, CuentaPredeterminadaDto>();
        }

        var ids = sujetoIds.Distinct().ToList();
        var cuentas = await CuentasPredeterminadas.Consulta(_c, ids, uso).AsNoTracking().ToListAsync(ct).ConfigureAwait(false);
        var directorio = await ServicioEntidadesBancarias.CargarAsync(_c, ct).ConfigureAwait(false);
        return cuentas.GroupBy(c => c.SujetoId).ToDictionary(g => g.Key, g => Vista(g.First(), directorio));
    }

    public async Task<IReadOnlyDictionary<Guid, CuentaPredeterminadaDto>> ActivasAsync(IReadOnlyCollection<Guid> cuentaIds, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(cuentaIds);
        if (cuentaIds.Count == 0)
        {
            return new Dictionary<Guid, CuentaPredeterminadaDto>();
        }

        var ids = cuentaIds.Distinct().ToList();
        var cuentas = await _c.CuentasBancariasSujeto.AsNoTracking().Where(c => ids.Contains(c.Id) && c.Activa).ToListAsync(ct).ConfigureAwait(false);
        var directorio = await ServicioEntidadesBancarias.CargarAsync(_c, ct).ConfigureAwait(false);
        return cuentas.ToDictionary(c => c.Id, c => Vista(c, directorio));
    }

    private static CuentaPredeterminadaDto Vista(CuentaBancariaSujeto c, IDirectorioEntidadesBancarias directorio)
    {
        var conocida = directorio.DeIban(c.Iban);
        return new(c.SujetoId, c.Id, c.Iban, c.Bic ?? conocida?.Bic, c.Entidad ?? conocida?.Nombre, c.Titular);
    }
}

/// <summary>Cuenta predeterminada de cada sujeto para un uso (el IBAN que muestran las fichas y que usan cobros y pagos).</summary>
internal static class CuentasPredeterminadas
{
    public static IQueryable<CuentaBancariaSujeto> Consulta(TercerosDbContext c, IReadOnlyCollection<Guid> sujetoIds, UsoCuentaBancaria uso) =>
        c.CuentasBancariasSujeto.Where(x => sujetoIds.Contains(x.SujetoId) && x.Activa
            && (uso == UsoCuentaBancaria.Cobros ? x.PredeterminadaCobros : x.PredeterminadaPagos));

    public static async Task<IReadOnlyDictionary<Guid, string>> IbanesAsync(TercerosDbContext c, IEnumerable<Guid?> sujetoIds, UsoCuentaBancaria uso, CancellationToken ct)
    {
        var ids = sujetoIds.Where(s => s is not null).Select(s => s!.Value).Distinct().ToList();
        if (ids.Count == 0)
        {
            return new Dictionary<Guid, string>();
        }

        var filas = await Consulta(c, ids, uso).AsNoTracking().Select(x => new { x.SujetoId, x.Iban }).ToListAsync(ct).ConfigureAwait(false);
        return filas.GroupBy(f => f.SujetoId).ToDictionary(g => g.Key, g => g.First().Iban);
    }

    public static string? De(IReadOnlyDictionary<Guid, string> ibanes, Guid? sujetoId) =>
        sujetoId is { } s && ibanes.TryGetValue(s, out var iban) ? iban : null;
}

/// <summary>
/// Vista de los clientes con lo que está en su sujeto: el IBAN de su cuenta predeterminada para cobros y su
/// mandato SEPA en la empresa activa (el activo de esa cuenta o, si no, el más reciente).
/// </summary>
internal static class VistasClientes
{
    public static async Task<IReadOnlyList<ClienteDto>> DeAsync(TercerosDbContext c, IReadOnlyList<Cliente> clientes, CancellationToken ct)
    {
        var ids = clientes.Where(x => x.SujetoId is not null).Select(x => x.SujetoId!.Value).Distinct().ToList();
        var seFacturanA = clientes.Select(x => x.FacturarAId).OfType<Guid>().Distinct().ToList();
        var nombres = seFacturanA.Count == 0 ? [] : await c.Clientes.AsNoTracking().Where(x => seFacturanA.Contains(x.Id)).ToDictionaryAsync(x => x.Id, x => x.Nombre, ct).ConfigureAwait(false);
        if (ids.Count == 0)
        {
            return clientes.Select(x => ClienteDto.Desde(x) with { FacturarANombre = SeFacturaA(x) }).ToList();
        }

        var cuentas = (await CuentasPredeterminadas.Consulta(c, ids, UsoCuentaBancaria.Cobros).AsNoTracking()
            .Select(x => new { x.SujetoId, x.Id, x.Iban }).ToListAsync(ct).ConfigureAwait(false))
            .GroupBy(x => x.SujetoId).ToDictionary(g => g.Key, g => g.First());
        var mandatos = (await c.MandatosSepa.AsNoTracking().Where(m => ids.Contains(m.SujetoId) && m.FechaBaja == null).ToListAsync(ct).ConfigureAwait(false))
            .GroupBy(m => m.SujetoId)
            .ToDictionary(g => g.Key, g => MandatosSepa.DeLaFicha(g, cuentas.TryGetValue(g.Key, out var cc) ? cc.Id : null));
        return clientes.Select(x =>
        {
            var cuenta = x.SujetoId is { } s && cuentas.TryGetValue(s, out var cc) ? cc : null;
            var mandato = x.SujetoId is { } s2 && mandatos.TryGetValue(s2, out var m) && m is not null ? new MandatoFicha(m.Referencia, m.FechaFirma) : null;
            return ClienteDto.Desde(x, cuenta?.Iban, mandato) with { FacturarANombre = SeFacturaA(x) };
        }).ToList();

        string? SeFacturaA(Cliente x) => x.FacturarAId is { } suyo ? nombres.GetValueOrDefault(suyo) : null;
    }
}

internal sealed class ConfiguracionMandatoSepa : IEntityTypeConfiguration<MandatoSepa>
{
    public void Configure(EntityTypeBuilder<MandatoSepa> builder)
    {
        builder.ToTable("mandato_sepa");
        builder.HasKey(m => m.Id);
        builder.Property(m => m.Id).HasColumnName("id");
        builder.Property(m => m.EmpresaId).HasColumnName("empresa_id").IsRequired();
        builder.Property(m => m.SujetoId).HasColumnName("sujeto_id").IsRequired();
        builder.Property(m => m.CuentaId).HasColumnName("cuenta_id");
        builder.Property(m => m.Referencia).HasColumnName("referencia").HasMaxLength(MandatoSepa.LongitudMaximaReferencia).IsRequired();
        builder.Property(m => m.Esquema).HasColumnName("esquema").HasMaxLength(10).HasConversion<string>().IsRequired();
        builder.Property(m => m.Tipo).HasColumnName("tipo").HasMaxLength(12).HasConversion<string>().IsRequired();
        builder.Property(m => m.FechaFirma).HasColumnName("fecha_firma");
        builder.Property(m => m.FechaBaja).HasColumnName("fecha_baja");
        builder.Property(m => m.MotivoBaja).HasColumnName("motivo_baja").HasMaxLength(MandatoSepa.LongitudMaximaMotivoBaja);
        builder.Property(m => m.Notas).HasColumnName("notas").HasMaxLength(MandatoSepa.LongitudMaximaNotas);
        builder.Property(m => m.CreadoEn).HasColumnName("creado_en").IsRequired();
        builder.Property(m => m.ActualizadoEn).HasColumnName("actualizado_en").IsRequired();
        builder.Ignore(m => m.CodigoEsquema);
        builder.HasIndex(m => new { m.EmpresaId, m.Referencia }).IsUnique().HasDatabaseName("ux_mandato_sepa_referencia");
        builder.HasIndex(m => new { m.EmpresaId, m.SujetoId }).HasDatabaseName("ix_mandato_sepa_sujeto");
        builder.HasIndex(m => m.CuentaId).HasDatabaseName("ix_mandato_sepa_cuenta");
        builder.Ignore(m => m.EventosDominio);
    }
}

internal sealed class RepositorioMandatos : IRepositorioMandatos
{
    private readonly TercerosDbContext _c;

    public RepositorioMandatos(TercerosDbContext c) => _c = c;

    public async Task<IReadOnlyList<MandatoSepa>> DeSujetosAsync(IReadOnlyCollection<Guid> sujetoIds, CancellationToken ct = default) =>
        await _c.MandatosSepa.Where(m => sujetoIds.Contains(m.SujetoId)).OrderBy(m => m.CreadoEn).ToListAsync(ct).ConfigureAwait(false);

    public Task<MandatoSepa?> ObtenerAsync(Guid id, CancellationToken ct = default) => _c.MandatosSepa.SingleOrDefaultAsync(m => m.Id == id, ct);

    public async Task<MandatoSepa?> PorReferenciaAsync(string referencia, CancellationToken ct = default)
    {
        // Sin distinguir mayúsculas: «mnd-1» y «MND-1» serían el mismo mandato para quien los lee.
        ArgumentNullException.ThrowIfNull(referencia);
        var patron = referencia.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("%", "\\%", StringComparison.Ordinal).Replace("_", "\\_", StringComparison.Ordinal);
        var iguales = await _c.MandatosSepa.Where(m => EF.Functions.ILike(m.Referencia, patron)).ToListAsync(ct).ConfigureAwait(false);
        return iguales.Find(m => m.Referencia == referencia) ?? iguales.FirstOrDefault();
    }

    public async Task<AlxorCore.Nucleo.Comun.Direccion?> DomicilioDeudorAsync(Guid sujetoId, CancellationToken ct = default)
    {
        var fiscal = await _c.DireccionesSujeto.AsNoTracking()
            .Where(d => d.SujetoId == sujetoId && d.Uso == UsoDireccion.Fiscal)
            .OrderByDescending(d => d.Predeterminada).ThenBy(d => d.CreadoEn)
            .FirstOrDefaultAsync(ct).ConfigureAwait(false);
        if (fiscal is not null && !string.IsNullOrWhiteSpace(fiscal.Direccion.Calle))
        {
            return fiscal.Direccion;
        }

        var cliente = await _c.Clientes.AsNoTracking().Where(c => c.SujetoId == sujetoId).OrderBy(c => c.CreadoEn).FirstOrDefaultAsync(ct).ConfigureAwait(false);
        return cliente?.Direccion ?? fiscal?.Direccion;
    }

    public async Task<IReadOnlyList<MandatoSepa>> DeCuentasAsync(IReadOnlyCollection<Guid> cuentaIds, CancellationToken ct = default) =>
        await _c.MandatosSepa.Where(m => m.CuentaId != null && cuentaIds.Contains(m.CuentaId.Value)).ToListAsync(ct).ConfigureAwait(false);

    public void Agregar(MandatoSepa mandato) => _c.MandatosSepa.Add(mandato);

    public void Eliminar(MandatoSepa mandato) => _c.MandatosSepa.Remove(mandato);
}

/// <summary>Publica el overlay de condiciones por empresa de clientes y proveedores para los demás módulos.</summary>
internal sealed class AdaptadorCondicionesTerceros : ICondicionesTerceros
{
    private readonly IRepositorioCondicionesTercero _repo;

    public AdaptadorCondicionesTerceros(IRepositorioCondicionesTercero repo) => _repo = repo;

    public async Task<CondicionesTerceroEnEmpresa?> ClienteAsync(Guid empresaId, Guid clienteId, CancellationToken ct = default) =>
        (await ClientesAsync(empresaId, [clienteId], ct).ConfigureAwait(false)).GetValueOrDefault(clienteId);

    public async Task<CondicionesTerceroEnEmpresa?> ProveedorAsync(Guid empresaId, Guid proveedorId, CancellationToken ct = default) =>
        (await ProveedoresAsync(empresaId, [proveedorId], ct).ConfigureAwait(false)).GetValueOrDefault(proveedorId);

    public Task<IReadOnlyDictionary<Guid, CondicionesTerceroEnEmpresa>> ClientesAsync(Guid empresaId, IReadOnlyCollection<Guid> clienteIds, CancellationToken ct = default) =>
        DeAsync(empresaId, TipoTercero.Cliente, clienteIds, ct);

    public Task<IReadOnlyDictionary<Guid, CondicionesTerceroEnEmpresa>> ProveedoresAsync(Guid empresaId, IReadOnlyCollection<Guid> proveedorIds, CancellationToken ct = default) =>
        DeAsync(empresaId, TipoTercero.Proveedor, proveedorIds, ct);

    private async Task<IReadOnlyDictionary<Guid, CondicionesTerceroEnEmpresa>> DeAsync(Guid empresaId, TipoTercero tipo, IReadOnlyCollection<Guid> ids, CancellationToken ct)
    {
        var lista = await _repo.DeEmpresaAsync(empresaId, tipo, ids, ct).ConfigureAwait(false);
        return lista.ToDictionary(c => c.TerceroId, c => new CondicionesTerceroEnEmpresa(
            c.FormaPagoId, c.DiasVencimiento, c.DiasPago, c.CuentaBancariaSujetoId, c.CuentaBancariaEmpresaId, c.CuentaGasto));
    }
}

/// <summary>Da a Catálogo lo que necesita de los clientes y de sus tipos para ponerles precio.</summary>
internal sealed class AdaptadorClientesDeVenta : IClientesDeVenta
{
    private readonly TercerosDbContext _contexto;

    public AdaptadorClientesDeVenta(TercerosDbContext contexto) => _contexto = contexto;

    public async Task<ClienteDeVenta?> ObtenerAsync(Guid empresaId, Guid clienteId, CancellationToken ct = default)
    {
        if (await _contexto.Clientes.AsNoTracking().Where(c => c.Id == clienteId).Select(c => new { c.Nombre, c.TarifaId, c.Tipo }).SingleOrDefaultAsync(ct).ConfigureAwait(false) is not { } cliente)
        {
            return null;
        }

        var enEmpresa = await _contexto.CondicionesTerceros.IgnoreQueryFilters().AsNoTracking()
            .Where(c => c.EmpresaId == empresaId && c.Tipo == TipoTercero.Cliente && c.TerceroId == clienteId).Select(c => c.TarifaId).SingleOrDefaultAsync(ct).ConfigureAwait(false);
        // El cliente guarda el nombre de su tipo, sin distinguir mayúsculas.
        var tipo = string.IsNullOrWhiteSpace(cliente.Tipo) ? null
            : (await _contexto.TiposTercero.AsNoTracking().ToListAsync(ct).ConfigureAwait(false)).Find(t => t.SeLlama(cliente.Tipo));
        return new ClienteDeVenta(clienteId, cliente.Nombre, enEmpresa ?? cliente.TarifaId, tipo?.Id, tipo?.Nombre);
    }

    public async Task<IReadOnlyDictionary<Guid, (string? Codigo, string Nombre)>> ClientesAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct = default) =>
        ids.Count == 0 ? new Dictionary<Guid, (string?, string)>()
            : (await _contexto.Clientes.AsNoTracking().Where(c => ids.Contains(c.Id)).Select(c => new { c.Id, c.Codigo, c.Nombre }).ToListAsync(ct).ConfigureAwait(false)).ToDictionary(c => c.Id, c => (c.Codigo, c.Nombre));

    public async Task<IReadOnlyDictionary<Guid, string>> TiposAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct = default) =>
        ids.Count == 0 ? new Dictionary<Guid, string>()
            : (await _contexto.TiposTercero.AsNoTracking().Where(t => ids.Contains(t.Id)).ToListAsync(ct).ConfigureAwait(false)).Where(t => t.AplicaACliente).ToDictionary(t => t.Id, t => t.Nombre);
}

/// <summary>Factoría en tiempo de diseño para migraciones.</summary>
public sealed class TercerosDbContextFactory : IDesignTimeDbContextFactory<TercerosDbContext>
{
    public TercerosDbContext CreateDbContext(string[] args)
    {
        var conexion = Environment.GetEnvironmentVariable("ALXOR_MIGRACIONES_CONEXION")
            ?? "Host=localhost;Port=5432;Database=alxor;Username=postgres;Password=postgres";
        var opciones = new DbContextOptionsBuilder<TercerosDbContext>().UseNpgsql(conexion).Options;
        return new TercerosDbContext(opciones, new PublicadorInactivo(), new ContextoVacio());
    }

    private sealed class PublicadorInactivo : IPublicadorEventos
    {
        public Task PublicarAsync(IReadOnlyCollection<IEventoDominio> eventos, CancellationToken ct = default) => Task.CompletedTask;
    }

    private sealed class ContextoVacio : IContextoEmpresa
    {
        public Guid? EmpresaId => null;
    }
}
