import { useEffect, useState } from "react";
import { api } from "../lib/cliente";
import { RUTA_OPERACIONES, type ConceptoNuevo, type ConceptoOfrecido } from "../lib/operaciones";

/** Los conceptos que se pueden añadir a un cobro, un pago o un movimiento, con su cuenta contable. */
export function useConceptosOfrecidos(): ConceptoOfrecido[] {
  const [ofrecidos, setOfrecidos] = useState<ConceptoOfrecido[]>([]);
  useEffect(() => { api.get<ConceptoOfrecido[]>(`${RUTA_OPERACIONES}/conceptos`).then((l) => setOfrecidos(Array.isArray(l) ? l : [])).catch(() => undefined); }, []);
  return ofrecidos;
}

export const conceptoVacio = (cargo = true): ConceptoNuevo => ({ concepto: "", importe: "", cargo, descripcion: "", cuenta: null });

/** Los gastos, ingresos y ajustes de una operación, uno por línea. */
export function ConceptosOperacion({ conceptos, ofrecidos, onCambio, titulo = "Gastos y ajustes", minimo = 0 }: {
  conceptos: ConceptoNuevo[]; ofrecidos: ConceptoOfrecido[]; onCambio: (conceptos: ConceptoNuevo[]) => void; titulo?: string;
  /** Las líneas que no se quitan. */
  minimo?: number;
}) {
  const poner = (i: number, cambio: Partial<ConceptoNuevo>) => onCambio(conceptos.map((c, j) => (j === i ? { ...c, ...cambio } : c)));
  const elegir = (i: number, valor: string) => {
    poner(i, { concepto: valor, cargo: ofrecidos.find((o) => o.concepto === valor)?.cargo ?? conceptos[i].cargo, cuenta: null });
  };
  return (
    <>
      {conceptos.length > 0 && (
        <div className="tabla-desplazable">
          <table className="tabla-ficha tabla-lineas" aria-label={titulo}>
            <thead><tr><th>Concepto</th><th>Descripción</th><th>Cuenta contable</th><th>Tipo</th><th className="num">Importe (€)</th><th aria-label="Acciones" /></tr></thead>
            <tbody>
              {conceptos.map((c, i) => {
                const n = i + 1;
                return (
                  <tr key={i}>
                    <td data-titulo="Concepto">
                      <select aria-label={`Concepto ${n}`} value={c.concepto} onChange={(e) => elegir(i, e.target.value)}>
                        <option value="">Seleccionar</option>
                        {ofrecidos.map((o) => <option key={o.concepto} value={o.concepto}>{o.nombre}</option>)}
                      </select>
                    </td>
                    <td data-titulo="Descripción"><input aria-label={`Descripción ${n}`} maxLength={200} value={c.descripcion} onChange={(e) => poner(i, { descripcion: e.target.value })} /></td>
                    <td data-titulo="Cuenta contable"><input aria-label={`Cuenta contable ${n}`} className="mono" maxLength={12} size={10} value={c.cuenta ?? ofrecidos.find((o) => o.concepto === c.concepto)?.cuenta ?? ""} onChange={(e) => poner(i, { cuenta: e.target.value })} onBlur={() => !c.cuenta?.trim() && poner(i, { cuenta: null })} /></td>
                    <td data-titulo="Tipo">
                      <select aria-label={`Tipo ${n}`} value={c.cargo ? "cargo" : "abono"} onChange={(e) => poner(i, { cargo: e.target.value === "cargo" })}><option value="cargo">Cargo</option><option value="abono">Abono</option></select>
                    </td>
                    <td data-titulo="Importe" className="num"><input className="num" aria-label={`Importe del concepto ${n}`} type="number" min="0" step="0.01" value={c.importe} onChange={(e) => poner(i, { importe: e.target.value })} /></td>
                    <td className="acciones-fila">{conceptos.length > minimo && <button type="button" className="btn small ghost" aria-label={`Quitar el concepto ${n}`} onClick={() => onCambio(conceptos.filter((_, j) => j !== i))}>✕</button>}</td>
                  </tr>
                );
              })}
            </tbody>
          </table>
        </div>
      )}
      <p className="botones-lineas"><button type="button" className="btn small secondary" onClick={() => onCambio([...conceptos, conceptoVacio()])}>+ Añadir concepto</button></p>
    </>
  );
}
