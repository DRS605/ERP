import { useEffect, useState } from "react";
import { api } from "../lib/cliente";
import { fecha } from "../lib/format";
import { DataTable, type Columna } from "../components/DataTable";

interface Divisa {
  codigo: string;
  nombre: string;
  decimales: number;
}
interface TipoCambio {
  id: string;
  divisa: string;
  fecha: string;
  tasaEur: number;
}

interface Fila {
  codigo: string;
  nombre: string;
  decimales: number;
  tasa: number | null;
  fecha: string | null;
}

export function Divisas() {
  const [filas, setFilas] = useState<Fila[] | null>(null);
  const [error, setError] = useState("");

  useEffect(() => {
    Promise.all([
      api.get<Divisa[]>("/divisas"),
      api.get<TipoCambio[]>("/tipos-cambio").catch(() => [] as TipoCambio[]),
    ])
      .then(([divisas, cambios]) => {
        // Último tipo de cambio por divisa.
        const ultimo = new Map<string, TipoCambio>();
        for (const c of cambios) {
          const prev = ultimo.get(c.divisa);
          if (!prev || c.fecha > prev.fecha) ultimo.set(c.divisa, c);
        }
        setFilas(
          divisas.map((d) => {
            const c = ultimo.get(d.codigo);
            return { codigo: d.codigo, nombre: d.nombre, decimales: d.decimales, tasa: c ? c.tasaEur : null, fecha: c ? c.fecha : null };
          }),
        );
      })
      .catch((e: Error) => setError(e.message));
  }, []);

  const columnas: Columna<Fila>[] = [
    { clave: "codigo", titulo: "Código", render: (d) => <strong className="mono">{d.codigo}</strong> },
    { clave: "nombre", titulo: "Divisa", render: (d) => d.nombre },
    { clave: "dec", titulo: "Decimales", numerica: true, render: (d) => d.decimales },
    { clave: "tasa", titulo: "Tipo de cambio (€)", numerica: true, render: (d) => (d.tasa != null ? d.tasa : <span className="muted">—</span>) },
    { clave: "fecha", titulo: "Fecha", render: (d) => (d.fecha ? fecha(d.fecha) : <span className="muted">—</span>) },
  ];

  return (
    <div>
      <div style={{ display: "flex", justifyContent: "space-between", alignItems: "center", marginBottom: 16 }}>
        <h1 style={{ margin: 0 }}>Divisas</h1>
      </div>

      {error && <p style={{ color: "var(--neg)" }}>{error}</p>}
      {filas === null && !error && <p className="muted">Cargando…</p>}

      {filas && (
        <div style={{ background: "var(--surface)", border: "1px solid var(--line)", borderRadius: "var(--radius)", boxShadow: "var(--shadow)", overflow: "hidden" }}>
          <DataTable columnas={columnas} filas={filas} claveFila={(d) => d.codigo} vacio="Sin divisas." />
        </div>
      )}
    </div>
  );
}
