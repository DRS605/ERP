import { useEffect, useState } from "react";
import { api } from "./cliente";
import { cantidad } from "./format";
import { numeroDeTexto } from "./tabla";

// Unidades de medida del grupo: tipos de la API, el formulario de su ficha y la lista para elegir una en un artículo o
// en una línea de documento.

export type MagnitudUnidad = "Unidades" | "Envase" | "Peso" | "Volumen" | "Longitud" | "Superficie" | "Tiempo" | "Otra";

/** Respuesta de GET /unidades-medida y /unidades-medida/{id}. */
export interface UnidadMedida {
  id: string;
  codigo: string;
  nombre: string;
  plural: string | null;
  /** Otras formas de escribirla, separadas por comas. */
  sinonimos: string | null;
  codigoEdi: string | null;
  magnitud: MagnitudUnidad;
  equivalencia: number | null;
  decimales: number;
  estandar: boolean;
  activa: boolean;
  articulos: number;
  porDefecto: boolean;
  cambiadaRespectoDeLaLista?: boolean;
  creadoEn?: string;
  actualizadoEn?: string;
}

export interface ArticuloConUnidad {
  id: string;
  codigo: string | null;
  nombre: string;
  esBase: boolean;
  esCompra: boolean;
  esVenta: boolean;
  factor: number;
  unidadBase: string;
}

/** Respuesta de GET /unidades-medida/{id}/uso. */
export interface UsoUnidad {
  total: number;
  articulos: ArticuloConUnidad[];
  /** Familias que la proponen a sus artículos nuevos. */
  familias?: string[];
}

/** Magnitudes, con la unidad en la que se da la equivalencia (vacía si no tiene sentido darla). */
export const MAGNITUDES: { valor: MagnitudUnidad; nombre: string; referencia: string }[] = [
  { valor: "Unidades", nombre: "Unidades", referencia: "unidades" },
  { valor: "Envase", nombre: "Envases", referencia: "" },
  { valor: "Peso", nombre: "Peso", referencia: "kg" },
  { valor: "Volumen", nombre: "Volumen", referencia: "litros" },
  { valor: "Longitud", nombre: "Longitud", referencia: "metros" },
  { valor: "Superficie", nombre: "Superficie", referencia: "m²" },
  { valor: "Tiempo", nombre: "Tiempo", referencia: "horas" },
  { valor: "Otra", nombre: "Otras", referencia: "" },
];

export const nombreMagnitud = (m: MagnitudUnidad) => MAGNITUDES.find((x) => x.valor === m)?.nombre ?? m;
export const referenciaMagnitud = (m: MagnitudUnidad) => MAGNITUDES.find((x) => x.valor === m)?.referencia ?? "";

export interface FormularioUnidad {
  codigo: string;
  nombre: string;
  plural: string;
  sinonimos: string;
  codigoEdi: string;
  magnitud: MagnitudUnidad;
  equivalencia: string;
  decimales: string;
}

export const formularioUnidadVacio = (): FormularioUnidad => ({
  codigo: "", nombre: "", plural: "", sinonimos: "", codigoEdi: "", magnitud: "Envase", equivalencia: "", decimales: "0",
});

export const formularioUnidadDe = (u: UnidadMedida): FormularioUnidad => ({
  codigo: u.codigo,
  nombre: u.nombre,
  plural: u.plural ?? "",
  sinonimos: u.sinonimos ?? "",
  codigoEdi: u.codigoEdi ?? "",
  magnitud: u.magnitud,
  equivalencia: u.equivalencia === null ? "" : String(u.equivalencia).replace(".", ","),
  decimales: String(u.decimales),
});

/** Cuerpo de POST/PUT /unidades-medida; lanza un error con el motivo si algo no vale. */
export function cuerpoUnidad(f: FormularioUnidad) {
  const codigo = f.codigo.trim();
  if (!codigo) throw new Error("El código de la unidad es obligatorio.");
  if (!f.nombre.trim()) throw new Error("El nombre de la unidad es obligatorio.");
  const edi = f.codigoEdi.trim().toUpperCase();
  if (edi && !/^[A-Z0-9]{2,3}$/.test(edi)) throw new Error("El código EDI tiene 2 o 3 letras o cifras.");
  const conReferencia = referenciaMagnitud(f.magnitud) !== "";
  const equivalencia = conReferencia && f.equivalencia.trim() ? numeroDeTexto(f.equivalencia) : null;
  if (conReferencia && f.equivalencia.trim() && (equivalencia === null || equivalencia <= 0)) throw new Error("La equivalencia tiene que ser un número mayor que cero.");
  return {
    codigo,
    nombre: f.nombre.trim(),
    plural: f.plural.trim() || null,
    sinonimos: f.sinonimos.trim() || null,
    codigoEdi: edi || null,
    magnitud: f.magnitud,
    equivalencia,
    decimales: Number(f.decimales) || 0,
  };
}

/** Para qué usa un artículo la unidad: «Base», «Compra y venta», «Envase». */
export function usoEnArticulo(a: ArticuloConUnidad): string {
  if (a.esBase) return "Base";
  const usos = [a.esCompra ? "compra" : "", a.esVenta ? "venta" : ""].filter(Boolean).join(" y ");
  return usos ? usos[0].toUpperCase() + usos.slice(1) : "Envase";
}

/** Unidades del grupo (también las de baja), para elegir una. Null mientras se leen; vacía si no se han podido leer. */
export function useUnidades(): UnidadMedida[] | null {
  const [unidades, setUnidades] = useState<UnidadMedida[] | null>(null);
  useEffect(() => {
    let vigente = true;
    api.get<UnidadMedida[]>("/unidades-medida")
      .then((l) => vigente && setUnidades(Array.isArray(l) ? l : []))
      .catch(() => vigente && setUnidades([]));
    return () => {
      vigente = false;
    };
  }, []);
  return unidades;
}

export const mismaUnidad = (a: string | null | undefined, b: string | null | undefined) => (a ?? "").trim().toLowerCase() === (b ?? "").trim().toLowerCase();

const PLURALES: Record<string, string> = { par: "pares", día: "días", mes: "meses", año: "años" };

/**
 * La unidad como se lee detrás de una cantidad: «1 caja», «5 cajas», «3 palés», «6 bidones». Las abreviaturas (ud, kg, m2,
 * doc) no cambian.
 */
export function unidadPara(n: number, unidad: string): string {
  if (Math.abs(n) === 1) return unidad;
  if (PLURALES[unidad]) return PLURALES[unidad];
  if (unidad.length < 4 || !/^[a-záéíóúüñ]+$/.test(unidad) || unidad.endsWith("s")) return unidad;
  if (/[aeiouáéó]$/.test(unidad)) return `${unidad}s`;
  if (unidad.endsWith("z")) return `${unidad.slice(0, -1)}ces`;
  const aguda = unidad.replace(/([áéíóú])([nrld])$/, (_, v: string, c: string) => "aeiou"["áéíóú".indexOf(v)] + c);
  return /[lnrdjy]$/.test(unidad) ? `${aguda}es` : `${unidad}s`;
}

/** Cantidad con su unidad: «5 cajas», «12,5 kg». Sin unidad, solo el número. */
export const cantidadCon = (n: number, unidad?: string | null) => (unidad ? `${cantidad(n)} ${unidadPara(n, unidad)}` : cantidad(n));
