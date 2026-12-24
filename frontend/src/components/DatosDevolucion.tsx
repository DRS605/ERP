import type { DevolucionVenta, FormularioDevolucion, MotivoIncidencia } from "../lib/devolucionesVenta";
import { useMotivosParaDevolver } from "../lib/devolucionesVenta";
import type { Almacen } from "../lib/movimientosStock";
import type { Transportista } from "../lib/transportistas";
import { Campo } from "./Ficha";

interface Props {
  form: FormularioDevolucion;
  poner: (cambio: Partial<FormularioDevolucion>) => void;
}

/** Por qué se devuelve, cuándo y en qué almacén entra. */
export function CamposDevolucion({ form, poner, motivos, almacenes, series = [], de, esFalta }: Props & { motivos: MotivoIncidencia[]; almacenes: Almacen[]; series?: string[]; /** La que se está cambiando. */ de?: DevolucionVenta; /** Se le quita porque no le llegó: no hay nada que recibir. */ esFalta?: boolean }) {
  const elegibles = useMotivosParaDevolver(motivos, [form.motivoId]);
  const motivo = motivos.find((m) => m.id === form.motivoId);
  const recibida = de ? de.estado !== "PorRecibir" : false;
  const suyos = almacenes.filter((a) => a.activo !== false || a.id === form.almacenId);
  return (
    <>
      <div className="rejilla">
        <Campo etiqueta="Por qué lo devuelve" id="dv_motivo" ancho={3} obligatorio>
          <select id="dv_motivo" value={form.motivoId} onChange={(e) => poner({ motivoId: e.target.value })}>
            {!form.motivoId && <option value=""></option>}
            {elegibles.map((m) => <option key={m.id} value={m.id}>{m.nombre}</option>)}
          </select>
        </Campo>
        <Campo etiqueta="Qué ha pasado" id="dv_explicacion" ancho={3} obligatorio={motivo?.pideExplicacion}><input id="dv_explicacion" maxLength={500} value={form.explicacion} onChange={(e) => poner({ explicacion: e.target.value })} /></Campo>
        {!de && <Campo etiqueta="Fecha" id="dv_fecha"><input id="dv_fecha" type="date" value={form.fecha} onChange={(e) => poner({ fecha: e.target.value })} /></Campo>}
        {almacenes.length > 1 && !recibida && !esFalta && (
          <Campo etiqueta="Entra en" id="dv_almacen">
            <select id="dv_almacen" value={form.almacenId} onChange={(e) => poner({ almacenId: e.target.value })}>
              <option value="">El almacén del que salió</option>
              {suyos.map((a) => <option key={a.id} value={a.id}>{a.nombre}</option>)}
            </select>
          </Campo>
        )}
        <Campo etiqueta="Su referencia" id="dv_ref"><input id="dv_ref" maxLength={60} value={form.referencia} onChange={(e) => poner({ referencia: e.target.value })} /></Campo>
        {series.length > 1 && (
          <Campo etiqueta="Serie" id="dv_serie">
            <select id="dv_serie" value={form.serie} onChange={(e) => poner({ serie: e.target.value })}>
              <option value="">La del cliente</option>
              {series.map((s) => <option key={s} value={s}>{s}</option>)}
            </select>
          </Campo>
        )}
      </div>
      {esFalta && !de && <p className="aviso" role="note">No le llegó: no entra nada en el almacén, y se le quita de lo que paga.</p>}
      {!de && !esFalta && (
        <div className="elegir-destino donde-esta" role="radiogroup" aria-label="Dónde está la mercancía">
          {LLEGADA.map((x) => (
            <label key={x.nombre} className="casilla">
              <input type="radio" name="dv_llegada" checked={form.recibida === x.recibida} onChange={() => poner({ recibida: x.recibida })} />
              <span>{x.nombre}<span className="dato-menor">{x.detalle}</span></span>
            </label>
          ))}
        </div>
      )}
    </>
  );
}
const LLEGADA = [
  { recibida: true, nombre: "Ya está aquí", detalle: "Entra ahora en el almacén, y se le puede abonar." },
  { recibida: false, nombre: "Está por llegar", detalle: "Queda anunciada. Se recibe cuando llegue, y hasta entonces no se abona." },
];

/** Quién la trae. */
export function CamposTransporte({ form, poner, transportistas }: Props & { transportistas: Transportista[] }) {
  const suyo = transportistas.find((x) => x.id === form.transportistaId);
  return (
    <div className="rejilla">
      <Campo etiqueta="Transportista" id="dv_transportista" ancho={3}>
        <select id="dv_transportista" value={form.transportistaId} onChange={(e) => poner({ transportistaId: e.target.value })}>
          <option value="">La trae el cliente</option>
          {transportistas.map((t) => <option key={t.id} value={t.id}>{t.nombre}</option>)}
        </select>
      </Campo>
      <Campo etiqueta="Matrícula" id="dv_matricula" ancho={2}>
        <input id="dv_matricula" maxLength={20} list="dv_matriculas" value={form.matricula} onChange={(e) => poner({ matricula: e.target.value })} />
        <datalist id="dv_matriculas">{(suyo?.vehiculos ?? []).filter((v) => v.activo).map((v) => <option key={v.matricula} value={v.matricula} />)}</datalist>
      </Campo>
      <Campo etiqueta="Bultos" id="dv_bultos" ancho={1}><input id="dv_bultos" type="number" min={0} step={1} className="num" value={form.bultos} onChange={(e) => poner({ bultos: e.target.value })} /></Campo>
    </div>
  );
}

export function CamposTextos({ form, poner }: Props) {
  return (
    <div className="rejilla">
      <Campo etiqueta="Observaciones que salen en el justificante" id="dv_obs" ancho={6}><textarea id="dv_obs" rows={5} maxLength={1000} value={form.observaciones} onChange={(e) => poner({ observaciones: e.target.value })} /></Campo>
      <Campo etiqueta="Notas internas" id="dv_notas" ancho={6}><textarea id="dv_notas" rows={5} maxLength={1000} value={form.notasInternas} onChange={(e) => poner({ notasInternas: e.target.value })} /></Campo>
    </div>
  );
}
