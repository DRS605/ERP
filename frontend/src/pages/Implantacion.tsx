import { useState } from "react";
import { api } from "../lib/cliente";
import { useToast } from "../lib/toast";

interface AreaImportada { aplicados: number; omitidos: number; }
interface Resumen { modulos: AreaImportada; roles: AreaImportada; campos: AreaImportada; centros: AreaImportada; }

const cajaEstilo = { background: "var(--surface)", border: "1px solid var(--line)", borderRadius: "var(--radius)", padding: 16, marginBottom: 16 } as const;

export function Implantacion() {
  const toast = useToast();
  const [error, setError] = useState("");
  const [resumen, setResumen] = useState<Resumen | null>(null);
  const [importando, setImportando] = useState(false);

  async function exportar() {
    try {
      const plantilla = await api.get<unknown>("/implantacion/plantilla");
      const blob = new Blob([JSON.stringify(plantilla, null, 2)], { type: "application/json" });
      const url = URL.createObjectURL(blob);
      const a = document.createElement("a");
      a.href = url; a.download = `implantacion-${new Date().toISOString().slice(0, 10)}.json`;
      document.body.appendChild(a); a.click(); a.remove(); URL.revokeObjectURL(url);
      toast("Plantilla exportada.", "ok");
    } catch (e) {
      toast((e as Error).message, "err");
    }
  }

  function importarFichero(file: File) {
    const lector = new FileReader();
    lector.onload = async () => {
      setImportando(true); setError("");
      try {
        const datos = JSON.parse(String(lector.result));
        const r = await api.post<Resumen>("/implantacion/plantilla", datos);
        setResumen(r);
        toast("Plantilla importada.", "ok");
      } catch (e) {
        setError((e as Error).message || "El fichero no es una plantilla válida.");
      } finally {
        setImportando(false);
      }
    };
    lector.readAsText(file);
  }

  const areas: [string, keyof Resumen][] = [["Módulos", "modulos"], ["Roles", "roles"], ["Campos personalizados", "campos"], ["Centros de coste", "centros"]];

  return (
    <div>
      <h1 style={{ marginTop: 0 }}>Implantación</h1>
      <p className="muted" style={{ marginTop: 0 }}>Exporta e importa la configuración (módulos, roles, campos a medida y centros de coste) entre empresas. No mueve datos de negocio; la importación es aditiva.</p>
      {error && <p style={{ color: "var(--neg)" }}>{error}</p>}

      <div style={cajaEstilo}>
        <h2 style={{ fontSize: 16, marginTop: 0 }}>Exportar</h2>
        <p className="muted" style={{ fontSize: 13 }}>Descarga un fichero JSON con la configuración de esta empresa.</p>
        <button className="btn" onClick={exportar}>Exportar plantilla</button>
      </div>

      <div style={cajaEstilo}>
        <h2 style={{ fontSize: 16, marginTop: 0 }}>Importar</h2>
        <p className="muted" style={{ fontSize: 13 }}>Sube un fichero de plantilla para aplicar su configuración a esta empresa.</p>
        <input type="file" accept=".json,application/json" disabled={importando} onChange={(e) => { const f = e.target.files?.[0]; if (f) importarFichero(f); }} />
      </div>

      {resumen && (
        <div style={cajaEstilo}>
          <h2 style={{ fontSize: 16, marginTop: 0 }}>Resultado de la importación</h2>
          <div style={{ display: "grid", gridTemplateColumns: "repeat(auto-fit, minmax(160px, 1fr))", gap: 12 }}>
            {areas.map(([nombre, clave]) => (
              <div key={clave} style={{ border: "1px solid var(--line)", borderRadius: "var(--radius)", padding: "10px 12px" }}>
                <div className="muted" style={{ fontSize: 12 }}>{nombre}</div>
                <div><strong style={{ fontSize: 18 }}>{resumen[clave].aplicados}</strong> aplicados</div>
                <div className="muted" style={{ fontSize: 12 }}>{resumen[clave].omitidos} omitidos</div>
              </div>
            ))}
          </div>
        </div>
      )}
    </div>
  );
}
