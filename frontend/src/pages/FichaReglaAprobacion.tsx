import { useState } from "react";
import { Confirmacion } from "../components/BajaTercero";
import { SelectorCentroCoste } from "../components/CentroCoste";
import { Campo, ErrorFicha, Ficha } from "../components/Ficha";
import { TIPOS_APROBACION, type Aprobador, type ReglaAprobacion } from "../lib/aprobaciones";
import { useCentrosCoste } from "../lib/centrosCoste";
import { api } from "../lib/cliente";
import { identificador } from "../lib/identificador";
import { useToast } from "../lib/toast";

interface NivelEscrito { clave: string; desde: string; nombre: string; aprobadores: string[] }
const nivel = (desde = ""): NivelEscrito => ({ clave: identificador(), desde, nombre: "", aprobadores: [] });
/** Los que admite una regla. */
const MAXIMO_NIVELES = 6;

interface Props {
  /** Null: una nueva. */
  regla: ReglaAprobacion | null;
  reglas: ReglaAprobacion[];
  aprobadores: Aprobador[];
  onCerrar: () => void;
  onHecho: (mensaje: string) => void;
}

/** Ficha de una regla: qué documento, de qué centro y qué firmas necesita según su importe. */
export function FichaReglaAprobacion({ regla, reglas, aprobadores, onCerrar, onHecho }: Props) {
  const toast = useToast();
  const centros = useCentrosCoste();
  const [form, setForm] = useState(() => ({ tipo: regla?.tipoDocumento ?? "Factura", centro: regla?.centroCosteId ?? "", activa: regla?.activa ?? true }));
  const [niveles, setNiveles] = useState<NivelEscrito[]>(() => regla?.niveles.map((n) => ({ clave: identificador(), desde: String(n.desde), nombre: n.nombre ?? "", aprobadores: n.aprobadores })) ?? [nivel("0")]);
  const [eliminando, setEliminando] = useState(false);
  /** El pedido se compara sin impuestos y las facturas, con su total. */
  const importe = form.tipo === "Pedido" ? "Base imponible desde (€)" : "Total desde (€)";
  const cambiar = (clave: string, cambio: Partial<NivelEscrito>) => setNiveles((l) => l.map((n) => (n.clave === clave ? { ...n, ...cambio } : n)));

  async function guardar() {
    if (niveles.some((n) => !n.desde.trim() || !(Number(n.desde) >= 0))) throw new ErrorFicha("Indica el importe desde el que se necesita cada firma.", "regla");
    if (!regla && reglas.some((r) => r.tipoDocumento === form.tipo && (r.centroCosteId ?? "") === form.centro)) throw new ErrorFicha("Ya existe una regla para ese documento y centro de coste.", "regla");
    try {
      await api.put("/aprobaciones/reglas", {
        tipoDocumento: form.tipo, centroCosteId: form.centro || null, activa: form.activa, niveles: niveles.map((n) => ({ desde: Number(n.desde), nombre: n.nombre.trim() || null, aprobadores: n.aprobadores })),
      });
    } catch (e) {
      throw new ErrorFicha(e instanceof Error ? e.message : "No se ha podido guardar.", "regla");
    }
    onHecho("Regla guardada.");
  }
  async function eliminar() {
    setEliminando(false);
    try {
      await api.del(`/aprobaciones/reglas/${regla!.id}`);
      onHecho("Regla eliminada.");
    } catch (e) {
      toast(e instanceof Error ? e.message : "No se ha podido.", "err");
    }
  }

  return (
    <>
      <Ficha titulo={regla ? `Aprobación de ${regla.tipoNombre.toLowerCase()}` : "Nueva regla de aprobación"} onGuardar={guardar} onCerrar={onCerrar}
        subtitulo={regla && <><span>{regla.centroCosteId ? regla.centroCoste ?? "Centro eliminado" : "Todos los centros de coste"}</span><span className={`pill ${regla.activa ? "ok" : ""}`}>{regla.activa ? "Activa" : "Inactiva"}</span></>}
        acciones={regla && <button type="button" className="btn small terciario peligro" onClick={() => setEliminando(true)}>Eliminar</button>}
        pestanas={[{
          id: "regla", titulo: "Regla",
          contenido: (
            <>
              <div className="rejilla">
                <Campo etiqueta="Documento" id="ra_tipo">
                  <select id="ra_tipo" value={form.tipo} disabled={!!regla} onChange={(e) => setForm({ ...form, tipo: e.target.value })}>{TIPOS_APROBACION.map((t) => <option key={t.valor} value={t.valor}>{t.nombre}</option>)}</select>
                </Campo>
                <Campo etiqueta="Centro de coste" id="ra_centro">
                  <SelectorCentroCoste id="ra_centro" centros={centros} valor={form.centro} onCambio={(centro) => setForm({ ...form, centro })} vacio="Todos" actual={regla?.centroCoste ?? undefined} disabled={!!regla} />
                </Campo>
                <div className="campo ancho-2 casilla-campo"><label className="casilla"><input type="checkbox" checked={form.activa} onChange={(e) => setForm({ ...form, activa: e.target.checked })} />Activa</label></div>
              </div>
              <h3 className="seccion-ficha">Firmas</h3>
              <table className="tabla-ficha tabla-niveles">
                <thead><tr><th>Nivel</th><th>{importe}</th><th>Nombre</th><th>Aprobadores</th><th /></tr></thead>
                <tbody>
                  {niveles.map((n, i) => (
                    <tr key={n.clave}>
                      <td data-titulo="Nivel">{i + 1}</td>
                      <td data-titulo={importe}><input type="number" min={0} step="0.01" className="num" aria-label={`Importe desde del nivel ${i + 1}`} value={n.desde} onChange={(e) => cambiar(n.clave, { desde: e.target.value })} /></td>
                      <td data-titulo="Nombre"><input maxLength={60} aria-label={`Nombre del nivel ${i + 1}`} value={n.nombre} onChange={(e) => cambiar(n.clave, { nombre: e.target.value })} /></td>
                      <td data-titulo="Aprobadores"><SelectorAprobadores nivel={i + 1} valor={n.aprobadores} aprobadores={aprobadores} onCambio={(x) => cambiar(n.clave, { aprobadores: x })} /></td>
                      <td className="acciones-fila">{niveles.length > 1 && <button type="button" className="btn small ghost" aria-label={`Quitar el nivel ${i + 1}`} onClick={() => setNiveles((l) => l.filter((x) => x.clave !== n.clave))}>✕</button>}</td>
                    </tr>
                  ))}
                </tbody>
              </table>
              {niveles.length < MAXIMO_NIVELES && <div className="botones-lineas bajo-tabla"><button type="button" className="btn small secondary" onClick={() => setNiveles((l) => [...l, nivel(l.slice(-1)[0]?.desde ?? "0")])}>+ Nivel</button></div>}
            </>
          ),
        }]} />
      {eliminando && <Confirmacion titulo="Eliminar la regla" textoAceptar="Eliminar" onAceptar={eliminar} onCancelar={() => setEliminando(false)}>Las solicitudes abiertas conservan las firmas que tienen pedidas.</Confirmacion>}
    </>
  );
}

/** Los designados, con su aspa, y una lista para añadir otro. Sin ninguno, firma cualquiera con permiso. */
function SelectorAprobadores({ nivel: n, valor, aprobadores, onCambio }: { nivel: number; valor: string[]; aprobadores: Aprobador[]; onCambio: (valor: string[]) => void }) {
  const libres = aprobadores.filter((a) => !valor.includes(a.id));
  return (
    <div className="aprobadores-nivel">
      {valor.map((id) => {
        const nombre = aprobadores.find((a) => a.id === id)?.nombre ?? "Usuario sin permiso";
        return <span key={id} className="pill">{nombre}<button type="button" className="quitar-pill" aria-label={`Quitar a ${nombre} del nivel ${n}`} onClick={() => onCambio(valor.filter((x) => x !== id))}>✕</button></span>;
      })}
      {(libres.length > 0 || valor.length === 0) && (
        <select aria-label={`Añadir aprobador al nivel ${n}`} value="" onChange={(e) => e.target.value && onCambio([...valor, e.target.value])}>
          <option value="">{valor.length === 0 ? "Cualquiera con permiso" : "Añadir"}</option>
          {libres.map((a) => <option key={a.id} value={a.id}>{a.nombre}</option>)}
        </select>
      )}
    </div>
  );
}
