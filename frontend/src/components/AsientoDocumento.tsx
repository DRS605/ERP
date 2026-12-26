import { useEffect, useState } from "react";
import { api } from "../lib/cliente";
import { eur, fecha } from "../lib/format";

/** Respuesta de …/asiento: sin apuntes si no se ha contabilizado, con el motivo si lo hay. */
export interface Asiento {
  estado: string | null; motivo: string | null; asientoId: string | null; numero: number | null; fecha: string | null; concepto: string | null;
  apuntes: { cuenta: string; nombre: string; concepto?: string | null; debe: number; haber: number }[];
}

/** El asiento de un documento, como está en el diario. */
export function AsientoDocumento({ ruta, version, etiqueta, vacio = "Pendiente de contabilizar." }: {
  ruta: string;
  /** Al cambiar se vuelve a leer. */
  version: unknown;
  /** De qué es: «Asiento de la factura». */
  etiqueta: string;
  vacio?: string;
}) {
  const [asiento, setAsiento] = useState<Asiento | null>(null);
  const [error, setError] = useState("");
  useEffect(() => {
    let vigente = true;
    setError("");
    api.get<Asiento>(ruta).then((a) => vigente && setAsiento(a?.apuntes ? a : null)).catch((e: Error) => vigente && setError(e.message));
    return () => { vigente = false; };
  }, [ruta, version]);
  if (error) return <p className="aviso error" role="alert">{error}</p>;
  if (!asiento) return <p className="muted">Cargando…</p>;
  if (asiento.apuntes.length === 0) return <p className="vacio-ficha">{asiento.motivo || vacio}</p>;
  const suma = (que: "debe" | "haber") => asiento.apuntes.reduce((t, a) => t + a[que], 0);
  return (
    <>
      <p className="cabecera-asiento">Asiento <strong className="mono">{asiento.numero}</strong>, {asiento.fecha && fecha(asiento.fecha)}: {asiento.concepto}</p>
      <div className="tabla-desplazable">
        <table className="tabla-ficha" aria-label={etiqueta}>
          <thead><tr><th>Cuenta</th><th>Nombre</th><th className="num">Debe</th><th className="num">Haber</th></tr></thead>
          <tbody>
            {asiento.apuntes.map((a, i) => (
              <tr key={i}><td data-titulo="Cuenta" className="mono">{a.cuenta}</td><td data-titulo="Nombre">{a.nombre}</td><td data-titulo="Debe" className="num">{a.debe !== 0 ? eur(a.debe) : ""}</td><td data-titulo="Haber" className="num">{a.haber !== 0 ? eur(a.haber) : ""}</td></tr>
            ))}
          </tbody>
          <tfoot><tr><td colSpan={2}><strong>Total</strong></td><td className="num"><strong>{eur(suma("debe"))}</strong></td><td className="num"><strong>{eur(suma("haber"))}</strong></td></tr></tfoot>
        </table>
      </div>
    </>
  );
}
