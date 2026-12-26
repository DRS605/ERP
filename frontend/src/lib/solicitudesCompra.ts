// Solicitudes de compra: qué necesita cada uno, su aprobación y los pedidos en los que está.
import { useEffect, useState } from "react";
import type { Articulo } from "./articulos";
import { NINGUNO } from "./cabeceraVenta";
import { api } from "./cliente";
import { conArticulo, faltaEnCompra, lineaVacia, precioTexto, type LineaEscrita, type LineaForm, type PropuestaCompra } from "./pedidosCompra";
import { redondear } from "./redondeo";
import { sesion } from "./sesion";
import type { Opcion, Proveedor } from "./tipos";

export type SituacionSolicitud = "Borrador" | "PendienteAprobacion" | "PorPedir" | "PedidaParcial" | "Pedida" | "Cerrada" | "Rechazada" | "Anulada";
export const SITUACIONES_SOLICITUD: Record<SituacionSolicitud, { nombre: string; clase: string }> = {
  Borrador: { nombre: "Borrador", clase: "" }, PendienteAprobacion: { nombre: "Pendiente de aprobación", clase: "warn" }, PorPedir: { nombre: "Por pedir", clase: "info" },
  PedidaParcial: { nombre: "Pedida en parte", clase: "info" }, Pedida: { nombre: "Pedida", clase: "ok" }, Cerrada: { nombre: "Cerrada", clase: "" },
  Rechazada: { nombre: "Rechazada", clase: "err" }, Anulada: { nombre: "Anulada", clase: "" },
};

/** Un pedido en el que está una línea. Las cantidades, en la unidad de la solicitud. */
export interface PedidoDeSolicitud { id: string; numero: string; situacion: string; proveedor: string; cantidad: number; recibida: number; prevista: string | null }
export interface LineaSolicitud {
  id: string; descripcion: string; cantidad: number; productoId: string | null; unidad: string | null; factorUnidad: number; precioEstimado: number | null; importe: number;
  proveedorId: string | null; proveedorTexto: string | null; fechaNecesaria: string | null;
  pedida: number; cerrada: number; motivoCerrada: string | null; pendiente: number; pedidos: PedidoDeSolicitud[];
  /** Las que siguen abiertas. */
  peticionesOferta?: { id: string; numeroCompleto: string; fecha: string }[];
}
export interface SolicitudCompra {
  id: string; numero: string; serie: string; fecha: string; estado: string; situacion: SituacionSolicitud; solicitanteId: string | null; solicitante: string; fechaNecesaria: string | null; urgente: boolean;
  centroCosteId: string | null; centroCoste: string | null; almacenId: string | null; almacenNombre: string | null; justificacion: string | null; notas: string | null; creadoEn: string;
  decididaPor: string | null; decididaEn: string | null; motivoDecision: string | null; total: number; lineas: LineaSolicitud[];
}
export interface ResumenSolicitud {
  id: string; numero: string; fecha: string; situacion: SituacionSolicitud; solicitante: string; fechaNecesaria: string | null; urgente: boolean; centroCosteId: string | null; centroCoste: string | null;
  almacenNombre: string | null; justificacion: string | null; lineas: number; texto: string; total: number; pedidos: string[];
}
export interface ListaSolicitudes { solicitudes: ResumenSolicitud[]; hayMas: boolean }

/** Una línea aprobada que falta por pedir (GET /compras/solicitudes/por-pedir). */
export interface LineaPorPedir {
  lineaId: string; solicitudId: string; solicitud: string; fecha: string; solicitante: string; urgente: boolean; centroCosteId: string | null; centroCoste: string | null; almacenNombre: string | null;
  productoId: string | null; descripcion: string; unidad: string | null; cantidad: number; pendiente: number; precioEstimado: number | null; proveedorId: string | null; proveedorTexto: string | null; fechaNecesaria: string | null;
  /** En las que ya se ha pedido precio y siguen abiertas. */
  peticionesOferta?: { id: string; numeroCompleto: string; fecha: string }[];
}
/** Un pedido hecho con lo solicitado, o por qué no se ha podido hacer. */
export interface PedidoHecho { proveedor: string; pedidoId: string | null; numero: string | null; situacion: string | null; total: number | null; divisa: string | null; error: string | null }

// ---------------------------------------------------------------------------- La lista

/** situacion: una de ellas, o «Pendientes» para las que están sin acabar. */
export interface FiltrosSolicitudes { texto: string; situacion: string; centroCosteId: string; desde: string; hasta: string; urgentes: string; mias: string }
export const filtrosDeSolicitudes = (q: URLSearchParams): FiltrosSolicitudes => ({
  texto: q.get("texto") ?? "", situacion: q.get("situacion") ?? "", centroCosteId: q.get("centroCosteId") ?? "", desde: q.get("desde") ?? "", hasta: q.get("hasta") ?? "",
  urgentes: q.get("urgentes") === "true" ? "true" : "", mias: q.get("mias") === "true" ? "true" : "",
});
export const filtrosSolicitudesApi = ({ situacion, ...resto }: FiltrosSolicitudes) => ({ ...resto, ...(situacion === "Pendientes" ? { pendientes: "true" } : { situacion }) });

/** Quien tiene acceso a las compras ve las de todos; quien solo solicita, las suyas. */
export const veTodas = () => sesion.tienePermiso("compra.leer");
export const gestionaCompras = () => sesion.tienePermiso("compra.gestionar");
export const puedeSolicitar = () => gestionaCompras() || sesion.tienePermiso("compra.solicitar");

export interface OpcionConCodigo extends Opcion { codigo: string }
/** Los centros de coste y los almacenes que admite una solicitud, para quien no tiene acceso a esos maestros. */
export function useOpcionesDeSolicitud(activo: boolean) {
  const [opciones, setOpciones] = useState<{ centros: OpcionConCodigo[]; almacenes: OpcionConCodigo[] }>({ centros: [], almacenes: [] });
  useEffect(() => {
    if (!activo) return;
    let vigente = true;
    api.get<{ centros: OpcionConCodigo[]; almacenes: OpcionConCodigo[] }>("/compras/solicitudes/opciones")
      .then((o) => { if (vigente) setOpciones({ centros: o?.centros ?? [], almacenes: o?.almacenes ?? [] }); }).catch(() => undefined);
    return () => { vigente = false; };
  }, [activo]);
  return opciones;
}

// ---------------------------------------------------------------------------- Lo que se escribe

/** Una línea que se está escribiendo. Su precio es el neto que se calcula que costará, en euros. */
export interface LineaSolicitudEscrita extends LineaEscrita {
  /** La guardada que se cambia. */
  id?: string;
  proveedorId: string; proveedorTexto: string;
  /** El usuario ha cambiado el proveedor que se proponía. */
  proveedorAMano?: boolean;
  fechaNecesaria: string;
  /** De una petición de oferta: lo que ha de cumplir y la línea solicitada para la que se pide. */
  especificaciones?: string;
  lineaSolicitudId?: string;
  solicitud?: { id: string; numero: string };
}
export interface FormularioSolicitud { fecha: string; fechaNecesaria: string; urgente: boolean; centroCosteId: string; almacenId: string; justificacion: string; notas: string; lineas: LineaSolicitudEscrita[] }

export const lineaSolicitudVacia = (): LineaSolicitudEscrita => ({ ...lineaVacia(), proveedorId: "", proveedorTexto: "", fechaNecesaria: "" });
export const solicitudVacia = (hoy: string): FormularioSolicitud => ({ fecha: hoy, fechaNecesaria: "", urgente: false, centroCosteId: "", almacenId: "", justificacion: "", notas: "", lineas: [] });

const lineaDe = (l: LineaSolicitud): LineaSolicitudEscrita => ({
  ...lineaSolicitudVacia(), id: l.id, clave: l.id, productoId: l.productoId ?? "", descripcion: l.descripcion, cantidad: String(l.cantidad), unidad: l.unidad ?? "",
  precioUnitario: l.precioEstimado === null ? "" : precioTexto(l.precioEstimado), aMano: { precio: l.precioEstimado !== null, unidad: true },
  proveedorId: l.proveedorId ?? "", proveedorTexto: l.proveedorTexto ?? "", proveedorAMano: true, fechaNecesaria: l.fechaNecesaria ?? "",
});
export const formularioDeSolicitud = (s: SolicitudCompra): FormularioSolicitud => ({
  fecha: s.fecha, fechaNecesaria: s.fechaNecesaria ?? "", urgente: s.urgente, centroCosteId: s.centroCosteId ?? "", almacenId: s.almacenId ?? "", justificacion: s.justificacion ?? "", notas: s.notas ?? "", lineas: s.lineas.map(lineaDe),
});
/** Una nueva con lo mismo que otra: con precios actuales y sin sus fechas. */
export const copiaDeSolicitud = (s: SolicitudCompra, hoy: string): FormularioSolicitud => ({
  ...formularioDeSolicitud(s), fecha: hoy, fechaNecesaria: "", urgente: false, notas: "",
  lineas: s.lineas.map((l) => ({ ...lineaDe(l), id: undefined, clave: lineaVacia().clave, fechaNecesaria: "", aMano: { unidad: true, precio: !l.productoId && l.precioEstimado !== null } })),
});

/** Al elegir un artículo llega con su unidad de compra y el precio de su ficha, hasta que se sepa el del proveedor. */
export const conArticuloSolicitado = (a: Articulo): LineaSolicitudEscrita => conArticulo(lineaSolicitudVacia(), a);
/** Pone el precio neto del proveedor, si no se ha escrito otro. */
export const conPrecioPropuesto = (l: LineaSolicitudEscrita, p: PropuestaCompra | null): LineaSolicitudEscrita =>
  p ? { ...l, propuesta: p, leyendo: false, unidad: l.aMano.unidad ? l.unidad : p.unidad, ...(l.aMano.precio ? {} : { precioUnitario: p.precioNeto > 0 ? precioTexto(p.precioNeto) : "" }) } : { ...l, propuesta: null, leyendo: false };

export const importeSolicitado = (l: Pick<LineaSolicitudEscrita, "cantidad" | "precioUnitario">) => redondear((Number(l.cantidad) || 0) * (Number(l.precioUnitario) || 0));
export const totalSolicitado = (lineas: LineaSolicitudEscrita[]) => redondear(lineas.reduce((t, l) => t + importeSolicitado(l), 0));
export const faltaEnSolicitud = (f: FormularioSolicitud) => faltaEnCompra(f.lineas, "La solicitud");

/** Lo que se envía. Sin precio, lo pone el servidor con las condiciones del proveedor. */
export const cuerpoSolicitud = (f: FormularioSolicitud) => ({
  fecha: f.fecha || null, fechaNecesaria: f.fechaNecesaria || null, urgente: f.urgente, centroCosteId: f.centroCosteId || null, almacenId: f.almacenId || null, justificacion: f.justificacion.trim() || null, notas: f.notas.trim() || null,
  lineas: f.lineas.map((l) => ({
    ...(l.id && { id: l.id }), productoId: l.productoId || null, descripcion: l.descripcion.trim(), cantidad: Number(l.cantidad) || 0, unidad: (l.leyendo && !l.aMano.unidad ? null : l.unidad) || null,
    precioEstimado: l.precioUnitario.trim() === "" || (l.leyendo && !l.aMano.precio) ? null : Number(l.precioUnitario) || 0,
    // Quitado a propósito no es lo mismo que sin decir: sin decir se pone el habitual del artículo.
    proveedorId: l.proveedorId || (l.proveedorAMano && l.productoId && !l.proveedorTexto.trim() ? NINGUNO : null), proveedorTexto: l.proveedorId ? null : l.proveedorTexto.trim() || null,
    fechaNecesaria: l.fechaNecesaria || null,
  })),
});

/** Cómo ha quedado después de enviarla. */
export const resultadoDeEnviar = (s: SolicitudCompra) =>
  s.situacion === "PendienteAprobacion" ? `Solicitud ${s.numero} enviada, pendiente de aprobación.` : s.situacion === "Borrador" ? `Solicitud ${s.numero} guardada en borrador.` : `Solicitud ${s.numero} aprobada.`;

/** Un pedido nuevo con lo que falta por pedir de una solicitud. Con el proveedor, si todas sus líneas sugieren el mismo. */
export function pedidoDeSolicitud(s: SolicitudCompra, hoy: string) {
  const suyas = s.lineas.filter((l) => l.pendiente > 0);
  const vigente = (f: string | null) => (f && f >= hoy ? f : "");
  const proveedores = [...new Map(suyas.filter((l) => l.proveedorTexto).map((l) => [l.proveedorId ?? l.proveedorTexto, l])).values()];
  const uno = proveedores.length === 1 ? proveedores[0] : null;
  return {
    cabecera: { ...(s.almacenId && { almacenId: s.almacenId }), ...(s.centroCosteId && { centroCosteId: s.centroCosteId }), ...(vigente(s.fechaNecesaria) && { fechaPrevista: vigente(s.fechaNecesaria) }) },
    lineas: suyas.map((l): LineaForm => ({
      ...lineaVacia(), lineaSolicitudId: l.id, productoId: l.productoId ?? "", descripcion: l.descripcion, cantidad: String(l.pendiente), unidad: l.unidad ?? "",
      // Con artículo, el precio es el del proveedor; sin él, el que se calculó.
      precioUnitario: l.productoId || l.precioEstimado === null ? "" : precioTexto(l.precioEstimado), aMano: { unidad: true, precio: !l.productoId && l.precioEstimado !== null },
      fechaPrevista: l.fechaNecesaria && l.fechaNecesaria !== s.fechaNecesaria ? vigente(l.fechaNecesaria) : "",
    })),
    proveedorId: uno?.proveedorId ?? null, proveedorTexto: uno?.proveedorTexto ?? null,
  };
}

// ---------------------------------------------------------------------------- El proveedor escrito

/** Los proveedores cuyo nombre coincide con lo escrito. Vacío para quien no puede consultarlos. */
export function useProveedoresEscritos(texto: string, activo: boolean): Proveedor[] {
  const [encontrados, setEncontrados] = useState<Proveedor[]>([]);
  const q = texto.trim();
  useEffect(() => {
    if (!activo || q.length < 2 || !veTodas()) { setEncontrados([]); return; }
    let vigente = true;
    const espera = setTimeout(() => {
      api.get<{ elementos: Proveedor[] }>(`/proveedores/buscar?texto=${encodeURIComponent(q)}&tamanoPagina=12`).then((p) => vigente && setEncontrados(p?.elementos ?? [])).catch(() => undefined);
    }, 200);
    return () => { vigente = false; clearTimeout(espera); };
  }, [q, activo]);
  return encontrados;
}

// ---------------------------------------------------------------------------- Los pedidos

/** Cómo se pide una línea: cuánto y a quién. Sin tocar, lo pendiente al proveedor sugerido. */
export interface EleccionPedido { cantidad: string; proveedorId: string; proveedorTexto: string }
export const eleccionDe = (l: LineaPorPedir): EleccionPedido => ({ cantidad: String(l.pendiente), proveedorId: l.proveedorId ?? "", proveedorTexto: l.proveedorTexto ?? "" });

/** Cuántos pedidos salen: uno por proveedor y centro de coste. */
export const pedidosQueSalen = (lineas: { linea: LineaPorPedir; eleccion: EleccionPedido }[]) =>
  new Set(lineas.map(({ linea, eleccion: e }) => `${e.proveedorId || e.proveedorTexto.trim().toUpperCase()}|${linea.centroCosteId ?? ""}`)).size;

export function faltaParaPedir(lineas: { linea: LineaPorPedir; eleccion: EleccionPedido }[]): string {
  const sin = lineas.find(({ eleccion: e }) => !e.proveedorId && !e.proveedorTexto.trim());
  if (sin) return `Indica el proveedor de «${sin.linea.descripcion}».`;
  const cero = lineas.find(({ eleccion: e }) => !(Number(e.cantidad) > 0));
  return cero ? `Indica la cantidad de «${cero.linea.descripcion}».` : "";
}
export const cuerpoPedidos = (lineas: { linea: LineaPorPedir; eleccion: EleccionPedido }[], confirmar: boolean) => ({
  confirmar, lineas: lineas.map(({ linea, eleccion: e }) => ({ lineaId: linea.lineaId, cantidad: Number(e.cantidad), proveedorId: e.proveedorId || null, proveedorTexto: e.proveedorId ? null : e.proveedorTexto.trim() })),
});
