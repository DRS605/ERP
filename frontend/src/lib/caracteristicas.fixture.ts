import type { Caracteristica, CaracteristicaArticulo } from "./caracteristicas";

export const caracteristicaDePrueba = (c: Partial<Caracteristica> & Pick<Caracteristica, "id" | "nombre">): Caracteristica => ({
  tipo: "Lista", valores: [], admiteValoresNuevos: false, unidad: null, decimales: 0, minimo: null, maximo: null, observaciones: null, activa: true, articulos: 0, familias: 0, ...c,
});
export const TALLA = caracteristicaDePrueba({ id: "talla", nombre: "Talla", valores: ["S", "M", "L"] });
export const COLOR = caracteristicaDePrueba({ id: "color", nombre: "Color", valores: ["Rojo", "Azul"], admiteValoresNuevos: true, articulos: 3 });
export const CALIBRE = caracteristicaDePrueba({ id: "calibre", nombre: "Calibre", tipo: "Numero", unidad: "mm", decimales: 1, minimo: 5, maximo: 90 });
export const ECOLOGICO = caracteristicaDePrueba({ id: "eco", nombre: "Ecológico", tipo: "SiNo" });
export const RETIRADA = caracteristicaDePrueba({ id: "vieja", nombre: "Colección", activa: false });
export const CARACTERISTICAS = [CALIBRE, RETIRADA, COLOR, ECOLOGICO, TALLA];

export const enArticulo = (c: Partial<CaracteristicaArticulo> & Pick<CaracteristicaArticulo, "caracteristicaId" | "nombre">): CaracteristicaArticulo => ({
  origen: "Familia", familiaId: null, obligatoria: false, valor: null, texto: null, desde: null, historico: [], ...c,
});
