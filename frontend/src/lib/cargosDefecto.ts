// Los cargos y abonos que la empresa aplica siempre a sus clientes (a todos, a los de un tipo o a uno) y los que guarda para elegirlos en cada documento.
import { cuerpoDetalle, suIvaEscrito, type DatosCargo } from "./cargosVenta";
import { traducidos, type EnIdiomas } from "./idiomas";

export type AmbitoCargo = "Global" | "TipoCliente" | "Cliente" | "AMano";
export const AMBITOS_CARGO: { valor: AmbitoCargo; nombre: string }[] = [{ valor: "Global", nombre: "A todos los clientes" }, { valor: "TipoCliente", nombre: "A los de un tipo" }, { valor: "Cliente", nombre: "A un cliente" },
  { valor: "AMano", nombre: "Solo cuando se elija en un documento" }];

/** GET /parametros/cargos-defecto */
export interface CargoDefecto extends DatosCargo {
  id: string;
  activo: boolean;
  orden: number;
  ambito: AmbitoCargo;
  tipoClienteDestino: string | null;
  clienteDestinoId: string | null;
  /** Cómo se llama en los documentos en otro idioma, por su código. */
  conceptoEnIdiomas?: EnIdiomas | null;
}

export interface FormularioCargo extends Omit<CargoDefecto, "id" | "valor" | "orden" | "activo" | "porDefecto" | "tipoClienteDestino" | "clienteDestinoId" | "conceptoEnIdiomas"> {
  conceptoEnIdiomas: EnIdiomas;
  valor: string;
  orden: string;
  tipoCliente: string;
  clienteId: string;
}
export const formularioCargo = (c: CargoDefecto | null, codigoIva: string): FormularioCargo => ({
  concepto: c?.concepto ?? "", conceptoEnIdiomas: c?.conceptoEnIdiomas ?? {}, valor: c ? String(c.valor) : "", calculo: c?.calculo ?? "Importe", esAbono: c?.esAbono ?? false, destino: c?.destino ?? "Aparte", reparto: c?.reparto ?? "PorImporte", base: c?.base ?? "Neto",
  codigoIva: c ? suIvaEscrito(c) : codigoIva, orden: c ? String(c.orden) : "", ambito: c?.ambito ?? "Global", tipoCliente: c?.tipoClienteDestino ?? "", clienteId: c?.clienteDestinoId ?? "",
  cuenta: c?.cuenta ?? "", acreedorId: c?.acreedorId ?? null, acreedorNombre: c?.acreedorNombre ?? null, sinComision: c?.sinComision ?? false,
});
export const cuerpoCargoDefecto = (f: FormularioCargo) => ({
  concepto: f.concepto.trim(), conceptoEnIdiomas: traducidos(f.conceptoEnIdiomas), valor: Number(f.valor) || 0, calculo: f.calculo, esAbono: f.esAbono, destino: f.destino, reparto: f.reparto, base: f.base, codigoIva: f.codigoIva, orden: Math.trunc(Number(f.orden)) || 0,
  ambito: f.ambito, tipoClienteDestino: f.ambito === "TipoCliente" ? f.tipoCliente || null : null, clienteDestinoId: f.ambito === "Cliente" ? f.clienteId || null : null,
  ...cuerpoDetalle(f),
});

/** Cuándo se aplica y qué ve el cliente. */
export const cuandoSeAplica = (f: Pick<DatosCargo, "destino" | "calculo"> & { ambito?: AmbitoCargo }) =>
  f.destino === "Suplido" ? `Es lo que se paga en nombre del cliente con una factura o un recibo a su nombre, como unas tasas. Va fuera de la base, sin IVA, y se suma al total${f.ambito === "AMano" ? "" : " al facturar"}.`
    : f.destino === "Aparte" && f.ambito === "AMano" ? "Va en una línea aparte, con su propio IVA."
    : f.destino === "Aparte" ? "Se añade al facturar, en una línea con su propio IVA. El presupuesto, el pedido y el albarán no lo llevan, pero avisan de que irá en la factura."
    : `${f.destino === "EnElPrecio" ? `Entra en el precio de cada artículo${f.ambito === "AMano" ? "" : " en el primer documento que se haga"}: el cliente ve el precio ya con él.` : "El cliente no lo ve ni lo paga: sube el coste de la mercancía y baja el margen que sale en los informes."}${
      f.calculo === "Importe" ? " El importe se reparte entre las líneas del documento." : f.calculo === "PorKilo" ? " Necesita el peso neto de los artículos."
        : f.calculo === "PorBulto" ? " Necesita saber cuántas unidades van en cada caja." : f.calculo === "PorPale" ? " Necesita saber cuántas unidades van en cada palé." : ""}`;
