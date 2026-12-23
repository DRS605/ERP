import { useCallback, useEffect, useState } from "react";
import { almacenDePartida, almacenesDeEntrada, leerAlmacenes } from "../lib/almacenes";
import { api } from "../lib/cliente";
import type { Almacen } from "../lib/movimientosStock";
import { useToast } from "../lib/toast";
import { fecha, cantidad, eur, eurPrecio } from "../lib/format";
import { hoyIso } from "../lib/hoy";
import { cuerpoLotes, describirLote, loteVacio, SIN_REGLAS, type FilaLote, type ReglasLotes } from "../lib/lotes";
import { EditorLotes } from "../components/EditorLotes";
import { DataTable, type Columna } from "../components/DataTable";
import { numeroDeTexto } from "../lib/tabla";
import { Campo } from "../components/Ficha";
import { Modal } from "../components/Modal";

interface Componente { componenteId: string; nombre: string; cantidadUnitaria: number; cantidadTotal: number; }
interface Orden {
  id: string; ejercicio: number; numero: number; productoId: string; productoNombre: string; cantidad: number;
  almacenId: string; fecha: string; estado: string; creadoEn: string; terminadaEn: string | null; componentes: Componente[];
  numeroCompleto: string; lotes?: { codigo: string; cantidad: number; caducidad: string | null }[];
  /** Lo que ha costado, una vez terminada. */
  costeComponentes?: number | null; otrosCostes?: number | null; costeUnitario?: number | null;
}
interface DispComp { componenteId: string; nombre: string; necesaria: number; fisico: number; falta: number; }
interface Disponibilidad {
  ordenId: string; completa: boolean; componentes: DispComp[];
  /** Qué lote o números de serie pide lo que se fabrica. */
  trazabilidad?: ReglasLotes["trazabilidad"]; lotePropuesto?: string | null; vidaUtilDias?: number | null;
}
interface Producto { id: string; nombre: string; }

/** «160,00 € de componentes y 25,00 € de otros costes: 18,50 € cada uno». */
const costeDe = (o: Orden) =>
  (o.costeUnitario ? `${eur(o.costeComponentes ?? 0)} de componentes${o.otrosCostes ? ` y ${eur(o.otrosCostes)} de otros costes` : ""}: ${eurPrecio(o.costeUnitario)} cada unidad` : null);

function estadoPill(e: string) {
  const map: Record<string, string> = { Planificada: "", EnCurso: "ok", Terminada: "ok", Cancelada: "err" };
  const txt: Record<string, string> = { EnCurso: "En curso" };
  return <span className={`pill ${map[e] ?? ""}`}>{txt[e] ?? e}</span>;
}

export function Produccion() {
  const toast = useToast();
  const [ordenes, setOrdenes] = useState<Orden[] | null>(null);
  const [productos, setProductos] = useState<Producto[]>([]);
  const [almacenes, setAlmacenes] = useState<Almacen[]>([]);
  const [error, setError] = useState("");
  const [nuevo, setNuevo] = useState(false);
  const [form, setForm] = useState({ productoId: "", cantidad: "1", almacenId: "", fecha: hoyIso() });
  const [detalle, setDetalle] = useState<Orden | null>(null);
  const [disp, setDisp] = useState<Disponibilidad | null>(null);
  const [terminando, setTerminando] = useState<{ orden: Orden; disp: Disponibilidad | null } | null>(null);

  const cargar = useCallback(() => {
    api.get<Orden[]>("/produccion/ordenes").then(setOrdenes).catch((e: Error) => setError(e.message));
  }, []);
  useEffect(() => {
    cargar();
    api.get<Producto[]>("/productos").then(setProductos).catch(() => setProductos([]));
    void leerAlmacenes().then((todos) => { const a = almacenesDeEntrada(todos); setAlmacenes(a); setForm((f) => ({ ...f, almacenId: almacenDePartida(a) })); });
  }, [cargar]);

  async function crear() {
    const r = await api.post<Orden>("/produccion/ordenes", { productoId: form.productoId, cantidad: Number(form.cantidad) || 0, almacenId: form.almacenId, fecha: form.fecha || null })
      .catch((e: Error) => { toast(e.message, "err"); return null; });
    if (!r) return;
    setNuevo(false); setForm({ productoId: "", cantidad: "1", almacenId: almacenDePartida(almacenes), fecha: hoyIso() });
    toast("Orden creada.", "ok"); cargar();
  }
  async function verDetalle(o: Orden) {
    setDetalle(o); setDisp(null);
    const d = await api.get<Disponibilidad>(`/produccion/ordenes/${o.id}/disponibilidad`).catch(() => null);
    if (d) setDisp(d);
  }
  async function accion(o: Orden, verbo: "iniciar" | "cancelar") {
    const r = await api.post<Orden>(`/produccion/ordenes/${o.id}/${verbo}`).catch((e: Error) => { toast(e.message, "err"); return null; });
    if (!r) return;
    toast("Orden actualizada.", "ok"); setDetalle(null); cargar();
  }

  const cols: Columna<Orden>[] = [
    { clave: "num", titulo: "Nº", render: (o) => <strong className="mono">{o.numeroCompleto}</strong> },
    { clave: "prod", titulo: "Artículo", render: (o) => <strong>{o.productoNombre}</strong> },
    { clave: "cant", titulo: "Cantidad", numerica: true, render: (o) => cantidad(o.cantidad) },
    { clave: "fecha", titulo: "Fecha", render: (o) => fecha(o.fecha) },
    { clave: "coste", titulo: "Coste por unidad", numerica: true, valor: (o) => o.costeUnitario ?? null, render: (o) => o.costeUnitario != null && eurPrecio(o.costeUnitario) },
    { clave: "estado", titulo: "Estado", filtro: "opciones", render: (o) => estadoPill(o.estado) },
  ];

  return (
    <div>
      <div style={{ display: "flex", justifyContent: "space-between", alignItems: "center", marginBottom: 16 }}>
        <h1 style={{ margin: 0 }}>Producción</h1>
        <button className="btn" onClick={() => setNuevo(true)} disabled={almacenes.length === 0}>Nueva orden</button>
      </div>
      {error && <p style={{ color: "var(--neg)" }}>{error}</p>}
      {ordenes === null && !error && <p className="muted">Cargando…</p>}
      {ordenes && (
        <div className="tarjeta-lista">
          <DataTable nombres={["orden", "órdenes"]} exportarComo="ordenes-fabricacion" columnas={cols} filas={ordenes} claveFila={(o) => o.id} onFila={verDetalle} vacio="No hay órdenes de fabricación." />
        </div>
      )}

      {nuevo && (
        <Modal titulo="Nueva orden de fabricación" onGuardar={crear} onCerrar={() => setNuevo(false)} textoGuardar="Crear">
          <label htmlFor="of_prod">Artículo a fabricar</label>
          <select id="of_prod" value={form.productoId} onChange={(e) => setForm({ ...form, productoId: e.target.value })}>
            <option value="">— Selecciona —</option>
            {productos.map((p) => (<option key={p.id} value={p.id}>{p.nombre}</option>))}
          </select>
          <div style={{ display: "grid", gridTemplateColumns: "1fr 1fr", gap: 12 }}>
            <div>
              <label htmlFor="of_cant">Cantidad</label>
              <input id="of_cant" type="number" step="0.001" value={form.cantidad} onChange={(e) => setForm({ ...form, cantidad: e.target.value })} />
            </div>
            <div>
              <label htmlFor="of_fecha">Fecha</label>
              <input id="of_fecha" type="date" value={form.fecha} onChange={(e) => setForm({ ...form, fecha: e.target.value })} />
            </div>
          </div>
          <label htmlFor="of_alm">Almacén</label>
          <select id="of_alm" value={form.almacenId} onChange={(e) => setForm({ ...form, almacenId: e.target.value })}>
            {almacenes.map((a) => (<option key={a.id} value={a.id}>{a.nombre}</option>))}
          </select>
        </Modal>
      )}

      {detalle && (
        <Modal titulo={`Orden ${detalle.numeroCompleto} · ${detalle.productoNombre}`} onCerrar={() => setDetalle(null)}>
          <div style={{ display: "flex", justifyContent: "space-between", gap: 8, flexWrap: "wrap", marginBottom: 12 }}>
            <span>{estadoPill(detalle.estado)} <span className="muted">· {cantidad(detalle.cantidad)} uds · {fecha(detalle.fecha)}</span></span>
            <div style={{ display: "flex", gap: 8 }}>
              {detalle.estado === "Planificada" && <button className="btn small" onClick={() => accion(detalle, "iniciar")} disabled={disp ? !disp.completa : false}>Iniciar</button>}
              {detalle.estado === "EnCurso" && <button className="btn small" onClick={() => { setTerminando({ orden: detalle, disp }); setDetalle(null); }}>Terminar</button>}
              {(detalle.estado === "Planificada" || detalle.estado === "EnCurso") && <button className="btn small ghost" onClick={() => accion(detalle, "cancelar")}>Cancelar</button>}
            </div>
          </div>
          {disp && !disp.completa && detalle.estado === "Planificada" && <p style={{ color: "var(--neg)", marginTop: 0 }}>Faltan componentes para iniciar la orden.</p>}
          <table style={{ width: "100%", borderCollapse: "collapse", fontSize: 13 }}>
            <thead>
              <tr style={{ color: "var(--muted)", textAlign: "left" }}>
                <th style={{ padding: "6px 8px" }}>Componente</th>
                <th style={{ padding: "6px 8px", textAlign: "right" }}>Necesaria</th>
                <th style={{ padding: "6px 8px", textAlign: "right" }}>En el almacén</th>
                <th style={{ padding: "6px 8px", textAlign: "right" }}>Falta</th>
              </tr>
            </thead>
            <tbody>
              {(disp?.componentes ?? detalle.componentes.map((c) => ({ componenteId: c.componenteId, nombre: c.nombre, necesaria: c.cantidadTotal, fisico: 0, falta: 0 }))).map((c) => (
                <tr key={c.componenteId} style={{ borderTop: "1px solid var(--line)" }}>
                  <td style={{ padding: "6px 8px" }}>{c.nombre}</td>
                  <td style={{ padding: "6px 8px", textAlign: "right" }}>{cantidad(c.necesaria)}</td>
                  <td style={{ padding: "6px 8px", textAlign: "right" }}>{cantidad(c.fisico)}</td>
                  <td style={{ padding: "6px 8px", textAlign: "right", color: c.falta > 0 ? "var(--neg)" : "var(--pos, inherit)", fontWeight: 600 }}>{c.falta > 0 ? cantidad(c.falta) : "✓"}</td>
                </tr>
              ))}
              {detalle.componentes.length === 0 && (<tr><td colSpan={4} className="muted" style={{ padding: 12 }}>Este artículo no tiene escandallo (lista de componentes).</td></tr>)}
            </tbody>
          </table>
          {!!detalle.lotes?.length && <p style={{ margin: "12px 0 0" }}>Fabricado en: <span className="mono">{detalle.lotes.map(describirLote).join(" / ")}</span></p>}
          {costeDe(detalle) && <p style={{ margin: "12px 0 0" }}>Ha costado {costeDe(detalle)}.</p>}
        </Modal>
      )}

      {terminando && (
        <TerminarOrden orden={terminando.orden} disp={terminando.disp} onCerrar={() => setTerminando(null)}
          onTerminada={(o) => { setTerminando(null); toast(o?.lotes?.length ? `Orden terminada. Lote ${o.lotes.map((l) => l.codigo).join(", ")}.` : "Orden terminada.", "ok"); cargar(); }} />
      )}
    </div>
  );
}

/** Da por terminada una orden: cuándo se fabricó y con qué lotes o números de serie entra en el almacén. */
function TerminarOrden({ orden, disp, onTerminada, onCerrar }: { orden: Orden; disp: Disponibilidad | null; onTerminada: (o: Orden | undefined) => void; onCerrar: () => void }) {
  const [dia, setDia] = useState(hoyIso());
  const reglas: ReglasLotes = disp?.trazabilidad ? { trazabilidad: disp.trazabilidad, vidaUtilDias: disp.vidaUtilDias } : SIN_REGLAS;
  const porLotes = reglas.trazabilidad !== "Ninguna";
  const [lotes, setLotes] = useState<FilaLote[]>(() => [loteVacio({ codigo: disp?.lotePropuesto ?? "" })]);
  const [otros, setOtros] = useState("");

  async function terminar() {
    const otrosCostes = numeroDeTexto(otros);
    if (otros.trim() && (otrosCostes === null || otrosCostes < 0)) throw new Error("Los otros costes son un importe, de cero en adelante.");
    const terminada = await api.post<Orden>(`/produccion/ordenes/${orden.id}/terminar`, { fecha: dia || null, lotes: porLotes ? cuerpoLotes(lotes, orden.cantidad, reglas, orden.productoNombre) : null, otrosCostes });
    onTerminada(terminada);
  }

  return (
    <Modal titulo={`Terminar ${orden.numeroCompleto} · ${orden.productoNombre}`} ancho={porLotes ? 720 : 520} onGuardar={terminar} onCerrar={onCerrar} textoGuardar="Terminar orden">
      <p style={{ margin: "0 0 12px" }}>Salen del almacén sus componentes y entran {cantidad(orden.cantidad)} de {orden.productoNombre}.</p>
      <div className="rejilla">
        <Campo etiqueta="Fabricado el" id="to_dia">
          <input id="to_dia" type="date" max={hoyIso()} value={dia} onChange={(e) => setDia(e.target.value)} />
        </Campo>
        <Campo etiqueta="Otros costes (€)" id="to_otros">
          <input id="to_otros" type="text" inputMode="decimal" value={otros} onChange={(e) => setOtros(e.target.value)} />
          <p className="nota-campo">Mano de obra, máquina, energía… Se suman a lo que cuestan los componentes.</p>
        </Campo>
      </div>
      {porLotes && <EditorLotes id="to" filas={lotes} onCambio={setLotes} reglas={reglas} entra={orden.cantidad} dia={dia || hoyIso()} articulo={orden.productoNombre} sinFabricado />}
    </Modal>
  );
}
