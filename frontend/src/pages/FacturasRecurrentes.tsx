import { useCallback, useEffect, useMemo, useState } from "react";
import { api } from "../lib/cliente";
import { useToast } from "../lib/toast";
import { eur, fecha } from "../lib/format";
import { DataTable, type Columna } from "../components/DataTable";
import { Modal } from "../components/Modal";
import { EditorLineasVenta, conIvaGeneral, cuerpoLinea, lineaGuardada, lineaNueva, lineasUtiles, type LineaVenta, type ProductoOpcion } from "../components/EditorLineasVenta";
import { useImpuestos } from "../lib/impuestos";
import { ivaDelRegimen, useTiposIvaEmpresa } from "../lib/regimenIva";
import type { RegimenIvaCliente } from "../lib/tipos";

interface Resumen { id: string; nombre: string; clienteNombre: string; periodicidad: string; proximaEmision: string; activa: boolean; total: number; segunTarifa?: boolean; }
interface Detalle {
  id: string; nombre: string; clienteId: string; periodicidad: string; proximaEmision: string; fechaFin: string | null; porcentajeIrpf: number;
  facturasGeneradas: number; ultimaEmision: string | null;
  lineas: { productoId: string | null; descripcion: string; cantidad: number; precioUnitario: number; porcentajeDescuento: number; codigoIva: string; segunTarifa: boolean }[];
}
interface Cliente { id: string; nombre: string; esPotencial?: boolean; regimenIva?: RegimenIvaCliente; }

const hoy = () => new Date().toISOString().slice(0, 10);
const cabeceraVacia = () => ({ nombre: "", clienteId: "", periodicidad: "Mensual", primeraEmision: hoy(), fechaFin: "", porcentajeIrpf: "" });
const PERIODICIDADES = ["Semanal", "Mensual", "Trimestral", "Semestral", "Anual"];

export function FacturasRecurrentes() {
  const toast = useToast();
  const [lista, setLista] = useState<Resumen[] | null>(null);
  const [clientes, setClientes] = useState<Cliente[]>([]);
  const [productos, setProductos] = useState<ProductoOpcion[]>([]);
  const [error, setError] = useState("");
  /** La que se está escribiendo: una nueva o la que se cambia. */
  const [editando, setEditando] = useState<"nueva" | Detalle | null>(null);
  const [cab, setCab] = useState(cabeceraVacia);
  const { impuestos, general } = useImpuestos(editando !== null);
  const [lineas, setLineas] = useState<LineaVenta[]>([lineaNueva(general)]);
  useEffect(() => setLineas((ls) => conIvaGeneral(ls, general)), [general]);
  // Se muestra el IVA del régimen del cliente, pero la plantilla guarda el IVA de cada línea: el
  // régimen se aplica al emitir cada factura (si el cliente cambia de régimen, manda el vigente).
  const tiposIva = useTiposIvaEmpresa(editando !== null);
  const ivaRegimen = useMemo(() => ivaDelRegimen(clientes.find((c) => c.id === cab.clienteId)?.regimenIva, tiposIva), [clientes, cab.clienteId, tiposIva]);

  const cargar = useCallback(() => {
    api.get<Resumen[]>("/facturas-recurrentes").then(setLista).catch((e: Error) => setError(e.message));
  }, []);
  useEffect(() => {
    cargar();
    api.get<Cliente[]>("/clientes").then(setClientes).catch(() => setClientes([]));
    api.get<ProductoOpcion[]>("/productos").then(setProductos).catch(() => setProductos([]));
  }, [cargar]);

  function nueva() {
    setCab(cabeceraVacia());
    setLineas([lineaNueva(general)]);
    setEditando("nueva");
  }
  async function abrir(r: Resumen) {
    try {
      const d = await api.get<Detalle>(`/facturas-recurrentes/${r.id}`);
      setCab({ nombre: d.nombre, clienteId: d.clienteId, periodicidad: d.periodicidad, primeraEmision: d.proximaEmision, fechaFin: d.fechaFin ?? "", porcentajeIrpf: d.porcentajeIrpf ? String(d.porcentajeIrpf) : "" });
      setLineas(d.lineas.map(lineaGuardada));
      setEditando(d);
    } catch (e) {
      toast(e instanceof Error ? e.message : "No se pudo abrir.", "err");
    }
  }
  async function guardar() {
    const utiles = lineasUtiles(lineas);
    if (!cab.clienteId) throw new Error("Selecciona un cliente.");
    if (utiles.length === 0) throw new Error("Añade al menos una línea.");
    const cuerpo = {
      nombre: cab.nombre.trim(), clienteId: cab.clienteId, periodicidad: cab.periodicidad, primeraEmision: cab.primeraEmision,
      // Sin escribir, una nueva lleva el IRPF de la ficha del cliente.
      fechaFin: cab.fechaFin || null, porcentajeIrpf: cab.porcentajeIrpf.trim() ? Number(cab.porcentajeIrpf) || 0 : editando === "nueva" ? null : 0,
      lineas: utiles.map((l) => ({ ...cuerpoLinea(l), segunTarifa: !!l.segunTarifa })),
    };
    if (editando && editando !== "nueva") await api.put(`/facturas-recurrentes/${editando.id}`, cuerpo);
    else await api.post("/facturas-recurrentes", cuerpo);
    toast(editando === "nueva" ? "Factura periódica creada." : "Factura periódica guardada.", "ok");
    setEditando(null);
    cargar();
  }
  async function cambiarEstado(r: Resumen) {
    try {
      await api.post(`/facturas-recurrentes/${r.id}/estado`, { activa: !r.activa });
      toast(r.activa ? "Factura periódica pausada." : "Factura periódica activada.", "ok");
      cargar();
    } catch (e) {
      toast(e instanceof Error ? e.message : "No se pudo cambiar.", "err");
    }
  }
  async function procesar() {
    const r = await api.post<{ emitidas: number }>("/facturas-recurrentes/procesar").catch((e: Error) => { toast(e.message, "err"); return null; });
    if (r === null) return;
    toast(r.emitidas === 0 ? "No había ninguna pendiente de emitir." : r.emitidas === 1 ? "Emitida 1 factura." : `Emitidas ${r.emitidas} facturas.`, "ok");
    cargar();
  }

  const cols: Columna<Resumen>[] = [
    { clave: "nombre", titulo: "Nombre", render: (r) => <strong>{r.nombre}</strong> },
    { clave: "cli", titulo: "Cliente", render: (r) => r.clienteNombre },
    { clave: "per", titulo: "Periodicidad", filtro: "opciones", render: (r) => r.periodicidad },
    { clave: "prox", titulo: "Próxima emisión", render: (r) => fecha(r.proximaEmision) },
    { clave: "precios", titulo: "Precios", filtro: "opciones", render: (r) => (r.segunTarifa ? "Según tarifa" : "Fijos") },
    { clave: "total", titulo: "Total", suma: (t) => eur(t), numerica: true, render: (r) => eur(r.total) },
    { clave: "estado", titulo: "Estado", filtro: "opciones", render: (r) => (r.activa ? <span className="pill ok">Activa</span> : <span className="pill">Pausada</span>) },
    { clave: "acc", titulo: "", render: (r) => <button className="btn small ghost" onClick={(e) => { e.stopPropagation(); cambiarEstado(r); }}>{r.activa ? "Pausar" : "Activar"}</button> },
  ];

  return (
    <div>
      <div style={{ display: "flex", justifyContent: "space-between", alignItems: "center", marginBottom: 16, gap: 8, flexWrap: "wrap" }}>
        <h1 style={{ margin: 0 }}>Facturación periódica</h1>
        <div style={{ display: "flex", gap: 8 }}>
          <button className="btn secondary" onClick={procesar}>Emitir vencidas</button>
          <button className="btn" onClick={nueva}>Nueva factura periódica</button>
        </div>
      </div>
      {error && <p style={{ color: "var(--neg)" }}>{error}</p>}
      {lista === null && !error && <p className="muted">Cargando…</p>}
      {lista && (
        <div className="tarjeta-lista">
          <DataTable nombres={["factura periódica", "facturas periódicas"]} columnas={cols} filas={lista} claveFila={(r) => r.id} onFila={abrir} vacio="No hay facturas periódicas." />
        </div>
      )}

      {editando && (
        <Modal ancho={780} titulo={editando === "nueva" ? "Nueva factura periódica" : editando.nombre} onGuardar={guardar} onCerrar={() => setEditando(null)} textoGuardar={editando === "nueva" ? "Crear" : "Guardar"}>
          {editando !== "nueva" && editando.ultimaEmision && (
            <p style={{ marginTop: 0 }}>{editando.facturasGeneradas === 1 ? "1 factura emitida" : `${editando.facturasGeneradas} facturas emitidas`}; la última, el {fecha(editando.ultimaEmision)}.</p>
          )}
          <div style={{ display: "grid", gridTemplateColumns: "2fr 1fr", gap: 12 }}>
            <div><label htmlFor="fr_nombre">Nombre</label><input id="fr_nombre" value={cab.nombre} onChange={(e) => setCab({ ...cab, nombre: e.target.value })} /></div>
            <div>
              <label htmlFor="fr_per">Periodicidad</label>
              <select id="fr_per" value={cab.periodicidad} onChange={(e) => setCab({ ...cab, periodicidad: e.target.value })}>
                {PERIODICIDADES.map((p) => (<option key={p}>{p}</option>))}
              </select>
            </div>
          </div>
          <label htmlFor="fr_cli">Cliente</label>
          <select id="fr_cli" value={cab.clienteId} disabled={editando !== "nueva"} onChange={(e) => setCab({ ...cab, clienteId: e.target.value })}>
            <option value="">— Selecciona —</option>
            {clientes.map((c) => (<option key={c.id} value={c.id} disabled={!!c.esPotencial}>{c.esPotencial ? `${c.nombre} (potencial: solo presupuestos)` : c.nombre}</option>))}
          </select>
          <div style={{ display: "grid", gridTemplateColumns: "1fr 1fr 1fr", gap: 12 }}>
            <div><label htmlFor="fr_prim">{editando === "nueva" ? "Primera emisión" : "Próxima emisión"}</label><input id="fr_prim" type="date" value={cab.primeraEmision} onChange={(e) => setCab({ ...cab, primeraEmision: e.target.value })} /></div>
            <div><label htmlFor="fr_fin">Fin</label><input id="fr_fin" type="date" value={cab.fechaFin} onChange={(e) => setCab({ ...cab, fechaFin: e.target.value })} /></div>
            <div><label htmlFor="fr_irpf">% IRPF</label><input id="fr_irpf" type="number" step="0.01" value={cab.porcentajeIrpf} onChange={(e) => setCab({ ...cab, porcentajeIrpf: e.target.value })} /></div>
          </div>
          <EditorLineasVenta value={lineas} onChange={setLineas} productos={productos} impuestos={impuestos} clienteId={cab.clienteId} fecha={cab.primeraEmision > hoy() ? cab.primeraEmision : hoy()} ivaRegimen={ivaRegimen} periodica />
        </Modal>
      )}
    </div>
  );
}
