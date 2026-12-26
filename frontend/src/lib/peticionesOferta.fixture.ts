import type { LineaPeticion, Oferta, PeticionOferta, PrecioOferta, ResumenPeticion } from "./peticionesOferta";

export const lineaPeticion = (id: string, descripcion: string, mas: Partial<LineaPeticion> = {}): LineaPeticion => ({
  id, descripcion, productoId: null, cantidad: 10, unidad: null, factorUnidad: 1, precioReferencia: null, fechaNecesaria: null, especificaciones: null, lineaSolicitudId: null, pendiente: mas.cantidad ?? 10,
  mejorPrecio: null, pedidos: [], solicitud: null, ...mas,
});
export const precioOferta = (lineaId: string, precio: number, mas: Partial<PrecioOferta> = {}): PrecioOferta => ({
  lineaId, precio, descuento: 0, descuento2: 0, precioNeto: precio, plazoDias: null, cantidadMinima: null, observaciones: null, netoEuros: precio, importe: precio * 10, importeEuros: precio * 10, diferencia: 0, ...mas,
});
export const ofertaDe = (id: string, proveedor: string, mas: Partial<Oferta> = {}): Oferta => ({
  id, proveedor, proveedorId: null, email: null, estado: mas.precios ? "Recibida" : "SinEnviar", enviadaEn: null, enviadaPor: null, enviadaA: null, desactualizada: false, fecha: mas.precios ? "2026-12-05" : null, referencia: null,
  validaHasta: null, caducada: false, plazoDias: null, divisa: "EUR", cambio: 1, cambioPactado: false, formaPagoId: null, formaPago: null, incoterm: null, portes: 0, observaciones: null, motivoDeclinada: null,
  precios: [], total: 0, totalEuros: 0, completa: true, conPedidos: false, adjuntos: [], ...mas,
});
export const peticionOferta = (mas: Partial<PeticionOferta> = {}): PeticionOferta => ({
  id: "po1", numero: "PO2026/00001", serie: "PO", fecha: "2026-12-01", situacion: "Borrador", vencida: false, asunto: null, fechaLimite: null, fechaNecesaria: null, almacenId: null, almacen: null, direccionEntrega: null,
  centroCosteId: null, centroCoste: null, compradorId: null, comprador: "Marta", observaciones: null, notasInternas: null, motivo: null, creadoEn: "2026-12-01T10:00:00Z", modificadoEn: "2026-12-01T10:00:00Z",
  lineas: [lineaPeticion("l1", "Film")], ofertas: [ofertaDe("o1", "Envases Norte SL")], mejorTotal: 0, ...mas,
});
export const enListaDePeticiones = (p: PeticionOferta): ResumenPeticion => ({
  id: p.id, numero: p.numero, fecha: p.fecha, situacion: p.situacion, vencida: p.vencida, asunto: p.asunto, fechaLimite: p.fechaLimite, fechaNecesaria: p.fechaNecesaria, comprador: p.comprador, lineas: p.lineas.length,
  texto: p.lineas.map((l) => l.descripcion).join(", "), proveedores: p.ofertas.map((o) => o.proveedor), respuestas: p.ofertas.filter((o) => o.estado === "Recibida" || o.estado === "Declinada").length, mejorTotal: p.mejorTotal,
  pedidos: [...new Set(p.lineas.flatMap((l) => l.pedidos.map((x) => x.numero)))],
});
