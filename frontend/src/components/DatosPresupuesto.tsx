import type { ReactNode } from "react";
import { conFecha, diasEntre, type FormularioPresupuesto } from "../lib/presupuestos";
import { CampoAlmacen, CampoCentro, CampoComercial, CampoFormaPago, type MaestrosVenta } from "./CabeceraVenta";
import { CampoDivisa, type ControlDivisa } from "./CampoDivisa";
import { Campo } from "./Ficha";

interface Props {
  form: FormularioPresupuesto;
  poner: (cambio: Partial<FormularioPresupuesto>) => void;
  maestros: MaestrosVenta;
  /** Cómo paga el cliente si no se dice otra cosa. */
  formaPagoCliente?: string | null;
  personas: string[];
  /** El almacén con el que se guardó. */
  suAlmacen?: string;
  divisa: ControlDivisa;
  /** Con qué serie se numera uno nuevo, si se puede elegir. */
  serie?: ReactNode;
}

/** Hasta cuándo se mantiene lo que se ofrece, y cuántos días son. */
export function CampoValidez({ form, poner }: Pick<Props, "form" | "poner">) {
  const dias = diasEntre(form.fecha, form.validez);
  return (
    <Campo etiqueta="Válido hasta" id="pr_validez" error={dias !== null && dias < 0 ? "Anterior a la fecha del presupuesto." : null}>
      <input id="pr_validez" type="date" min={form.fecha} value={form.validez} onChange={(e) => poner({ validez: e.target.value })} />
      {dias !== null && dias >= 0 && <span className="dato-menor">{dias === 0 ? "Solo ese día" : dias === 1 ? "1 día" : `${dias} días`}</span>}
    </Campo>
  );
}

/** De un presupuesto: de cuándo es y hasta cuándo vale, a quién se dirige, para cuándo sería, quién lo vende y cómo se pagaría. */
export function CamposPresupuesto({ formaPagoCliente, personas, suAlmacen, divisa, serie, ...suyos }: Props) {
  const { form, poner } = suyos;
  return (
    <div className="rejilla">
      <Campo etiqueta="Fecha" id="pr_fecha"><input id="pr_fecha" type="date" value={form.fecha} onChange={(e) => poner(conFecha(form, e.target.value))} /></Campo>
      <CampoValidez form={form} poner={poner} />
      <Campo etiqueta="Referencia del cliente" id="pr_suya"><input id="pr_suya" maxLength={60} value={form.referencia} onChange={(e) => poner({ referencia: e.target.value })} /></Campo>
      <Campo etiqueta="A la atención de" id="pr_quien">
        <input id="pr_quien" maxLength={120} list="pr_personas" value={form.atencionDe} onChange={(e) => poner({ atencionDe: e.target.value })} />
        <datalist id="pr_personas">{personas.map((p) => <option key={p} value={p} />)}</datalist>
      </Campo>
      <Campo etiqueta="Plazo de entrega" id="pr_plazo"><input id="pr_plazo" maxLength={200} value={form.plazoEntrega} onChange={(e) => poner({ plazoEntrega: e.target.value })} /></Campo>
      <CampoAlmacen {...suyos} suAlmacen={suAlmacen} />
      <CampoComercial {...suyos} />
      <CampoFormaPago {...suyos} delCliente={formaPagoCliente} />
      <CampoDivisa {...suyos} divisa={divisa} />
      <CampoCentro {...suyos} />
      {serie}
    </div>
  );
}
