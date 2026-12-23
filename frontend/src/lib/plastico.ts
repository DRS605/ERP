// Impuesto especial sobre los envases de plástico no reutilizables (Ley 7/2022): lo que se elige en las fichas y su cuenta.
import { redondear } from "./redondeo";

export type ClavePlastico = "Envase" | "Semielaborado" | "Cierre";
export type RegimenPlastico = "Sujeto" | "PinturasYAdhesivos" | "NoSeEntregaConMercancia" | "Sanitario" | "Ensilado" | "OtroDestino" | "EnviadoFuera"
  // Estos los pone la declaración, según lo que pasa con el producto.
  | "PerdidoAntesDeEntregar" | "TraidoConSanitarios" | "ReenviadoFuera" | "DestruidoEnPlazo" | "HastaCincoKilos";

/** El plástico de una unidad base de un artículo. */
export interface DatosPlastico {
  clave: ClavePlastico;
  kg: number;
  kgReciclado: number;
  regimen: RegimenPlastico;
  certificado: string | null;
  /** El envase lo fabrica la empresa: repercute el impuesto. Si no, ya lo pagó al comprarlo. */
  fabricado: boolean;
}

/** El plástico de una unidad de una línea ya vendida. */
export interface PlasticoDeLinea {
  articulo: string;
  clave: ClavePlastico;
  kg: number;
  kgNoReciclado: number;
  regimen: RegimenPlastico;
  fabricado: boolean;
}

export const CLAVES_PLASTICO: { valor: ClavePlastico; nombre: string }[] = [
  { valor: "Envase", nombre: "Envase (bandeja, bolsa, film, botella…)" },
  { valor: "Semielaborado", nombre: "Semielaborado para hacer envases (preforma, lámina…)" },
  { valor: "Cierre", nombre: "Cierre o complemento (tapa, precinto, asa, etiqueta…)" },
];

const REGIMENES: { valor: RegimenPlastico; nombre: string; sinEnvase?: boolean }[] = [
  { valor: "Sujeto", nombre: "Tributa" },
  { valor: "NoSeEntregaConMercancia", nombre: "No sujeto: no se entrega con la mercancía (art. 73.d)" },
  { valor: "PinturasYAdhesivos", nombre: "No sujeto: pintura, tinta, laca o adhesivo (art. 73.c)" },
  { valor: "Sanitario", nombre: "Exento: medicamentos y usos sanitarios (art. 75.a)" },
  { valor: "Ensilado", nombre: "Exento: rollos para ensilar forraje o cereal (art. 75.c)" },
  { valor: "OtroDestino", nombre: "Exento: no se usa para envases (art. 75.g)", sinEnvase: true },
];

/** Los regímenes que puede tener un artículo de esa clase: un envase no puede ir exento por usarse en otra cosa. */
export const regimenesDe = (clave: ClavePlastico) => REGIMENES.filter((r) => !r.sinEnvase || clave !== "Envase");

/** Por qué lo que compra un cliente puede no llevar el impuesto: depende de lo que hace con ello. */
export const EXENCIONES_CLIENTE: { valor: RegimenPlastico; nombre: string }[] = [
  { valor: "Sanitario", nombre: "Medicamentos y usos sanitarios (art. 75.a)" },
  { valor: "OtroDestino", nombre: "Semielaborados y cierres que no usa para envases (art. 75.g)" },
];

export const EUROS_POR_KG = 0.45;

/** Los kilos se declaran con tres decimales y la cuota, con dos. */
export const kgPlastico = (kg: number) => redondear(kg, 3);
export const cuotaPlastico = (kgNoReciclado: number) => redondear(kgPlastico(kgNoReciclado) * EUROS_POR_KG, 2);

/** Kilos por los que se repercute el impuesto en una unidad de una línea vendida. */
export const kgRepercutidos = (plastico?: readonly PlasticoDeLinea[] | null) =>
  (plastico ?? []).filter((p) => p.fabricado && p.regimen === "Sujeto").reduce((s, p) => s + p.kgNoReciclado, 0);
