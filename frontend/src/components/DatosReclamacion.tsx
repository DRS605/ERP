import type { MotivoIncidencia } from "../lib/devolucionesVenta";
import { CANALES, motivosParaReclamar, type CanalReclamacion, type FormularioReclamacion, type OpcionesReclamacion, type ReclamacionVenta } from "../lib/reclamacionesVenta";
import { Campo } from "./Ficha";

interface Props {
  form: FormularioReclamacion;
  poner: (cambio: Partial<FormularioReclamacion>) => void;
}

/** Por qué reclama, qué cuenta, quién y cómo ha avisado, quién la lleva y para cuándo hay que contestarle. */
export function CamposReclamacion({ form, poner, motivos, opciones, series = [], de, contestada }: Props & {
  motivos: MotivoIncidencia[]; opciones: OpcionesReclamacion | null; series?: string[]; /** La que se está cambiando. */ de?: ReclamacionVenta; /** Lo que reclama ya no se cambia. */ contestada?: boolean;
}) {
  const responsables = opciones?.responsables ?? [];
  const suResponsable = de?.responsableId && !responsables.some((x) => x.id === de.responsableId) ? [{ id: de.responsableId, nombre: de.responsableNombre ?? "" }] : [];
  return (
    <div className="rejilla">
      {!contestada && (
        <>
          <Campo etiqueta="Por qué reclama" id="rv_motivo" ancho={de ? 3 : 2} obligatorio>
            <select id="rv_motivo" value={form.motivoId} onChange={(e) => poner({ motivoId: e.target.value })}>
              {!form.motivoId && <option value=""></option>}
              {motivosParaReclamar(motivos, [form.motivoId]).map((m) => <option key={m.id} value={m.id}>{m.nombre}</option>)}
            </select>
          </Campo>
          {!de && <Campo etiqueta="Fecha" id="rv_fecha"><input id="rv_fecha" type="date" value={form.fecha} onChange={(e) => poner({ fecha: e.target.value })} /></Campo>}
          <Campo etiqueta="Contestar antes del" id="rv_plazo"><input id="rv_plazo" type="date" min={form.fecha} value={form.contestarAntesDe} onChange={(e) => poner({ contestarAntesDe: e.target.value })} /></Campo>
          <Campo etiqueta="Lo que cuenta" id="rv_descripcion" ancho={6} obligatorio><textarea id="rv_descripcion" rows={4} maxLength={2000} value={form.descripcion} onChange={(e) => poner({ descripcion: e.target.value })} /></Campo>
          <Campo etiqueta="Cómo ha llegado" id="rv_canal">
            <select id="rv_canal" value={form.canal} onChange={(e) => poner({ canal: e.target.value as CanalReclamacion })}>{CANALES.map((c) => <option key={c.valor} value={c.valor}>{c.nombre}</option>)}</select>
          </Campo>
        </>
      )}
      <Campo etiqueta="Quién reclama, y su teléfono o correo" id="rv_contacto" ancho={4}><input id="rv_contacto" maxLength={160} value={form.contacto} onChange={(e) => poner({ contacto: e.target.value })} /></Campo>
      <Campo etiqueta="Su referencia" id="rv_ref"><input id="rv_ref" maxLength={60} value={form.referencia} onChange={(e) => poner({ referencia: e.target.value })} /></Campo>
      <Campo etiqueta="Quién la lleva" id="rv_responsable">
        <select id="rv_responsable" value={form.responsableId} onChange={(e) => poner({ responsableId: e.target.value })}>
          <option value="">Nadie</option>
          {[...suResponsable, ...responsables].map((x) => <option key={x.id} value={x.id}>{x.nombre}</option>)}
        </select>
      </Campo>
      {series.length > 1 && (
        <Campo etiqueta="Serie" id="rv_serie">
          <select id="rv_serie" value={form.serie} onChange={(e) => poner({ serie: e.target.value })}>
            <option value="">La del cliente</option>
            {series.map((s) => <option key={s} value={s}>{s}</option>)}
          </select>
        </Campo>
      )}
    </div>
  );
}

export const CampoNotas = ({ form, poner }: Props) => (
  <div className="rejilla"><Campo etiqueta="Notas internas" id="rv_notas" ancho={6}><textarea id="rv_notas" rows={6} maxLength={1000} value={form.notasInternas} onChange={(e) => poner({ notasInternas: e.target.value })} /></Campo></div>
);
