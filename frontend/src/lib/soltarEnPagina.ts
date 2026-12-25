// Dónde cae lo que se arrastra sobre la página: junto a qué elemento, o en una banda nueva entre dos.
import { MAXIMO_COLUMNAS, elementoDe, sitioDe, type Destino, type Diseno, type PaginaPrevia, type TipoElemento, type Zona } from "./disenosImpresos";

/** Lo que se está arrastrando: un elemento de la página, uno nuevo del catálogo o un campo. */
export type Arrastrado = { que: "mover"; id: string; tipo: TipoElemento } | { que: "nuevo"; tipo: TipoElemento } | { que: "campo"; clave: string; nombre: string; tipo: "Texto" };

/** Dónde quedaría y la raya que lo señala, en puntos de la página. */
export interface Caida { destino: Destino; raya: { x: number; y: number; ancho: number; alto: number } }

/** Los que van solos en su banda, y los que solo pueden ir en el cuerpo. */
export const vaSolo = (tipo: TipoElemento) => tipo === "SaltoPagina";
export const soloCuerpo = (tipo: TipoElemento) => tipo === "SaltoPagina" || tipo === "Tabla";

const GROSOR = 2;
/** Cuánto del borde de un elemento es «a su lado». */
const BORDE = 0.22;
const MAXIMO_BORDE = 48;

const dentro = (z: Zona, x: number, y: number) => x >= z.x && x <= z.x + z.ancho && y >= z.y && y <= z.y + z.alto;
const lejos = (z: Zona, x: number, y: number) => Math.hypot(Math.max(z.x - x, 0, x - z.x - z.ancho), Math.max(z.y - y, 0, y - z.y - z.alto) * 3);

/** Null: ahí no puede ir. */
export function dondeCae(pagina: PaginaPrevia, diseno: Diseno, x: number, y: number, que: Arrastrado): Caida | null {
  const suyo = que.que === "mover" ? que.id : null;
  // El dibujo puede ser de hace un momento: solo cuentan los elementos que siguen en el diseño.
  const zonas = pagina.zonas.filter((z) => z.elementoId !== suyo && elementoDe(diseno, z.elementoId));
  if (zonas.length === 0) return { destino: { parte: "cuerpo", banda: diseno.cuerpo.length }, raya: { x: 40, y: Math.min(y, pagina.alto - 40), ancho: pagina.ancho - 80, alto: GROSOR } };

  const encima = zonas.filter((z) => dentro(z, x, y)).sort((a, b) => a.ancho * a.alto - b.ancho * b.alto)[0];
  const zona = encima ?? [...zonas].sort((a, b) => lejos(a, x, y) - lejos(b, x, y))[0];
  const s = sitioDe(diseno, zona.elementoId)!;
  if (soloCuerpo(que.tipo) && s.parte !== "cuerpo") return null;
  const { columnas } = diseno[s.parte][s.banda];
  const arriba = y < zona.y + zona.alto / 2;

  if (encima && !vaSolo(que.tipo) && !vaSolo(elementoDe(diseno, zona.elementoId)!.tipo)) {
    const borde = Math.min(zona.ancho * BORDE, MAXIMO_BORDE);
    const lado = x < zona.x + borde ? "izquierda" : x > zona.x + zona.ancho - borde ? "derecha" : null;
    if (lado && columnas.length < MAXIMO_COLUMNAS) {
      return { destino: { junto: zona.elementoId, lado }, raya: { x: lado === "izquierda" ? zona.x - GROSOR : zona.x + zona.ancho, y: zona.y, ancho: GROSOR, alto: zona.alto } };
    }
    return { destino: { junto: zona.elementoId, lado: arriba ? "encima" : "debajo" }, raya: { x: zona.x, y: arriba ? zona.y - GROSOR : zona.y + zona.alto, ancho: zona.ancho, alto: GROSOR } };
  }

  // Entre bandas: de lado a lado de lo que ocupa la más cercana en esta página.
  const suyas = zonas.filter((z) => { const t = sitioDe(diseno, z.elementoId)!; return t.parte === s.parte && t.banda === s.banda; });
  const [x0, y0] = [Math.min(...suyas.map((z) => z.x)), Math.min(...suyas.map((z) => z.y))];
  const [x1, y1] = [Math.max(...suyas.map((z) => z.x + z.ancho)), Math.max(...suyas.map((z) => z.y + z.alto))];
  const antes = y < (y0 + y1) / 2;
  return { destino: { parte: s.parte, banda: s.banda + (antes ? 0 : 1) }, raya: { x: x0, y: antes ? y0 - GROSOR - 3 : y1 + 3, ancho: x1 - x0, alto: GROSOR } };
}

/** Dónde se pone uno que se añade sin arrastrarlo: en una banda propia, detrás del que está seleccionado o al final del cuerpo. */
export function detrasDe(diseno: Diseno, id: string | null, tipo: TipoElemento): Destino {
  const s = id === null ? null : sitioDe(diseno, id);
  return s && (s.parte === "cuerpo" || !soloCuerpo(tipo)) ? { parte: s.parte, banda: s.banda + 1 } : { parte: "cuerpo", banda: diseno.cuerpo.length };
}
