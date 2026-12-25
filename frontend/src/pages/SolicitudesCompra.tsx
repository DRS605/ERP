import { useCallback, useEffect, useState } from "react";
import { api } from "../lib/cliente";
import { useIr } from "../lib/ruta";
import { useToast } from "../lib/toast";
import { cantidad, fecha } from "../lib/format";
import { DataTable, type Columna } from "../components/DataTable";
import { Modal } from "../components/Modal";

interface LineaSol { id: string; descripcion: string; cantidad: number; }
interface Solicitud { id: string; estado: string; proveedorSugerido: string | null; notas: string | null; creadoEn: string; lineas: LineaSol[]; }
interface LineaForm { descripcion: string; cantidad: string; }

const lineaVacia = (): LineaForm => ({ descripcion: "", cantidad: "1" });

function estadoPill(e: string) {
  const map: Record<string, string> = { Borrador: "", Aprobada: "ok", Rechazada: "err", Convertida: "ok" };
  return <span className={`pill ${map[e] ?? ""}`}>{e}</span>;
}

export function SolicitudesCompra() {
  const toast = useToast();
  const ir = useIr();
  const [lista, setLista] = useState<Solicitud[] | null>(null);
  const [error, setError] = useState("");
  const [nuevo, setNuevo] = useState(false);
  const [cab, setCab] = useState({ proveedorSugerido: "", notas: "" });
  const [lineas, setLineas] = useState<LineaForm[]>([lineaVacia()]);
  const [detalle, setDetalle] = useState<Solicitud | null>(null);

  const cargar = useCallback(() => {
    api.get<Solicitud[]>("/compras/solicitudes").then(setLista).catch((e: Error) => setError(e.message));
  }, []);
  useEffect(cargar, [cargar]);

  async function crear() {
    const utiles = lineas.filter((l) => l.descripcion.trim() && Number(l.cantidad) > 0);
    if (utiles.length === 0) { toast("Añade al menos una línea.", "err"); return; }
    const r = await api.post<Solicitud>("/compras/solicitudes", {
      lineas: utiles.map((l) => ({ descripcion: l.descripcion.trim(), cantidad: Number(l.cantidad) || 0 })),
      proveedorSugerido: cab.proveedorSugerido.trim() || null, notas: cab.notas.trim() || null,
    }).catch((e: Error) => { toast(e.message, "err"); return null; });
    if (!r) return;
    setNuevo(false); setCab({ proveedorSugerido: "", notas: "" }); setLineas([lineaVacia()]);
    toast("Solicitud creada.", "ok"); cargar();
  }
  async function aprobar(s: Solicitud) {
    const hecha = await api.post(`/compras/solicitudes/${s.id}/aprobar`).then(() => true).catch((e: Error) => { toast(e.message, "err"); return false; });
    if (hecha) toast("Solicitud aprobada.", "ok");
    setDetalle(null); cargar();
  }
  async function rechazar(s: Solicitud) {
    const hecha = await api.post(`/compras/solicitudes/${s.id}/rechazar`, { motivo: null }).then(() => true).catch((e: Error) => { toast(e.message, "err"); return false; });
    if (hecha) toast("Solicitud rechazada.", "ok");
    setDetalle(null); cargar();
  }

  const cols: Columna<Solicitud>[] = [
    { clave: "fecha", titulo: "Fecha", render: (s) => fecha(s.creadoEn) },
    { clave: "prov", titulo: "Proveedor sugerido", render: (s) => s.proveedorSugerido || "—" },
    { clave: "lineas", titulo: "Líneas", numerica: true, render: (s) => String(s.lineas.length) },
    { clave: "notas", titulo: "Notas", render: (s) => s.notas || "—" },
    { clave: "estado", titulo: "Estado", filtro: "opciones", render: (s) => estadoPill(s.estado) },
  ];

  return (
    <div>
      <div style={{ display: "flex", justifyContent: "space-between", alignItems: "center", marginBottom: 16 }}>
        <h1 style={{ margin: 0 }}>Solicitudes de compra</h1>
        <button className="btn" onClick={() => setNuevo(true)}>Nueva solicitud</button>
      </div>
      {error && <p style={{ color: "var(--neg)" }}>{error}</p>}
      {lista === null && !error && <p className="muted">Cargando…</p>}
      {lista && (
        <div className="tarjeta-lista">
          <DataTable nombres={["solicitud", "solicitudes"]} exportarComo="solicitudes-compra" columnas={cols} filas={lista} claveFila={(s) => s.id} onFila={setDetalle} vacio="No hay solicitudes de compra." />
        </div>
      )}

      {nuevo && (
        <Modal titulo="Nueva solicitud de compra" onGuardar={crear} onCerrar={() => setNuevo(false)} textoGuardar="Crear">
          <label htmlFor="sc_prov">Proveedor sugerido</label>
          <input id="sc_prov" value={cab.proveedorSugerido} onChange={(e) => setCab({ ...cab, proveedorSugerido: e.target.value })} />
          <label htmlFor="sc_notas">Notas</label>
          <input id="sc_notas" value={cab.notas} onChange={(e) => setCab({ ...cab, notas: e.target.value })} />
          <div style={{ marginTop: 12, marginBottom: 6, display: "flex", justifyContent: "space-between", alignItems: "center" }}>
            <strong>Líneas</strong>
            <button className="btn small secondary" onClick={() => setLineas([...lineas, lineaVacia()])}>Añadir línea</button>
          </div>
          {lineas.map((l, i) => (
            <div key={i} style={{ display: "grid", gridTemplateColumns: "3fr 1fr auto", gap: 8, marginBottom: 8, alignItems: "end" }}>
              <div>
                {i === 0 && <label htmlFor={`sl_${i}`}>Descripción</label>}
                <input id={`sl_${i}`} value={l.descripcion} onChange={(e) => setLineas(lineas.map((x, j) => j === i ? { ...x, descripcion: e.target.value } : x))} aria-label="Descripción" />
              </div>
              <div>
                {i === 0 && <label>Cantidad</label>}
                <input type="number" step="0.001" value={l.cantidad} aria-label={`Cantidad línea ${i + 1}`} onChange={(e) => setLineas(lineas.map((x, j) => j === i ? { ...x, cantidad: e.target.value } : x))} />
              </div>
              <button className="btn small ghost" onClick={() => setLineas(lineas.filter((_, j) => j !== i))} disabled={lineas.length === 1} aria-label={`Quitar línea ${i + 1}`}>✕</button>
            </div>
          ))}
        </Modal>
      )}

      {detalle && (
        <Modal titulo="Solicitud de compra" onCerrar={() => setDetalle(null)}>
          <div style={{ display: "flex", justifyContent: "space-between", gap: 8, flexWrap: "wrap", marginBottom: 12 }}>
            <span>{estadoPill(detalle.estado)} <span className="muted">· {fecha(detalle.creadoEn)}{detalle.proveedorSugerido ? ` · ${detalle.proveedorSugerido}` : ""}</span></span>
            {detalle.estado === "Aprobada" && ir && <button className="btn small" onClick={() => ir(`/pedidos-compra/nuevo?solicitud=${detalle.id}`)}>Crear pedido</button>}
            {detalle.estado === "Borrador" && (
              <div style={{ display: "flex", gap: 8 }}>
                <button className="btn small" onClick={() => aprobar(detalle)}>Aprobar</button>
                <button className="btn small ghost" onClick={() => rechazar(detalle)}>Rechazar</button>
              </div>
            )}
          </div>
          {detalle.notas && <p className="muted" style={{ marginTop: 0 }}>{detalle.notas}</p>}
          <table style={{ width: "100%", borderCollapse: "collapse", fontSize: 13 }}>
            <tbody>
              {detalle.lineas.map((l) => (
                <tr key={l.id} style={{ borderTop: "1px solid var(--line)" }}>
                  <td style={{ padding: "6px 8px" }}>{l.descripcion}</td>
                  <td style={{ padding: "6px 8px", textAlign: "right" }}>{cantidad(l.cantidad)}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </Modal>
      )}
    </div>
  );
}
