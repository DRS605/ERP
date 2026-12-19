import { useCallback, useEffect, useMemo, useState } from "react";
import { api } from "../lib/cliente";
import { useToast } from "../lib/toast";
import { eurPrecio } from "../lib/format";
import { DataTable, type Columna } from "../components/DataTable";
import { Modal } from "../components/Modal";

// Tarifas (listas de precios). Maestro-detalle: la lista de tarifas y, al abrir una, sus líneas
// de precio por artículo. Engancha con Productos: cada línea elige un artículo de /productos y
// parte de su precio de catálogo. Comparte endpoints con la interfaz clásica.

interface Tarifa {
  id: string;
  nombre: string;
  codigo: string | null;
  esDefecto: boolean;
  fechaInicio: string | null;
  fechaFin: string | null;
  activa: boolean;
  numeroLineas: number;
}

interface Linea {
  id: string;
  productoId: string;
  productoNombre: string;
  productoCodigo: string | null;
  precio: number;
  descuentoPorcentaje: number;
  precioNeto: number;
}

interface Producto {
  id: string;
  nombre: string;
  referencia: string | null;
  precioUnitario: number;
}

interface FormTarifa {
  nombre: string;
  codigo: string;
  esDefecto: boolean;
  activa: boolean;
  fechaInicio: string;
  fechaFin: string;
}
const vacia: FormTarifa = { nombre: "", codigo: "", esDefecto: false, activa: true, fechaInicio: "", fechaFin: "" };

export function Tarifas() {
  const [tarifas, setTarifas] = useState<Tarifa[] | null>(null);
  const [error, setError] = useState("");
  const [sel, setSel] = useState<Tarifa | null>(null);

  const cargar = useCallback(() => {
    api.get<Tarifa[]>("/tarifas").then(setTarifas).catch((e: Error) => setError(e.message));
  }, []);
  useEffect(cargar, [cargar]);

  // Mantiene la tarifa seleccionada sincronizada (p. ej. nº de líneas) tras recargar.
  useEffect(() => {
    if (sel && tarifas) {
      const fresca = tarifas.find((t) => t.id === sel.id);
      if (fresca && fresca !== sel) setSel(fresca);
    }
  }, [tarifas, sel]);

  if (sel) return <Detalle tarifa={sel} onVolver={() => setSel(null)} onCambio={cargar} />;

  return (
    <Listado
      tarifas={tarifas}
      error={error}
      onAbrir={setSel}
      onCambio={cargar}
    />
  );
}

function Listado({ tarifas, error, onAbrir, onCambio }: { tarifas: Tarifa[] | null; error: string; onAbrir: (t: Tarifa) => void; onCambio: () => void }) {
  const toast = useToast();
  const [modal, setModal] = useState(false);
  const [editando, setEditando] = useState<Tarifa | null>(null);
  const [form, setForm] = useState<FormTarifa>(vacia);

  function nueva() {
    setForm(vacia);
    setEditando(null);
    setModal(true);
  }
  function editar(t: Tarifa, e: React.MouseEvent) {
    e.stopPropagation();
    setForm({ nombre: t.nombre, codigo: t.codigo ?? "", esDefecto: t.esDefecto, activa: t.activa, fechaInicio: t.fechaInicio ?? "", fechaFin: t.fechaFin ?? "" });
    setEditando(t);
    setModal(true);
  }
  async function guardar() {
    const cuerpo = {
      nombre: form.nombre.trim(),
      codigo: form.codigo.trim() || null,
      esDefecto: form.esDefecto,
      activa: form.activa,
      fechaInicio: form.fechaInicio || null,
      fechaFin: form.fechaFin || null,
    };
    if (editando) await api.put(`/tarifas/${editando.id}`, cuerpo);
    else await api.post("/tarifas", cuerpo);
    setModal(false);
    toast("Tarifa guardada.", "ok");
    onCambio();
  }

  const columnas: Columna<Tarifa>[] = [
    { clave: "codigo", titulo: "Código", render: (t) => (t.codigo ? <strong className="mono">{t.codigo}</strong> : <span className="muted">—</span>) },
    {
      clave: "nombre",
      titulo: "Tarifa",
      render: (t) => (
        <span>
          {t.nombre}
          {t.esDefecto && <span className="pill ok" style={{ marginLeft: 8 }}>Por defecto</span>}
          {!t.activa && <span className="muted" style={{ marginLeft: 8, fontSize: 12 }}>(inactiva)</span>}
        </span>
      ),
    },
    { clave: "vig", titulo: "Vigencia", render: (t) => vigencia(t) },
    { clave: "lineas", titulo: "Artículos", numerica: true, render: (t) => t.numeroLineas },
    { clave: "acc", titulo: "", render: (t) => <button className="btn small secondary" onClick={(e) => editar(t, e)}>Editar</button> },
  ];

  return (
    <div>
      <div style={{ display: "flex", justifyContent: "space-between", alignItems: "center", gap: 12, marginBottom: 16 }}>
        <h1 style={{ margin: 0 }}>Tarifas</h1>
        <button className="btn small" onClick={nueva}>+ Nueva tarifa</button>
      </div>

      {error && <p style={{ color: "var(--neg)" }}>{error}</p>}
      {tarifas === null && !error && <p className="muted">Cargando…</p>}

      {tarifas && (
        <div style={{ background: "var(--surface)", border: "1px solid var(--line)", borderRadius: "var(--radius)", boxShadow: "var(--shadow)", overflow: "hidden" }}>
          <DataTable columnas={columnas} filas={tarifas} claveFila={(t) => t.id} onFila={onAbrir} vacio="Sin tarifas. Crea una para fijar precios por artículo." />
        </div>
      )}

      {modal && (
        <Modal titulo={editando ? `Editar ${editando.nombre}` : "Nueva tarifa"} onGuardar={guardar} onCerrar={() => setModal(false)}>
          <label htmlFor="t_nombre">Nombre</label>
          <input id="t_nombre" value={form.nombre} onChange={(e) => setForm({ ...form, nombre: e.target.value })} />
          <label htmlFor="t_codigo">Código</label>
          <input id="t_codigo" value={form.codigo} onChange={(e) => setForm({ ...form, codigo: e.target.value })} placeholder="Opcional" />
          <div style={{ display: "grid", gridTemplateColumns: "1fr 1fr", gap: 12 }}>
            <div>
              <label htmlFor="t_ini">Vigente desde</label>
              <input id="t_ini" type="date" value={form.fechaInicio} onChange={(e) => setForm({ ...form, fechaInicio: e.target.value })} />
            </div>
            <div>
              <label htmlFor="t_fin">Vigente hasta</label>
              <input id="t_fin" type="date" value={form.fechaFin} onChange={(e) => setForm({ ...form, fechaFin: e.target.value })} />
            </div>
          </div>
          <div style={{ display: "flex", gap: 20, marginTop: 14 }}>
            <label style={{ display: "flex", alignItems: "center", gap: 8, margin: 0 }}>
              <input type="checkbox" style={{ width: "auto" }} checked={form.esDefecto} onChange={(e) => setForm({ ...form, esDefecto: e.target.checked })} />
              Tarifa por defecto
            </label>
            <label style={{ display: "flex", alignItems: "center", gap: 8, margin: 0 }}>
              <input type="checkbox" style={{ width: "auto" }} checked={form.activa} onChange={(e) => setForm({ ...form, activa: e.target.checked })} />
              Activa
            </label>
          </div>
        </Modal>
      )}
    </div>
  );
}

function Detalle({ tarifa, onVolver, onCambio }: { tarifa: Tarifa; onVolver: () => void; onCambio: () => void }) {
  const toast = useToast();
  const [lineas, setLineas] = useState<Linea[] | null>(null);
  const [productos, setProductos] = useState<Producto[]>([]);
  const [alta, setAlta] = useState(false);
  const [productoId, setProductoId] = useState("");
  const [precio, setPrecio] = useState("");
  const [descuento, setDescuento] = useState("");

  const cargarLineas = useCallback(() => {
    api.get<Linea[]>(`/tarifas/${tarifa.id}/precios`).then(setLineas).catch(() => setLineas([]));
  }, [tarifa.id]);
  useEffect(cargarLineas, [cargarLineas]);
  useEffect(() => {
    api.get<Producto[]>("/productos").then(setProductos).catch(() => setProductos([]));
  }, []);

  // Artículos aún sin precio en esta tarifa (los que ya tienen línea no se repiten).
  const disponibles = useMemo(() => {
    const conLinea = new Set((lineas ?? []).map((l) => l.productoId));
    return productos.filter((p) => !conLinea.has(p.id));
  }, [productos, lineas]);

  function abrirAlta() {
    setProductoId("");
    setPrecio("");
    setDescuento("");
    setAlta(true);
  }

  // Al elegir artículo, parte de su precio de catálogo (enganche con Productos).
  function elegirProducto(id: string) {
    setProductoId(id);
    const p = productos.find((x) => x.id === id);
    if (p && !precio) setPrecio(String(p.precioUnitario));
  }

  async function guardarLinea() {
    await api.put(`/tarifas/${tarifa.id}/precios`, {
      productoId,
      precio: Number(precio) || 0,
      descuentoPorcentaje: descuento.trim() === "" ? 0 : Number(descuento),
    });
    setAlta(false);
    toast("Precio fijado.", "ok");
    cargarLineas();
    onCambio();
  }

  async function quitar(l: Linea) {
    if (!window.confirm(`¿Quitar «${l.productoNombre}» de la tarifa?`)) return;
    try {
      await api.del(`/tarifas/precios/${l.id}`);
      toast("Artículo quitado de la tarifa.", "ok");
      cargarLineas();
      onCambio();
    } catch (e) {
      toast(e instanceof Error ? e.message : "No se pudo quitar.", "err");
    }
  }

  const columnas: Columna<Linea>[] = [
    { clave: "cod", titulo: "Código", render: (l) => (l.productoCodigo ? <strong className="mono">{l.productoCodigo}</strong> : <span className="muted">—</span>) },
    { clave: "art", titulo: "Artículo", render: (l) => l.productoNombre },
    { clave: "precio", titulo: "Precio", numerica: true, render: (l) => eurPrecio(l.precio) },
    { clave: "dto", titulo: "Dto.", numerica: true, render: (l) => (l.descuentoPorcentaje ? `${l.descuentoPorcentaje}%` : <span className="muted">—</span>) },
    { clave: "neto", titulo: "Precio neto", numerica: true, render: (l) => <strong>{eurPrecio(l.precioNeto)}</strong> },
    { clave: "acc", titulo: "", render: (l) => <button className="btn small secondary" onClick={(e) => { e.stopPropagation(); quitar(l); }} style={{ color: "var(--neg)" }}>Quitar</button> },
  ];

  return (
    <div>
      <div style={{ display: "flex", alignItems: "center", gap: 12, marginBottom: 4 }}>
        <button className="btn small secondary" onClick={onVolver}>← Tarifas</button>
      </div>
      <div style={{ display: "flex", justifyContent: "space-between", alignItems: "center", gap: 12, margin: "8px 0 16px" }}>
        <h1 style={{ margin: 0 }}>
          {tarifa.nombre}
          {tarifa.esDefecto && <span className="pill ok" style={{ marginLeft: 10, verticalAlign: "middle" }}>Por defecto</span>}
        </h1>
        <button className="btn small" onClick={abrirAlta} disabled={disponibles.length === 0}>+ Añadir artículo</button>
      </div>

      {lineas === null && <p className="muted">Cargando…</p>}
      {lineas && (
        <div style={{ background: "var(--surface)", border: "1px solid var(--line)", borderRadius: "var(--radius)", boxShadow: "var(--shadow)", overflow: "hidden" }}>
          <DataTable columnas={columnas} filas={lineas} claveFila={(l) => l.id} vacio="Esta tarifa aún no tiene precios. Añade artículos." />
        </div>
      )}

      {alta && (
        <Modal titulo="Añadir artículo a la tarifa" onGuardar={guardarLinea} onCerrar={() => setAlta(false)} textoGuardar="Fijar precio">
          <label htmlFor="l_producto">Artículo</label>
          <select id="l_producto" value={productoId} onChange={(e) => elegirProducto(e.target.value)}>
            <option value="">— Elige un artículo —</option>
            {disponibles.map((p) => (
              <option key={p.id} value={p.id}>{p.referencia ? `${p.referencia} · ` : ""}{p.nombre}</option>
            ))}
          </select>
          <div style={{ display: "grid", gridTemplateColumns: "1fr 1fr", gap: 12 }}>
            <div>
              <label htmlFor="l_precio">Precio (€)</label>
              <input id="l_precio" type="number" step="0.0001" value={precio} onChange={(e) => setPrecio(e.target.value)} />
            </div>
            <div>
              <label htmlFor="l_dto">Descuento (%)</label>
              <input id="l_dto" type="number" step="0.01" value={descuento} onChange={(e) => setDescuento(e.target.value)} placeholder="0" />
            </div>
          </div>
        </Modal>
      )}
    </div>
  );
}

function vigencia(t: Tarifa) {
  const f = (iso: string | null) => (iso ? iso.split("-").reverse().join("/") : null);
  const i = f(t.fechaInicio);
  const fin = f(t.fechaFin);
  if (!i && !fin) return <span className="muted">Permanente</span>;
  return <span>{i ?? "…"} – {fin ?? "…"}</span>;
}
