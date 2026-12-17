import { useCallback, useEffect, useState } from "react";
import { api } from "../lib/cliente";
import { useToast } from "../lib/toast";
import { DataTable, type Columna } from "../components/DataTable";
import { Modal } from "../components/Modal";

interface Almacen { id: string; codigo: string; nombre: string; activo: boolean; esCompartido: boolean; }
interface Ubicacion { id: string; almacenId: string; codigo: string; nombre: string | null; }

export function Almacenes() {
  const toast = useToast();
  const [almacenes, setAlmacenes] = useState<Almacen[] | null>(null);
  const [error, setError] = useState("");
  const [sel, setSel] = useState<Almacen | null>(null);
  const [ubis, setUbis] = useState<Ubicacion[] | null>(null);
  const [nuevoAlm, setNuevoAlm] = useState(false);
  const [almForm, setAlmForm] = useState({ codigo: "", nombre: "", esCompartido: false });
  const [nuevaUbi, setNuevaUbi] = useState(false);
  const [ubiForm, setUbiForm] = useState({ codigo: "", nombre: "" });

  const cargar = useCallback(() => {
    api.get<Almacen[]>("/inventario/almacenes").then(setAlmacenes).catch((e: Error) => setError(e.message));
  }, []);
  useEffect(cargar, [cargar]);

  const abrir = useCallback((a: Almacen) => {
    setSel(a);
    setUbis(null);
    api.get<Ubicacion[]>(`/inventario/ubicaciones?almacenId=${a.id}`).then(setUbis).catch(() => setUbis([]));
  }, []);

  async function crearAlmacen() {
    const r = await api.post<Almacen>("/inventario/almacenes", { codigo: almForm.codigo.trim(), nombre: almForm.nombre.trim(), esCompartido: almForm.esCompartido })
      .catch((e: Error) => { toast(e.message, "err"); return null; });
    if (!r) return;
    setNuevoAlm(false); setAlmForm({ codigo: "", nombre: "", esCompartido: false });
    toast("Almacén creado.", "ok"); cargar();
  }

  async function alternarCompartido(a: Almacen) {
    const compartido = !a.esCompartido;
    const r = await api.put<Almacen>(`/inventario/almacenes/${a.id}/compartir`, { compartido })
      .catch((e: Error) => { toast(e.message, "err"); return null; });
    if (!r) return;
    toast(compartido ? "Almacén compartido con el grupo." : "Almacén ahora es privado.", "ok"); cargar();
  }
  async function crearUbicacion() {
    if (!sel) return;
    const r = await api.post<Ubicacion>("/inventario/ubicaciones", { almacenId: sel.id, codigo: ubiForm.codigo.trim(), nombre: ubiForm.nombre.trim() || null })
      .catch((e: Error) => { toast(e.message, "err"); return null; });
    if (!r) return;
    setNuevaUbi(false); setUbiForm({ codigo: "", nombre: "" });
    toast("Ubicación creada.", "ok"); abrir(sel);
  }

  const cols: Columna<Almacen>[] = [
    { clave: "codigo", titulo: "Código", render: (a) => <strong className="mono">{a.codigo}</strong> },
    { clave: "nombre", titulo: "Nombre", render: (a) => a.nombre },
    { clave: "activo", titulo: "Estado", render: (a) => (a.activo ? <span className="pill ok">Activo</span> : <span className="pill">Inactivo</span>) },
    {
      clave: "esCompartido", titulo: "Ámbito", render: (a) => (
        <span style={{ display: "inline-flex", alignItems: "center", gap: 8 }}>
          {a.esCompartido ? <span className="pill ok">Compartido</span> : <span className="pill">Privado</span>}
          <button
            className="btn ghost small"
            onClick={(e) => { e.stopPropagation(); void alternarCompartido(a); }}
            title={a.esCompartido ? "Dejar de compartir con el grupo" : "Compartir con el grupo"}
          >
            {a.esCompartido ? "Hacer privado" : "Compartir"}
          </button>
        </span>
      ),
    },
  ];

  return (
    <div>
      <div style={{ display: "flex", justifyContent: "space-between", alignItems: "center", marginBottom: 16 }}>
        <h1 style={{ margin: 0 }}>Almacenes</h1>
        <button className="btn" onClick={() => setNuevoAlm(true)}>Nuevo almacén</button>
      </div>
      {error && <p style={{ color: "var(--neg)" }}>{error}</p>}
      {almacenes === null && !error && <p className="muted">Cargando…</p>}
      {almacenes && (
        <div style={{ background: "var(--surface)", border: "1px solid var(--line)", borderRadius: "var(--radius)", boxShadow: "var(--shadow)", overflow: "hidden" }}>
          <DataTable columnas={cols} filas={almacenes} claveFila={(a) => a.id} onFila={abrir} vacio="No hay almacenes." />
        </div>
      )}

      {sel && (
        <Modal titulo={`Ubicaciones · ${sel.nombre}`} onCerrar={() => setSel(null)}>
          <div style={{ display: "flex", justifyContent: "flex-end", marginBottom: 10 }}>
            <button className="btn small" onClick={() => setNuevaUbi(true)}>Nueva ubicación</button>
          </div>
          {ubis === null ? <p className="muted">Cargando…</p> : ubis.length === 0 ? (
            <p className="muted">Este almacén no tiene ubicaciones. Si no usas ubicaciones, el stock va directo al almacén.</p>
          ) : (
            <table style={{ width: "100%", borderCollapse: "collapse", fontSize: 13 }}>
              <tbody>
                {ubis.map((u) => (
                  <tr key={u.id} style={{ borderTop: "1px solid var(--line)" }}>
                    <td style={{ padding: "8px 12px" }}><strong className="mono">{u.codigo}</strong></td>
                    <td style={{ padding: "8px 12px" }}>{u.nombre || "—"}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          )}
        </Modal>
      )}

      {nuevoAlm && (
        <Modal titulo="Nuevo almacén" onGuardar={crearAlmacen} onCerrar={() => setNuevoAlm(false)} textoGuardar="Crear">
          <label htmlFor="al_codigo">Código</label>
          <input id="al_codigo" value={almForm.codigo} onChange={(e) => setAlmForm({ ...almForm, codigo: e.target.value })} placeholder="ALM01" />
          <label htmlFor="al_nombre">Nombre</label>
          <input id="al_nombre" value={almForm.nombre} onChange={(e) => setAlmForm({ ...almForm, nombre: e.target.value })} placeholder="Almacén central" />
          <label style={{ display: "flex", alignItems: "center", gap: 8, marginTop: 12, cursor: "pointer" }}>
            <input type="checkbox" style={{ width: "auto" }} checked={almForm.esCompartido} onChange={(e) => setAlmForm({ ...almForm, esCompartido: e.target.checked })} />
            Compartido con todo el grupo
          </label>
        </Modal>
      )}

      {nuevaUbi && sel && (
        <Modal titulo={`Nueva ubicación · ${sel.nombre}`} onGuardar={crearUbicacion} onCerrar={() => setNuevaUbi(false)} textoGuardar="Crear">
          <label htmlFor="ub_codigo">Código</label>
          <input id="ub_codigo" value={ubiForm.codigo} onChange={(e) => setUbiForm({ ...ubiForm, codigo: e.target.value })} placeholder="A-01-03" />
          <label htmlFor="ub_nombre">Nombre</label>
          <input id="ub_nombre" value={ubiForm.nombre} onChange={(e) => setUbiForm({ ...ubiForm, nombre: e.target.value })} placeholder="Pasillo A, estante 1" />
        </Modal>
      )}
    </div>
  );
}
