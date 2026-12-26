import { useCallback, useEffect, useState } from "react";
import { api } from "./cliente";
import type { FacturaNuevaPrevista } from "./facturaNueva";

/** Los documentos que se pueden sujetar a aprobación, como los llama el servidor. */
export type TipoAprobacion = "Factura" | "Gasto" | "Pedido" | "SolicitudCompra" | "RemesaPago";
export const TIPOS_APROBACION: { valor: TipoAprobacion; nombre: string }[] = [
  { valor: "Factura", nombre: "Factura de venta" }, { valor: "Gasto", nombre: "Factura de compra" }, { valor: "Pedido", nombre: "Pedido de compra" }, { valor: "SolicitudCompra", nombre: "Solicitud de compra" },
  { valor: "RemesaPago", nombre: "Remesa de pagos" },
];

export type EstadoSolicitudAprobacion = "Pendiente" | "Aprobada" | "Rechazada" | "Anulada";
export const ESTADOS_APROBACION: Record<EstadoSolicitudAprobacion, { nombre: string; clase: string }> = {
  Pendiente: { nombre: "Pendiente", clase: "warn" }, Aprobada: { nombre: "Aprobada", clase: "ok" }, Rechazada: { nombre: "Rechazada", clase: "err" }, Anulada: { nombre: "Anulada", clase: "" },
};

export type EstadoPaso = "Aprobado" | "Rechazado" | "Pendiente" | "EnEspera" | "SinFirmar";
export const ESTADOS_PASO: Record<EstadoPaso, { nombre: string; clase: string }> = {
  Aprobado: { nombre: "Aprobado", clase: "ok" }, Rechazado: { nombre: "Rechazado", clase: "err" }, Pendiente: { nombre: "Pendiente", clase: "warn" },
  EnEspera: { nombre: "En espera", clase: "" }, SinFirmar: { nombre: "Sin firmar", clase: "" },
};

/** Una firma de la solicitud. */
export interface PasoAprobacion {
  nivel: number; nombre: string | null; estado: EstadoPaso;
  /** Los que la pueden dar. Vacío: cualquier usuario con permiso. */
  aprobadores: string[];
  firma: string | null; enNombreDe: string | null; en: string | null; comentario: string | null;
}

export interface SolicitudAprobacion {
  id: string; tipoDocumento: string; tipoNombre: string; documentoId: string; referencia: string; importe: number; solicitanteUsuarioId: string; solicitanteNombre: string | null;
  estado: EstadoSolicitudAprobacion; motivo: string | null; creadoEn: string; resueltaEn: string | null; centroCosteId: string | null; centroCoste: string | null; pasos: PasoAprobacion[]; puedoResolver: boolean;
  /** Por qué el documento no ha podido seguir adelante después de aprobarlo. */
  incidencia: string | null;
}

/** Una factura de venta retenida hasta que se apruebe. */
export interface FacturaPorAprobar {
  id: string; clienteId: string; cliente: string; importe: number; estado: "Pendiente" | "Emitida" | "Descartada"; facturaId: string | null; fechaEmision: string | null;
  referencia: string | null; observaciones: string | null; notasInternas: string | null; divisa: string;
  lineas: { descripcion: string; cantidad: number; precioUnitario: number; porcentajeDescuento: number; importe: number; codigoIva: string | null }[];
  prevista: FacturaNuevaPrevista | null; impedimento: string | null;
}

export interface NivelAprobacion { desde: number; nombre: string | null; aprobadores: string[] }
export interface ReglaAprobacion { id: string; tipoDocumento: string; tipoNombre: string; umbralImporte: number; activa: boolean; centroCosteId: string | null; centroCoste: string | null; niveles: NivelAprobacion[] }
export interface Aprobador { id: string; nombre: string }
export interface Sustitucion { id: string; usuarioId: string; usuario: string; sustitutoId: string; sustituto: string; desde: string; hasta: string; vigente: boolean }

export type VistaAprobaciones = "firmar" | "todas" | "mias";
export interface FiltrosAprobaciones { vista: VistaAprobaciones; estado: string; tipo: string; texto: string; desde: string; hasta: string }

/** Cómo se llama un nivel: por su nombre o por su número. */
export const nombreDePaso = (p: { nivel: number; nombre: string | null }) => p.nombre || `Nivel ${p.nivel}`;
export const pasoPendiente = (s: SolicitudAprobacion) => s.pasos.find((p) => p.estado === "Pendiente");
export const CUALQUIERA = "Cualquier usuario con permiso";
export const quienesFirman = (p: PasoAprobacion) => (p.aprobadores.length > 0 ? p.aprobadores.join(", ") : CUALQUIERA);

/** La ficha del documento. Una factura de venta no existe hasta que se aprueba. */
const RUTAS: Partial<Record<string, string>> = { Pedido: "/pedidos-compra", Gasto: "/facturas-compra", SolicitudCompra: "/solicitudes-compra", RemesaPago: "/remesas-pago" };
export const rutaDelDocumento = (s: Pick<SolicitudAprobacion, "tipoDocumento" | "documentoId">): string | null => (RUTAS[s.tipoDocumento] ? `${RUTAS[s.tipoDocumento]}/${s.documentoId}` : null);
/** Qué importe se compara con los límites: el de las facturas, con impuestos; el de lo que aún se va a comprar, sin ellos. */
export const importeQueSeFirma = (tipo: string) => (tipo === "Pedido" ? "Base imponible" : tipo === "SolicitudCompra" ? "Total estimado" : "Total");

/** Las solicitudes de un documento, de la más antigua a la más reciente. */
export function useAprobaciones(tipo: TipoAprobacion, id: string, version: unknown): SolicitudAprobacion[] {
  const [solicitudes, setSolicitudes] = useState<SolicitudAprobacion[]>([]);
  useEffect(() => {
    let vigente = true;
    api.get<SolicitudAprobacion[]>(`/aprobaciones/documento?tipo=${tipo}&id=${id}`).then((l) => vigente && setSolicitudes(Array.isArray(l) ? l : [])).catch(() => vigente && setSolicitudes([]));
    return () => { vigente = false; };
  }, [tipo, id, version]);
  return solicitudes;
}

/** Los usuarios que pueden aprobar documentos. */
export function useAprobadores(activo: boolean): Aprobador[] {
  const [aprobadores, setAprobadores] = useState<Aprobador[]>([]);
  useEffect(() => {
    if (!activo) return;
    let vigente = true;
    api.get<Aprobador[]>("/aprobaciones/aprobadores").then((l) => vigente && setAprobadores(Array.isArray(l) ? l : [])).catch(() => undefined);
    return () => { vigente = false; };
  }, [activo]);
  return aprobadores;
}

/** Aprueba o rechaza. Devuelve cómo ha quedado la solicitud. */
export function useResolucion() {
  const aprobar = useCallback((id: string, comentario = "") => api.post<SolicitudAprobacion>(`/aprobaciones/solicitudes/${id}/aprobar`, { comentario: comentario.trim() || null }), []);
  const rechazar = useCallback((id: string, motivo: string) => api.post<SolicitudAprobacion>(`/aprobaciones/solicitudes/${id}/rechazar`, { motivo }), []);
  return { aprobar, rechazar };
}

/** El mensaje después de aprobar: si faltan firmas, de quién es la siguiente. */
export function resultadoDeAprobar(s: SolicitudAprobacion): string {
  const siguiente = pasoPendiente(s);
  return siguiente ? `${s.referencia}: firma registrada. Pendiente ${nombreDePaso(siguiente)}.` : `${s.referencia}: aprobada.`;
}
