import { useEffect, useState } from "react";
import { api } from "../lib/cliente";
import type { Factura } from "../lib/facturas";
import { fechaHora } from "../lib/format";
import { DatosDocumento } from "./DocumentoLeido";

interface Qr { imagen: string; encima: string; destacado: string | null; debajo: string | null }

/** El registro de una factura en el sistema de facturación: su huella encadenada con la anterior, la de su anulación y su código QR. */
export function RegistroFiscal({ factura: f }: { factura: Factura }) {
  const [qr, setQr] = useState<Qr | null>(null);
  useEffect(() => {
    let vigente = true;
    api.get<Qr | undefined>(`/facturas/${f.id}/qr`).then((q) => vigente && setQr(q?.imagen ? q : null)).catch(() => undefined);
    return () => {
      vigente = false;
    };
  }, [f.id]);
  const huella = (h?: string | null) => h && <span className="mono huella">{h}</span>;
  return (
    <div className="registro-fiscal">
      <div>
        <DatosDocumento datos={[
          ["Registrada", f.fechaHoraGenRegistro && fechaHora(f.fechaHoraGenRegistro)], ["Huella", huella(f.huella)], ["Huella anterior", huella(f.huellaAnterior)],
          ["Anulación registrada", f.fechaHoraAnulacion && fechaHora(f.fechaHoraAnulacion)], ["Huella de la anulación", huella(f.huellaAnulacion)],
        ]} />
      </div>
      {qr && (
        <figure>
          <figcaption>{qr.encima}</figcaption>
          <img src={`data:image/png;base64,${qr.imagen}`} alt="Código QR de la factura" />
          {(qr.destacado || qr.debajo) && <figcaption>{[qr.destacado, qr.debajo].filter(Boolean).join(" · ")}</figcaption>}
        </figure>
      )}
    </div>
  );
}
