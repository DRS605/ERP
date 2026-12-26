import type { ReactNode } from "react";
import { CAUSAS_DEVOLUCION_COMPRA, COMPENSACIONES, type CausaDevolucionCompra, type CompensacionDevolucion, type DevolucionCompra, type FormularioDevolucionCompra } from "../lib/devolucionesCompra";
import { hoyIso } from "../lib/hoy";
import type { CondicionPortes } from "../lib/tipos";
import { conElSuyo, type MaestrosCompra } from "./CabeceraCompra";
import { Campo, SelectorMaestro } from "./Ficha";

interface Props {
  form: FormularioDevolucionCompra;
  poner: (cambio: Partial<FormularioDevolucionCompra>) => void;
  maestros: MaestrosCompra;
  /** La que se está cambiando. */
  de?: DevolucionCompra;
}

/** Quién paga el transporte de lo que se devuelve. */
export const PORTES_DEVOLUCION: { valor: CondicionPortes; nombre: string }[] = [
  { valor: "NoAplica", nombre: "No se indican" }, { valor: "Pagados", nombre: "Pagados, a cargo de la empresa" }, { valor: "Debidos", nombre: "Debidos, a cargo del proveedor" },
];

/** Por qué se devuelve, con qué autorización y si el proveedor la abona o la repone. */
export function CamposDevolucionCompra({ form, poner, maestros, de, serie }: Props & { serie?: ReactNode }) {
  const preparada = !de || de.estado === "Preparada";
  const almacenes = conElSuyo(maestros.almacenes, de?.almacen?.id, de?.almacen?.nombre);
  return (
    <>
      <div className="rejilla">
        <Campo etiqueta="Causa" id="dp_causa">
          <select id="dp_causa" value={form.causa} onChange={(e) => poner({ causa: e.target.value as CausaDevolucionCompra })}>
            {!form.causa && <option value=""></option>}
            {CAUSAS_DEVOLUCION_COMPRA.map((c) => <option key={c.valor} value={c.valor}>{c.nombre}</option>)}
          </select>
        </Campo>
        <Campo etiqueta="Descripción" id="dp_explicacion" ancho={4}><input id="dp_explicacion" maxLength={500} value={form.explicacion} onChange={(e) => poner({ explicacion: e.target.value })} /></Campo>
        {preparada && (
          <Campo etiqueta="Compensación" id="dp_compensacion">
            <select id="dp_compensacion" value={form.compensacion} onChange={(e) => poner({ compensacion: e.target.value as CompensacionDevolucion })}>
              {COMPENSACIONES.map((c) => <option key={c.valor} value={c.valor}>{c.nombre}</option>)}
            </select>
          </Campo>
        )}
        <Campo etiqueta="Nº de autorización (RMA)" id="dp_autorizacion"><input id="dp_autorizacion" maxLength={60} value={form.autorizacion} onChange={(e) => poner({ autorizacion: e.target.value })} /></Campo>
        <Campo etiqueta="Referencia del proveedor" id="dp_ref"><input id="dp_ref" maxLength={60} value={form.referencia} onChange={(e) => poner({ referencia: e.target.value })} /></Campo>
        <Campo etiqueta="Fecha" id="dp_fecha"><input id="dp_fecha" type="date" value={form.fecha} disabled={!preparada} onChange={(e) => poner({ fecha: e.target.value })} /></Campo>
        {preparada && almacenes.length > 1 && (
          <Campo etiqueta="Almacén de salida" id="dp_almacen">
            <SelectorMaestro id="dp_almacen" valor={form.almacenId} opciones={almacenes} onCambio={(almacenId) => poner({ almacenId })} vacioTexto="Según albarán" />
          </Campo>
        )}
        {serie}
      </div>
      {!de && (
        <div className="elegir-destino donde-esta" role="radiogroup" aria-label="Salida de la mercancía">
          {[{ sale: false, nombre: "Pendiente de salida del almacén" }, { sale: true, nombre: "Con salida del almacén en la fecha de la devolución" }].map((x) => (
            <label key={x.nombre} className="casilla">
              <input type="radio" name="dp_sale" checked={form.sale === x.sale} onChange={() => poner({ sale: x.sale })} />
              <span>{x.nombre}</span>
            </label>
          ))}
        </div>
      )}
      {form.sale && form.fecha > hoyIso() && <p className="aviso error" role="alert">La salida no puede tener fecha futura.</p>}
    </>
  );
}

/** Quién la lleva y cuánto abulta. */
export function CamposTransporteDevolucionCompra({ form, poner, maestros, de }: Props) {
  const suyo = maestros.transportistas.find((x) => x.id === form.transportistaId);
  return (
    <div className="rejilla">
      <Campo etiqueta="Transportista" id="dp_transp" ancho={3}>
        <SelectorMaestro id="dp_transp" valor={form.transportistaId} opciones={conElSuyo(maestros.transportistas, de?.transportista?.id, de?.transportista?.nombre)} onCambio={(transportistaId) => poner({ transportistaId })} vacioTexto="Recogida del proveedor" />
      </Campo>
      <Campo etiqueta="Portes" id="dp_portes" ancho={3}>
        <select id="dp_portes" value={form.portes} onChange={(e) => poner({ portes: e.target.value as CondicionPortes })}>{PORTES_DEVOLUCION.map((p) => <option key={p.valor} value={p.valor}>{p.nombre}</option>)}</select>
      </Campo>
      <Campo etiqueta="Matrícula" id="dp_matricula">
        <input id="dp_matricula" maxLength={20} list="dp_matriculas" value={form.matricula} onChange={(e) => poner({ matricula: e.target.value })} />
        <datalist id="dp_matriculas">{(suyo?.vehiculos ?? []).filter((v) => v.activo).map((v) => <option key={v.matricula} value={v.matricula} />)}</datalist>
      </Campo>
      <Campo etiqueta="Bultos" id="dp_bultos"><input id="dp_bultos" type="number" min={0} step={1} className="num" value={form.bultos} onChange={(e) => poner({ bultos: e.target.value })} /></Campo>
      <Campo etiqueta="Peso en kg" id="dp_peso"><input id="dp_peso" type="number" min={0} step="any" className="num" value={form.pesoKg} onChange={(e) => poner({ pesoKg: e.target.value })} /></Campo>
    </div>
  );
}

export function CamposNotasDevolucionCompra({ form, poner }: Pick<Props, "form" | "poner">) {
  return (
    <div className="rejilla">
      <Campo etiqueta="Observaciones para el proveedor" id="dp_obs" ancho={6}><textarea id="dp_obs" rows={5} maxLength={1000} value={form.observaciones} onChange={(e) => poner({ observaciones: e.target.value })} /></Campo>
      <Campo etiqueta="Notas internas" id="dp_notas" ancho={6}><textarea id="dp_notas" rows={5} maxLength={1000} value={form.notasInternas} onChange={(e) => poner({ notasInternas: e.target.value })} /></Campo>
    </div>
  );
}
