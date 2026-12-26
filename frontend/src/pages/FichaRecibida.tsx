import { useCallback, useEffect, useState } from "react";
import { VincularRecibida } from "../components/DatosRecibida";
import { DatosDocumento } from "../components/DocumentoLeido";
import { DialogoMotivo } from "../components/DialogoMotivo";
import { DocumentoRecibido } from "../components/DocumentoRecibido";
import { Enlace } from "../components/Enlace";
import { Ficha } from "../components/Ficha";
import { api } from "../lib/cliente";
import { estaPendiente, NOMBRES_FORMATO, situacionDeRecibida, type Recibida } from "../lib/facturasRecibidas";
import { fecha, fechaHora } from "../lib/format";
import { dineroEn } from "../lib/moneda";
import { sesion } from "../lib/sesion";
import { useToast } from "../lib/toast";
import { NuevaFacturaCompra } from "./NuevaFacturaCompra";

const SIN_CONSULTA = new URLSearchParams();

interface Props {
  id: string;
  onCerrar: () => void;
  onCambio: () => void;
  /** Ya no espera: se ha registrado, vinculado o rechazado. */
  onHecho: (id: string) => void;
}

/** Un documento del buzón: si espera, la factura de compra que se propone para registrarlo; si no, qué se hizo con él. */
export function FichaRecibida({ id, onCerrar, onCambio, onHecho }: Props) {
  const toast = useToast();
  const [recibida, setRecibida] = useState<Recibida | null>(null);
  const [error, setError] = useState("");
  const [dialogo, setDialogo] = useState<{ que: "rechazar" } | { que: "vincular"; proveedorId: string; registradaId?: string } | null>(null);
  const gestiona = sesion.tienePermiso("recepcion.gestionar");
  const registra = sesion.tienePermiso("recepcion.contabilizar") && sesion.tienePermiso("gasto.gestionar");

  const cargar = useCallback(() => {
    api.get<Recibida>(`/recepcion/facturas/${id}`).then(setRecibida).catch((e: Error) => setError(e.message));
  }, [id]);
  useEffect(cargar, [cargar]);

  if (!recibida) return error ? <div><p className="aviso error" role="alert">{error}</p><button type="button" className="btn small secondary" onClick={onCerrar}>Volver</button></div> : <p className="muted">Cargando…</p>;

  const pendiente = estaPendiente(recibida);
  const rechazar = gestiona && pendiente && <button type="button" className="btn small ghost peligro" onClick={() => setDialogo({ que: "rechazar" })}>Rechazar</button>;
  const dialogos = (
    <>
      {dialogo?.que === "rechazar" && (
        <DialogoMotivo titulo="Rechazar el documento" textoAceptar="Rechazar" onCancelar={() => setDialogo(null)} onAceptar={async (motivo) => {
          await api.post(`/recepcion/facturas/${id}/rechazar`, { motivo });
          toast("Documento rechazado.", "ok");
          onHecho(id);
        }} />
      )}
      {dialogo?.que === "vincular" && (
        <VincularRecibida recibida={recibida} proveedorId={dialogo.proveedorId} registradaId={dialogo.registradaId} onCerrar={() => setDialogo(null)} onVincular={async (gastoId) => {
          const { numeroCompleto } = await api.post<{ numeroCompleto: string }>(`/recepcion/facturas/${id}/vincular`, { gastoId });
          toast(`Documento vinculado a la factura ${numeroCompleto}.`, "ok");
          onHecho(id);
        }} />
      )}
    </>
  );

  if (pendiente && registra) {
    return (
      <>
        <NuevaFacturaCompra consulta={SIN_CONSULTA} onCerrar={onCerrar}
          recibida={{
            documento: recibida,
            acciones: (p, proveedorId) => (
              <>
                {rechazar}
                <button type="button" className={p?.registrada ? "btn small secondary" : "btn small ghost"} onClick={() => setDialogo({ que: "vincular", proveedorId, registradaId: p?.registrada?.id })}>Vincular a factura</button>
              </>
            ),
          }}
          onHecho={(f) => { toast(f.estado === "PendienteAprobacion" ? `Factura ${f.numeroCompleto} registrada, pendiente de aprobación.` : `Factura ${f.numeroCompleto} registrada.`, "ok"); onHecho(id); }} />
        {dialogos}
      </>
    );
  }

  const s = situacionDeRecibida(recibida);
  const recuperar = async () => {
    try {
      setRecibida(await api.post<Recibida>(`/recepcion/facturas/${id}/recuperar`, {}));
      onCambio();
    } catch (e) {
      toast(e instanceof Error ? e.message : "No se ha podido recuperar el documento.", "err");
    }
  };
  return (
    <>
      <Ficha soloLectura titulo={recibida.numeroFactura ? `Factura recibida ${recibida.numeroFactura}` : "Documento recibido"} subtitulo={<><span className={`pill ${s.clase}`}>{s.nombre}</span>{recibida.proveedorTexto && <span>{recibida.proveedorTexto}</span>}</>}
        onCerrar={onCerrar} onGuardar={() => undefined} lateral={{ titulo: "Documento recibido", contenido: <DocumentoRecibido recibida={recibida} /> }}
        acciones={<>{rechazar}{gestiona && s.nombre === "Rechazada" && <button type="button" className="btn small secondary" onClick={() => void recuperar()}>Volver a pendiente</button>}</>}
        pestanas={[{
          id: "datos", titulo: "Datos",
          contenido: (
            <DatosDocumento datos={[
              ["Registro", recibida.gastoId && <Enlace a={`/facturas-compra/${recibida.gastoId}`} className="mono entero">{recibida.numeroRegistro ?? "Factura de compra"}</Enlace>],
              ["Motivo del rechazo", recibida.motivoRechazo],
              [s.nombre === "Rechazada" ? "Rechazada por" : "Registrada por", recibida.resueltaEn && [recibida.resueltaPor, fechaHora(recibida.resueltaEn)].filter(Boolean).join(", ")],
              ["Proveedor", recibida.proveedorId ? <Enlace a={`/proveedores/${recibida.proveedorId}`}>{recibida.proveedorTexto ?? "Proveedor"}</Enlace> : recibida.proveedorTexto],
              ["Nº de factura", recibida.numeroFactura], ["Fecha de expedición", recibida.fechaFactura && fecha(recibida.fechaFactura)],
              ["Base imponible", recibida.baseImponible !== null && dineroEn(recibida.divisa).dinero(recibida.baseImponible)], ["Total", recibida.total !== null && dineroEn(recibida.divisa).dinero(recibida.total)],
              ["Recepción", fechaHora(recibida.fechaRecepcion)], ["Remitente", recibida.remitenteCorreo], ["Asunto", recibida.asuntoCorreo], ["Subida por", recibida.recibidaPor], ["Formato", recibida.formato && NOMBRES_FORMATO[recibida.formato]],
            ]} />
          ),
        }]} />
      {dialogos}
    </>
  );
}
