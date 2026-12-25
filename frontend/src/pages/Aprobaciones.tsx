import { useCallback, useEffect, useState } from "react";
import { api } from "../lib/cliente";
import { useToast } from "../lib/toast";
import { eur, fecha } from "../lib/format";
import { Enlace } from "../components/Enlace";
import { Modal } from "../components/Modal";

interface Regla { id: string; tipoDocumento: string; umbralImporte: number; activa: boolean; }
interface Solicitud {
  id: string; tipoDocumento: string; documentoId: string; referencia: string; importe: number;
  solicitanteUsuarioId: string; estado: string; aprobadorUsuarioId: string | null; motivo: string | null;
  creadoEn: string; resueltaEn: string | null;
}
/** Los documentos cuya emisión se puede sujetar a aprobación, como los llama el servidor. */
const TIPOS = [{ valor: "Factura", nombre: "Factura de venta" }, { valor: "Gasto", nombre: "Gasto" }, { valor: "Pedido", nombre: "Pedido de compra" }];
const OTROS_NOMBRES: Record<string, string> = { PedidoCompra: "Pedido de compra", PedidoVenta: "Pedido de venta", Presupuesto: "Presupuesto" };
const nombreTipo = (tipo: string) => TIPOS.find((t) => t.valor === tipo)?.nombre ?? OTROS_NOMBRES[tipo] ?? tipo;

function estadoPill(e: string) {
  const map: Record<string, string> = { Pendiente: "warn", Aprobada: "ok", Rechazada: "err" };
  return <span className={`pill ${map[e] ?? ""}`}>{e}</span>;
}

export function Aprobaciones() {
  const toast = useToast();
  const [reglas, setReglas] = useState<Regla[]>([]);
  const [solicitudes, setSolicitudes] = useState<Solicitud[] | null>(null);
  const [filtro, setFiltro] = useState("Pendiente");
  const [error, setError] = useState("");
  const [config, setConfig] = useState(false);
  const [reglaForm, setReglaForm] = useState({ tipoDocumento: "Factura", umbralImporte: "", activa: true });

  const cargarReglas = useCallback(() => {
    api.get<Regla[]>("/aprobaciones/reglas").then(setReglas).catch(() => setReglas([]));
  }, []);
  const cargarSolicitudes = useCallback(() => {
    const q = filtro ? `?estado=${filtro}` : "";
    api.get<Solicitud[]>(`/aprobaciones/solicitudes${q}`).then(setSolicitudes).catch((e: Error) => setError(e.message));
  }, [filtro]);
  useEffect(() => { cargarReglas(); }, [cargarReglas]);
  useEffect(() => { cargarSolicitudes(); }, [cargarSolicitudes]);

  async function guardarRegla() {
    const r = await api.put<Regla>("/aprobaciones/reglas", { tipoDocumento: reglaForm.tipoDocumento, umbralImporte: Number(reglaForm.umbralImporte) || 0, activa: reglaForm.activa })
      .catch((e: Error) => { toast(e.message, "err"); return null; });
    if (!r) return;
    setConfig(false); setReglaForm({ tipoDocumento: "Factura", umbralImporte: "", activa: true });
    toast("Regla guardada.", "ok"); cargarReglas();
  }
  async function resolver(s: Solicitud, verbo: "aprobar" | "rechazar") {
    const body = verbo === "rechazar" ? { motivo: null } : undefined;
    const hecha = await api.post(`/aprobaciones/solicitudes/${s.id}/${verbo}`, body).then(() => true).catch((e: Error) => { toast(e.message, "err"); return false; });
    if (hecha) toast(verbo === "aprobar" ? "Solicitud aprobada." : "Solicitud rechazada.", "ok");
    cargarSolicitudes();
  }

  return (
    <div>
      <div style={{ display: "flex", justifyContent: "space-between", alignItems: "center", marginBottom: 16 }}>
        <h1 style={{ margin: 0 }}>Aprobaciones</h1>
        <button className="btn secondary" onClick={() => setConfig(true)}>Configurar regla</button>
      </div>
      {error && <p style={{ color: "var(--neg)" }}>{error}</p>}

      <h2 style={{ fontSize: 16, margin: "0 0 10px" }}>Reglas por umbral</h2>
      {reglas.length === 0 ? (
        <p className="muted">Sin reglas: no se exige aprobación por importe.</p>
      ) : (
        <div style={{ background: "var(--surface)", border: "1px solid var(--line)", borderRadius: "var(--radius)", overflow: "hidden", marginBottom: 24 }}>
          <table style={{ width: "100%", borderCollapse: "collapse", fontSize: 13 }}>
            <thead><tr style={{ color: "var(--muted)", textAlign: "left" }}><th style={{ padding: "8px 12px" }}>Tipo de documento</th><th style={{ padding: "8px 12px", textAlign: "right" }}>Umbral</th><th style={{ padding: "8px 12px" }}>Estado</th></tr></thead>
            <tbody>
              {reglas.map((r) => (
                <tr key={r.id} style={{ borderTop: "1px solid var(--line)", cursor: "pointer" }} onClick={() => { setReglaForm({ tipoDocumento: r.tipoDocumento, umbralImporte: String(r.umbralImporte), activa: r.activa }); setConfig(true); }}>
                  <td style={{ padding: "8px 12px" }}><strong>{nombreTipo(r.tipoDocumento)}</strong></td>
                  <td style={{ padding: "8px 12px", textAlign: "right" }}>{eur(r.umbralImporte)}</td>
                  <td style={{ padding: "8px 12px" }}>{r.activa ? <span className="pill ok">Activa</span> : <span className="pill">Inactiva</span>}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}

      <div style={{ display: "flex", justifyContent: "space-between", alignItems: "flex-end", marginBottom: 10, gap: 12, flexWrap: "wrap" }}>
        <h2 style={{ fontSize: 16, margin: 0 }}>Solicitudes</h2>
        <div>
          <label htmlFor="ap_filtro">Estado</label>
          <select id="ap_filtro" value={filtro} onChange={(e) => setFiltro(e.target.value)}>
            <option value="Pendiente">Pendientes</option>
            <option value="Aprobada">Aprobadas</option>
            <option value="Rechazada">Rechazadas</option>
            <option value="Anulada">Anuladas</option>
            <option value="">Todas</option>
          </select>
        </div>
      </div>
      {solicitudes === null && !error && <p className="muted">Cargando…</p>}
      {solicitudes && solicitudes.length === 0 && <p className="muted">No hay solicitudes {filtro ? `en estado ${filtro.toLowerCase()}` : ""}.</p>}
      {solicitudes && solicitudes.length > 0 && (
        <div style={{ background: "var(--surface)", border: "1px solid var(--line)", borderRadius: "var(--radius)", overflow: "auto" }}>
          <table style={{ width: "100%", borderCollapse: "collapse", fontSize: 13 }}>
            <thead>
              <tr style={{ color: "var(--muted)", textAlign: "left" }}>
                <th style={{ padding: "10px 12px" }}>Documento</th><th style={{ padding: "10px 12px" }}>Referencia</th>
                <th style={{ padding: "10px 12px", textAlign: "right" }}>Importe</th><th style={{ padding: "10px 12px" }}>Fecha</th>
                <th style={{ padding: "10px 12px" }}>Estado</th><th style={{ padding: "10px 12px" }} />
              </tr>
            </thead>
            <tbody>
              {solicitudes.map((s) => (
                <tr key={s.id} style={{ borderTop: "1px solid var(--line)" }}>
                  <td style={{ padding: "8px 12px" }}>{nombreTipo(s.tipoDocumento)}</td>
                  <td style={{ padding: "8px 12px" }}><strong>{s.tipoDocumento === "Pedido" ? <Enlace a={`/pedidos-compra/${s.documentoId}`}>{s.referencia}</Enlace> : s.referencia}</strong></td>
                  <td style={{ padding: "8px 12px", textAlign: "right", fontWeight: 600 }}>{eur(s.importe)}</td>
                  <td style={{ padding: "8px 12px" }}>{fecha(s.creadoEn)}</td>
                  <td style={{ padding: "8px 12px" }}>{estadoPill(s.estado)}</td>
                  <td style={{ padding: "8px 12px", textAlign: "right", whiteSpace: "nowrap" }}>
                    {s.estado === "Pendiente" && <>
                      <button className="btn small" onClick={() => resolver(s, "aprobar")}>Aprobar</button>{" "}
                      <button className="btn small ghost" onClick={() => resolver(s, "rechazar")}>Rechazar</button>
                    </>}
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}

      {config && (
        <Modal titulo="Configurar regla de aprobación" onGuardar={guardarRegla} onCerrar={() => setConfig(false)} textoGuardar="Guardar">
          <label htmlFor="rg_tipo">Tipo de documento</label>
          <select id="rg_tipo" value={reglaForm.tipoDocumento} onChange={(e) => setReglaForm({ ...reglaForm, tipoDocumento: e.target.value })}>
            {TIPOS.map((t) => (<option key={t.valor} value={t.valor}>{t.nombre}</option>))}
            {!TIPOS.some((t) => t.valor === reglaForm.tipoDocumento) && <option value={reglaForm.tipoDocumento}>{nombreTipo(reglaForm.tipoDocumento)}</option>}
          </select>
          <label htmlFor="rg_umbral">Umbral de importe (€)</label>
          <input id="rg_umbral" type="number" step="0.01" value={reglaForm.umbralImporte} onChange={(e) => setReglaForm({ ...reglaForm, umbralImporte: e.target.value })} />
          <label style={{ display: "flex", alignItems: "center", gap: 8, marginTop: 10 }}>
            <input type="checkbox" checked={reglaForm.activa} onChange={(e) => setReglaForm({ ...reglaForm, activa: e.target.checked })} /> Regla activa
          </label>
        </Modal>
      )}
    </div>
  );
}
