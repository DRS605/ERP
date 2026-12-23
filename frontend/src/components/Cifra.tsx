/** Una cifra del resumen de un informe, en una rejilla «cifras-riesgo». */
export function Cifra({ titulo, valor, detalle, tono }: { titulo: string; valor: string; detalle?: string | null; tono?: "neg" | "pos" | "warn" }) {
  return (
    <div className="cifra-riesgo">
      <span className="cifra-titulo">{titulo}</span>
      <strong className={tono ? `cifra-valor ${tono}` : "cifra-valor"}>{valor}</strong>
      {detalle && <span className="cifra-detalle">{detalle}</span>}
    </div>
  );
}
