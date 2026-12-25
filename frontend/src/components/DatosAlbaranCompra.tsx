import type { ReactNode } from "react";
import type { AlbaranCompra, FormularioAlbaranCompra } from "../lib/albaranesCompra";
import { PORTES_COMPRA } from "../lib/comercioExterior";
import type { CondicionPortes } from "../lib/tipos";
import { conElSuyo, laDelProveedor, type MaestrosCompra } from "./CabeceraCompra";
import { CampoCentro } from "./CabeceraVenta";
import { CampoDivisa, type ControlDivisa } from "./CampoDivisa";
import { CamposViaje } from "./DatosAlbaran";
import { Campo, SelectorMaestro } from "./Ficha";

interface Props {
  form: FormularioAlbaranCompra;
  poner: (cambio: Partial<FormularioAlbaranCompra>) => void;
  maestros: MaestrosCompra;
  /** Lo que ya tenía el guardado: se ofrece aunque ahora esté de baja. */
  guardado?: Partial<AlbaranCompra>;
}

/** De un albarán de compra: cuándo entra, con qué número lo manda el proveedor, dónde queda y cómo se paga. */
export function CamposAlbaranCompra({ form, poner, maestros, guardado = {}, formaPagoProveedor, conPedidos, fechaFija, divisa, serie }: Props & {
  formaPagoProveedor?: string | null;
  /** Viene de algún pedido: sin elegir almacén, cada línea entra en el suyo. */
  conPedidos: boolean;
  /** Ya está en alguna factura. */
  fechaFija?: boolean;
  divisa: ControlDivisa;
  serie?: ReactNode;
}) {
  const almacenes = conElSuyo(maestros.almacenes, guardado.almacenId, guardado.almacenNombre);
  return (
    <div className="rejilla">
      <Campo etiqueta="Fecha de recepción" id="ac_fecha"><input id="ac_fecha" type="date" value={form.fecha} disabled={fechaFija} onChange={(e) => poner({ fecha: e.target.value })} /></Campo>
      <Campo etiqueta="Nº de albarán del proveedor" id="ac_ref"><input id="ac_ref" maxLength={60} value={form.referencia} onChange={(e) => poner({ referencia: e.target.value })} /></Campo>
      {(almacenes.length > 1 || (!form.almacenId && almacenes.length > 0)) && (
        <Campo etiqueta="Almacén" id="ac_almacen">
          <SelectorMaestro id="ac_almacen" valor={form.almacenId} opciones={almacenes} onCambio={(almacenId) => poner({ almacenId })} vacioTexto={conPedidos ? "Según pedido" : "Sin asignar"} />
        </Campo>
      )}
      <Campo etiqueta="Forma de pago" id="ac_pago">
        <SelectorMaestro id="ac_pago" valor={form.formaPagoId} opciones={conElSuyo(maestros.formasPago, guardado.formaPagoId, guardado.formaPagoNombre)} onCambio={(formaPagoId) => poner({ formaPagoId })} vacioTexto={laDelProveedor(formaPagoProveedor)} />
      </Campo>
      <CampoDivisa form={form} poner={poner} maestros={maestros} divisa={divisa} />
      <CampoCentro form={form} poner={poner} maestros={maestros} />
      {serie}
    </div>
  );
}

/** Quién trae la mercancía, en qué condiciones y cuánto abulta. */
export function CamposTransporteCompra({ form, poner, maestros, guardado = {} }: Props) {
  return (
    <div className="rejilla">
      <Campo etiqueta="Transportista" id="ac_transp" ancho={3}>
        <SelectorMaestro id="ac_transp" valor={form.transportistaId} opciones={conElSuyo(maestros.transportistas, guardado.transportistaId, guardado.transportistaNombre)} onCambio={(transportistaId) => poner({ transportistaId })} vacioTexto="Sin transportista" />
      </Campo>
      <Campo etiqueta="Portes" id="ac_portes" ancho={3}>
        <select id="ac_portes" value={form.portes} onChange={(e) => poner({ portes: e.target.value as CondicionPortes })}>{PORTES_COMPRA.map((p) => <option key={p.valor} value={p.valor}>{p.nombre}</option>)}</select>
      </Campo>
      <CamposViaje form={form} poner={poner} maestros={maestros} />
    </div>
  );
}
