import type { UnidadMedida } from "./unidades";

const u = (id: string, codigo: string, nombre: string, resto: Partial<UnidadMedida> = {}): UnidadMedida => ({
  id, codigo, nombre, plural: null, sinonimos: null, codigoEdi: null, magnitud: "Envase", equivalencia: null, decimales: 0, estandar: true, activa: true, articulos: 0, porDefecto: false, ...resto,
});

/** Unidades del maestro para las pruebas. */
export const UNIDADES: UnidadMedida[] = [
  u("u1", "ud", "Unidad", { magnitud: "Unidades", equivalencia: 1, codigoEdi: "C62", porDefecto: true, articulos: 12 }),
  u("u2", "caja", "Caja", { sinonimos: "cj, cjs", codigoEdi: "XBX", articulos: 3 }),
  u("u3", "palé", "Palé", { sinonimos: "palet, pallet", codigoEdi: "XPX" }),
  u("u4", "kg", "Kilogramo", { magnitud: "Peso", equivalencia: 1, decimales: 3, codigoEdi: "KGM" }),
  u("u5", "t", "Tonelada", { magnitud: "Peso", equivalencia: 1000, decimales: 3, codigoEdi: "TNE" }),
  u("u6", "bto", "Bulto", { estandar: false, articulos: 2 }),
  u("u7", "saco", "Saco", { activa: false }),
];
