// Reservas y existencias para las pruebas.
import type { Existencias, RenglonExistencias, Reserva } from "./reservas";

export const reservaDePrueba = (cambio: Partial<Reserva> = {}): Reserva => ({
  id: "r1", productoId: "p1", codigo: "NAR", articulo: "Naranja", unidad: "kg", almacenId: "a1", almacenNombre: "Central", ubicacionId: null, ubicacion: null, lote: null, loteId: null, caducidad: null,
  cantidad: 10, servido: 0, sinCubrir: 0, origenTipo: "Manual", origenId: null, referencia: "Feria", clienteId: null, cliente: null, observaciones: null, estado: "Activa", venceEl: null,
  creadoEn: "2026-12-20T09:00:00Z", usuario: "Ana", resueltaEn: null, resueltaPorNombre: null, documentoId: null, ...cambio,
});

export const renglonDePrueba = (cambio: Partial<RenglonExistencias> = {}): RenglonExistencias => ({
  productoId: "p1", codigo: "NAR", articulo: "Naranja", unidad: "kg", familia: null, almacenId: null, almacen: null, ubicacionId: null, ubicacion: null, lote: null, loteId: null, caducidad: null, estado: null, retenido: null,
  fisico: 100, reservado: 0, noServible: 0, disponible: 100, porServir: 0, paraFabricar: 0, porRecibir: 0, enFabricacion: 0, enTraspaso: 0, previsto: 100, minimo: null, coste: 0.5, valor: 50, ...cambio,
});

export const existenciasDePrueba = (filas: RenglonExistencias[], detalle: Existencias["detalle"] = "Articulo"): Existencias =>
  ({ fecha: "2026-12-23", detalle, filtros: [], filas, valor: filas.reduce((t, f) => t + (f.valor ?? 0), 0), hayMas: false });
