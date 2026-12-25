import { api } from "../lib/cliente";
import { cuerpoAdjunto, TIPOS_ADJUNTO, type ReclamacionVenta } from "../lib/reclamacionesVenta";
import { Adjuntos } from "./Adjuntos";

/** Las fotos y los documentos de una reclamación. */
export function AdjuntosReclamacion({ reclamacion: r, puede, onCambio }: { reclamacion: ReclamacionVenta; puede: boolean; onCambio: (r: ReclamacionVenta) => void }) {
  const suyos = `/reclamaciones-venta/${r.id}/adjuntos`;
  return (
    <Adjuntos adjuntos={r.adjuntos} puede={puede} tipos={TIPOS_ADJUNTO} nombre="Fotos y documentos" textoAnadir="Añadir fotos o PDF" vacio="Sin fotos ni documentos." ruta={(id) => `${suyos}/${id}`}
      subir={async (f) => onCambio(await api.post<ReclamacionVenta>(suyos, await cuerpoAdjunto(f)))} quitar={async (id) => onCambio(await api.del<ReclamacionVenta>(`${suyos}/${id}`))} />
  );
}
