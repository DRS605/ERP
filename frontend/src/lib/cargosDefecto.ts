// Los cargos y abonos que la empresa aplica siempre a sus clientes (a todos, a los de un tipo o a uno) y los que guarda para elegirlos en cada documento.
import { cuerpoDetalle, suIvaEscrito, type DatosCargo } from "./cargosVenta";
import { traducidos, type EnIdiomas } from "./idiomas";

export type AmbitoCargo = "Global" | "TipoCliente" | "Cliente" | "AMano";
export const AMBITOS_CARGO: { valor: AmbitoCargo; nombre: string }[] = [{ valor: "Global", nombre: "Todos los clientes" }, { valor: "TipoCliente", nombre: "Tipo de cliente" }, { valor: "Cliente", nombre: "Cliente" },
  { valor: "AMano", nombre: "Solo a petición" }];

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
  f.destino === "Suplido" ? `Pago por cuenta del cliente con factura o recibo a su nombre, como unas tasas. Sin IVA, fuera de la base y sumado al total${f.ambito === "AMano" ? "" : " al facturar"}.`
    : f.destino === "Aparte" && f.ambito === "AMano" ? "Línea aparte, con su propio IVA."
    : f.destino === "Aparte" ? "Se añade al facturar en línea aparte, con su IVA. El presupuesto, el pedido y el albarán lo indican sin incluirlo."
    : `${f.destino === "EnElPrecio" ? `Incluido en el precio de cada artículo${f.ambito === "AMano" ? "" : " en el primer documento"}.` : "Coste interno: no se repercute al cliente y reduce el margen de los informes."}${
      f.calculo === "Importe" ? " El importe se reparte entre las líneas del documento." : f.calculo === "PorKilo" ? " Requiere el peso neto de los artículos."
        : f.calculo === "PorBulto" ? " Requiere las unidades por caja del artículo." : f.calculo === "PorPale" ? " Requiere las unidades por palé del artículo." : ""}`;
