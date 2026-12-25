import type { ReactNode } from "react";
import { useIr } from "../lib/ruta";

/** Un dato que lleva a otra pantalla. Fuera de un router (pruebas), solo el texto. */
export function Enlace({ a, className = "", children }: { a: string; className?: string; children: ReactNode }) {
  const ir = useIr();
  if (!ir) return <span className={className || undefined}>{children}</span>;
  return <button type="button" className={`enlace ${className}`.trim()} onClick={(e) => { e.stopPropagation(); ir(a); }}>{children}</button>;
}

/** Los números de los pedidos, albaranes o facturas de un documento, cada uno con su enlace. Los anulados, tachados. */
export function DocumentosEnlazados({ documentos, base }: { documentos: { id: string; numero: string; estado?: string }[]; base: string }) {
  return (
    <>
      {documentos.map((d, i) => (
        <span key={d.id}>
          <span className="entero"><Enlace a={`${base}/${d.id}`} className="mono entero">{d.estado === "Anulada" || d.estado === "Anulado" ? <s>{d.numero}</s> : d.numero}</Enlace>{i < documentos.length - 1 && ","}</span>{" "}
        </span>
      ))}
    </>
  );
}
