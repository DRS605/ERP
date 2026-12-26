import type { LineaPorPedir, LineaSolicitud, ResumenSolicitud, SolicitudCompra } from "./solicitudesCompra";

export const lineaSolicitud = (id: string, descripcion: string, mas: Partial<LineaSolicitud> = {}): LineaSolicitud => ({
  id, descripcion, cantidad: 1, productoId: null, unidad: null, factorUnidad: 1, precioEstimado: null, importe: 0, proveedorId: null, proveedorTexto: null, fechaNecesaria: null,
  pedida: 0, cerrada: 0, motivoCerrada: null, pendiente: mas.cantidad ?? 1, pedidos: [], ...mas,
});
export const solicitudCompra = (mas: Partial<SolicitudCompra> = {}): SolicitudCompra => ({
  id: "s1", numero: "SC2026/00001", serie: "SC", fecha: "2026-12-01", estado: "Aprobada", situacion: "PorPedir", solicitanteId: "u2", solicitante: "Marta", fechaNecesaria: null, urgente: false,
  centroCosteId: null, centroCoste: null, almacenId: null, almacenNombre: null, justificacion: null, notas: null, creadoEn: "2026-12-01T10:00:00Z",
  decididaPor: null, decididaEn: null, motivoDecision: null, total: 0, lineas: [lineaSolicitud("l1", "Taladro", { cantidad: 2 })], ...mas,
});
export const enListaDeSolicitudes = (s: SolicitudCompra): ResumenSolicitud => ({
  id: s.id, numero: s.numero, fecha: s.fecha, situacion: s.situacion, solicitante: s.solicitante, fechaNecesaria: s.fechaNecesaria, urgente: s.urgente, centroCosteId: s.centroCosteId, centroCoste: s.centroCoste,
  almacenNombre: s.almacenNombre, justificacion: s.justificacion, lineas: s.lineas.length, texto: s.lineas.map((l) => l.descripcion).join(", "), total: s.total, pedidos: [...new Set(s.lineas.flatMap((l) => l.pedidos.map((p) => p.numero)))],
});
export const lineaPorPedir = (id: string, descripcion: string, mas: Partial<LineaPorPedir> = {}): LineaPorPedir => ({
  lineaId: id, solicitudId: "s1", solicitud: "SC2026/00001", fecha: "2026-12-01", solicitante: "Marta", urgente: false, centroCosteId: null, centroCoste: null, almacenNombre: null,
  productoId: null, descripcion, unidad: null, cantidad: 1, pendiente: mas.cantidad ?? 1, precioEstimado: null, proveedorId: null, proveedorTexto: null, fechaNecesaria: null, ...mas,
});
