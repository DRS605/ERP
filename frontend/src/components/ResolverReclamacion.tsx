import { useState } from "react";
import { api } from "../lib/cliente";
import type { MotivoIncidencia } from "../lib/devolucionesVenta";
import { cantidad } from "../lib/format";
import { dineroEn } from "../lib/moneda";
import { compensacionesDe, cuerpoRespuesta, decisionPropuesta, porUnidades, type Compensacion, type DecisionDeLinea, type ReclamacionVenta } from "../lib/reclamacionesVenta";
import { Campo } from "./Ficha";
import { Modal } from "./Modal";

interface Props { reclamacion: ReclamacionVenta; motivos: MotivoIncidencia[]; onCerrar: () => void; onHecho: (contestada: ReclamacionVenta) => void }

/** Lo que se le contesta: si se le da la razón, qué se le reconoce de cada línea y lo que se le escribe. */
export function ResolverReclamacion({ reclamacion: r, motivos, onCerrar, onHecho }: Props) {
  const conCliente = !!r.clienteId;
  const [acepta, setAcepta] = useState<boolean | null>(null);
  const [respuesta, setRespuesta] = useState("");
  const [decisiones, setDecisiones] = useState<Record<string, DecisionDeLinea>>(() => Object.fromEntries(r.lineas.map((l) => [l.id, decisionPropuesta(l, motivos.find((m) => m.id === (l.motivoId ?? r.motivoId)), conCliente)])));
  const poner = (id: string, cambio: Partial<DecisionDeLinea>) => setDecisiones((antes) => ({ ...antes, [id]: { ...antes[id], ...cambio } }));
  const { dinero } = dineroEn(r.divisa);

  async function contestar() {
    if (acepta === null) throw new Error("Selecciona la resolución.");
    if (!respuesta.trim()) throw new Error("Indica la respuesta. Se imprime en la carta al cliente.");
    onHecho(await api.post<ReclamacionVenta>(`/reclamaciones-venta/${r.id}/resolver`, cuerpoRespuesta(acepta, respuesta, decisiones)));
  }

  return (
    <Modal titulo={`Contestar ${r.numeroCompleto}`} ancho={r.lineas.length > 0 ? 860 : 620} textoGuardar="Contestar" onCerrar={onCerrar} onGuardar={contestar}>
      <div className="grupo-casillas" role="radiogroup" aria-label="Resolución">
        <label className="casilla"><input type="radio" name="rr_acepta" checked={acepta === true} onChange={() => setAcepta(true)} /> <strong>Aceptar la reclamación</strong></label>
        <label className="casilla"><input type="radio" name="rr_acepta" checked={acepta === false} onChange={() => setAcepta(false)} /> <strong>Rechazar la reclamación</strong></label>
      </div>
      {acepta && r.lineas.length > 0 && (
        <div className="tabla-desplazable">
          <table className="tabla-ficha tabla-lineas" aria-label="Compensación">
            <thead><tr><th>Artículo</th><th className="num">Reclama</th><th>Compensación</th><th className="num">Cantidad o importe</th></tr></thead>
            <tbody>
              {r.lineas.map((l) => {
                const d = decisiones[l.id];
                return (
                  <tr key={l.id}>
                    <td data-titulo="Artículo"><div>{l.descripcion}<span className="dato-menor"><span className="mono">{l.albaranNumero ?? l.facturaNumero}</span>{l.motivoNombre && ` · ${l.motivoNombre}`}</span></div></td>
                    <td data-titulo="Reclama" className="num"><div>{cantidad(l.cantidad)}<span className="dato-menor">{l.precioUnitario === null ? "Sin precio" : dinero(l.importeReclamado)}</span></div></td>
                    <td data-titulo="Compensación">
                      <select aria-label={`Compensación de ${l.descripcion}`} value={d.compensacion} onChange={(e) => poner(l.id, { compensacion: e.target.value as Compensacion })}>
                        {compensacionesDe(l, conCliente).map((c) => <option key={c.valor} value={c.valor} title={c.detalle}>{c.nombre}</option>)}
                      </select>
                    </td>
                    <td data-titulo="Cantidad o importe" className="num">
                      {porUnidades(d.compensacion) ? <input type="number" step="any" min={0} max={l.cantidad} className="num" aria-label={`Cantidad de ${l.descripcion}`} value={d.cantidad} onChange={(e) => poner(l.id, { cantidad: e.target.value })} />
                        : d.compensacion === "Abono" && (
                          <div>
                            <input type="number" step="0.01" min={0} max={l.baseVendida} className="num" aria-label={`Importe que se abona de ${l.descripcion}`} value={d.importe} onChange={(e) => poner(l.id, { importe: e.target.value })} />
                            <span className="dato-menor">{r.divisa === "EUR" ? "€" : r.divisa} sin impuestos</span>
                          </div>
                        )}
                    </td>
                  </tr>
                );
              })}
            </tbody>
          </table>
        </div>
      )}
      <div className="rejilla"><Campo etiqueta="Respuesta al cliente" id="rr_respuesta" ancho={6} obligatorio><textarea id="rr_respuesta" rows={5} maxLength={2000} value={respuesta} onChange={(e) => setRespuesta(e.target.value)} /></Campo></div>
    </Modal>
  );
}
