import { useCallback, useEffect, useMemo, useState } from "react";
import { api } from "../lib/cliente";
import { DarDeBaja } from "../components/DarDeBaja";
import { DataTable, type Columna } from "../components/DataTable";
import { useToast } from "../lib/toast";
import { nombreMetodo } from "../lib/existencias";
import { cantidad, eur, eurPrecio, fecha } from "../lib/format";
import { useIr } from "../lib/ruta";
import { sesion } from "../lib/sesion";

interface Producto { id: string; referencia: string; nombre: string; }
interface Caducidad {
  productoId: string;
  lote: string;
  caducidad: string | null;
  diasParaCaducar: number | null;
  caducado: boolean;
  stock: number;
  /** Null en lotes antiguos, sin ficha. */
  loteId?: string | null;
  diasMinimosVida?: number | null;
  /** Se le puede servir hoy a un cliente. */
  servible?: boolean;
  origen?: string | null;
  loteProveedor?: string | null;
  /** Por qué no se sirve, si está bloqueado o en cuarentena. */
  retenido?: string | null;
  /** Lo que se pierde si no se vende. */
  valor?: number;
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
  const [baja, setBaja] = useState(false);
  const ir = useIr();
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
    { clave: "lote", titulo: "Lote", render: (c) => <span className="mono entero">{c.lote}</span> },
    { clave: "origen", titulo: "Procedencia", render: (c) => <div>{c.origen ?? ""}{c.loteProveedor && <span className="dato-menor">Su lote <span className="mono">{c.loteProveedor}</span></span>}</div> },
    { clave: "caducidad", titulo: "Caducidad", render: (c) => (c.caducidad ? fecha(c.caducidad) : "") },
    { clave: "dias", titulo: "Le quedan", numerica: true, valor: (c) => c.diasParaCaducar, render: pill },
    { clave: "minimos", titulo: "Mínimo al servir", numerica: true, valor: (c) => c.diasMinimosVida ?? null, render: (c) => (c.diasMinimosVida ? `${c.diasMinimosVida} d` : "") },
    { clave: "estado", titulo: "Estado", filtro: "opciones", valor: estadoLote, render: (c) => <><span className={`pill ${c.caducado || c.servible === false ? "err" : "ok"}`}>{estadoLote(c)}</span>{c.retenido && <span className="dato-menor">{c.retenido.charAt(0).toUpperCase() + c.retenido.slice(1)}</span>}</> },
    { clave: "stock", titulo: "Stock", numerica: true, valor: (c) => c.stock, render: (c) => cantidad(c.stock) },
    { clave: "valor", titulo: "Valor", numerica: true, valor: (c) => c.valor ?? 0, render: (c) => eur(c.valor ?? 0), suma: (t) => eur(t) },
  ], [nombreProd]);

  return (
    <div>
      <h1 style={{ marginTop: 0 }}>Caducidades y valoración</h1>
      {error && <p style={{ color: "var(--neg)" }}>{error}</p>}

      <div style={{ display: "grid", gridTemplateColumns: "repeat(auto-fit, minmax(180px, 1fr))", gap: 12, marginBottom: 16 }}>
        <Kpi titulo="Lotes en aviso" valor={String(lotes?.length ?? "—")} />
        <Kpi titulo="Ya caducados" valor={String(caducados)} tono={caducados > 0 ? "neg" : undefined} />
        <Kpi titulo="No se pueden servir" valor={String(cortos)} tono={cortos > 0 ? "neg" : undefined} />
        <Kpi titulo="Valor de esos lotes" valor={lotes ? eur(lotes.reduce((t, c) => t + (c.valor ?? 0), 0)) : "—"} />
        {valoracion && <Kpi titulo={`Valoración a ${fecha(valoracion.fecha)}`} valor={eur(valoracion.valorTotal)} />}
      </div>

      <div style={{ display: "flex", justifyContent: "space-between", alignItems: "center", marginBottom: 10, gap: 12, flexWrap: "wrap" }}>
        <h2 style={{ fontSize: 16, margin: 0 }}>Lotes que caducan o no se pueden servir</h2>
        <div style={{ display: "flex", alignItems: "flex-end", gap: 8 }}>
          {caducados > 0 && sesion.tienePermiso("inventario.gestionar") && <button type="button" className="btn small secondary" onClick={() => setBaja(true)}>Dar de baja lo caducado</button>}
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
            onFila={ir && ((c) => (c.loteId ? ir(`/lotes/${c.loteId}`) : toast("Este lote entró sin ficha.", "err")))} vacio={`Ningún lote caduca en los próximos ${dias} días.`} />
        </div>
      )}

      {baja && <DarDeBaja onCerrar={() => setBaja(false)} />}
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
