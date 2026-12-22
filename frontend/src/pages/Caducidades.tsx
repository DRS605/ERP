import { useCallback, useEffect, useMemo, useState } from "react";
import { api } from "../lib/cliente";
import { DataTable, type Columna } from "../components/DataTable";
import { Campo } from "../components/Ficha";
import { Modal } from "../components/Modal";
import { useToast } from "../lib/toast";
import { nombreMetodo } from "../lib/existencias";
import { cantidad, eur, eurPrecio, fecha } from "../lib/format";

interface Producto { id: string; referencia: string; nombre: string; }
interface Caducidad {
  productoId: string;
  lote: string;
  caducidad: string | null;
  diasParaCaducar: number | null;
  caducado: boolean;
  stock: number;
  /** Null en lotes antiguos, sin ficha: no se pueden corregir. */
  loteId?: string | null;
  diasMinimosVida?: number | null;
  /** Se le puede servir hoy a un cliente. */
  servible?: boolean;
  fechaFabricacion?: string | null;
  origen?: string | null;
  loteProveedor?: string | null;
  observaciones?: string | null;
}
interface ValoracionLinea { productoId: string; referencia: string | null; nombre: string; cantidad: number; costeUnitario: number; valor: number; }
interface Valoracion { metodo: string; valorTotal: number; lineas: ValoracionLinea[]; fecha: string; }

const COLUMNAS_VALORACION: Columna<ValoracionLinea>[] = [
  { clave: "codigo", titulo: "Código", render: (l) => <span className="mono">{l.referencia}</span> },
  { clave: "articulo", titulo: "Artículo", render: (l) => <strong>{l.nombre}</strong> },
  { clave: "cantidad", titulo: "Existencias", numerica: true, valor: (l) => l.cantidad, render: (l) => cantidad(l.cantidad) },
  { clave: "coste", titulo: "Coste unitario", numerica: true, valor: (l) => l.costeUnitario, render: (l) => eurPrecio(l.costeUnitario) },
  { clave: "valor", titulo: "Valor", numerica: true, valor: (l) => l.valor, render: (l) => <strong>{eur(l.valor)}</strong>, suma: (t) => eur(t) },
];

const estadoLote = (c: Caducidad) => (c.caducado ? "Caducado" : c.servible === false ? "No se sirve" : "Se sirve");

function pill(c: Caducidad) {
  if (c.caducado) return <span className="pill err">Caducado</span>;
  if (c.diasParaCaducar != null && c.diasParaCaducar <= 7) return <span className="pill err">{c.diasParaCaducar} d</span>;
  if (c.diasParaCaducar != null && c.diasParaCaducar <= 30) return <span className="pill">{c.diasParaCaducar} d</span>;
  return <span className="pill ok">{c.diasParaCaducar ?? "—"} d</span>;
}

export function Caducidades() {
  const [dias, setDias] = useState("30");
  const [lotes, setLotes] = useState<Caducidad[] | null>(null);
  const [productos, setProductos] = useState<Producto[]>([]);
  const [valoracion, setValoracion] = useState<Valoracion | null>(null);
  // Vacía, las existencias de ahora mismo.
  const [aFecha, setAFecha] = useState("");
  const [error, setError] = useState("");
  const [corrigiendo, setCorrigiendo] = useState<Caducidad | null>(null);
  const toast = useToast();

  const cargar = useCallback(() => {
    setLotes(null);
    api.get<Caducidad[]>(`/inventario/caducidades?dias=${Number(dias) || 30}`).then(setLotes).catch((e: Error) => setError(e.message));
  }, [dias]);
  useEffect(cargar, [cargar]);
  useEffect(() => {
    api.get<Producto[]>("/productos").then(setProductos).catch(() => setProductos([]));
  }, []);
  useEffect(() => {
    let vigente = true;
    api.get<Valoracion>(`/inventario/valoracion${aFecha ? `?fecha=${aFecha}` : ""}`)
      .then((v) => vigente && setValoracion(v))
      .catch((e: Error) => vigente && setError(e.message));
    return () => {
      vigente = false;
    };
  }, [aFecha]);

  const nombreProd = useMemo(() => new Map(productos.map((p) => [p.id, p])), [productos]);
  const caducados = useMemo(() => (lotes ?? []).filter((c) => c.caducado).length, [lotes]);
  const cortos = useMemo(() => (lotes ?? []).filter((c) => !c.caducado && c.servible === false).length, [lotes]);
  const columnas = useMemo<Columna<Caducidad>[]>(() => [
    { clave: "codigo", titulo: "Código", render: (c) => <span className="mono">{nombreProd.get(c.productoId)?.referencia ?? ""}</span> },
    { clave: "articulo", titulo: "Artículo", render: (c) => <strong>{nombreProd.get(c.productoId)?.nombre ?? "Artículo"}</strong> },
    { clave: "lote", titulo: "Lote", render: (c) => <span className="mono">{c.lote}</span> },
    { clave: "origen", titulo: "Procedencia", render: (c) => <div>{c.origen ?? ""}{c.loteProveedor && <span className="dato-menor">Su lote <span className="mono">{c.loteProveedor}</span></span>}</div> },
    { clave: "caducidad", titulo: "Caducidad", render: (c) => (c.caducidad ? fecha(c.caducidad) : "") },
    { clave: "dias", titulo: "Le quedan", numerica: true, valor: (c) => c.diasParaCaducar, render: pill },
    { clave: "minimos", titulo: "Mínimo al servir", numerica: true, valor: (c) => c.diasMinimosVida ?? null, render: (c) => (c.diasMinimosVida ? `${c.diasMinimosVida} d` : "") },
    { clave: "estado", titulo: "Estado", filtro: "opciones", render: (c) => <span className={`pill ${c.caducado || c.servible === false ? "err" : "ok"}`}>{estadoLote(c)}</span> },
    { clave: "stock", titulo: "Stock", numerica: true, valor: (c) => c.stock, render: (c) => cantidad(c.stock) },
  ], [nombreProd]);

  return (
    <div>
      <h1 style={{ marginTop: 0 }}>Caducidades y valoración</h1>
      {error && <p style={{ color: "var(--neg)" }}>{error}</p>}

      <div style={{ display: "grid", gridTemplateColumns: "repeat(auto-fit, minmax(180px, 1fr))", gap: 12, marginBottom: 16 }}>
        <Kpi titulo="Lotes en aviso" valor={String(lotes?.length ?? "—")} />
        <Kpi titulo="Ya caducados" valor={String(caducados)} tono={caducados > 0 ? "neg" : undefined} />
        <Kpi titulo="Sin vida para servirse" valor={String(cortos)} tono={cortos > 0 ? "neg" : undefined} />
        {valoracion && <Kpi titulo={`Valoración a ${fecha(valoracion.fecha)}`} valor={eur(valoracion.valorTotal)} />}
      </div>

      <div style={{ display: "flex", justifyContent: "space-between", alignItems: "center", marginBottom: 10, gap: 12, flexWrap: "wrap" }}>
        <h2 style={{ fontSize: 16, margin: 0 }}>Lotes próximos a caducar</h2>
        <div style={{ display: "flex", alignItems: "flex-end", gap: 8 }}>
          <div>
            <label htmlFor="cd_dias">Horizonte (días)</label>
            <input id="cd_dias" type="number" min="1" style={{ width: 100 }} value={dias} onChange={(e) => setDias(e.target.value)} />
          </div>
        </div>
      </div>
      {lotes === null && !error && <p className="muted">Cargando…</p>}
      {lotes && (
        <div className="tarjeta-lista" style={{ marginBottom: 24 }}>
          <DataTable nombres={["lote", "lotes"]} exportarComo="caducidades" columnas={columnas} filas={lotes} claveFila={(c) => `${c.productoId}|${c.lote}`}
            onFila={(c) => (c.loteId ? setCorrigiendo(c) : toast("Este lote entró sin ficha: no tiene datos que corregir.", "err"))} vacio={`Ningún lote caduca en los próximos ${dias} días.`} />
        </div>
      )}
      {corrigiendo && (
        <CorregirLote lote={corrigiendo} articulo={nombreProd.get(corrigiendo.productoId)?.nombre ?? "Artículo"} onCerrar={() => setCorrigiendo(null)}
          onCorregido={() => { setCorrigiendo(null); toast("Lote corregido.", "ok"); cargar(); }} />
      )}

      {valoracion && (
        <>
          <div style={{ display: "flex", justifyContent: "space-between", alignItems: "flex-end", margin: "24px 0 10px", gap: 12, flexWrap: "wrap" }}>
            <h2 style={{ fontSize: 16, margin: 0 }}>Valoración de existencias por {nombreMetodo(valoracion.metodo)}</h2>
            <div>
              <label htmlFor="cd_fecha">Valoradas a</label>
              <input id="cd_fecha" type="date" value={aFecha || valoracion.fecha} onChange={(e) => setAFecha(e.target.value)} />
            </div>
          </div>
          <div className="tarjeta-lista">
            <DataTable nombres={["artículo", "artículos"]} exportarComo="valoracion-de-existencias" columnas={COLUMNAS_VALORACION} filas={valoracion.lineas} claveFila={(l) => l.productoId} vacio="Sin existencias a esa fecha." />
          </div>
        </>
      )}
    </div>
  );
}

function Kpi({ titulo, valor, tono }: { titulo: string; valor: string; tono?: "neg" }) {
  return (
    <div style={{ background: "var(--surface)", border: "1px solid var(--line)", borderRadius: "var(--radius)", padding: "12px 14px" }}>
      <div className="muted" style={{ fontSize: 12 }}>{titulo}</div>
      <div style={{ fontSize: 20, fontWeight: 700, color: tono === "neg" ? "var(--neg)" : "inherit" }}>{valor}</div>
    </div>
  );
}

/** Las fechas y los datos de un lote que se teclearon mal al entrar. */
function CorregirLote({ lote, articulo, onCorregido, onCerrar }: { lote: Caducidad; articulo: string; onCorregido: () => void; onCerrar: () => void }) {
  const [form, setForm] = useState({ caducidad: lote.caducidad ?? "", fechaFabricacion: lote.fechaFabricacion ?? "", loteProveedor: lote.loteProveedor ?? "", observaciones: lote.observaciones ?? "" });
  const poner = (campo: keyof typeof form) => (e: { target: { value: string } }) => setForm((f) => ({ ...f, [campo]: e.target.value }));

  async function guardar() {
    await api.put(`/inventario/lotes/${lote.loteId}`, {
      caducidad: form.caducidad || null, fechaFabricacion: form.fechaFabricacion || null, loteProveedor: form.loteProveedor.trim() || null, observaciones: form.observaciones.trim() || null,
    });
    onCorregido();
  }

  return (
    <Modal titulo={`Lote ${lote.lote} · ${articulo}`} ancho={620} onGuardar={guardar} onCerrar={onCerrar}>
      <div className="rejilla">
        <Campo etiqueta="Fabricado el" id="cl_fab"><input id="cl_fab" type="date" value={form.fechaFabricacion} onChange={poner("fechaFabricacion")} /></Campo>
        <Campo etiqueta="Caducidad" id="cl_cad"><input id="cl_cad" type="date" value={form.caducidad} onChange={poner("caducidad")} /></Campo>
        <Campo etiqueta="Lote del proveedor" id="cl_prov"><input id="cl_prov" className="mono" maxLength={80} value={form.loteProveedor} onChange={poner("loteProveedor")} /></Campo>
        <Campo etiqueta="Observaciones" id="cl_obs" ancho={6}><textarea id="cl_obs" rows={3} maxLength={500} value={form.observaciones} onChange={poner("observaciones")} /></Campo>
      </div>
    </Modal>
  );
}
