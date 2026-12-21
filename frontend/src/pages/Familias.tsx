import { useCallback, useEffect, useMemo, useState } from "react";
import { api } from "../lib/cliente";
import { useToast } from "../lib/toast";
import { Modal } from "../components/Modal";
import { SelectorIva } from "../components/SelectorIva";
import { CuentasContables } from "../components/CuentasContables";
import { USOS_CUENTA, useCuentasContables, type CuentaContable } from "../lib/cuentasContables";
import { impuestosDeCompra, impuestosDeVenta, useImpuestos, type Impuesto } from "../lib/impuestos";

// Maestro de familias de artículos como ÁRBOL visual (familia → subfamilia) con su IVA y sus cuentas en la empresa a la
// vista, y las reglas de contabilización por familia y tipo de tercero para lo que no tiene cuenta propia.

interface Familia {
  id: string;
  nombre: string;
  codigo: string | null;
  padreId: string | null;
  activo: boolean;
  rutaCompleta: string;
  nivel: number;
  codigoIvaDefecto: string | null;
  codigoIvaCompraDefecto?: string | null;
  /** Los que reciben sus artículos nuevos: los suyos o los de la familia de la que cuelga. */
  codigoIvaEfectivo?: string | null;
  codigoIvaCompraEfectivo?: string | null;
  margenObjetivo: number | null;
}
interface TipoTercero { id: string; nombre: string; ambito: string; }
interface Regla { id: string; sentido: string; familia: string | null; tipoTercero: string | null; cuentaCodigo: string; especificidad: number; }

interface Form {
  nombre: string; codigo: string; padreId: string;
  codigoIvaDefecto: string; codigoIvaCompraDefecto: string; margenObjetivo: string; activo: boolean;
}
const vacio: Form = { nombre: "", codigo: "", padreId: "", codigoIvaDefecto: "", codigoIvaCompraDefecto: "", margenObjetivo: "", activo: true };

interface ReglaForm { sentido: string; familia: string; tipoTercero: string; cuentaCodigo: string; }
const reglaVacia: ReglaForm = { sentido: "Venta", familia: "", tipoTercero: "", cuentaCodigo: "" };

export function Familias() {
  const toast = useToast();
  const [familias, setFamilias] = useState<Familia[] | null>(null);
  const { impuestos, general } = useImpuestos();
  const [tipos, setTipos] = useState<TipoTercero[]>([]);
  const [reglas, setReglas] = useState<Regla[] | null>(null);
  const [cuentas, setCuentas] = useState<(CuentaContable & { familiaId: string })[]>([]);
  const [error, setError] = useState("");
  const [verInactivas, setVerInactivas] = useState(false);
  const [colapsadas, setColapsadas] = useState<Set<string>>(new Set());

  const [ficha, setFicha] = useState<{ familia: Familia | null; padreId: string } | null>(null);

  const [reglaAbierta, setReglaAbierta] = useState(false);
  const [reglaEditando, setReglaEditando] = useState<Regla | null>(null);
  const [reglaForm, setReglaForm] = useState<ReglaForm>(reglaVacia);

  const cargar = useCallback(() => {
    api.get<Familia[]>("/familias").then(setFamilias).catch((e: Error) => setError(e.message));
    api.get<(CuentaContable & { familiaId: string })[]>("/familias/cuentas").then((l) => setCuentas(Array.isArray(l) ? l : [])).catch(() => setCuentas([]));
  }, []);
  const cargarReglas = useCallback(() => {
    api.get<Regla[]>("/contabilidad/reglas").then(setReglas).catch(() => setReglas([]));
  }, []);
  useEffect(cargar, [cargar]);
  useEffect(cargarReglas, [cargarReglas]);
  useEffect(() => {
    api.get<TipoTercero[]>("/tipos-tercero").then(setTipos).catch(() => setTipos([]));
  }, []);

  // Árbol a partir de la lista plana (cada familia trae padreId y nivel).
  const porPadre = useMemo(() => {
    const m = new Map<string | null, Familia[]>();
    for (const f of familias ?? []) {
      if (!verInactivas && !f.activo) continue;
      const k = f.padreId;
      (m.get(k) ?? m.set(k, []).get(k)!).push(f);
    }
    for (const arr of m.values()) arr.sort((a, b) => (a.codigo ?? a.nombre).localeCompare(b.codigo ?? b.nombre, "es"));
    return m;
  }, [familias, verInactivas]);

  function alternar(id: string) {
    setColapsadas((s) => { const n = new Set(s); n.has(id) ? n.delete(id) : n.add(id); return n; });
  }

  const abrirNuevo = (padreId = "") => setFicha({ familia: null, padreId });
  const abrirEdicion = (f: Familia) => setFicha({ familia: f, padreId: f.padreId ?? "" });

  function abrirReglaNueva() { setReglaForm(reglaVacia); setReglaEditando(null); setReglaAbierta(true); }
  function abrirReglaEdicion(r: Regla) {
    setReglaForm({ sentido: r.sentido, familia: r.familia ?? "", tipoTercero: r.tipoTercero ?? "", cuentaCodigo: r.cuentaCodigo });
    setReglaEditando(r); setReglaAbierta(true);
  }
  async function guardarRegla() {
    const cuerpo = {
      sentido: reglaForm.sentido, familia: reglaForm.familia.trim() || null,
      tipoTercero: reglaForm.tipoTercero.trim() || null, cuentaCodigo: reglaForm.cuentaCodigo.trim(),
    };
    if (!cuerpo.cuentaCodigo) { toast("Indica la cuenta.", "err"); return; }
    try {
      if (reglaEditando) await api.put(`/contabilidad/reglas/${reglaEditando.id}`, cuerpo);
      else await api.post("/contabilidad/reglas", cuerpo);
      setReglaAbierta(false); toast("Regla guardada.", "ok"); cargarReglas();
    } catch (e) { toast(e instanceof Error ? e.message : "No se pudo guardar la regla.", "err"); }
  }
  async function eliminarRegla(r: Regla) {
    if (!window.confirm("¿Eliminar esta regla?")) return;
    try { await api.del(`/contabilidad/reglas/${r.id}`); toast("Regla eliminada.", "ok"); cargarReglas(); }
    catch (e) { toast(e instanceof Error ? e.message : "No se pudo eliminar.", "err"); }
  }

  const raices = porPadre.get(null) ?? [];

  function ambitoRegla(r: Regla): string {
    if (r.familia && r.tipoTercero) return `${r.familia} · ${r.tipoTercero}`;
    if (r.familia) return r.familia;
    if (r.tipoTercero) return `Cualquier familia · ${r.tipoTercero}`;
    return "General";
  }

  function Nodo({ f }: { f: Familia }) {
    const hijos = porPadre.get(f.id) ?? [];
    const tieneHijos = hijos.length > 0;
    const colapsado = colapsadas.has(f.id);
    return (
      <>
        <div className="fam-fila" style={{ paddingLeft: 12 + f.nivel * 22 }} onClick={() => abrirEdicion(f)}>
          <button
            className="fam-chevron"
            aria-label={tieneHijos ? (colapsado ? "Expandir" : "Contraer") : undefined}
            onClick={(e) => { e.stopPropagation(); if (tieneHijos) alternar(f.id); }}
            style={{ visibility: tieneHijos ? "visible" : "hidden" }}
          >{colapsado ? "▸" : "▾"}</button>
          {f.codigo && <span className="mono fam-cod">{f.codigo}</span>}
          <span className="fam-nom" style={{ fontWeight: f.nivel === 0 ? 650 : 500 }}>{f.nombre}</span>
          {!f.activo && <span className="pill" style={{ fontSize: 11 }}>Inactiva</span>}
          <span className="fam-chips">
            {f.codigoIvaDefecto && <span className="fam-chip" title="IVA de venta">{f.codigoIvaDefecto}</span>}
            {f.codigoIvaCompraDefecto && <span className="fam-chip" title="IVA de compra">Compra {f.codigoIvaCompraDefecto}</span>}
            {USOS_CUENTA.filter((u) => !u.siNo).map((u) => {
              const suya = cuentas.find((c) => c.familiaId === f.id && c.uso === u.valor && !c.tipoTercero);
              return suya && <span key={u.valor} className="fam-chip" title={`Cuenta de ${u.nombre.toLowerCase()}`}>{u.nombre} <span className="mono">{suya.cuenta}</span></span>;
            })}
          </span>
          <button className="btn ghost small fam-add" title="Añadir subfamilia" onClick={(e) => { e.stopPropagation(); abrirNuevo(f.id); }}>+ sub</button>
        </div>
        {tieneHijos && !colapsado && hijos.map((h) => <Nodo key={h.id} f={h} />)}
      </>
    );
  }

  return (
    <div>
      <style>{`
        .fam-fila{display:flex;align-items:center;gap:10px;padding-top:9px;padding-bottom:9px;padding-right:12px;border-top:1px solid var(--line);cursor:pointer}
        .fam-fila:first-child{border-top:0}
        .fam-fila:hover{background:var(--field)}
        .fam-chevron{border:0;background:transparent;color:var(--muted);cursor:pointer;width:18px;padding:0;font-size:12px;line-height:1}
        .fam-cod{font-size:12px;color:var(--muted);background:var(--field);border:1px solid var(--line);border-radius:6px;padding:1px 6px}
        .fam-nom{color:var(--ink)}
        .fam-chips{margin-left:auto;display:flex;gap:6px;align-items:center;flex-wrap:wrap;justify-content:flex-end}
        .fam-chip{font-size:11.5px;color:var(--ink);background:var(--accent-soft);border-radius:3px;padding:1px 7px;white-space:nowrap}
        .fam-add{opacity:0;transition:opacity .12s}
        .fam-fila:hover .fam-add{opacity:1}
        @media(max-width:860px){.fam-chips{display:none}.fam-add{opacity:1}}
      `}</style>

      <div style={{ display: "flex", justifyContent: "space-between", alignItems: "center", gap: 12, marginBottom: 16, flexWrap: "wrap" }}>
        <h1 style={{ margin: 0 }}>Familias</h1>
        <div style={{ display: "flex", alignItems: "center", gap: 8 }}>
          <button className="btn small secondary" onClick={() => setVerInactivas((v) => !v)}>{verInactivas ? "Ocultar inactivas" : "Ver inactivas"}</button>
          <button className="btn small" onClick={() => abrirNuevo()}>+ Nueva familia</button>
        </div>
      </div>

      {error && <p style={{ color: "var(--neg)" }}>{error}</p>}
      {familias === null && !error && <p className="muted">Cargando…</p>}

      {familias && (
        <div style={{ background: "var(--surface)", border: "1px solid var(--line)", borderRadius: "var(--radius)", boxShadow: "var(--shadow)", overflow: "hidden" }}>
          {raices.length === 0 ? <p className="muted" style={{ padding: 16, margin: 0 }}>Sin familias.</p> : raices.map((f) => <Nodo key={f.id} f={f} />)}
        </div>
      )}

      {/* Reglas de contabilización: por familia y/o tipo de tercero; si ninguna encaja, cuenta general. */}
      <div style={{ display: "flex", justifyContent: "space-between", alignItems: "center", gap: 12, margin: "28px 0 12px", flexWrap: "wrap" }}>
        <h2 style={{ margin: 0 }}>Reglas de contabilización</h2>
        <button className="btn small" onClick={abrirReglaNueva}>+ Nueva regla</button>
      </div>
      <div style={{ background: "var(--surface)", border: "1px solid var(--line)", borderRadius: "var(--radius)", boxShadow: "var(--shadow)", overflow: "hidden" }}>
        {reglas === null ? <p className="muted" style={{ padding: 16, margin: 0 }}>Cargando…</p> : reglas.length === 0 ? (
          <p className="muted" style={{ padding: 16, margin: 0 }}>Sin reglas: lo que no tiene cuenta en su artículo, su familia o su proveedor va a la general (705 en ventas, 629 en compras).</p>
        ) : (
          <table style={{ width: "100%", borderCollapse: "collapse", fontSize: 13 }}>
            <thead>
              <tr style={{ color: "var(--muted)", textAlign: "left" }}>
                <th style={{ padding: "8px 12px", fontWeight: 600 }}>Sentido</th>
                <th style={{ padding: "8px 12px", fontWeight: 600 }}>Ámbito</th>
                <th style={{ padding: "8px 12px", fontWeight: 600 }}>Cuenta</th>
                <th style={{ padding: "8px 12px" }}></th>
              </tr>
            </thead>
            <tbody>
              {reglas.map((r) => (
                <tr key={r.id} style={{ borderTop: "1px solid var(--line)", cursor: "pointer" }} onClick={() => abrirReglaEdicion(r)}>
                  <td style={{ padding: "8px 12px" }}><span className="pill" style={{ fontSize: 11 }}>{r.sentido}</span></td>
                  <td style={{ padding: "8px 12px" }}>{ambitoRegla(r)}</td>
                  <td style={{ padding: "8px 12px" }}><strong className="mono">{r.cuentaCodigo}</strong></td>
                  <td style={{ padding: "8px 12px", textAlign: "right" }}>
                    <button className="btn ghost small" onClick={(e) => { e.stopPropagation(); void eliminarRegla(r); }} style={{ color: "var(--neg)" }}>Eliminar</button>
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        )}
      </div>

      {ficha && (
        <FormularioFamilia key={ficha.familia?.id ?? `nueva-${ficha.padreId}`} familia={ficha.familia} padreId={ficha.padreId} familias={familias ?? []}
          impuestos={impuestos} general={general} onCerrar={() => setFicha(null)} onCambio={cargar} />
      )}

      {reglaAbierta && (
        <Modal titulo={reglaEditando ? "Editar regla" : "Nueva regla de contabilización"} onGuardar={guardarRegla} onCerrar={() => setReglaAbierta(false)}>
          <div style={{ display: "grid", gridTemplateColumns: "1fr 1fr", gap: 12 }}>
            <div>
              <label htmlFor="r_sentido">Sentido</label>
              <select id="r_sentido" value={reglaForm.sentido} onChange={(e) => setReglaForm({ ...reglaForm, sentido: e.target.value })}>
                <option value="Venta">Venta (ingreso)</option>
                <option value="Compra">Compra (gasto)</option>
              </select>
            </div>
            <div>
              <label htmlFor="r_cuenta">Cuenta</label>
              <input id="r_cuenta" value={reglaForm.cuentaCodigo} onChange={(e) => setReglaForm({ ...reglaForm, cuentaCodigo: e.target.value })} />
            </div>
          </div>
          <div style={{ display: "grid", gridTemplateColumns: "1fr 1fr", gap: 12 }}>
            <div>
              <label htmlFor="r_familia">Familia</label>
              <select id="r_familia" value={reglaForm.familia} onChange={(e) => setReglaForm({ ...reglaForm, familia: e.target.value })}>
                <option value="">— Cualquiera —</option>
                {(familias ?? []).map((f) => <option key={f.id} value={f.nombre}>{f.rutaCompleta}</option>)}
              </select>
            </div>
            <div>
              <label htmlFor="r_tipo">Tipo de tercero</label>
              <select id="r_tipo" value={reglaForm.tipoTercero} onChange={(e) => setReglaForm({ ...reglaForm, tipoTercero: e.target.value })}>
                <option value="">— Cualquiera —</option>
                {tipos.map((t) => <option key={t.id} value={t.nombre}>{t.nombre}</option>)}
              </select>
            </div>
          </div>
        </Modal>
      )}
    </div>
  );
}

interface PropsFamilia {
  /** La familia a editar; null para darla de alta. */
  familia: Familia | null;
  padreId: string;
  familias: Familia[];
  impuestos: Impuesto[];
  general: string;
  onCerrar: () => void;
  onCambio: () => void;
}

/** Alta y edición de una familia: sus datos, el IVA de sus artículos nuevos y sus cuentas en la empresa. */
function FormularioFamilia({ familia, padreId, familias, impuestos, general, onCerrar, onCambio }: PropsFamilia) {
  const toast = useToast();
  const [editando, setEditando] = useState(familia);
  const [form, setForm] = useState<Form>(() => (familia ? {
    nombre: familia.nombre, codigo: familia.codigo ?? "", padreId: familia.padreId ?? "",
    codigoIvaDefecto: familia.codigoIvaDefecto ?? "", codigoIvaCompraDefecto: familia.codigoIvaCompraDefecto ?? "",
    margenObjetivo: familia.margenObjetivo != null ? String(familia.margenObjetivo) : "", activo: familia.activo,
  } : { ...vacio, padreId }));

  const padres = familias.filter((f) => f.id !== editando?.id);
  // Lo que recibe la familia si no fija lo suyo: lo de la familia de la que cuelga, o lo de la empresa.
  const padre = familias.find((f) => f.id === form.padreId);
  const contables = useCuentasContables({ recurso: "familias", id: editando?.id, familia: padre, familiaGuardada: editando?.padreId });
  const ivaHeredado = padre?.codigoIvaEfectivo ? `El de ${padre.nombre} (${padre.codigoIvaEfectivo})` : `El general de la empresa (${general})`;
  const ivaCompraHeredado = padre?.codigoIvaCompraEfectivo ? `El de ${padre.nombre} (${padre.codigoIvaCompraEfectivo})` : "El mismo que el de venta";

  async function guardar() {
    const cuerpo = {
      nombre: form.nombre.trim(), codigo: form.codigo.trim() || null, padreId: form.padreId || null,
      codigoIvaDefecto: form.codigoIvaDefecto || null, codigoIvaCompraDefecto: form.codigoIvaCompraDefecto || null,
      margenObjetivo: form.margenObjetivo.trim() === "" ? null : Number(form.margenObjetivo), activo: form.activo,
    };
    const falloCuentas = contables.revisar();
    if (falloCuentas) throw new Error(falloCuentas);
    const guardada = editando ? await api.put<Familia>(`/familias/${editando.id}`, cuerpo) : await api.post<Familia>("/familias", cuerpo);
    const id = guardada?.id ?? editando?.id;
    if (id) {
      try {
        await contables.guardar(id);
      } catch (e) {
        // La familia ya está guardada: se sigue sobre ella para corregir solo las cuentas.
        if (!editando && guardada) setEditando(guardada);
        onCambio();
        throw e;
      }
    }
    toast("Familia guardada.", "ok"); onCambio(); onCerrar();
  }
  async function eliminar() {
    if (!editando || !window.confirm(`¿Eliminar la familia «${editando.nombre}»?`)) return;
    try { await api.del(`/familias/${editando.id}`); toast("Familia eliminada.", "ok"); onCambio(); onCerrar(); }
    catch (e) { toast(e instanceof Error ? e.message : "No se pudo eliminar.", "err"); }
  }

  return (
    <Modal titulo={editando ? `Editar ${editando.nombre}` : form.padreId ? "Nueva subfamilia" : "Nueva familia"} onGuardar={guardar} onCerrar={onCerrar} ancho={860}>
      <label htmlFor="f_nombre">Nombre</label>
      <input id="f_nombre" value={form.nombre} onChange={(e) => setForm({ ...form, nombre: e.target.value })} />
      <div style={{ display: "grid", gridTemplateColumns: "1fr 1fr", gap: 12 }}>
        <div>
          <label htmlFor="f_codigo">Código</label>
          <input id="f_codigo" value={form.codigo} onChange={(e) => setForm({ ...form, codigo: e.target.value })} />
        </div>
        <div>
          <label htmlFor="f_padre">Familia padre</label>
          <select id="f_padre" value={form.padreId} onChange={(e) => setForm({ ...form, padreId: e.target.value })}>
            <option value="">— Raíz —</option>
            {padres.map((p) => <option key={p.id} value={p.id}>{p.rutaCompleta}</option>)}
          </select>
        </div>
      </div>
      <div style={{ display: "grid", gridTemplateColumns: "1fr 1fr", gap: 12 }}>
        <div>
          <label htmlFor="f_iva">IVA de venta</label>
          <SelectorIva id="f_iva" valor={form.codigoIvaDefecto} opciones={impuestosDeVenta(impuestos)} vacio={ivaHeredado} onCambio={(codigoIvaDefecto) => setForm({ ...form, codigoIvaDefecto })} />
        </div>
        <div>
          <label htmlFor="f_ivac">IVA de compra</label>
          <SelectorIva id="f_ivac" valor={form.codigoIvaCompraDefecto} opciones={impuestosDeCompra(impuestos)} vacio={ivaCompraHeredado} onCambio={(codigoIvaCompraDefecto) => setForm({ ...form, codigoIvaCompraDefecto })} />
        </div>
      </div>
      <div style={{ display: "grid", gridTemplateColumns: "1fr 1fr", gap: 12 }}>
        <div>
          <label htmlFor="f_margen">Margen objetivo (%)</label>
          <input id="f_margen" type="number" value={form.margenObjetivo} onChange={(e) => setForm({ ...form, margenObjetivo: e.target.value })} />
        </div>
      </div>
      <CuentasContables estado={contables} />
      {editando && (
        <div style={{ display: "flex", alignItems: "center", justifyContent: "space-between", marginTop: 16 }}>
          <label style={{ display: "flex", alignItems: "center", gap: 8, margin: 0 }}>
            <input type="checkbox" style={{ width: "auto" }} checked={form.activo} onChange={(e) => setForm({ ...form, activo: e.target.checked })} /> Activa
          </label>
          <button type="button" className="btn small secondary" onClick={eliminar} style={{ color: "var(--neg)" }}>Eliminar</button>
        </div>
      )}
    </Modal>
  );
}
