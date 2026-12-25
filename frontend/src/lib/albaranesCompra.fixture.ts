import type { AlbaranCompra, LineaAlbaranCompra, LineaPorRecibir, ParaAlbaranCompra, PedidoPorRecibir, ResumenAlbaranCompra } from "./albaranesCompra";

export const lineaAlbaranCompra = (id: string, descripcion: string, mas: Partial<LineaAlbaranCompra> = {}): LineaAlbaranCompra => ({
  id, lineaPedidoId: null, pedidoId: null, productoId: null, descripcion, cantidad: 10, unidad: null, factorUnidad: 1, lotes: [], precioUnitario: 12.1, precioSinConceptos: 12.1, descuento: 0, descuento2: 0, importe: 121,
  costeUnitario: 12.1, codigoIva: "IVA21", cantidadFacturada: 0, pendienteFacturar: 10, ...mas,
});
export const albaranCompra = (mas: Partial<AlbaranCompra> = {}): AlbaranCompra => ({
  id: "ac1", numeroCompleto: "AC2026/00001", fecha: "2026-12-10", estado: "PendienteFacturar", referencia: "ALB-77", proveedorId: "pr4", proveedorTexto: "Cartonajes Norte SL", pedidos: [], gastoIds: [], almacenId: "a1", almacenNombre: "Central",
  incoterm: null, portes: "NoAplica", transportistaId: null, transportistaNombre: null, matricula: null, conductor: null, fechaSalida: null, fechaLlegada: null, centroCosteId: null, observaciones: null,
  formaPagoProveedor: "Giro 30 días", lineas: [lineaAlbaranCompra("l1", "Cajas")], conceptos: [], netoLineas: 121, total: 121, puedeCambiarse: true, puedeAnularse: true, actualizarPrecios: true,
  totales: { base: 121, iva: 25.41, recargo: 0, total: 146.41, desglose: [{ codigoIva: "IVA21", nombre: "IVA general", porcentaje: 21, porcentajeRecargo: 0, base: 121, cuota: 25.41, recargo: 0 }] }, ...mas,
});
export const resumenAlbaranCompra = (a: AlbaranCompra, mas: Partial<ResumenAlbaranCompra> = {}): ResumenAlbaranCompra => ({
  id: a.id, numeroCompleto: a.numeroCompleto, fecha: a.fecha, referencia: a.referencia, proveedorId: a.proveedorId, proveedorNombre: a.proveedorTexto, estado: a.estado, pedidos: a.pedidos, almacenNombre: a.almacenNombre,
  transportistaNombre: null, formaPagoNombre: null, lineas: a.lineas.length, sinPrecio: a.lineas.filter((l) => l.sinPrecio).length, base: a.total, porFacturar: a.total, divisa: "EUR", baseDivisa: null, ...mas,
});
export const porRecibir = (lineaPedidoId: string, descripcion: string, mas: Partial<LineaPorRecibir> = {}): LineaPorRecibir => ({
  lineaPedidoId, productoId: null, descripcion, unidad: null, factorUnidad: 1, pendiente: 10, unidadStock: null, trazabilidad: "Ninguna", vidaUtilDias: null, diasMinimosVida: 0, pedida: 10, recibida: 0, precioUnitario: 5, descuento: 0,
  descuento2: 0, codigoIva: "IVA21", ...mas,
});
export const pedidoPorRecibir = (id: string, numero: string, lineas: LineaPorRecibir[], mas: Partial<PedidoPorRecibir> = {}): PedidoPorRecibir => ({
  id, numeroCompleto: numero, fecha: "2026-12-01", referencia: null, almacen: { id: "a1", nombre: "Central" }, portes: "Pagados", incoterm: "DAP", transportista: { id: "tr2", nombre: "Exprés Levante" }, formaPago: { id: null, nombre: null },
  lineas, ...mas,
});
/** Con lo que se empieza un albarán: lo habitual en el proveedor y lo que tiene por servir. */
export const paraAlbaranCompra = (pedidos: PedidoPorRecibir[] = [], mas: Partial<ParaAlbaranCompra> = {}): ParaAlbaranCompra => ({
  propuesta: {
    incoterm: "EXW", portes: "Debidos", transportista: { id: "tr1", nombre: "Logística Norte" }, formaPago: { id: "fp1", nombre: "Giro 30 días" }, observaciones: "Palets europeos", divisa: null, plazoEntregaDias: 7, fechaPrevista: null,
    pedidoMinimo: 300, idioma: null, comprador: { id: "u1", nombre: "Ana" },
  },
  pedidos, aviso: null, actualizarPrecios: true, ...mas,
});
/** Lo que contesta la API a la lista y a la ficha de estos albaranes. */
export const rutasDeAlbaranesCompra = (...albaranes: AlbaranCompra[]): Record<string, unknown> => ({
  "/compras/albaranes": { albaranes: albaranes.map((a) => resumenAlbaranCompra(a)), hayMas: false }, ...Object.fromEntries(albaranes.map((a) => [`/compras/albaranes/${a.id}`, a])),
});
