import { useState, type ReactNode } from "react";
import { ESTADOS_APROBACION, ESTADOS_PASO, nombreDePaso, pasoPendiente, quienesFirman, resultadoDeAprobar, useResolucion, type SolicitudAprobacion } from "../lib/aprobaciones";
import { fechaHora } from "../lib/format";
import { useToast } from "../lib/toast";
import { DialogoMotivo } from "./DialogoMotivo";
import { DatosDocumento } from "./DocumentoLeido";
import { Enlace } from "./Enlace";
import { Campo } from "./Ficha";
import { Modal } from "./Modal";

export function EstadoSolicitud({ solicitud: s }: { solicitud: SolicitudAprobacion }) {
  const estado = ESTADOS_APROBACION[s.estado];
  return s.incidencia && s.estado === "Aprobada" ? <span className="pill err">Con incidencia</span> : <span className={`pill ${estado?.clase ?? ""}`}>{estado?.nombre ?? s.estado}</span>;
}

/** Las firmas de una solicitud: quién las puede dar, quién las ha dado y cuándo. */
export function FirmasDeSolicitud({ solicitud: s }: { solicitud: SolicitudAprobacion }) {
  return (
    <table className="tabla-ficha">
      <thead><tr><th>Firma</th><th>Aprobadores</th><th>Estado</th><th>Firmado por</th><th>Fecha</th><th>Comentario</th></tr></thead>
      <tbody>
        {s.pasos.map((p) => (
          <tr key={p.nivel}>
            <td data-titulo="Firma"><strong>{nombreDePaso(p)}</strong></td>
            <td data-titulo="Aprobadores">{quienesFirman(p)}</td>
            <td data-titulo="Estado"><span className={`pill ${ESTADOS_PASO[p.estado]?.clase ?? ""}`}>{ESTADOS_PASO[p.estado]?.nombre ?? p.estado}</span></td>
            <td data-titulo="Firmado por">{p.firma && <div>{p.firma}{p.enNombreDe && <span className="dato-menor">En sustitución de {p.enNombreDe}</span>}</div>}</td>
            <td data-titulo="Fecha">{p.en && fechaHora(p.en)}</td>
            <td data-titulo="Comentario">{p.comentario}</td>
          </tr>
        ))}
      </tbody>
    </table>
  );
}

/** Los botones con los que firma quien la puede firmar, y sus diálogos. */
export function useFirma(solicitud: SolicitudAprobacion | undefined, onResuelta: (s: SolicitudAprobacion) => void) {
  const toast = useToast();
  const { aprobar, rechazar } = useResolucion();
  const [dialogo, setDialogo] = useState<"aprobar" | "rechazar" | null>(null);
  const [comentario, setComentario] = useState("");
  const puede = !!solicitud?.puedoResolver;
  const hecha = (s: SolicitudAprobacion, mensaje: string) => { setDialogo(null); setComentario(""); toast(mensaje, "ok"); onResuelta(s); };
  const dialogos = solicitud && (
    <>
      {dialogo === "aprobar" && (
        <Modal titulo={`Aprobar ${solicitud.referencia}`} textoGuardar="Aprobar" onCerrar={() => setDialogo(null)} onGuardar={async () => { const s = await aprobar(solicitud.id, comentario); hecha(s, resultadoDeAprobar(s)); }}>
          <div className="rejilla"><Campo etiqueta="Comentario" id="apr_comentario" ancho={6}><textarea id="apr_comentario" rows={3} autoFocus maxLength={500} value={comentario} onChange={(e) => setComentario(e.target.value)} /></Campo></div>
        </Modal>
      )}
      {dialogo === "rechazar" && (
        <DialogoMotivo titulo={`Rechazar ${solicitud.referencia}`} textoAceptar="Rechazar" onCancelar={() => setDialogo(null)}
          onAceptar={async (motivo) => hecha(await rechazar(solicitud.id, motivo), `${solicitud.referencia}: rechazada.`)}>{EFECTO_RECHAZO[solicitud.tipoDocumento]}</DialogoMotivo>
      )}
    </>
  );
  return { puede, abrirAprobar: () => setDialogo("aprobar"), abrirRechazar: () => setDialogo("rechazar"), dialogos };
}

const EFECTO_RECHAZO: Record<string, string> = {
  Factura: "La factura no se emite.", Gasto: "La factura de compra queda anulada y sus albaranes, pendientes de facturar.", Pedido: "El pedido queda cancelado.", SolicitudCompra: "El solicitante puede corregirla y volver a enviarla.",
  RemesaPago: "La remesa queda anulada y sus vencimientos, libres para otra.",
};

/** En la ficha del documento, mientras espera la aprobación: qué firma falta y, para quien la puede dar, los botones. */
export function AvisoAprobacion({ solicitudes, children, onResuelta }: { solicitudes: SolicitudAprobacion[]; children: ReactNode; onResuelta: () => void }) {
  const abierta = solicitudes.find((s) => s.estado === "Pendiente");
  const paso = abierta && pasoPendiente(abierta);
  const { puede, abrirAprobar, abrirRechazar, dialogos } = useFirma(abierta, onResuelta);
  return (
    <>
      <div className="aviso con-acciones" role="note">
        <span>{children}{paso && <> {nombreDePaso(paso)}: {quienesFirman(paso)}.</>}{abierta && !puede && <> <Enlace a={`/aprobaciones/${abierta.id}`}>Ver solicitud</Enlace></>}</span>
        {puede && (
          <span className="acciones-aviso">
            <button type="button" className="btn small" onClick={abrirAprobar}>Aprobar</button>
            <button type="button" className="btn small secondary" onClick={abrirRechazar}>Rechazar</button>
          </span>
        )}
      </div>
      {dialogos}
    </>
  );
}

/** La pestaña con todas las solicitudes del documento, la más reciente primero. Ninguna si nunca ha necesitado aprobación. */
export function pestanaAprobacion(solicitudes: SolicitudAprobacion[]): { id: string; titulo: string; contenido: ReactNode }[] {
  if (solicitudes.length === 0) return [];
  return [{
    id: "aprobacion", titulo: "Aprobación",
    contenido: [...solicitudes].reverse().map((s) => (
      <section key={s.id} className="solicitud-aprobacion">
        <DatosDocumento datos={[["Solicitud", <Enlace key="s" a={`/aprobaciones/${s.id}`}>{fechaHora(s.creadoEn)}</Enlace>], ["Solicitada por", s.solicitanteNombre], ["Estado", <EstadoSolicitud key="e" solicitud={s} />], ["Motivo", s.motivo]]} />
        <FirmasDeSolicitud solicitud={s} />
      </section>
    )),
  }];
}
