import { useEffect, useState } from "react";
import { api } from "../lib/cliente";
import type { Factura } from "../lib/facturas";
import { fechaHora } from "../lib/format";
import { estadoRemision, nombreRegistro, type RegistroVerifactu } from "../lib/verifactu";
import { DatosDocumento } from "./DocumentoLeido";
import { Enlace } from "./Enlace";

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
  const [registros, setRegistros] = useState<RegistroVerifactu[]>([]);
  useEffect(() => {
    let vigente = true;
    api.get<RegistroVerifactu[]>(`/verifactu/facturas/${f.id}`).then((l) => vigente && setRegistros((Array.isArray(l) ? l : []).filter((r) => r.estado !== "NoRemitido"))).catch(() => undefined);
    return () => {
      vigente = false;
    };
  }, [f.id, f.estado]);
  const huella = (h?: string | null) => h && <span className="mono huella">{h}</span>;
  return (
    <div className="registro-fiscal">
      <div>
        <DatosDocumento datos={[
          ["Registrada", f.fechaHoraGenRegistro && fechaHora(f.fechaHoraGenRegistro)], ["Huella", huella(f.huella)], ["Huella anterior", huella(f.huellaAnterior)],
          ["Anulación registrada", f.fechaHoraAnulacion && fechaHora(f.fechaHoraAnulacion)], ["Huella de la anulación", huella(f.huellaAnulacion)],
        ]} />
        {registros.length > 0 && (
          <div className="tabla-desplazable">
            <table className="tabla-ficha" aria-label="Registros remitidos a la AEAT">
              <thead><tr><th>Generado</th><th>Registro</th><th>Estado</th><th>Respuesta de la AEAT</th></tr></thead>
              <tbody>
                {registros.map((r) => {
                  const e = estadoRemision(r.estado);
                  return (
                    <tr key={r.id}>
                      <td data-titulo="Generado"><Enlace a={`/verifactu/${r.id}`}>{fechaHora(r.generadoEn)}</Enlace></td><td data-titulo="Registro">{nombreRegistro(r)}</td>
                      <td data-titulo="Estado"><span className={`pill ${e.clase}`}>{e.nombre}</span>{r.entorno === "Pruebas" && " Pruebas"}</td>
                      <td data-titulo="Respuesta de la AEAT">{r.descripcionError && <>{r.codigoError && <strong>{r.codigoError} · </strong>}{r.descripcionError}</>}</td>
                    </tr>
                  );
                })}
              </tbody>
            </table>
          </div>
        )}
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
