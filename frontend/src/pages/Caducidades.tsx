import { useCallback, useEffect, useMemo, useState } from "react";
import { api } from "../lib/cliente";
import { DataTable, type Columna } from "../components/DataTable";
import { nombreMetodo } from "../lib/existencias";
import { cantidad, eur, eurPrecio, fecha } from "../lib/format";

interface Producto { id: string; referencia: string; nombre: string; }
interface Caducidad { productoId: string; lote: string; caducidad: string | null; diasParaCaducar: number | null; caducado: boolean; stock: number; }
interface ValoracionLinea { productoId: string; referencia: string | null; nombre: string; cantidad: number; costeUnitario: number; valor: number; }
interface Valoracion { metodo: string; valorTotal: number; lineas: ValoracionLinea[]; fecha: string; }

const COLUMNAS_VALORACION: Columna<ValoracionLinea>[] = [
  { clave: "codigo", titulo: "Código", render: (l) => <span className="mono">{l.referencia}</span> },
  { clave: "articulo", titulo: "Artículo", render: (l) => <strong>{l.nombre}</strong> },
  { clave: "cantidad", titulo: "Existencias", numerica: true, valor: (l) => l.cantidad, render: (l) => cantidad(l.cantidad) },
  { clave: "coste", titulo: "Coste unitario", numerica: true, valor: (l) => l.costeUnitario, render: (l) => eurPrecio(l.costeUnitario) },
  { clave: "valor", titulo: "Valor", numerica: true, valor: (l) => l.valor, render: (l) => <strong>{eur(l.valor)}</strong>, suma: (t) => eur(t) },
];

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

  return (
    <div>
      <h1 style={{ marginTop: 0 }}>Caducidades y valoración</h1>
      {error && <p style={{ color: "var(--neg)" }}>{error}</p>}

      <div style={{ display: "grid", gridTemplateColumns: "repeat(auto-fit, minmax(180px, 1fr))", gap: 12, marginBottom: 16 }}>
        <Kpi titulo="Lotes en aviso" valor={String(lotes?.length ?? "—")} />
        <Kpi titulo="Ya caducados" valor={String(caducados)} tono={caducados > 0 ? "neg" : undefined} />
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
      {lotes && lotes.length === 0 && <p className="muted">Ningún lote caduca en los próximos {dias} días.</p>}
      {lotes && lotes.length > 0 && (
        <div style={{ background: "var(--surface)", border: "1px solid var(--line)", borderRadius: "var(--radius)", overflow: "auto", marginBottom: 24 }}>
          <table style={{ width: "100%", borderCollapse: "collapse", fontSize: 13 }}>
            <thead>
              <tr style={{ color: "var(--muted)", textAlign: "left" }}>
                <th style={{ padding: "10px 12px" }}>Artículo</th><th style={{ padding: "10px 12px" }}>Lote</th>
                <th style={{ padding: "10px 12px" }}>Caducidad</th><th style={{ padding: "10px 12px", textAlign: "right" }}>Stock</th>
                <th style={{ padding: "10px 12px", textAlign: "right" }}>Aviso</th>
              </tr>
            </thead>
            <tbody>
              {lotes.map((c, i) => (
                <tr key={i} style={{ borderTop: "1px solid var(--line)" }}>
                  <td style={{ padding: "8px 12px" }}>{nombreProd.get(c.productoId)?.nombre ?? "Artículo"}</td>
                  <td style={{ padding: "8px 12px" }}><strong>{c.lote}</strong></td>
                  <td style={{ padding: "8px 12px" }}>{c.caducidad ? fecha(c.caducidad) : "—"}</td>
                  <td style={{ padding: "8px 12px", textAlign: "right" }}>{cantidad(c.stock)}</td>
                  <td style={{ padding: "8px 12px", textAlign: "right" }}>{pill(c)}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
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
