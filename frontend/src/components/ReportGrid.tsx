import { useMemo } from "react";
import { eur, fecha as fechaFmt, cantidad } from "../lib/format";

export type TipoColumna = "moneda" | "numero" | "fecha" | "texto" | "porcentaje";

export interface ColumnaInforme {
  clave: string;
  titulo: string;
  tipo?: TipoColumna;
  /** Se deja en blanco donde no hay dato, en lugar de poner un cero. */
  enBlanco?: boolean;
}

/** Formatea una celda según el tipo de columna. */
export function formatearCelda(valor: unknown, tipo: TipoColumna = "texto"): string {
  if (valor === null || valor === undefined || valor === "") return tipo === "moneda" || tipo === "numero" ? formatearCelda(0, tipo) : "—";
  switch (tipo) {
    case "moneda": return eur(Number(valor));
    case "numero": return cantidad(Number(valor));
    case "porcentaje": return `${Number(valor).toLocaleString("es-ES", { maximumFractionDigits: 1 })} %`;
    case "fecha": return fechaFmt(String(valor));
    default: return String(valor);
  }
}

const celda = (fila: Record<string, unknown>, c: ColumnaInforme) => (c.enBlanco && (fila[c.clave] === undefined || fila[c.clave] === null) ? "" : formatearCelda(fila[c.clave], c.tipo));
const ALINEADA_DERECHA = (t?: TipoColumna) => t === "moneda" || t === "numero" || t === "porcentaje";
const SUMABLE = (t?: TipoColumna) => t === "moneda" || t === "numero";

/** Suma de las columnas numéricas (para la fila de totales). */
export function totalesInforme(columnas: ColumnaInforme[], filas: Record<string, unknown>[]): Record<string, number> {
  const tot: Record<string, number> = {};
  for (const c of columnas) {
    if (SUMABLE(c.tipo)) tot[c.clave] = filas.reduce((s, f) => s + (Number(f[c.clave]) || 0), 0);
  }
  return tot;
}

/** Construye las filas como texto ya formateado (para el PDF y el CSV). */
export function filasTexto(columnas: ColumnaInforme[], filas: Record<string, unknown>[]): string[][] {
  return filas.map((f) => columnas.map((c) => celda(f, c)));
}

/** Petición de columnas para el endpoint de PDF: {titulo, numerica}. */
export function columnasPdf(columnas: ColumnaInforme[]): { titulo: string; numerica: boolean }[] {
  return columnas.map((c) => ({ titulo: c.titulo, numerica: ALINEADA_DERECHA(c.tipo) }));
}

/** Exporta las filas a CSV (separador ';', formato español) y lo descarga. */
export function exportarCsv(nombre: string, columnas: ColumnaInforme[], filas: Record<string, unknown>[]) {
  const esc = (s: string) => (/[;"\n]/.test(s) ? `"${s.replace(/"/g, '""')}"` : s);
  const cab = columnas.map((c) => esc(c.titulo)).join(";");
  const cuerpo = filasTexto(columnas, filas).map((fila) => fila.map(esc).join(";")).join("\n");
  const blob = new Blob([`\ufeff${cab}\n${cuerpo}`], { type: "text/csv;charset=utf-8" });
  const url = URL.createObjectURL(blob);
  const a = document.createElement("a");
  a.href = url; a.download = `${nombre}.csv`;
  document.body.appendChild(a); a.click(); a.remove(); URL.revokeObjectURL(url);
}

export function ReportGrid({ columnas, filas, vacio = "Sin datos para los filtros seleccionados.", mostrarTotales = true }: { columnas: ColumnaInforme[]; filas: Record<string, unknown>[]; vacio?: string; mostrarTotales?: boolean }) {
  const totales = useMemo(() => totalesInforme(columnas, filas), [columnas, filas]);
  const hayTotales = mostrarTotales && Object.keys(totales).length > 0 && filas.length > 1;

  if (filas.length === 0) return <p className="muted">{vacio}</p>;

  return (
    <div style={{ background: "var(--surface)", border: "1px solid var(--line)", borderRadius: "var(--radius)", overflow: "auto" }}>
      <table style={{ width: "100%", borderCollapse: "collapse", fontSize: 13 }}>
        <thead>
          <tr style={{ color: "var(--muted)" }}>
            {columnas.map((c) => (
              <th key={c.clave} style={{ padding: "10px 12px", textAlign: ALINEADA_DERECHA(c.tipo) ? "right" : "left", whiteSpace: "nowrap", position: "sticky", top: 0, background: "var(--surface)" }}>{c.titulo}</th>
            ))}
          </tr>
        </thead>
        <tbody>
          {filas.map((f, i) => (
            <tr key={i} style={{ borderTop: "1px solid var(--line)" }}>
              {columnas.map((c, j) => (
                <td key={c.clave} style={{ padding: "7px 12px", textAlign: ALINEADA_DERECHA(c.tipo) ? "right" : "left", fontWeight: j === 0 ? 500 : 400, whiteSpace: c.tipo === "fecha" || ALINEADA_DERECHA(c.tipo) ? "nowrap" : undefined }}>
                  {celda(f, c)}
                </td>
              ))}
            </tr>
          ))}
          {hayTotales && (
            <tr style={{ borderTop: "2px solid var(--line)", fontWeight: 700 }}>
              {columnas.map((c, j) => (
                <td key={c.clave} style={{ padding: "8px 12px", textAlign: ALINEADA_DERECHA(c.tipo) ? "right" : "left" }}>
                  {j === 0 ? "Total" : c.clave in totales ? formatearCelda(totales[c.clave], c.tipo) : ""}
                </td>
              ))}
            </tr>
          )}
        </tbody>
      </table>
    </div>
  );
}
