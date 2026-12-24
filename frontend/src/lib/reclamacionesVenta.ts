// Reclamaciones de los clientes: tipos de la API, sus estados, cómo se les compensa y lo que se manda al apuntarlas, contestarlas y compensarlas.
import { useCallback, useEffect, useState } from "react";
import type { DocumentoVinculado } from "./albaranesVenta";
import { escrito as o } from "./cabeceraVenta";
import { api } from "./cliente";
import { claveDevolvible, documentoDe, type FuenteDevolvible, type LineaDevolvible, type MotivoIncidencia, type ParteDevuelta, parteNueva } from "./devolucionesVenta";
import type { CausaRectificacion } from "./facturas";
import { hoyIso, masDias } from "./hoy";
import type { RectificativaPrevista } from "./rectificar";
import { redondear } from "./redondeo";

export type EstadoReclamacion = "Abierta" | "EnEstudio" | "PorCompensar" | "Cerrada" | "Rechazada" | "Anulada";
export const ESTADOS_RECLAMACION: Record<EstadoReclamacion, { nombre: string; clase: string }> = {
  Abierta: { nombre: "Abierta", clase: "warn" },
  EnEstudio: { nombre: "En estudio", clase: "warn" },
  PorCompensar: { nombre: "Pendiente de compensar", clase: "warn" },
  Cerrada: { nombre: "Cerrada", clase: "ok" },
  Rechazada: { nombre: "No aceptada", clase: "" },
  Anulada: { nombre: "Anulada", clase: "err" },
};
/** Aún no se le ha contestado: se puede cambiar lo que reclama. */
export const sinContestar = (r: { estado: EstadoReclamacion }) => r.estado === "Abierta" || r.estado === "EnEstudio";

export type CanalReclamacion = "Telefono" | "Correo" | "EnPersona" | "Comercial" | "Transportista" | "Otro";
export const CANALES: { valor: CanalReclamacion; nombre: string }[] = [
  { valor: "Telefono", nombre: "Por teléfono" }, { valor: "Correo", nombre: "Por correo" }, { valor: "EnPersona", nombre: "En persona" },
  { valor: "Comercial", nombre: "Por su comercial" }, { valor: "Transportista", nombre: "Por el transportista" }, { valor: "Otro", nombre: "Otro medio" },
];
export const nombreCanal = (c: CanalReclamacion) => CANALES.find((x) => x.valor === c)?.nombre ?? c;

/** Cómo se le compensa lo que reclama de una línea. */
export type Compensacion = "Nada" | "Abono" | "Reposicion" | "Devolucion";
export const COMPENSACIONES: { valor: Compensacion; nombre: string; detalle: string }[] = [
  { valor: "Nada", nombre: "Nada", detalle: "Sin compensación" },
  { valor: "Abono", nombre: "Abono de importe", detalle: "El cliente conserva la mercancía con un abono" },
  { valor: "Reposicion", nombre: "Reposición de mercancía", detalle: "Sin coste para el cliente" },
  { valor: "Devolucion", nombre: "Descuento en factura", detalle: "Por devolución o falta de entrega" },
];
export const nombreCompensacion = (c: Compensacion | null) => COMPENSACIONES.find((x) => x.valor === c)?.nombre ?? "";
export const porUnidades = (c: Compensacion | null) => c === "Reposicion" || c === "Devolucion";

export type ResolucionReclamacion = "Aceptada" | "EnParte" | "Rechazada";
export const RESOLUCIONES: Record<ResolucionReclamacion, string> = { Aceptada: "Aceptada", EnParte: "Aceptada en parte", Rechazada: "No aceptada" };

export interface LineaReclamacion {
  id: string;
  albaranId: string | null;
  lineaAlbaranId: string | null;
  albaranNumero: string | null;
  albaranFecha: string | null;
  facturaId: string | null;
  lineaFacturaId: string | null;
  facturaNumero: string | null;
  facturaFecha: string | null;
  productoId: string | null;
  descripcion: string;
  referenciaCliente: string | null;
  mercancia: boolean;
  /** Lo que reclama, de lo que llevaba. */
  cantidad: number;
  vendida: number;
  precioUnitario: number | null;
  porcentajeDescuento: number;
  codigoIva: string;
  lote: string | null;
  importeReclamado: number;
  /** Lo que costó la línea entera, sin impuestos. */
  baseVendida: number;
  motivoId: string | null;
  motivoNombre: string | null;
  /** Null: aún no se ha contestado. */
  compensacion: Compensacion | null;
  cantidadReconocida: number;
  importeReconocido: number;
  cantidadPendiente: number;
  importePendiente: number;
}
export type DocumentoCompensacion = "Rectificativa" | "AbonoEnAlbaran" | "Reposicion" | "Devolucion";
export interface CompensacionHecha { documento: DocumentoCompensacion; id: string; numero: string; fecha: string; importe: number }
export const DOCUMENTOS_COMPENSACION: Record<DocumentoCompensacion, { nombre: string; ruta: string }> = {
  Rectificativa: { nombre: "Rectificativa", ruta: "/facturas" },
  AbonoEnAlbaran: { nombre: "Abono en su albarán", ruta: "/albaranes" },
  Reposicion: { nombre: "Albarán de reposición", ruta: "/albaranes" },
  Devolucion: { nombre: "Devolución", ruta: "/devoluciones" },
};
export interface ApunteReclamacion { id: string; en: string; usuario: string; texto: string; automatico: boolean }
export interface AdjuntoReclamacion { id: string; nombre: string; tipo: string; tamano: number; usuario: string; creadoEn: string }

/** GET /reclamaciones-venta/{id}. Sus importes, sin impuestos y en su moneda. */
export interface ReclamacionVenta {
  id: string;
  numeroCompleto: string;
  fecha: string;
  contestarAntesDe: string | null;
  estado: EstadoReclamacion;
  clienteId: string | null;
  clienteNombre: string;
  facturarAId: string | null;
  facturarANombre: string | null;
  motivoId: string;
  motivoNombre: string;
  descripcion: string;
  canal: CanalReclamacion;
  contacto: string | null;
  referencia: string | null;
  responsableId: string | null;
  responsableNombre: string | null;
  notasInternas: string | null;
  resolucion: ResolucionReclamacion | null;
  respuesta: string | null;
  fechaResolucion: string | null;
  resueltaPor: string | null;
  motivoCierre: string | null;
  cerradaEn: string | null;
  creadaEn: string;
  divisa: string;
  cambio: number;
  reclamado: number;
  reconocido: number;
  porCompensar: number;
  vencida: boolean;
  /** El motivo es que no le llegó. */
  esFalta: boolean;
  lineas: LineaReclamacion[];
  compensaciones: CompensacionHecha[];
  apuntes: ApunteReclamacion[];
  albaranes: DocumentoVinculado[];
  facturas: DocumentoVinculado[];
  adjuntos: AdjuntoReclamacion[];
  idioma?: string | null;
}

/** Una fila de GET /reclamaciones-venta. Sus importes, en euros. */
export interface ResumenReclamacion {
  id: string;
  numeroCompleto: string;
  fecha: string;
  contestarAntesDe: string | null;
  vencida: boolean;
  clienteId: string | null;
  clienteNombre: string;
  facturarANombre: string | null;
  estado: EstadoReclamacion;
  resolucion: ResolucionReclamacion | null;
  motivoNombre: string;
  canal: CanalReclamacion;
  responsableNombre: string | null;
  referencia: string | null;
  descripcion: string;
  articulos: string;
  reclamado: number;
  reconocido: number;
  porCompensar: number;
  fechaResolucion: string | null;
  dias: number | null;
  albaranes: DocumentoVinculado[];
  facturas: DocumentoVinculado[];
  compensaciones: CompensacionHecha[];
  divisa: string;
}
export interface ListaReclamaciones { reclamaciones: ResumenReclamacion[]; hayMas: boolean }

export interface FiltrosReclamaciones { texto: string; estado: "" | EstadoReclamacion; motivoId: string; responsableId: string; desde: string; hasta: string; pendientes: boolean; vencidas: boolean }
export const filtrosDeConsulta = (q: URLSearchParams): FiltrosReclamaciones => {
  const estado = q.get("estado") ?? "";
  return {
    texto: q.get("texto") ?? "", motivoId: q.get("motivoId") ?? "", responsableId: q.get("responsableId") ?? "", desde: q.get("desde") ?? "", hasta: q.get("hasta") ?? "",
    pendientes: q.get("pendientes") === "true", vencidas: q.get("vencidas") === "true", estado: estado in ESTADOS_RECLAMACION ? (estado as EstadoReclamacion) : "",
  };
};

/** GET /reclamaciones-venta/opciones */
export interface OpcionesReclamacion { diasParaContestar: number; responsables: { id: string; nombre: string }[] }
export function useOpcionesReclamacion(): OpcionesReclamacion | null {
  const [opciones, setOpciones] = useState<OpcionesReclamacion | null>(null);
  const leer = useCallback(() => void api.get<OpcionesReclamacion>("/reclamaciones-venta/opciones")
    .then((x) => setOpciones({ diasParaContestar: x?.diasParaContestar ?? 0, responsables: x?.responsables ?? [] })).catch(() => setOpciones({ diasParaContestar: 0, responsables: [] })), []);
  useEffect(leer, [leer]);
  return opciones;
}

// ---------------------------------------------------------------------------- Lo que se puede reclamar

/** Una línea de un albarán, de una factura o de un ticket. */
export interface LineaReclamable {
  albaranId: string | null;
  lineaAlbaranId: string | null;
  facturaId: string | null;
  lineaFacturaId: string | null;
  numero: string;
  esTicket: boolean;
  fecha: string;
  productoId: string | null;
  descripcion: string;
  referenciaCliente: string | null;
  mercancia: boolean;
  cantidad: number;
  /** Null: se entregó sin precio. */
  precioUnitario: number | null;
  porcentajeDescuento: number;
  /** Lo que costó la línea, sin impuestos. */
  base: number;
  divisa: string;
  facturas: string[];
  facturarANombre: string | null;
  /** Las que ya hizo por ella. */
  reclamaciones: DocumentoVinculado[];
}
export interface LoReclamable { clienteId: string | null; clienteNombre: string; lineas: LineaReclamable[]; hayMas: boolean }

/** Lo que se puede reclamar de unos documentos o de un cliente, con lo que coincide con lo que se busca. */
export function useReclamable(fuentes: FuenteDevolvible[], texto: string) {
  const [leido, setLeido] = useState<LoReclamable | null>(null);
  const [error, setError] = useState("");
  const rutas = fuentes.map((f) => `/reclamaciones-venta/reclamable?${f.que}=${f.id}${f.que === "clienteId" && texto.trim() ? `&texto=${encodeURIComponent(texto.trim())}` : ""}`).join(" ");
  useEffect(() => {
    if (!rutas) { setLeido(null); return; }
    let vigente = true;
    const espera = setTimeout(() => {
      Promise.all(rutas.split(" ").map((r) => api.get<LoReclamable>(r)))
        .then((todo) => {
          if (!vigente) return;
          const lineas = new Map(todo.flatMap((t) => (t.lineas ?? []).map((l) => [claveDevolvible(l), l] as const)));
          setLeido({ clienteId: todo.find((t) => t.clienteId)?.clienteId ?? null, clienteNombre: todo[0].clienteNombre, lineas: [...lineas.values()], hayMas: todo.some((t) => t.hayMas) });
          setError("");
        })
        .catch((e: Error) => vigente && setError(e.message));
    }, texto ? 250 : 0);
    return () => { vigente = false; clearTimeout(espera); };
  }, [rutas, texto]);
  return { leido, error };
}

// ---------------------------------------------------------------------------- Lo que se escribe

/** Lo que reclama de una línea. */
export interface LineaReclamada {
  origen: LineaReclamable;
  cantidad: string;
  /** Null: lo que valen esas unidades. */
  importe: string | null;
  lote: string;
  /** Vacío: el de toda la reclamación. */
  motivoId: string;
}
export const lineaReclamada = (origen: LineaReclamable, resto: Partial<LineaReclamada> = {}): LineaReclamada => ({ origen, cantidad: "", importe: null, lote: "", motivoId: "", ...resto });
export const cuantoReclama = (l: Pick<LineaReclamada, "cantidad">) => Number(l.cantidad) || 0;
/** Lo que valen esas unidades: la línea entera, lo que costó. */
export const valeDe = (l: { base: number; cantidad: number }, unidades: number) => (l.cantidad ? redondear((l.base * Math.min(unidades, l.cantidad)) / l.cantidad) : 0);
export const importeDe = (l: LineaReclamada) => (l.importe === null ? valeDe(l.origen, cuantoReclama(l)) : Number(l.importe) || 0);

export interface FormularioReclamacion {
  motivoId: string;
  descripcion: string;
  fecha: string;
  /** Vacío: sin plazo. */
  contestarAntesDe: string;
  canal: CanalReclamacion;
  contacto: string;
  referencia: string;
  /** Vacío: nadie. */
  responsableId: string;
  notasInternas: string;
  serie: string;
  lineas: LineaReclamada[];
}
export const formularioReclamacion = (): FormularioReclamacion => ({
  motivoId: "", descripcion: "", fecha: hoyIso(), contestarAntesDe: "", canal: "Telefono", contacto: "", referencia: "", responsableId: "", notasInternas: "", serie: "", lineas: [],
});
/** El último día para contestar, con los que se da la empresa. Vacío si no se da ninguno. */
export const plazoDe = (fecha: string, dias: number): string => (fecha && dias > 0 ? masDias(fecha, dias) : "");

/** Una línea que ya está en la reclamación, como la que se puede reclamar de su documento. */
const origenDe = (l: LineaReclamacion, r: Pick<ReclamacionVenta, "divisa" | "facturarANombre">): LineaReclamable => ({
  albaranId: l.albaranId, lineaAlbaranId: l.lineaAlbaranId, facturaId: l.facturaId, lineaFacturaId: l.lineaFacturaId, numero: l.albaranNumero ?? l.facturaNumero ?? "", esTicket: false, fecha: l.albaranFecha ?? l.facturaFecha ?? "",
  productoId: l.productoId, descripcion: l.descripcion, referenciaCliente: l.referenciaCliente, mercancia: l.mercancia, cantidad: l.vendida, precioUnitario: l.precioUnitario, porcentajeDescuento: l.porcentajeDescuento,
  base: l.baseVendida, divisa: r.divisa, facturas: [], facturarANombre: r.facturarANombre, reclamaciones: [],
});
export const formularioDeReclamacion = (r: ReclamacionVenta): FormularioReclamacion => ({
  motivoId: r.motivoId, descripcion: r.descripcion, fecha: r.fecha, contestarAntesDe: r.contestarAntesDe ?? "", canal: r.canal, contacto: r.contacto ?? "", referencia: r.referencia ?? "",
  responsableId: r.responsableId ?? "", notasInternas: r.notasInternas ?? "", serie: "",
  lineas: r.lineas.map((l) => {
    const origen = origenDe(l, r);
    return lineaReclamada(origen, { cantidad: String(l.cantidad), importe: l.importeReclamado === valeDe(origen, l.cantidad) ? null : String(l.importeReclamado), lote: l.lote ?? "", motivoId: l.motivoId ?? "" });
  }),
});

export const seReclama = (f: Pick<FormularioReclamacion, "lineas">) => f.lineas.filter((l) => cuantoReclama(l) > 0);
const lineas = (f: FormularioReclamacion) => seReclama(f).map((l) => ({
  cantidad: cuantoReclama(l), albaranId: l.origen.albaranId, lineaAlbaranId: l.origen.lineaAlbaranId, facturaId: l.origen.albaranId ? null : l.origen.facturaId, lineaFacturaId: l.origen.albaranId ? null : l.origen.lineaFacturaId,
  importe: l.importe === null ? null : Number(l.importe) || 0, lote: o(l.lote), motivoId: o(l.motivoId),
}));
const NADIE = "00000000-0000-0000-0000-000000000000";
const datos = (f: FormularioReclamacion) => ({
  motivoId: o(f.motivoId), descripcion: o(f.descripcion), contestarAntesDe: o(f.contestarAntesDe), sinPlazo: !f.contestarAntesDe, canal: f.canal, contacto: o(f.contacto), referencia: o(f.referencia), notasInternas: o(f.notasInternas),
});
/** El cuerpo de POST /reclamaciones-venta. Sin decir el plazo, se le pone el de la empresa. */
export const cuerpoReclamacionNueva = (f: FormularioReclamacion, clienteId: string | null, conPlazo: boolean) => ({
  ...datos(f), ...(conPlazo ? {} : { contestarAntesDe: null, sinPlazo: false }), clienteId, fecha: o(f.fecha), responsableId: o(f.responsableId), serie: o(f.serie), lineas: lineas(f),
});
/** El de PUT /reclamaciones-venta/{id}. Lo que reclama solo se cambia mientras no se le ha contestado. */
export const cuerpoReclamacion = (f: FormularioReclamacion, abierta: boolean) => ({ ...datos(f), responsableId: f.responsableId || NADIE, lineas: abierta ? lineas(f) : null });

/** Lo que falta para apuntarla; null si nada. */
export function faltaEnReclamacion(f: FormularioReclamacion): string | null {
  if (!f.motivoId) return "Indica el motivo de la reclamación.";
  if (!f.descripcion.trim()) return "Indica la reclamación del cliente.";
  const deMas = seReclama(f).find((l) => cuantoReclama(l) > l.origen.cantidad);
  if (deMas) return `La cantidad de «${deMas.origen.descripcion}» del ${deMas.origen.numero} supera la entregada.`;
  const caro = seReclama(f).find((l) => importeDe(l) > l.origen.base);
  if (caro) return `«${caro.origen.descripcion}»: el importe reclamado supera su valor.`;
  return null;
}
export const totalReclamado = (suyas: LineaReclamada[]) => redondear(suyas.reduce((t, l) => t + importeDe(l), 0));

/** Los motivos que se pueden elegir: los que valen para reclamar, y los que ya tuviera. */
export const motivosParaReclamar = (motivos: MotivoIncidencia[], suyos: string[]) => motivos.filter((m) => (m.activo && m.paraReclamaciones) || suyos.includes(m.id));

export const rutaReclamar = (que: "cliente" | "albaran" | "factura", id: string) => `/reclamaciones/nuevo?${que}=${id}`;

// ---------------------------------------------------------------------------- La respuesta

export interface DecisionDeLinea { compensacion: Compensacion; cantidad: string; importe: string }
/** Lo que se propone reconocer de una línea: lo que dice su motivo, por todo lo que reclama. */
export function decisionPropuesta(l: LineaReclamacion, motivo: Pick<MotivoIncidencia, "compensacion"> | undefined, conCliente: boolean): DecisionDeLinea {
  const suya = motivo?.compensacion ?? "Nada";
  const compensacion = porUnidades(suya) && (!l.mercancia || (suya === "Reposicion" && !conCliente)) ? "Abono" : suya;
  return { compensacion: compensacion === "Abono" && l.precioUnitario === null ? "Nada" : compensacion, cantidad: String(l.cantidad), importe: l.importeReclamado ? String(l.importeReclamado) : "" };
}
/** Las formas de compensar una línea: lo que no es mercancía no se repone ni se devuelve, y a quien no es cliente no se le manda nada. */
export const compensacionesDe = (l: LineaReclamacion, conCliente: boolean) =>
  COMPENSACIONES.filter((c) => (c.valor === "Abono" ? l.precioUnitario !== null : !porUnidades(c.valor) || (l.mercancia && (c.valor !== "Reposicion" || conCliente))));
/** El cuerpo de POST /reclamaciones-venta/{id}/resolver. */
export const cuerpoRespuesta = (acepta: boolean, respuesta: string, decisiones: Record<string, DecisionDeLinea>) => ({
  acepta, respuesta: respuesta.trim(),
  lineas: acepta ? Object.entries(decisiones).map(([lineaId, d]) => ({ lineaId, compensacion: d.compensacion, cantidad: porUnidades(d.compensacion) ? Number(d.cantidad) || 0 : 0, importe: d.compensacion === "Abono" ? Number(d.importe) || 0 : 0 })) : [],
});

// ---------------------------------------------------------------------------- La compensación

/** Lo que falta por hacer, según cómo se decidió. */
export const pendientesDe = (r: Pick<ReclamacionVenta, "lineas" | "estado">, como: Compensacion) =>
  r.estado !== "PorCompensar" ? [] : r.lineas.filter((l) => l.compensacion === como && (porUnidades(como) ? l.cantidadPendiente > 0 : l.importePendiente > 0));

/** POST /reclamaciones-venta/{id}/abonar/prever */
export interface AbonoReclamacionPrevisto {
  rectificativas: { facturas: string[]; prevista: RectificativaPrevista }[];
  /** Lo que aún no se ha facturado. */
  enAlbaranes: { albaranId: string; numero: string; importe: number }[];
}
/** POST /reclamaciones-venta/{id}/abonar y /reponer */
export interface ReclamacionCompensada { reclamacion: ReclamacionVenta; hechas: CompensacionHecha[]; error: string | null }

export interface FormularioAbonoReclamacion { fecha: string; causa: CausaRectificacion; motivo: string; serie: string; /** Por línea; sin decir, todo lo que falta. */ importes: Record<string, string> }
export const formularioAbonoReclamacion = (): FormularioAbonoReclamacion => ({ fecha: hoyIso(), causa: "CambioDePrecio", motivo: "", serie: "", importes: {} });
export const cuerpoAbonoReclamacion = (f: FormularioAbonoReclamacion, r: ReclamacionVenta) => ({
  lineas: pendientesDe(r, "Abono").map((l) => ({ lineaId: l.id, importe: f.importes[l.id] === undefined ? l.importePendiente : Number(f.importes[l.id]) || 0 })).filter((l) => l.importe > 0),
  fechaEmision: o(f.fecha), causa: f.causa, serie: o(f.serie), motivo: o(f.motivo),
});

export interface FormularioReposicion { fecha: string; almacenId: string; transportistaId: string; observaciones: string; soloSiHay: boolean; cantidades: Record<string, string>; lotes: Record<string, string> }
export const formularioReposicion = (): FormularioReposicion => ({ fecha: hoyIso(), almacenId: "", transportistaId: "", observaciones: "", soloSiHay: false, cantidades: {}, lotes: {} });
export const cuerpoReposicion = (f: FormularioReposicion, r: ReclamacionVenta) => ({
  lineas: pendientesDe(r, "Reposicion").map((l) => ({ lineaId: l.id, cantidad: f.cantidades[l.id] === undefined ? l.cantidadPendiente : Number(f.cantidades[l.id]) || 0, lote: o(f.lotes[l.id] ?? "") })).filter((l) => l.cantidad > 0),
  fecha: o(f.fecha), almacenId: o(f.almacenId), transportistaId: o(f.transportistaId), observaciones: o(f.observaciones), soloSiHay: f.soloSiHay,
});

/** Lo que falta por quitarle de lo que paga, para hacer su devolución. */
export const documentosPorQuitar = (r: ReclamacionVenta): FuenteDevolvible[] =>
  [...new Map(pendientesDe(r, "Devolucion").map((l): [string, FuenteDevolvible] => [documentoDe(l), { que: l.albaranId ? "albaranId" : "facturaId", id: documentoDe(l) }])).values()];
/** Las partes de la devolución que la compensa: de cada línea, lo que falta, sin pasar de lo que aún puede devolver. Lo que no le llegó no entra en el almacén. */
export function partesDeReclamacion(r: ReclamacionVenta, devolvibles: LineaDevolvible[]): ParteDevuelta[] {
  return pendientesDe(r, "Devolucion").flatMap((l) => {
    const origen = devolvibles.find((d) => claveDevolvible(d) === claveDevolvible(l) || (!!l.lineaFacturaId && d.lineaFacturaId === l.lineaFacturaId));
    return origen ? [parteNueva(origen, { cantidad: String(Math.min(l.cantidadPendiente, origen.devolvible)), lote: l.lote ?? "", destino: r.esFalta ? "NoVuelve" : "", motivoId: l.motivoId ?? "" })] : [];
  });
}

// ---------------------------------------------------------------------------- Fotos y documentos

export const TIPOS_ADJUNTO = "image/jpeg,image/png,image/webp,application/pdf";
const MAXIMO = 5 * 1024 * 1024;
/** Una foto del móvil pesa más de lo que hace falta para verla o imprimirla. */
const LADO_MAXIMO = 2000;
const ENCOGER_DESDE = 1024 * 1024;

const enBase64 = (contenido: Blob) => new Promise<string>((resolver, rechazar) => {
  const lector = new FileReader();
  lector.onload = () => resolver(String(lector.result));
  lector.onerror = () => rechazar(new Error("No se pudo leer el fichero."));
  lector.readAsDataURL(contenido);
});
async function encoger(foto: File): Promise<Blob> {
  if (!foto.type.startsWith("image/") || foto.size <= ENCOGER_DESDE || typeof createImageBitmap === "undefined") return foto;
  try {
    const imagen = await createImageBitmap(foto);
    const escala = Math.min(1, LADO_MAXIMO / Math.max(imagen.width, imagen.height));
    const lienzo = document.createElement("canvas");
    [lienzo.width, lienzo.height] = [Math.round(imagen.width * escala), Math.round(imagen.height * escala)];
    lienzo.getContext("2d")?.drawImage(imagen, 0, 0, lienzo.width, lienzo.height);
    const menor = await new Promise<Blob | null>((listo) => lienzo.toBlob(listo, "image/jpeg", 0.85));
    return menor && menor.size < foto.size ? menor : foto;
  } catch {
    return foto;
  }
}
/** El cuerpo de POST /reclamaciones-venta/{id}/adjuntos. Las fotos grandes se encogen antes. */
export async function cuerpoAdjunto(fichero: File): Promise<{ nombre: string; contenido: string }> {
  if (!TIPOS_ADJUNTO.split(",").includes(fichero.type)) throw new Error(`«${fichero.name}» no es una foto ni un PDF.`);
  const contenido = await encoger(fichero);
  if (contenido.size > MAXIMO) throw new Error(`«${fichero.name}» ocupa más de 5 MB.`);
  return { nombre: fichero.name, contenido: await enBase64(contenido) };
}

// ---------------------------------------------------------------------------- El resumen

export type AgrupacionReclamaciones = "Motivo" | "Cliente" | "Articulo" | "Responsable" | "Mes";
export const AGRUPACIONES: { valor: AgrupacionReclamaciones; nombre: string }[] = [
  { valor: "Motivo", nombre: "Motivo" }, { valor: "Cliente", nombre: "Cliente" }, { valor: "Articulo", nombre: "Artículo" }, { valor: "Responsable", nombre: "Responsable" }, { valor: "Mes", nombre: "Mes" },
];
export interface GrupoReclamaciones { id: string | null; nombre: string; total: number; sinContestar: number; aceptadas: number; rechazadas: number; reclamado: number; reconocido: number; diasMedios: number | null }
/** GET /reclamaciones-venta/resumen */
export interface ResumenDeReclamaciones { grupos: GrupoReclamaciones[]; total: GrupoReclamaciones }
