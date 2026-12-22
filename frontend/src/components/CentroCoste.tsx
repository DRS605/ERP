import { eur } from "../lib/format";
import { textoCentro, type CentroCoste, type ImporteCentro } from "../lib/centrosCoste";

interface PropsSelector {
  id: string;
  centros: CentroCoste[];
  valor: string;
  onCambio: (centroCosteId: string) => void;
  /** Qué pasa si no se elige ninguno. */
  vacio: string;
  /** Nombre del centro guardado, por si ya no está activo y no sale en la lista. */
  actual?: string | null;
  disabled?: boolean;
}

export function SelectorCentroCoste({ id, centros, valor, onCambio, vacio, actual, disabled }: PropsSelector) {
  return (
    <select id={id} value={valor} disabled={disabled} onChange={(e) => onCambio(e.target.value)}>
      <option value="">{vacio}</option>
      {valor && !centros.some((c) => c.id === valor) && <option value={valor}>{actual ?? "Centro no disponible"}</option>}
      {centros.map((c) => <option key={c.id} value={c.id}>{textoCentro(c)}</option>)}
    </select>
  );
}

/** A qué centros va un documento: el suyo, o cuánto de su base a cada uno si se repartió por sus artículos. */
export function CentrosDocumento({ partes }: { partes?: ImporteCentro[] | null }) {
  if (!partes?.length) return null;
  const nombre = (p: ImporteCentro) => p.centroCoste ?? "Sin centro";
  if (partes.length === 1) return <p style={{ fontSize: 13, margin: "10px 0 0" }}>Centro de coste: <strong>{nombre(partes[0])}</strong></p>;
  return (
    <div style={{ marginTop: 10 }}>
      <div style={{ fontSize: 13 }}>Centros de coste</div>
      <table className="tabla-plazos" aria-label="Centros de coste">
        <tbody>
          {partes.map((p) => (
            <tr key={p.centroCosteId ?? ""}>
              <td>{nombre(p)}</td>
              <td className="num">{eur(p.base)}</td>
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  );
}
