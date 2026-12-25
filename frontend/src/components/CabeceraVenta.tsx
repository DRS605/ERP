import { useEffect, useState } from "react";
import { leerAlmacenes } from "../lib/almacenes";
import { laDelCliente, type CabeceraVenta } from "../lib/cabeceraVenta";
import { useCentrosCoste } from "../lib/centrosCoste";
import { api } from "../lib/cliente";
import { INCOTERMS, PORTES } from "../lib/comercioExterior";
import { leerDivisas, type DivisaConCambio } from "../lib/divisas";
import type { FormaPago } from "../lib/formasPago";
import type { Almacen } from "../lib/movimientosStock";
import type { CondicionPortes, Opcion } from "../lib/tipos";
import type { Transportista } from "../lib/transportistas";
import { SelectorCentroCoste } from "./CentroCoste";
import { DireccionEnvio } from "./DireccionEnvio";
import { Campo, SelectorMaestro } from "./Ficha";

export type MaestrosVenta = ReturnType<typeof useMaestrosVenta>;
export interface PropsCabecera {
  form: CabeceraVenta;
  poner: (cambio: Partial<CabeceraVenta>) => void;
  maestros: MaestrosVenta;
}
/** Un campo suelto: vale para cualquier formulario que lo tenga. */
type De<K extends keyof CabeceraVenta> = Omit<PropsCabecera, "form"> & { form: Pick<CabeceraVenta, K> };

/** Los maestros que se eligen en la cabecera de un documento de venta. */
export function useMaestrosVenta(activo: boolean) {
  const [comerciales, setComerciales] = useState<Opcion[]>([]);
  const [transportistas, setTransportistas] = useState<Transportista[]>([]);
  const [almacenes, setAlmacenes] = useState<Almacen[]>([]);
  const [formasPago, setFormasPago] = useState<FormaPago[]>([]);
  const [divisas, setDivisas] = useState<DivisaConCambio[]>([]);
  const centros = useCentrosCoste();
  useEffect(() => {
    if (!activo) return;
    api.get<Opcion[]>("/comerciales").then((l) => setComerciales(Array.isArray(l) ? l : [])).catch(() => undefined);
    api.get<Transportista[]>("/transportistas").then((l) => setTransportistas(Array.isArray(l) ? l : [])).catch(() => undefined);
    api.get<FormaPago[]>("/formas-pago?uso=cobros").then((l) => setFormasPago(Array.isArray(l) ? l : [])).catch(() => undefined);
    void leerDivisas().then(setDivisas);
    void leerAlmacenes().then(setAlmacenes);
  }, [activo]);
  return { comerciales, transportistas, almacenes, centros, formasPago, divisas };
}

/** De dónde sale. Con un solo almacén no hay nada que elegir. */
export function CampoAlmacen({ form, poner, maestros: { almacenes }, suAlmacen = "", obligado, fijo }: De<"almacenId"> & {
  /** El almacén con el que se guardó: se ofrece aunque ya no sirva ventas. */
  suAlmacen?: string;
  /** Se cambia por otro, pero ya no se deja sin decir. */
  obligado?: boolean;
  fijo?: boolean;
}) {
  const elegibles = almacenes.filter((a) => a.id === form.almacenId || a.id === suAlmacen || (a.sirveVentas !== false && !a.bloqueado && a.tipo !== "Transito"));
  return almacenes.length < 2 ? null : (
    <Campo etiqueta="Almacén" id="dv_almacen">
      <select id="dv_almacen" value={form.almacenId} disabled={fijo} onChange={(e) => poner({ almacenId: e.target.value })}>
        {!obligado && <option value="">Automático</option>}
        {elegibles.map((a) => <option key={a.id} value={a.id}>{a.nombre}</option>)}
      </select>
    </Campo>
  );
}

export function CampoComercial({ form, poner, maestros: { comerciales } }: PropsCabecera) {
  return <Campo etiqueta="Comercial" id="dv_comercial"><SelectorMaestro id="dv_comercial" valor={form.comercialId} opciones={comerciales} onCambio={(comercialId) => poner({ comercialId })} vacioTexto="Sin comercial" /></Campo>;
}

/** Cómo se paga. Sin decirlo, como paga siempre el cliente al que se factura. */
export function CampoFormaPago({ form, poner, maestros: { formasPago }, delCliente }: PropsCabecera & { delCliente?: string | null }) {
  return <Campo etiqueta="Forma de pago" id="dv_pago"><SelectorMaestro id="dv_pago" valor={form.formaPagoId} opciones={formasPago} onCambio={(formaPagoId) => poner({ formaPagoId })} vacioTexto={laDelCliente(delCliente, !!form.facturarAId)} /></Campo>;
}

export function CampoCentro({ form, poner, maestros: { centros } }: Omit<De<"centroCosteId">, "maestros"> & { maestros: Pick<MaestrosVenta, "centros"> }) {
  return centros.length === 0 && !form.centroCosteId ? null : (
    <Campo etiqueta="Centro de coste" id="dv_centro"><SelectorCentroCoste id="dv_centro" centros={centros} valor={form.centroCosteId} onCambio={(centroCosteId) => poner({ centroCosteId })} vacio="Según artículo" /></Campo>
  );
}

/** Adónde va, quién lo lleva y quién paga los portes. */
export function CamposDestino({ form, poner, maestros: { transportistas }, direcciones }: PropsCabecera & { direcciones: string[] }) {
  return (
    <>
      <Campo etiqueta="Dirección de envío" id="dv_dir" ancho={6}><DireccionEnvio id="dv_dir" valor={form.direccionEnvio} direcciones={direcciones} onCambio={(direccionEnvio) => poner({ direccionEnvio })} /></Campo>
      <Campo etiqueta="Transportista" id="dv_transp" ancho={3}><SelectorMaestro id="dv_transp" valor={form.transportistaId} opciones={transportistas} onCambio={(transportistaId) => poner({ transportistaId })} vacioTexto="Sin transportista" /></Campo>
      <Campo etiqueta="Portes" id="dv_portes" ancho={3}>
        <select id="dv_portes" value={form.portes} onChange={(e) => poner({ portes: e.target.value as CondicionPortes })}>{PORTES.map((p) => <option key={p.valor} value={p.valor}>{p.nombre}</option>)}</select>
      </Campo>
    </>
  );
}

export function CampoIncoterm({ form, poner, ancho }: { form: Pick<CabeceraVenta, "incoterm">; poner: (cambio: { incoterm: string }) => void; ancho?: 2 | 3 }) {
  return (
    <Campo etiqueta="Incoterm" id="dv_incoterm" ancho={ancho}>
      <select id="dv_incoterm" value={form.incoterm} onChange={(e) => poner({ incoterm: e.target.value })}>
        <option value="">Sin Incoterm</option>
        {INCOTERMS.map((i) => <option key={i.codigo} value={i.codigo}>{i.codigo} · {i.nombre}</option>)}
      </select>
    </Campo>
  );
}

/** Adónde va, quién lo lleva y en qué condiciones. */
export const CamposEnvio = ({ direcciones, ...suyos }: PropsCabecera & { direcciones: string[] }) => (
  <div className="rejilla"><CamposDestino {...suyos} direcciones={direcciones} /><CampoIncoterm {...suyos} ancho={3} /></div>
);

/** @param salen Dónde se leen las observaciones: «en el albarán y en su factura». */
export function CamposNotas({ form, poner, salen }: { form: Pick<CabeceraVenta, "observaciones" | "notasInternas">; poner: (cambio: { observaciones: string } | { notasInternas: string }) => void; salen: string }) {
  return (
    <div className="rejilla">
      <Campo etiqueta={`Observaciones ${salen}`} id="dv_obs" ancho={6}><textarea id="dv_obs" rows={5} value={form.observaciones} onChange={(e) => poner({ observaciones: e.target.value })} /></Campo>
      <Campo etiqueta="Notas internas" id="dv_notas" ancho={6}><textarea id="dv_notas" rows={5} value={form.notasInternas} onChange={(e) => poner({ notasInternas: e.target.value })} /></Campo>
    </div>
  );
}

/** El Incoterm con su nombre: «FCA · Franco transportista». */
export const nombreIncoterm = (codigo: string | null) => codigo && `${codigo} · ${INCOTERMS.find((i) => i.codigo === codigo)?.nombre ?? ""}`.replace(/ · $/, "");
