import { useEffect, useState } from "react";
import { api } from "../lib/cliente";
import { Campo, ErrorFicha, Ficha, SelectorMaestro, activos } from "../components/Ficha";
import { SelectorDivisa } from "../components/CampoDivisa";
import { AvisoIdentidad, pestanaDeError, SelectorPais, useIdentificacion } from "../components/IdentidadFiscal";
import { PestanaContacto, PestanaDirecciones, PestanaPersonas, useContactoSujeto } from "../components/ContactoSujeto";
import { guardarBancosDeFicha, ibanPredeterminado, PestanaBancos, useBancosSujeto } from "../components/BancosSujeto";
import { ESTADOS_RIESGO, PestanaAvales, PestanaRiesgo, useRiesgoCliente } from "../components/RiesgoCliente";
import { PestanaSituacionCliente } from "../components/SituacionTercero";
import { guardarMandatoDeFicha, SeccionMandatos, useMandatosSepa } from "../components/MandatosSepa";
import { CampoSubcuenta, useSubcuentaTercero } from "../components/SubcuentaTercero";
import { faltaObligatorio, PestanaCamposPersonalizados, useCamposPersonalizados, useObligatoriosEstandar } from "../components/CamposPersonalizados";
import { SeccionRegistro, useBajaTercero } from "../components/BajaTercero";
import { MarcaBloqueo, PestanaBloqueos, useBloqueos } from "../components/BloqueosTercero";
import { PestanaCondicionesEmpresa, useCondicionesEmpresa } from "../components/CondicionesEmpresa";
import { SeccionDisenosCliente, useDisenosAsignados } from "../components/DisenosAsignados";
import { CamposConcurso, concursoEscrito, cuerpoConcurso, revisarConcurso, type ConcursoEscrito } from "../components/ConcursoCliente";
import { FacturadosAEl, SeFacturaA, useFacturadosA } from "../components/SeFacturaA";
import { PreciosEspeciales } from "../components/PreciosEspeciales";
import { ReferenciasDelCliente } from "../components/ReferenciasCliente";
import { sesion } from "../lib/sesion";
import { provinciaAlCambiarCp } from "../lib/provincias";
import { INCOTERMS, PORTES } from "../lib/comercioExterior";
import { EXENCIONES_CLIENTE, type RegimenPlastico } from "../lib/plastico";
import { AGRUPACIONES_ALBARAN, AGRUPACIONES_FACTURA, PERIODICIDADES_FACTURA, type AgrupacionAlbaran, type AgrupacionFactura, type PeriodicidadFactura } from "../lib/facturacionBloque";
import { EURO, leerDivisas, type DivisaConCambio } from "../lib/divisas";
import { ESPANOL, IDIOMAS } from "../lib/idiomas";
import type { ClientePagador } from "../lib/pagadorVenta";
import { REGIMENES_IVA } from "../lib/regimenIva";
import { fecha } from "../lib/format";
import type { Cliente, CondicionPortes, Opcion, RegimenIvaCliente } from "../lib/tipos";

/** Todos los campos editables de la ficha (DatosCliente), como texto para los controles. */
interface Formulario {
  codigo: string;
  nombre: string;
  nombreComercial: string;
  nifFiscal: string;
  nifIva: string;
  tipo: string;
  actividadNegocioId: string;
  calle: string;
  codigoPostal: string;
  poblacion: string;
  provincia: string;
  pais: string;
  email: string;
  comercialId: string;
  tarifaId: string;
  zonaRepartoId: string;
  transportistaHabitualId: string;
  formaPagoDefectoId: string;
  /** En la que se le factura. */
  divisa: string;
  idioma: string;
  porcentajeIrpfDefecto: string;
  recargoEquivalencia: boolean;
  esAdministracionPublica: boolean;
  dir3OficinaContable: string;
  dir3OrganoGestor: string;
  dir3UnidadTramitadora: string;
  esPotencial: boolean;
  descuentoProntoPago: string;
  portes: CondicionPortes;
  incoterm: string;
  albaranValorado: boolean;
  agrupacionFactura: AgrupacionFactura;
  agrupacionAlbaran: AgrupacionAlbaran;
  periodicidadFactura: PeriodicidadFactura;
  observaciones: string;
  observacionesDocumentos: string;
  regimenIva: RegimenIvaCliente;
  excluirModelo347: boolean;
  informarPlastico: boolean;
  exencionPlastico: RegimenPlastico | "";
  declaracionPlastico: string;
  /** El otro cliente al que se factura lo suyo. */
  facturarA: ClientePagador | null;
  esParticular: boolean;
  esVinculado: boolean;
  concurso: ConcursoEscrito | null;
}

const vacio: Formulario = {
  codigo: "", nombre: "", nombreComercial: "", nifFiscal: "", nifIva: "", tipo: "", actividadNegocioId: "",
  calle: "", codigoPostal: "", poblacion: "", provincia: "", pais: "ES", email: "",
  comercialId: "", tarifaId: "", zonaRepartoId: "", transportistaHabitualId: "", formaPagoDefectoId: "", divisa: EURO, idioma: ESPANOL,
  porcentajeIrpfDefecto: "0", recargoEquivalencia: false, esAdministracionPublica: false,
  dir3OficinaContable: "", dir3OrganoGestor: "", dir3UnidadTramitadora: "",
  esPotencial: false, descuentoProntoPago: "0", portes: "NoAplica", incoterm: "", albaranValorado: false, agrupacionFactura: "TodoJunto", agrupacionAlbaran: "Indiferente", periodicidadFactura: "Mensual", observaciones: "", observacionesDocumentos: "",
  regimenIva: "General", excluirModelo347: false, informarPlastico: false, exencionPlastico: "", declaracionPlastico: "", facturarA: null,
  esParticular: false, esVinculado: false, concurso: null,
};

function desde(c: Cliente): Formulario {
  return {
    codigo: c.codigo ?? "",
    nombre: c.nombre,
    nombreComercial: c.nombreComercial ?? "",
    nifFiscal: c.nifFiscal ?? "",
    nifIva: c.nifIva ?? "",
    tipo: c.tipo ?? "",
    actividadNegocioId: c.actividadNegocioId ?? "",
    calle: c.calle ?? "",
    codigoPostal: c.codigoPostal ?? "",
    poblacion: c.poblacion ?? "",
    provincia: c.provincia ?? "",
    pais: c.pais || "ES",
    email: c.email ?? "",
    comercialId: c.comercialId ?? "",
    tarifaId: c.tarifaId ?? "",
    zonaRepartoId: c.zonaRepartoId ?? "",
    transportistaHabitualId: c.transportistaHabitualId ?? "",
    formaPagoDefectoId: c.formaPagoDefectoId ?? "",
    divisa: c.divisa ?? EURO,
    idioma: c.idioma ?? ESPANOL,
    porcentajeIrpfDefecto: String(c.porcentajeIrpfDefecto ?? 0),
    recargoEquivalencia: !!c.recargoEquivalencia,
    esAdministracionPublica: !!c.esAdministracionPublica,
    dir3OficinaContable: c.dir3OficinaContable ?? "",
    dir3OrganoGestor: c.dir3OrganoGestor ?? "",
    dir3UnidadTramitadora: c.dir3UnidadTramitadora ?? "",
    esPotencial: !!c.esPotencial,
    descuentoProntoPago: String(c.descuentoProntoPago ?? 0),
    portes: c.portes ?? "NoAplica",
    incoterm: c.incoterm ?? "",
    albaranValorado: !!c.albaranValorado,
    agrupacionFactura: c.agrupacionFactura ?? "TodoJunto",
    agrupacionAlbaran: c.agrupacionAlbaran ?? "Indiferente",
    periodicidadFactura: c.periodicidadFactura ?? "Mensual",
    observaciones: c.observaciones ?? "",
    observacionesDocumentos: c.observacionesDocumentos ?? "",
    regimenIva: c.regimenIva ?? "General",
    excluirModelo347: !!c.excluirModelo347,
    informarPlastico: !!c.informarPlastico,
    exencionPlastico: c.exencionPlastico ?? "",
    declaracionPlastico: c.declaracionPlastico ?? "",
    facturarA: c.facturarAId ? { id: c.facturarAId, nombre: c.facturarANombre ?? "" } : null,
    esParticular: !!c.esParticular,
    esVinculado: !!c.esVinculado,
    concurso: c.concurso ? concursoEscrito(c.concurso) : null,
  };
}

const texto = (v: string) => (v.trim() === "" ? null : v.trim());
const notas = (v: string) => (v.trim() === "" ? null : v);
const ref = (v: string) => (v === "" ? null : v);
const numero = (v: string) => Number(v.replace(",", "."));

/**
 * Cuerpo de alta o modificación: todos los campos de la ficha (la API fusiona sobre lo guardado). El límite
 * de riesgo va aparte (pestaña Riesgo): en el alta se añade al cuerpo; después se cambia con su motivo.
 */
function cuerpo(f: Formulario) {
  return {
    codigo: texto(f.codigo),
    nombre: f.nombre.trim(),
    nombreComercial: texto(f.nombreComercial),
    nifFiscal: texto(f.nifFiscal),
    nifIva: texto(f.nifIva),
    tipo: texto(f.tipo),
    actividadNegocioId: ref(f.actividadNegocioId),
    calle: texto(f.calle),
    codigoPostal: texto(f.codigoPostal),
    poblacion: texto(f.poblacion),
    provincia: texto(f.provincia),
    pais: texto(f.pais) ?? "ES",
    email: texto(f.email),
    comercialId: ref(f.comercialId),
    tarifaId: ref(f.tarifaId),
    zonaRepartoId: ref(f.zonaRepartoId),
    transportistaHabitualId: ref(f.transportistaHabitualId),
    formaPagoDefectoId: ref(f.formaPagoDefectoId),
    divisa: f.divisa === EURO ? null : f.divisa,
    idioma: f.idioma === ESPANOL ? null : f.idioma,
    porcentajeIrpfDefecto: numero(f.porcentajeIrpfDefecto) || 0,
    recargoEquivalencia: f.recargoEquivalencia,
    esAdministracionPublica: f.esAdministracionPublica,
    dir3OficinaContable: f.esAdministracionPublica ? texto(f.dir3OficinaContable) : null,
    dir3OrganoGestor: f.esAdministracionPublica ? texto(f.dir3OrganoGestor) : null,
    dir3UnidadTramitadora: f.esAdministracionPublica ? texto(f.dir3UnidadTramitadora) : null,
    esPotencial: f.esPotencial,
    descuentoProntoPago: numero(f.descuentoProntoPago) || 0,
    portes: f.portes,
    incoterm: ref(f.incoterm),
    albaranValorado: f.albaranValorado,
    agrupacionFactura: f.agrupacionFactura,
    agrupacionAlbaran: f.agrupacionAlbaran,
    periodicidadFactura: f.periodicidadFactura,
    observaciones: notas(f.observaciones),
    observacionesDocumentos: notas(f.observacionesDocumentos),
    regimenIva: f.regimenIva,
    excluirModelo347: f.excluirModelo347,
    informarPlastico: f.informarPlastico,
    exencionPlastico: f.exencionPlastico || null,
    declaracionPlastico: f.exencionPlastico ? ref(f.declaracionPlastico) : null,
    facturarAId: f.facturarA?.id ?? null,
    esParticular: f.esParticular && !f.esAdministracionPublica,
    esVinculado: f.esVinculado,
    concurso: cuerpoConcurso(f.concurso),
  };
}

interface Maestros {
  actividades: Opcion[];
  comerciales: Opcion[];
  tarifas: Opcion[];
  zonas: Opcion[];
  transportistas: Opcion[];
  formasPago: Opcion[];
  tipos: Opcion[];
  divisas: DivisaConCambio[];
}
const sinMaestros: Maestros = { actividades: [], comerciales: [], tarifas: [], zonas: [], transportistas: [], formasPago: [], tipos: [], divisas: [] };

/** Ficha de un cliente: la de la lista de clientes y la que abre la interfaz clásica (ruta /ficha/cliente). */
interface Props {
  /** El cliente a editar; null para darlo de alta. */
  cliente: Cliente | null;
  onCerrar: () => void;
  /** Guardado: la ficha se cierra; el cliente como quedó y el mensaje para el usuario. */
  onGuardado: (cliente: Cliente | undefined, mensaje: string) => void;
  /** Algo quedó guardado aunque la ficha siga abierta (un alta con un fallo después): hay que refrescar. */
  onCambio: () => void;
  /** Pestaña con la que se abre (p. ej. «empresa» desde el botón Condiciones de la interfaz clásica). */
  pestana?: string;
}

export function FichaCliente({ cliente, onCerrar, onGuardado, onCambio, pestana }: Props) {
  const [maestros, setMaestros] = useState<Maestros>(sinMaestros);
  const [editando, setEditando] = useState<Cliente | null>(cliente);
  const [form, setForm] = useState<Formulario>(() => (cliente ? desde(cliente) : vacio));
  const [siguienteCodigo, setSiguienteCodigo] = useState("");

  useEffect(() => {
    if (cliente) return;
    api.get<{ codigo: string }>("/clientes/siguiente-codigo").then((r) => setSiguienteCodigo(r?.codigo ?? "")).catch(() => setSiguienteCodigo(""));
  }, [cliente]);

  useEffect(() => {
    const lista = (ruta: string) => api.get<Opcion[]>(ruta).then((r) => r ?? []).catch(() => [] as Opcion[]);
    Promise.all([
      lista("/actividades"), lista("/comerciales"), lista("/tarifas"), lista("/zonas-reparto"),
      lista("/transportistas"), lista("/formas-pago?uso=cobros"), lista("/tipos-tercero"),
    ]).then(([actividades, comerciales, tarifas, zonas, transportistas, formasPago, tipos]) =>
      setMaestros((m) => ({ ...m, actividades, comerciales, tarifas, zonas, transportistas, formasPago, tipos: tipos.filter((t) => t.ambito !== "Proveedor") })),
    );
    void leerDivisas().then((divisas) => setMaestros((m) => ({ ...m, divisas })));
  }, []);

  const identificacion = useIdentificacion(form.nifFiscal, form.nifIva, form.pais);
  const errorNif = identificacion && !identificacion.valido ? identificacion.mensaje : null;
  // Teléfonos, emails, personas y direcciones son del sujeto: el de la ficha o, en un alta, el que ya tiene ese NIF.
  const sujetoContacto = editando ? editando.sujetoId : identificacion?.valido ? identificacion.sujeto?.id : null;
  const contacto = useContactoSujeto(sujetoContacto, 1);
  const bancos = useBancosSujeto(sujetoContacto, 1);
  const mandatos = useMandatosSepa(sujetoContacto, 1);
  const riesgo = useRiesgoCliente(editando?.id, 1);
  const subcuenta = useSubcuentaTercero("Cliente", editando?.id);
  const adicionales = useCamposPersonalizados("cliente", editando?.id);
  const obligatorios = useObligatoriosEstandar("cliente");
  const baja = useBajaTercero({
    recurso: "clientes",
    articulo: "el cliente",
    tercero: editando,
    onEstado: setEditando,
    onEliminado: (mensaje) => onGuardado(undefined, mensaje),
    onCambio,
  });
  const facturados = useFacturadosA(editando?.id);
  const bloqueos = useBloqueos(editando?.sujetoId);
  const condiciones = useCondicionesEmpresa("cliente", editando?.id, bancos.filas);
  const impresos = useDisenosAsignados("Cliente", editando?.id);
  const [especiales, setEspeciales] = useState(0);
  const [referencias, setReferencias] = useState(0);
  const puedeVerPrecios = sesion.tienePermiso("producto.leer");

  const set = <K extends keyof Formulario>(campo: K, valor: Formulario[K]) => setForm((f) => ({ ...f, [campo]: valor }));
  const setCp = (cp: string) => setForm((f) => ({ ...f, codigoPostal: cp, provincia: provinciaAlCambiarCp(cp, f.codigoPostal, f.provincia, f.pais) }));

  async function guardar() {
    if (!form.nombre.trim()) throw new ErrorFicha("Indica la razón social o el nombre y apellidos.", "datos");
    if (errorNif) throw new ErrorFicha(errorNif, "datos");
    const irpf = numero(form.porcentajeIrpfDefecto);
    if (Number.isNaN(irpf) || irpf < 0 || irpf > 60) throw new ErrorFicha("La retención de IRPF debe estar entre 0 y 60 %.", "fiscal");
    const falloConcurso = revisarConcurso(form.concurso);
    if (falloConcurso) throw new ErrorFicha(falloConcurso, "fiscal");
    const falloRiesgo = riesgo.revisar(!editando);
    if (falloRiesgo) throw new ErrorFicha(falloRiesgo.mensaje, falloRiesgo.pestana);
    const prontoPago = numero(form.descuentoProntoPago.trim() || "0");
    if (Number.isNaN(prontoPago) || prontoPago < 0 || prontoPago > 100) throw new ErrorFicha("El descuento por pronto pago va de 0 a 100 %.", "comercial");
    const fallo = contacto.revisar();
    if (fallo) throw new ErrorFicha(fallo.mensaje, fallo.pestana);
    const falloBancos = bancos.revisar();
    if (falloBancos) throw new ErrorFicha(falloBancos.mensaje, falloBancos.pestana);
    const falloMandato = mandatos.revisar();
    if (falloMandato) throw new ErrorFicha(falloMandato.mensaje, falloMandato.pestana);
    // Campos de serie que la empresa exige (Personalización): la API los rechaza igual, pero aquí se va a su pestaña.
    const falta = faltaObligatorio(
      obligatorios,
      { nif: form.nifFiscal.trim() || form.nifIva, email: form.email, tipo: form.tipo, forma_pago: form.formaPagoDefectoId, iban: ibanPredeterminado(bancos.filas, "cobros") ?? editando?.iban },
      { nif: "datos", email: "contacto", tipo: "datos", forma_pago: "comercial", iban: "bancos" },
    );
    if (falta) throw new ErrorFicha(falta.mensaje, falta.pestana);
    const falloSubcuenta = subcuenta.revisar();
    if (falloSubcuenta) throw new ErrorFicha(falloSubcuenta.mensaje, falloSubcuenta.pestana);
    const falloAdicionales = adicionales.revisar();
    if (falloAdicionales) throw new ErrorFicha(falloAdicionales.mensaje, falloAdicionales.pestana);
    const falloCondiciones = condiciones.revisar();
    if (falloCondiciones) throw new ErrorFicha(falloCondiciones.mensaje, falloCondiciones.pestana);

    // Las cuentas son del sujeto: al editar se guardan antes que la ficha (su IBAN de domiciliación es la
    // cuenta predeterminada para cobros); en un alta, la ficha lleva ese IBAN y después se guardan todas.
    const mismoSujeto = !!editando && (editando.nifFiscal ?? "") === form.nifFiscal.trim() && (editando.nifIva ?? "") === form.nifIva.trim();
    if (editando && mismoSujeto) await guardarBancosDeFicha(bancos, editando.sujetoId);

    let guardado: Cliente | undefined;
    try {
      guardado = editando
        ? await api.put<Cliente>(`/clientes/${editando.id}`, cuerpo(form))
        : await api.post<Cliente>("/clientes", { ...cuerpo(form), iban: ibanPredeterminado(bancos.filas, "cobros"), ...riesgo.cuerpoAlta() });
    } catch (e) {
      const mensaje = e instanceof Error ? e.message : "No se pudo guardar.";
      throw new ErrorFicha(mensaje, /riesgo/i.test(mensaje) ? "riesgo" : /concurs|particular/i.test(mensaje) ? "fiscal" : pestanaDeError(mensaje));
    }
    if (!mismoSujeto) {
      await guardarBancosDeFicha(bancos, guardado?.sujetoId ?? editando?.sujetoId ?? sujetoContacto, editando ? undefined : {
        que: "Cliente",
        alFallar: () => {
          if (guardado?.id) setEditando(guardado);
          onCambio();
        },
      });
    }
    const id = guardado?.id ?? editando?.id;
    try {
      if (id) await riesgo.guardar(id, !editando);
    } catch (e) {
      const mensaje = e instanceof Error ? e.message : "No se pudo guardar el riesgo.";
      if (!editando && guardado?.id) setEditando(guardado);
      onCambio();
      throw new ErrorFicha(editando ? mensaje : `Cliente dado de alta, pero falta corregir su riesgo: ${mensaje}`, /^Aval/.test(mensaje) ? "avales" : "riesgo");
    }
    try {
      await contacto.guardar(guardado?.sujetoId ?? editando?.sujetoId ?? sujetoContacto);
    } catch (e) {
      // La ficha ya está guardada: queda abierta (ya como existente) para corregir el contacto y volver a guardar.
      const mensaje = e instanceof Error ? e.message : "No se pudo guardar el contacto.";
      if (!editando && guardado?.id) setEditando(guardado);
      onCambio();
      throw new ErrorFicha(editando ? mensaje : `Cliente dado de alta, pero falta corregir su contacto: ${mensaje}`, pestanaDeError(mensaje, "contacto"));
    }
    // Subcuenta contable, campos personalizados y condiciones en esta empresa: cuando el cliente ya tiene id.
    const idCliente = guardado?.id ?? editando?.id;
    if (idCliente) {
      for (const [paso, pestana, que] of [
        [() => subcuenta.guardar(idCliente, form.nombre.trim(), editando?.nombre), "fiscal", "su subcuenta contable"],
        [() => adicionales.guardar(idCliente), "adicionales", "sus datos adicionales"],
        [() => condiciones.guardar(idCliente), "empresa", "sus condiciones en esta empresa"],
        [() => impresos.guardar(idCliente), "empresa", "el diseño de sus impresos"],
      ] as const) {
        try {
          await paso();
        } catch (e) {
          const mensaje = e instanceof Error ? e.message : `No se pudo guardar ${que}.`;
          if (!editando && guardado?.id) setEditando(guardado);
          onCambio();
          throw new ErrorFicha(editando ? mensaje : `Cliente dado de alta, pero falta corregir ${que}: ${mensaje}`, pestana);
        }
      }
    }
    // El mandato que se estaba editando (en un alta, el nuevo) se guarda cuando el cliente y sus cuentas ya existen.
    await guardarMandatoDeFicha(mandatos, guardado?.sujetoId ?? editando?.sujetoId ?? sujetoContacto, editando ? undefined : {
      que: "Cliente",
      alFallar: () => {
        if (guardado?.id) setEditando(guardado);
        onCambio();
      },
    });
    onGuardado(guardado ?? editando ?? undefined, editando ? "Cliente guardado." : "Cliente dado de alta.");
  }


  const titulo = editando ? editando.nombreComercial || editando.nombre : "Nuevo cliente";
  const subtitulo = editando ? (
    <>
      {editando.codigo && <span className="mono">Cliente {editando.codigo}</span>}
      {editando.nifFiscal && <span className="mono">· {editando.nifFiscal}</span>}
      {editando.nombreComercial && <span>· {editando.nombre}</span>}
      {editando.activo === false && <span className="pill err">{editando.fechaBaja ? `De baja desde ${fecha(editando.fechaBaja)}` : "De baja"}</span>}
      {editando.esPotencial && <span className="pill warn">Potencial</span>}
      {editando.concurso && !editando.concurso.fechaConclusion && <span className="pill err">En concurso</span>}
      <MarcaBloqueo rol="cliente" lista={bloqueos.lista} />
      {riesgo.datos && (riesgo.datos.estado === "Superado" || riesgo.datos.estado === "CercaDelLimite") && (
        <span className={`pill ${ESTADOS_RIESGO[riesgo.datos.estado].clase}`}>{ESTADOS_RIESGO[riesgo.datos.estado].nombre}</span>
      )}
    </>
  ) : siguienteCodigo ? (
    <span className="mono">Código {form.codigo.trim() || siguienteCodigo}</span>
  ) : undefined;

  const pestanas = [
    {
      id: "datos",
      titulo: "Datos",
      conError: !!errorNif,
      contenido: (
        <>
          <div className="rejilla">
            <Campo etiqueta="Código" id="c_codigo" ancho={1}>
              <input id="c_codigo" inputMode="numeric" value={form.codigo} placeholder={siguienteCodigo} onChange={(e) => set("codigo", e.target.value)} />
            </Campo>
            <Campo etiqueta="Razón social o nombre y apellidos" id="c_nombre" ancho={3}>
              <input id="c_nombre" value={form.nombre} onChange={(e) => set("nombre", e.target.value)} />
            </Campo>
            <Campo etiqueta="Nombre comercial" id="c_ncomercial">
              <input id="c_ncomercial" value={form.nombreComercial} onChange={(e) => set("nombreComercial", e.target.value)} />
            </Campo>
            <Campo etiqueta="NIF" id="c_nif" error={errorNif} obligatorio={obligatorios.has("nif")}>
              <input id="c_nif" className="mono" value={form.nifFiscal} aria-invalid={!!errorNif} onChange={(e) => set("nifFiscal", e.target.value)} />
            </Campo>
            <Campo etiqueta="NIF-IVA intracomunitario" id="c_nifiva">
              <input id="c_nifiva" className="mono" value={form.nifIva} onChange={(e) => set("nifIva", e.target.value)} />
            </Campo>
            <Campo etiqueta="País" id="c_pais_datos">
              <SelectorPais id="c_pais_datos" valor={form.pais} onCambio={(v) => set("pais", v)} />
            </Campo>
            <Campo etiqueta="Tipo de cliente" id="c_tipo" ancho={3} obligatorio={obligatorios.has("tipo")}>
              <select id="c_tipo" value={form.tipo} onChange={(e) => set("tipo", e.target.value)}>
                <option value="">Sin tipo</option>
                {activos(maestros.tipos).map((t) => (
                  <option key={t.id} value={t.nombre}>{t.nombre}</option>
                ))}
                {form.tipo && !activos(maestros.tipos).some((t) => t.nombre === form.tipo) && <option value={form.tipo}>{form.tipo}</option>}
              </select>
            </Campo>
            <Campo etiqueta="Actividad de negocio" id="c_act" ancho={3}>
              <SelectorMaestro id="c_act" valor={form.actividadNegocioId} opciones={maestros.actividades} onCambio={(v) => set("actividadNegocioId", v)} vacioTexto="Todas las actividades" />
            </Campo>
            <div className="campo ancho-6">
              <label className="casilla" htmlFor="c_potencial">
                <input id="c_potencial" type="checkbox" checked={form.esPotencial} onChange={(e) => set("esPotencial", e.target.checked)} />
                Cliente potencial: solo presupuestos hasta quitar la marca
              </label>
            </div>
            <Campo etiqueta="Domicilio" id="c_calle" ancho={6}>
              <input id="c_calle" value={form.calle} onChange={(e) => set("calle", e.target.value)} />
            </Campo>
            <Campo etiqueta="Código postal" id="c_cp" ancho={1}>
              <input id="c_cp" inputMode="numeric" value={form.codigoPostal} onChange={(e) => setCp(e.target.value)} />
            </Campo>
            <Campo etiqueta="Población" id="c_pob" ancho={3}>
              <input id="c_pob" value={form.poblacion} onChange={(e) => set("poblacion", e.target.value)} />
            </Campo>
            <Campo etiqueta="Provincia" id="c_prov">
              <input id="c_prov" value={form.provincia} onChange={(e) => set("provincia", e.target.value)} />
            </Campo>
          </div>
          <AvisoIdentidad identificacion={identificacion} idFicha={editando?.id} nombre={form.nombre} onUsarNombre={(n) => set("nombre", n)} />
        </>
      ),
    },
    {
      id: "contacto",
      titulo: "Contacto",
      contenido: (
        <PestanaContacto
          contacto={contacto}
          prefijo="c"
          idFicha={editando?.id}
          emailFicha={form.email}
          etiquetaEmailFicha="Email de facturación"
          emailObligatorio={obligatorios.has("email")}
          onEmailFicha={(v) => set("email", v)}
          sinEmails="Sin emails por documento: presupuestos, pedidos, albaranes y facturas se envían al email de facturación."
        />
      ),
    },
    {
      id: "personas",
      titulo: "Personas",
      contenido: <PestanaPersonas contacto={contacto} prefijo="c" idFicha={editando?.id} />,
    },
    {
      id: "direcciones",
      titulo: "Direcciones",
      contenido: (
        <PestanaDirecciones contacto={contacto} prefijo="c" idFicha={editando?.id} zonas={maestros.zonas}
          sinDirecciones="Sin direcciones de envío: se usa el domicilio de la ficha." />
      ),
    },
    {
      id: "comercial",
      titulo: "Comercial",
      contenido: (
        <>
        <div className="rejilla">
          <Campo etiqueta="Agente comercial" id="c_comercial" ancho={3}>
            <SelectorMaestro id="c_comercial" valor={form.comercialId} opciones={maestros.comerciales} onCambio={(v) => set("comercialId", v)} />
          </Campo>
          <Campo etiqueta="Tarifa" id="c_tarifa" ancho={3}>
            <SelectorMaestro id="c_tarifa" valor={form.tarifaId} opciones={maestros.tarifas} onCambio={(v) => set("tarifaId", v)} vacioTexto="Tarifa por defecto" />
          </Campo>
          <Campo etiqueta="Zona de reparto" id="c_zona" ancho={3}>
            <SelectorMaestro id="c_zona" valor={form.zonaRepartoId} opciones={maestros.zonas} onCambio={(v) => set("zonaRepartoId", v)} />
          </Campo>
          <Campo etiqueta="Transportista habitual" id="c_transp" ancho={3}>
            <SelectorMaestro id="c_transp" valor={form.transportistaHabitualId} opciones={maestros.transportistas} onCambio={(v) => set("transportistaHabitualId", v)} />
          </Campo>
          <Campo etiqueta="Forma de pago" id="c_fpago" ancho={3} obligatorio={obligatorios.has("forma_pago")}>
            <SelectorMaestro id="c_fpago" valor={form.formaPagoDefectoId} opciones={maestros.formasPago} onCambio={(v) => set("formaPagoDefectoId", v)} vacioTexto="Según empresa" />
          </Campo>
          <Campo etiqueta="Divisa" id="c_divisa" ancho={3}>
            <SelectorDivisa id="c_divisa" valor={form.divisa} divisas={maestros.divisas} onCambio={(v) => set("divisa", v)} />
          </Campo>
          <Campo etiqueta="Idioma de los documentos" id="c_idioma" ancho={3}>
            <select id="c_idioma" value={form.idioma} onChange={(e) => set("idioma", e.target.value)}>
              {IDIOMAS.map((i) => <option key={i.codigo} value={i.codigo}>{i.nombre}</option>)}
            </select>
          </Campo>
          <Campo etiqueta="Dto. pronto pago (%)" id="c_pp">
            <input id="c_pp" inputMode="decimal" className="num" value={form.descuentoProntoPago} onChange={(e) => set("descuentoProntoPago", e.target.value)} />
          </Campo>
          <Campo etiqueta="Portes" id="c_portes">
            <select id="c_portes" value={form.portes} onChange={(e) => set("portes", e.target.value as CondicionPortes)}>
              {PORTES.map((p) => (
                <option key={p.valor} value={p.valor}>{p.nombre}</option>
              ))}
            </select>
          </Campo>
          <Campo etiqueta="Incoterm" id="c_incoterm">
            <select id="c_incoterm" value={form.incoterm} onChange={(e) => set("incoterm", e.target.value)}>
              <option value="">Sin Incoterm</option>
              {INCOTERMS.map((i) => (
                <option key={i.codigo} value={i.codigo}>{i.codigo} · {i.nombre}</option>
              ))}
            </select>
          </Campo>
          <Campo etiqueta="Agrupación de pedidos en albaranes" id="c_albaranes" ancho={2}>
            <select id="c_albaranes" value={form.agrupacionAlbaran} onChange={(e) => set("agrupacionAlbaran", e.target.value as AgrupacionAlbaran)}>
              {AGRUPACIONES_ALBARAN.map((a) => (<option key={a.valor} value={a.valor}>{a.nombre}</option>))}
            </select>
          </Campo>
          <Campo etiqueta="Periodicidad de facturación" id="c_cada" ancho={2}>
            <select id="c_cada" value={form.periodicidadFactura} onChange={(e) => set("periodicidadFactura", e.target.value as PeriodicidadFactura)}>
              {PERIODICIDADES_FACTURA.map((p) => (<option key={p.valor} value={p.valor}>{p.nombre}</option>))}
            </select>
          </Campo>
          <Campo etiqueta="Agrupación de albaranes en facturas" id="c_agrupa" ancho={2}>
            <select id="c_agrupa" value={form.agrupacionFactura} onChange={(e) => set("agrupacionFactura", e.target.value as AgrupacionFactura)}>
              {AGRUPACIONES_FACTURA.map((a) => (<option key={a.valor} value={a.valor}>{a.nombre}</option>))}
            </select>
          </Campo>
          {/* Si se le factura lo de otros, lo suyo no puede ir a un tercero. */}
          {facturados.length === 0 && <SeFacturaA clienteId={editando?.id} otro={form.facturarA} onCambio={(otro) => set("facturarA", otro)} />}
          <div className="campo ancho-6">
            <label className="casilla" htmlFor="c_alb_valorado">
              <input id="c_alb_valorado" type="checkbox" checked={form.albaranValorado} onChange={(e) => set("albaranValorado", e.target.checked)} />
              Albaranes con precios
            </label>
          </div>
        </div>
        <FacturadosAEl clientes={facturados} />
        </>
      ),
    },
    ...(editando && puedeVerPrecios
      ? [{ id: "precios", titulo: `Precios${especiales ? ` (${especiales})` : ""}`, contenido: <PreciosEspeciales dueno={{ clienteId: editando.id }} onContar={setEspeciales} /> },
        { id: "referencias", titulo: `Referencias${referencias ? ` (${referencias})` : ""}`, contenido: <ReferenciasDelCliente dueno={{ clienteId: editando.id }} onContar={setReferencias} /> }]
      : []),
    ...(editando
      ? [{ id: "situacion", titulo: "Situación", contenido: <PestanaSituacionCliente clienteId={editando.id} /> }]
      : []),
    {
      id: "riesgo",
      titulo: "Riesgo",
      contenido: <PestanaRiesgo riesgo={riesgo} prefijo="c" esAlta={!editando} />,
    },
    {
      id: "avales",
      titulo: "Avales",
      contenido: <PestanaAvales riesgo={riesgo} prefijo="c" esAlta={!editando} />,
    },
    {
      id: "fiscal",
      titulo: "Fiscal",
      contenido: (
        <>
          <div className="rejilla">
            <Campo etiqueta="Régimen de IVA" id="c_regimen" ancho={4}>
              <select id="c_regimen" value={form.regimenIva} onChange={(e) => set("regimenIva", e.target.value as RegimenIvaCliente)}>
                {REGIMENES_IVA.map((r) => (
                  <option key={r.valor} value={r.valor}>{r.nombre}</option>
                ))}
              </select>
            </Campo>
            <Campo etiqueta="Retención IRPF por defecto (%)" id="c_irpf">
              <input id="c_irpf" inputMode="decimal" className="num" value={form.porcentajeIrpfDefecto} onChange={(e) => set("porcentajeIrpfDefecto", e.target.value)} />
            </Campo>
            <div className="campo ancho-3 campo-casilla">
              <label className="casilla" htmlFor="c_recargo">
                <input id="c_recargo" type="checkbox" checked={form.recargoEquivalencia} onChange={(e) => set("recargoEquivalencia", e.target.checked)} />
                Recargo de equivalencia (comerciante minorista)
              </label>
            </div>
            <div className="campo ancho-3 campo-casilla">
              <label className="casilla" htmlFor="c_excl347">
                <input id="c_excl347" type="checkbox" checked={form.excluirModelo347} onChange={(e) => set("excluirModelo347", e.target.checked)} />
                Excluir del modelo 347
              </label>
            </div>
            <div className="campo ancho-3 campo-casilla">
              <label className="casilla" htmlFor="c_aapp">
                <input id="c_aapp" type="checkbox" checked={form.esAdministracionPublica} onChange={(e) => set("esAdministracionPublica", e.target.checked)} />
                Administración pública (factura electrónica por FACe)
              </label>
            </div>
            {!form.esAdministracionPublica && (
              <div className="campo ancho-3 campo-casilla">
                <label className="casilla" htmlFor="c_particular">
                  <input id="c_particular" type="checkbox" checked={form.esParticular} onChange={(e) => set("esParticular", e.target.checked)} />
                  Particular
                </label>
              </div>
            )}
            <div className="campo ancho-3 campo-casilla">
              <label className="casilla" htmlFor="c_vinculado">
                <input id="c_vinculado" type="checkbox" checked={form.esVinculado} onChange={(e) => set("esVinculado", e.target.checked)} />
                Vinculado a la empresa
              </label>
            </div>
            {form.esAdministracionPublica && (
              <>
                <Campo etiqueta="DIR3 oficina contable" id="c_dir3oc">
                  <input id="c_dir3oc" className="mono" maxLength={9} value={form.dir3OficinaContable} onChange={(e) => set("dir3OficinaContable", e.target.value)} />
                </Campo>
                <Campo etiqueta="DIR3 órgano gestor" id="c_dir3og">
                  <input id="c_dir3og" className="mono" maxLength={9} value={form.dir3OrganoGestor} onChange={(e) => set("dir3OrganoGestor", e.target.value)} />
                </Campo>
                <Campo etiqueta="DIR3 unidad tramitadora" id="c_dir3ut">
                  <input id="c_dir3ut" className="mono" maxLength={9} value={form.dir3UnidadTramitadora} onChange={(e) => set("dir3UnidadTramitadora", e.target.value)} />
                </Campo>
              </>
            )}
            <h3 className="seccion-ficha">Concurso de acreedores</h3>
            <CamposConcurso valor={form.concurso} onCambio={(concurso) => set("concurso", concurso)} />
            <h3 className="seccion-ficha">Impuesto de los envases de plástico</h3>
            <Campo etiqueta="Exención en sus compras" id="c_plastico" ancho={4}>
              <select id="c_plastico" value={form.exencionPlastico} onChange={(e) => set("exencionPlastico", e.target.value as RegimenPlastico | "")}>
                <option value="">Ninguna: impuesto repercutido</option>
                {EXENCIONES_CLIENTE.map((x) => <option key={x.valor} value={x.valor}>{x.nombre}</option>)}
              </select>
            </Campo>
            {form.exencionPlastico && (
              <Campo etiqueta="Fecha de la declaración previa" id="c_plastico_decl" obligatorio>
                <input id="c_plastico_decl" type="date" value={form.declaracionPlastico} onChange={(e) => set("declaracionPlastico", e.target.value)} />
              </Campo>
            )}
            <div className="campo ancho-6">
              <label className="casilla" htmlFor="c_plastico_info">
                <input id="c_plastico_info" type="checkbox" checked={form.informarPlastico} onChange={(e) => set("informarPlastico", e.target.checked)} />
                Indicar en factura el impuesto pagado por los envases no fabricados por la empresa
              </label>
            </div>
          </div>
          {subcuenta.disponible && (
            <>
              <h3 className="seccion-ficha">Contabilidad</h3>
              <div className="rejilla">
                <CampoSubcuenta subcuenta={subcuenta} prefijo="c" />
              </div>
            </>
          )}
        </>
      ),
    },
    {
      id: "bancos",
      titulo: "Bancos",
      contenido: (
        <>
          <PestanaBancos
            bancos={bancos}
            prefijo="c"
            idFicha={editando?.id}
            uso="cobros"
            sinCuentas={
              obligatorios.has("iban")
                ? "Sin cuentas: el cliente debe tener la cuenta de pago en esta empresa."
                : "Sin cuentas: los recibos no se pueden domiciliar."
            }
          />
          <SeccionMandatos mandatos={mandatos} prefijo="c" cuentas={bancos.filas} alta={!editando} />
        </>
      ),
    },
    {
      id: "empresa",
      titulo: "Empresa",
      contenido: (
        <>
          <PestanaCondicionesEmpresa
            estado={condiciones}
            prefijo="c"
            formasPago={maestros.formasPago}
            formaFichaId={form.formaPagoDefectoId}
            cuentasSujeto={bancos.filas}
            tarifas={maestros.tarifas}
            tarifaFichaId={form.tarifaId}
          />
          <SeccionDisenosCliente estado={impresos} prefijo="c_emp" />
        </>
      ),
    },
    ...(adicionales.campos.length > 0
      ? [{ id: "adicionales", titulo: "Datos adicionales", contenido: <PestanaCamposPersonalizados estado={adicionales} prefijo="c" /> }]
      : []),
    ...(editando?.sujetoId
      ? [{ id: "bloqueos", titulo: "Bloqueos", contenido: <PestanaBloqueos estado={bloqueos} rol="cliente" prefijo="c" articulo="el cliente" onCambio={onCambio} /> }]
      : []),
    {
      id: "notas",
      titulo: "Notas",
      contenido: (
        <div className="rejilla">
          <Campo etiqueta="Observaciones internas" id="c_obs" ancho={6}>
            <textarea id="c_obs" rows={4} maxLength={2000} value={form.observaciones} onChange={(e) => set("observaciones", e.target.value)} />
          </Campo>
          <Campo etiqueta="Observaciones de pedidos y facturas" id="c_obsdoc" ancho={6}>
            <textarea id="c_obsdoc" rows={3} maxLength={1000} value={form.observacionesDocumentos} onChange={(e) => set("observacionesDocumentos", e.target.value)} />
          </Campo>
          {editando && <SeccionRegistro tercero={editando} prefijo="c" />}
        </div>
      ),
    },
  ];

  return (
    <>
      <Ficha titulo={titulo} subtitulo={subtitulo} pestanas={pestanas} onGuardar={guardar} onCerrar={onCerrar} acciones={baja.acciones}
        inicial={pestanas.some((p) => p.id === pestana) ? pestana : undefined} />
      {baja.dialogo}
    </>
  );
}
