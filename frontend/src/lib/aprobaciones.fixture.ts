import type { FacturaPorAprobar, PasoAprobacion, ReglaAprobacion, SolicitudAprobacion } from "./aprobaciones";

/** Una firma por dar, abierta a cualquiera con permiso. */
export const pasoAprobacion = (mas: Partial<PasoAprobacion> = {}): PasoAprobacion => ({ nivel: 1, nombre: null, estado: "Pendiente", aprobadores: [], firma: null, enNombreDe: null, en: null, comentario: null, ...mas });

export const solicitudAprobacion = (mas: Partial<SolicitudAprobacion> = {}): SolicitudAprobacion => ({
  id: "so1", tipoDocumento: "Pedido", tipoNombre: "Pedido de compra", documentoId: "pc1", referencia: "PC2026/00004 · Riegos Sur SL", importe: 6000, solicitanteUsuarioId: "u1", solicitanteNombre: "Ana",
  estado: "Pendiente", motivo: null, creadoEn: "2026-12-10T09:00:00Z", resueltaEn: null, centroCosteId: null, centroCoste: null, puedoResolver: true, incidencia: null,
  pasos: [pasoAprobacion({ nombre: "Compras", aprobadores: ["Jefa de compras"] }), pasoAprobacion({ nivel: 2, nombre: "Gerencia", estado: "EnEspera", aprobadores: ["Dirección"] })], ...mas,
});

export const reglaAprobacion = (mas: Partial<ReglaAprobacion> = {}): ReglaAprobacion => ({
  id: "ra1", tipoDocumento: "Pedido", tipoNombre: "Pedido de compra", umbralImporte: 1000, activa: true, centroCosteId: null, centroCoste: null,
  niveles: [{ desde: 1000, nombre: "Compras", aprobadores: ["u2"] }, { desde: 5000, nombre: "Gerencia", aprobadores: [] }], ...mas,
});

export const facturaPorAprobar = (mas: Partial<FacturaPorAprobar> = {}): FacturaPorAprobar => ({
  id: "sf1", clienteId: "c1", cliente: "Hoteles Mar SL", importe: 2178, estado: "Pendiente", facturaId: null, fechaEmision: null, referencia: null, observaciones: null, notasInternas: null, divisa: "EUR",
  lineas: [{ descripcion: "Instalación", cantidad: 2, precioUnitario: 1000, porcentajeDescuento: 10, importe: 1800, codigoIva: "IVA21" }], prevista: null, impedimento: null, ...mas,
});
