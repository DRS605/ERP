// Los conceptos adicionales de un documento (lo que cambia en los de compra, en conceptosCompra.ts). Los de venta (portes, seguro, envases, comisión, descuento de campaña…): cómo se escriben, qué se manda y cómo queda con ellos el documento.
import { useCallback, useEffect, useMemo, useRef, useState } from "react";
import { NINGUNO } from "./cabeceraVenta";
import { api } from "./cliente";
import { cantidad, tantoPorCiento } from "./format";
import { dineroEn, EN_EUROS, monedaParaCalcular, simboloDe, type MonedaEnUso } from "./moneda";
import { redondear } from "./redondeo";

export type CalculoCargo = "Importe" | "Porcentaje" | "PorKilo" | "PorUnidad" | "PorBulto" | "PorPale";
export type DestinoCargo = "Aparte" | "EnElPrecio" | "SoloCoste" | "Suplido";
export type RepartoCargo = "PorImporte" | "PorKilos" | "PorUnidades" | "PorBultos";
export type BaseCargo = "Neto" | "Bruto" | "Acumulado";

interface Opcion<T> { valor: T; nombre: string }
export const CALCULOS_CARGO: Opcion<CalculoCargo>[] = [
  { valor: "Importe", nombre: "Importe fijo" }, { valor: "Porcentaje", nombre: "%" }, { valor: "PorKilo", nombre: "€ por kilo" },
  { valor: "PorUnidad", nombre: "€ por unidad" }, { valor: "PorBulto", nombre: "€ por bulto" }, { valor: "PorPale", nombre: "€ por palé" },
];
/** Los mismos en la moneda de un documento: «USD por kilo». */
export const calculosEn = (divisa: string) => CALCULOS_CARGO.map((c) => ({ ...c, nombre: c.nombre.replace("€", simboloDe(divisa)) }));
export const DESTINOS_CARGO: Opcion<DestinoCargo>[] = [
  { valor: "Aparte", nombre: "Línea aparte" }, { valor: "EnElPrecio", nombre: "Incluido en el precio" }, { valor: "SoloCoste", nombre: "Solo coste interno" },
  { valor: "Suplido", nombre: "Suplido" },
];
export const REPARTOS_CARGO: Opcion<RepartoCargo>[] = [
  { valor: "PorImporte", nombre: "Repartido por importe" }, { valor: "PorKilos", nombre: "Repartido por kilos" }, { valor: "PorUnidades", nombre: "Repartido por unidades" }, { valor: "PorBultos", nombre: "Repartido por bultos" },
];
export const BASES_CARGO: Opcion<BaseCargo>[] = [
  { valor: "Neto", nombre: "Sobre el precio con descuento" }, { valor: "Bruto", nombre: "Sobre el precio sin descuento" }, { valor: "Acumulado", nombre: "Sobre el precio con los conceptos anteriores" },
];

/** Lo que un cargo tiene además de cuánto es: salvo el justificante, el cliente no lo ve. */
export interface DetalleCargo {
  /** De un suplido, la factura o el recibo que está a nombre del cliente. */
  justificante?: string | null;
  /** La cuenta contable de su línea, si va aparte. Sin ella, la que digan las reglas de contabilización. */
  cuenta?: string | null;
  /** El proveedor al que se lo paga la empresa. */
  acreedorId?: string | null;
  /** Solo para enseñarlo: al guardar se toma el de su ficha. */
  acreedorNombre?: string | null;
  /** No cuenta para la comisión del comercial. */
  sinComision?: boolean;
  /** Al comprar: va aparte, pero también es parte de lo que cuesta la mercancía. */
  enCoste?: boolean;
}
export interface DatosCargo extends DetalleCargo {
  concepto: string;
  /** Nunca negativo: el signo lo da `esAbono`. */
  valor: number;
  codigoIva: string;
  calculo: CalculoCargo;
  esAbono: boolean;
  destino: DestinoCargo;
  /** Solo para un importe que entra en el precio o en el coste. */
  reparto: RepartoCargo;
  /** Solo para un tanto por ciento. */
  base: BaseCargo;
  /** De los que la empresa aplica siempre. */
  porDefecto?: boolean;
  /** Si es de una sola línea, el puesto de la suya entre las que se mandan con él, desde 1. Sin él, es de todo el documento. */
  linea?: number | null;
}
/** Uno de un documento guardado o calculado, con lo que suma. */
export interface CargoVenta extends DatosCargo {
  id: string;
  /** Si es de una sola línea, cuál. Sin ella, es de todo el documento. */
  lineaId?: string | null;
  /** Los kilos, unidades, bultos o palés por los que se cobra. */
  cantidad: number;
  importe: number;
  porcentajeIva?: number | null;
}
/** Lo que un cargo suma a cada unidad de una línea. */
export interface CargoDeLinea { concepto: string; destino: DestinoCargo; porUnidad: number; orden?: number; heredado?: boolean; acreedor?: { id: string; nombre: string } | null; sinComision?: boolean }

/** Cuánto es: «0,05 € por kilo», «2 %», «30,00 €». Con menos si es un abono. */
export function cuantoEs(c: Pick<DatosCargo, "calculo" | "valor" | "esAbono">, divisa?: string): string {
  const { dinero, unitario } = dineroEn(divisa);
  const valor = (c.esAbono ? -1 : 1) * (Number(c.valor) || 0);
  if (c.calculo === "Porcentaje") return tantoPorCiento(valor);
  if (c.calculo === "Importe") return dinero(valor);
  return `${unitario(valor)} ${CALCULOS_CARGO.find((x) => x.valor === c.calculo)?.nombre.replace("€ ", "") ?? ""}`;
}
/** Cómo se llama en los totales: «Envases (10 bultos)», «Seguro (2 %)», «Portes». */
export function enTotales(c: CargoVenta): string {
  const unidades: Partial<Record<CalculoCargo, [string, string]>> = { PorKilo: ["kg", "kg"], PorUnidad: ["unidad", "unidades"], PorBulto: ["bulto", "bultos"], PorPale: ["palé", "palés"] };
  if (c.destino === "Suplido") return nombreSuplido(c);
  const suya = unidades[c.calculo];
  if (suya) return `${c.concepto} (${cantidad(c.cantidad)} ${c.cantidad === 1 ? suya[0] : suya[1]})`;
  return c.calculo === "Porcentaje" ? `${c.concepto} (${tantoPorCiento(c.valor)})` : c.concepto;
}
/** «Suplido: Tasas de aduana (DUA 26ES0021)» */
export const nombreSuplido = (s: { concepto: string; justificante?: string | null }) => `Suplido: ${s.concepto}${s.justificante ? ` (${s.justificante})` : ""}`;
/** «Ecotasa (0,05 € por kilo), 107,40 €; Comisión (2 %), 12,00 €» */
export const enumerarCargos = (cargos: CargoVenta[], divisa?: string) =>
  cargos.map((c) => `${c.concepto}${c.calculo === "Importe" ? "" : ` (${cuantoEs(c, divisa)})`}, ${dineroEn(divisa).dinero(c.importe)}`).join("; ");
/** Lo que se manda de su detalle: la cuenta es solo de los que tienen línea propia, la comisión no mira lo que no es una venta y el justificante es de los suplidos. */
export const cuerpoDetalle = (c: DetalleCargo & Pick<DatosCargo, "destino">): DetalleCargo => ({
  cuenta: ((c.destino === "Aparte" || c.destino === "Suplido") && c.cuenta?.trim()) || undefined, acreedorId: c.acreedorId || undefined, sinComision: (cuentaParaComision(c) && c.sinComision) || undefined,
  justificante: (c.destino === "Suplido" && c.justificante?.trim()) || undefined,
});
/** Es parte de lo que se vende: puede contar o no para la comisión. */
export const cuentaParaComision = (c: Pick<DatosCargo, "destino">) => c.destino === "Aparte" || c.destino === "EnElPrecio";
/** Un suplido es lo que se pagó, sin más: ni se calcula ni se abona. */
export const conDestino = (destino: DestinoCargo): Partial<Pick<CargoEscrito, "destino" | "calculo" | "esAbono">> => (destino === "Suplido" ? { destino, calculo: "Importe", esAbono: false } : { destino });
/** Lo que tiene, dicho en partes: «para Transportes Vega», «cuenta 7590001», «sin comisión». Al comprar: «lo factura Transportes Vega», «en el coste de entrada». */
export const partesDetalle = (c: DetalleCargo & Pick<DatosCargo, "destino">, compra = false): string[] => {
  const suyo = cuerpoDetalle(c);
  if (compra) return [c.destino === "SoloCoste" && suyo.acreedorId && `acreedor: ${c.acreedorNombre || "otro proveedor"}`, suyo.cuenta && `cuenta ${suyo.cuenta}`, c.destino === "Aparte" && c.enCoste && "en el coste de entrada"].filter((x): x is string => !!x);
  return [suyo.acreedorId && `para ${c.acreedorNombre || "un proveedor"}`, suyo.cuenta && `cuenta ${suyo.cuenta}`, suyo.sinComision && "sin comisión"].filter((x): x is string => !!x);
};
/** Los de todo el documento, sin los que son de una sola línea. */
export const delDocumento = <C extends Pick<CargoVenta, "lineaId">>(cargos: C[] | null | undefined) => (cargos ?? []).filter((c) => !c.lineaId);
export const vanAparte = <C extends Pick<DatosCargo, "destino">>(cargos: C[] | null | undefined) => (cargos ?? []).filter((c) => c.destino === "Aparte");
export const suplidosDe = <C extends Pick<DatosCargo, "destino">>(cargos: C[] | null | undefined) => (cargos ?? []).filter((c) => c.destino === "Suplido");
/** Entra en el precio de la mercancía o en su coste: se reparte entre las líneas. */
export const vaEnLaMercancia = (c: Pick<DatosCargo, "destino">) => c.destino === "EnElPrecio" || c.destino === "SoloCoste";

// ---------------------------------------------------------------------------- Lo que se escribe

/** Uno que se está escribiendo. */
export interface CargoEscrito extends Omit<DatosCargo, "valor" | "linea"> {
  clave: string;
  valor: string;
  /** La clave de su línea, si es de una sola. Si esa línea se quita, él se va con ella. */
  deLinea?: string;
  /** El que se cambia, en un documento guardado en el que cada uno sigue siendo el mismo. */
  guardado?: string;
  /** Por qué ya no se puede cambiar, y lo que suma. */
  fijo?: { por: string; importe: number };
}
let siguiente = 0;
const clave = () => `c${++siguiente}`;
/** @param codigoIva Vacío en uno de una línea: el que tenga ella. */
export const cargoNuevo = (codigoIva: string, deLinea?: string): CargoEscrito =>
  ({ clave: clave(), concepto: "", valor: "", codigoIva, calculo: "Importe", esAbono: false, destino: "Aparte", reparto: "PorImporte", base: "Neto", porDefecto: false, deLinea });
/** Un suplido no lleva IVA: si pasa a ir aparte, se le pone el general. */
export const suIvaEscrito = (c: Pick<DatosCargo, "destino" | "codigoIva">) => (c.destino === "Suplido" ? "" : c.codigoIva);
export const cargoEscrito = (c: DatosCargo & Pick<Partial<CargoVenta>, "lineaId">): CargoEscrito => ({
  clave: clave(), concepto: c.concepto, valor: String(c.valor), codigoIva: suIvaEscrito(c) ?? "", calculo: c.calculo, esAbono: c.esAbono, destino: c.destino, reparto: c.reparto, base: c.base, porDefecto: !!c.porDefecto,
  cuenta: c.cuenta, acreedorId: c.acreedorId, acreedorNombre: c.acreedorNombre, sinComision: c.sinComision, justificante: c.justificante, enCoste: c.enCoste, deLinea: c.lineaId ?? undefined,
});
const enBlanco = (c: CargoEscrito) => !c.concepto.trim() && !c.valor.trim();
/** @param lineas Las claves de las líneas con las que se manda. */
export const cuerpoCargo = (c: CargoEscrito, lineas: string[] = []): DatosCargo => ({
  concepto: c.concepto.trim(), valor: Number(c.valor) || 0, codigoIva: c.codigoIva, calculo: c.calculo, esAbono: c.esAbono, destino: c.destino, reparto: c.reparto, base: c.base, porDefecto: !!c.porDefecto,
  ...cuerpoDetalle(c), linea: c.deLinea ? lineas.indexOf(c.deLinea) + 1 : undefined,
});
const estaSuLinea = (c: CargoEscrito, lineas: string[]) => !c.deLinea || lineas.includes(c.deLinea);
/** Los que se mandan con esas líneas. */
export const losQueVan = (lista: CargoEscrito[], lineas: string[]) => lista.filter((c) => !enBlanco(c) && estaSuLinea(c, lineas));
export const cuerpoCargos = (lista: CargoEscrito[], lineas: string[]): DatosCargo[] => losQueVan(lista, lineas).map((c) => cuerpoCargo(c, lineas));
/** Los de un documento guardado como se mandarían sin haber tocado nada. */
export const cargosGuardados = (d: { cargos?: CargoVenta[] | null; lineas: { id: string }[] }) => cuerpoCargos((d.cargos ?? []).map(cargoEscrito), d.lineas.map((l) => l.id));

/**
 * Pasa a otra línea o a todo el documento. En una línea lleva el IVA de ella, si no se le había puesto otro que el general; en el documento, el que llevaba.
 * @param suIva El de la línea en la que estaba.
 */
export function enOtroAmbito(c: CargoEscrito, deLinea: string | undefined, suIva: string, general: string): CargoEscrito {
  const deLaLinea = !c.codigoIva || (!c.deLinea && c.codigoIva === general);
  return { ...c, deLinea, porDefecto: false, codigoIva: deLinea ? (deLaLinea ? "" : c.codigoIva) : c.codigoIva || suIva || general, ...(deLinea && { reparto: "PorImporte" as const }) };
}
/** El de antes que está en el mismo sitio, delante de él. */
const elDeAntes = (lista: CargoEscrito[], i: number) => { for (let j = i - 1; j >= 0; j--) if (lista[j].deLinea === lista[i].deLinea) return j; return -1; };
/** Uno puesto delante del anterior de su línea o del documento: cuentan en ese orden. */
export function subirCargo(lista: CargoEscrito[], cual: string): CargoEscrito[] {
  const i = lista.findIndex((c) => c.clave === cual);
  const j = i < 0 ? -1 : elDeAntes(lista, i);
  return j < 0 ? lista : lista.map((c, k) => (k === i ? lista[j] : k === j ? lista[i] : c));
}

/** Los de un documento y de qué cliente son los que la empresa aplica siempre que ya se le han puesto. */
interface Puestos { de: string; lista: CargoEscrito[] }
/** Sin saber todavía los que la empresa aplica siempre a ese cliente, los pone el servidor al guardar. */
const cuerpoDe = (puestos: Puestos, clienteId: string, lineas: string[]) =>
  puestos.de === clienteId ? { cargos: cuerpoCargos(puestos.lista, lineas), omitirCargosDefecto: true }
    : { cargos: cuerpoCargos(puestos.lista.filter((c) => !c.porDefecto), lineas), omitirCargosDefecto: false };

// ---------------------------------------------------------------------------- Cómo queda el documento

/** Una línea del documento que se está escribiendo. */
export interface LineaPorCalcular {
  /** La que tiene en la pantalla. No se manda. */
  clave: string;
  productoId: string | null;
  descripcion: string | null;
  cantidad: number;
  /** Sin los cargos y abonos del documento. Null: el que le toca al cliente. */
  precioUnitario: number | null;
  porcentajeDescuento: number | null;
  codigoIva: string;
  /** Viene de un pedido o de un presupuesto, que ya le puso los que la empresa aplica siempre. */
  deOtroDocumento?: boolean;
  /** Ya se entregó a ese precio: ningún cargo entra en él. */
  precioFijo?: boolean;
  sinPrecio?: boolean;
}
export interface LineaCalculada { precioUnitario: number | null; base: number; coste: number; cargos: CargoDeLinea[] }
export interface TotalesVenta { base: number; iva: number; recargo: number; suplidos?: number; total: number; desglose: { codigoIva: string; porcentaje: number; base: number; cuota: number; porcentajeRecargo: number; recargo: number }[] }
export interface CargosPrevistos { lineas: LineaCalculada[]; cargos: CargoVenta[]; netoLineas: number; totales: TotalesVenta; avisos: string[] }

interface Calculo {
  pedido: string;
  previstos: CargosPrevistos | null;
  error: string;
  /** A qué línea de las escritas corresponde cada una de las calculadas, y a qué cargo cada cargo. */
  lineas: number[];
  cargos: string[];
}
const SIN_CALCULAR: Calculo = { pedido: "", previstos: null, error: "", lineas: [], cargos: [] };

/** Calcula en el servidor cómo queda lo que se está escribiendo, sin preguntar por cada tecla y descartando las respuestas atrasadas. */
export function useCalculoDeCargos({ ruta, pedido, lineas, cargos, leer }: {
  ruta: string;
  /** Lo que se manda, en JSON. Vacío: no hay nada que calcular. */
  pedido: string;
  /** El puesto entre las escritas de cada línea que se manda. */
  lineas: number[];
  /** Los que se mandan. */
  cargos: CargoEscrito[];
  /** Lo que contesta, si es lo que se esperaba. */
  leer: (respuesta: unknown) => CargosPrevistos | null;
}): Pick<ControlCargos, "previstos" | "linea" | "cargo" | "error" | "alDia"> & { olvidar: () => void } {
  const [calculo, setCalculo] = useState<Calculo>(SIN_CALCULAR);
  const [numeros, claves, deLineas] = [lineas.join(), cargos.map((c) => c.clave).join(), cargos.map((c) => c.deLinea ?? "").join()];
  useEffect(() => {
    if (!pedido) { setCalculo(SIN_CALCULAR); return; }
    let vigente = true;
    const de = { pedido, lineas: numeros.split(",").map(Number), cargos: claves.split(",") };
    const enLinea = deLineas.split(",");
    const espera = setTimeout(() => {
      api.post<unknown>(ruta, JSON.parse(pedido)).then(leer)
        .then((p) => { if (vigente) setCalculo({ ...de, previstos: p && { ...p, cargos: p.cargos.map((c, i) => ({ ...c, lineaId: enLinea[i] || null })) }, error: "" }); })
        .catch((e: Error) => { if (vigente) setCalculo({ ...de, previstos: null, error: e.message }); });
    }, 200);
    return () => { vigente = false; clearTimeout(espera); };
  }, [ruta, pedido, numeros, claves, deLineas, leer]);
  const olvidar = useCallback(() => setCalculo(SIN_CALCULAR), []);
  const { previstos } = calculo;
  return {
    previstos: pedido ? previstos : null, error: pedido ? calculo.error : "", alDia: calculo.pedido === pedido, olvidar,
    linea: (i) => previstos?.lineas[calculo.lineas.indexOf(i)], cargo: (suya) => previstos?.cargos[calculo.cargos.indexOf(suya)],
  };
}

/** Los cargos y abonos de un documento mientras se escribe. */
export interface ControlCargos {
  lista: CargoEscrito[];
  cambiar: (cambio: (antes: CargoEscrito[]) => CargoEscrito[]) => void;
  /** Los que se le añadirán solos al facturarlo. */
  enLaFactura: DatosCargo[];
  /** Los que la empresa aplica siempre al cliente. Null mientras no se sabe. */
  deSiempre: DatosCargo[] | null;
  /** Cómo queda con ellos. Null: no lleva ninguno, o aún no se sabe. */
  previstos: CargosPrevistos | null;
  linea: (i: number) => LineaCalculada | undefined;
  cargo: (clave: string) => CargoVenta | undefined;
  error: string;
  /** Lo calculado es de lo que hay escrito ahora. */
  alDia: boolean;
  /** Empieza con otro documento: con los que tiene o, si es nuevo, con los que la empresa aplique siempre al cliente que se elija. */
  empezar: (clienteId?: string, guardados?: CargoVenta[]) => void;
  /** Lo que se manda al guardar. Con `lineas`, si no se mandan todas. */
  cuerpo: (lineas?: { clave: string }[]) => ReturnType<typeof cuerpoDe>;
}

interface Opciones {
  clienteId: string;
  /** Quién lo paga: de él son el IVA, el recargo y los cargos que se añaden al facturar. */
  facturarAId?: string;
  /** Las líneas como se mandan. */
  lineas: LineaPorCalcular[];
  /** El día de los precios; vacío: hoy. */
  fecha?: string;
  /** Es una factura: también lleva los que van aparte y se aplican siempre. */
  esFactura?: boolean;
  recargoEquivalencia?: boolean;
  /** Los de las líneas ya no se reparten, porque hay algo facturado: su precio ya los lleva. */
  repartidos?: boolean;
  /** En la que está el documento. */
  moneda?: MonedaEnUso;
}

/** Los que la empresa aplica siempre a un cliente o, al comprar, a un proveedor, en la moneda del documento. Null mientras no se sabe. */
export function useCargosDeSiempre(clienteId: string, moneda: MonedaEnUso = EN_EUROS, de = "/ventas/cargos/cliente"): DatosCargo[] | null {
  const { divisa, cambio } = monedaParaCalcular(moneda);
  const ruta = clienteId && cambio !== null ? `${de}/${clienteId}${divisa ? `?divisa=${divisa}&cambio=${cambio}` : ""}` : "";
  const [suyos, setSuyos] = useState<{ de: string; lista: DatosCargo[] } | null>(null);
  useEffect(() => {
    if (!ruta) return;
    let vigente = true;
    api.get<DatosCargo[]>(ruta).then((l) => vigente && setSuyos({ de: ruta, lista: Array.isArray(l) ? l : [] })).catch(() => vigente && setSuyos(null));
    return () => { vigente = false; };
  }, [ruta]);
  return suyos && suyos.de === ruta ? suyos.lista : null;
}

/** Los que la empresa tiene guardados para elegirlos en un documento, en su moneda. */
export function useCargosGuardados(moneda: MonedaEnUso, activo = true, de = "/ventas/cargos/guardados"): DatosCargo[] {
  const { divisa, cambio } = monedaParaCalcular(moneda);
  const ruta = cambio === null || !activo ? "" : `${de}${divisa ? `?divisa=${divisa}&cambio=${cambio}` : ""}`;
  const [guardados, setGuardados] = useState<DatosCargo[]>([]);
  useEffect(() => {
    if (!ruta) return;
    let vigente = true;
    Promise.resolve(api.get<DatosCargo[]>(ruta)).then((l) => vigente && setGuardados(Array.isArray(l) ? l : [])).catch(() => vigente && setGuardados([]));
    return () => { vigente = false; };
  }, [ruta]);
  return guardados;
}

/** Los de siempre que siguen valiendo lo que valían, con lo que valen ahora. */
export const conLosDeHoy = (lista: CargoEscrito[], antes: DatosCargo[], ahora: DatosCargo[]): CargoEscrito[] => lista.map((c) => {
  if (!c.porDefecto) return c;
  const suyo = (de: DatosCargo[]) => de.find((d) => d.concepto === c.concepto && d.calculo === c.calculo);
  const [valia, vale] = [suyo(antes)?.valor, suyo(ahora)?.valor];
  return vale !== undefined && vale !== valia && Number(c.valor) === valia ? { ...c, valor: String(vale) } : c;
});

const leerPrevistos = (r: unknown) => (Array.isArray((r as CargosPrevistos | undefined)?.lineas) ? (r as CargosPrevistos) : null);

export function useCargosDocumento({ clienteId, facturarAId, lineas, fecha = "", esFactura = false, recargoEquivalencia = false, repartidos = false, moneda = EN_EUROS }: Opciones): ControlCargos {
  const deSiempre = useCargosDeSiempre(clienteId, moneda);
  // Los que se añaden al facturar son los de quien paga.
  const otroPaga = clienteId && facturarAId && facturarAId !== NINGUNO && facturarAId !== clienteId ? facturarAId : "";
  const delOtro = useCargosDeSiempre(otroPaga, moneda);
  const [puestos, setPuestos] = useState<Puestos>({ de: "", lista: [] });

  // Al elegir el cliente entran los suyos, y si se cambia, salen los del anterior. Los que se han escrito se quedan. Con otro cambio valen otra cosa.
  const leidos = useRef<DatosCargo[]>([]);
  useEffect(() => {
    if (!deSiempre) return;
    const antes = leidos.current;
    leidos.current = deSiempre;
    setPuestos((p) => (p.de === clienteId ? { ...p, lista: conLosDeHoy(p.lista, antes, deSiempre) } : { de: clienteId, lista: [...p.lista.filter((c) => !c.porDefecto), ...deSiempre.filter((c) => esFactura || vaEnLaMercancia(c)).map((c) => cargoEscrito({ ...c, porDefecto: true }))] }));
  }, [deSiempre, clienteId, esFactura]);

  const suyas = lineas.map((l, i) => ({ l, i })).filter(({ l }) => l.cantidad > 0 && (l.productoId || l.descripcion));
  const susClaves = suyas.map(({ l }) => l.clave);
  const utiles = losQueVan(puestos.lista, susClaves).filter((c) => !(repartidos && vaEnLaMercancia(c)));
  const pedido = clienteId && utiles.length > 0 && suyas.length > 0 && moneda.aplicado !== null
    ? JSON.stringify({ clienteId, facturarAId, fecha: fecha || null, recargoEquivalencia, ...monedaParaCalcular(moneda), lineas: suyas.map(({ l: { clave: _, ...l } }) => l), cargos: utiles.map((c) => ({ ...cuerpoCargo(c, susClaves), concepto: c.concepto.trim() || "Sin nombre" })) }) : "";
  const { olvidar, ...calculado } = useCalculoDeCargos({ ruta: "/ventas/cargos/calcular", pedido, lineas: suyas.map(({ i }) => i), cargos: utiles, leer: leerPrevistos });

  const cambiar = useCallback((cambio: (antes: CargoEscrito[]) => CargoEscrito[]) => setPuestos((p) => ({ ...p, lista: cambio(p.lista) })), []);
  const empezar = useCallback((de = "", guardados: CargoVenta[] = []) => { setPuestos({ de, lista: guardados.map(cargoEscrito) }); olvidar(); }, [olvidar]);
  const enLaFactura = useMemo(() => (esFactura ? [] : (otroPaga ? delOtro : deSiempre)?.filter((c) => !vaEnLaMercancia(c)) ?? []), [deSiempre, delOtro, otroPaga, esFactura]);
  return {
    ...calculado, lista: puestos.lista, cambiar, enLaFactura, deSiempre, empezar,
    cuerpo: (con) => cuerpoDe(puestos, clienteId, (con ?? lineas).map((l) => l.clave)),
  };
}

/** Lo que los cargos y abonos suman a cada unidad de una línea ya guardada: la diferencia entre su precio y el que se le puso. */
export const sumanAlPrecio = (precio: number | null, sinCargos: number | null | undefined) => (precio === null || sinCargos === null || sinCargos === undefined ? 0 : redondear(precio - sinCargos, 6));
