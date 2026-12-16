import { useCallback, useEffect, useMemo, useState } from "react";
import { api } from "../lib/cliente";
import { useToast } from "../lib/toast";
import { eur } from "../lib/format";
import { DataTable, type Columna } from "../components/DataTable";
import { Modal } from "../components/Modal";

interface Inmovilizado {
  id: string; codigo: string; descripcion: string; cuentaActivo: string; cuentaAmortizacion: string; cuentaDotacion: string;
  fechaAdquisicion: string; fechaAlta: string; valorAdquisicion: number; valorResidual: number;
  periodicidad: string; metodoContable: string; vidaUtilContable: number; porcentajeDegresivoContable: number;
  metodoFiscal: string; vidaUtilFiscal: number; porcentajeDegresivoFiscal: number;
  estado: string; amortizacionAcumulada: number; valorNetoContable: number; fechaBaja: string | null; valorEnajenacion: number | null;
}
interface FilaCuadro { ejercicio: number; contable: number; fiscal: number; diferenciaTemporaria: number; contabilizado: number; }
interface Cuadro { codigo: string; descripcion: string; baseAmortizable: number; amortizacionAcumulada: number; valorNetoContable: number; filas: FilaCuadro[]; }

const hoy = () => new Date().toISOString().slice(0, 10);
const RUTA = "/contabilidad/inmovilizado";
const vacio = () => ({
  codigo: "", descripcion: "", cuentaActivo: "2170", cuentaAmortizacion: "2817", cuentaDotacion: "6817",
  fechaAdquisicion: hoy(), fechaAlta: hoy(), valorAdquisicion: "", valorResidual: "0",
  periodicidad: "Anual", metodoContable: "Lineal", vidaUtilContable: "10", porcentajeDegresivoContable: "0",
  metodoFiscal: "Lineal", vidaUtilFiscal: "10", porcentajeDegresivoFiscal: "0",
});

function estadoPill(e: string) {
  const map: Record<string, string> = { Activo: "ok", DadoDeBaja: "err", Enajenado: "" };
  const txt: Record<string, string> = { DadoDeBaja: "Baja" };
  return <span className={`pill ${map[e] ?? ""}`}>{txt[e] ?? e}</span>;
}

export function Inmovilizado() {
  const toast = useToast();
  const [lista, setLista] = useState<Inmovilizado[] | null>(null);
  const [error, setError] = useState("");
  const [nuevo, setNuevo] = useState(false);
  const [form, setForm] = useState(vacio());
  const [detalle, setDetalle] = useState<Inmovilizado | null>(null);
  const [cuadro, setCuadro] = useState<Cuadro | null>(null);
  const [enajenar, setEnajenar] = useState<Inmovilizado | null>(null);
  const [enForm, setEnForm] = useState({ fecha: hoy(), valorEnajenacion: "", porcentajeIva: "21" });

  const cargar = useCallback(() => {
    api.get<Inmovilizado[]>(RUTA).then(setLista).catch((e: Error) => setError(e.message));
  }, []);
  useEffect(cargar, [cargar]);

  const totales = useMemo(() => {
    const activos = (lista ?? []).filter((i) => i.estado === "Activo");
    return { num: activos.length, vnc: activos.reduce((s, i) => s + i.valorNetoContable, 0) };
  }, [lista]);

  function setF(campo: string, valor: string) { setForm((f) => ({ ...f, [campo]: valor })); }

  async function crear() {
    const body = {
      codigo: form.codigo.trim(), descripcion: form.descripcion.trim(),
      cuentaActivo: form.cuentaActivo.trim(), cuentaAmortizacion: form.cuentaAmortizacion.trim(), cuentaDotacion: form.cuentaDotacion.trim(),
      fechaAdquisicion: form.fechaAdquisicion, fechaAlta: form.fechaAlta,
      valorAdquisicion: Number(form.valorAdquisicion) || 0, valorResidual: Number(form.valorResidual) || 0,
      periodicidad: form.periodicidad, metodoContable: form.metodoContable, vidaUtilContable: Number(form.vidaUtilContable) || 0, porcentajeDegresivoContable: Number(form.porcentajeDegresivoContable) || 0,
      metodoFiscal: form.metodoFiscal, vidaUtilFiscal: Number(form.vidaUtilFiscal) || 0, porcentajeDegresivoFiscal: Number(form.porcentajeDegresivoFiscal) || 0,
    };
    const r = await api.post<Inmovilizado>(RUTA, body).catch((e: Error) => { toast(e.message, "err"); return null; });
    if (!r) return;
    setNuevo(false); setForm(vacio());
    toast("Inmovilizado dado de alta.", "ok"); cargar();
  }
  async function verCuadro(i: Inmovilizado) {
    setDetalle(i);
    const c = await api.get<Cuadro>(`${RUTA}/${i.id}/cuadro`).catch(() => null);
    setCuadro(c);
  }
  async function amortizar() {
    const r = await api.post<{ asientosGenerados: number; totalDotado: number }>(`${RUTA}/amortizar`).catch((e: Error) => { toast(e.message, "err"); return null; });
    if (!r) return;
    toast(`${r.asientosGenerados} asiento(s) · ${eur(r.totalDotado)} dotado.`, "ok"); cargar();
  }
  async function baja(i: Inmovilizado) {
    await api.post(`${RUTA}/${i.id}/baja`, { fecha: hoy() }).catch((e: Error) => toast(e.message, "err"));
    toast("Inmovilizado dado de baja.", "ok"); setDetalle(null); cargar();
  }
  async function confirmarEnajenar() {
    if (!enajenar) return;
    await api.post(`${RUTA}/${enajenar.id}/enajenar`, { fecha: enForm.fecha, valorEnajenacion: Number(enForm.valorEnajenacion) || 0, porcentajeIva: Number(enForm.porcentajeIva) || 0 })
      .catch((e: Error) => toast(e.message, "err"));
    toast("Inmovilizado enajenado.", "ok"); setEnajenar(null); setDetalle(null); cargar();
  }

  const cols: Columna<Inmovilizado>[] = [
    { clave: "codigo", titulo: "Código", render: (i) => <strong className="mono">{i.codigo}</strong> },
    { clave: "desc", titulo: "Descripción", render: (i) => i.descripcion },
    { clave: "valor", titulo: "Adquisición", numerica: true, render: (i) => eur(i.valorAdquisicion) },
    { clave: "amort", titulo: "Amortizado", numerica: true, render: (i) => eur(i.amortizacionAcumulada) },
    { clave: "vnc", titulo: "Valor neto", numerica: true, render: (i) => <strong>{eur(i.valorNetoContable)}</strong> },
    { clave: "estado", titulo: "Estado", render: (i) => estadoPill(i.estado) },
  ];

  return (
    <div>
      <div style={{ display: "flex", justifyContent: "space-between", alignItems: "center", marginBottom: 16, gap: 12, flexWrap: "wrap" }}>
        <h1 style={{ margin: 0 }}>Inmovilizado</h1>
        <div style={{ display: "flex", gap: 8, alignItems: "center" }}>
          {lista && <span className="pill">{totales.num} activos · {eur(totales.vnc)} VNC</span>}
          <button className="btn secondary" onClick={amortizar}>Amortizar ejercicio</button>
          <button className="btn" onClick={() => { setForm(vacio()); setNuevo(true); }}>Alta inmovilizado</button>
        </div>
      </div>
      {error && <p style={{ color: "var(--neg)" }}>{error}</p>}
      {lista === null && !error && <p className="muted">Cargando…</p>}
      {lista && (
        <div style={{ background: "var(--surface)", border: "1px solid var(--line)", borderRadius: "var(--radius)", boxShadow: "var(--shadow)", overflow: "hidden" }}>
          <DataTable columnas={cols} filas={lista} claveFila={(i) => i.id} onFila={verCuadro} vacio="No hay elementos de inmovilizado." />
        </div>
      )}

      {nuevo && (
        <Modal titulo="Alta de inmovilizado" onGuardar={crear} onCerrar={() => setNuevo(false)} textoGuardar="Dar de alta">
          <div style={{ display: "grid", gridTemplateColumns: "1fr 2fr", gap: 12 }}>
            <div><label htmlFor="im_cod">Código</label><input id="im_cod" value={form.codigo} onChange={(e) => setF("codigo", e.target.value)} placeholder="INM001" /></div>
            <div><label htmlFor="im_desc">Descripción</label><input id="im_desc" value={form.descripcion} onChange={(e) => setF("descripcion", e.target.value)} placeholder="Furgoneta, equipo…" /></div>
          </div>
          <div style={{ display: "grid", gridTemplateColumns: "1fr 1fr 1fr", gap: 12 }}>
            <div><label htmlFor="im_adq">Fecha adquisición</label><input id="im_adq" type="date" value={form.fechaAdquisicion} onChange={(e) => setF("fechaAdquisicion", e.target.value)} /></div>
            <div><label htmlFor="im_valor">Valor adquisición (€)</label><input id="im_valor" type="number" step="0.01" value={form.valorAdquisicion} onChange={(e) => setF("valorAdquisicion", e.target.value)} /></div>
            <div><label htmlFor="im_resid">Valor residual (€)</label><input id="im_resid" type="number" step="0.01" value={form.valorResidual} onChange={(e) => setF("valorResidual", e.target.value)} /></div>
          </div>
          <div style={{ display: "grid", gridTemplateColumns: "1fr 1fr 1fr", gap: 12 }}>
            <div><label htmlFor="im_ca">Cuenta activo</label><input id="im_ca" value={form.cuentaActivo} onChange={(e) => setF("cuentaActivo", e.target.value)} /></div>
            <div><label htmlFor="im_cam">Cuenta amortización</label><input id="im_cam" value={form.cuentaAmortizacion} onChange={(e) => setF("cuentaAmortizacion", e.target.value)} /></div>
            <div><label htmlFor="im_cdo">Cuenta dotación</label><input id="im_cdo" value={form.cuentaDotacion} onChange={(e) => setF("cuentaDotacion", e.target.value)} /></div>
          </div>
          <div style={{ display: "grid", gridTemplateColumns: "1fr 1fr 1fr", gap: 12 }}>
            <div>
              <label htmlFor="im_per">Periodicidad</label>
              <select id="im_per" value={form.periodicidad} onChange={(e) => setF("periodicidad", e.target.value)}>
                <option value="Anual">Anual</option><option value="Mensual">Mensual</option>
              </select>
            </div>
            <div>
              <label htmlFor="im_mc">Método contable</label>
              <select id="im_mc" value={form.metodoContable} onChange={(e) => setF("metodoContable", e.target.value)}>
                <option value="Lineal">Lineal</option><option value="Degresivo">Degresivo</option><option value="Digitos">Dígitos</option>
              </select>
            </div>
            <div><label htmlFor="im_vuc">Vida útil contable (años)</label><input id="im_vuc" type="number" value={form.vidaUtilContable} onChange={(e) => setF("vidaUtilContable", e.target.value)} /></div>
          </div>
          <div style={{ display: "grid", gridTemplateColumns: "1fr 1fr", gap: 12 }}>
            <div>
              <label htmlFor="im_mf">Método fiscal</label>
              <select id="im_mf" value={form.metodoFiscal} onChange={(e) => setF("metodoFiscal", e.target.value)}>
                <option value="Lineal">Lineal</option><option value="Degresivo">Degresivo</option><option value="Digitos">Dígitos</option>
              </select>
            </div>
            <div><label htmlFor="im_vuf">Vida útil fiscal (años)</label><input id="im_vuf" type="number" value={form.vidaUtilFiscal} onChange={(e) => setF("vidaUtilFiscal", e.target.value)} /></div>
          </div>
        </Modal>
      )}

      {detalle && (
        <Modal titulo={`Inmovilizado ${detalle.codigo} · ${detalle.descripcion}`} onCerrar={() => { setDetalle(null); setCuadro(null); }}>
          <div style={{ display: "flex", justifyContent: "space-between", gap: 8, flexWrap: "wrap", marginBottom: 12 }}>
            <span>{estadoPill(detalle.estado)} <span className="muted">· {eur(detalle.valorAdquisicion)} · VNC {eur(detalle.valorNetoContable)}</span></span>
            {detalle.estado === "Activo" && (
              <div style={{ display: "flex", gap: 8 }}>
                <button className="btn small secondary" onClick={() => { setEnForm({ fecha: hoy(), valorEnajenacion: "", porcentajeIva: "21" }); setEnajenar(detalle); }}>Enajenar</button>
                <button className="btn small ghost" onClick={() => baja(detalle)}>Dar de baja</button>
              </div>
            )}
          </div>
          {cuadro === null ? <p className="muted">Cargando cuadro…</p> : (
            <div style={{ maxHeight: 340, overflow: "auto" }}>
              <table style={{ width: "100%", borderCollapse: "collapse", fontSize: 13 }}>
                <thead><tr style={{ color: "var(--muted)", textAlign: "right" }}>
                  <th style={{ textAlign: "left", padding: "6px 8px" }}>Ejercicio</th><th style={{ padding: "6px 8px" }}>Contable</th><th style={{ padding: "6px 8px" }}>Fiscal</th><th style={{ padding: "6px 8px" }}>Dif. temp.</th><th style={{ padding: "6px 8px" }}>Contabilizado</th>
                </tr></thead>
                <tbody>
                  {cuadro.filas.map((f) => (
                    <tr key={f.ejercicio} style={{ borderTop: "1px solid var(--line)", textAlign: "right" }}>
                      <td style={{ textAlign: "left", padding: "6px 8px" }}>{f.ejercicio}</td>
                      <td style={{ padding: "6px 8px" }}>{eur(f.contable)}</td><td style={{ padding: "6px 8px" }}>{eur(f.fiscal)}</td>
                      <td style={{ padding: "6px 8px" }}>{eur(f.diferenciaTemporaria)}</td><td style={{ padding: "6px 8px" }}>{eur(f.contabilizado)}</td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          )}
        </Modal>
      )}

      {enajenar && (
        <Modal titulo={`Enajenar ${enajenar.codigo}`} onGuardar={confirmarEnajenar} onCerrar={() => setEnajenar(null)} textoGuardar="Enajenar">
          <div style={{ display: "grid", gridTemplateColumns: "1fr 1fr", gap: 12 }}>
            <div><label htmlFor="en_fecha">Fecha</label><input id="en_fecha" type="date" value={enForm.fecha} onChange={(e) => setEnForm({ ...enForm, fecha: e.target.value })} /></div>
            <div><label htmlFor="en_valor">Valor de venta (€)</label><input id="en_valor" type="number" step="0.01" value={enForm.valorEnajenacion} onChange={(e) => setEnForm({ ...enForm, valorEnajenacion: e.target.value })} /></div>
          </div>
          <label htmlFor="en_iva">% IVA</label>
          <input id="en_iva" type="number" step="0.01" value={enForm.porcentajeIva} onChange={(e) => setEnForm({ ...enForm, porcentajeIva: e.target.value })} />
        </Modal>
      )}
    </div>
  );
}
