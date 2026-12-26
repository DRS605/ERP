using AlxorCore.Nucleo.Comun;
using AlxorCore.Organizacion.Dominio;
using AlxorCore.Persistencia;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace AlxorCore.Organizacion.Infraestructura.Persistencia.Configuraciones;

internal sealed class ConfiguracionEmpresa : IEntityTypeConfiguration<Empresa>
{
    public void Configure(EntityTypeBuilder<Empresa> builder)
    {
        builder.ToTable("empresa");
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).HasColumnName("id");

        builder.Property(e => e.GrupoId).HasColumnName("grupo_id").IsRequired();
        builder.HasIndex(e => e.GrupoId).HasDatabaseName("ix_empresa_grupo");

        builder.Property(e => e.Nif)
            .HasColumnName("nif")
            .HasMaxLength(20)
            .HasConversion(n => n.Valor, v => Nif.Rehidratar(v))
            .IsRequired();
        builder.HasIndex(e => e.Nif).IsUnique().HasDatabaseName("ux_empresa_nif");

        builder.Property(e => e.RazonSocial)
            .HasColumnName("razon_social")
            .HasMaxLength(Empresa.LongitudMaximaRazonSocial)
            .IsRequired();

        builder.OwnsOne(e => e.Direccion, d =>
        {
            d.Property(p => p.Calle).HasColumnName("direccion_calle").HasMaxLength(200);
            d.Property(p => p.CodigoPostal).HasColumnName("direccion_cp").HasMaxLength(10);
            d.Property(p => p.Poblacion).HasColumnName("direccion_poblacion").HasMaxLength(120);
            d.Property(p => p.Provincia).HasColumnName("direccion_provincia").HasMaxLength(120);
            d.Property(p => p.Pais).HasColumnName("direccion_pais").HasMaxLength(2);
        });

        builder.Property(e => e.RegimenIva).HasColumnName("regimen_iva").HasMaxLength(30).HasConversion<string>().IsRequired();
        builder.Property(e => e.Moneda).HasColumnName("moneda").HasMaxLength(3).IsRequired();
        builder.Property(e => e.Pais).HasColumnName("pais").HasMaxLength(2).IsRequired();
        builder.Property(e => e.Iban).HasColumnName("iban").HasMaxLength(34);
        builder.Property(e => e.IdentificadorAcreedor).HasColumnName("identificador_acreedor").HasMaxLength(35);
        builder.Property(e => e.MetodoValoracion).HasColumnName("metodo_valoracion").HasMaxLength(20).HasConversion<string>().IsRequired();
        builder.Property(e => e.ControlRiesgo).HasColumnName("control_riesgo").HasMaxLength(20).HasConversion<string>().IsRequired();
        builder.Property(e => e.RiesgoIncluyeServidoSinFacturar).HasColumnName("riesgo_incluye_servido_sin_facturar").IsRequired();
        builder.Property(e => e.RiesgoIncluyePedidosSinServir).HasColumnName("riesgo_incluye_pedidos_sin_servir").IsRequired();
        builder.Property(e => e.ModalidadFacturacion).HasColumnName("modalidad_facturacion").HasMaxLength(20).HasConversion<string>()
            .HasDefaultValue(AlxorCore.Organizacion.Dominio.ModalidadFacturacion.NoVerifactu).IsRequired();
        builder.Property(e => e.Plan).HasColumnName("plan").HasMaxLength(20).HasConversion<string>().HasDefaultValue(AlxorCore.Organizacion.Dominio.PlanSuscripcion.Autonomo).IsRequired();
        builder.Property(e => e.ExigirDobleFactor).HasColumnName("exigir_doble_factor").HasDefaultValue(false).IsRequired();
        builder.Property(e => e.Telefono).HasColumnName("telefono").HasMaxLength(40);
        builder.Property(e => e.Web).HasColumnName("web").HasMaxLength(120);
        builder.Property(e => e.EmailContacto).HasColumnName("email_contacto").HasMaxLength(254);
        builder.Property(e => e.ColorPrincipal).HasColumnName("color_principal").HasMaxLength(7);
        builder.Property(e => e.TextoPie).HasColumnName("texto_pie").HasMaxLength(Empresa.LongitudMaximaTexto);
        builder.Property(e => e.LogoPng).HasColumnName("logo_png").HasColumnType("bytea");
        builder.Property(e => e.CreadoEn).HasColumnName("creado_en").IsRequired();
        builder.Property(e => e.ActualizadoEn).HasColumnName("actualizado_en").IsRequired();

        builder.Ignore(e => e.EventosDominio);
    }
}

internal sealed class ConfiguracionGrupo : IEntityTypeConfiguration<Grupo>
{
    public void Configure(EntityTypeBuilder<Grupo> builder)
    {
        builder.ToTable("grupo");
        builder.HasKey(g => g.Id);
        builder.Property(g => g.Id).HasColumnName("id");
        builder.Property(g => g.Nombre).HasColumnName("nombre").HasMaxLength(Grupo.LongitudMaximaNombre).IsRequired();
        builder.Property(g => g.CreadoEn).HasColumnName("creado_en").IsRequired();
        builder.Ignore(g => g.EventosDominio);
    }
}

internal sealed class ConfiguracionMembresia : IEntityTypeConfiguration<Membresia>
{
    public void Configure(EntityTypeBuilder<Membresia> builder)
    {
        builder.ToTable("membresia");
        builder.HasKey(m => m.Id);
        builder.Property(m => m.Id).HasColumnName("id");
        builder.Property(m => m.UsuarioId).HasColumnName("usuario_id").IsRequired();
        builder.Property(m => m.EmpresaId).HasColumnName("empresa_id").IsRequired();
        builder.Property(m => m.RolCodigo).HasColumnName("rol_codigo").HasMaxLength(64).IsRequired();
        builder.Property(m => m.Estado).HasColumnName("estado").HasMaxLength(20).HasConversion<string>().IsRequired();
        builder.Property(m => m.AvisosPorCorreo).HasColumnName("avisos_por_correo").HasMaxLength(20).HasConversion<string>();
        builder.Property(m => m.CreadoEn).HasColumnName("creado_en").IsRequired();

        builder.HasIndex(m => new { m.UsuarioId, m.EmpresaId }).IsUnique().HasDatabaseName("ux_membresia_usuario_empresa");
        builder.Ignore(m => m.EventosDominio);
    }
}

internal sealed class ConfiguracionSerie : IEntityTypeConfiguration<SerieNumeracion>
{
    public void Configure(EntityTypeBuilder<SerieNumeracion> builder)
    {
        builder.ToTable("serie_numeracion");
        builder.HasKey(s => s.Id);
        builder.Property(s => s.Id).HasColumnName("id");
        builder.Property(s => s.EmpresaId).HasColumnName("empresa_id").IsRequired();
        builder.Property(s => s.TipoDocumento).HasColumnName("tipo_documento").HasMaxLength(40).HasConversion<string>().IsRequired();
        builder.Property(s => s.Prefijo).HasColumnName("prefijo").HasMaxLength(SerieNumeracion.LongitudMaximaPrefijo).IsRequired();
        builder.Property(s => s.Nombre).HasColumnName("nombre").HasMaxLength(SerieNumeracion.LongitudMaximaNombre).IsRequired();
        builder.Property(s => s.ReiniciaCadaAnio).HasColumnName("reinicia_cada_anio").IsRequired();
        builder.Property(s => s.SeElige).HasColumnName("se_elige").IsRequired();
        builder.Property(s => s.Activa).HasColumnName("activa").IsRequired();
        builder.Property(s => s.Inicios).HasColumnName("inicios").HasColumnType("jsonb").IsRequired().HasDefaultValueSql("'[]'::jsonb")
            .HasConversion(AlxorCore.Persistencia.ConversionJson.Lista<InicioSerie>(), AlxorCore.Persistencia.ConversionJson.ComparadorLista<InicioSerie>());
        builder.Property(s => s.CreadoEn).HasColumnName("creado_en").IsRequired();

        builder.HasIndex(s => new { s.EmpresaId, s.TipoDocumento, s.Prefijo }).IsUnique().HasDatabaseName("ux_serie_numeracion_empresa_tipo_prefijo");
        builder.Ignore(s => s.EventosDominio);
    }
}

internal sealed class ConfiguracionAsignacionSerie : IEntityTypeConfiguration<AsignacionSerie>
{
    public void Configure(EntityTypeBuilder<AsignacionSerie> builder)
    {
        builder.ToTable("asignacion_serie");
        builder.HasKey(a => a.Id);
        builder.Property(a => a.Id).HasColumnName("id");
        builder.Property(a => a.EmpresaId).HasColumnName("empresa_id").IsRequired();
        builder.Property(a => a.TipoDocumento).HasColumnName("tipo_documento").HasMaxLength(40).HasConversion<string>().IsRequired();
        builder.Property(a => a.Ambito).HasColumnName("ambito").HasMaxLength(20).HasConversion<string>().IsRequired();
        builder.Property(a => a.TerceroId).HasColumnName("tercero_id").IsRequired();
        builder.Property(a => a.Prefijo).HasColumnName("prefijo").HasMaxLength(SerieNumeracion.LongitudMaximaPrefijo).IsRequired();
        builder.Property(a => a.CreadoEn).HasColumnName("creado_en").IsRequired();

        builder.HasIndex(a => new { a.EmpresaId, a.TipoDocumento, a.Ambito, a.TerceroId })
            .IsUnique()
            .HasDatabaseName("ux_asignacion_serie");
        builder.Ignore(a => a.EventosDominio);
    }
}

internal sealed class ConfiguracionActividadNegocio : IEntityTypeConfiguration<ActividadNegocio>
{
    public void Configure(EntityTypeBuilder<ActividadNegocio> builder)
    {
        builder.ToTable("actividad_negocio");
        builder.HasKey(a => a.Id);
        builder.Property(a => a.Id).HasColumnName("id");
        builder.Property(a => a.GrupoId).HasColumnName("grupo_id").IsRequired();
        builder.HasIndex(a => a.GrupoId).HasDatabaseName("ix_actividad_negocio_grupo");
        builder.Property(a => a.Nombre).HasColumnName("nombre").HasMaxLength(ActividadNegocio.LongitudMaximaNombre).IsRequired();
        builder.Property(a => a.Activa).HasColumnName("activa").IsRequired();
        builder.Property(a => a.CreadoEn).HasColumnName("creado_en").IsRequired();
        builder.Property(a => a.ActualizadoEn).HasColumnName("actualizado_en").IsRequired();
        builder.Ignore(a => a.EventosDominio);
    }
}

internal sealed class ConfiguracionParametroCodificacion : IEntityTypeConfiguration<ParametroCodificacion>
{
    public void Configure(EntityTypeBuilder<ParametroCodificacion> builder)
    {
        builder.ToTable("parametro_codificacion");
        builder.HasKey(p => p.Id);
        builder.Property(p => p.Id).HasColumnName("id");
        builder.Property(p => p.GrupoId).HasColumnName("grupo_id").IsRequired();
        builder.Property(p => p.Entidad).HasColumnName("entidad").HasMaxLength(40).IsRequired();
        builder.Property(p => p.Longitud).HasColumnName("longitud").IsRequired();
        builder.Property(p => p.Prefijo).HasColumnName("prefijo").HasMaxLength(6).IsRequired().HasDefaultValue(string.Empty);
        builder.Property(p => p.CreadoEn).HasColumnName("creado_en").IsRequired();
        builder.Property(p => p.ActualizadoEn).HasColumnName("actualizado_en").IsRequired();
        builder.HasIndex(p => new { p.GrupoId, p.Entidad }).IsUnique().HasDatabaseName("ux_parametro_codificacion_grupo_entidad");
        builder.Ignore(p => p.EventosDominio);
    }
}

internal sealed class ConfiguracionVisibilidadActividad : IEntityTypeConfiguration<VisibilidadActividad>
{
    public void Configure(EntityTypeBuilder<VisibilidadActividad> builder)
    {
        builder.ToTable("visibilidad_actividad");
        builder.HasKey(v => v.Id);
        builder.Property(v => v.Id).HasColumnName("id");
        builder.Property(v => v.GrupoId).HasColumnName("grupo_id").IsRequired();
        builder.Property(v => v.UsuarioId).HasColumnName("usuario_id").IsRequired();
        builder.Property(v => v.Area).HasColumnName("area").HasMaxLength(20).HasConversion<string>().IsRequired();
        builder.Property(v => v.ActividadNegocioId).HasColumnName("actividad_negocio_id").IsRequired();
        builder.Property(v => v.CreadoEn).HasColumnName("creado_en").IsRequired();

        builder.HasIndex(v => new { v.GrupoId, v.UsuarioId, v.Area, v.ActividadNegocioId })
            .IsUnique()
            .HasDatabaseName("ux_visibilidad_grupo_usuario_area_actividad");
        builder.HasIndex(v => new { v.UsuarioId, v.Area }).HasDatabaseName("ix_visibilidad_usuario_area");
        builder.Ignore(v => v.EventosDominio);
    }
}

internal sealed class ConfiguracionRolPersonalizado : IEntityTypeConfiguration<RolPersonalizado>
{
    public void Configure(EntityTypeBuilder<RolPersonalizado> builder)
    {
        builder.ToTable("rol_personalizado");
        builder.HasKey(r => r.Id);
        builder.Property(r => r.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(r => r.EmpresaId).HasColumnName("empresa_id").IsRequired();
        builder.Property(r => r.Nombre).HasColumnName("nombre").HasMaxLength(RolPersonalizado.LongitudMaximaNombre).IsRequired();
        builder.Property(r => r.PermisosCsv).HasColumnName("permisos").IsRequired();
        builder.Property(r => r.CreadoEn).HasColumnName("creado_en").IsRequired();
        builder.Property(r => r.ActualizadoEn).HasColumnName("actualizado_en").IsRequired();
        builder.HasIndex(r => new { r.EmpresaId, r.Nombre }).IsUnique().HasDatabaseName("ux_rol_personalizado_empresa_nombre");
        builder.Ignore(r => r.EventosDominio);
    }
}

internal sealed class ConfiguracionModuloEmpresa : IEntityTypeConfiguration<ModuloEmpresa>
{
    public void Configure(EntityTypeBuilder<ModuloEmpresa> builder)
    {
        builder.ToTable("modulo_empresa");
        builder.HasKey(m => m.Id);
        builder.Property(m => m.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(m => m.EmpresaId).HasColumnName("empresa_id").IsRequired();
        builder.Property(m => m.Clave).HasColumnName("clave").HasMaxLength(40).IsRequired();
        builder.Property(m => m.Activo).HasColumnName("activo").IsRequired();
        builder.Property(m => m.ActualizadoEn).HasColumnName("actualizado_en").IsRequired();
        builder.HasIndex(m => new { m.EmpresaId, m.Clave }).IsUnique().HasDatabaseName("ux_modulo_empresa_empresa_clave");
        builder.Ignore(m => m.EventosDominio);
    }
}

internal sealed class ConfiguracionFormaPago : IEntityTypeConfiguration<FormaPago>
{
    public void Configure(EntityTypeBuilder<FormaPago> builder)
    {
        builder.ToTable("forma_pago");
        builder.HasKey(f => f.Id);
        builder.Property(f => f.Id).HasColumnName("id");
        builder.Property(f => f.EmpresaId).HasColumnName("empresa_id").IsRequired();
        builder.Property(f => f.Nombre).HasColumnName("nombre").HasMaxLength(FormaPago.LongitudMaximaNombre).IsRequired();
        builder.Property(f => f.NombreEnIdiomas).HasColumnName("nombre_idiomas").HasColumnType("jsonb").IsRequired().HasDefaultValueSql("'{}'::jsonb")
            .HasConversion(ConversionJson.Textos(), ConversionJson.ComparadorTextos());
        builder.Property(f => f.GeneraVencimiento).HasColumnName("genera_vencimiento").IsRequired();
        builder.Property(f => f.DiasVencimiento).HasColumnName("dias_vencimiento").IsRequired();
        builder.Property(f => f.NumeroPlazos).HasColumnName("numero_plazos").IsRequired().HasDefaultValue(1);
        builder.Property(f => f.DiasEntrePlazos).HasColumnName("dias_entre_plazos").IsRequired().HasDefaultValue(0);
        builder.Property(f => f.DiaPagoFijo).HasColumnName("dia_pago_fijo");
        builder.Property(f => f.RegistrarPagoAutomatico).HasColumnName("registrar_pago_automatico").IsRequired();
        builder.Property(f => f.Activo).HasColumnName("activo").IsRequired();
        builder.Property(f => f.Codigo).HasColumnName("codigo").HasMaxLength(FormaPago.LongitudMaximaCodigo).IsRequired().HasDefaultValue(string.Empty);
        builder.Property(f => f.Medio).HasColumnName("medio").HasMaxLength(20).HasConversion<string>().IsRequired().HasDefaultValue(MedioPago.NoIndicado);
        builder.Property(f => f.Uso).HasColumnName("uso").HasMaxLength(10).HasConversion<string>().IsRequired().HasDefaultValue(UsoFormaPago.Ambos);
        builder.Property(f => f.FinDeMes).HasColumnName("fin_de_mes").IsRequired().HasDefaultValue(false);
        builder.Property(f => f.Tramos).HasColumnName("tramos").HasMaxLength(1000).IsRequired()
            .HasConversion(TramosFormaPago.Conversor, TramosFormaPago.Comparador);
        builder.HasIndex(f => f.EmpresaId).HasDatabaseName("ix_forma_pago_empresa");
        builder.HasIndex(f => new { f.EmpresaId, f.Codigo }).IsUnique().HasDatabaseName("ux_forma_pago_empresa_codigo");
        builder.Ignore(f => f.EventosDominio);
        builder.Ignore(f => f.ResumenPlazos);
    }
}

/// <summary>
/// Los tramos de una forma de pago en una columna de texto: «días:porcentaje» separados por «;» (p. ej.
/// «30:50;90:50»), con punto decimal. Vacío = sin tramos.
/// </summary>
internal static class TramosFormaPago
{
    public static readonly ValueConverter<IReadOnlyList<TramoVencimiento>, string> Conversor = new(
        t => Escribir(t),
        s => Leer(s));

    public static readonly ValueComparer<IReadOnlyList<TramoVencimiento>> Comparador = new(
        (a, b) => (a == null && b == null) || (a != null && b != null && a.SequenceEqual(b)),
        t => t.Aggregate(0, (h, x) => HashCode.Combine(h, x.GetHashCode())),
        t => t.ToList());

    private static string Escribir(IReadOnlyList<TramoVencimiento> tramos) =>
        tramos.Count == 0 ? string.Empty
            : string.Join(';', tramos.Select(t => t.Dias.ToString(System.Globalization.CultureInfo.InvariantCulture) + ":" + t.Porcentaje.ToString(System.Globalization.CultureInfo.InvariantCulture)));

    private static IReadOnlyList<TramoVencimiento> Leer(string? texto) =>
        string.IsNullOrWhiteSpace(texto) ? Array.Empty<TramoVencimiento>()
            : texto.Split(';', StringSplitOptions.RemoveEmptyEntries)
                .Select(p => p.Split(':'))
                .Select(p => new TramoVencimiento(
                    int.Parse(p[0], System.Globalization.CultureInfo.InvariantCulture),
                    decimal.Parse(p[1], System.Globalization.CultureInfo.InvariantCulture)))
                .ToList();
}

internal sealed class ConfiguracionAjuste : IEntityTypeConfiguration<Ajuste>
{
    public void Configure(EntityTypeBuilder<Ajuste> builder)
    {
        builder.ToTable("ajuste");
        builder.HasKey(a => a.Id);
        builder.Property(a => a.Id).HasColumnName("id");
        builder.Property(a => a.GrupoId).HasColumnName("grupo_id").IsRequired();
        builder.Property(a => a.EmpresaId).HasColumnName("empresa_id");
        builder.Property(a => a.Clave).HasColumnName("clave").HasMaxLength(80).IsRequired();
        builder.Property(a => a.Valor).HasColumnName("valor").HasMaxLength(500).IsRequired();
        builder.Property(a => a.CreadoEn).HasColumnName("creado_en").IsRequired();
        builder.Property(a => a.ActualizadoEn).HasColumnName("actualizado_en").IsRequired();

        // El valor de grupo (empresa_id NULL) es único por clave; el override de empresa es único por (empresa, clave).
        // Dos índices filtrados porque PostgreSQL trata los NULL como distintos en un índice único normal.
        builder.HasIndex(a => new { a.GrupoId, a.Clave })
            .IsUnique().HasFilter("empresa_id IS NULL").HasDatabaseName("ux_ajuste_grupo_clave");
        builder.HasIndex(a => new { a.GrupoId, a.EmpresaId, a.Clave })
            .IsUnique().HasFilter("empresa_id IS NOT NULL").HasDatabaseName("ux_ajuste_grupo_empresa_clave");
        builder.Ignore(a => a.EventosDominio);
    }
}

internal sealed class ConfiguracionBloqueoDocumento : IEntityTypeConfiguration<BloqueoDocumento>
{
    public void Configure(EntityTypeBuilder<BloqueoDocumento> builder)
    {
        builder.ToTable("bloqueo_documento");
        builder.HasKey(b => b.Id);
        builder.Property(b => b.Id).HasColumnName("id");
        builder.Property(b => b.EmpresaId).HasColumnName("empresa_id").IsRequired();
        builder.Property(b => b.Tipo).HasColumnName("tipo").HasMaxLength(20).HasConversion<string>().IsRequired();
        builder.Property(b => b.FechaBloqueo).HasColumnName("fecha_bloqueo");
        builder.Property(b => b.CambiadoPor).HasColumnName("cambiado_por").HasMaxLength(200);
        builder.Property(b => b.CreadoEn).HasColumnName("creado_en").IsRequired();
        builder.Property(b => b.ActualizadoEn).HasColumnName("actualizado_en").IsRequired();
        builder.HasIndex(b => new { b.EmpresaId, b.Tipo }).IsUnique().HasDatabaseName("ux_bloqueo_documento_empresa_tipo");
        builder.Ignore(b => b.EventosDominio);
    }
}

internal sealed class ConfiguracionVistaInforme : IEntityTypeConfiguration<VistaInforme>
{
    public void Configure(EntityTypeBuilder<VistaInforme> builder)
    {
        builder.ToTable("vista_informe");
        builder.HasKey(v => v.Id);
        builder.Property(v => v.Id).HasColumnName("id");
        builder.Property(v => v.GrupoId).HasColumnName("grupo_id").IsRequired();
        builder.Property(v => v.EmpresaId).HasColumnName("empresa_id").IsRequired();
        builder.Property(v => v.UsuarioId).HasColumnName("usuario_id");
        builder.Property(v => v.CreadorUsuarioId).HasColumnName("creador_usuario_id").IsRequired();
        builder.Property(v => v.Pantalla).HasColumnName("pantalla").HasMaxLength(VistaInforme.LongitudMaximaPantalla).IsRequired();
        builder.Property(v => v.Nombre).HasColumnName("nombre").HasMaxLength(VistaInforme.LongitudMaximaNombre).IsRequired();
        builder.Property(v => v.ConfiguracionJson).HasColumnName("configuracion").IsRequired();
        builder.Property(v => v.EsPredeterminada).HasColumnName("es_predeterminada").IsRequired();
        builder.Property(v => v.CreadoEn).HasColumnName("creado_en").IsRequired();
        builder.Property(v => v.ActualizadoEn).HasColumnName("actualizado_en").IsRequired();
        builder.HasIndex(v => new { v.EmpresaId, v.Pantalla }).HasDatabaseName("ix_vista_informe_empresa_pantalla");
        builder.HasIndex(v => new { v.EmpresaId, v.UsuarioId, v.Pantalla }).HasDatabaseName("ix_vista_informe_empresa_usuario_pantalla");
        builder.Ignore(v => v.EventosDominio);
    }
}

internal sealed class ConfiguracionAviso : IEntityTypeConfiguration<Aviso>
{
    public void Configure(EntityTypeBuilder<Aviso> builder)
    {
        builder.ToTable("aviso");
        builder.HasKey(a => a.Id);
        builder.Property(a => a.Id).HasColumnName("id");
        builder.Property(a => a.GrupoId).HasColumnName("grupo_id").IsRequired();
        builder.Property(a => a.EmpresaId).HasColumnName("empresa_id").IsRequired();
        builder.Property(a => a.DeUsuarioId).HasColumnName("de_usuario_id").IsRequired();
        builder.Property(a => a.ParaUsuarioId).HasColumnName("para_usuario_id").IsRequired();
        builder.Property(a => a.Asunto).HasColumnName("asunto").HasMaxLength(Aviso.LongitudMaximaAsunto).IsRequired();
        builder.Property(a => a.Mensaje).HasColumnName("mensaje").HasMaxLength(Aviso.LongitudMaximaMensaje).IsRequired();
        builder.Property(a => a.Prioridad).HasColumnName("prioridad").HasMaxLength(10).HasConversion<string>().IsRequired();
        builder.Property(a => a.RefTipo).HasColumnName("ref_tipo").HasMaxLength(Aviso.LongitudMaximaRefTipo);
        builder.Property(a => a.RefId).HasColumnName("ref_id").HasMaxLength(Aviso.LongitudMaximaRefId);
        builder.Property(a => a.RefTexto).HasColumnName("ref_texto").HasMaxLength(Aviso.LongitudMaximaRefTexto);
        builder.Property(a => a.RefRuta).HasColumnName("ref_ruta").HasMaxLength(Aviso.LongitudMaximaRefRuta);
        builder.Property(a => a.LoteId).HasColumnName("lote_id");
        builder.Property(a => a.DestinoEtiqueta).HasColumnName("destino_etiqueta").HasMaxLength(Aviso.LongitudMaximaDestinoEtiqueta);
        builder.Property(a => a.HiloId).HasColumnName("hilo_id").IsRequired();
        builder.Property(a => a.Leido).HasColumnName("leido").IsRequired();
        builder.Property(a => a.LeidoEn).HasColumnName("leido_en");
        builder.Property(a => a.CreadoEn).HasColumnName("creado_en").IsRequired();
        builder.Property(a => a.Correo).HasColumnName("correo").HasMaxLength(20).HasConversion<string>().IsRequired().HasDefaultValue(EstadoCorreoAviso.NoProcede).HasSentinel(EstadoCorreoAviso.NoProcede);
        builder.Property(a => a.CorreoIntentos).HasColumnName("correo_intentos").IsRequired().HasDefaultValue(0);
        builder.Property(a => a.CorreoDesde).HasColumnName("correo_desde");
        builder.Ignore(a => a.EsImportante);
        builder.HasIndex(a => a.CorreoDesde).HasFilter("correo_desde IS NOT NULL").HasDatabaseName("ix_aviso_correo_pendiente");
        builder.HasIndex(a => new { a.EmpresaId, a.ParaUsuarioId, a.Leido }).HasDatabaseName("ix_aviso_empresa_para_leido");
        builder.HasIndex(a => new { a.EmpresaId, a.DeUsuarioId }).HasDatabaseName("ix_aviso_empresa_de");
        builder.HasIndex(a => new { a.EmpresaId, a.HiloId }).HasDatabaseName("ix_aviso_empresa_hilo");
        builder.Ignore(a => a.EventosDominio);
    }
}
