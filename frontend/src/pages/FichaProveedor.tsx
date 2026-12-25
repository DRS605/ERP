import { useEffect, useMemo, useState } from "react";
import { api } from "../lib/cliente";
import { Campo, ErrorFicha, Ficha, SelectorMaestro, activos } from "../components/Ficha";
import { useIr } from "../lib/ruta";
import { AvisoIdentidad, pestanaDeError, SelectorPais, useIdentificacion } from "../components/IdentidadFiscal";
import { PestanaContacto, PestanaDirecciones, PestanaPersonas, useContactoSujeto } from "../components/ContactoSujeto";
import { guardarBancosDeFicha, ibanPredeterminado, PestanaBancos, useBancosSujeto } from "../components/BancosSujeto";
import { provinciaAlCambiarCp } from "../lib/provincias";
import { INCOTERMS, PORTES_COMPRA } from "../lib/comercioExterior";
import { clasesIvaProveedor, ivaDeCompra, REGIMENES_IVA_PROVEEDOR, useTiposIvaEmpresa } from "../lib/regimenIva";
import { proponerAcreedor, textoPropuesta } from "../lib/acreedores";
import { CampoSubcuenta, useSubcuentaTercero } from "../components/SubcuentaTercero";
import { faltaObligatorio, PestanaCamposPersonalizados, useCamposPersonalizados, useObligatoriosEstandar } from "../components/CamposPersonalizados";
import { SeccionRegistro, useBajaTercero } from "../components/BajaTercero";
import { MarcaBloqueo, PestanaBloqueos, useBloqueos } from "../components/BloqueosTercero";
import { PestanaCondicionesEmpresa, useCondicionesEmpresa } from "../components/CondicionesEmpresa";
import { SelectorDivisa } from "../components/CampoDivisa";
import { SeccionDisenos, useDisenosAsignados } from "../components/DisenosAsignados";
import { PestanaSituacionProveedor } from "../components/SituacionTercero";
import { EURO, leerDivisas, type DivisaConCambio } from "../lib/divisas";
import { fecha } from "../lib/format";
import { ESPANOL, IDIOMAS } from "../lib/idiomas";
import type { CondicionPortes, DescripcionTipoAcreedor, Opcion, Proveedor, RegimenIvaProveedor, TipoAcreedor } from "../lib/tipos";

interface ClaveRetencion { codigo: string; nombre: string; modelo: number; }

/** Medio de pago habitual del proveedor (enum FormaPago de la API). */
const MEDIOS_PAGO: { valor: string; etiqueta: string }[] = [
  { valor: "NoIndicada", etiqueta: "Sin indicar" },
  { valor: "Transferencia", etiqueta: "Transferencia" },
  { valor: "Domiciliacion", etiqueta: "Domiciliación (recibo)" },
  { valor: "Efectivo", etiqueta: "Efectivo" },
  { valor: "Tarjeta", etiqueta: "Tarjeta" },
  { valor: "Pagare", etiqueta: "Pagaré" },
  { valor: "Confirming", etiqueta: "Confirming" },
  { valor: "Cheque", etiqueta: "Cheque" },
  { valor: "Compensacion", etiqueta: "Compensación" },
  { valor: "Otro", etiqueta: "Otro" },
];

/** Todos los campos editables de la ficha (DatosProveedor), como texto para los controles. */
interface Formulario {
  codigo: string;
  nombre: string;
  nombreComercial: string;
  nifFiscal: string;
  nifIva: string;
  tipo: string;
  actividadNegocioId: string;
  esAcreedor: boolean;
  tipoAcreedor: TipoAcreedor | "";
  calle: string;
  codigoPostal: string;
  poblacion: string;
  provincia: string;
  pais: string;
  email: string;
  formaPago: string;
  formaPagoDefectoId: string;
  limiteRiesgo: string;
  porcentajeIrpfDefecto: string;
  claveRetencion: string;
  descuentoProntoPago: string;
  portes: CondicionPortes;
  incoterm: string;
  transportistaHabitualId: string;
  plazoEntregaDias: string;
  pedidoMinimo: string;
  divisa: string;
  idioma: string;
  observacionesDocumentos: string;
  observaciones: string;
  regimenIva: RegimenIvaProveedor;
  codigoIvaDefecto: string;
  criterioCaja: boolean;
  excluirModelo347: boolean;
}

const vacio: Formulario = {
  codigo: "", nombre: "", nombreComercial: "", nifFiscal: "", nifIva: "", tipo: "", actividadNegocioId: "", esAcreedor: false, tipoAcreedor: "",
  calle: "", codigoPostal: "", poblacion: "", provincia: "", pais: "ES", email: "",
  formaPago: "NoIndicada", formaPagoDefectoId: "", limiteRiesgo: "", porcentajeIrpfDefecto: "0", claveRetencion: "",
  descuentoProntoPago: "0", portes: "NoAplica", incoterm: "", transportistaHabitualId: "", plazoEntregaDias: "", pedidoMinimo: "", divisa: EURO, idioma: ESPANOL,
  observacionesDocumentos: "", observaciones: "", regimenIva: "General", codigoIvaDefecto: "", criterioCaja: false, excluirModelo347: false,
};

function desde(p: Proveedor): Formulario {
  return {
    codigo: p.codigo ?? "",
    nombre: p.nombre,
    nombreComercial: p.nombreComercial ?? "",
    nifFiscal: p.nifFiscal ?? "",
    nifIva: p.nifIva ?? "",
    tipo: p.tipo ?? "",
    actividadNegocioId: p.actividadNegocioId ?? "",
    esAcreedor: !!p.esAcreedor,
    tipoAcreedor: p.tipoAcreedor ?? "",
    calle: p.calle ?? "",
    codigoPostal: p.codigoPostal ?? "",
    poblacion: p.poblacion ?? "",
    provincia: p.provincia ?? "",
    pais: p.pais || "ES",
    email: p.email ?? "",
    formaPago: p.formaPago || "NoIndicada",
    formaPagoDefectoId: p.formaPagoDefectoId ?? "",
    limiteRiesgo: p.limiteRiesgo == null ? "" : String(p.limiteRiesgo),
    porcentajeIrpfDefecto: String(p.porcentajeIrpfDefecto ?? 0),
    claveRetencion: p.claveRetencion ?? "",
    descuentoProntoPago: String(p.descuentoProntoPago ?? 0),
    portes: p.portes ?? "NoAplica",
    incoterm: p.incoterm ?? "",
    transportistaHabitualId: p.transportistaHabitualId ?? "",
    plazoEntregaDias: p.plazoEntregaDias == null ? "" : String(p.plazoEntregaDias),
    pedidoMinimo: p.pedidoMinimo == null ? "" : String(p.pedidoMinimo),
    divisa: p.divisa ?? EURO,
    idioma: p.idioma ?? ESPANOL,
    observacionesDocumentos: p.observacionesDocumentos ?? "",
    observaciones: p.observaciones ?? "",
    regimenIva: p.regimenIva ?? "General",
    codigoIvaDefecto: p.codigoIvaDefecto ?? "",
    criterioCaja: !!p.criterioCaja,
    excluirModelo347: !!p.excluirModelo347,
  };
}

const texto = (v: string) => (v.trim() === "" ? null : v.trim());
const notas = (v: string) => (v.trim() === "" ? null : v);
const ref = (v: string) => (v === "" ? null : v);
const numero = (v: string) => Number(v.replace(",", "."));
/** Importe o número opcional: vacío = null. */
const opcional = (v: string) => (v.trim() === "" ? null : numero(v));

/** Cuerpo de alta o modificación: todos los campos de la ficha (la API fusiona sobre lo guardado). */
function cuerpo(f: Formulario) {
  return {
    codigo: texto(f.codigo),
    nombre: f.nombre.trim(),
    nombreComercial: texto(f.nombreComercial),
    nifFiscal: texto(f.nifFiscal),
    nifIva: texto(f.nifIva),
    tipo: texto(f.tipo),
    actividadNegocioId: ref(f.actividadNegocioId),
    esAcreedor: f.esAcreedor,
    tipoAcreedor: f.esAcreedor && f.tipoAcreedor ? f.tipoAcreedor : null,
    calle: texto(f.calle),
    codigoPostal: texto(f.codigoPostal),
    poblacion: texto(f.poblacion),
    provincia: texto(f.provincia),
    pais: texto(f.pais) ?? "ES",
    email: texto(f.email),
    formaPago: f.formaPago,
    formaPagoDefectoId: ref(f.formaPagoDefectoId),
    limiteRiesgo: f.limiteRiesgo.trim() === "" ? null : numero(f.limiteRiesgo),
    porcentajeIrpfDefecto: numero(f.porcentajeIrpfDefecto) || 0,
    claveRetencion: texto(f.claveRetencion),
    descuentoProntoPago: numero(f.descuentoProntoPago) || 0,
    portes: f.portes,
    incoterm: ref(f.incoterm),
    transportistaHabitualId: ref(f.transportistaHabitualId),
    plazoEntregaDias: opcional(f.plazoEntregaDias),
    pedidoMinimo: opcional(f.pedidoMinimo),
    divisa: f.divisa === EURO ? null : f.divisa,
    idioma: f.idioma === ESPANOL ? null : f.idioma,
    observacionesDocumentos: notas(f.observacionesDocumentos),
    observaciones: notas(f.observaciones),
    regimenIva: f.regimenIva,
    codigoIvaDefecto: ref(f.codigoIvaDefecto),
    criterioCaja: f.regimenIva === "General" && f.criterioCaja,
    excluirModelo347: f.excluirModelo347,
  };
}

/** Ficha de un proveedor o acreedor: la de la lista y la que abre la interfaz clásica (ruta /ficha/proveedor). */
interface Props {
  /** El proveedor a editar; null para darlo de alta. */
  proveedor: Proveedor | null;
  /** En un alta, empezar marcado como acreedor. */
  acreedor?: boolean;
  /** Catálogo de tipos de acreedor, si ya se tiene (la lista lo carga); si no, lo pide la ficha. */
  tiposAcreedor?: DescripcionTipoAcreedor[];
  onCerrar: () => void;
  /** Guardado: la ficha se cierra; el proveedor como quedó y el mensaje para el usuario. */
  onGuardado: (proveedor: Proveedor | undefined, mensaje: string) => void;
  /** Algo quedó guardado aunque la ficha siga abierta (un alta con un fallo después): hay que refrescar. */
  onCambio: () => void;
  /** Pestaña con la que se abre (p. ej. «empresa» desde el botón Condiciones de la interfaz clásica). */
  pestana?: string;
}

export function FichaProveedor({ proveedor, acreedor = false, tiposAcreedor: tiposDados, onCerrar, onGuardado, onCambio, pestana }: Props) {
  const [tiposAcreedor, setTiposAcreedor] = useState<DescripcionTipoAcreedor[]>(tiposDados ?? []);
  const [propuesta, setPropuesta] = useState("");
  const [editando, setEditando] = useState<Proveedor | null>(proveedor);
  // Se le compra a un agricultor con esta ficha: su parte fiscal la lleva el agricultor (la API rechaza cambiarla aquí).
  const deAgricultor = !!editando?.agricultorId;
  const [form, setForm] = useState<Formulario>(() => (proveedor ? desde(proveedor) : { ...vacio, esAcreedor: acreedor }));
  const [siguienteCodigo, setSiguienteCodigo] = useState("");
  const [claves, setClaves] = useState<ClaveRetencion[]>([]);
  const [actividades, setActividades] = useState<Opcion[]>([]);
  const [formasPago, setFormasPago] = useState<Opcion[]>([]);
  const [tipos, setTipos] = useState<Opcion[]>([]);
  const [transportistas, setTransportistas] = useState<Opcion[]>([]);
  const [divisas, setDivisas] = useState<DivisaConCambio[]>([]);
  const tiposIva = useTiposIvaEmpresa(true);

  useEffect(() => {
    if (proveedor) return;
    api.get<{ codigo: string }>("/proveedores/siguiente-codigo").then((r) => setSiguienteCodigo(r?.codigo ?? "")).catch(() => setSiguienteCodigo(""));
  }, [proveedor]);
  useEffect(() => {
    const lista = <T,>(ruta: string) => api.get<T[]>(ruta).then((r) => r ?? []).catch(() => [] as T[]);
    lista<ClaveRetencion>("/impuestos/claves-retencion").then(setClaves);
    lista<Opcion>("/actividades").then(setActividades);
    lista<Opcion>("/formas-pago?uso=pagos").then(setFormasPago);
    lista<Opcion>("/transportistas").then(setTransportistas);
    void leerDivisas().then(setDivisas);
    lista<Opcion>("/tipos-tercero").then((t) => setTipos(t.filter((x) => x.ambito !== "Cliente")));
  }, []);
  useEffect(() => {
    if (tiposDados?.length) setTiposAcreedor(tiposDados);
    else api.get<DescripcionTipoAcreedor[]>("/proveedores/tipos-acreedor").then((t) => setTiposAcreedor(t ?? [])).catch(() => setTiposAcreedor([]));
  }, [tiposDados]);

  const identificacion = useIdentificacion(form.nifFiscal, form.nifIva, form.pais);
  const errorNif = identificacion && !identificacion.valido ? identificacion.mensaje : null;
  // Teléfonos, emails, personas y direcciones son del sujeto: el de la ficha o, en un alta, el que ya tiene ese NIF.
  const sujetoContacto = editando ? editando.sujetoId : identificacion?.valido ? identificacion.sujeto?.id : null;
  const contacto = useContactoSujeto(sujetoContacto, 1);
  const bancos = useBancosSujeto(sujetoContacto, 1);
  // Un acreedor va a la 410 y un proveedor a la 400: el tipo contable sigue a la casilla «Acreedor».
  const subcuenta = useSubcuentaTercero(form.esAcreedor ? "Acreedor" : "Proveedor", editando?.id);
  const adicionales = useCamposPersonalizados("proveedor", editando?.id);
  const obligatorios = useObligatoriosEstandar("proveedor");
  const baja = useBajaTercero({
    recurso: "proveedores",
    articulo: editando?.esAcreedor ? "el acreedor" : "el proveedor",
    tercero: editando,
    onEstado: setEditando,
    onEliminado: (mensaje) => onGuardado(undefined, mensaje),
    onCambio,
  });
  const bloqueos = useBloqueos(editando?.sujetoId);
  const condiciones = useCondicionesEmpresa("proveedor", editando?.id, bancos.filas);
  const impresos = useDisenosAsignados("Proveedor", editando?.id);

  const set = <K extends keyof Formulario>(campo: K, valor: Formulario[K]) => setForm((f) => ({ ...f, [campo]: valor }));
  // Tipos de IVA que puede proponer su ficha: los de la clase de su régimen (en el general, los españoles).
  const ivasDelRegimen = useMemo(() => {
    const clases = clasesIvaProveedor(form.regimenIva);
    return tiposIva.filter((t) => t.activo && clases.includes(t.clase));
  }, [tiposIva, form.regimenIva]);
  const ivaPropuesto = ivaDeCompra({ regimenIva: form.regimenIva, codigoIvaDefecto: null }, tiposIva);
  function setRegimen(regimen: RegimenIvaProveedor) {
    setForm((f) => {
      const clases = clasesIvaProveedor(regimen);
      const actual = tiposIva.find((t) => t.codigo === f.codigoIvaDefecto);
      return {
        ...f,
        regimenIva: regimen,
        codigoIvaDefecto: actual && !clases.includes(actual.clase) ? "" : f.codigoIvaDefecto,
        criterioCaja: regimen === "General" ? f.criterioCaja : false,
      };
    });
  }
  // Deja de ser acreedor: su tipo se descarta (un proveedor de la actividad no lo tiene).
  function setEsAcreedor(si: boolean) {
    setForm((f) => ({ ...f, esAcreedor: si, tipoAcreedor: si ? f.tipoAcreedor : "" }));
    if (!si) setPropuesta("");
  }
  // Elegir el tipo propone su parte fiscal (régimen, IVA, retención y clave) según su NIF; se puede cambiar en Fiscal.
  function setTipoAcreedor(tipo: TipoAcreedor | "") {
    const descripcion = tiposAcreedor.find((t) => t.tipo === tipo);
    if (!descripcion) {
      set("tipoAcreedor", "");
      setPropuesta("");
      return;
    }
    const p = proponerAcreedor(descripcion, form.nifFiscal);
    setForm((f) => ({
      ...f,
      tipoAcreedor: descripcion.tipo,
      regimenIva: p.regimenIva,
      codigoIvaDefecto: p.codigoIvaDefecto ?? "",
      criterioCaja: p.regimenIva === "General" ? f.criterioCaja : false,
      porcentajeIrpfDefecto: String(p.porcentajeIrpf),
      claveRetencion: p.claveRetencion ?? "",
    }));
    setPropuesta(`Propuesto en Fiscal: ${textoPropuesta(p)}. Cuenta de gasto habitual: ${descripcion.cuentaGasto}.`);
  }
  const setCp = (cp: string) => setForm((f) => ({ ...f, codigoPostal: cp, provincia: provinciaAlCambiarCp(cp, f.codigoPostal, f.provincia, f.pais) }));

  async function guardar() {
    if (!form.nombre.trim()) throw new ErrorFicha("Indica la razón social o el nombre y apellidos.", "datos");
    if (errorNif) throw new ErrorFicha(errorNif, "datos");
    const irpf = numero(form.porcentajeIrpfDefecto);
    if (Number.isNaN(irpf) || irpf < 0 || irpf > 60) throw new ErrorFicha("La retención de IRPF debe estar entre 0 y 60 %.", "fiscal");
    const riesgo = numero(form.limiteRiesgo);
    if (form.limiteRiesgo.trim() !== "" && (Number.isNaN(riesgo) || riesgo < 0)) throw new ErrorFicha("El límite de crédito debe ser un importe positivo.", "pago");
    const prontoPago = numero(form.descuentoProntoPago || "0");
    if (Number.isNaN(prontoPago) || prontoPago < 0 || prontoPago > 100) throw new ErrorFicha("El descuento por pronto pago va de 0 a 100 %.", "pago");
    const plazo = numero(form.plazoEntregaDias);
    if (form.plazoEntregaDias.trim() !== "" && (!Number.isInteger(plazo) || plazo < 0 || plazo > 365)) throw new ErrorFicha("El plazo de entrega va de 0 a 365 días.", "pago");
    const minimo = numero(form.pedidoMinimo);
    if (form.pedidoMinimo.trim() !== "" && (Number.isNaN(minimo) || minimo < 0)) throw new ErrorFicha("El pedido mínimo debe ser un importe positivo.", "pago");
    const fallo = contacto.revisar();
    if (fallo) throw new ErrorFicha(fallo.mensaje, fallo.pestana);
    const falloBancos = bancos.revisar();
    if (falloBancos) throw new ErrorFicha(falloBancos.mensaje, falloBancos.pestana);
    // Campos de serie que la empresa exige (Personalización): la API los rechaza igual, pero aquí se va a su pestaña.
    const falta = faltaObligatorio(
      obligatorios,
      { nif: form.nifFiscal.trim() || form.nifIva, email: form.email, tipo: form.tipo, forma_pago: form.formaPagoDefectoId, iban: ibanPredeterminado(bancos.filas, "pagos") ?? editando?.iban },
      { nif: "datos", email: "contacto", tipo: "datos", forma_pago: "pago", iban: "bancos" },
    );
    if (falta) throw new ErrorFicha(falta.mensaje, falta.pestana);
    const falloSubcuenta = subcuenta.revisar();
    if (falloSubcuenta) throw new ErrorFicha(falloSubcuenta.mensaje, falloSubcuenta.pestana);
    const falloAdicionales = adicionales.revisar();
    if (falloAdicionales) throw new ErrorFicha(falloAdicionales.mensaje, falloAdicionales.pestana);
    const falloCondiciones = condiciones.revisar();
    if (falloCondiciones) throw new ErrorFicha(falloCondiciones.mensaje, falloCondiciones.pestana);

    // Las cuentas son del sujeto: al editar se guardan antes que la ficha (su IBAN para pagarle es la
    // cuenta predeterminada para pagos); en un alta, la ficha lleva ese IBAN y después se guardan todas.
    const mismoSujeto = !!editando && (editando.nifFiscal ?? "") === form.nifFiscal.trim() && (editando.nifIva ?? "") === form.nifIva.trim();
    if (editando && mismoSujeto) await guardarBancosDeFicha(bancos, editando.sujetoId);

    let guardado: Proveedor | undefined;
    try {
      guardado = editando
        ? await api.put<Proveedor>(`/proveedores/${editando.id}`, cuerpo(form))
        : await api.post<Proveedor>("/proveedores", { ...cuerpo(form), iban: ibanPredeterminado(bancos.filas, "pagos") });
    } catch (e) {
      const mensaje = e instanceof Error ? e.message : "No se pudo guardar.";
      const pestana = pestanaDeError(mensaje);
      throw new ErrorFicha(mensaje, pestana === "comercial" ? "pago" : pestana);
    }
    if (!mismoSujeto) {
      await guardarBancosDeFicha(bancos, guardado?.sujetoId ?? editando?.sujetoId ?? sujetoContacto, editando ? undefined : {
        que: "Proveedor",
        alFallar: () => {
          if (guardado?.id) setEditando(guardado);
          onCambio();
        },
      });
    }
    try {
      await contacto.guardar(guardado?.sujetoId ?? editando?.sujetoId ?? sujetoContacto);
    } catch (e) {
      // La ficha ya está guardada: queda abierta (ya como existente) para corregir el contacto y volver a guardar.
      const mensaje = e instanceof Error ? e.message : "No se pudo guardar el contacto.";
      if (!editando && guardado?.id) setEditando(guardado);
      onCambio();
      throw new ErrorFicha(editando ? mensaje : `${form.esAcreedor ? "Acreedor" : "Proveedor"} dado de alta, pero falta corregir su contacto: ${mensaje}`, pestanaDeError(mensaje, "contacto"));
    }
    const quien = form.esAcreedor ? "Acreedor" : "Proveedor";
    // Subcuenta contable, campos personalizados y condiciones en esta empresa: cuando el proveedor ya tiene id.
    const idProveedor = guardado?.id ?? editando?.id;
    if (idProveedor) {
      for (const [paso, pestana, que] of [
        [() => subcuenta.guardar(idProveedor, form.nombre.trim(), editando?.nombre), "fiscal", "su subcuenta contable"],
        [() => adicionales.guardar(idProveedor), "adicionales", "sus datos adicionales"],
        [() => condiciones.guardar(idProveedor), "empresa", "sus condiciones en esta empresa"],
        [() => impresos.guardar(idProveedor), "empresa", "el diseño de sus impresos"],
      ] as const) {
        try {
          await paso();
        } catch (e) {
          const mensaje = e instanceof Error ? e.message : `No se pudo guardar ${que}.`;
          if (!editando && guardado?.id) setEditando(guardado);
          onCambio();
          throw new ErrorFicha(editando ? mensaje : `${quien} dado de alta, pero falta corregir ${que}: ${mensaje}`, pestana);
        }
      }
    }
    onGuardado(guardado ?? editando ?? undefined, editando ? `${quien} guardado.` : `${quien} dado de alta.`);
  }

  const titulo = editando ? editando.nombreComercial || editando.nombre : form.esAcreedor ? "Nuevo acreedor" : "Nuevo proveedor";
  const subtitulo = editando ? (
    <>
      {editando.codigo && <span className="mono">{editando.esAcreedor ? "Acreedor" : "Proveedor"} {editando.codigo}</span>}
      {editando.nifFiscal && <span className="mono">· {editando.nifFiscal}</span>}
      {editando.nombreComercial && <span>· {editando.nombre}</span>}
      {editando.activo === false && <span className="pill err">{editando.fechaBaja ? `De baja desde ${fecha(editando.fechaBaja)}` : "De baja"}</span>}
      <MarcaBloqueo rol="proveedor" lista={bloqueos.lista} />
    </>
  ) : siguienteCodigo ? (
    <span className="mono">Código {form.codigo.trim() || siguienteCodigo}</span>
  ) : undefined;

  const ir = useIr();
  const acciones = editando && !editando.esAcreedor && ir ? (
    <>
      <button type="button" className="btn small terciario" onClick={() => ir(`/precios-compra?proveedor=${editando.id}`)}>Precios de compra</button>
      {baja.acciones}
    </>
  ) : baja.acciones;
  const pestanas = [
    {
      id: "datos",
      titulo: "Datos",
      conError: !!errorNif,
      contenido: (
        <>
          <div className="rejilla">
            <Campo etiqueta="Código" id="pr_codigo" ancho={1}>
              <input id="pr_codigo" inputMode="numeric" value={form.codigo} placeholder={siguienteCodigo} onChange={(e) => set("codigo", e.target.value)} />
            </Campo>
            <Campo etiqueta="Razón social o nombre y apellidos" id="pr_nombre" ancho={3}>
              <input id="pr_nombre" value={form.nombre} onChange={(e) => set("nombre", e.target.value)} />
            </Campo>
            <Campo etiqueta="Nombre comercial" id="pr_ncomercial">
              <input id="pr_ncomercial" value={form.nombreComercial} onChange={(e) => set("nombreComercial", e.target.value)} />
            </Campo>
            <Campo etiqueta="NIF" id="pr_nif" error={errorNif} obligatorio={obligatorios.has("nif")}>
              <input id="pr_nif" className="mono" value={form.nifFiscal} aria-invalid={!!errorNif} onChange={(e) => set("nifFiscal", e.target.value)} />
            </Campo>
            <Campo etiqueta="NIF-IVA intracomunitario" id="pr_nifiva">
              <input id="pr_nifiva" className="mono" value={form.nifIva} onChange={(e) => set("nifIva", e.target.value)} />
            </Campo>
            <Campo etiqueta="País" id="pr_pais_datos">
              <SelectorPais id="pr_pais_datos" valor={form.pais} onCambio={(v) => set("pais", v)} />
            </Campo>
            <Campo etiqueta="Categoría (tipo de tercero)" id="pr_tipo" obligatorio={obligatorios.has("tipo")}>
              <select id="pr_tipo" value={form.tipo} onChange={(e) => set("tipo", e.target.value)}>
                <option value="">Sin tipo</option>
                {activos(tipos).map((t) => (
                  <option key={t.id} value={t.nombre}>{t.nombre}</option>
                ))}
                {form.tipo && !activos(tipos).some((t) => t.nombre === form.tipo) && <option value={form.tipo}>{form.tipo}</option>}
              </select>
            </Campo>
            <Campo etiqueta="Actividad de negocio" id="pr_act">
              <SelectorMaestro id="pr_act" valor={form.actividadNegocioId} opciones={actividades} onCambio={(v) => set("actividadNegocioId", v)} vacioTexto="Todas las actividades" />
            </Campo>
            <div className="campo campo-casilla">
              <label className="casilla" htmlFor="pr_acreedor">
                <input id="pr_acreedor" type="checkbox" checked={form.esAcreedor} onChange={(e) => setEsAcreedor(e.target.checked)} />
                Acreedor (servicios y gastos)
              </label>
            </div>
            {form.esAcreedor && (
              <Campo etiqueta="Tipo de acreedor" id="pr_tipoacr">
                <select id="pr_tipoacr" value={form.tipoAcreedor} onChange={(e) => setTipoAcreedor(e.target.value as TipoAcreedor | "")}>
                  <option value="">Sin indicar</option>
                  {tiposAcreedor.map((t) => (
                    <option key={t.tipo} value={t.tipo} title={t.descripcion}>{t.nombre}</option>
                  ))}
                </select>
              </Campo>
            )}
            {form.esAcreedor && propuesta && (
              <div className="campo ancho-4">
                <div className="aviso" role="status">{propuesta}</div>
              </div>
            )}
            <Campo etiqueta="Domicilio" id="pr_calle" ancho={6}>
              <input id="pr_calle" value={form.calle} onChange={(e) => set("calle", e.target.value)} />
            </Campo>
            <Campo etiqueta="Código postal" id="pr_cp" ancho={1}>
              <input id="pr_cp" inputMode="numeric" value={form.codigoPostal} onChange={(e) => setCp(e.target.value)} />
            </Campo>
            <Campo etiqueta="Población" id="pr_pob" ancho={3}>
              <input id="pr_pob" value={form.poblacion} onChange={(e) => set("poblacion", e.target.value)} />
            </Campo>
            <Campo etiqueta="Provincia" id="pr_prov">
              <input id="pr_prov" value={form.provincia} onChange={(e) => set("provincia", e.target.value)} />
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
          prefijo="pr"
          idFicha={editando?.id}
          emailFicha={form.email}
          etiquetaEmailFicha="Email"
          emailObligatorio={obligatorios.has("email")}
          onEmailFicha={(v) => set("email", v)}
          sinEmails="Sin emails por documento: los pedidos y los avisos de pago se envían al email de la ficha."
        />
      ),
    },
    {
      id: "personas",
      titulo: "Personas",
      contenido: <PestanaPersonas contacto={contacto} prefijo="pr" idFicha={editando?.id} />,
    },
    {
      id: "direcciones",
      titulo: "Direcciones",
      contenido: (
        <PestanaDirecciones contacto={contacto} prefijo="pr" idFicha={editando?.id} sinDirecciones="Sin otras direcciones: se usa el domicilio de la ficha." />
      ),
    },
    {
      id: "pago",
      titulo: "Compra y pago",
      contenido: (
        <div className="rejilla">
          <Campo etiqueta="Medio de pago" id="pr_medio" ancho={3}>
            <select id="pr_medio" value={form.formaPago} onChange={(e) => set("formaPago", e.target.value)}>
              {MEDIOS_PAGO.map((m) => (
                <option key={m.valor} value={m.valor}>{m.etiqueta}</option>
              ))}
            </select>
          </Campo>
          <Campo etiqueta="Forma de pago (vencimientos)" id="pr_fpago" ancho={3} obligatorio={obligatorios.has("forma_pago")}>
            <SelectorMaestro id="pr_fpago" valor={form.formaPagoDefectoId} opciones={formasPago} onCambio={(v) => set("formaPagoDefectoId", v)} vacioTexto="Según empresa" />
          </Campo>
          <Campo etiqueta="Divisa" id="pr_divisa" ancho={3}>
            <SelectorDivisa id="pr_divisa" valor={form.divisa} divisas={divisas} onCambio={(v) => set("divisa", v)} />
          </Campo>
          <Campo etiqueta="Idioma de los documentos" id="pr_idioma" ancho={3}>
            <select id="pr_idioma" value={form.idioma} onChange={(e) => set("idioma", e.target.value)}>
              {IDIOMAS.map((i) => <option key={i.codigo} value={i.codigo}>{i.nombre}</option>)}
            </select>
          </Campo>
          <Campo etiqueta="Dto. pronto pago (%)" id="pr_pp">
            <input id="pr_pp" inputMode="decimal" className="num" value={form.descuentoProntoPago} onChange={(e) => set("descuentoProntoPago", e.target.value)} />
          </Campo>
          <Campo etiqueta="Límite de crédito concedido (€)" id="pr_riesgo">
            <input id="pr_riesgo" inputMode="decimal" className="num" value={form.limiteRiesgo} placeholder="Sin límite" onChange={(e) => set("limiteRiesgo", e.target.value)} />
          </Campo>
          <Campo etiqueta={`Pedido mínimo (${form.divisa === EURO ? "€" : form.divisa})`} id="pr_minimo">
            <input id="pr_minimo" inputMode="decimal" className="num" value={form.pedidoMinimo} placeholder="Sin mínimo" onChange={(e) => set("pedidoMinimo", e.target.value)} />
          </Campo>
          <Campo etiqueta="Portes" id="pr_portes">
            <select id="pr_portes" value={form.portes} onChange={(e) => set("portes", e.target.value as CondicionPortes)}>
              {PORTES_COMPRA.map((p) => (
                <option key={p.valor} value={p.valor}>{p.nombre}</option>
              ))}
            </select>
          </Campo>
          <Campo etiqueta="Incoterm" id="pr_incoterm">
            <select id="pr_incoterm" value={form.incoterm} onChange={(e) => set("incoterm", e.target.value)}>
              <option value="">Sin Incoterm</option>
              {INCOTERMS.map((i) => (
                <option key={i.codigo} value={i.codigo}>{i.codigo} · {i.nombre}</option>
              ))}
            </select>
          </Campo>
          <Campo etiqueta="Plazo de entrega (días)" id="pr_plazo">
            <input id="pr_plazo" inputMode="numeric" className="num" value={form.plazoEntregaDias} onChange={(e) => set("plazoEntregaDias", e.target.value)} />
          </Campo>
          <Campo etiqueta="Transportista habitual" id="pr_transp" ancho={3}>
            <SelectorMaestro id="pr_transp" valor={form.transportistaHabitualId} opciones={transportistas} onCambio={(v) => set("transportistaHabitualId", v)} />
          </Campo>
        </div>
      ),
    },
    ...(editando
      ? [{ id: "situacion", titulo: "Situación", contenido: <PestanaSituacionProveedor proveedorId={editando.id} /> }]
      : []),
    {
      id: "fiscal",
      titulo: "Fiscal",
      contenido: (
        <>
          {deAgricultor && (
            <div className="aviso" role="status">
              El régimen, el IVA y la retención se gestionan en la ficha del agricultor «{editando?.agricultorNombre}».
            </div>
          )}
          <div className="rejilla">
            <Campo etiqueta="Régimen de IVA" id="pr_regimen" ancho={3}>
              <select id="pr_regimen" value={form.regimenIva} disabled={deAgricultor} onChange={(e) => setRegimen(e.target.value as RegimenIvaProveedor)}>
                {REGIMENES_IVA_PROVEEDOR.map((r) => (
                  <option key={r.valor} value={r.valor}>{r.nombre}</option>
                ))}
              </select>
            </Campo>
            <Campo etiqueta="IVA por defecto en sus gastos" id="pr_iva" ancho={3}>
              <select id="pr_iva" value={form.codigoIvaDefecto} disabled={deAgricultor} onChange={(e) => set("codigoIvaDefecto", e.target.value)}>
                <option value="">{ivaPropuesto ? `Según régimen (${ivaPropuesto})` : "General de la empresa"}</option>
                {ivasDelRegimen.map((t) => (
                  <option key={t.codigo} value={t.codigo}>{t.codigo} · {t.nombre}</option>
                ))}
                {form.codigoIvaDefecto && !ivasDelRegimen.some((t) => t.codigo === form.codigoIvaDefecto) && (
                  <option value={form.codigoIvaDefecto}>{form.codigoIvaDefecto}</option>
                )}
              </select>
            </Campo>
            <Campo etiqueta="Retención IRPF por defecto (%)" id="pr_irpf">
              <input id="pr_irpf" inputMode="decimal" className="num" value={form.porcentajeIrpfDefecto} disabled={deAgricultor} onChange={(e) => set("porcentajeIrpfDefecto", e.target.value)} />
            </Campo>
            <Campo etiqueta="Clave de retención" id="pr_clave" ancho={4}>
              <select id="pr_clave" value={form.claveRetencion} disabled={deAgricultor} onChange={(e) => set("claveRetencion", e.target.value)}>
                <option value="">G01 · Actividades profesionales (por defecto)</option>
                {claves.map((c) => (<option key={c.codigo} value={c.codigo}>{c.codigo} · {c.nombre} (mod. {c.modelo})</option>))}
              </select>
            </Campo>
            {form.regimenIva === "General" && (
              <div className="campo ancho-3 campo-casilla">
                <label className="casilla" htmlFor="pr_caja">
                  <input id="pr_caja" type="checkbox" checked={form.criterioCaja} onChange={(e) => set("criterioCaja", e.target.checked)} />
                  Criterio de caja (RECC)
                </label>
              </div>
            )}
            <div className="campo ancho-3 campo-casilla">
              <label className="casilla" htmlFor="pr_excl347">
                <input id="pr_excl347" type="checkbox" checked={form.excluirModelo347} onChange={(e) => set("excluirModelo347", e.target.checked)} />
                Excluir del modelo 347
              </label>
            </div>
          </div>
          {subcuenta.disponible && (
            <>
              <h3 className="seccion-ficha">Contabilidad</h3>
              <div className="rejilla">
                <CampoSubcuenta subcuenta={subcuenta} prefijo="pr" />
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
        <PestanaBancos
          bancos={bancos}
          prefijo="pr"
          idFicha={editando?.id}
          uso="pagos"
          sinCuentas={
            obligatorios.has("iban")
              ? "Sin cuentas: indica la cuenta de pago en esta empresa."
              : "Sin cuentas: no se puede pagar por transferencia."
          }
        />
      ),
    },
    {
      id: "empresa",
      titulo: "Empresa",
      contenido: (
        <>
          <PestanaCondicionesEmpresa
            estado={condiciones}
            prefijo="pr"
            formasPago={formasPago}
            formaFichaId={form.formaPagoDefectoId}
            cuentasSujeto={bancos.filas}
          />
          <SeccionDisenos estado={impresos} prefijo="pr_emp" />
        </>
      ),
    },
    ...(adicionales.campos.length > 0
      ? [{ id: "adicionales", titulo: "Datos adicionales", contenido: <PestanaCamposPersonalizados estado={adicionales} prefijo="pr" /> }]
      : []),
    ...(editando?.sujetoId
      ? [
          {
            id: "bloqueos",
            titulo: "Bloqueos",
            contenido: (
              <PestanaBloqueos estado={bloqueos} rol="proveedor" prefijo="pr" articulo={editando.esAcreedor ? "el acreedor" : "el proveedor"} onCambio={onCambio} />
            ),
          },
        ]
      : []),
    {
      id: "notas",
      titulo: "Notas",
      contenido: (
        <div className="rejilla">
          <Campo etiqueta="Observaciones internas" id="pr_obs" ancho={6}>
            <textarea id="pr_obs" rows={4} maxLength={2000} value={form.observaciones} onChange={(e) => set("observaciones", e.target.value)} />
          </Campo>
          <Campo etiqueta="Observaciones de pedidos" id="pr_obsdoc" ancho={6}>
            <textarea id="pr_obsdoc" rows={3} maxLength={1000} value={form.observacionesDocumentos} onChange={(e) => set("observacionesDocumentos", e.target.value)} />
          </Campo>
          {editando && <SeccionRegistro tercero={editando} prefijo="pr" />}
        </div>
      ),
    },
  ];

  return (
    <>
      <Ficha titulo={titulo} subtitulo={subtitulo} pestanas={pestanas} onGuardar={guardar} onCerrar={onCerrar} acciones={acciones}
        inicial={pestanas.some((p) => p.id === pestana) ? pestana : undefined} />
      {baja.dialogo}
    </>
  );
}
