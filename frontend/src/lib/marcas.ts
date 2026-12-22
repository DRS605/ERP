import { useEffect, useState } from "react";
import { api } from "./cliente";

/** Una marca (GET /marcas). */
export interface Marca {
  id: string;
  nombre: string;
  sinonimos: string | null;
  fabricanteId: string | null;
  fabricante: string | null;
  /** De la casa, no de un tercero. */
  propia: boolean;
  web: string | null;
  observaciones: string | null;
  activa: boolean;
  articulos: number;
  creadoEn?: string;
  actualizadoEn?: string;
}

/** Un fabricante (GET /fabricantes). */
export interface Fabricante {
  id: string;
  nombre: string;
  sinonimos: string | null;
  nif: string | null;
  direccion: string | null;
  codigoPostal: string | null;
  poblacion: string | null;
  provincia: string | null;
  pais: string | null;
  telefono: string | null;
  email: string | null;
  web: string | null;
  fueraDeLaUe: boolean;
  responsableNombre: string | null;
  responsableDireccion: string | null;
  responsableEmail: string | null;
  observaciones: string | null;
  /** Lo que falta para ofrecer sus productos a distancia (Reglamento (UE) 2023/988, art. 19). */
  datosPendientes: string[];
  activo: boolean;
  articulos: number;
  marcas: string[];
  creadoEn?: string;
  actualizadoEn?: string;
}

export interface ArticuloDeMarca {
  id: string;
  codigo: string | null;
  nombre: string;
  familia: string | null;
  marca: string | null;
  fabricante: string | null;
  activo: boolean;
}

export interface UsoMarca {
  total: number;
  articulos: ArticuloDeMarca[];
}

export interface FormularioMarca {
  nombre: string;
  sinonimos: string;
  fabricanteId: string;
  propia: boolean;
  web: string;
  observaciones: string;
}

export const formularioMarca = (m: Marca | null): FormularioMarca => ({
  nombre: m?.nombre ?? "", sinonimos: m?.sinonimos ?? "", fabricanteId: m?.fabricanteId ?? "", propia: m?.propia ?? false, web: m?.web ?? "", observaciones: m?.observaciones ?? "",
});

const t = (v: string) => v.trim() || null;

/** Cuerpo de POST/PUT /marcas; lanza un error con el motivo si falta el nombre. */
export function cuerpoMarca(f: FormularioMarca) {
  if (!f.nombre.trim()) throw new Error("La marca necesita un nombre.");
  return { nombre: f.nombre.trim(), sinonimos: t(f.sinonimos), fabricanteId: f.fabricanteId || null, propia: f.propia, web: t(f.web), observaciones: t(f.observaciones) };
}

const TEXTOS_FABRICANTE = [
  "nombre", "sinonimos", "nif", "direccion", "codigoPostal", "poblacion", "provincia", "pais", "telefono", "email", "web",
  "responsableNombre", "responsableDireccion", "responsableEmail", "observaciones",
] as const;

export type FormularioFabricante = Record<(typeof TEXTOS_FABRICANTE)[number], string>;

export const formularioFabricante = (f: Fabricante | null): FormularioFabricante =>
  Object.fromEntries(TEXTOS_FABRICANTE.map((c) => [c, f?.[c] ?? ""])) as FormularioFabricante;

/** Cuerpo de POST/PUT /fabricantes; lanza un error con el motivo si falta el nombre. */
export function cuerpoFabricante(f: FormularioFabricante) {
  if (!f.nombre.trim()) throw new Error("El fabricante necesita un nombre.");
  return Object.fromEntries(TEXTOS_FABRICANTE.map((c) => [c, t(f[c])])) as Record<(typeof TEXTOS_FABRICANTE)[number], string | null>;
}

const UE = new Set(["AT", "BE", "BG", "CY", "CZ", "DE", "DK", "EE", "ES", "FI", "FR", "GR", "HR", "HU", "IE", "IT", "LT", "LU", "LV", "MT", "NL", "PL", "PT", "RO", "SE", "SI", "SK", "XI"]);
export const fueraDeLaUe = (pais: string) => pais !== "" && !UE.has(pais);

/** El nombre como se compara: sin mirar mayúsculas, tildes ni espacios de más. */
export const claveNombre = (texto: string | null | undefined) =>
  (texto ?? "").normalize("NFD").replace(/[\u0300-\u036f]/g, "").toUpperCase().split(/\s+/).filter(Boolean).join(" ");

/** La marca o el fabricante que se llama así (por su nombre u otra forma de escribirlo). */
export function porNombre<T extends { nombre: string; sinonimos: string | null }>(lista: T[], texto: string): T | undefined {
  const clave = claveNombre(texto);
  return clave ? lista.find((x) => [x.nombre, ...(x.sinonimos ?? "").split(/[,;]/)].some((n) => claveNombre(n) === clave)) : undefined;
}

/** Marcas del grupo (también las de baja). Null mientras se leen; vacía si no se han podido leer. */
export const useMarcas = () => useLista<Marca>("/marcas");
export const useFabricantes = () => useLista<Fabricante>("/fabricantes");

function useLista<T>(ruta: string): T[] | null {
  const [lista, setLista] = useState<T[] | null>(null);
  useEffect(() => {
    let vigente = true;
    api.get<T[]>(ruta).then((l) => vigente && setLista(Array.isArray(l) ? l : [])).catch(() => vigente && setLista([]));
    return () => {
      vigente = false;
    };
  }, [ruta]);
  return lista;
}
