import { useEffect, useRef, useState } from "react";
import { api } from "./cliente";
import { cantidad } from "./format";

export type GrupoEmbalaje = "I" | "II" | "III";
export type MedidaAdr = "Litros" | "Kilos";
export type RegimenAdr = "Completo" | "CantidadLimitada" | "Exento";

/** Una entrada de la lista de mercancías peligrosas del ADR (GET /mercancias-peligrosas). */
export interface MercanciaPeligrosa {
  id: string;
  /** Las cuatro cifras. */
  numeroOnu: string;
  designacion: string;
  clase: string;
  codigoClasificacion: string | null;
  grupoEmbalaje: GrupoEmbalaje | null;
  /** «6.1+3». */
  etiquetas: string;
  categoriaTransporte: number | null;
  /** «D/E»; «-» = sin restricción. */
  codigoTunel: string | null;
  /** «5 L»; «0» = no se admite. */
  cantidadLimitada: string | null;
  disposicionesEspeciales: string | null;
  numeroPeligro: string | null;
  medida: MedidaAdr;
  observaciones: string | null;
  activa: boolean;
  /** Como sale en la carta de porte, sin lo que ponga cada artículo. */
  enCarta: string;
  pideNombreTecnico: boolean;
  admiteCantidadLimitada: boolean;
  admiteExencion375: boolean;
  /** Puntos por litro o kilo de la exención por cantidad. Null = no la tiene o no se sabe. */
  puntosPorUnidad: number | null;
  articulos: number;
  creadoEn?: string;
  actualizadoEn?: string;
}

export interface ListaPeligrosas {
  /** Cuántas hay en total, sin filtrar. */
  enMaestro: number;
  total: number;
  mercancias: MercanciaPeligrosa[];
}

/** Un artículo que es mercancía peligrosa. */
export interface ArticuloPeligroso {
  id: string;
  codigo: string | null;
  nombre: string;
  familia: string | null;
  activo: boolean;
  mercanciaId: string;
  numeroOnu: string;
  grupoEmbalaje: GrupoEmbalaje | null;
  regimen: RegimenAdr;
  unidad: string;
  medida: MedidaAdr;
  /** Litros o kilos por unidad del artículo. */
  cantidad: number | null;
  cantidadCalculada: boolean;
  enCarta: string;
  faltan: string[];
}

export interface ArticulosPeligrosos {
  total: number;
  articulos: ArticuloPeligroso[];
}

/** Cómo queda un artículo con una mercancía peligrosa (GET /mercancias-peligrosas/{id}/comprobar). */
export interface AdrDeArticulo {
  mercancia: MercanciaPeligrosa;
  enCarta: string;
  cantidadCalculada: number | null;
  faltan: string[];
}

export interface PeligrosaImportada {
  numeroOnu: string;
  designacion: string;
  clase: string;
  grupoEmbalaje: GrupoEmbalaje | null;
  nueva: boolean;
  cambia: string[];
  articulos: number;
}

export interface ImportacionPeligrosas {
  leidas: number;
  nuevas: number;
  cambian: number;
  iguales: number;
  noEstan: number;
  /** Las que el ADR prohíbe transportar o deja fuera. */
  noTransportables: number;
  deBaja: number;
  sinRelevo: { id: string; numeroOnu: string; designacion: string; grupoEmbalaje: GrupoEmbalaje | null; articulos: number }[];
  cambios: PeligrosaImportada[];
  conError: number;
  errores: { fila: number; mensaje: string }[];
  aplicado: boolean;
}

export const CLASES_ADR: { valor: string; nombre: string }[] = [
  { valor: "1", nombre: "Explosivos" }, { valor: "2", nombre: "Gases" }, { valor: "3", nombre: "Líquidos inflamables" }, { valor: "4.1", nombre: "Sólidos inflamables" },
  { valor: "4.2", nombre: "Inflamación espontánea" }, { valor: "4.3", nombre: "Gases inflamables con el agua" }, { valor: "5.1", nombre: "Comburentes" }, { valor: "5.2", nombre: "Peróxidos orgánicos" },
  { valor: "6.1", nombre: "Tóxicas" }, { valor: "6.2", nombre: "Infecciosas" }, { valor: "7", nombre: "Radiactivas" }, { valor: "8", nombre: "Corrosivas" }, { valor: "9", nombre: "Peligros diversos" },
];
export const nombreClase = (clase: string) => CLASES_ADR.find((c) => c.valor === clase)?.nombre ?? "";

export const REGIMENES_ADR: { valor: RegimenAdr; nombre: string }[] = [
  { valor: "Completo", nombre: "ADR completo" }, { valor: "CantidadLimitada", nombre: "Cantidad limitada (LQ)" }, { valor: "Exento", nombre: "Exento: disposición especial 375" },
];
export const nombreRegimen = (r: RegimenAdr) => REGIMENES_ADR.find((x) => x.valor === r)?.nombre ?? r;

export const unidadMedida = (m: MedidaAdr) => (m === "Litros" ? "litro" : "kilo");
export const unidadesMedida = (m: MedidaAdr) => (m === "Litros" ? "litros" : "kilos");

/** «UN 1263 · II». */
export const nombrePeligrosa = (m: { numeroOnu: string; grupoEmbalaje: GrupoEmbalaje | null }) => `UN ${m.numeroOnu}${m.grupoEmbalaje ? ` · ${m.grupoEmbalaje}` : ""}`;

/** Hasta cuántos puntos se puede llevar un vehículo sin certificado ADR del conductor ni paneles naranja (1.1.3.6). */
export const PUNTOS_MAXIMOS = 1000;

const CINCUENTA_KILOS = new Set(["0081", "0082", "0084", "0241", "0331", "0332", "0482", "1005", "1017"]);

/** Puntos por litro o kilo de una categoría de transporte. Null = no tiene exención: con cualquier cantidad se cumple todo el ADR. */
export function puntosAdr(categoria: number, numeroOnu: string | null): number | null {
  if (categoria === 1) return numeroOnu && CINCUENTA_KILOS.has(numeroOnu) ? 20 : 50;
  return { 2: 3, 3: 1, 4: 0 }[categoria] ?? null;
}

/** Cuánto se puede llevar sin certificado ADR del conductor ni paneles naranja. */
export function textoExencion(m: Pick<MercanciaPeligrosa, "categoriaTransporte" | "puntosPorUnidad" | "medida">): string {
  if (m.categoriaTransporte === null) return "";
  if (m.puntosPorUnidad === null) return "Con cualquier cantidad hacen falta el certificado ADR del conductor y los paneles naranja.";
  if (m.puntosPorUnidad === 0) return "No cuenta para el límite a partir del que hacen falta el certificado ADR del conductor y los paneles naranja.";
  const hasta = Math.floor(PUNTOS_MAXIMOS / m.puntosPorUnidad);
  return `Si va sola, hasta ${cantidad(hasta)} ${unidadesMedida(m.medida)} por vehículo no hacen falta el certificado ADR del conductor ni los paneles naranja.`;
}

export interface FormularioPeligrosa {
  numeroOnu: string;
  designacion: string;
  clase: string;
  codigoClasificacion: string;
  grupoEmbalaje: string;
  etiquetas: string;
  categoriaTransporte: string;
  codigoTunel: string;
  cantidadLimitada: string;
  disposicionesEspeciales: string;
  numeroPeligro: string;
  /** Vacía: la que le corresponda por lo que es. */
  medida: string;
  observaciones: string;
  activa: boolean;
}

export const formularioPeligrosa = (m: MercanciaPeligrosa | null): FormularioPeligrosa => ({
  numeroOnu: m?.numeroOnu ?? "", designacion: m?.designacion ?? "", clase: m?.clase ?? "", codigoClasificacion: m?.codigoClasificacion ?? "", grupoEmbalaje: m?.grupoEmbalaje ?? "", etiquetas: m?.etiquetas ?? "",
  categoriaTransporte: m?.categoriaTransporte === null || m?.categoriaTransporte === undefined ? "" : String(m.categoriaTransporte), codigoTunel: m?.codigoTunel ?? "", cantidadLimitada: m?.cantidadLimitada ?? "",
  disposicionesEspeciales: m?.disposicionesEspeciales ?? "", numeroPeligro: m?.numeroPeligro ?? "", medida: m?.medida ?? "", observaciones: m?.observaciones ?? "", activa: m?.activa ?? true,
});

/** Cuerpo de POST/PUT /mercancias-peligrosas; lanza un error con lo que falta. */
export function cuerpoPeligrosa(f: FormularioPeligrosa) {
  const texto = (v: string) => v.trim() || null;
  if (!f.numeroOnu.trim()) throw new Error("Falta el número ONU: son cuatro cifras.");
  if (!f.clase) throw new Error("Elige la clase de peligro.");
  if (!f.designacion.trim()) throw new Error("Falta la designación oficial de transporte: es lo que se escribe en la carta de porte.");
  return {
    numeroOnu: f.numeroOnu.trim(), designacion: f.designacion.trim(), clase: f.clase, codigoClasificacion: texto(f.codigoClasificacion), grupoEmbalaje: f.grupoEmbalaje || null, etiquetas: texto(f.etiquetas),
    categoriaTransporte: f.categoriaTransporte === "" ? null : Number(f.categoriaTransporte), codigoTunel: texto(f.codigoTunel), cantidadLimitada: texto(f.cantidadLimitada),
    disposicionesEspeciales: texto(f.disposicionesEspeciales), numeroPeligro: texto(f.numeroPeligro), medida: f.medida || null, observaciones: texto(f.observaciones), activa: f.activa,
  };
}

export const buscarPeligrosas = (texto: string) =>
  api.get<ListaPeligrosas>(`/mercancias-peligrosas?texto=${encodeURIComponent(texto)}&soloActivas=true&limite=12`).then((l) => l?.mercancias ?? []);

interface DatosAdr {
  mercanciaPeligrosaId: string;
  nombreTecnico: string;
  regimen: RegimenAdr;
  cantidad: number | null;
  contaminante: boolean;
  unidad: string;
  pesoNeto: number | null;
}

/** Cómo queda en la carta de porte el artículo que se está rellenando. Null mientras no se sabe o si no es mercancía peligrosa. */
export function useAdrArticulo(d: DatosAdr): AdrDeArticulo | null {
  const [adr, setAdr] = useState<AdrDeArticulo | null>(null);
  const primera = useRef(true);
  const id = d.mercanciaPeligrosaId;
  const consulta = new URLSearchParams({
    regimen: d.regimen, contaminante: String(d.contaminante), ...(d.nombreTecnico.trim() ? { nombreTecnico: d.nombreTecnico.trim() } : {}), ...(d.cantidad ? { cantidad: String(d.cantidad) } : {}),
    ...(d.unidad.trim() ? { unidad: d.unidad.trim() } : {}), ...(d.pesoNeto ? { pesoNeto: String(d.pesoNeto) } : {}),
  }).toString();
  useEffect(() => {
    if (!id) {
      setAdr(null);
      return;
    }
    let vigente = true;
    const espera = setTimeout(() => {
      api.get<AdrDeArticulo>(`/mercancias-peligrosas/${id}/comprobar?${consulta}`).then((a) => vigente && setAdr(a ?? null)).catch(() => vigente && setAdr(null));
    }, primera.current ? 0 : 250);
    primera.current = false;
    return () => {
      vigente = false;
      clearTimeout(espera);
    };
  }, [id, consulta]);
  return adr?.mercancia.id === id ? adr : null;
}
