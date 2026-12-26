// Los conceptos adicionales de un pedido o de un albarán de compra (portes, envases, seguro, descuentos, el flete de otro proveedor…): lo que cambia respecto a los de un documento de venta.
import { useEffect, useRef } from "react";
import {
  cargoEscrito, cargoNuevo, conLosDeHoy, conLosDeOtro, losQueVan, useCalculoDeCargos, useCargosDeArticulos, useCargosDeLinea, useCargosDeSiempre, type CargoEscrito, type CargosPrevistos, type CargoVenta, type ControlCargos, type DatosCargo, type DestinoCargo,
} from "./cargosVenta";
import { esEuro, type MonedaEnUso } from "./moneda";
import type { LineaEscrita, LineaPedido, TotalesPedido } from "./pedidosCompra";

/** Uno de un documento guardado o calculado, con lo que suma. */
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
  ...cargoEscrito(c), guardado: c.id, ...(c.fijado && { fijo: { por: c.facturado ? "Facturado" : "Repartido en recepciones", importe: c.importe } }),
});
/** Los de otro pedido, para repetirlo. @param clave La de cada línea de aquel en el nuevo. */
export const copiaDeConceptos = (conceptos: ConceptoCompra[] | null | undefined, clave: (lineaId: string) => string | undefined): CargoEscrito[] =>
  (conceptos ?? []).map((c) => ({ ...conceptoEscrito({ ...c, fijado: false }), guardado: undefined, deLinea: c.lineaId ? clave(c.lineaId) : undefined }));

/** Lo que uno tiene además de cuánto es: la cuenta es de los que tienen línea propia y el acreedor, de lo que factura otro. */
export const detalleDeCompra = (c: Pick<DatosCargo, "destino" | "cuenta" | "acreedorId" | "enCoste">) =>
  ({ cuenta: (c.destino === "Aparte" && c.cuenta?.trim()) || null, acreedorId: (c.destino === "SoloCoste" && c.acreedorId) || null, enCoste: c.destino === "Aparte" && !!c.enCoste });
/** Lo que se manda de ellos. @param lineas Las claves de las líneas con las que van. */
export const cuerpoConceptos = (lista: CargoEscrito[], lineas: string[]) => losQueVan(lista, lineas).map((c) => ({
  id: c.guardado, concepto: c.concepto.trim(), valor: Number(c.valor) || 0, codigoIva: c.codigoIva || null, esAbono: c.esAbono, calculo: c.calculo, destino: c.destino, reparto: c.reparto, base: c.base, porDefecto: !!c.porDefecto,
  ...detalleDeCompra(c), linea: c.deLinea ? lineas.indexOf(c.deLinea) + 1 : null,
}));

interface Previstos extends Omit<CargosPrevistos, "totales"> { totales: TotalesPedido }
/** Los de un pedido o un albarán mientras se escribe. */
export interface ControlConceptosCompra extends Pick<ControlCargos, "lista" | "cambiar" | "enLaFactura" | "linea" | "cargo" | "error" | "alDia"> {
  previstos: Previstos | null;
  /** Uno nuevo puede entrar en el coste de la mercancía: no se ha recibido nada. */
  enCoste: boolean;
}
/** Una línea del documento que se está escribiendo: su puesto, su clave y lo que se manda de ella. */
export interface LineaCompraPorCalcular { i: number; clave: string; cuerpo: object }

/** Lo que contesta la API, como lo de ventas. */
function leer(respuesta: unknown): Previstos | null {
  const p = respuesta as { lineas?: LineaPedido[]; conceptos: ConceptoCompra[]; netoLineas: number; totales: TotalesPedido; avisos: string[] } | undefined;
  return !Array.isArray(p?.lineas) ? null : {
    lineas: p.lineas.map((l) => ({ precioUnitario: l.precioUnitario, base: l.importe, coste: l.costeUnitario ?? l.precioUnitario, cargos: l.conceptos ?? [] })),
    cargos: p.conceptos, netoLineas: p.netoLineas, totales: p.totales, avisos: p.avisos,
  };
}

/** Los documentos de compra que llevan conceptos adicionales: dónde se calculan y cómo se dice cuál es. */
const CALCULOS = { pedido: { ruta: "/compras/conceptos/calcular", id: "pedidoId" }, albaran: { ruta: "/compras/albaranes/calcular", id: "albaranId" } };

/** @param siempre Se calcula aunque no se haya escrito ninguno: las líneas pueden traerlos de su pedido. */
export function useConceptosCompra({ de = "pedido", lista, cambiar, documentoId, proveedorId, lineas, fecha, moneda, conMovimiento = false, siempre = false }: {
  de?: keyof typeof CALCULOS;
  siempre?: boolean;
  lista: CargoEscrito[];
  cambiar: ControlCargos["cambiar"];
  /** El que se cambia. Sin él, es nuevo. */
  documentoId?: string;
  proveedorId?: string | null;
  lineas: LineaCompraPorCalcular[];
  fecha: string;
  moneda: MonedaEnUso;
  conMovimiento?: boolean;
}): ControlConceptosCompra {
  const claves = lineas.map((l) => l.clave);
  const utiles = losQueVan(lista, claves);
  const pedido = (siempre || utiles.length > 0) && lineas.length > 0 && moneda.aplicado !== null ? JSON.stringify({
    [CALCULOS[de].id]: documentoId ?? null, proveedorId: proveedorId || null, fecha: fecha || null, divisa: moneda.divisa, cambio: esEuro(moneda.divisa) ? null : moneda.aplicado,
    lineas: lineas.map((l) => l.cuerpo), conceptos: cuerpoConceptos(utiles, claves).map((c) => ({ ...c, concepto: c.concepto || "Sin nombre" })),
  }) : "";
  const { olvidar: _, previstos, ...calculado } = useCalculoDeCargos({ ruta: CALCULOS[de].ruta, pedido, lineas: lineas.map((l) => l.i), cargos: utiles, leer });
  return { ...calculado, previstos: previstos as Previstos | null, lista, cambiar, enLaFactura: [], enCoste: !conMovimiento };
}

/**
 * Los que la empresa añade siempre a los pedidos de un proveedor entran al elegirlo y, si se cambia, salen los del anterior. Los que se han escrito se quedan. Con otro cambio valen otra cosa.
 * @param quien El proveedor; el identificador a ceros si no tiene ficha. Vacío: aún no se ha elegido, o el documento no los lleva.
 * @returns Si ya se saben. Mientras no, los pone el servidor.
 */
export function useConceptosDeSiempre(quien: string, moneda: MonedaEnUso, cambiar: ControlCargos["cambiar"]): boolean {
  const suyos = useCargosDeSiempre(quien, moneda, "/compras/conceptos/proveedor");
  const puestos = useRef<{ de: string; lista: DatosCargo[] }>({ de: "", lista: [] });
  useEffect(() => {
    if (!quien && puestos.current.de) {
      puestos.current = { de: "", lista: [] };
      cambiar((lista) => conLosDeOtro(lista, []));
    }
    if (!suyos) return;
    const antes = puestos.current;
    puestos.current = { de: quien, lista: suyos };
    cambiar((lista) => (antes.de === quien ? conLosDeHoy(lista, antes.lista, suyos) : conLosDeOtro(lista, suyos)));
  }, [suyos, quien, cambiar]);
  return suyos !== null;
}

/**
 * Los que la empresa añade siempre a un artículo o a su familia entran en su línea al escribirla. Lo que viene de un pedido ya trae los que se acordaron en él.
 * @param quien Como en los de todo el documento. Vacío también si ya no se le añade ninguno.
 * @returns Lo que se manda de ellos: los escritos y, en las líneas de las que aún no se saben, los que ponga el servidor.
 */
export function useConceptosDeArticulos({ quien, lineas, moneda, cambiar }: { quien: string; lineas: (LineaEscrita & { guardada?: unknown; dePedido?: unknown })[]; moneda: MonedaEnUso; cambiar: ControlCargos["cambiar"] }) {
  const nuevas = lineas.filter((l) => !l.dePedido).map((l) => ({ clave: l.clave, productoId: l.productoId, conSusCargos: !!l.guardada }));
  const suyos = useCargosDeArticulos(quien, nuevas.map((l) => l.productoId), moneda, "/compras/conceptos/proveedor");
  const { conLosQueFaltan } = useCargosDeLinea({ quien, lineas: nuevas, suyos, vale: () => true, cambiar });
  return (conceptos: ReturnType<typeof cuerpoConceptos>) => conLosQueFaltan(conceptos, lineas.map((l) => l.clave));
}
