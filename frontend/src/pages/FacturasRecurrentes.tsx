import { useCallback, useEffect, useMemo, useState } from "react";
import { api } from "../lib/cliente";
import { useToast } from "../lib/toast";
import { eur, fecha } from "../lib/format";
import { DataTable, type Columna } from "../components/DataTable";
import { Modal } from "../components/Modal";
import { EditorLineasVenta, IVA_FALLBACK, lineaVentaVacia, lineasUtiles, type ImpuestoOpcion, type LineaVenta, type ProductoOpcion } from "../components/EditorLineasVenta";
import { ivaDelRegimen, useTiposIvaEmpresa } from "../lib/regimenIva";
import type { RegimenIvaCliente } from "../lib/tipos";

interface Resumen { id: string; nombre: string; clienteNombre: string; periodicidad: string; proximaEmision: string; activa: boolean; total: number; }
interface Cliente { id: string; nombre: string; esPotencial?: boolean; regimenIva?: RegimenIvaCliente; }

const hoy = () => new Date().toISOString().slice(0, 10);
const PERIODICIDADES = [["Semanal", "Semanal"], ["Mensual", "Mensual"], ["Trimestral", "Trimestral"], ["Semestral", "Semestral"], ["Anual", "Anual"]] as const;

export function FacturasRecurrentes() {
  const toast = useToast();
  const [lista, setLista] = useState<Resumen[] | null>(null);
  const [clientes, setClientes] = useState<Cliente[]>([]);
  const [productos, setProductos] = useState<ProductoOpcion[]>([]);
  const [impuestos, setImpuestos] = useState<ImpuestoOpcion[]>(IVA_FALLBACK);
  const [error, setError] = useState("");
  const [nuevo, setNuevo] = useState(false);
  const [cab, setCab] = useState({ nombre: "", clienteId: "", periodicidad: "Mensual", primeraEmision: hoy(), fechaFin: "", porcentajeIrpf: "0" });
  const [lineas, setLineas] = useState<LineaVenta[]>([{ ...lineaVentaVacia }]);
  // Se muestra el IVA del régimen del cliente, pero la plantilla guarda el IVA de cada línea: el
  // régimen se aplica al emitir cada factura (si el cliente cambia de régimen, manda el vigente).
  const tiposIva = useTiposIvaEmpresa(nuevo);
  const ivaRegimen = useMemo(() => ivaDelRegimen(clientes.find((c) => c.id === cab.clienteId)?.regimenIva, tiposIva), [clientes, cab.clienteId, tiposIva]);

  const cargar = useCallback(() => {
    api.get<Resumen[]>("/facturas-recurrentes").then(setLista).catch((e: Error) => setError(e.message));
  }, []);
  useEffect(() => {
    cargar();
    api.get<Cliente[]>("/clientes").then(setClientes).catch(() => setClientes([]));
    api.get<ProductoOpcion[]>("/productos").then(setProductos).catch(() => setProductos([]));
    api.get<ImpuestoOpcion[]>("/impuestos").then((i) => setImpuestos(i.length ? i : IVA_FALLBACK)).catch(() => setImpuestos(IVA_FALLBACK));
  }, [cargar]);

  async function crear() {
    const utiles = lineasUtiles(lineas);
    if (!cab.clienteId) { toast("Selecciona un cliente.", "err"); return; }
    if (utiles.length === 0) { toast("Añade al menos una línea.", "err"); return; }
    const r = await api.post<Resumen>("/facturas-recurrentes", {
      nombre: cab.nombre.trim(), clienteId: cab.clienteId, periodicidad: cab.periodicidad, primeraEmision: cab.primeraEmision,
      fechaFin: cab.fechaFin || null, porcentajeIrpf: Number(cab.porcentajeIrpf) || 0,
      lineas: utiles.map((l) => ({ cantidad: l.cantidad, descripcion: l.descripcion || null, precioUnitario: l.precioUnitario, codigoIva: l.codigoIva, porcentajeDescuento: l.descuento, productoId: l.productoId || null })),
    }).catch((e: Error) => { toast(e.message, "err"); return null; });
    if (!r) return;
    setNuevo(false); setCab({ nombre: "", clienteId: "", periodicidad: "Mensual", primeraEmision: hoy(), fechaFin: "", porcentajeIrpf: "0" }); setLineas([{ ...lineaVentaVacia }]);
    toast("Factura recurrente creada.", "ok"); cargar();
  }
  async function cambiarEstado(r: Resumen) {
    await api.post(`/facturas-recurrentes/${r.id}/estado`, { activa: !r.activa }).catch((e: Error) => toast(e.message, "err"));
    toast(r.activa ? "Recurrencia pausada." : "Recurrencia activada.", "ok"); cargar();
  }
  async function procesar() {
    const r = await api.post<unknown>("/facturas-recurrentes/procesar").catch((e: Error) => { toast(e.message, "err"); return null; });
    if (r === null) return;
    toast("Recurrencias vencidas emitidas.", "ok"); cargar();
  }

  const cols: Columna<Resumen>[] = [
    { clave: "nombre", titulo: "Nombre", render: (r) => <strong>{r.nombre}</strong> },
    { clave: "cli", titulo: "Cliente", render: (r) => r.clienteNombre },
    { clave: "per", titulo: "Periodicidad", render: (r) => r.periodicidad },
    { clave: "prox", titulo: "Próxima emisión", render: (r) => fecha(r.proximaEmision) },
    { clave: "total", titulo: "Total", numerica: true, render: (r) => eur(r.total) },
    { clave: "estado", titulo: "Estado", render: (r) => (r.activa ? <span className="pill ok">Activa</span> : <span className="pill">Pausada</span>) },
    { clave: "acc", titulo: "", render: (r) => <button className="btn small ghost" onClick={(e) => { e.stopPropagation(); cambiarEstado(r); }}>{r.activa ? "Pausar" : "Activar"}</button> },
  ];

  return (
    <div>
      <div style={{ display: "flex", justifyContent: "space-between", alignItems: "center", marginBottom: 16, gap: 8, flexWrap: "wrap" }}>
        <h1 style={{ margin: 0 }}>Facturación periódica</h1>
        <div style={{ display: "flex", gap: 8 }}>
          <button className="btn secondary" onClick={procesar}>Emitir vencidas</button>
          <button className="btn" onClick={() => setNuevo(true)}>Nueva recurrente</button>
        </div>
      </div>
      {error && <p style={{ color: "var(--neg)" }}>{error}</p>}
      {lista === null && !error && <p className="muted">Cargando…</p>}
      {lista && (
        <div style={{ background: "var(--surface)", border: "1px solid var(--line)", borderRadius: "var(--radius)", boxShadow: "var(--shadow)", overflow: "hidden" }}>
          <DataTable columnas={cols} filas={lista} claveFila={(r) => r.id} vacio="No hay facturas recurrentes." />
        </div>
      )}

      {nuevo && (
        <Modal titulo="Nueva factura recurrente" onGuardar={crear} onCerrar={() => setNuevo(false)} textoGuardar="Crear">
          <div style={{ display: "grid", gridTemplateColumns: "2fr 1fr", gap: 12 }}>
            <div><label htmlFor="fr_nombre">Nombre (suscripción)</label><input id="fr_nombre" value={cab.nombre} onChange={(e) => setCab({ ...cab, nombre: e.target.value })} placeholder="Cuota mantenimiento" /></div>
            <div>
              <label htmlFor="fr_per">Periodicidad</label>
              <select id="fr_per" value={cab.periodicidad} onChange={(e) => setCab({ ...cab, periodicidad: e.target.value })}>
                {PERIODICIDADES.map(([v, t]) => (<option key={v} value={v}>{t}</option>))}
              </select>
            </div>
          </div>
          <label htmlFor="fr_cli">Cliente</label>
          <select id="fr_cli" value={cab.clienteId} onChange={(e) => setCab({ ...cab, clienteId: e.target.value })}>
            <option value="">— Selecciona —</option>
            {clientes.map((c) => (<option key={c.id} value={c.id} disabled={!!c.esPotencial}>{c.esPotencial ? `${c.nombre} (potencial: solo presupuestos)` : c.nombre}</option>))}
          </select>
          <div style={{ display: "grid", gridTemplateColumns: "1fr 1fr 1fr", gap: 12 }}>
            <div><label htmlFor="fr_prim">Primera emisión</label><input id="fr_prim" type="date" value={cab.primeraEmision} onChange={(e) => setCab({ ...cab, primeraEmision: e.target.value })} /></div>
            <div><label htmlFor="fr_fin">Fin (opcional)</label><input id="fr_fin" type="date" value={cab.fechaFin} onChange={(e) => setCab({ ...cab, fechaFin: e.target.value })} /></div>
            <div><label htmlFor="fr_irpf">% IRPF</label><input id="fr_irpf" type="number" step="0.01" value={cab.porcentajeIrpf} onChange={(e) => setCab({ ...cab, porcentajeIrpf: e.target.value })} /></div>
          </div>
          <div style={{ marginTop: 12 }}><strong>Líneas de la plantilla</strong></div>
          <EditorLineasVenta value={lineas} onChange={setLineas} productos={productos} impuestos={impuestos} ivaRegimen={ivaRegimen} />
        </Modal>
      )}
    </div>
  );
}
