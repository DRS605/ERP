import type { Reposicion, SituacionNivel } from "./reposicion";

/** Un artículo que hay que reponer para toda la empresa, sin proveedor. */
export const reposicion = (mas: Partial<Reposicion> = {}): Reposicion => ({
  productoId: "a1", referencia: "ZUM-1", nombre: "Zumo", unidad: "botella", almacenId: null, almacenNombre: null, motivo: "SinCubrir",
  fisico: 0, noServible: 0, ventas: 0, produccion: 0, reservado: 0, paraTraspasar: 0, porRecibir: 0, enFabricacion: 0, yaPropuesto: 0, previsto: 0,
  minimo: 0, maximo: 0, puntoPedido: 0, umbral: 0, plazoEntregaDias: 0, consumoDiario: 0, coberturaDias: null, cantidad: 0, enBorrador: 0, enTraspaso: 0, traspasoEnBorrador: 0,
  reponer: "Compra", almacenOrigenId: null, cantidadTraspaso: 0, otrosAlmacenes: [], sePuedeFabricar: false, almacenFabricacionId: "general", almacenEntregaId: null, almacenEntregaNombre: null,
  proveedorHabitualId: null, proveedorId: null, proveedorNombre: null, unidadCompra: "botella", factorCompra: 1, cantidadCompra: 0, precioUnidadCompra: 0, precioFicha: 0, ofertas: [], aviso: null,
  porPedir: mas.cantidad ?? 0,
  ...mas,
});

export const situacionNivel = (mas: Partial<SituacionNivel> = {}): SituacionNivel => ({
  productoId: "a1", referencia: "ZUM-1", nombre: "Zumo", familia: "Bebidas", unidad: "botella", almacenId: null, almacenNombre: null, estado: "Bien",
  fisico: 0, noServible: 0, comprometido: 0, enCamino: 0, previsto: 0, minimo: 0, puntoPedido: 0, maximo: 0, consumoDiario: 0, coberturaDias: null, falta: 0, exceso: 0, valorExceso: 0, seTraeDe: null,
  ...mas,
});
