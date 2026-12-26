// Los conceptos adicionales que la empresa aplica siempre (a todos, a los de un tipo o a uno) y los que guarda para elegirlos en cada documento: los de venta, a sus clientes, y los de compra, a sus proveedores.
import { cuerpoDetalle, DESTINOS_CARGO, suIvaEscrito, type DatosCargo, type DestinoCargo } from "./cargosVenta";
import { DESTINOS_COMPRA, detalleDeCompra } from "./conceptosCompra";
import { traducidos, type EnIdiomas } from "./idiomas";

export type AmbitoCargo = "Global" | "TipoCliente" | "Cliente" | "TipoProveedor" | "Proveedor" | "AMano";
/** Lo que cambia entre los de venta y los de compra. */
export interface ModuloConceptos {
  compra: boolean;
  /** Dónde se leen y se guardan. */
  api: string;
  /** Su pantalla. */
  ruta: string;
  destinos: { valor: DestinoCargo; nombre: string }[];
  ambitos: { valor: AmbitoCargo; nombre: string }[];
  /** A quién se aplican. */
  tercero: { nombre: "cliente" | "proveedor"; clase: "Cliente" | "Proveedor"; api: string };
}
const ambitosDe = (clase: "Cliente" | "Proveedor", todos: string): ModuloConceptos["ambitos"] => [
  { valor: "Global", nombre: todos }, { valor: `Tipo${clase}`, nombre: `Tipo de ${clase.toLowerCase()}` }, { valor: clase, nombre: clase }, { valor: "AMano", nombre: "Solo a petición" },
];
export const CONCEPTOS_VENTA: ModuloConceptos = {
  compra: false, api: "/parametros/cargos-defecto", ruta: "/cargos-abonos", destinos: DESTINOS_CARGO, ambitos: ambitosDe("Cliente", "Todos los clientes"), tercero: { nombre: "cliente", clase: "Cliente", api: "/clientes" },
};
export const CONCEPTOS_COMPRA: ModuloConceptos = {
  compra: true, api: "/parametros/conceptos-compra", ruta: "/conceptos-compra", destinos: DESTINOS_COMPRA, ambitos: ambitosDe("Proveedor", "Todos los proveedores"), tercero: { nombre: "proveedor", clase: "Proveedor", api: "/proveedores" },
};

/** GET /parametros/cargos-defecto o /parametros/conceptos-compra */
export interface CargoDefecto extends DatosCargo {
  id: string;
  activo: boolean;
  orden: number;
  ambito: AmbitoCargo;
  tipoClienteDestino?: string | null;
  clienteDestinoId?: string | null;
  tipoProveedorDestino?: string | null;
  proveedorDestinoId?: string | null;
  /** El artículo o la familia a los que se limita: entra en cada una de sus líneas. Sin ellos, es de todo el documento. */
  productoId?: string | null;
  productoNombre?: string | null;
  familiaId?: string | null;
  familiaNombre?: string | null;
  /** Cómo se llama en los documentos en otro idioma, por su código. */
  conceptoEnIdiomas?: EnIdiomas | null;
}

/** El tipo de cliente o de proveedor al que se aplica. */
export const tipoDe = (c: CargoDefecto | null) => c?.tipoClienteDestino ?? c?.tipoProveedorDestino ?? "";
/** El cliente o el proveedor al que se aplica. */
export const terceroDe = (c: CargoDefecto | null) => c?.clienteDestinoId ?? c?.proveedorDestinoId ?? "";

/** De qué es cada uno: de todo el documento, o de las líneas de un artículo o de una familia. */
export type AlcanceCargo = "Documento" | "Articulo" | "Familia";
export const ALCANCES_CARGO: { valor: AlcanceCargo; nombre: string }[] = [
  { valor: "Documento", nombre: "Documento completo" }, { valor: "Articulo", nombre: "Líneas de un artículo" }, { valor: "Familia", nombre: "Líneas de una familia" },
];
/** Solo se limita a unos artículos uno que se aplica automáticamente, y un suplido no es de ninguno. */
export const admiteAlcance = (f: Pick<FormularioCargo, "ambito" | "destino">) => f.ambito !== "AMano" && f.destino !== "Suplido";
export const esDeLinea = (f: Pick<FormularioCargo, "ambito" | "destino" | "alcance">) => admiteAlcance(f) && f.alcance !== "Documento";

export interface FormularioCargo extends Omit<CargoDefecto, "id" | "valor" | "orden" | "activo" | "porDefecto" | "tipoClienteDestino" | "clienteDestinoId" | "tipoProveedorDestino" | "proveedorDestinoId" | "productoId" | "familiaId" | "conceptoEnIdiomas"> {
  alcance: AlcanceCargo;
  productoId: string;
  familiaId: string;
  conceptoEnIdiomas: EnIdiomas;
  valor: string;
  orden: string;
  tipo: string;
  terceroId: string;
}
export const formularioCargo = (c: CargoDefecto | null, codigoIva: string): FormularioCargo => ({
  concepto: c?.concepto ?? "", conceptoEnIdiomas: c?.conceptoEnIdiomas ?? {}, valor: c ? String(c.valor) : "", calculo: c?.calculo ?? "Importe", esAbono: c?.esAbono ?? false, destino: c?.destino ?? "Aparte", reparto: c?.reparto ?? "PorImporte", base: c?.base ?? "Neto",
  codigoIva: c ? suIvaEscrito(c) ?? "" : codigoIva, orden: c ? String(c.orden) : "", ambito: c?.ambito ?? "Global", tipo: tipoDe(c), terceroId: terceroDe(c),
  alcance: c?.productoId ? "Articulo" : c?.familiaId ? "Familia" : "Documento", productoId: c?.productoId ?? "", productoNombre: c?.productoNombre, familiaId: c?.familiaId ?? "", familiaNombre: c?.familiaNombre,
  // Lo que se paga aparte al comprar es parte de lo que cuesta la mercancía, si no se dice otra cosa.
  cuenta: c?.cuenta ?? "", acreedorId: c?.acreedorId ?? null, acreedorNombre: c?.acreedorNombre ?? null, sinComision: c?.sinComision ?? false, enCoste: c?.enCoste ?? true,
});
export const cuerpoCargoDefecto = (f: FormularioCargo, modulo: ModuloConceptos = CONCEPTOS_VENTA) => ({
  concepto: f.concepto.trim(), conceptoEnIdiomas: traducidos(f.conceptoEnIdiomas), valor: Number(f.valor) || 0, calculo: f.calculo, esAbono: f.esAbono, destino: f.destino, reparto: f.reparto, base: f.base, codigoIva: f.codigoIva, orden: Math.trunc(Number(f.orden)) || 0,
  ambito: f.ambito, ...aQuien(f, modulo),
  productoId: esDeLinea(f) && f.alcance === "Articulo" ? f.productoId || null : null, familiaId: esDeLinea(f) && f.alcance === "Familia" ? f.familiaId || null : null,
  ...(modulo.compra ? { codigoIva: (f.destino === "Aparte" && f.codigoIva) || null, ...detalleDeCompra(f) } : cuerpoDetalle(f)),
});
function aQuien(f: FormularioCargo, { tercero: { clase } }: ModuloConceptos) {
  const [tipo, tercero] = [f.ambito === `Tipo${clase}` ? f.tipo || null : null, f.ambito === clase ? f.terceroId || null : null];
  return clase === "Cliente" ? { tipoClienteDestino: tipo, clienteDestinoId: tercero } : { tipoProveedorDestino: tipo, proveedorDestinoId: tercero };
}

const REQUISITOS: Partial<Record<DatosCargo["calculo"], string>> = {
  Importe: " El importe se reparte entre las líneas del documento.", PorKilo: " Requiere el peso neto de los artículos.", PorBulto: " Requiere las unidades por caja del artículo.", PorPale: " Requiere las unidades por palé del artículo.",
};
const DE_LINEA = " El importe se aplica una vez por línea.";
const requisitos = (calculo: DatosCargo["calculo"], deLinea?: boolean) => (deLinea && calculo === "Importe" ? DE_LINEA : REQUISITOS[calculo] ?? "");
/** Qué hace uno de compra en el pedido y en lo que cuesta la mercancía. Vacío si ya lo dice su destino. */
export const enLaCompra = (f: Pick<DatosCargo, "destino" | "calculo"> & { deLinea?: boolean }) =>
  f.destino === "Aparte" ? (f.deLinea && f.calculo === "Importe" ? DE_LINEA.trim() : "")
    : `${f.destino === "EnElPrecio" ? "Incluido en el precio de cada artículo." : "No figura en el pedido. Incrementa el coste de entrada de la mercancía."}${requisitos(f.calculo, f.deLinea)}`;

/** Cuándo se aplica uno de venta y qué ve el cliente. */
export const cuandoSeAplica = (f: Pick<DatosCargo, "destino" | "calculo"> & { ambito?: AmbitoCargo; deLinea?: boolean }) =>
  f.destino === "Suplido" ? `Pago por cuenta del cliente con factura o recibo a su nombre, como unas tasas. Sin IVA, fuera de la base y sumado al total${f.ambito === "AMano" ? "" : " al facturar"}.`
    : f.destino === "Aparte" && f.ambito === "AMano" ? "Línea aparte, con su propio IVA."
    : f.destino === "Aparte" ? "Se añade al facturar en línea aparte, con su IVA. El presupuesto, el pedido y el albarán lo indican sin incluirlo." + (f.deLinea && f.calculo === "Importe" ? DE_LINEA : "")
    : `${f.destino === "EnElPrecio" ? `Incluido en el precio de cada artículo${f.ambito === "AMano" ? "" : " en el primer documento"}.` : "Coste interno: no se repercute al cliente y reduce el margen de los informes."}${requisitos(f.calculo, f.deLinea)}`;
