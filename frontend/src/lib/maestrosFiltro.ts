// Los maestros con los que se eligen clientes y documentos en los procesos de ventas en bloque.
import { leerAlmacenes } from "./almacenes";
import { api } from "./cliente";
import type { Almacen } from "./movimientosStock";

export interface Opcion { id: string; nombre: string; codigo?: string; activo?: boolean; activa?: boolean }
export interface MaestrosFiltro { zonas: Opcion[]; comerciales: Opcion[]; tipos: Opcion[]; almacenes: Almacen[] }
export const SIN_MAESTROS_FILTRO: MaestrosFiltro = { zonas: [], comerciales: [], tipos: [], almacenes: [] };

/** Una lista de la API, o nada si no se puede leer: sin ella solo falta su filtro. */
export const leerLista = <T,>(ruta: string): Promise<T[]> => api.get<T[]>(ruta).then((l) => (Array.isArray(l) ? l : [])).catch(() => []);

export async function leerMaestrosFiltro(): Promise<MaestrosFiltro> {
  const [zonas, comerciales, tipos, almacenes] = await Promise.all([leerLista<Opcion>("/zonas-reparto"), leerLista<Opcion>("/comerciales"), leerLista<Opcion & { ambito: string }>("/tipos-tercero"), leerAlmacenes()]);
  // Un tipo de cliente se guarda por su nombre.
  return { zonas, comerciales, almacenes: Array.isArray(almacenes) ? almacenes : [], tipos: tipos.filter((t) => t.ambito !== "Proveedor").map((t) => ({ ...t, id: t.nombre, codigo: undefined })) };
}
