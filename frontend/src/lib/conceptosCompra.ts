// Los conceptos adicionales de un pedido de compra (portes, envases, seguro, descuentos, el flete de otro proveedor…): lo que cambia respecto a los de un documento de venta.
import { cargoEscrito, cargoNuevo, losQueVan, useCalculoDeCargos, type CargoEscrito, type CargosPrevistos, type CargoVenta, type ControlCargos, type DestinoCargo } from "./cargosVenta";
import { esEuro, type MonedaEnUso } from "./moneda";
import type { LineaPedido, TotalesPedido } from "./pedidosCompra";

/** Uno de un pedido guardado o calculado, con lo que suma. */
export interface ConceptoCompra extends CargoVenta {
  /** Está en alguna factura del proveedor. */
  facturado?: boolean;
  /** Se ha facturado o está repartido en mercancía recibida: ni cambia ni se quita. */
  fijado?: boolean;
}

export const DESTINOS_COMPRA: { valor: DestinoCargo; nombre: string }[] = [
  { valor: "Aparte", nombre: "Línea aparte" }, { valor: "EnElPrecio", nombre: "Incluido en el precio" }, { valor: "SoloCoste", nombre: "Coste de terceros" },
];

/** @param enCoste Sin nada recibido, lo que se añade es parte de lo que cuesta la mercancía; después ya no puede entrar en ella. */
export const conceptoCompraNuevo = (enCoste: boolean, deLinea?: string): CargoEscrito => ({ ...cargoNuevo("", deLinea), enCoste });
export const conceptoEscrito = (c: ConceptoCompra): CargoEscrito => ({
  ...cargoEscrito(c), guardado: c.id, enCoste: !!c.enCoste, ...(c.fijado && { fijo: { por: c.facturado ? "Facturado" : "Repartido en recepciones", importe: c.importe } }),
});
/** Los de otro pedido, para repetirlo. @param clave La de cada línea de aquel en el nuevo. */
export const copiaDeConceptos = (conceptos: ConceptoCompra[] | null | undefined, clave: (lineaId: string) => string | undefined): CargoEscrito[] =>
  (conceptos ?? []).map((c) => ({ ...conceptoEscrito({ ...c, fijado: false }), guardado: undefined, deLinea: c.lineaId ? clave(c.lineaId) : undefined }));

/** Lo que se manda de ellos: la cuenta es de los que tienen línea propia y el acreedor, de lo que factura otro. @param lineas Las claves de las líneas con las que van. */
export const cuerpoConceptos = (lista: CargoEscrito[], lineas: string[]) => losQueVan(lista, lineas).map((c) => ({
  id: c.guardado, concepto: c.concepto.trim(), valor: Number(c.valor) || 0, codigoIva: c.codigoIva || null, esAbono: c.esAbono, calculo: c.calculo, destino: c.destino, reparto: c.reparto, base: c.base, porDefecto: !!c.porDefecto,
  cuenta: (c.destino === "Aparte" && c.cuenta?.trim()) || null, acreedorId: (c.destino === "SoloCoste" && c.acreedorId) || null, enCoste: c.destino === "Aparte" && !!c.enCoste, linea: c.deLinea ? lineas.indexOf(c.deLinea) + 1 : null,
}));

interface Previstos extends Omit<CargosPrevistos, "totales"> { totales: TotalesPedido }
/** Los de un pedido mientras se escribe. */
export interface ControlConceptosCompra extends Pick<ControlCargos, "lista" | "cambiar" | "enLaFactura" | "linea" | "cargo" | "error" | "alDia"> {
  previstos: Previstos | null;
  /** Uno nuevo puede entrar en el coste de la mercancía: no se ha recibido nada. */
  enCoste: boolean;
}
/** Una línea del pedido que se está escribiendo: su puesto, su clave y lo que se manda de ella. */
export interface LineaCompraPorCalcular { i: number; clave: string; cuerpo: object }

/** Lo que contesta la API, como lo de ventas. */
function leer(respuesta: unknown): Previstos | null {
  const p = respuesta as { lineas?: LineaPedido[]; conceptos: ConceptoCompra[]; netoLineas: number; totales: TotalesPedido; avisos: string[] } | undefined;
  return !Array.isArray(p?.lineas) ? null : {
    lineas: p.lineas.map((l) => ({ precioUnitario: l.precioUnitario, base: l.importe, coste: l.costeUnitario ?? l.precioUnitario, cargos: l.conceptos ?? [] })),
    cargos: p.conceptos, netoLineas: p.netoLineas, totales: p.totales, avisos: p.avisos,
  };
}

export function useConceptosCompra({ lista, cambiar, pedidoId, proveedorId, lineas, fecha, moneda, conMovimiento = false }: {
  lista: CargoEscrito[];
  cambiar: ControlCargos["cambiar"];
  /** El que se cambia. Sin él, es nuevo. */
  pedidoId?: string;
  proveedorId?: string | null;
  lineas: LineaCompraPorCalcular[];
  fecha: string;
  moneda: MonedaEnUso;
  conMovimiento?: boolean;
}): ControlConceptosCompra {
  const claves = lineas.map((l) => l.clave);
  const utiles = losQueVan(lista, claves);
  const pedido = utiles.length > 0 && lineas.length > 0 && moneda.aplicado !== null ? JSON.stringify({
    pedidoId: pedidoId ?? null, proveedorId: proveedorId || null, fecha: fecha || null, divisa: moneda.divisa, cambio: esEuro(moneda.divisa) ? null : moneda.aplicado,
    lineas: lineas.map((l) => l.cuerpo), conceptos: cuerpoConceptos(utiles, claves).map((c) => ({ ...c, concepto: c.concepto || "Sin nombre" })),
  }) : "";
  const { olvidar: _, previstos, ...calculado } = useCalculoDeCargos({ ruta: "/compras/conceptos/calcular", pedido, lineas: lineas.map((l) => l.i), cargos: utiles, leer });
  return { ...calculado, previstos: previstos as Previstos | null, lista, cambiar, enLaFactura: [], enCoste: !conMovimiento };
}
