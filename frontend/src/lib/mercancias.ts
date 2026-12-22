import { useEffect, useRef, useState } from "react";
import { api } from "./cliente";

/** Un código de mercancía del maestro (GET /codigos-mercancia). */
export interface CodigoMercancia {
  id: string;
  /** Las 8 cifras de la nomenclatura combinada o las 10 del TARIC, sin espacios. */
  codigo: string;
  descripcion: string | null;
  /** Como la escribe la nomenclatura («p/st», «l»); null = solo se declaran los kilos. */
  unidadSuplementaria: string | null;
  nombreUnidad: string | null;
  vigenteHasta: string | null;
  caducado: boolean;
  observaciones: string | null;
  articulos: number;
  familias: number;
  creadoEn?: string;
  actualizadoEn?: string;
}

export interface ListaMercancias {
  /** Cuántos hay en total, sin filtrar. */
  enMaestro: number;
  total: number;
  codigos: CodigoMercancia[];
}

/** Un artículo con lo que se declara de él. */
export interface ArticuloMercancia {
  id: string;
  codigo: string | null;
  nombre: string;
  familia: string | null;
  activo: boolean;
  codigoMercancia: string | null;
  pesoNeto: number | null;
  paisOrigen: string | null;
  unidad: string;
  unidadSuplementaria: string | null;
  factor: number | null;
  factorCalculado: boolean;
  faltan: string[];
}

export interface ArticulosMercancia {
  total: number;
  articulos: ArticuloMercancia[];
}

export interface UsoMercancia {
  articulos: ArticulosMercancia;
  familias: { id: string; codigo: string | null; nombre: string }[];
}

/** Qué es un código para un artículo (GET /codigos-mercancia/comprobar). */
export interface MercanciaDeArticulo {
  codigo: string | null;
  valido: boolean;
  enMaestro: boolean;
  descripcion: string | null;
  unidadSuplementaria: string | null;
  nombreUnidad: string | null;
  /** Unidades suplementarias por unidad del artículo, si se pueden calcular. */
  factorCalculado: number | null;
  vigenteHasta: string | null;
  caducado: boolean;
}

export interface UnidadSuplementaria {
  codigo: string;
  nombre: string;
}

export interface MercanciaImportada {
  codigo: string;
  descripcion: string | null;
  unidadSuplementaria: string | null;
  nuevo: boolean;
  unidadAnterior: string | null;
  articulos: number;
}

export interface ImportacionMercancias {
  leidos: number;
  nuevos: number;
  cambian: number;
  iguales: number;
  noEstan: number;
  terminan: number;
  sinRelevo: { id: string; codigo: string; descripcion: string | null; articulos: number; familias: number }[];
  cambios: MercanciaImportada[];
  conError: number;
  errores: { fila: number; mensaje: string }[];
  aplicado: boolean;
}

export interface FormularioMercancia {
  codigo: string;
  descripcion: string;
  unidadSuplementaria: string;
  vigenteHasta: string;
  observaciones: string;
}

export const formularioMercancia = (c: CodigoMercancia | null): FormularioMercancia => ({
  codigo: codigoConEspacios(c?.codigo), descripcion: c?.descripcion ?? "", unidadSuplementaria: c?.unidadSuplementaria ?? "", vigenteHasta: c?.vigenteHasta ?? "", observaciones: c?.observaciones ?? "",
});

/** Cuerpo de POST/PUT /codigos-mercancia; lanza un error con el motivo si el código no lo es. */
export function cuerpoMercancia(f: FormularioMercancia) {
  const codigo = limpiarCodigo(f.codigo);
  if (!esCodigo(codigo)) throw new Error("El código tiene 8 cifras (nomenclatura combinada) o 10 (TARIC).");
  return {
    codigo, descripcion: f.descripcion.trim() || null, unidadSuplementaria: f.unidadSuplementaria || null, vigenteHasta: f.vigenteHasta || null, observaciones: f.observaciones.trim() || null,
  };
}

export const limpiarCodigo = (texto: string | null | undefined) => (texto ?? "").replace(/[\s.]/g, "");
export const esCodigo = (codigo: string) => /^(\d{8}|\d{10})$/.test(codigo);

/** Como lo escribe la nomenclatura: «2204 21 38», y el TARIC «2204 21 38 90». Lo que no es un código, tal cual. */
export function codigoConEspacios(texto: string | null | undefined): string {
  const codigo = limpiarCodigo(texto);
  return esCodigo(codigo) ? codigo.replace(/^(\d{4})(\d{2})(\d{2})(\d{2})?$/, (_, a, b, c, d) => [a, b, c, d].filter(Boolean).join(" ")) : texto ?? "";
}

/**
 * La nomenclatura describe cada código con toda su rama («Vino › En botella › De Rioja»): lo suyo, que es lo que lo distingue de los que
 * tiene al lado (sin quedarse en «Los demás»), y la rama de la que cuelga.
 */
export function partesMercancia(descripcion: string | null | undefined): { suyo: string; rama: string } {
  const partes = (descripcion ?? "").split(" › ").filter(Boolean);
  let desde = Math.max(0, partes.length - 1);
  while (desde > 0 && /^((los|las) demás|otr[oa]s)$/i.test(partes[desde])) desde--;
  return { suyo: partes.slice(desde).join(" › "), rama: partes.slice(0, desde).join(" › ") };
}

export const buscarMercancias = (texto: string, limite = 12) =>
  api.get<ListaMercancias>(`/codigos-mercancia?texto=${encodeURIComponent(texto)}&limite=${limite}`).then((l) => l?.codigos ?? []);

let unidades: Promise<UnidadSuplementaria[]> | null = null;

/** Las unidades suplementarias de la nomenclatura: no cambian mientras se usa el programa. */
export function useUnidadesSuplementarias(): UnidadSuplementaria[] {
  const [lista, setLista] = useState<UnidadSuplementaria[]>([]);
  useEffect(() => {
    let vigente = true;
    unidades ??= api.get<UnidadSuplementaria[]>("/codigos-mercancia/unidades").then((l) => (Array.isArray(l) ? l : []));
    unidades.then((l) => vigente && setLista(l)).catch(() => {
      unidades = null;
    });
    return () => {
      vigente = false;
    };
  }, []);
  return lista;
}

/** Qué es el código que se está escribiendo. Null mientras no se sabe o si no hay ninguno. */
export function useMercancia(codigo: string, unidad = "", pesoNeto: number | null = null): MercanciaDeArticulo | null {
  const [mercancia, setMercancia] = useState<MercanciaDeArticulo | null>(null);
  const limpio = limpiarCodigo(codigo);
  const primera = useRef(true);
  useEffect(() => {
    if (!esCodigo(limpio)) {
      setMercancia(null);
      return;
    }
    let vigente = true;
    const espera = setTimeout(() => {
      const consulta = new URLSearchParams({ codigo: limpio, ...(unidad.trim() ? { unidad: unidad.trim() } : {}), ...(pesoNeto ? { pesoNeto: String(pesoNeto) } : {}) });
      api.get<MercanciaDeArticulo>(`/codigos-mercancia/comprobar?${consulta}`).then((m) => vigente && setMercancia(m ?? null)).catch(() => vigente && setMercancia(null));
    }, primera.current ? 0 : 250);
    primera.current = false;
    return () => {
      vigente = false;
      clearTimeout(espera);
    };
  }, [limpio, unidad, pesoNeto]);
  return esCodigo(limpio) && mercancia?.codigo === limpio ? mercancia : null;
}
