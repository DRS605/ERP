// La moneda de un documento de venta: en cuál está, a qué cambio y cómo se escriben sus importes.
import { createContext, useContext, useEffect, useMemo, useRef, useState } from "react";
import type { CabeceraVenta } from "./cabeceraVenta";
import type { CargoEscrito, ControlCargos } from "./cargosVenta";
import { api } from "./cliente";
import { EURO, numeroCambio } from "./divisas";
import { importe, precioDe } from "./format";
import type { DocumentoRecuperable, LineaEnAlbaran } from "./lineasAlbaran";
import { redondear } from "./redondeo";
import { useToast } from "./toast";

/** Lo que dice la API de la moneda de un documento guardado. Sin decirlo, está en euros. */
export interface ConMoneda {
  divisa?: string;
  /** Las unidades que se dan por un euro. */
  cambio?: number;
  /** Es el que se ha acordado con el cliente. Si no, el del día. */
  cambioPactado?: boolean;
}
export type MonedaEscrita = Pick<CabeceraVenta, "divisa" | "cambio">;

/** GET /divisas/{codigo}/cambio */
export interface CambioDelDia { divisa: string; fecha: string; tasaEur: number; porEuro: number }

/** Se ha quitado el cambio acordado: vuelve a ser el del día. Vacío es que no se dice, y vale el que ya tuviera. */
export const DEL_DIA = "dia";

export const esEuro = (divisa: string | null | undefined) => !divisa || divisa === EURO;
/** «€», o el código si es otra. */
export const simboloDe = (divisa: string | null | undefined) => (esEuro(divisa) ? "€" : divisa!);
export const enPalabras = (divisa: string | null | undefined) => (esEuro(divisa) ? "euros" : divisa!);
/** El título de una columna de importes: con su moneda, si no son euros. */
export const importeEn = (divisa: string | null | undefined) => (esEuro(divisa) ? "Importe" : `Importe, ${divisa}`);
/** «1 € = 1,0850 USD» */
export const textoCambio = (porEuro: number, divisa: string) => `1 € = ${numeroCambio(porEuro)} ${divisa}`;

/** La moneda de un documento guardado, como se escribe en su cabecera. */
export const monedaEscrita = (d: ConMoneda): MonedaEscrita => ({ divisa: d.divisa ?? EURO, cambio: d.cambioPactado && !esEuro(d.divisa) ? String(d.cambio) : "" });
/** Cómo se manda: el cambio solo si se ha acordado; cero es el del día. */
export const cuerpoMoneda = ({ divisa, cambio }: MonedaEscrita) => ({ divisa: divisa || EURO, cambio: esEuro(divisa) || cambio === "" ? null : cambio === DEL_DIA ? 0 : Number(cambio) });

/** El cambio que hay un día para una divisa: el de ese día o el último anterior. Null si no hay ninguno. */
export const leerCambio = (divisa: string, fecha: string): Promise<CambioDelDia | null> =>
  api.get<CambioDelDia>(`/divisas/${divisa}/cambio${fecha ? `?fecha=${fecha}` : ""}`).then((c) => (c?.porEuro > 0 ? c : null)).catch(() => null);

// ---------------------------------------------------------------------------- Escribir importes

/** En qué moneda están los importes de lo que se está viendo. */
export interface MonedaEnUso {
  divisa: string;
  /** Las unidades por euro que se aplican. Null si no se saben: no se puede calcular nada. */
  aplicado: number | null;
}
export const EN_EUROS: MonedaEnUso = { divisa: EURO, aplicado: 1 };
export const ContextoMoneda = createContext<MonedaEnUso>(EN_EUROS);
export const useMonedaEnUso = () => useContext(ContextoMoneda);
/** «USD · 1 € = 1,0850 USD, acordado con el cliente». Vacío si va en euros. */
export const textoMoneda = (d: ConMoneda, con = "el cliente") => (esEuro(d.divisa) ? "" : [d.divisa, d.cambio && `${textoCambio(d.cambio, d.divisa!)}${d.cambioPactado ? `, acordado con ${con}` : ""}`].filter(Boolean).join(" · "));
/** La de un documento guardado que no se está cambiando. */
export const monedaDe = (d: ConMoneda): MonedaEnUso => (esEuro(d.divisa) ? EN_EUROS : { divisa: d.divisa!, aplicado: d.cambio ?? null });

/** Cómo se escriben los importes y los precios de una unidad en una moneda. */
export const dineroEn = (divisa: string | null | undefined) => ({
  dinero: (n: number | null | undefined) => importe(n, simboloDe(divisa)),
  unitario: (n: number | null | undefined, decimales?: number) => precioDe(n, simboloDe(divisa), decimales),
});
/** Los importes en la moneda del documento en el que se está. */
export function useDinero() {
  const { divisa } = useMonedaEnUso();
  return useMemo(() => dineroEn(divisa), [divisa]);
}

/** Cómo se pide un cálculo en la moneda del documento. En euros no hace falta decirla. */
export const monedaParaCalcular = ({ divisa, aplicado }: MonedaEnUso) => (esEuro(divisa) ? {} : { divisa, cambio: aplicado });

// ---------------------------------------------------------------------------- La que se está escribiendo

export interface MonedaDeVenta extends MonedaEnUso {
  /** El día del que es el cambio. */
  fecha: string;
  euro: boolean;
  /** El que hay para ese día. Null: ninguno. Sin valor: aún no se sabe. */
  delDia: CambioDelDia | null | undefined;
  /** Se ha escrito uno acordado. */
  acordado: boolean;
  /** Vuelve a leer el del día, después de ponerlo. */
  releer: () => void;
}
/** Un documento guardado, con el día de su cambio. */
export type MonedaGuardada = ConMoneda & { fecha: string };

/**
 * La moneda de un documento que se está escribiendo y el cambio que se le aplica.
 * @param fecha El día del cambio: el del documento o, en una factura, el de la operación.
 * @param guardada La que tiene, si ya está guardado: sin cambiar la moneda ni el día, el cambio sigue siendo el suyo.
 */
export function useMonedaDeVenta({ divisa, cambio }: MonedaEscrita, fecha: string, guardada?: MonedaGuardada): MonedaDeVenta {
  const euro = esEuro(divisa);
  const [vez, setVez] = useState(0);
  const [leido, setLeido] = useState<{ de: string; cambio: CambioDelDia | null } | null>(null);
  const clave = euro ? "" : `${divisa} ${fecha}`;
  useEffect(() => {
    if (!clave) return;
    let vigente = true;
    const [de, dia = ""] = clave.split(" ");
    void leerCambio(de, dia).then((c) => vigente && setLeido({ de: clave, cambio: c }));
    return () => { vigente = false; };
  }, [clave, vez]);
  const escrito = !euro && Number(cambio) > 0 ? Number(cambio) : null;
  const suyo = !euro && cambio === "" && guardada?.divisa === divisa && guardada.fecha === fecha ? guardada.cambio ?? null : null;
  const delDia = leido?.de === clave ? leido.cambio : undefined;
  const aplicado = euro ? 1 : escrito ?? suyo ?? delDia?.porEuro ?? null;
  return useMemo(() => ({ divisa: divisa || EURO, fecha, euro, aplicado, delDia, acordado: escrito !== null, releer: () => setVez((n) => n + 1) }), [divisa, fecha, euro, aplicado, delDia, escrito]);
}

/** Un precio en otra moneda, con los decimales con que se guardan. */
const convertido = (precio: number, factor: number) => redondear(precio * factor, 4);
/** El precio lo ha puesto una persona: no vuelve de la tarifa. Lo que viene de otro documento ya está en su moneda. */
const conPrecioPropio = (l: LineaEnAlbaran) => !l.origen && l.precioUnitario !== null && !!(l.aMano || l.fijado);
export const conValor = (c: CargoEscrito) => c.calculo !== "Porcentaje" && Number(c.valor) > 0;

/** Las líneas en otra moneda. Las que siguen a la tarifa se quedan como están: traen su precio de nuevo. */
export const lineasEnOtraMoneda = (lineas: LineaEnAlbaran[], factor: number): LineaEnAlbaran[] => lineas.map((l) => (!conPrecioPropio(l) ? l : {
  ...l, precioUnitario: convertido(l.precioUnitario!, factor), ...(typeof l.acordado?.precio === "number" && { acordado: { ...l.acordado, precio: convertido(l.acordado.precio, factor) } }),
}));
/** Los cargos y abonos en otra moneda; los tantos por ciento son los mismos. */
export const cargosEnOtraMoneda = (cargos: CargoEscrito[], factor: number): CargoEscrito[] => cargos.map((c) => (conValor(c) ? { ...c, valor: String(redondear(Number(c.valor) * factor, c.calculo === "Importe" ? 2 : 4)) } : c));

/** Pasa un documento a otra moneda y convierte lo que se haya escrito en la que tenía. */
export function usePasoADivisa({ hayImportes, convertir, poner, moneda, fecha, guardada }: {
  /** Hay importes puestos por una persona, que no vuelven a pedirse; y si es para avisar de que se han convertido. */
  hayImportes: () => { algunos: boolean; avisar: boolean };
  convertir: (factor: number) => void;
  poner: (cambio: MonedaEscrita) => void;
  moneda: MonedaDeVenta;
  fecha: string;
  guardada?: MonedaGuardada;
}) {
  const toast = useToast();
  /** @param acordado El cambio que ya se acordó, si se sabe. */
  return async (divisa: string, acordado = "") => {
    // Al volver a la que tenía vuelve también su cambio.
    const laSuya = guardada?.divisa === divisa && !esEuro(divisa);
    const cambio = esEuro(divisa) ? "" : acordado || (laSuya ? monedaEscrita(guardada).cambio : DEL_DIA);
    const { algunos, avisar } = hayImportes();
    if (!algunos) return poner({ divisa, cambio });
    const nuevo = esEuro(divisa) ? 1 : Number(cambio) > 0 ? Number(cambio) : laSuya && guardada.fecha === fecha ? guardada.cambio ?? null : (await leerCambio(divisa, fecha))?.porEuro ?? null;
    const factor = nuevo && moneda.aplicado ? nuevo / moneda.aplicado : null;
    poner({ divisa, cambio });
    if (factor !== null) convertir(factor);
    if (factor === null) toast(`Los precios existentes conservan su importe, ahora en ${enPalabras(divisa)}. Revísalos.`, "err");
    else if (avisar) toast(`Los precios existentes se han convertido a ${enPalabras(divisa)}.`);
  };
}

/** Pasa un documento de venta a otra moneda: los precios de tarifa se vuelven a pedir, y los puestos a mano y los cargos se convierten. */
export function useCambioDeDivisa({ form, setLineas, cargos, ...resto }: {
  form: { lineas: LineaEnAlbaran[] };
  poner: (cambio: MonedaEscrita) => void;
  setLineas: (cambio: (antes: LineaEnAlbaran[]) => LineaEnAlbaran[]) => void;
  cargos: Pick<ControlCargos, "lista" | "cambiar">;
  moneda: MonedaDeVenta;
  fecha: string;
  guardada?: MonedaGuardada;
}) {
  return usePasoADivisa({
    ...resto,
    hayImportes: () => {
      const precios = form.lineas.some(conPrecioPropio);
      return { algunos: precios || cargos.lista.some(conValor), avisar: precios || cargos.lista.some((c) => conValor(c) && !c.porDefecto) };
    },
    convertir: (factor) => {
      setLineas((ls) => lineasEnOtraMoneda(ls, factor));
      cargos.cambiar((cs) => cargosEnOtraMoneda(cs, factor));
    },
  });
}

// ---------------------------------------------------------------------------- La que le toca

/** La moneda en la que va un documento nuevo si no se dice otra cosa. */
export interface MonedaQueToca extends MonedaEscrita {
  /** Es la de los documentos de los que sale: no puede ser otra. */
  obligada: boolean;
}
/** La de los documentos de los que sale algo, con su cambio si es el mismo en todos y está acordado. Null si no sale de ninguno. */
export function monedaDeOrigen(documentos: ConMoneda[]): MonedaQueToca | null {
  if (documentos.length === 0) return null;
  const [primero] = documentos;
  const acordado = documentos.every((d) => d.cambioPactado && d.cambio === primero.cambio);
  return { ...(acordado ? monedaEscrita(primero) : { divisa: primero.divisa ?? EURO, cambio: "" }), obligada: true };
}

interface DondePonerla {
  form: MonedaEscrita;
  poner: (cambio: Partial<MonedaEscrita>) => void;
  cambiarDivisa: (divisa: string, acordado?: string) => Promise<void>;
}
/** Pone la moneda que toca, y el cambio acordado si no se ha escrito otro. */
function ponerLaSuya(toca: MonedaEscrita, { form, poner, cambiarDivisa }: DondePonerla) {
  if (toca.divisa !== form.divisa) void cambiarDivisa(toca.divisa, toca.cambio);
  else if (toca.cambio !== form.cambio && !(Number(form.cambio) > 0)) poner({ cambio: toca.cambio });
}

/** Las líneas que se recuperan van en la moneda de sus documentos, y el que las recupera también. */
export function enLaDeSusDocumentos(documentos: DocumentoRecuperable[], recuperadas: LineaEnAlbaran[], donde: DondePonerla) {
  const toca = monedaDeOrigen(documentos.filter((d) => recuperadas.some((l) => l.origen?.id === d.id)));
  if (toca) ponerLaSuya(toca, donde);
}

/**
 * Pone en un documento nuevo la moneda que le toca: la de los documentos que se recuperan o, si no, la del cliente que lo paga mientras no se elija otra.
 * @param delPagador La de su ficha. Null: aún no se sabe, o se está copiando otro documento.
 */
export function useMonedaQueToca({ form, documentos, delPagador, poner, cambiarDivisa }: DondePonerla & {
  form: { lineas: Pick<LineaEnAlbaran, "origen">[] };
  documentos: DocumentoRecuperable[];
  delPagador: string | null;
}) {
  const puestos = new Set(form.lineas.map((l) => l.origen?.id));
  const toca = monedaDeOrigen(documentos.filter((d) => puestos.has(d.id))) ?? (delPagador === null ? null : { divisa: delPagador, cambio: "", obligada: false });
  useMonedaPropuesta(toca, { form, poner, cambiarDivisa });
}
/** Pone en un documento nuevo la moneda que le toca, mientras no se elija otra. @param toca Null: aún no se sabe. */
export function useMonedaPropuesta(toca: MonedaQueToca | null, { form, poner, cambiarDivisa }: DondePonerla) {
  const clave = toca ? JSON.stringify(toca) : "";
  const anterior = useRef<MonedaEscrita>({ divisa: EURO, cambio: "" });
  useEffect(() => {
    if (!clave) return;
    const ahora = JSON.parse(clave) as MonedaQueToca;
    const antes = anterior.current;
    anterior.current = ahora;
    if (ahora.obligada || form.divisa === antes.divisa) ponerLaSuya(ahora, { form: form.cambio === antes.cambio ? { ...form, cambio: "" } : form, poner, cambiarDivisa });
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [clave]);
}

/** Por qué no se puede juntar un documento con lo que ya hay de otros; vacío si se puede. */
export const otraMoneda = (d: ConMoneda, puesta: string | undefined): string =>
  puesta === undefined || (d.divisa ?? EURO) === puesta ? "" : `Documento en ${enPalabras(d.divisa)} y líneas recuperadas en ${enPalabras(puesta)}: no se pueden combinar.`;
