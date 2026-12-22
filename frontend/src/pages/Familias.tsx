import { useCallback, useEffect, useMemo, useState } from "react";
import { api } from "../lib/cliente";
import { sesion } from "../lib/sesion";
import { useToast } from "../lib/toast";
import { Modal } from "../components/Modal";
import { FichaEnPagina } from "../components/Ficha";
import { RutaFicha, useFichaDeLista, useIr } from "../lib/ruta";
import { USOS_CUENTA, type CuentaContable } from "../lib/cuentasContables";
import { SEGUIMIENTOS, nombreClase } from "../lib/articulos";
import type { Familia } from "../lib/familias";
import { FichaFamilia } from "./FichaFamilia";

// Maestro de familias de artículos como ÁRBOL visual (familia → subfamilia) con lo que fija cada una y sus cuentas en la
// empresa a la vista, y las reglas de contabilización por familia y tipo de tercero para lo que no tiene cuenta propia.
// La ficha se abre a página completa (/familias/{id}, /familias/nuevo).

interface TipoTercero { id: string; nombre: string; ambito: string; }
interface Regla { id: string; sentido: string; familia: string | null; tipoTercero: string | null; cuentaCodigo: string; especificidad: number; }

interface ReglaForm { sentido: string; familia: string; tipoTercero: string; cuentaCodigo: string; }
const reglaVacia: ReglaForm = { sentido: "Venta", familia: "", tipoTercero: "", cuentaCodigo: "" };

export function Familias() {
  const toast = useToast();
  const [familias, setFamilias] = useState<Familia[] | null>(null);
  const [tipos, setTipos] = useState<TipoTercero[]>([]);
  const [reglas, setReglas] = useState<Regla[] | null>(null);
  const [cuentas, setCuentas] = useState<(CuentaContable & { familiaId: string })[]>([]);
  const [error, setError] = useState("");
  const [verInactivas, setVerInactivas] = useState(false);
  const [busqueda, setBusqueda] = useState("");
  const [colapsadas, setColapsadas] = useState<Set<string>>(new Set());

  const { ficha, abrir, cerrar, ruta, navegacion } = useFichaDeLista(familias, {
    cargar: (id) => api.get<Familia>(`/familias/${id}`),
    alFallar: (m) => toast(m, "err"),
  });
  const ir = useIr();
  const puedeEditar = sesion.tienePermiso("producto.gestionar");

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

  // Las que coinciden con la búsqueda, con las familias de las que cuelgan para situarlas.
  const encontradas = useMemo(() => {
    const llano = (t: string | null) => (t ?? "").normalize("NFD").replace(/[\u0300-\u036f]/g, "").toLowerCase();
    const q = llano(busqueda.trim());
    if (!q) return null;
    const ids = new Set<string>();
    for (const f of familias ?? []) {
      if (![f.codigo, f.nombre, f.prefijoArticulos].some((t) => llano(t).includes(q))) continue;
      for (let x: Familia | undefined = f; x && !ids.has(x.id); x = (familias ?? []).find((y) => y.id === x?.padreId)) ids.add(x.id);
    }
    return ids;
  }, [familias, busqueda]);

  // Árbol a partir de la lista plana (cada familia trae padreId y nivel).
  const porPadre = useMemo(() => {
    const m = new Map<string | null, Familia[]>();
    for (const f of familias ?? []) {
      if (!verInactivas && !f.activo) continue;
      if (encontradas && !encontradas.has(f.id)) continue;
      const k = f.padreId;
      (m.get(k) ?? m.set(k, []).get(k)!).push(f);
    }
    for (const arr of m.values()) arr.sort((a, b) => (a.codigo ?? a.nombre).localeCompare(b.codigo ?? b.nombre, "es"));
    return m;
  }, [familias, verInactivas, encontradas]);
  const inactivas = (familias ?? []).filter((f) => !f.activo).length;
  // En el orden del árbol, para pasar de una ficha a la siguiente.
  const enOrden = useMemo(() => {
    const filas: Familia[] = [];
    const recorrer = (padre: string | null) => (porPadre.get(padre) ?? []).forEach((f) => { filas.push(f); recorrer(f.id); });
    recorrer(null);
    return filas;
  }, [porPadre]);

  function alternar(id: string) {
    setColapsadas((s) => { const n = new Set(s); n.has(id) ? n.delete(id) : n.add(id); return n; });
  }

  const abrirNuevo = (padreId = "") => abrir(null, padreId ? new URLSearchParams({ padre: padreId }) : undefined);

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
    const colapsado = !encontradas && colapsadas.has(f.id);
    return (
      <>
        <div className="fam-fila" style={{ paddingLeft: 12 + f.nivel * 22 }} onClick={() => abrir(f)}>
          <button
            className="fam-chevron"
            aria-label={tieneHijos ? (colapsado ? "Expandir" : "Contraer") : undefined}
            onClick={(e) => { e.stopPropagation(); if (tieneHijos) alternar(f.id); }}
            style={{ visibility: tieneHijos ? "visible" : "hidden" }}
          >{colapsado ? "▸" : "▾"}</button>
          {f.codigo && <span className="mono fam-cod">{f.codigo}</span>}
          <span className="fam-nom" style={{ fontWeight: f.nivel === 0 ? 650 : 500 }}>{f.nombre}</span>
          {!f.activo && <span className="pill err">De baja</span>}
          {f.articulos > 0 && <span className="fam-cuantos">{f.articulos === 1 ? "1 artículo" : `${f.articulos} artículos`}</span>}
          <span className="fam-chips">
            {f.codigoIvaDefecto && <span className="fam-chip" title="IVA de venta">{f.codigoIvaDefecto}</span>}
            {f.codigoIvaCompraDefecto && <span className="fam-chip" title="IVA de compra">Compra {f.codigoIvaCompraDefecto}</span>}
            {f.clase && <span className="fam-chip" title="Clase de sus artículos">{nombreClase(f.clase)}</span>}
            {f.seguimiento && f.seguimiento !== "Ninguno" && <span className="fam-chip" title="Trazabilidad">{SEGUIMIENTOS.find((s) => s.valor === f.seguimiento)?.nombre}</span>}
            {f.margenObjetivo !== null && f.margenObjetivo !== undefined && <span className="fam-chip" title="Margen objetivo">{f.margenObjetivo.toLocaleString("es-ES")} %</span>}
            {USOS_CUENTA.filter((u) => !u.siNo).map((u) => {
              const suya = cuentas.find((c) => c.familiaId === f.id && c.uso === u.valor && !c.tipoTercero);
              return suya && <span key={u.valor} className="fam-chip" title={`Cuenta de ${u.nombre.toLowerCase()}`}>{u.nombre} <span className="mono">{suya.cuenta}</span></span>;
            })}
          </span>
          {puedeEditar && f.activo && <button className="btn ghost small fam-add" title="Añadir subfamilia" onClick={(e) => { e.stopPropagation(); abrirNuevo(f.id); }}>+ sub</button>}
        </div>
        {tieneHijos && !colapsado && hijos.map((h) => <Nodo key={h.id} f={h} />)}
      </>
    );
  }

  return (
    <>
    <RutaFicha base="/familias" {...ruta} />
    {ficha ? (
      <FichaEnPagina {...navegacion(enOrden)}>
        <FichaFamilia
          key={ficha.apertura}
          familia={ficha.registro}
          padreId={ficha.consulta.get("padre") ?? undefined}
          pestana={ficha.consulta.get("pestana") ?? undefined}
          onCerrar={cerrar}
          onGuardado={(_, mensaje) => {
            cerrar();
            toast(mensaje, "ok");
            cargar();
            cargarReglas();
          }}
          onCambio={cargar}
          onAbrirFamilia={(f) => abrir(f)}
          onNuevaSubfamilia={abrirNuevo}
          onAbrirArticulo={ir && ((id) => ir(`/productos/${id}`))}
        />
      </FichaEnPagina>
    ) : (
    <div>
      <style>{`
        .fam-fila{display:flex;align-items:center;gap:10px;padding-top:9px;padding-bottom:9px;padding-right:12px;border-top:1px solid var(--line);cursor:pointer}
        .fam-fila:first-child{border-top:0}
        .fam-fila:hover{background:var(--field)}
        .fam-chevron{border:0;background:transparent;color:var(--muted);cursor:pointer;width:18px;padding:0;font-size:12px;line-height:1}
        .fam-cod{font-size:12px;color:var(--muted);background:var(--field);border:1px solid var(--line);border-radius:6px;padding:1px 6px}
        .fam-nom{color:var(--ink)}
        .fam-cuantos{font-size:12px;color:var(--muted);white-space:nowrap}
        .fam-chips{margin-left:auto;display:flex;gap:6px;align-items:center;flex-wrap:wrap;justify-content:flex-end}
        .fam-chip{font-size:11.5px;color:var(--ink);background:var(--accent-soft);border-radius:3px;padding:1px 7px;white-space:nowrap}
        .fam-add{opacity:0;transition:opacity .12s;white-space:nowrap}
        .fam-fila:hover .fam-add{opacity:1}
        @media(max-width:860px){.fam-chips{display:none}.fam-add{opacity:1}}
      `}</style>

      <div className="cabecera-lista">
        <h1>Familias</h1>
        <div className="acciones-lista">
          <input className="buscador" type="search" aria-label="Buscar familias" placeholder="Buscar" value={busqueda} onChange={(e) => setBusqueda(e.target.value)} />
          {(inactivas > 0 || verInactivas) && (
            <button type="button" className={verInactivas ? "btn small ghost" : "btn small secondary"} aria-pressed={verInactivas} onClick={() => setVerInactivas((v) => !v)}>
              {verInactivas ? "Mostrando las de baja" : "Incluir las de baja"} <span className="cuenta">{inactivas}</span>
            </button>
          )}
          {puedeEditar && <button className="btn small" onClick={() => abrirNuevo()}>+ Nueva familia</button>}
        </div>
      </div>

      {error && <p style={{ color: "var(--neg)" }}>{error}</p>}
      {familias === null && !error && <p className="muted">Cargando…</p>}

      {familias && (
        <div style={{ background: "var(--surface)", border: "1px solid var(--line)", borderRadius: "var(--radius)", boxShadow: "var(--shadow)", overflow: "hidden" }}>
          {raices.length === 0 ? <p className="muted" style={{ padding: 16, margin: 0 }}>{encontradas ? "Ninguna coincide con la búsqueda." : "Sin familias."}</p> : raices.map((f) => <Nodo key={f.id} f={f} />)}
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
    )}
    </>
  );
}
