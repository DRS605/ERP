import { useCallback, useEffect, useMemo, useState } from "react";
import { api } from "../lib/cliente";
import { useToast } from "../lib/toast";
import { DataTable, type Columna } from "../components/DataTable";
import { Campo, ErrorFicha, Ficha, SelectorMaestro, activos } from "../components/Ficha";
import { AvisoIdentidad, pestanaDeError, SelectorPais, useIdentificacion } from "../components/IdentidadFiscal";
import { PestanaContacto, PestanaDirecciones, PestanaPersonas, useContactoSujeto } from "../components/ContactoSujeto";
import { guardarBancosDeFicha, ibanPredeterminado, PestanaBancos, useBancosSujeto } from "../components/BancosSujeto";
import { provinciaAlCambiarCp } from "../lib/provincias";
import { INCOTERMS, PORTES_COMPRA } from "../lib/comercioExterior";
import { clasesIvaProveedor, ivaDeCompra, REGIMENES_IVA_PROVEEDOR, useTiposIvaEmpresa } from "../lib/regimenIva";
import { proponerAcreedor, textoPropuesta } from "../lib/acreedores";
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
  descuentoProntoPago: "0", portes: "NoAplica", incoterm: "", transportistaHabitualId: "", plazoEntregaDias: "", pedidoMinimo: "",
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
    observacionesDocumentos: notas(f.observacionesDocumentos),
    observaciones: notas(f.observaciones),
    regimenIva: f.regimenIva,
    codigoIvaDefecto: ref(f.codigoIvaDefecto),
    criterioCaja: f.regimenIva === "General" && f.criterioCaja,
    excluirModelo347: f.excluirModelo347,
  };
}

/** Qué muestra la lista: todos, solo proveedores de la actividad o solo acreedores. */
type Clase = "todos" | "proveedores" | "acreedores";

const CLASES: { valor: Clase; etiqueta: string }[] = [
  { valor: "todos", etiqueta: "Todos" },
  { valor: "proveedores", etiqueta: "Proveedores" },
  { valor: "acreedores", etiqueta: "Acreedores" },
];

/** Proveedores y acreedores; con clase="acreedor" (ruta /acreedores) abre filtrada en los acreedores. */
export function Proveedores({ clase: claseInicial }: { clase?: "acreedor" } = {}) {
  const toast = useToast();
  const [clase, setClase] = useState<Clase>(claseInicial === "acreedor" ? "acreedores" : "todos");
  const [filtroTipo, setFiltroTipo] = useState<TipoAcreedor | "">("");
  const [tiposAcreedor, setTiposAcreedor] = useState<DescripcionTipoAcreedor[]>([]);
  const [propuesta, setPropuesta] = useState("");
  const [proveedores, setProveedores] = useState<Proveedor[] | null>(null);
  const [error, setError] = useState("");
  const [busqueda, setBusqueda] = useState("");
  const [editando, setEditando] = useState<Proveedor | null>(null);
  const [abierta, setAbierta] = useState(false);
  const [form, setForm] = useState<Formulario>(vacio);
  const [siguienteCodigo, setSiguienteCodigo] = useState("");
  const [claves, setClaves] = useState<ClaveRetencion[]>([]);
  const [actividades, setActividades] = useState<Opcion[]>([]);
  const [formasPago, setFormasPago] = useState<Opcion[]>([]);
  const [tipos, setTipos] = useState<Opcion[]>([]);
  const [transportistas, setTransportistas] = useState<Opcion[]>([]);
  const [apertura, setApertura] = useState(0);
  const tiposIva = useTiposIvaEmpresa(abierta);

  const cargar = useCallback(() => {
    api.get<Proveedor[]>("/proveedores").then(setProveedores).catch((e: Error) => setError(e.message));
  }, []);
  useEffect(cargar, [cargar]);
  useEffect(() => {
    const lista = <T,>(ruta: string) => api.get<T[]>(ruta).then((r) => r ?? []).catch(() => [] as T[]);
    lista<ClaveRetencion>("/impuestos/claves-retencion").then(setClaves);
    lista<Opcion>("/actividades").then(setActividades);
    lista<Opcion>("/formas-pago").then(setFormasPago);
    lista<Opcion>("/transportistas").then(setTransportistas);
    lista<Opcion>("/tipos-tercero").then((t) => setTipos(t.filter((x) => x.ambito !== "Cliente")));
    lista<DescripcionTipoAcreedor>("/proveedores/tipos-acreedor").then(setTiposAcreedor);
  }, []);

  const identificacion = useIdentificacion(abierta ? form.nifFiscal : "", abierta ? form.nifIva : "", form.pais);
  const errorNif = identificacion && !identificacion.valido ? identificacion.mensaje : null;
  // Teléfonos, emails, personas y direcciones son del sujeto: el de la ficha o, en un alta, el que ya tiene ese NIF.
  const sujetoContacto = !abierta ? null : editando ? editando.sujetoId : identificacion?.valido ? identificacion.sujeto?.id : null;
  const contacto = useContactoSujeto(sujetoContacto, apertura);
  const bancos = useBancosSujeto(sujetoContacto, apertura);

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
    setPropuesta(`Propuesto en Fiscal: ${textoPropuesta(p)}. Su gasto suele ir a la cuenta ${descripcion.cuentaGasto}.`);
  }
  const setCp = (cp: string) => setForm((f) => ({ ...f, codigoPostal: cp, provincia: provinciaAlCambiarCp(cp, f.codigoPostal, f.provincia, f.pais) }));

  function abrirNuevo() {
    setForm({ ...vacio, esAcreedor: clase === "acreedores" });
    setPropuesta("");
    setEditando(null);
    setSiguienteCodigo("");
    api.get<{ codigo: string }>("/proveedores/siguiente-codigo").then((r) => setSiguienteCodigo(r?.codigo ?? "")).catch(() => setSiguienteCodigo(""));
    setApertura((a) => a + 1);
    setAbierta(true);
  }

  function abrirEdicion(p: Proveedor) {
    setForm(desde(p));
    setPropuesta("");
    setEditando(p);
    setApertura((a) => a + 1);
    setAbierta(true);
  }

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
          cargar();
        },
      });
    }
    try {
      await contacto.guardar(guardado?.sujetoId ?? editando?.sujetoId ?? sujetoContacto);
    } catch (e) {
      // La ficha ya está guardada: queda abierta (ya como existente) para corregir el contacto y volver a guardar.
      const mensaje = e instanceof Error ? e.message : "No se pudo guardar el contacto.";
      if (!editando && guardado?.id) setEditando(guardado);
      cargar();
      throw new ErrorFicha(editando ? mensaje : `${form.esAcreedor ? "Acreedor" : "Proveedor"} dado de alta, pero falta corregir su contacto: ${mensaje}`, pestanaDeError(mensaje, "contacto"));
    }
    setAbierta(false);
    const quien = form.esAcreedor ? "Acreedor" : "Proveedor";
    toast(editando ? `${quien} guardado.` : `${quien} dado de alta.`, "ok");
    cargar();
  }

  const nombreTipo = useCallback((t: TipoAcreedor | null | undefined) => (t ? tiposAcreedor.find((x) => x.tipo === t)?.nombre ?? t : null), [tiposAcreedor]);
  const deLaClase = useMemo(
    () =>
      (proveedores ?? []).filter((p) =>
        clase === "todos" ? true : clase === "acreedores" ? p.esAcreedor && (!filtroTipo || p.tipoAcreedor === filtroTipo) : !p.esAcreedor,
      ),
    [proveedores, clase, filtroTipo],
  );
  const filtrados = useMemo(() => {
    const q = busqueda.trim().toLowerCase();
    if (!q) return deLaClase;
    return deLaClase.filter((p) =>
      [p.codigo, p.nombre, p.nombreComercial, p.nifFiscal, p.nifIva, p.poblacion, p.email, nombreTipo(p.tipoAcreedor)].some((v) => (v ?? "").toLowerCase().includes(q)),
    );
  }, [deLaClase, busqueda, nombreTipo]);
  const cuantos = (c: Clase) => (proveedores ?? []).filter((p) => (c === "todos" ? true : c === "acreedores" ? p.esAcreedor : !p.esAcreedor)).length;

  const columnas: Columna<Proveedor>[] = [
    { clave: "codigo", titulo: "Código", render: (p) => (p.codigo ? <span className="mono">{p.codigo}</span> : "—") },
    { clave: "nombre", titulo: "Razón social", render: (p) => <strong>{p.nombre}</strong> },
    { clave: "comercial", titulo: "Nombre comercial", render: (p) => p.nombreComercial || "—" },
    { clave: "nif", titulo: "NIF", render: (p) => <span className="mono">{p.nifFiscal ?? p.nifIva ?? "—"}</span> },
    { clave: "pob", titulo: "Población", render: (p) => p.poblacion || "—" },
    {
      clave: "clase",
      titulo: "Clase",
      render: (p) => <span className="pill">{p.esAcreedor ? (p.tipoAcreedor ? `Acreedor · ${nombreTipo(p.tipoAcreedor)}` : "Acreedor") : "Proveedor"}</span>,
    },
    { clave: "irpf", titulo: "IRPF", numerica: true, render: (p) => (p.porcentajeIrpfDefecto ? `${p.porcentajeIrpfDefecto}% · ${p.claveRetencion ?? "G01"}` : "—") },
  ];

  const titulo = editando ? editando.nombreComercial || editando.nombre : form.esAcreedor ? "Nuevo acreedor" : "Nuevo proveedor";
  const subtitulo = editando ? (
    <>
      {editando.codigo && <span className="mono">{editando.esAcreedor ? "Acreedor" : "Proveedor"} {editando.codigo}</span>}
      {editando.nifFiscal && <span className="mono">· {editando.nifFiscal}</span>}
      {editando.nombreComercial && <span>· {editando.nombre}</span>}
      {editando.activo === false && <span className="pill err">De baja</span>}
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
            <Campo etiqueta="Código" id="pr_codigo" ancho={1}>
              <input id="pr_codigo" inputMode="numeric" value={form.codigo} placeholder={siguienteCodigo} onChange={(e) => set("codigo", e.target.value)} />
            </Campo>
            <Campo etiqueta="Razón social o nombre y apellidos" id="pr_nombre" ancho={3}>
              <input id="pr_nombre" value={form.nombre} onChange={(e) => set("nombre", e.target.value)} />
            </Campo>
            <Campo etiqueta="Nombre comercial" id="pr_ncomercial">
              <input id="pr_ncomercial" value={form.nombreComercial} onChange={(e) => set("nombreComercial", e.target.value)} />
            </Campo>
            <Campo etiqueta="NIF" id="pr_nif" error={errorNif}>
              <input id="pr_nif" className="mono" value={form.nifFiscal} aria-invalid={!!errorNif} onChange={(e) => set("nifFiscal", e.target.value)} />
            </Campo>
            <Campo etiqueta="NIF-IVA intracomunitario" id="pr_nifiva">
              <input id="pr_nifiva" className="mono" value={form.nifIva} onChange={(e) => set("nifIva", e.target.value)} />
            </Campo>
            <Campo etiqueta="País" id="pr_pais_datos">
              <SelectorPais id="pr_pais_datos" valor={form.pais} onCambio={(v) => set("pais", v)} />
            </Campo>
            <Campo etiqueta="Categoría (tipo de tercero)" id="pr_tipo">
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
          onEmailFicha={(v) => set("email", v)}
          sinEmails="Sin emails por documento: pedidos y avisos de pago se envían al email de la ficha."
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
          <Campo etiqueta="Forma de pago (vencimientos)" id="pr_fpago" ancho={3}>
            <SelectorMaestro id="pr_fpago" valor={form.formaPagoDefectoId} opciones={formasPago} onCambio={(v) => set("formaPagoDefectoId", v)} vacioTexto="La de la empresa" />
          </Campo>
          <Campo etiqueta="Dto. pronto pago (%)" id="pr_pp">
            <input id="pr_pp" inputMode="decimal" className="num" value={form.descuentoProntoPago} onChange={(e) => set("descuentoProntoPago", e.target.value)} />
          </Campo>
          <Campo etiqueta="Límite de crédito concedido (€)" id="pr_riesgo">
            <input id="pr_riesgo" inputMode="decimal" className="num" value={form.limiteRiesgo} placeholder="Sin límite" onChange={(e) => set("limiteRiesgo", e.target.value)} />
          </Campo>
          <Campo etiqueta="Pedido mínimo (€)" id="pr_minimo">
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
            <input id="pr_plazo" inputMode="numeric" className="num" value={form.plazoEntregaDias} placeholder="Sin indicar" onChange={(e) => set("plazoEntregaDias", e.target.value)} />
          </Campo>
          <Campo etiqueta="Transportista habitual" id="pr_transp" ancho={3}>
            <SelectorMaestro id="pr_transp" valor={form.transportistaHabitualId} opciones={transportistas} onCambio={(v) => set("transportistaHabitualId", v)} />
          </Campo>
        </div>
      ),
    },
    {
      id: "fiscal",
      titulo: "Fiscal",
      contenido: (
        <div className="rejilla">
          <Campo etiqueta="Régimen de IVA" id="pr_regimen" ancho={3}>
            <select id="pr_regimen" value={form.regimenIva} onChange={(e) => setRegimen(e.target.value as RegimenIvaProveedor)}>
              {REGIMENES_IVA_PROVEEDOR.map((r) => (
                <option key={r.valor} value={r.valor}>{r.nombre}</option>
              ))}
            </select>
          </Campo>
          <Campo etiqueta="IVA por defecto en sus gastos" id="pr_iva" ancho={3}>
            <select id="pr_iva" value={form.codigoIvaDefecto} onChange={(e) => set("codigoIvaDefecto", e.target.value)}>
              <option value="">{ivaPropuesto ? `El de su régimen (${ivaPropuesto})` : "El general de la empresa"}</option>
              {ivasDelRegimen.map((t) => (
                <option key={t.codigo} value={t.codigo}>{t.codigo} · {t.nombre}</option>
              ))}
              {form.codigoIvaDefecto && !ivasDelRegimen.some((t) => t.codigo === form.codigoIvaDefecto) && (
                <option value={form.codigoIvaDefecto}>{form.codigoIvaDefecto}</option>
              )}
            </select>
          </Campo>
          <Campo etiqueta="Retención IRPF por defecto (%)" id="pr_irpf">
            <input id="pr_irpf" inputMode="decimal" className="num" value={form.porcentajeIrpfDefecto} onChange={(e) => set("porcentajeIrpfDefecto", e.target.value)} />
          </Campo>
          <Campo etiqueta="Clave de retención" id="pr_clave" ancho={4}>
            <select id="pr_clave" value={form.claveRetencion} onChange={(e) => set("claveRetencion", e.target.value)}>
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
          sinCuentas="Sin cuentas: no se le puede pagar por transferencia. Añade la cuenta en la que cobra."
        />
      ),
    },
    {
      id: "notas",
      titulo: "Notas",
      contenido: (
        <div className="rejilla">
          <Campo etiqueta="Observaciones internas" id="pr_obs" ancho={6}>
            <textarea id="pr_obs" rows={4} maxLength={2000} value={form.observaciones} onChange={(e) => set("observaciones", e.target.value)} />
          </Campo>
          <Campo etiqueta="Observaciones para sus pedidos" id="pr_obsdoc" ancho={6}>
            <textarea id="pr_obsdoc" rows={3} maxLength={1000} value={form.observacionesDocumentos} onChange={(e) => set("observacionesDocumentos", e.target.value)} />
          </Campo>
        </div>
      ),
    },
  ];

  return (
    <div>
      <div className="cabecera-lista">
        <h1>{clase === "acreedores" ? "Acreedores" : clase === "proveedores" ? "Proveedores" : "Proveedores y acreedores"}</h1>
        <div className="acciones-lista">
          <div className="segmentado" role="group" aria-label="Clase">
            {CLASES.map((c) => (
              <button key={c.valor} type="button" className={clase === c.valor ? "activo" : ""} aria-pressed={clase === c.valor} onClick={() => { setClase(c.valor); setFiltroTipo(""); }}>
                {c.etiqueta} <span className="cuenta">{cuantos(c.valor)}</span>
              </button>
            ))}
          </div>
          {clase === "acreedores" && (
            <select aria-label="Filtrar por tipo de acreedor" value={filtroTipo} onChange={(e) => setFiltroTipo(e.target.value as TipoAcreedor | "")}>
              <option value="">Todos los tipos</option>
              {tiposAcreedor.map((t) => (
                <option key={t.tipo} value={t.tipo}>{t.nombre}</option>
              ))}
            </select>
          )}
          <input className="buscador" type="search" aria-label="Buscar proveedores" placeholder="Buscar por código, nombre, NIF o población" value={busqueda} onChange={(e) => setBusqueda(e.target.value)} />
          <button className="btn small" onClick={abrirNuevo}>{clase === "acreedores" ? "+ Nuevo acreedor" : "+ Nuevo proveedor"}</button>
        </div>
      </div>

      {error && <p style={{ color: "var(--neg)" }}>{error}</p>}
      {proveedores === null && !error && <p className="muted">Cargando…</p>}

      {proveedores && (
        <div className="tarjeta-lista">
          <DataTable
            columnas={columnas}
            filas={filtrados}
            claveFila={(p) => p.id}
            onFila={abrirEdicion}
            vacio={
              busqueda || filtroTipo
                ? "Ninguno coincide con la búsqueda."
                : clase === "acreedores"
                  ? "Aún no hay acreedores. Da de alta el primero."
                  : "Aún no hay proveedores. Crea el primero."
            }
          />
        </div>
      )}

      {abierta && <Ficha titulo={titulo} subtitulo={subtitulo} pestanas={pestanas} onGuardar={guardar} onCerrar={() => setAbierta(false)} />}
    </div>
  );
}
