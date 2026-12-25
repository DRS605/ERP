import type { LineaPedido, Pedido, ResumenPedidoCompra } from "./pedidosCompra";

export const lineaCompra = (id: string, descripcion: string, mas: Partial<LineaPedido> = {}): LineaPedido => ({
  id, productoId: null, descripcion, cantidad: 10, precioUnitario: 12.1, importe: 121, cantidadRecibida: 0, cantidadFacturada: 0, pendienteRecibir: 10, unidad: null, factorUnidad: 1, codigoIva: "IVA21",
  cantidadAnulada: 0, conMovimiento: false, ...mas,
});
export const pedidoCompra = (mas: Partial<Pedido> = {}): Pedido => ({
  id: "pc1", estado: "Confirmado", situacion: mas.estado ?? "Confirmado", ejercicio: 2026, numero: 1, numeroCompleto: "PC2026/00001", proveedorId: null, proveedorTexto: "Suministros SA", fecha: "2026-12-10",
  solicitudOrigenId: null, total: 121, recibidoCompleto: false, lineas: [lineaCompra("l1", "Cajas")], gastoIds: [], hayQueFacturar: true, puedeCambiarse: true, conMovimiento: false,
  totales: { base: 121, iva: 25.41, recargo: 0, total: 146.41, desglose: [{ codigoIva: "IVA21", nombre: "IVA general", porcentaje: 21, porcentajeRecargo: 0, base: 121, cuota: 25.41, recargo: 0 }] }, ...mas,
});
export const resumenCompra = (p: Pedido, mas: Partial<ResumenPedidoCompra> = {}): ResumenPedidoCompra => ({
  id: p.id, numeroCompleto: p.numeroCompleto, fecha: p.fecha, fechaPrevista: p.fechaPrevista ?? null, retrasado: false, proveedorId: p.proveedorId, proveedorNombre: p.proveedorTexto, referencia: p.referencia ?? null,
  situacion: p.situacion ?? p.estado, compradorNombre: null, almacenNombre: null, formaPagoNombre: null, lineas: p.lineas.length, base: p.total, porRecibir: p.total, porFacturar: 0, divisa: "EUR", baseDivisa: null, enviado: "No", ...mas,
});
/** Lo que contesta la API a la lista y a la ficha de estos pedidos. */
export const rutasDePedidos = (...pedidos: Pedido[]): Record<string, unknown> => ({
  "/compras/pedidos/lista": { pedidos: pedidos.map((p) => resumenCompra(p)), hayMas: false }, ...Object.fromEntries(pedidos.map((p) => [`/compras/pedidos/${p.id}`, p])),
});
